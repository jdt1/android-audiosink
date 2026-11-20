package com.jdt1.audiosink;

import android.app.*;
import android.content.*;
import android.media.*;
import android.net.wifi.WifiManager;
import android.os.*;
import java.net.*;

public class ReceiverService extends Service {
    public static volatile boolean running;
    public static volatile String status = "Stopped", stats = "";
    public static volatile float volume = 0.5f;
    public static volatile PlaybackMonitor monitor;
    private PlaybackMonitor telemetry;
    private volatile boolean stopping;
    private volatile boolean audioReady;
    private DatagramSocket socket;
    private ReliableReceiver reliableReceiver;
    private volatile boolean reliableActive;
    private final Object streamLock=new Object();
    private long lastArrival;
    private java.util.UUID identity;
    private String pairingKey;
    private Thread receiver, reliableThread, player;
    private JitterBuffer jitter;
    private PowerManager.WakeLock wakeLock;
    private WifiManager.WifiLock wifiLock;
    private AudioManager audioManager;
    private AudioFocusRequest focus;

    @android.annotation.SuppressLint("WakelockTimeout") // Lifetime is the visible, user-started foreground playback service; released in onDestroy.
    @Override public int onStartCommand(Intent intent,int flags,int startId) {
        if (intent != null && "stop".equals(intent.getAction())) { stopSelf(); return START_NOT_STICKY; }
        if (running) return START_NOT_STICKY;
        NotificationManager manager = getSystemService(NotificationManager.class);
        manager.createNotificationChannel(new NotificationChannel("audio","Audio playback",NotificationManager.IMPORTANCE_LOW));
        PendingIntent open = PendingIntent.getActivity(this,0,new Intent(this,MainActivity.class),PendingIntent.FLAG_IMMUTABLE);
        PendingIntent stop = PendingIntent.getService(this,1,new Intent(this,ReceiverService.class).setAction("stop"),PendingIntent.FLAG_IMMUTABLE);
        startForeground(1,new Notification.Builder(this,"audio").setContentTitle("Audio Sink")
            .setContentText("Listening for paired Windows audio").setSmallIcon(com.jdt1.audiosink.R.drawable.ic_audio_notification)
            .setContentIntent(open).addAction(new Notification.Action.Builder(null,"Stop",stop).build()).setOngoing(true).build());
        stopping = false; running = true; status = "Starting receiver";
        jitter = new JitterBuffer(intent == null ? 80 : intent.getIntExtra("buffer",80));
        telemetry = new PlaybackMonitor(jitter); monitor=telemetry;
        pairingKey=MainActivity.pairingKey(this);
        var prefs=getSharedPreferences("pairing",MODE_PRIVATE);
        String deviceId=prefs.getString("device-id",null);
        if(deviceId==null) {deviceId=java.util.UUID.randomUUID().toString(); prefs.edit().putString("device-id",deviceId).apply();}
        identity=java.util.UUID.fromString(deviceId);
        AudioAttributes attrs = new AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_MEDIA).setContentType(AudioAttributes.CONTENT_TYPE_MUSIC).build();
        audioManager = getSystemService(AudioManager.class);
        focus = new AudioFocusRequest.Builder(AudioManager.AUDIOFOCUS_GAIN).setAudioAttributes(attrs)
            .setOnAudioFocusChangeListener(change -> {
                if (change < 0) { status = "Stopped: another app needs audio. Tap Start to resume."; stopSelf(); }
            }).build();
        if (audioManager.requestAudioFocus(focus) != AudioManager.AUDIOFOCUS_REQUEST_GRANTED) {
            status = "Audio focus unavailable. Tap Start to retry."; stopSelf(); return START_NOT_STICKY;
        }
        wakeLock = getSystemService(PowerManager.class).newWakeLock(PowerManager.PARTIAL_WAKE_LOCK,"audiosink:playback"); wakeLock.acquire();
        WifiManager wifi = (WifiManager)getApplicationContext().getSystemService(WIFI_SERVICE);
        if (wifi != null) { wifiLock = wifi.createWifiLock(WifiManager.WIFI_MODE_FULL_HIGH_PERF,"audiosink:wifi"); wifiLock.acquire(); }
        receiver = new Thread(this::receive,"audio-network"); receiver.start();
        reliableThread = new Thread(this::receiveReliable,"audio-reliable-network"); reliableThread.start();
        player = new Thread(() -> play(attrs),"audio-playback"); player.start();
        return START_NOT_STICKY;
    }
    private void receive() {
        long activeSession = 0, lastReceived = 0, received = 0, rejected = 0;
        SocketAddress peer = null;
        try (DatagramSocket udp = new DatagramSocket(40100)) {
            socket = udp;
            if (stopping) return;
            udp.setSoTimeout(500); udp.setReceiveBufferSize(PacketCodec.PACKET_BYTES * 64);
            PacketCodec codec = new PacketCodec(pairingKey);
            ControlCodec control = new ControlCodec(pairingKey);
            byte[] data = new byte[2048];
            status = "Listening on TCP/UDP 40100";
            while (!stopping) {
                DatagramPacket packet = new DatagramPacket(data,data.length);
                try { udp.receive(packet); }
                catch (SocketTimeoutException e) {
                    if (!reliableActive && SystemClock.elapsedRealtime()-lastReceived > 2000) status="Waiting for Windows audio";
                    stats = "Packets: " + received + " | rejected: " + rejected + "\n" + jitter.statistics();
                    continue;
                }
                PacketCodec.Frame frame;
                if (ControlCodec.isControl(data,packet.getLength())) {
                    byte[] nonce=control.challenge(data,packet.getLength());
                    if (nonce!=null) {
                        byte[] reply=control.reply(nonce,identity,Build.MANUFACTURER+" "+Build.MODEL,audioReady && !stopping);
                        udp.send(new DatagramPacket(reply,reply.length,packet.getSocketAddress()));
                    }
                    continue;
                }
                if(reliableActive) continue;
                try { frame = codec.decode(data,packet.getLength()); }
                catch (Exception invalid) { telemetry.rejected=++rejected; continue; }
                synchronized(streamLock) {
                if(reliableActive) continue;
                long now = SystemClock.elapsedRealtime();
                if (peer == null || (frame.session() != activeSession && now-lastReceived > 2000)) {
                    peer = packet.getSocketAddress(); activeSession = frame.session(); lastReceived=0; jitter.reset();
                }
                if (!peer.equals(packet.getSocketAddress()) || activeSession != frame.session()) { telemetry.rejected=++rejected; continue; }
                lastReceived = now; jitter.offer(frame.sequence(),frame.pcm()); received++;
                accepted("UDP");
                if (received % 100 == 0) {
                    status = "Receiving from " + packet.getAddress().getHostAddress();
                    stats = "Packets: " + received + " | rejected: " + rejected + "\n" + jitter.statistics();
                }
                }
            }
        } catch (Exception e) { if (!stopping) fail("Network",e); }
    }
    private synchronized void accepted(String transport) {
        long now=SystemClock.elapsedRealtime();
        if(lastArrival!=0) telemetry.maxArrivalGapMs=Math.max(telemetry.maxArrivalGapMs,now-lastArrival);
        lastArrival=now; telemetry.packets++; telemetry.transport=transport;
    }
    private void receiveReliable() {
        try(ReliableReceiver server=new ReliableReceiver(40100)) {
            reliableReceiver=server;
            if(stopping) return;
            server.run(pairingKey,identity,Build.MANUFACTURER+" "+Build.MODEL,
                ()->audioReady && !stopping,new ReliableReceiver.Sink() {
                    public void begin() {synchronized(streamLock) {reliableActive=true; jitter.reset(); lastArrival=0; telemetry.reliableConnections++;}}
                    public void frame(PacketCodec.Frame frame) throws Exception {
                        jitter.offerReliable(frame.sequence(),frame.pcm()); accepted("TCP");
                        status="Receiving reliable music";
                    }
                    public void end() {synchronized(streamLock) {reliableActive=false;}}
                });
        } catch(Exception e) {if(!stopping) fail("Reliable network",e);}
    }
    private void play(AudioAttributes attrs) {
        android.os.Process.setThreadPriority(android.os.Process.THREAD_PRIORITY_AUDIO);
        AudioTrack track = null;
        try {
            int min = AudioTrack.getMinBufferSize(48000,AudioFormat.CHANNEL_OUT_STEREO,AudioFormat.ENCODING_PCM_16BIT);
            track = new AudioTrack.Builder().setAudioAttributes(attrs)
                .setAudioFormat(new AudioFormat.Builder().setSampleRate(48000).setChannelMask(AudioFormat.CHANNEL_OUT_STEREO).setEncoding(AudioFormat.ENCODING_PCM_16BIT).build())
                .setTransferMode(AudioTrack.MODE_STREAM).setBufferSizeInBytes(Math.max(min*2,PacketCodec.PCM_BYTES*100))
                .setPerformanceMode(AudioTrack.PERFORMANCE_MODE_NONE).build();
            if (track.getState() != AudioTrack.STATE_INITIALIZED) throw new IllegalStateException("Audio output could not be opened");
            telemetry.attach(track);
            audioReady = true;
            boolean started = false;
            int primedFrames = 0;
            // Leave room for one complete packet so a blocking prefill write cannot
            // wait for playback that has not started yet. Music favors reserve over latency.
            int startFrames = Math.max(240,track.getBufferSizeInFrames()-240);
            ClockedPcm clock=new ClockedPcm(jitter);
            float appliedVolume=Float.NaN;
            while (!stopping) {
                // Never let a network wait drain AudioTrack. Idle/prebuffer silence
                // keeps write() paced by the hardware clock and preserves the network reserve.
                byte[] pcm = clock.render();
                telemetry.clockPpm=(clock.ratio()-1)*1000000;
                float requestedVolume=volume;
                if (requestedVolume!=appliedVolume) { track.setVolume(requestedVolume); appliedVolume=requestedVolume; }
                int offset = 0;
                while (offset < pcm.length && !stopping) {
                    int written = track.write(pcm,offset,pcm.length-offset,AudioTrack.WRITE_BLOCKING);
                    if (written <= 0) throw new IllegalStateException("AudioTrack write failed: " + written);
                    telemetry.history.append(pcm,offset,written);
                    offset += written;
                }
                if (!started) {
                    primedFrames += offset/4;
                    if (primedFrames>=startFrames) { track.play(); started = true; }
                }
            }
        } catch (Exception e) { if (!stopping) fail("Playback",e); }
        finally { audioReady=false; telemetry.detach(); if (track != null) { track.pause(); track.flush(); track.release(); } }
    }
    private void fail(String stage,Exception e) { status = stage + ": " + e.getMessage(); stopSelf(); }
    @Override public void onDestroy() {
        stopping = true;
        if (socket != null) socket.close();
        if (reliableReceiver != null) reliableReceiver.close();
        if (receiver != null) receiver.interrupt();
        if (reliableThread != null) reliableThread.interrupt();
        if (player != null) player.interrupt();
        if (focus != null && audioManager != null) audioManager.abandonAudioFocusRequest(focus);
        if (wifiLock != null && wifiLock.isHeld()) wifiLock.release();
        if (wakeLock != null && wakeLock.isHeld()) wakeLock.release();
        running = false; if (status.startsWith("Receiving") || status.startsWith("Listening") || status.startsWith("Waiting")) status="Stopped";
        stopForeground(STOP_FOREGROUND_REMOVE); super.onDestroy();
    }
    @Override public IBinder onBind(Intent intent) { return null; }
    @Override protected void dump(java.io.FileDescriptor fd,java.io.PrintWriter writer,String[] args) {
        PlaybackMonitor current=telemetry;
        if (current==null) { writer.println("AudioSink: no playback monitor"); return; }
        PlaybackMonitor.Snapshot snapshot=new PlaybackMonitor.Snapshot();
        current.sample(snapshot);
        writer.println("AudioSink: running="+running+" ready="+audioReady+" playing="+snapshot.playing
            +" packets="+snapshot.packets+" rejected="+snapshot.rejected+" underruns="+snapshot.underruns
            +" lost="+snapshot.lost+" late="+snapshot.late+" trimmed="+snapshot.trimmed+" rebuffers="+snapshot.rebuffers
            +" networkMs="+snapshot.networkMs+" outputMs="+snapshot.outputMs+" capacityMs="+snapshot.capacityMs
            +" maxArrivalGapMs="+current.maxArrivalGapMs+" transport="+current.transport
            +" clockPpm="+Math.round(current.clockPpm)+" connections="+current.reliableConnections);
    }
}
