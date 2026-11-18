# Validation

Date: 2026-11-18. Initial prototype; this file records observed results, not acceptance claims.

| Check | Result |
|---|---|
| Windows Release build | Passed, no warnings/errors |
| .NET protocol tests | 8 passed |
| Java protocol/jitter tests | 7 passed |
| Cross-language packet vector | C# encoding and Java decoding match the shared AES-GCM fixture |
| Real Windows WASAPI smoke test | Passed: 300 sequential authenticated UDP packets; 296 with nonzero PCM from a generated tone through Steam Streaming Speakers |
| Android debug APK | Built successfully |
| Android lint | Passed, no issues |
| Android 14/API 34 emulator | Received all 6,000 authenticated packets in a 30-second stream; zero rejected/lost/late/trimmed packets |
| Background and screen-off emulator | Foreground service and partial wake lock remained active; all 6,000 packets received across the screen-off portion |
| Stop control | Foreground service removed after Stop |
| Final APK authentication smoke | 1,000 valid packets accepted, then all 400 wrong-key packets rejected; zero lost/late/trimmed packets |
| VAC Lite installed-driver route | Not tested; driver not installed by this work |
| Galaxy A32 / real Wi-Fi / audible quality | Not tested; no physical Android device connected |
| Long-term drift, battery and measured latency | Not tested |

The Windows smoke test verifies actual WASAPI render/loopback/capture and encrypted
UDP transport on this workstation. It does not establish Android DAC output quality
or compatibility with a virtual cable that has not been installed.

The emulator had no host audio output enabled. AudioTrack was active at 48 kHz;
this confirms the playback path ran, not that a human heard clean sound. The
initial experiment with a forced 20 ms output buffer caused underruns and was
removed. The final receiver respects Android's reported minimum output buffer.
Screenshots show a public test pairing key configured only in the disposable emulator.

Automated tests cover protocol byte order, authenticated header/payload, incorrect keys,
tampered/truncated packets, sequence progression, duplicate rejection, reordering,
missing-packet silence, bounded backlog, prebuffer waiting and starvation recovery.
