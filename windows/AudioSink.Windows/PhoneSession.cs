using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AudioSink;

public sealed record Pairing(Guid Id,string Name,string Address,int Port,string ProtectedKey)
{
    public bool Reliable {get;init;}=true;
    [JsonIgnore] public string Key => Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(ProtectedKey),null,DataProtectionScope.CurrentUser));
    public static Pairing Create(ReceiverIdentity phone,string name,string address,int port,string key) => new(phone.Id,name,address,port,
        Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(key),null,DataProtectionScope.CurrentUser)));
}

public static class PairingStore
{
    static string PathName => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"JDT","AudioSink","phones.json");
    public static List<Pairing> Load() => File.Exists(PathName) ? JsonSerializer.Deserialize<List<Pairing>>(File.ReadAllText(PathName)) ?? [] : [];
    public static void Save(IEnumerable<Pairing> phones) {
        Directory.CreateDirectory(Path.GetDirectoryName(PathName)!);
        File.WriteAllText(PathName+".tmp",JsonSerializer.Serialize(phones,new JsonSerializerOptions{WriteIndented=true}));
        File.Move(PathName+".tmp",PathName,true);
    }
}

public static class PhonePresence
{
    public static async Task<ReceiverIdentity?> Check(string address,int port,string key,CancellationToken cancel)
    {
        if(!IPAddress.TryParse(address,out var ip) || ip.AddressFamily!=AddressFamily.InterNetwork || ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.Broadcast) || ip.GetAddressBytes()[0]>=224)
            throw new ArgumentException("Enter the IPv4 address shown on the phone.");
        if(port is <1 or >65535) throw new ArgumentException("Invalid port.");
        using var udp=new UdpClient(AddressFamily.InterNetwork); udp.Connect(ip,port);
        byte[] nonce=RandomNumberGenerator.GetBytes(16);
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancel); timeout.CancelAfter(700);
        try {
            await udp.SendAsync(ControlCodec.Request(key,nonce),timeout.Token);
            // Ignore malformed packets until the challenge expires.
            while(true) { var reply=await udp.ReceiveAsync(timeout.Token);
                if(ControlCodec.TryReply(key,reply.Buffer,nonce,out var identity)) return identity;
            }
        } catch(OperationCanceledException) when(!cancel.IsCancellationRequested) {return null;}
          catch(SocketException) {return null;}
    }
}

public sealed class PhoneSession : IAsyncDisposable
{
    public Pairing Pairing {get;}
    public string Status {get;private set;}="Connecting";
    public string? OutputId => endpoint?.Id;
    public bool Connected => endpoint!=null && sender?.Ready==true;
    public string Statistics => sender?.Status ?? "No active output";
    readonly CancellationTokenSource cancel=new();
    Task? worker;
    PhoneEndpoint? endpoint;
    AudioSender? sender;
    int disposed;
    public PhoneSession(Pairing pairing) {Pairing=pairing;}
    public void Start() {if(worker!=null)throw new InvalidOperationException(); worker=Task.Run(Run);}
    async Task Run()
    {
        try {
            string key=Pairing.Key; int misses=0;
            while(!cancel.IsCancellationRequested) {
                try {
                    var phone=await PhonePresence.Check(Pairing.Address,Pairing.Port,key,cancel.Token);
                    if(phone==null) {
                        if(++misses>=2) {await RemoveOutput();Status="Offline — waiting for receiver";}
                        else Status="Checking connection";
                    } else if(phone.Id!=Pairing.Id || !phone.Ready) {
                        await RemoveOutput();Status=phone.Id!=Pairing.Id?"Identity changed — pair again":"Receiver is not ready";misses=0;
                    } else {
                        misses=0;
                        if(sender?.Error is {} audioError) {
                            await RemoveOutput(); Status=audioError;
                            await Task.Delay(4000,cancel.Token); continue;
                        }
                        if(endpoint==null) {
                            Status="Creating Windows output";
                            endpoint=await PhoneEndpoint.Create(Pairing.Id,Pairing.Name,cancel.Token);
                            // Creating a Windows device can take seconds. Confirm presence again before streaming.
                            var confirmed=await PhonePresence.Check(Pairing.Address,Pairing.Port,key,cancel.Token);
                            if(confirmed?.Id!=Pairing.Id || !confirmed.Ready) {await RemoveOutput();Status="Receiver disconnected";continue;}
                            sender=new AudioSender(); sender.Start(new(endpoint.Id,endpoint.Name,true),Pairing.Address,key,Pairing.Port,Pairing.Reliable,Pairing.Id);
                        }
                        Status=sender?.Ready==true ? "Connected — select Audio Sink - "+Pairing.Name : "Authenticating audio stream";
                    }
                } catch(OperationCanceledException) when(cancel.IsCancellationRequested) {break;}
                  catch(Exception ex) {await RemoveOutput();Status=ex.Message;await Task.Delay(4000,cancel.Token);}
                await Task.Delay(700,cancel.Token);
            }
        } catch(OperationCanceledException) when(cancel.IsCancellationRequested) {}
          catch(Exception ex) {Status=ex.Message;}
        finally {await RemoveOutput();}
    }
    async Task RemoveOutput() {
        var audio=sender;sender=null;
        try {if(audio!=null)await audio.DisposeAsync();}
        finally {var output=endpoint;endpoint=null;output?.Dispose();}
    }
    public async ValueTask DisposeAsync() {if(Interlocked.Exchange(ref disposed,1)!=0)return;await cancel.CancelAsync();if(worker!=null)await worker;cancel.Dispose();Status="Disconnected";}
}
