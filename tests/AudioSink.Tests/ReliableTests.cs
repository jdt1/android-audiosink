using System.Net;
using System.Net.Sockets;
using Xunit;

namespace AudioSink.Tests;
public class ReliableTests
{
    const string Key="00112233445566778899aabbccddeeff";
    static readonly Guid Id=Guid.Parse("11223344-5566-7788-99aa-bbccddeeff00");
    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task AuthenticatesFragmentedRepliesAndPinsIdentity(bool wrongIdentity)
    {
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        using var listener=new TcpListener(IPAddress.Loopback,0); listener.Start();
        using var client=new TcpClient();
        var connecting=client.ConnectAsync(IPAddress.Loopback,((IPEndPoint)listener.LocalEndpoint).Port);
        using var server=await listener.AcceptTcpClientAsync(timeout.Token); await connecting;
        var auth=ReliableStream.Authenticate(client.GetStream(),Key,timeout.Token,wrongIdentity?Guid.NewGuid():Id);
        var stream=server.GetStream(); byte[] request=new byte[160]; await stream.ReadExactlyAsync(request,timeout.Token);
        Assert.True(ControlCodec.TryRequest(Key,request,out var nonce));
        byte[] reply=ControlCodec.Reply(Key,nonce,new(Id,"Galaxy A32",true,40100));
        byte[] challenge=Convert.FromHexString(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"reliable-challenge.hex")).Trim());
        foreach(var packet in new[]{reply,challenge})
            for(int i=0;i<packet.Length;i+=7) await stream.WriteAsync(packet.AsMemory(i,Math.Min(7,packet.Length-i)),timeout.Token);
        if(wrongIdentity) {await Assert.ThrowsAsync<IOException>(()=>auth); return;}
        byte[] proof=new byte[160]; await stream.ReadExactlyAsync(proof,timeout.Token);
        Assert.True(ControlCodec.TryRequest(Key,challenge,out var freshNonce));
        Assert.True(ControlCodec.TryReply(Key,proof,freshNonce,out var sender));
        Assert.Equal("Windows",sender!.Name); await auth;
    }
    [Fact] public async Task RejectsTruncatedHandshake()
    {
        // A duplex stream with no complete reply must fail rather than accept partial bytes.
        using var stream=new MemoryStream();
        await Assert.ThrowsAsync<EndOfStreamException>(()=>ReliableStream.Authenticate(stream,Key,CancellationToken.None));
    }
    [Fact] public void MatchesIndependentFreshChallengeProof()
    {
        byte[] challenge=Convert.FromHexString(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"reliable-challenge.hex")).Trim());
        byte[] proof=Convert.FromHexString(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"reliable-proof.hex")).Trim());
        Assert.True(ControlCodec.TryRequest(Key,challenge,out var nonce));
        Assert.Equal(Enumerable.Range(16,16).Select(i=>(byte)i),nonce);
        Assert.True(ControlCodec.TryReply(Key,proof,nonce,out var sender));
        Assert.Equal("Windows",sender!.Name);
        Assert.Equal(proof,ControlCodec.Reply(Key,nonce,sender));
    }
}
