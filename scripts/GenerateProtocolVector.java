import java.nio.*;
import java.nio.file.*;
import java.util.*;
import javax.crypto.*;
import javax.crypto.spec.*;

/** Run from repository root: java scripts/GenerateProtocolVector.java */
class GenerateProtocolVector {
    public static void main(String[] args) throws Exception {
        byte[] header=HexFormat.of().parseHex("41533031010203040506070800000000");
        byte[] pcm=new byte[960]; for(int i=0;i<pcm.length;i++) pcm[i]=(byte)i;
        Cipher cipher=Cipher.getInstance("AES/GCM/NoPadding");
        cipher.init(Cipher.ENCRYPT_MODE,new SecretKeySpec(HexFormat.of().parseHex("000102030405060708090a0b0c0d0e0f"),"AES"),new GCMParameterSpec(128,Arrays.copyOfRange(header,4,16)));
        cipher.updateAAD(header);
        byte[] packet=ByteBuffer.allocate(992).put(header).put(cipher.doFinal(pcm)).array();
        Path output=Path.of("tests/fixtures/packet.hex"); Files.createDirectories(output.getParent());
        Files.writeString(output,HexFormat.of().formatHex(packet)+"\n");
        System.out.println("Wrote "+output+" (test key only)");
    }
}
