# Validation

## Physical patchbay / 2026-11-20

The matching v0.3 build was installed on the Samsung SM-A325F (Android 13/API 33),
preserving its key and identity. Audio travelled from the real Windows per-phone
endpoint over LAN/Wi-Fi. ADB controlled and sampled the phone; no audio tunnel was used.

- Authenticated presence, wrong-key rejection, DPAPI pairing persistence and the
  **Audio Sink - Galaxy A32** output passed. All three existing Windows render
  default roles were preserved.
- A continuous quiet synthetic tone ran with the phone screen off for 600 seconds.
  The foreground service and playback wake lock stayed active. The receiver's
  service counters were sampled without waking the phone every minute.
- Final uninterrupted-stream counters: 122,844 received packets, zero output
  underruns, zero authentication rejects, zero late packets, 82 missing packet
  slots, 154 backlog trims and 26 rebuffer events. Missing/trimmed counts are packets
  of 5 ms each; rebuffer duration is not measured.
- The longest interval between accepted packets was 212 ms. The Windows sender
  reported zero queue drops. Sender/receiver samples are not atomic.
- Intentional silence/resume passed without increasing output underruns. Three
  receiver stop/start cycles removed and recreated the output; explicit disconnect
  removed it. Stop-to-removal measurements of 5.1–5.8 seconds include ADB UI lookup
  and tap time, so they are not pure presence-timeout measurements.
- 11 .NET and 17 Java tests passed, as did Android lint/build and Windows Release
  builds. Installed APK and Windows bundle hashes were checked against local packages.
- The installed self-contained Windows app restored its saved pairing. Two separate
  shared-mode playback processes ran together through its output; the sampled phone
  counters showed 2,326 received, zero rejected/lost/late/trimmed packets, zero
  rebuffer events and zero output underruns. Both playback processes completed.
- Force-terminating the actual installed manager triggered its production watchdog:
  the output disappeared, both processes exited, and reopening the app restored the
  saved pairing and output. Evidence: `_local/installed-runtime.log`.

### Why playback buffering changed

Earlier ten-minute trials exposed three and six output underruns. A 342 ms music
buffer still recorded an underrun during a subsequent test. The final receiver keeps its output
clock running with silence during network prebuffering, uses a 500 ms minimum
normal-playback buffer, and retains a bounded 64-packet network queue to accommodate
blocking AudioTrack write bursts. Windows loopback is event-driven, and gain is
applied only when changed. These choices favor buffered music over low latency.

Zero XRUN does **not** mean dropout-free audible content: missing packets are
concealed with silence, rebuffering inserts silence, and trimming discards backlog.
No listener assessed this run. Acoustic latency, hour-long listening, battery use,
clean-PC driver installation and exhaustive ASIO/exclusive/protected-audio behavior
remain unqualified. The source and delivered builds remain a prototype.

Raw local evidence is ignored under `_local/physical-paced-final.log`; earlier
trials are retained separately. Do not publish device dumps or pairing data.

## Windows patchbay / 2026-11-18

Validated in an isolated Windows worktree and the `audiosink_windows` Android 14
AVD at `emulator-5582`. No physical phone was queried, changed or streamed to.

- Two distinct temporary endpoints created with the existing Microsoft-signed
  Steam Streaming Speakers driver, each named for its phone; both disappeared on disposal.
- Windows sometimes automatically selects new endpoints. Creation now serializes
  setup and restores the previous default roles only when Windows switched to the
  newly-created device; unrelated current selections are left alone. The repeated
  real-endpoint integration test confirmed that the existing default was preserved.
- Actual WASAPI playback to a temporary endpoint was captured as nonzero PCM16,
  48 kHz stereo. The installed Steam output was not modified.
- Production Windows presence authenticated the actual Android service through
  a localhost emulator relay. Wrong-key requests were rejected.
- A production PhoneSession streamed a test tone through its Windows endpoint:
  1,606 sent packets at the eight-second sample, zero sender queue drops.
  A later Android UI sample showed 1,866 received, zero rejected, zero LOST,
  zero XRUN and 9 trimmed packets. These short emulator measurements are not
  a physical Wi-Fi or listening-quality guarantee.
- Force-stopping the emulator app removed its Windows output in about 2.4 seconds.
  Restarting and tapping Start listening recreated it automatically. Explicit
  disconnect removed it again.
- DPAPI key round-trip and JSON serialization checked: plaintext keys are excluded.
- Abruptly killing a separate endpoint-owning test process triggered the production
  watchdog; its endpoint was removed and no owned PnP devices remained.
- 11 .NET unit tests and 14 Java unit tests passed; Android lint and APK assembly
  passed. Windows self-contained x64 bundle built without warnings.
- Windows UI rendered and inspected; pairing controls fit within the window.

