package com.jdt1.audiosink;

import android.content.Context;
import android.graphics.*;
import android.view.View;
import java.util.Locale;

/** Live envelope and queue display. Drawing never runs on the playback thread. */
public final class MonitorView extends View {
    public static final int BG=Color.rgb(20,24,22), CARD=Color.rgb(25,31,27), INK=Color.rgb(218,227,210);
    public static final int MUTED=Color.rgb(145,162,144), CYAN=Color.rgb(163,210,137), BLUE=Color.rgb(223,187,116);
    private final Paint p=new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Typeface mono=Typeface.create("monospace",Typeface.NORMAL), sans=Typeface.create("monospace",Typeface.NORMAL);
    private final PlaybackMonitor.Snapshot s=new PlaybackMonitor.Snapshot();
    private final RectF rect=new RectF();
    private final float[] segmentsL=new float[WaveformHistory.CAPACITY*4], segmentsR=new float[WaveformHistory.CAPACITY*4];
    private boolean active;
    private long lastAccessibilityUpdate;
    private int targetMs=80;
    public void setTargetMs(int value) { targetMs=value; }
    public MonitorView(Context context) { super(context); setImportantForAccessibility(IMPORTANT_FOR_ACCESSIBILITY_YES); }
    public void update() {
        PlaybackMonitor monitor=ReceiverService.monitor;
        if (monitor!=null) monitor.sample(s);
        active=ReceiverService.running;
        if (!active) { s.networkMs=0; s.outputMs=0; s.wave.peakL=s.wave.peakR=0; }
        long now=android.os.SystemClock.elapsedRealtime();
        if (now-lastAccessibilityUpdate>2000) {
            setContentDescription(String.format(Locale.US,"Playback buffer %d milliseconds. Network %d, Android output %d. Output underruns %d. Missing packets %d. Received packets %d.",s.networkMs+s.outputMs,s.networkMs,s.outputMs,s.underruns,s.lost,s.packets));
            lastAccessibilityUpdate=now;
        }
        invalidate();
    }
    @Override protected void onMeasure(int widthSpec,int heightSpec) { setMeasuredDimension(MeasureSpec.getSize(widthSpec),Math.round(390*getResources().getDisplayMetrics().density)); }
    private void text(Canvas c,String value,float x,float y,float size,int color,boolean mono) {
        p.setColor(color); p.setTextSize(size); p.setTypeface(mono?this.mono:sans); c.drawText(value,x,y,p);
    }
    private void line(Canvas c,float x,float y,float endX,float endY,int color,float width) {
        p.setColor(color); p.setStrokeWidth(width); c.drawLine(x,y,endX,endY,p);
    }
    private void box(Canvas c,float x,float y,float w,float h,int color,float radius) {
        p.setColor(color); rect.set(x,y,x+w,y+h); c.drawRoundRect(rect,2,2,p);
    }
    public static String db(float peak) { return peak<0.0000316f ? "−∞" : String.format(Locale.US,"%.1f",20*Math.log10(peak)); }
    @Override protected void onDraw(Canvas canvas) {
        super.onDraw(canvas);
        float density=getResources().getDisplayMetrics().density;
        canvas.save(); canvas.scale(density,density);
        float w=getWidth()/density, left=18, right=w-18, plotLeft=34, plotRight=w-18;
        box(canvas,0,0,w,192,CARD,2);
        border(canvas,w,0,192);
        text(canvas,"01 / OUTPUT WAVEFORM",left,26,11,MUTED,false);
        text(canvas,"pre-fader / auto scale",left,45,9,MUTED,true);
        int futureMs=targetMs*2;
        float pixelsPerFrame=(plotRight-plotLeft)/(48f*(1000+futureMs));
        float cursor=plotLeft+48000*pixelsPerFrame;
        float futureEnd=Math.min(plotRight,cursor+Math.max(0,s.wave.written-s.played)*pixelsPerFrame);
        if(active) box(canvas,cursor,59,Math.max(0,futureEnd-cursor),82,Color.rgb(43,55,38),0);
        for(int ms=-1000;ms<=futureMs;ms+=200) {
            float x=cursor+ms*48*pixelsPerFrame;
            line(canvas,x,59,x,141,Color.rgb(43,51,43),1);
        }
        line(canvas,plotLeft,79,plotRight,79,Color.rgb(61,72,57),1);
        line(canvas,plotLeft,121,plotRight,121,Color.rgb(61,72,57),1);
        text(canvas,"L",14,83,10,CYAN,true); text(canvas,"R",14,125,10,BLUE,true);
        float max=0.03f;
        for(int i=0;i<s.wave.count;i++) {
            float x=cursor+((s.wave.firstBin+i)*WaveformHistory.BIN_FRAMES-s.played)*pixelsPerFrame;
            if(x<plotLeft || x>plotRight) continue;
            max=Math.max(max,Math.max(Math.max(Math.abs(s.wave.lowL[i]),Math.abs(s.wave.highL[i])),Math.max(Math.abs(s.wave.lowR[i]),Math.abs(s.wave.highR[i]))));
        }
        canvas.save(); canvas.clipRect(plotLeft,59,plotRight,141);
        int coordinates=0;
        for(int i=0;i<s.wave.count;i++) {
            float x=cursor+((s.wave.firstBin+i)*WaveformHistory.BIN_FRAMES-s.played)*pixelsPerFrame;
            if(x<plotLeft || x>plotRight) continue;
            segmentsL[coordinates]=segmentsR[coordinates]=x;
            segmentsL[coordinates+1]=79-s.wave.highL[i]/max*17;
            segmentsR[coordinates+1]=121-s.wave.highR[i]/max*17;
            segmentsL[coordinates+2]=segmentsR[coordinates+2]=x;
            segmentsL[coordinates+3]=79-s.wave.lowL[i]/max*17;
            segmentsR[coordinates+3]=121-s.wave.lowR[i]/max*17;
            coordinates+=4;
        }
        p.setStrokeWidth(1.1f); p.setColor(active?CYAN:MUTED); canvas.drawLines(segmentsL,0,coordinates,p);
        p.setColor(active?BLUE:MUTED); canvas.drawLines(segmentsR,0,coordinates,p);
        canvas.restore();
        line(canvas,cursor,55,cursor,145,INK,1.2f);
        box(canvas,cursor-3,53,6,4,INK,1);
        text(canvas,"−1 s",plotLeft,160,9,MUTED,true);
        text(canvas,"0",cursor-10,160,9,INK,true);
        text(canvas,"+"+futureMs,plotRight-23,160,9,MUTED,true);
        text(canvas,active?"History / playhead / queued audio":"Start listening to monitor audio",left,181,10,MUTED,false);

        box(canvas,0,202,w,76,CARD,2);
        border(canvas,w,202,76);
        text(canvas,"02 / PEAK LEVEL",left,222,10,MUTED,false);
        text(canvas,"dBFS · 100 ms",right-105,222,10,MUTED,true);
        meter(canvas,"L",s.wave.peakL,236,w,CYAN);
        meter(canvas,"R",s.wave.peakR,260,w,BLUE);

        box(canvas,0,288,w,102,CARD,2);
        border(canvas,w,288,102);
        text(canvas,"03 / BUFFER",left,309,10,MUTED,false);
        text(canvas,Integer.toString(s.networkMs+s.outputMs),left,340,24,INK,true);
        text(canvas,"ms",left+62,340,12,MUTED,true);
        text(canvas,"NETWORK",w*0.43f,309,9,CYAN,false);
        text(canvas,s.networkMs+" ms",w*0.43f,337,15,INK,true);
        text(canvas,"ANDROID",w*0.73f,309,9,BLUE,false);
        text(canvas,s.outputMs+" ms",w*0.73f,337,15,INK,true);
        float range=Math.max(300,s.networkMs+s.outputMs), full=w-36;
        box(canvas,left,354,full,5,Color.rgb(49,59,46),2);
        box(canvas,left,354,full*s.networkMs/range,5,CYAN,2);
        box(canvas,left+full*s.networkMs/range,354,full*s.outputMs/range,5,BLUE,2);
        text(canvas,"Queue estimate · excludes device / DAC latency",left,377,9,MUTED,false);
        canvas.restore();
    }
    private void border(Canvas c,float w,float y,float height) {
        p.setColor(Color.rgb(66,78,61)); p.setStyle(Paint.Style.STROKE); p.setStrokeWidth(1);
        rect.set(0.5f,y+0.5f,w-0.5f,y+height-0.5f); c.drawRect(rect,p); p.setStyle(Paint.Style.FILL);
    }
    private void meter(Canvas c,String name,float peak,float y,float w,int color) {
        text(c,name,18,y+8,10,color,true);
        float fill=Math.max(0,Math.min(1,(20*(float)Math.log10(Math.max(0.000001,peak))+60)/60));
        float width=w-112;
        box(c,36,y,width,7,Color.rgb(49,59,46),2);
        box(c,36,y,width*fill,7,peak>=0.99f?Color.rgb(255,140,110):color,2);
        text(c,db(peak),w-65,y+8,12,INK,true);
    }
}
