using System.Buffers.Binary;
using System.Security.Cryptography;
using AudioSink;
using Xunit;

public class PacketTests
{
    private const string Key = "000102030405060708090a0b0c0d0e0f";
    [Fact] public void MatchesSharedJavaVector()
    {
        using var codec = new PacketCodec(Key, Convert.FromHexString("0102030405060708"));
        byte[] pcm = Enumerable.Range(0,960).Select(i => (byte)i).ToArray();
        Assert.Equal(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"packet.hex")).Trim(),Convert.ToHexString(codec.Encode(pcm)).ToLowerInvariant());
    }
    [Fact] public void NoncesAdvanceAndAuthenticatedPcmRoundTrips()
    {
        using var codec = new PacketCodec(Key); using var aes = new AesGcm(Convert.FromHexString(Key),16);
        var pcm = RandomNumberGenerator.GetBytes(960);
        var first = codec.Encode(pcm); var next = codec.Encode(pcm);
        Assert.Equal(0u,BinaryPrimitives.ReadUInt32BigEndian(first.AsSpan(12,4)));
        Assert.Equal(1u,BinaryPrimitives.ReadUInt32BigEndian(next.AsSpan(12,4)));
        Assert.NotEqual(first,next);
        var plain = new byte[960]; aes.Decrypt(next.AsSpan(4,12),next.AsSpan(16,960),next.AsSpan(976,16),plain,next.AsSpan(0,16));
        Assert.Equal(pcm,plain);
        next[20] ^= 1;
        Assert.Throws<AuthenticationTagMismatchException>(() => aes.Decrypt(next.AsSpan(4,12),next.AsSpan(16,960),next.AsSpan(976,16),plain,next.AsSpan(0,16)));
    }
    [Theory] [InlineData(0)] [InlineData(959)] [InlineData(961)]
    public void RejectsPartialFrames(int size) { using var codec = new PacketCodec(Key); Assert.Throws<ArgumentException>(() => codec.Encode(new byte[size])); }
    [Theory] [InlineData("")] [InlineData("invalid")] [InlineData("zzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzz")]
    public void RejectsInvalidKeys(string key) => Assert.Throws<ArgumentException>(() => new PacketCodec(key));
}
