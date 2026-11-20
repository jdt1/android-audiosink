using System.Net;
using System.Net.Sockets;

// Emulator console UDP redir replies from an unrelated ephemeral host port.
// Normalize that test-only NAT quirk; production still verifies a connected UDP peer.
sealed class EmulatorRelay : IDisposable
{
    readonly UdpClient listener=new(new IPEndPoint(IPAddress.Loopback,40103));
    readonly CancellationTokenSource stop=new();
    readonly Dictionary<IPEndPoint,UdpClient> clients=[];
    readonly Task worker;
    public EmulatorRelay(){worker=Task.Run(Run);}
    async Task Run(){try{while(!stop.IsCancellationRequested){var data=await listener.ReceiveAsync(stop.Token);
        if(data.Buffer.Length==ControlPacketBytes) {
            // Presence is one reply per short-lived socket; do not accumulate heartbeat clients.
            _=Reply(data);continue;
        }
        if(!clients.TryGetValue(data.RemoteEndPoint,out var upstream)){upstream=new UdpClient();clients.Add(data.RemoteEndPoint,upstream);}
        await upstream.SendAsync(data.Buffer,new IPEndPoint(IPAddress.Loopback,40102),stop.Token);
    }}catch(OperationCanceledException){}catch(ObjectDisposedException){}}
    const int ControlPacketBytes=160;
    async Task Reply(UdpReceiveResult request){using var upstream=new UdpClient();using var timeout=CancellationTokenSource.CreateLinkedTokenSource(stop.Token);timeout.CancelAfter(650);try{
        await upstream.SendAsync(request.Buffer,new IPEndPoint(IPAddress.Loopback,40102),timeout.Token);
        var response=await upstream.ReceiveAsync(timeout.Token);
        if(IPAddress.IsLoopback(response.RemoteEndPoint.Address))await listener.SendAsync(response.Buffer,request.RemoteEndPoint,timeout.Token);
    }catch(OperationCanceledException){}catch(SocketException){}catch(ObjectDisposedException){}}
    public void Dispose(){stop.Cancel();listener.Dispose();worker.GetAwaiter().GetResult();foreach(var c in clients.Values)c.Dispose();}
}
