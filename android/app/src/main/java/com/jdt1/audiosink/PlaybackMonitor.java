package com.jdt1.audiosink;

import android.media.AudioTrack;

/** UI-side sampling only; the audio thread never waits for a draw or a UI callback. */
public final class PlaybackMonitor {
    public final WaveformHistory history = new WaveformHistory();
    private AudioTrack track;
    private long headBase, lastHead;
    private long lastProgress;
    public volatile long packets, rejected, maxArrivalGapMs, reliableConnections;
    public volatile double clockPpm;
    public volatile String transport="waiting";
    public final JitterBuffer jitter;
    public PlaybackMonitor(JitterBuffer jitter) { this.jitter=jitter; }
    public synchronized void attach(AudioTrack value) { track=value; }
    public synchronized void detach() { track=null; }
    public static final class Snapshot {
        public final WaveformHistory.Snapshot wave = new WaveformHistory.Snapshot();
        public long played, packets, rejected, lost, late, trimmed, rebuffers;
        public int networkMs, outputMs, capacityMs, underruns, targetMs;
        public boolean playing;
    }
    public synchronized void sample(Snapshot s) {
        s.playing=track!=null && track.getPlayState()==AudioTrack.PLAYSTATE_PLAYING && ReceiverService.running;
        if (track!=null) {
            long head=Integer.toUnsignedLong(track.getPlaybackHeadPosition());
            if (head!=lastHead) lastProgress=android.os.SystemClock.elapsedRealtime();
            if (head<lastHead) headBase+=1L<<32;
            lastHead=head; s.played=headBase+head;
            s.underruns=track.getUnderrunCount(); s.capacityMs=track.getBufferSizeInFrames()/48;
        }
        history.copyTo(s.wave,s.played);
        if (!s.playing || android.os.SystemClock.elapsedRealtime()-lastProgress>100) s.wave.peakL=s.wave.peakR=0;
        s.outputMs=s.playing ? (int)Math.max(0,(s.wave.written-s.played)/48) : 0;
        s.packets=packets; s.rejected=rejected;
        jitter.copyTo(s);
    }
}
