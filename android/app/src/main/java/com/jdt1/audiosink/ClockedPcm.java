package com.jdt1.audiosink;

import java.util.Arrays;

/** Stereo linear interpolation with a slowly adjusted source/output clock ratio. */
public final class ClockedPcm {
    private final JitterBuffer queue;
    private final byte[] output=new byte[PacketCodec.PCM_BYTES];
    private byte[] packet;
    private int offset, left, right, nextLeft, nextRight;
    private boolean initialized;
    private long generation=-1;
    private double phase, average, ratio=1;
    public ClockedPcm(JitterBuffer queue) {this.queue=queue; average=queue.target();}
    public double ratio() {return ratio;}
    private boolean next() {
        if(packet==null || offset==packet.length) {packet=queue.poll(); offset=0;}
        if(packet==null) return false;
        nextLeft=(short)((packet[offset]&255) | (packet[offset+1]<<8));
        nextRight=(short)((packet[offset+2]&255) | (packet[offset+3]<<8));
        offset+=4; return true;
    }
    public byte[] render() {
        long current=queue.generation();
        if(current!=generation) {
            generation=current; packet=null; initialized=false; phase=0; ratio=1; average=queue.target();
        }
        average+=(queue.queued()-average)*0.005; // One-second smoothing at 200 output blocks/s.
        double desired=1+Math.max(-0.005,Math.min(0.005,(average-queue.target())*0.0001));
        ratio+=Math.max(-0.000005,Math.min(0.000005,desired-ratio));
        if(!initialized) {
            if(!next()) {Arrays.fill(output,(byte)0); return output;}
            left=nextLeft; right=nextRight;
            if(!next()) {Arrays.fill(output,(byte)0); return output;}
            initialized=true;
            ratio=1; average=queue.target();
        }
        for(int index=0;index<output.length;index+=4) {
            int l=(int)Math.round(left+(nextLeft-left)*phase), r=(int)Math.round(right+(nextRight-right)*phase);
            output[index]=(byte)l; output[index+1]=(byte)(l>>8);
            output[index+2]=(byte)r; output[index+3]=(byte)(r>>8);
            phase+=ratio;
            while(phase>=1) {
                left=nextLeft; right=nextRight; phase-=1;
                if(!next()) {
                    Arrays.fill(output,index+4,output.length,(byte)0);
                    initialized=false; phase=0; ratio=1; average=queue.target();
                    return output;
                }
            }
        }
        return output;
    }
}
