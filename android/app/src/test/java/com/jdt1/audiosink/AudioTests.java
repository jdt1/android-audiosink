package com.jdt1.audiosink;

import org.junit.Test;
import static org.junit.Assert.*;
import java.nio.file.*;
import java.util.HexFormat;
import java.util.concurrent.*;

public class AudioTests {
    private static final String KEY = "000102030405060708090a0b0c0d0e0f";
    private byte[] vector() throws Exception { return HexFormat.of().parseHex(new String(Files.readAllBytes(Paths.get("../../tests/fixtures/packet.hex")), java.nio.charset.StandardCharsets.UTF_8).trim()); }
    private byte[] pcm(int value) { byte[] data = new byte[960]; data[0]=(byte)value; return data; }
    @Test public void decodesWindowsPacket() throws Exception {
        byte[] packet = vector(); PacketCodec.Frame frame = new PacketCodec(KEY).decode(packet,packet.length);
        assertEquals(0x0102030405060708L,frame.session()); assertEquals(0,frame.sequence());
        for (int i=0;i<960;i++) assertEquals((byte)i,frame.pcm()[i]);
    }
    @Test public void rejectsTamperingAndWrongKey() throws Exception {
        byte[] packet=vector(); packet[20]^=1;
        assertThrows(Exception.class,() -> new PacketCodec(KEY).decode(packet,packet.length));
        byte[] original=vector();
        assertThrows(Exception.class,() -> new PacketCodec("ffffffffffffffffffffffffffffffff").decode(original,original.length));
        assertThrows(Exception.class,() -> new PacketCodec(KEY).decode(original,original.length-1));
        original[4]^=1;
        assertThrows(Exception.class,() -> new PacketCodec(KEY).decode(original,original.length));
    }
    @Test public void reordersAndRejectsDuplicates() throws Exception {
        JitterBuffer b=new JitterBuffer(2); b.offer(1,pcm(1)); b.offer(0,pcm(0)); b.offer(1,pcm(1));
        assertEquals(0,b.take()[0]); assertEquals(1,b.take()[0]); b.offer(0,pcm(0)); assertEquals(2,b.late);
    }
    @Test public void replacesMissingAudioWithSilence() throws Exception {
        JitterBuffer b=new JitterBuffer(2); b.offer(0,pcm(5)); b.offer(2,pcm(7));
        assertEquals(5,b.take()[0]); assertEquals(0,b.take()[0]); assertEquals(7,b.take()[0]); assertEquals(1,b.lost);
    }
    @Test public void boundsLatencyAndRecoversFromLargeGap() throws Exception {
        JitterBuffer b=new JitterBuffer(2);
        for (int i=0;i<90;i++) b.offer(i,pcm(i));
        assertTrue(b.trimmed>0); assertTrue(b.take()[0]>=60);
        b.offer(10000,pcm(99)); assertTrue(b.take()[0]>=60);
    }
    @Test public void waitsForPrebufferAndCanBeInterrupted() throws Exception {
        JitterBuffer b=new JitterBuffer(2); b.offer(0,pcm(5));
        ExecutorService pool=Executors.newSingleThreadExecutor();
        try {
            Future<byte[]> result=pool.submit(b::take);
            assertThrows(TimeoutException.class,() -> result.get(30,TimeUnit.MILLISECONDS));
            b.offer(1,pcm(6)); assertEquals(5,result.get(1,TimeUnit.SECONDS)[0]);
            b.reset(); Future<byte[]> waiting=pool.submit(b::take); assertTrue(waiting.cancel(true));
        } finally { pool.shutdownNow(); }
    }
    @Test public void rebufferDoesNotAcceptAlreadyPlayedPackets() throws Exception {
        JitterBuffer b=new JitterBuffer(2); b.offer(0,pcm(1)); b.offer(1,pcm(2)); b.take(); b.take();
        ExecutorService pool=Executors.newSingleThreadExecutor();
        try {
            Future<byte[]> next=pool.submit(b::take);
            assertThrows(TimeoutException.class,() -> next.get(30,TimeUnit.MILLISECONDS));
            assertEquals(1,b.rebuffers);
            b.offer(1,pcm(2)); assertEquals(1,b.late);
            b.offer(3,pcm(3)); b.offer(4,pcm(4)); assertEquals(3,next.get(1,TimeUnit.SECONDS)[0]);
        } finally { pool.shutdownNow(); }
    }
    @Test public void pollingPreservesPrebufferUntilReady() {
        JitterBuffer b=new JitterBuffer(2);
        assertNull(b.poll()); b.offer(0,pcm(1));
        for(int i=0;i<100;i++) assertNull(b.poll());
        b.offer(1,pcm(2));
        assertEquals(1,b.poll()[0]); assertEquals(2,b.poll()[0]);
        assertEquals(0,b.rebuffers); assertEquals(0,b.lost);
    }
    @Test public void pollingRebuffersOnceWithoutConsumingPartialRefill() {
        JitterBuffer b=new JitterBuffer(2);
        b.offer(0,pcm(1)); b.offer(1,pcm(2)); b.poll(); b.poll();
        assertNull(b.poll()); assertNull(b.poll()); assertEquals(1,b.rebuffers);
        b.offer(1,pcm(2)); assertEquals(1,b.late);
        b.offer(2,pcm(3)); assertNull(b.poll());
        b.offer(3,pcm(4)); assertEquals(3,b.poll()[0]); assertEquals(4,b.poll()[0]);
        assertEquals(0,b.lost);
    }
    @Test public void absorbsAndroidBlockingWriteBurstsWithinTheHardBound() {
        JitterBuffer b=new JitterBuffer(16);
        for(int i=0;i<48;i++) b.offer(i,pcm(i));
        assertEquals(0,b.trimmed);
        for(int i=0;i<48;i++) assertEquals(i,b.poll()[0]);
        assertEquals(0,b.lost); assertEquals(0,b.late);
    }
}
