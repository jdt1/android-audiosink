package com.jdt1.audiosink;

import org.junit.Test;
import static org.junit.Assert.*;

public class WaveformTests {
    @Test public void stereoExtremaAndPartialWritesKeepFramePosition() {
        WaveformHistory h=new WaveformHistory();
        byte[] pcm={0,64,0,(byte)128,0,(byte)192,(byte)255,127};
        h.append(pcm,0,4); h.append(pcm,4,4);
        WaveformHistory.Snapshot s=new WaveformHistory.Snapshot(); h.copyTo(s,2);
        assertEquals(2,s.written); assertEquals(1,s.count);
        assertEquals(-0.5f,s.lowL[0],0); assertEquals(0.5f,s.highL[0],0);
        assertEquals(-1,s.lowR[0],0); assertEquals(32767/32768f,s.highR[0],0);
        assertEquals(0.5f,s.peakL,0); assertEquals(1,s.peakR,0);
    }
    @Test public void ringWrapRetainsOnlyNewestBinsInChronologicalOrder() {
        WaveformHistory h=new WaveformHistory(); byte[] bin=new byte[WaveformHistory.BIN_FRAMES*4];
        for(int i=0;i<WaveformHistory.CAPACITY+9;i++) {
            for(int n=0;n<bin.length;n+=4) {bin[n]=(byte)i; bin[n+1]=(byte)(i>>8);}
            h.append(bin,0,bin.length);
        }
        WaveformHistory.Snapshot s=new WaveformHistory.Snapshot(); h.copyTo(s,0);
        assertEquals(WaveformHistory.CAPACITY,s.count); assertEquals(9,s.firstBin);
        assertEquals(9/32768f,s.lowL[0],0);
        assertEquals((WaveformHistory.CAPACITY+8)/32768f,s.highL[s.count-1],0);
        assertEquals(0,s.peakL,0); // Queued audio must not light a playback meter.
    }
    @Test public void peakWindowFollowsPlaybackHeadAndExpires() {
        WaveformHistory h=new WaveformHistory(); byte[] bin=new byte[384]; bin[1]=64;
        h.append(bin,0,bin.length); h.append(new byte[4800*4],0,4800*4);
        WaveformHistory.Snapshot s=new WaveformHistory.Snapshot();
        h.copyTo(s,96); assertEquals(0.5f,s.peakL,0);
        h.copyTo(s,4896); assertEquals(0,s.peakL,0);
    }
    @Test public void rejectsIncompleteStereoFrames() {
        WaveformHistory h=new WaveformHistory();
        assertThrows(IllegalArgumentException.class,()->h.append(new byte[8],0,3));
        assertThrows(IllegalArgumentException.class,()->h.append(new byte[8],1,4));
    }
}
