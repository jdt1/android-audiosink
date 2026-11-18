using System.Buffers.Binary;
using System.Security.Cryptography;

namespace AudioSink;

public sealed class PacketCodec : IDisposable
{
    public const int PcmBytes = 960, PacketBytes = 992;
    private readonly AesGcm cipher;
    private readonly byte[] session;
    private uint sequence;

    public PacketCodec(string key, byte[]? sessionId = null)
    {
        if (key.Length != 32 || !key.All(Uri.IsHexDigit))
            throw new ArgumentException("Copy the 32-character pairing key from Android.");
        cipher = new AesGcm(Convert.FromHexString(key), 16);
        session = sessionId is null ? RandomNumberGenerator.GetBytes(8) : (byte[])sessionId.Clone();
        if (session.Length != 8) throw new ArgumentException("Session ID must be 8 bytes.");
    }

    public byte[] Encode(ReadOnlySpan<byte> pcm)
    {
        if (pcm.Length != PcmBytes) throw new ArgumentException("Expected 240 stereo PCM16 frames.");
        // Never reuse a nonce; reconnect before the counter wraps (about 248 days).
        if (sequence == uint.MaxValue) throw new InvalidOperationException("Reconnect to renew the audio session.");
        var packet = new byte[PacketBytes];
        "AS01"u8.CopyTo(packet);
        session.CopyTo(packet, 4);
        BinaryPrimitives.WriteUInt32BigEndian(packet.AsSpan(12, 4), sequence++);
        cipher.Encrypt(packet.AsSpan(4,12), pcm, packet.AsSpan(16,PcmBytes), packet.AsSpan(976,16), packet.AsSpan(0,16));
        return packet;
    }
    public void Dispose() => cipher.Dispose();
}
