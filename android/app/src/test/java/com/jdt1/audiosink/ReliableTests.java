package com.jdt1.audiosink;

import org.junit.Test;
import static org.junit.Assert.*;
import java.io.*;
import java.nio.file.*;
import java.util.*;
import java.util.concurrent.*;
import java.net.*;

public class ReliableTests {
    private byte[] fixture(String name) throws Exception {
        return HexFormat.of().parseHex(new String(Files.readAllBytes(Paths.get("../../tests/fixtures/"+name+".hex")),java.nio.charset.StandardCharsets.US_ASCII).trim());
    }
    @Test public void serverRejectsStaleProofThenAcceptsAuthenticatedFragmentedAudio() throws Exception {
        String key="000102030405060708090a0b0c0d0e0f";
        ControlCodec control=new ControlCodec(key);
        CountDownLatch received=new CountDownLatch(1);
        java.util.concurrent.atomic.AtomicInteger claims=new java.util.concurrent.atomic.AtomicInteger();
        ExecutorService executor=Executors.newSingleThreadExecutor();
        try(ReliableReceiver server=new ReliableReceiver(0)) {
            Future<?> worker=executor.submit(()-> {
                server.run(key,UUID.randomUUID(),"Test receiver",()->true,new ReliableReceiver.Sink() {
                    public void begin() {claims.incrementAndGet();}
                    public void frame(PacketCodec.Frame frame) {assertEquals(0,frame.sequence()); received.countDown();}
                    public void end() {}
                }); return null;
            });
            for(boolean valid:new boolean[]{false,true}) {
                try(Socket socket=new Socket("127.0.0.1",server.port())) {
                    socket.setSoTimeout(8000);
                    OutputStream output=socket.getOutputStream(); InputStream input=socket.getInputStream();
                    byte[] clientNonce=new byte[16]; output.write(control.request(clientNonce));
                    assertTrue(control.matchesReply(ReliableReceiver.readRecord(input,160,false),clientNonce));
                    byte[] challenge=ReliableReceiver.readRecord(input,160,false);
                    byte[] serverNonce=control.challenge(challenge,challenge.length); assertNotNull(serverNonce);
                    if(!valid) serverNonce[0]^=1;
                    output.write(control.reply(serverNonce,UUID.randomUUID(),"Windows",true)); output.flush();
                    if(!valid) {assertEquals(-1,input.read()); assertEquals(0,claims.get());}
                    else {
                        output.write(control.request(clientNonce)); output.flush();
                        assertTrue(control.matchesReply(ReliableReceiver.readRecord(input,160,false),clientNonce));
                        byte[] packet=fixture("packet");
                        for(int i=0;i<packet.length;i+=7) output.write(packet,i,Math.min(7,packet.length-i));
                        output.flush(); assertTrue(received.await(2,TimeUnit.SECONDS));
                        assertEquals(1,claims.get());
                        // A vanished owner must not hold the single stream forever.
                        assertEquals(-1,input.read());
                    }
                }
            }
            server.close(); worker.get(3,TimeUnit.SECONDS);
        } finally {executor.shutdownNow();}
    }
    @Test public void matchesIndependentMutualAuthenticationProof() throws Exception {
        ControlCodec codec=new ControlCodec(ControlTests.KEY);
        byte[] challenge=fixture("reliable-challenge");
        byte[] proof=fixture("reliable-proof");
        byte[] nonce=codec.challenge(challenge,challenge.length);
        assertArrayEquals(challenge,codec.request(nonce));
        assertTrue(codec.matchesReply(proof,nonce));
        assertArrayEquals(proof,codec.reply(nonce,UUID.fromString("22334455-6677-8899-aabb-ccddeeff0011"),"Windows",true));
        nonce[0]^=1; assertFalse(codec.matchesReply(proof,nonce));
    }
    @Test public void reconstructsFragmentedAndCoalescedRecordsAndRejectsTruncation() throws Exception {
        byte[] packet=fixture("packet");
        byte[] stream=new byte[packet.length*2]; System.arraycopy(packet,0,stream,0,packet.length); System.arraycopy(packet,0,stream,packet.length,packet.length);
        InputStream fragmented=new FilterInputStream(new ByteArrayInputStream(stream)) {
            @Override public int read(byte[] data,int offset,int length) throws IOException {return super.read(data,offset,Math.min(length,7));}
        };
        assertArrayEquals(packet,ReliableReceiver.readRecord(fragmented,packet.length,true));
        assertArrayEquals(packet,ReliableReceiver.readRecord(fragmented,packet.length,true));
        assertNull(ReliableReceiver.readRecord(fragmented,packet.length,true));
        assertThrows(EOFException.class,()->ReliableReceiver.readRecord(new ByteArrayInputStream(Arrays.copyOf(packet,991)),992,true));
    }
    @Test public void idleTimeoutDoesNotDiscardTheNextCompleteRecord() throws Exception {
        byte[] packet=fixture("packet");
        InputStream delayed=new FilterInputStream(new ByteArrayInputStream(packet)) {
            int calls;
            @Override public int read(byte[] data,int offset,int length) throws IOException {
                if(calls++<2) throw new SocketTimeoutException();
                return super.read(data,offset,length);
            }
        };
        assertArrayEquals(packet,ReliableReceiver.readRecord(delayed,992,true));
        InputStream partial=new FilterInputStream(new ByteArrayInputStream(packet)) {
            int calls;
            @Override public int read(byte[] data,int offset,int length) throws IOException {
                if(calls++>0) throw new SocketTimeoutException();
                return super.read(data,offset,7);
            }
        };
        assertThrows(SocketTimeoutException.class,()->ReliableReceiver.readRecord(partial,992,true));
    }
    @Test public void reliableQueueBackpressuresInsteadOfDroppingAndCanBeInterrupted() throws Exception {
        JitterBuffer queue=new JitterBuffer(80);
        for(int i=0;i<400;i++) queue.offerReliable(i,new byte[960]);
        ExecutorService executor=Executors.newSingleThreadExecutor();
        try {
            Future<?> blocked=executor.submit(()->{queue.offerReliable(400,new byte[960]); return null;});
            assertThrows(TimeoutException.class,()->blocked.get(30,TimeUnit.MILLISECONDS));
            assertEquals(400,queue.queued()); assertEquals(0,queue.trimmed);
            queue.poll(); blocked.get(1,TimeUnit.SECONDS);
            Future<?> interrupted=executor.submit(()->{queue.offerReliable(401,new byte[960]); return null;});
            assertThrows(TimeoutException.class,()->interrupted.get(30,TimeUnit.MILLISECONDS));
            assertTrue(interrupted.cancel(true));
        } finally {executor.shutdownNow();}
    }
}
