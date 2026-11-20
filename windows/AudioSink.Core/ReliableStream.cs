using System.Security.Cryptography;

namespace AudioSink;

/// <summary>ASC1-authenticated TCP connection carrying fixed-size AS01 records.</summary>
public static class ReliableStream
{
    public static async Task Authenticate(Stream stream,string key,CancellationToken cancel,Guid? expectedId=null)
    {
        await Ping(stream,key,cancel,expectedId);
        // The fresh server challenge prevents a recorded request from claiming the stream.
        var challenge=new byte[ControlCodec.PacketBytes];
        await stream.ReadExactlyAsync(challenge,cancel);
        if(!ControlCodec.TryRequest(key,challenge,out var serverNonce)) throw new IOException("Invalid receiver challenge.");
        await stream.WriteAsync(ControlCodec.Reply(key,serverNonce,new ReceiverIdentity(Guid.NewGuid(),"Windows",true,40100)),cancel);
    }
    public static async Task Ping(Stream stream,string key,CancellationToken cancel,Guid? expectedId=null)
    {
        byte[] nonce=RandomNumberGenerator.GetBytes(16);
        await stream.WriteAsync(ControlCodec.Request(key,nonce),cancel);
        var reply=new byte[ControlCodec.PacketBytes];
        await stream.ReadExactlyAsync(reply,cancel);
        if(!ControlCodec.TryReply(key,reply,nonce,out var identity) || !identity!.Ready || (expectedId!=null && identity.Id!=expectedId))
            throw new IOException("Receiver did not authenticate reliable audio. Update both apps to the matching version.");
    }
}
