package com.jdt1.audiosink;

/** Fixed-memory stereo envelope of PCM accepted by AudioTrack; no audio recording. */
public final class WaveformHistory {
    public static final int BIN_FRAMES = 96, CAPACITY = 1024;
    private final float[] lowL = new float[CAPACITY], highL = new float[CAPACITY];
    private final float[] lowR = new float[CAPACITY], highR = new float[CAPACITY];
    private long written;
    public static final class Snapshot {
        public final float[] lowL = new float[CAPACITY], highL = new float[CAPACITY];
        public final float[] lowR = new float[CAPACITY], highR = new float[CAPACITY];
        public long firstBin, written;
        public int count;
        public float peakL, peakR;
    }
    public synchronized void append(byte[] pcm, int offset, int length) {
        if (offset < 0 || length < 0 || offset > pcm.length-length || offset%4 != 0 || length%4 != 0)
            throw new IllegalArgumentException("Stereo frame alignment required");
        for (int end=offset+length; offset<end; offset+=4) {
            float l=(short)((pcm[offset]&255)|(pcm[offset+1]<<8))/32768f;
            float r=(short)((pcm[offset+2]&255)|(pcm[offset+3]<<8))/32768f;
            int slot=(int)((written/BIN_FRAMES)%CAPACITY);
            if (written%BIN_FRAMES==0) { lowL[slot]=highL[slot]=l; lowR[slot]=highR[slot]=r; }
            else { lowL[slot]=Math.min(lowL[slot],l); highL[slot]=Math.max(highL[slot],l);
                lowR[slot]=Math.min(lowR[slot],r); highR[slot]=Math.max(highR[slot],r); }
            written++;
        }
    }
    public synchronized void copyTo(Snapshot s, long played) {
        long bins=(written+BIN_FRAMES-1)/BIN_FRAMES;
        s.count=(int)Math.min(CAPACITY,bins); s.firstBin=bins-s.count; s.written=written;
        s.peakL=s.peakR=0;
        for (int i=0;i<s.count;i++) {
            long bin=s.firstBin+i; int slot=(int)(bin%CAPACITY);
            s.lowL[i]=lowL[slot]; s.highL[i]=highL[slot]; s.lowR[i]=lowR[slot]; s.highR[i]=highR[slot];
            // Peak of the last 100 ms at the playback head, before receiver gain.
            if (bin*BIN_FRAMES<played && (bin+1)*BIN_FRAMES>played-4800) {
                s.peakL=Math.max(s.peakL,Math.max(Math.abs(lowL[slot]),Math.abs(highL[slot])));
                s.peakR=Math.max(s.peakR,Math.max(Math.abs(lowR[slot]),Math.abs(highR[slot])));
            }
        }
    }
}
