# Setup

For the current patchbay with saved pairings and temporary per-phone outputs, use
[Windows phone outputs](windows-patchbay.md). The manual cable/sender instructions
below describe the **v0.2 legacy release**, including its buffer presets and UDP
monitor labels. The current v0.4 receiver uses 200/400/800 ms presets and TCP music;
follow the current guide when using matching v0.4 apps.

## Windows sound output

1. Download **VAC Lite** from [Virtual Audio Cable](https://vac.muzychenko.net/en/download.htm).
   Its vendor permits free use in a private home environment not associated with income
   generation. The Lite driver supports one cable, stereo, 48 kHz and 16-bit audio.
   Do not select the Trial edition, which adds voice reminders.
2. Extract it, run its installer as administrator and follow the vendor's reboot instructions.
   The project does not bundle, install or modify this third-party driver.
3. Open **Settings → System → Sound**. Make the cable's playback endpoint
   (usually **Line 1 (Virtual Audio Cable)**) the default output.
   You can rename the endpoint **Android Audio Sink** in Windows.
4. In the classic Sound panel, set both cable endpoints to stereo, 16 bit, 48000 Hz
   where configurable. Do not enable **Listen to this device**.
5. Set the default communications output to the same endpoint if calls should also
   play on the phone. Apps with an explicit output override need that setting changed once.

The standard Windows audio engine mixes ordinary shared-mode applications before
the cable receives audio. VAC Lite has one driver client per direction, so avoid
exclusive/KS clients competing with the Windows engine or additional capture programs.
This combination still needs verification against the installed VAC Lite driver.

VB-CABLE can also be selected if already installed: Windows plays to **CABLE Input**;
the sender captures **CABLE Output**. It is donationware with a payment expectation
if useful, so the default instructions use VAC Lite's explicit free home-use terms.
See [VB-Audio's licensing page](https://vb-audio.com/Services/licensing.htm).

## Android

1. Sideload the APK from this repository's release page. Grant installation permission
   to the browser/file manager when Android asks.
2. Open **Audio Sink** and allow notifications so the playback controls remain visible.
3. Connect to the same LAN as Windows. Prefer a reliable 5 GHz Wi-Fi connection when available.
4. Choose **80 ms**. Tap **Start listening** while the app is visible.
5. Open **Connection**. Copy the phone IP address and 32-character pairing key into the Windows app.
   When multiple addresses appear, use the address on the same LAN as the PC.
6. Leave the receiver running. It uses the current Android media output, such as the
   phone speaker or wired headphones. Bluetooth adds its own delay.

The app requests no microphone access. Android media volume and the app's receiver
volume both affect loudness. The receiver starts at 50% gain. Stop listening from
the app or notification when finished; the service keeps the CPU/Wi-Fi awake while active.
Calls or another app taking audio focus stop this prototype; tap Start to resume.

If Samsung suspends playback with the screen off, inspect the app's battery setting
and remove it from Sleeping/Deep sleeping apps. Exact Samsung menus and battery
behaviour must be verified on the A32; no phone settings have been changed by this project.

## Monitor

The green L and amber R traces are actual stereo PCM envelopes before receiver gain.
The waveform automatically scales vertically for visibility; the dBFS peak meters
remain absolute. The cursor follows Android's playback head. History spans exactly
one second; the future window is twice the selected network target (80 ms target
means +160 ms). Future waveform represents audio already written to Android, not
packets still waiting in the network queue.

- **NETWORK / ANDROID**: currently queued milliseconds, not measured end-to-end delay.
- **XRUN**: Android output-buffer underrun occurrences, including deliberate sender stops.
- **LOST / LATE / TRIM**: missing packet slots replaced with silence, stale/duplicate packets,
  and excess backlog discarded to bound delay. Counts are packets, each representing 5 ms.
- **RX / REJECT / REBUF**: accepted packets, rejected authentication/session packets,
  and times an already primed network queue emptied and needed to prebuffer again.
  The output clock continues with silence while waiting for a new prebuffer.
  REBUF can rise during normal flow while Android still has queued audio; it is not a dropout counter.
- **pkt/s / Mbit/s UDP**: accepted packet rate and UDP payload bitrate over about one second;
  IP, UDP and link-layer overhead are excluded. Typical continuous PCM is 200 pkt/s, 1.59 Mbit/s.
- **TARGET / OUT CAP**: chosen network target and Android's actual output-buffer capacity.

Counters reset when listening restarts. The sample peak window is 100 ms with 2 ms
envelope resolution. Neither auto-scaled waveform height nor receiver gain changes
the pre-fader dBFS reading. Gain is shown in dB; Android media volume is independent.

## Windows sender

1. Extract the Windows ZIP to a local folder. Keep its files together and run
   `AudioSink.Windows.exe`. The self-contained download does not require a separate .NET installation.
2. Enter the phone's IPv4 address and pairing key.
3. Select the virtual cable's **Input** source, then **Start streaming**.
4. Start music playback. Android should report **Receiving from…**, with increasing
   packet counters. Windows reports sent packets, not confirmed reception.

Closing the sender stops streaming. Host and key are currently entered each launch;
they are not stored on Windows. Android keeps its random key in private app storage
and excludes it from backup. Stop listening before creating a new key.

## Troubleshooting

| Symptom | Check |
|---|---|
| Windows has no Android output | Install the virtual cable; the sender alone does not create a Windows endpoint. |
| No devices after driver installation | Restart if required and click Refresh devices. |
| Android waits for audio | Correct phone IP/key, listening enabled, and music playing on the selected source. |
| Windows sends zero packets in Mirror mode | WASAPI loopback usually emits no packets while its source is silent. |
| Receiver rejects packets | Re-copy the key after stopping/restarting the sender. |
| Phone receives nothing despite sent packets | Allow outbound UDP 40100 to the phone, check VPN routing and Wi-Fi client isolation. No public port forwarding is needed. |
| Input cannot be opened | Check Windows microphone privacy permission for desktop apps; Windows treats cable capture as an input. Close exclusive users of the cable. |
| Crackles or gaps | Try 120 ms buffer, improve Wi-Fi, inspect lost/trimmed counters. |
| Silence after changing sound device | Stop and restart the sender; it uses the explicitly selected endpoint. |
| Reconnection waits | A different sender session is accepted after two seconds without the previous session's packets. |

## Compatibility

The intended route is `Windows apps → default cable output → sender → LAN → Android media output`.
This covers ordinary WASAPI shared-mode, DirectSound and MME applications through the
Windows audio engine. The virtual driver is responsible for exposing the Windows endpoint.

- This is playback only. It does not create a phone microphone input on Windows.
- Apps that select a specific physical device ignore changes to the default output.
- Native ASIO is outside the initial scope; there is no ASIO driver in this repository.
- Exclusive-mode clients can prevent capture or other applications from sharing the cable.
- Protected/DRM audio may block loopback capture; no bypass is implemented.
- It is not a USB Audio Class device, Bluetooth A2DP sink or internet streaming service.
- The selected network buffer is only one part of latency. Windows, Android and wireless
  output buffers add delay; there is no measured end-to-end latency claim yet.

Sources: [Microsoft WASAPI loopback](https://learn.microsoft.com/en-us/windows/win32/coreaudio/loopback-recording),
[NAudio loopback guidance](https://github.com/naudio/NAudio/blob/release/2.x/Docs/WasapiLoopbackCapture.md),
[VAC editions](https://vac.muzychenko.net/en/download.htm), checked 2026-11-18.
