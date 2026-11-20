using System.Net;
using System.Net.Sockets;
using System.Threading.Channels;
using System.Diagnostics;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace AudioSink;

public sealed record AudioSource(string Id, string Name, bool Loopback)
{
    public override string ToString() => Name;
}

public sealed class AudioSender : IAsyncDisposable
{
    // NAudio's default loopback polls a 100 ms buffer every ~50 ms. Use Windows
    // audio events so 5 ms network packets are not released in large polling bursts.
    private sealed class EventLoopbackCapture(MMDevice device) : WasapiCapture(device,true,20)
    {
        protected override AudioClientStreamFlags GetAudioClientStreamFlags() =>
            AudioClientStreamFlags.Loopback | base.GetAudioClientStreamFlags();
    }
    private WasapiCapture? capture;
    private MMDevice? device;
    private UdpClient? udp;
    private TcpClient? tcp;
    private bool reliable;
    private PacketCodec? codec;
    private Task? sender;
    private readonly CancellationTokenSource cancel = new();
    private readonly Channel<byte[]> queue;
    private readonly byte[] pending = new byte[PacketCodec.PcmBytes];
    private int pendingCount;
    private long sent, dropped;
    private volatile string? error;
    private volatile bool ready;
    public bool Ready => ready;
    public string Status => error ?? $"Sending ({(reliable?"reliable TCP":"legacy UDP")}): {Interlocked.Read(ref sent):N0} packets | queue drops: {Interlocked.Read(ref dropped)}. Receiver status is shown on Android.";
    public string? Error => error;

    public AudioSender() => queue = Channel.CreateBounded<byte[]>(new BoundedChannelOptions(200)
    { SingleReader = true, SingleWriter = true, FullMode = BoundedChannelFullMode.DropOldest }, _ => Interlocked.Increment(ref dropped));

    public static List<AudioSource> Sources()
    {
        using var enumerator = new MMDeviceEnumerator();
        var result = new List<AudioSource>();
        foreach (var dev in enumerator.EnumerateAudioEndPoints(DataFlow.Capture,DeviceState.Active))
        {
            using (dev) result.Add(new(dev.ID,"Input: " + dev.FriendlyName,false));
        }
        foreach (var dev in enumerator.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active))
        {
            using (dev) result.Add(new(dev.ID,"Mirror output: " + dev.FriendlyName,true));
        }
        return result.OrderBy(x => x.Loopback).ThenByDescending(x => x.Name.Contains("Virtual Cable",StringComparison.OrdinalIgnoreCase) || x.Name.Contains("CABLE Output",StringComparison.OrdinalIgnoreCase)).ToList();
    }
    public void Start(AudioSource source,string host,string key,int port=40100,bool reliable=true,Guid? expectedId=null)
    {
        if (!IPAddress.TryParse(host,out var ip) || ip.AddressFamily != AddressFamily.InterNetwork || ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.Broadcast) || ip.GetAddressBytes()[0] >= 224)
            throw new ArgumentException("Enter the phone's IPv4 address shown in Audio Sink.");
        codec = new PacketCodec(key);
        if (port is < 1 or > 65535) throw new ArgumentException("Invalid audio port.");
        this.reliable=reliable;
        if(reliable) tcp=new TcpClient(AddressFamily.InterNetwork){NoDelay=true,SendBufferSize=8192};
        else { udp = new UdpClient(AddressFamily.InterNetwork); udp.Client.SendBufferSize = 32768; udp.Connect(ip,port); }
        using var enumerator = new MMDeviceEnumerator(); device = enumerator.GetDevice(source.Id);
        capture = source.Loopback ? new EventLoopbackCapture(device) : new WasapiCapture(device,false,20);
        capture.WaveFormat = new WaveFormat(48000,16,2);
        capture.DataAvailable += OnData;
        capture.RecordingStopped += (_,args) => {
            if (!cancel.IsCancellationRequested) error = args.Exception?.Message ?? "Audio source stopped. Stop and start again to reconnect.";
            queue.Writer.TryComplete(args.Exception);
        };
        sender = Task.Run(()=>SendLoop(ip,port,key,expectedId));
        capture.StartRecording();
    }
    private void OnData(object? sender,WaveInEventArgs args)
    {
        if (cancel.IsCancellationRequested || error!=null) return;
        try
        {
            int offset = 0;
            while (offset < args.BytesRecorded)
            {
                int count = Math.Min(pending.Length-pendingCount,args.BytesRecorded-offset);
                Array.Copy(args.Buffer,offset,pending,pendingCount,count); pendingCount += count; offset += count;
                if (pendingCount == pending.Length) {
                    queue.Writer.TryWrite(codec!.Encode(pending)); pendingCount = 0;
                    if(reliable && Interlocked.Read(ref dropped)!=0)
                        throw new IOException("Reliable audio queue exceeded one second. Reconnecting rather than silently discarding music.");
                }
            }
        }
        catch (Exception ex) { error = ex.Message; queue.Writer.TryComplete(ex); }
    }
    private async Task SendLoop(IPAddress ip,int port,string key,Guid? expectedId)
    {
        try
        {
            NetworkStream? stream=null;
            if(reliable) {
                using var connect=CancellationTokenSource.CreateLinkedTokenSource(cancel.Token);
                connect.CancelAfter(TimeSpan.FromSeconds(3));
                await tcp!.ConnectAsync(ip,port,connect.Token);
                stream=tcp.GetStream();
                await ReliableStream.Authenticate(stream,key,connect.Token,expectedId);
            }
            ready=true;
            using var pulse=new PeriodicTimer(TimeSpan.FromMilliseconds(500));
            Task<bool>? available=null, tick=null;
            long lastWrite=Stopwatch.GetTimestamp();
            while(!cancel.IsCancellationRequested)
            {
                available??=queue.Reader.WaitToReadAsync(cancel.Token).AsTask();
                tick??=pulse.WaitForNextTickAsync(cancel.Token).AsTask();
                if(await Task.WhenAny(available,tick)==tick) {
                    await tick; tick=null;
                    if(stream!=null && Stopwatch.GetElapsedTime(lastWrite).TotalMilliseconds>=500) {
                        using var heartbeat=CancellationTokenSource.CreateLinkedTokenSource(cancel.Token);
                        heartbeat.CancelAfter(TimeSpan.FromSeconds(2));
                        await ReliableStream.Ping(stream,key,heartbeat.Token,expectedId);
                        lastWrite=Stopwatch.GetTimestamp();
                    }
                    continue;
                }
                if(!await available) break;
                available=null;
                while(queue.Reader.TryRead(out var packet)) {
                if(stream!=null) {
                    using var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancel.Token);
                    timeout.CancelAfter(TimeSpan.FromSeconds(2));
                    await stream.WriteAsync(packet,timeout.Token);
                } else await udp!.SendAsync(packet,cancel.Token);
                Interlocked.Increment(ref sent);
                lastWrite=Stopwatch.GetTimestamp();
                }
            }
        }
        catch (OperationCanceledException) {if(!cancel.IsCancellationRequested)error="Reliable audio timed out. Reconnecting.";}
        catch (Exception ex) { error = "Send failed: " + ex.Message; }
        finally {ready=false;}
    }
    public async ValueTask DisposeAsync()
    {
        await cancel.CancelAsync();
        if (capture != null) { capture.DataAvailable -= OnData; capture.StopRecording(); capture.Dispose(); }
        queue.Writer.TryComplete();
        if (sender != null) await sender;
        udp?.Dispose(); tcp?.Dispose(); codec?.Dispose(); device?.Dispose(); cancel.Dispose();
    }
}
