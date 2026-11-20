package com.jdt1.audiosink;
import org.junit.Test;
import static org.junit.Assert.*;
import java.nio.file.*;
import java.util.*;
public class ControlTests {
    static final String KEY="00112233445566778899aabbccddeeff";
    byte[] fixture(int type) throws Exception {return HexFormat.of().parseHex(new String(Files.readAllBytes(Paths.get("../../tests/fixtures/control-"+type+".hex")),java.nio.charset.StandardCharsets.UTF_8).trim());}
    @Test public void matchesIndependentVectors() throws Exception {
        ControlCodec codec=new ControlCodec(KEY);byte[] request=fixture(1),nonce=codec.challenge(request,request.length);
        assertNotNull(nonce);for(int i=0;i<16;i++)assertEquals((byte)i,nonce[i]);
        assertArrayEquals(fixture(2),codec.reply(nonce,UUID.fromString("11223344-5566-7788-99aa-bbccddeeff00"),"Galaxy A32",true));
        assertArrayEquals(request,codec.request(nonce));
        assertTrue(codec.matchesReply(fixture(2),nonce));
        byte[] fresh=nonce.clone(); fresh[0]^=1;
        assertFalse(codec.matchesReply(fixture(2),fresh));
        assertFalse(codec.matchesReply(request,nonce));
        byte[] tampered=fixture(2); tampered[140]^=1;
        assertFalse(codec.matchesReply(tampered,nonce));
    }
    @Test public void rejectsTamperingWrongKeyAndTruncation() throws Exception {
        byte[] request=fixture(1);ControlCodec codec=new ControlCodec(KEY);
        assertNull(new ControlCodec("00000000000000000000000000000000").challenge(request,request.length));
        for(int i=0;i<request.length;i++){byte[] bad=request.clone();bad[i]^=1;assertNull(codec.challenge(bad,bad.length));}
        for(int i=0;i<request.length;i++)assertNull(codec.challenge(request,i));
    }
    @Test public void doesNotSplitUnicodeCodepoints() throws Exception {
        byte[] reply=new ControlCodec(KEY).reply(new byte[16],UUID.randomUUID(),"a".repeat(61)+"🎵🎵",false);
        assertEquals(61,reply[37]);assertEquals(0,reply[102]);
    }
}
