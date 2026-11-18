package com.jdt1.audiosink;

import android.Manifest;
import android.app.Activity;
import android.content.*;
import android.os.*;
import android.view.View;
import android.widget.*;
import java.net.*;
import java.security.SecureRandom;
import java.util.Collections;

@android.annotation.SuppressLint("SetTextI18n") // The prototype UI is English-only.
public class MainActivity extends Activity {
    private final Handler handler = new Handler(Looper.getMainLooper());
    private TextView status, keyLabel, address;
    private Button start, renew;
    private Spinner buffer;
    private final Runnable refresh = new Runnable() {
        public void run() {
            status.setText(ReceiverService.status + "\n" + ReceiverService.stats);
            start.setText(ReceiverService.running ? "Stop listening" : "Start listening");
            renew.setEnabled(!ReceiverService.running);
            buffer.setEnabled(!ReceiverService.running);
            address.setText(addresses());
            handler.postDelayed(this, 1000);
        }
    };
    public static String pairingKey(Context context) {
        var prefs = context.getSharedPreferences("pairing", MODE_PRIVATE);
        String key = prefs.getString("key", null);
        if (key == null) {
            byte[] bytes = new byte[16]; new SecureRandom().nextBytes(bytes);
            StringBuilder hex = new StringBuilder();
            for (byte b : bytes) hex.append(String.format("%02x", b & 255));
            key = hex.toString(); prefs.edit().putString("key", key).apply();
        }
        return key;
    }
    @Override public void onCreate(Bundle state) {
        super.onCreate(state);
        LinearLayout content = new LinearLayout(this); content.setOrientation(LinearLayout.VERTICAL);
        int pad = (int)(24 * getResources().getDisplayMetrics().density);
        content.setPadding(pad,pad,pad,pad);
        // Keep controls clear of system bars on Android 15 edge-to-edge windows.
        content.setOnApplyWindowInsetsListener((view, insets) -> {
            view.setPadding(pad, pad + insets.getSystemWindowInsetTop(), pad, pad + insets.getSystemWindowInsetBottom());
            return insets;
        });
        ScrollView scroll = new ScrollView(this); scroll.addView(content); setContentView(scroll);
        label(content,"Audio Sink",28);
        label(content,"Play Windows audio on this phone over Wi-Fi or LAN.",16);
        address = label(content,addresses(),18);
        buffer = new Spinner(this);
        buffer.setAdapter(new ArrayAdapter<>(this,android.R.layout.simple_spinner_dropdown_item,new String[]{"40 ms — low delay","80 ms — music / Wi-Fi","120 ms — uneven Wi-Fi"}));
        buffer.setSelection(1);
        start = button(content,"Start listening",v -> {
            Intent intent = new Intent(this,ReceiverService.class);
            if (ReceiverService.running) stopService(intent);
            else { intent.putExtra("buffer",new int[]{8,16,24}[buffer.getSelectedItemPosition()]); startForegroundService(intent); }
        });
        status = label(content,"Stopped",16);
        label(content,"Pairing key — copy this into the Windows sender",14);
        keyLabel = label(content,pairingKey(this),18); keyLabel.setTextIsSelectable(true);
        button(content,"Copy pairing key",v -> ((ClipboardManager)getSystemService(CLIPBOARD_SERVICE)).setPrimaryClip(ClipData.newPlainText("Audio Sink pairing key",pairingKey(this))));
        renew = button(content,"Create new pairing key",v -> {
            getSharedPreferences("pairing",MODE_PRIVATE).edit().remove("key").apply();
            keyLabel.setText(pairingKey(this));
        });
        label(content,"Playback buffer",14);
        content.addView(buffer);
        label(content,"Receiver volume",14);
        SeekBar volume = new SeekBar(this); volume.setMax(100); volume.setProgress(Math.round(ReceiverService.volume*100)); content.addView(volume);
        volume.setOnSeekBarChangeListener(new SeekBar.OnSeekBarChangeListener() {
            public void onProgressChanged(SeekBar bar,int value,boolean user) { ReceiverService.volume=value/100f; }
            public void onStartTrackingTouch(SeekBar bar) {} public void onStopTrackingTouch(SeekBar bar) {}
        });
        label(content,"Use the same local network as your PC. Select the phone's IP address in the Windows sender. UDP port 40100. Start playback on the PC after starting the receiver.",14);
        if (Build.VERSION.SDK_INT >= 33 && checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) != android.content.pm.PackageManager.PERMISSION_GRANTED)
            requestPermissions(new String[]{Manifest.permission.POST_NOTIFICATIONS},1);
    }
    private TextView label(LinearLayout parent,String text,int size) {
        TextView v = new TextView(this); v.setText(text); v.setTextSize(size); v.setPadding(0,12,0,12); parent.addView(v); return v;
    }
    private Button button(LinearLayout parent,String text,View.OnClickListener listener) {
        Button b = new Button(this); b.setText(text); b.setOnClickListener(listener); parent.addView(b); return b;
    }
    private String addresses() {
        StringBuilder text = new StringBuilder("Phone address:\n");
        try {
            for (NetworkInterface nic : Collections.list(NetworkInterface.getNetworkInterfaces())) {
                if (!nic.isUp() || nic.isLoopback()) continue;
                for (InetAddress ip : Collections.list(nic.getInetAddresses()))
                    if (ip instanceof Inet4Address && !ip.isLoopbackAddress()) text.append(ip.getHostAddress()).append("  ("+nic.getName()+")\n");
            }
        } catch (Exception e) { text.append("Connect to Wi-Fi to show an address"); }
        return text.toString().trim();
    }
    @Override protected void onResume() { super.onResume(); handler.post(refresh); }
    @Override protected void onPause() { handler.removeCallbacks(refresh); super.onPause(); }
}
