package com.jdt1.audiosink;

import java.io.*;
import java.net.*;
import java.security.SecureRandom;
import java.util.UUID;
import java.util.function.BooleanSupplier;

/** One authenticated music stream, bounded by the consumer's queue backpressure. */
public final class ReliableReceiver implements AutoCloseable {
    public interface Sink {
        void begin();
        void frame(PacketCodec.Frame frame) throws Exception;
        void end();
    }
    private final ServerSocket listener;
    private volatile Socket client;
    private volatile boolean closed;
    public ReliableReceiver(int port) throws IOException {
        listener=new ServerSocket(); listener.setReuseAddress(true);
        listener.bind(new InetSocketAddress(port),1);
    }
    int port() {return listener.getLocalPort();}
    public void run(String key,UUID identity,String name,BooleanSupplier ready,Sink sink) throws Exception {
        ControlCodec control=new ControlCodec(key);
        PacketCodec codec=new PacketCodec(key);
        while(!closed) {
            boolean claimed=false;
            try(Socket connection=listener.accept()) {
                client=connection;
                if(closed) return;
                connection.setTcpNoDelay(true); connection.setReceiveBufferSize(8192); connection.setSoTimeout(2000);
                InputStream input=connection.getInputStream(); OutputStream output=connection.getOutputStream();
                byte[] request=readRecord(input,ControlCodec.PACKET_BYTES,false);
                if(request==null) continue;
                byte[] nonce=control.challenge(request,request.length);
                if(nonce==null || !ready.getAsBoolean()) continue;
                output.write(control.reply(nonce,identity,name,true));
                byte[] serverNonce=new byte[16]; new SecureRandom().nextBytes(serverNonce);
                output.write(control.request(serverNonce)); output.flush();
                byte[] proof=readRecord(input,ControlCodec.PACKET_BYTES,false);
                if(proof==null || !control.matchesReply(proof,serverNonce)) continue;
                sink.begin(); claimed=true;
                long session=0, expected=0; boolean first=true;
                while(!closed) {
                    byte[] header=readRecord(input,4,true);
                    if(header==null) break;
                    boolean heartbeat=ControlCodec.isControl(header,header.length);
                    byte[] record=new byte[heartbeat?ControlCodec.PACKET_BYTES:PacketCodec.PACKET_BYTES];
                    System.arraycopy(header,0,record,0,4);
                    byte[] body=readRecord(input,record.length-4,false);
                    if(body==null) throw new EOFException("Truncated stream record");
                    System.arraycopy(body,0,record,4,body.length);
                    if(heartbeat) {
                        byte[] challenge=control.challenge(record,record.length);
                        if(challenge==null) throw new IOException("Invalid keep-alive");
                        output.write(control.reply(challenge,identity,name,ready.getAsBoolean())); output.flush();
                        continue;
                    }
                    PacketCodec.Frame frame=codec.decode(record,record.length);
                    if(first) {session=frame.session(); expected=frame.sequence(); first=false;}
                    if(frame.session()!=session || frame.sequence()!=expected++) throw new IOException("Discontinuous reliable stream");
                    sink.frame(frame);
                }
            } catch(InterruptedException e) {Thread.currentThread().interrupt(); return;}
              catch(Exception e) {if(closed) return; /* Bad clients cannot stop the listening service. */}
            finally {client=null; if(claimed) sink.end();}
        }
    }
    /** TCP read boundaries are unrelated to audio records. EOF mid-record is an error. */
    static byte[] readRecord(InputStream input,int size,boolean allowIdle) throws IOException {
        byte[] result=new byte[size]; int offset=0;
        long started=allowIdle?0:System.nanoTime();
        long idleStarted=System.nanoTime();
        while(offset<size) {
            if(started!=0 && System.nanoTime()-started>2_000_000_000L) throw new SocketTimeoutException("Record deadline exceeded");
            int count;
            try {count=input.read(result,offset,size-offset);}
            catch(SocketTimeoutException e) {
                if(offset==0 && allowIdle && System.nanoTime()-idleStarted<5_000_000_000L) continue;
                throw e;
            }
            if(count<0) {if(offset==0) return null; throw new EOFException("Truncated audio record");}
            if(count==0) continue;
            if(started==0) started=System.nanoTime();
            offset+=count;
        }
        return result;
    }
    @Override public void close() {
        closed=true;
        try {listener.close();} catch(IOException ignored) {}
        Socket current=client; if(current!=null) try {current.close();} catch(IOException ignored) {}
    }
}
