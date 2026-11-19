package com.jdt1.audiosink;

import java.util.TreeMap;
import java.util.concurrent.TimeUnit;

/** Bounded reorder queue. AudioTrack's hardware clock drives take(), not network arrivals. */
public final class JitterBuffer {
    private final TreeMap<Long, byte[]> frames = new TreeMap<>();
    private final int target;
    private final long refillGraceNanos;
    private long expected = -1;
    private long highest = -1;
    private boolean primed;
    public long lost, late, trimmed, rebuffers;

    public JitterBuffer(int target) {
        this(target,20);
    }
    // Package-private policy override lets tests exercise refill behavior without
    // depending on a test runner being scheduled within the production 20 ms window.
    JitterBuffer(int target,int refillGraceMs) {
        if (target < 2 || target > 24) throw new IllegalArgumentException("Invalid buffer size");
        if (refillGraceMs < 0) throw new IllegalArgumentException("Invalid refill grace");
        this.target = target;
        refillGraceNanos=TimeUnit.MILLISECONDS.toNanos(refillGraceMs);
    }
    public synchronized void offer(long sequence, byte[] pcm) {
        if (pcm.length != PacketCodec.PCM_BYTES) throw new IllegalArgumentException("Invalid PCM size");
        if ((expected >= 0 && sequence < expected) || frames.containsKey(sequence) || (!primed && sequence <= highest)) {
            late++; return;
        }
        frames.put(sequence, pcm);
        if (frames.size() > target + 8 || (expected >= 0 && sequence - expected > target + 8)) {
            while (frames.size() > target) { highest = Math.max(highest, frames.pollFirstEntry().getKey()); trimmed++; }
            expected = frames.firstKey();
        }
        notifyAll();
    }
    public synchronized byte[] take() throws InterruptedException {
        // AudioTrack can accept a burst faster than real time while it has room.
        // A momentarily empty network queue is not yet starvation: let the next
        // packet arrive before demanding a whole new 40/80/120 ms prebuffer.
        long deadline=System.nanoTime()+refillGraceNanos;
        while (primed && frames.isEmpty()) {
            long remaining=deadline-System.nanoTime();
            if (remaining<=0) break;
            TimeUnit.NANOSECONDS.timedWait(this,remaining);
        }
        if (frames.isEmpty()) { if (primed) rebuffers++; primed = false; }
        while (!primed && frames.size() < target) wait();
        if (!primed) { expected = frames.firstKey(); primed = true; }
        byte[] pcm = frames.remove(expected);
        highest = Math.max(highest, expected++);
        if (pcm == null) {
            lost++;
            return new byte[PacketCodec.PCM_BYTES];
        }
        return pcm;
    }
    public synchronized void reset() {
        frames.clear(); expected = -1; highest = -1; primed = false;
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
