package com.jdt1.audiosink;

import android.Manifest;
import android.app.*;
import android.content.*;
import android.content.res.ColorStateList;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.os.*;
import android.view.*;
import android.widget.*;
import java.net.*;
import java.security.SecureRandom;
import java.util.*;

@android.annotation.SuppressLint("SetTextI18n") // Prototype UI is English-only.
public class MainActivity extends Activity {
    private final Handler handler=new Handler(Looper.getMainLooper());
    private TextView stateLabel, detail, gainLabel, diagnostics;
    private Button start;
    private final Button[] buffers=new Button[3];
    private MonitorView monitorView;
    private int target=80, refreshCount;
    private long lastDraw;
    private String lastState="";
    private int lastTarget=-1;
    private long rateTime, ratePackets;
    private double packetsPerSecond;
    private PlaybackMonitor rateMonitor;
    private final PlaybackMonitor.Snapshot snapshot=new PlaybackMonitor.Snapshot();
    private final Runnable refresh=new Runnable() {
        public void run() {
            long now=SystemClock.elapsedRealtime();
            if(now-lastDraw>=50) {
            lastDraw=now;
            monitorView.update();
            if(refreshCount++%5==0) refreshLabels();
            }
            monitorView.postOnAnimation(this);
        }
    };
    public static String pairingKey(Context context) {
        var prefs=context.getSharedPreferences("pairing",MODE_PRIVATE);
        String key=prefs.getString("key",null);
        if(key==null) {
            byte[] bytes=new byte[16]; new SecureRandom().nextBytes(bytes);
            StringBuilder hex=new StringBuilder();
            for(byte b:bytes) hex.append(String.format("%02x",b&255));
            key=hex.toString(); prefs.edit().putString("key",key).apply();
        }
        return key;
    }
    @Override public void onCreate(Bundle state) {
        super.onCreate(state);
        setVolumeControlStream(android.media.AudioManager.STREAM_MUSIC);
        getWindow().setStatusBarColor(MonitorView.BG); getWindow().setNavigationBarColor(MonitorView.BG);
        target=getPreferences(MODE_PRIVATE).getInt("music-buffer",80);
        if(ReceiverService.running && ReceiverService.monitor!=null) {
            ReceiverService.monitor.sample(snapshot); target=snapshot.targetMs/5;
        }
        LinearLayout content=column(); content.setPadding(dp(16),dp(14),dp(16),dp(16));
        content.setOnApplyWindowInsetsListener((view,insets)-> {
            view.setPadding(dp(16),dp(10)+insets.getSystemWindowInsetTop(),dp(16),dp(16)+insets.getSystemWindowInsetBottom()); return insets;
        });
        ScrollView scroll=new ScrollView(this); scroll.setFillViewport(true); scroll.setBackgroundColor(MonitorView.BG); scroll.addView(content); setContentView(scroll);
        LinearLayout header=row(); content.addView(header);
        TextView brand=label("JDT / AUDIO",11,MonitorView.CYAN); brand.setLetterSpacing(0.04f);
        header.addView(brand,new LinearLayout.LayoutParams(0,dp(32),1));
        Button connection=button("Connection",v->connectionDialog()); header.addView(connection,new LinearLayout.LayoutParams(dp(112),dp(34)));
        TextView title=label("audio_sink",25,MonitorView.INK); title.setTypeface(Typeface.create("monospace",Typeface.BOLD)); content.addView(title);
        stateLabel=label("●  OFFLINE     /     48 kHz · 16 bit · Stereo",11,MonitorView.MUTED); add(content,stateLabel,30,0);
        monitorView=new MonitorView(this); add(content,monitorView,390,4);
        detail=label("",10,MonitorView.MUTED); detail.setTypeface(Typeface.MONOSPACE); add(content,detail,38,5);
        diagnostics=label("",10,MonitorView.MUTED); diagnostics.setPadding(dp(10),dp(4),dp(10),dp(4));
        diagnostics.setBackground(background(MonitorView.CARD,2)); add(content,diagnostics,54,0);
        LinearLayout controls=column(); controls.setPadding(dp(12),dp(8),dp(12),dp(8)); controls.setBackground(background(MonitorView.CARD,16)); add(content,controls,-2,0);
        LinearLayout gainRow=row(); controls.addView(gainRow);
        gainRow.addView(label("RECEIVER GAIN",10,MonitorView.MUTED),new LinearLayout.LayoutParams(0,dp(24),1));
        gainLabel=label("",12,MonitorView.INK); gainRow.addView(gainLabel); updateGain();
        SeekBar volume=new SeekBar(this); volume.setMax(100); volume.setProgress(Math.round(ReceiverService.volume*100));
        volume.setContentDescription("Receiver gain"); volume.setProgressTintList(ColorStateList.valueOf(MonitorView.CYAN)); volume.setThumbTintList(ColorStateList.valueOf(MonitorView.CYAN));
        add(controls,volume,36,0);
        volume.setOnSeekBarChangeListener(new SeekBar.OnSeekBarChangeListener() {
            public void onProgressChanged(SeekBar bar,int value,boolean user) { if(user) {ReceiverService.volume=value/100f; updateGain();} }
            public void onStartTrackingTouch(SeekBar bar) {} public void onStopTrackingTouch(SeekBar bar) {}
        });
        add(controls,label("NETWORK TARGET / STOP TO CHANGE",9,MonitorView.MUTED),24,4);
        LinearLayout presets=row(); controls.addView(presets);
        for(int i=0;i<3;i++) {
            final int packets=new int[]{40,80,160}[i];
            buffers[i]=button((packets*5)+" ms",v->{target=packets; getPreferences(MODE_PRIVATE).edit().putInt("music-buffer",target).apply(); refreshLabels();});
            LinearLayout.LayoutParams lp=new LinearLayout.LayoutParams(0,dp(38),1); if(i>0) lp.leftMargin=dp(8); presets.addView(buffers[i],lp);
        }
        start=button("Start listening",v->{
            Intent intent=new Intent(this,ReceiverService.class);
            if(ReceiverService.running) stopService(intent);
            else { intent.putExtra("buffer",target); startForegroundService(intent); }
            handler.postDelayed(this::refreshLabels,150);
        });
        start.setTextSize(14); add(content,start,46,10);
        add(content,label("LAN / AES-GCM / PCM48",9,MonitorView.MUTED),18,6);
        if(Build.VERSION.SDK_INT>=33 && checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS)!=android.content.pm.PackageManager.PERMISSION_GRANTED)
            requestPermissions(new String[]{Manifest.permission.POST_NOTIFICATIONS},1);
        refreshLabels();
    }
    private void updateGain() { gainLabel.setText(MonitorView.db(ReceiverService.volume)+" dB"); }
    private void refreshLabels() {
        boolean running=ReceiverService.running;
        String state=running?(ReceiverService.status.startsWith("Receiving")?"LIVE":"LISTENING"):"OFFLINE";
        if(!state.equals(lastState) || target!=lastTarget) {
        stateLabel.setText("["+state+"]  48 kHz / 16 bit / 2 ch"); stateLabel.setTextColor(running?MonitorView.CYAN:MonitorView.MUTED);
        start.setText(running?"Stop listening":"Start listening"); start.setTextColor(running?MonitorView.INK:MonitorView.BG);
        start.setBackground(background(running?0xff364332:MonitorView.CYAN,12));
        for(int i=0;i<3;i++) {
            boolean selected=target==new int[]{40,80,160}[i]; buffers[i].setEnabled(!running);
            buffers[i].setTextColor(selected?MonitorView.CYAN:MonitorView.MUTED); buffers[i].setBackground(background(selected?0xff394a32:0xff252e23,8));
        }
        lastState=state; lastTarget=target;
        monitorView.setTargetMs(target*5);
        }
        PlaybackMonitor current=ReceiverService.monitor;
        if(current!=null) current.sample(snapshot);
        long now=SystemClock.elapsedRealtime();
        if(current!=rateMonitor) { rateMonitor=current; rateTime=now; ratePackets=snapshot.packets; packetsPerSecond=0; }
        if(now-rateTime>=1000) {
            packetsPerSecond=running?(snapshot.packets-ratePackets)*1000.0/(now-rateTime):0;
            ratePackets=snapshot.packets; rateTime=now;
            String metrics=String.format(Locale.US,"RX %,d  REJECT %,d  REBUF %,d\n%3.0f pkt/s  %4.2f Mbit/s %s\nTARGET %d ms  CLOCK %+.0f ppm",snapshot.packets,snapshot.rejected,snapshot.rebuffers,packetsPerSecond,packetsPerSecond*PacketCodec.PACKET_BYTES*8/1000000,current==null?"waiting":current.transport,target*5,current==null?0:current.clockPpm);
            if(!metrics.contentEquals(diagnostics.getText())) diagnostics.setText(metrics);
        }
        String details="XRUN "+snapshot.underruns+"   LOST "+snapshot.lost+"   LATE "+snapshot.late+"   TRIM "+snapshot.trimmed+"\n"+ReceiverService.status;
        if(!details.contentEquals(detail.getText())) detail.setText(details);
    }
    private void connectionDialog() {
        LinearLayout panel=column(); panel.setPadding(dp(24),dp(12),dp(24),dp(12));
        TextView address=label(addresses()+"\nTCP/UDP 40100 · Same LAN as your PC",14,MonitorView.INK); panel.addView(address);
        add(panel,label("Enter this address and pairing key in the Windows sender. The key is hidden from the monitor.",13,MonitorView.MUTED),-2,14);
        TextView key=label("•••• •••• •••• ••••",14,MonitorView.CYAN); key.setTypeface(Typeface.MONOSPACE); key.setTextIsSelectable(true); add(panel,key,-2,14);
        add(panel,button("Reveal pairing key",v->key.setText(pairingKey(this))),44,8);
        add(panel,button("Copy pairing key",v->{((ClipboardManager)getSystemService(CLIPBOARD_SERVICE)).setPrimaryClip(ClipData.newPlainText("Audio Sink pairing key",pairingKey(this))); Toast.makeText(this,"Pairing key copied",Toast.LENGTH_SHORT).show();}),44,8);
        Button renew=button("Create new key",v->new AlertDialog.Builder(this).setTitle("Replace pairing key?").setMessage("The Windows sender will need the new key.").setNegativeButton("Cancel",null).setPositiveButton("Replace",(d,which)->{
            if(ReceiverService.running) return;
            getSharedPreferences("pairing",MODE_PRIVATE).edit().remove("key").apply(); pairingKey(this); key.setText("New key created · tap Reveal");
        }).show()); renew.setEnabled(!ReceiverService.running); add(panel,renew,44,8);
        add(panel,label("Packets "+snapshot.packets+" · Rejected "+snapshot.rejected+"\nAndroid buffer capacity "+snapshot.capacityMs+" ms\nXRUN = output underruns · TRIM = dropped backlog",11,MonitorView.MUTED),-2,14);
        new AlertDialog.Builder(this).setTitle("Connection").setView(panel).setPositiveButton("Done",null).show();
    }
    private String addresses() {
        StringBuilder result=new StringBuilder();
        try { for(NetworkInterface nic:Collections.list(NetworkInterface.getNetworkInterfaces())) {
            if(!nic.isUp()||nic.isLoopback()) continue;
            for(InetAddress ip:Collections.list(nic.getInetAddresses())) if(ip instanceof Inet4Address&&!ip.isLoopbackAddress()) {if(result.length()>0)result.append('\n'); result.append(ip.getHostAddress());}
        }} catch(Exception ignored) { }
        return result.length()==0?"Connect to Wi-Fi to show an address":result.toString();
    }
    private int dp(int value) { return Math.round(value*getResources().getDisplayMetrics().density); }
    private LinearLayout column() {LinearLayout v=new LinearLayout(this); v.setOrientation(LinearLayout.VERTICAL); return v;}
    private LinearLayout row() {LinearLayout v=new LinearLayout(this); v.setGravity(Gravity.CENTER_VERTICAL); return v;}
    private GradientDrawable background(int color,int radius) {GradientDrawable d=new GradientDrawable(); d.setColor(color); d.setCornerRadius(dp(2)); d.setStroke(dp(1),0xff46513d); return d;}
    private TextView label(String text,int size,int color) {TextView v=new TextView(this); v.setText(text); v.setTextSize(size); v.setTypeface(Typeface.MONOSPACE); v.setTextColor(color); v.setGravity(Gravity.CENTER_VERTICAL); return v;}
    private Button button(String text,View.OnClickListener listener) {Button b=new Button(this); b.setText(text); b.setTypeface(Typeface.MONOSPACE); b.setAllCaps(false); b.setTextSize(11); b.setTextColor(MonitorView.INK); b.setPadding(dp(8),0,dp(8),0); b.setMinHeight(0); b.setMinimumHeight(0); b.setBackground(background(0xff303b2b,8)); b.setOnClickListener(listener); return b;}
    private void add(LinearLayout parent,View child,int height,int top) {LinearLayout.LayoutParams lp=new LinearLayout.LayoutParams(-1,height<0?height:dp(height)); lp.topMargin=dp(top); parent.addView(child,lp);}
    @Override protected void onResume() {super.onResume(); monitorView.postOnAnimation(refresh);}
    @Override protected void onPause() {monitorView.removeCallbacks(refresh); super.onPause();}
}
