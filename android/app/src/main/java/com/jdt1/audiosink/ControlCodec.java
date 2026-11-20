package com.jdt1.audiosink;

import java.nio.ByteBuffer;
import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.util.Arrays;
import java.util.UUID;
import javax.crypto.Mac;
import javax.crypto.spec.SecretKeySpec;

/** Authenticated presence challenges. Does not claim, reset or change the audio session. */
public final class ControlCodec {
    public static final int PACKET_BYTES=160;
    private final byte[] controlKey;
    public ControlCodec(String key) throws Exception {
        if (key.length()!=32 || !key.matches("[0-9a-fA-F]{32}")) throw new IllegalArgumentException("Invalid pairing key");
        byte[] raw=new byte[16];
        for(int i=0;i<16;i++) raw[i]=(byte)Integer.parseInt(key.substring(i*2,i*2+2),16);
        controlKey=mac(raw,"AudioSink/control/v1".getBytes(StandardCharsets.US_ASCII));
        Arrays.fill(raw,(byte)0);
    }
    private static byte[] mac(byte[] key,byte[] data) throws Exception {
        Mac hmac=Mac.getInstance("HmacSHA256"); hmac.init(new SecretKeySpec(key,"HmacSHA256")); return hmac.doFinal(data);
    }
    public static boolean isControl(byte[] packet,int length) {
        return length>=4 && packet[0]=='A' && packet[1]=='S' && packet[2]=='C' && packet[3]=='1';
    }
    public byte[] challenge(byte[] packet,int length) throws Exception {
        if(length!=PACKET_BYTES || !isControl(packet,length) || packet[4]!=1) return null;
        if(!MessageDigest.isEqual(mac(controlKey,Arrays.copyOf(packet,128)),Arrays.copyOfRange(packet,128,160))) return null;
        for(int i=21;i<128;i++) if(packet[i]!=0) return null;
        return Arrays.copyOfRange(packet,5,21);
    }
    public byte[] reply(byte[] nonce,UUID id,String name,boolean ready) throws Exception {
        if(nonce.length!=16) throw new IllegalArgumentException("Invalid challenge");
        while(name.getBytes(StandardCharsets.UTF_8).length>64) name=name.substring(0,name.offsetByCodePoints(name.length(),-1));
        byte[] utf8=name.getBytes(StandardCharsets.UTF_8), result=new byte[PACKET_BYTES];
        ByteBuffer b=ByteBuffer.wrap(result); b.put(new byte[]{'A','S','C','1',2}); b.put(nonce);
        b.putLong(id.getMostSignificantBits()); b.putLong(id.getLeastSignificantBits()); b.put((byte)utf8.length); b.put(utf8);
        result[102]=(byte)(ready?1:0); result[103]=1; b.position(104); b.putShort((short)40100);
        System.arraycopy(mac(controlKey,Arrays.copyOf(result,128)),0,result,128,32); return result;
    }
    public byte[] request(byte[] nonce) throws Exception {
        if(nonce.length!=16) throw new IllegalArgumentException("Invalid challenge");
        byte[] result=new byte[PACKET_BYTES];
        System.arraycopy(new byte[]{'A','S','C','1',1},0,result,0,5);
        System.arraycopy(nonce,0,result,5,16);
        System.arraycopy(mac(controlKey,Arrays.copyOf(result,128)),0,result,128,32);
        return result;
    }
    public boolean matchesReply(byte[] packet,byte[] nonce) throws Exception {
        if(packet.length!=PACKET_BYTES || nonce.length!=16 || (packet[37]&255)>64
            || (packet[102]&255)>1 || packet[103]!=1 || (packet[104]==0 && packet[105]==0)) return false;
        boolean identity=false; for(int i=21;i<37;i++) identity|=packet[i]!=0;
        if(!identity) return false;
        for(int i=106;i<128;i++) if(packet[i]!=0) return false;
        return isControl(packet,packet.length) && packet[4]==2
            && MessageDigest.isEqual(Arrays.copyOfRange(packet,5,21),nonce)
            && MessageDigest.isEqual(mac(controlKey,Arrays.copyOf(packet,128)),Arrays.copyOfRange(packet,128,160));
    }
}
