package com.jdt1.audiosink;

import java.nio.ByteBuffer;
import java.nio.ByteOrder;
import java.util.Arrays;
import javax.crypto.Cipher;
import javax.crypto.spec.GCMParameterSpec;
import javax.crypto.spec.SecretKeySpec;

/** Wire format is documented in docs/protocol.md. No Android dependencies. */
public final class PacketCodec {
    public static final int PCM_BYTES = 960, PACKET_BYTES = 992;
    private final SecretKeySpec key;
    public record Frame(long session, long sequence, byte[] pcm) {}

    public PacketCodec(String hex) {
        if (hex == null || !hex.matches("[0-9a-fA-F]{32}"))
            throw new IllegalArgumentException("Pairing key must have 32 hexadecimal characters");
        byte[] bytes = new byte[16];
        for (int i = 0; i < bytes.length; i++) bytes[i] = (byte)Integer.parseInt(hex.substring(i*2, i*2+2),16);
        key = new SecretKeySpec(bytes, "AES");
    }

    public Frame decode(byte[] packet, int length) throws Exception {
        if (length != PACKET_BYTES || packet[0] != 'A' || packet[1] != 'S' || packet[2] != '0' || packet[3] != '1')
            throw new IllegalArgumentException("Invalid audio packet");
        Cipher cipher = Cipher.getInstance("AES/GCM/NoPadding");
        cipher.init(Cipher.DECRYPT_MODE, key, new GCMParameterSpec(128, Arrays.copyOfRange(packet,4,16)));
        cipher.updateAAD(packet,0,16);
        byte[] pcm = cipher.doFinal(packet,16,length-16);
        ByteBuffer header = ByteBuffer.wrap(packet).order(ByteOrder.BIG_ENDIAN);
        return new Frame(header.getLong(4), Integer.toUnsignedLong(header.getInt(12)), pcm);
    }
}
