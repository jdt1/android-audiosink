using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace AudioSink;

public sealed record ReceiverIdentity(Guid Id, string Name, bool Ready, int AudioPort);

/// <summary>Authenticated liveness, separate from the unchanged AS01 audio stream.</summary>
public static class ControlCodec
{
    public const int PacketBytes = 160;
    private static readonly UTF8Encoding Utf8 = new(false, true);
    public static byte[] ParseKey(string key)
    {
        if (key.Length != 32 || !key.All(Uri.IsHexDigit)) throw new ArgumentException("Enter the 32-character pairing key from Android.");
        return Convert.FromHexString(key);
    }
    private static byte[] Tag(string key, ReadOnlySpan<byte> body)
    {
        byte[] controlKey = HMACSHA256.HashData(ParseKey(key), "AudioSink/control/v1"u8);
        try { return HMACSHA256.HashData(controlKey, body); }
        finally { CryptographicOperations.ZeroMemory(controlKey); }
    }
    public static byte[] Request(string key, ReadOnlySpan<byte> nonce)
    {
        if (nonce.Length != 16) throw new ArgumentException("A challenge is 16 random bytes.");
        byte[] packet = new byte[PacketBytes]; "ASC1"u8.CopyTo(packet); packet[4] = 1;
        nonce.CopyTo(packet.AsSpan(5)); Tag(key, packet.AsSpan(0,128)).CopyTo(packet,128); return packet;
    }
    public static bool TryRequest(string key, ReadOnlySpan<byte> packet, out byte[] nonce)
    {
        nonce = [];
        if (!Valid(key,packet,1) || packet.Slice(21,107).ContainsAnyExcept((byte)0)) return false;
        nonce = packet.Slice(5,16).ToArray(); return true;
    }
    public static byte[] Reply(string key, ReadOnlySpan<byte> nonce, ReceiverIdentity receiver)
    {
        if (nonce.Length != 16 || receiver.Id == Guid.Empty || receiver.AudioPort is < 1 or > 65535)
            throw new ArgumentException("Invalid receiver identity.");
        string name = receiver.Name;
        while (Utf8.GetByteCount(name) > 64)
            name = name[..^(char.IsLowSurrogate(name[^1]) ? 2 : 1)];
        byte[] bytes = Utf8.GetBytes(name), packet = new byte[PacketBytes];
        "ASC1"u8.CopyTo(packet); packet[4] = 2; nonce.CopyTo(packet.AsSpan(5));
        receiver.Id.TryWriteBytes(packet.AsSpan(21,16), true, out _);
        packet[37] = (byte)bytes.Length; bytes.CopyTo(packet,38); packet[102] = receiver.Ready ? (byte)1 : (byte)0;
        packet[103] = 1; BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(104,2),(ushort)receiver.AudioPort);
        Tag(key,packet.AsSpan(0,128)).CopyTo(packet,128); return packet;
    }
    public static bool TryReply(string key, ReadOnlySpan<byte> packet, ReadOnlySpan<byte> nonce, out ReceiverIdentity? receiver)
    {
        receiver = null;
        if (nonce.Length != 16 || !Valid(key,packet,2) || !CryptographicOperations.FixedTimeEquals(packet.Slice(5,16),nonce)
            || packet[37] > 64 || packet[102] > 1 || packet[103] != 1 || packet.Slice(106,22).ContainsAnyExcept((byte)0)) return false;
        Guid id = new(packet.Slice(21,16),true);
        int port = BinaryPrimitives.ReadUInt16BigEndian(packet.Slice(104,2));
        if (id == Guid.Empty || port == 0) return false;
        try { receiver = new(id,Utf8.GetString(packet.Slice(38,packet[37])),packet[102] == 1,port); return true; }
        catch (DecoderFallbackException) { return false; }
    }
    private static bool Valid(string key, ReadOnlySpan<byte> packet, byte type) => packet.Length == PacketBytes
        && packet[..4].SequenceEqual("ASC1"u8) && packet[4] == type
        && CryptographicOperations.FixedTimeEquals(Tag(key,packet[..128]),packet[128..]);
}