The clean-PC driver installer remains unfinished. No third-party driver is bundled.
At the time of this emulator run, the ASC1 extension was awaiting physical integration.
The 2026-11-20 results above supersede that handoff. The v0.2 physical evidence below
applies to the earlier receiver and its smaller output buffer.

## Original receiver / 2026-11-18

Date: 2026-11-18. Prototype v0.2.0-alpha.1; this file records observed results, not acceptance claims.

| Check | Result |
|---|---|
| Windows Release build | Passed, no warnings/errors |
| .NET protocol tests | 8 passed |
| Java protocol/jitter/waveform tests | 11 passed |
| Cross-language packet vector | C# encoding and Java decoding match the shared AES-GCM fixture |
| Real Windows WASAPI smoke test | Passed: 300 sequential authenticated UDP packets; 296 with nonzero PCM from a generated tone through Steam Streaming Speakers |
| Android debug APK | Built successfully |
| Android lint | Passed, no issues |
| Android 14/API 34 emulator | Received all 6,000 authenticated packets in a 30-second stream; zero rejected/lost/late/trimmed packets |
| Background and screen-off emulator | Foreground service and partial wake lock remained active; all 6,000 packets received across the screen-off portion |
| Stop control | Foreground service removed after Stop |
| Final APK authentication smoke | 1,000 valid packets accepted, then all 400 wrong-key packets rejected; zero lost/late/trimmed packets |
| VAC Lite installed-driver route | Not tested; driver not installed by this work |
| Galaxy A32 / real Wi-Fi / audible quality | SM-A325F, Android 13/API 33, One UI 5.1; production Windows WASAPI sender to phone speaker over Wi-Fi confirmed. Listener initially reported clicks, subsequently reported it sounded fine. |
| Live monitor on A32 | Whole portrait layout including Start/Stop fits at 1080×2400, 420 dpi and device font scale 1.1. Separate stereo envelopes, 100 ms peak meters and real queue counts observed. |
| Production Windows sender → A32, monitor visible | 60-second test: all 12,088 sent packets received, zero rejected/lost/late; nine startup trims. Live snapshot showed zero output underruns; one counted after sender stopped. |
| Distinct stereo monitor signal → A32 | 45 seconds, all 9,000 packets received; final display-scheduled build repeated with all 6,000 packets over 30 seconds. Both had zero rejected/lost/late/trimmed; live snapshots showed zero output underruns; one after intentional sender end. |
| Physical screen-off smoke (prior UI) | Approximately 50 seconds verified dozing with foreground service/wake lock and AudioTrack active. AudioFlinger also recorded underrun frames; this is not a clean long-term screen-off acceptance result. |
| Long-term drift, battery and measured latency | Not tested |

The Windows smoke test verifies actual WASAPI render/loopback/capture and encrypted
UDP transport on this workstation. It does not establish Android DAC output quality
or compatibility with a virtual cable that has not been installed.

The emulator had no host audio output enabled. AudioTrack was active at 48 kHz;
this confirms the playback path ran, not that a human heard clean sound. The
initial experiment with a forced 20 ms output buffer caused underruns and was
removed. The final receiver respects Android's reported minimum output buffer.
The current monitor hides pairing keys by default. Ignored local device dumps are never release assets.

Automated tests cover protocol byte order, authenticated header/payload, incorrect keys,
tampered/truncated packets, sequence progression, duplicate rejection, reordering,
missing-packet silence, bounded backlog, prebuffer waiting and starvation recovery.

## Physical monitor observations

ADB was used for installation, control and telemetry, first over USB and later over
wireless debugging. Audio travelled over LAN UDP throughout; no ADB audio tunnel.
No Windows default output or Samsung battery policy was changed. The VAC Lite route
remains untested: smoke tests used the existing Steam Streaming Speakers endpoint.

On this A32, AudioTrack reports an 8,208-frame buffer (171 ms). Observed queue estimates
varied; they are not end-to-end latency measurements. The monitor makes network and
output occupancy distinct. REBUF counts normal queue re-priming as well as starvation:
it reached 508 in the 45-second direct-packet test while live output underruns stayed
zero at the sampled point. Therefore REBUF must not be interpreted as audible dropouts.

The UI uses a display-aligned approximately 20 Hz update schedule while visible, not a 60/90 fps claim. Device gfxinfo
reported roughly 32 ms median / 44 ms p99 frames under the modulated test and many
missed display deadlines; waveform smoothness can still be improved independently of
playback. Background UI callbacks stop on pause. The stereo history is fixed-memory.

New automated coverage checks stereo signed extrema, partial aligned writes, ring
wrap ordering, playback-relative peak expiry and rejection of incomplete frames.
The user approved the compact Linux-inspired layout; automated tests cannot judge
subjective sound or appearance. Longer music/screen-off and acoustic latency tests
remain outstanding.
