package com.jdt1.audiosink;

import java.util.TreeMap;

/** Bounded reorder queue. AudioTrack's hardware clock drives poll(), not network arrivals. */
public final class JitterBuffer {
    private static final int MAX_BACKLOG_PACKETS=64; // 320 ms, including Android's bursty blocking writes.
    private final TreeMap<Long, byte[]> frames = new TreeMap<>();
    private final int target;
    private long expected = -1;
    private long highest = -1;
    private boolean primed;
    private long generation;
    public long lost, late, trimmed, rebuffers;

    public JitterBuffer(int target) {
        if (target < 2 || target > 160) throw new IllegalArgumentException("Invalid buffer size");
        this.target = target;
    }
    public synchronized void offer(long sequence, byte[] pcm) {
        if (pcm.length != PacketCodec.PCM_BYTES) throw new IllegalArgumentException("Invalid PCM size");
        if ((expected >= 0 && sequence < expected) || frames.containsKey(sequence) || (!primed && sequence <= highest)) {
            late++; return;
        }
        frames.put(sequence, pcm);
        int limit=Math.max(MAX_BACKLOG_PACKETS,target*2);
        if (frames.size() > limit || (expected >= 0 && sequence - expected > limit)) {
            while (frames.size() > target) { highest = Math.max(highest, frames.pollFirstEntry().getKey()); trimmed++; }
            expected = frames.firstKey();
        }
        notifyAll();
    }
    public synchronized byte[] take() throws InterruptedException {
        byte[] pcm;
        while ((pcm=poll())==null) wait();
        return pcm;
    }
    public synchronized void offerReliable(long sequence,byte[] pcm) throws InterruptedException {
        while(frames.size()>=400) wait(); // Two seconds; TCP applies upstream backpressure.
        if(pcm.length!=PacketCodec.PCM_BYTES) throw new IllegalArgumentException("Invalid PCM size");
        frames.put(sequence,pcm); notifyAll();
    }
    public synchronized int queued() {return frames.size();}
    public int target() {return target;}
    public synchronized long generation() {return generation;}
    /** AudioTrack-paced consumer: null means keep the output clock running with silence. */
    public synchronized byte[] poll() {
        if (frames.isEmpty()) { if (primed) rebuffers++; primed = false; }
        if (!primed && frames.size() < target) return null;
        if (!primed) { expected = frames.firstKey(); primed = true; }
        byte[] pcm = frames.remove(expected);
        notifyAll();
        highest = Math.max(highest, expected++);
        if (pcm == null) {
            lost++;
            return new byte[PacketCodec.PCM_BYTES];
        }
        return pcm;
    }
    public synchronized void reset() {
        frames.clear(); expected = -1; highest = -1; primed = false; generation++; notifyAll();
    }
    public synchronized String statistics() {
        return "Buffer: " + (frames.size()*5) + " ms | lost: " + lost + " | late: " + late + " | trimmed: " + trimmed;
    }
    public synchronized void copyTo(PlaybackMonitor.Snapshot s) {
        s.networkMs=frames.size()*5; s.targetMs=target*5;
        s.lost=lost; s.late=late; s.trimmed=trimmed;
        s.rebuffers=rebuffers;
    }
}
