package com.jdt1.audiosink;

import org.junit.Test;
import static org.junit.Assert.*;

public class ClockTests {
    private long sequence, sample;
    private byte[] tone() {
        byte[] pcm=new byte[960];
        for(int i=0;i<pcm.length;i+=4) {
            int value=(int)Math.round(12000*Math.sin(2*Math.PI*440*sample++/48000));
            pcm[i]=(byte)value; pcm[i+1]=(byte)(value>>8);
            pcm[i+2]=(byte)-value; pcm[i+3]=(byte)((-value)>>8);
        }
        return pcm;
    }
    private void offer(JitterBuffer queue) throws Exception {queue.offerReliable(sequence++,tone());}
    private void simulate(double sourceRatio) throws Exception {
        sequence=sample=0;
        JitterBuffer queue=new JitterBuffer(80); ClockedPcm clock=new ClockedPcm(queue);
        for(int i=0;i<80;i++) offer(queue);
        double arrivals=0; int min=400,max=0, previous=0; boolean first=true;
        for(int block=0;block<180*200;block++) {
            byte[] pcm=clock.render();
            for(int i=0;i<pcm.length;i+=4) {
                int left=(short)((pcm[i]&255)|(pcm[i+1]<<8)), right=(short)((pcm[i+2]&255)|(pcm[i+3]<<8));
                assertTrue("Stereo channels stay aligned",Math.abs(left+right)<=1);
                if(!first) assertTrue("No packet-boundary discontinuity",Math.abs(left-previous)<710);
                previous=left; first=false;
            }
            arrivals+=sourceRatio;
            while(arrivals>=1) {offer(queue); arrivals--;}
            if(block>=120*200) {min=Math.min(min,queue.queued()); max=Math.max(max,queue.queued());}
        }
        assertEquals(0,queue.lost); assertEquals(0,queue.trimmed); assertEquals(0,queue.rebuffers);
        assertTrue("Queue converges instead of growing/draining: "+min+".."+max,max-min<=4);
        assertEquals(sourceRatio,clock.ratio(),0.00015);
    }
    @Test public void followsFasterSourceWithoutDroppingPackets() throws Exception {simulate(1.001);}
    @Test public void followsSlowerSourceWithoutRebuffering() throws Exception {simulate(0.999);}
    @Test public void absorbsRetransmissionPauseAndBurst() throws Exception {
        JitterBuffer queue=new JitterBuffer(80); ClockedPcm clock=new ClockedPcm(queue);
        for(int i=0;i<100;i++) offer(queue);
        for(int i=0;i<40;i++) clock.render(); // 200 ms network pause.
        for(int i=0;i<40;i++) offer(queue); // Retransmitted in a burst, in order.
        for(int i=0;i<1000;i++) {clock.render(); offer(queue);}
        assertEquals(0,queue.lost); assertEquals(0,queue.trimmed); assertEquals(0,queue.rebuffers);
    }
    @Test public void resetDoesNotPlayBufferedAudioFromPreviousSession() throws Exception {
        JitterBuffer queue=new JitterBuffer(2); ClockedPcm clock=new ClockedPcm(queue);
        offer(queue); offer(queue); clock.render(); queue.reset();
        assertArrayEquals(new byte[960],clock.render());
    }
}
