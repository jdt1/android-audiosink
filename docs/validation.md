# Validation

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
