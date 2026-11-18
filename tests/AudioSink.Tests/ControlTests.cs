using System.Security.Cryptography;
using Xunit;
namespace AudioSink.Tests;
public class ControlTests
{
    const string Key="00112233445566778899aabbccddeeff";
    readonly byte[] nonce=Enumerable.Range(0,16).Select(i=>(byte)i).ToArray();
    [Fact] public void AuthenticatedIdentityRoundTrips()
    {
        var identity=new ReceiverIdentity(Guid.Parse("11223344-5566-7788-99aa-bbccddeeff00"),"Galaxy A32",true,40100);
        var request=ControlCodec.Request(Key,nonce);
        Assert.Equal(Convert.FromHexString(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"control-1.hex")).Trim()),request);
        Assert.True(ControlCodec.TryRequest(Key,request,out var challenge)); Assert.Equal(nonce,challenge);
        var reply=ControlCodec.Reply(Key,challenge,identity);
        Assert.Equal(Convert.FromHexString(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"control-2.hex")).Trim()),reply);
        Assert.True(ControlCodec.TryReply(Key,reply,nonce,out var actual)); Assert.Equal(identity,actual);
        Assert.Equal("112233445566778899AABBCCDDEEFF00",Convert.ToHexString(reply.AsSpan(21,16)));
    }
    [Fact] public void RejectsWrongKeysStaleChallengesTamperingAndTruncation()
    {
        var reply=ControlCodec.Reply(Key,nonce,new(Guid.NewGuid(),"Phone",true,40100));
        Assert.False(ControlCodec.TryReply(new string('0',32),reply,nonce,out _));
        Assert.False(ControlCodec.TryReply(Key,reply,RandomNumberGenerator.GetBytes(16),out _));
        for(int i=0;i<reply.Length;i++) {var bad=(byte[])reply.Clone();bad[i]^=1;Assert.False(ControlCodec.TryReply(Key,bad,nonce,out _));}
        for(int i=0;i<reply.Length;i++) Assert.False(ControlCodec.TryReply(Key,reply.AsSpan(0,i),nonce,out _));
    }
    [Fact] public void TruncatesNamesOnUnicodeBoundaries()
    {
        var reply=ControlCodec.Reply(Key,nonce,new(Guid.NewGuid(),new string('a',61)+"🎵🎵",false,40100));
        Assert.True(ControlCodec.TryReply(Key,reply,nonce,out var identity)); Assert.Equal(new string('a',61),identity!.Name); Assert.False(identity.Ready);
    }
}
