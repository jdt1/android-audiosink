# Development

## Architecture

```mermaid
flowchart LR
  Apps[Windows applications] --> Engine[Windows audio engine]
  Engine --> Cable[Per-phone virtual output]
  Cable --> Sender[WASAPI capture and AES-GCM sender]
  Sender -->|Encrypted TCP over LAN| Receiver[Android receiver]
  Receiver --> Buffer[Bounded jitter buffer]
  Buffer --> Track[AudioTrack]
  Track --> Output[Android media output]
```

The Windows Forms application uses NAudio 2.2.1 for WASAPI capture and requests
48 kHz stereo PCM16. Its bounded channel keeps network I/O off the capture callback.
Packet counters advance before queue drops, so the receiver can detect lost audio.
Each paired phone owns a WASAPI loopback sender on its temporary render endpoint.
See [patchbay lifecycle and isolated emulator tests](windows-patchbay.md).
Loopback uses audio events with a 20 ms requested capture buffer instead of NAudio's
default 100 ms buffer polled every approximately 50 ms. This reduces capture-side
bursts before the bounded network queue. Windows 11 supports event-driven loopback;
see [Microsoft's loopback reference](https://learn.microsoft.com/en-us/windows/win32/coreaudio/loopback-recording).

Android uses Java, platform UI and AudioTrack; no UI framework dependency is needed.
A user-started `mediaPlayback` foreground service owns the socket, playback thread,
audio focus and wake/Wi-Fi locks. The notification provides a Stop action.
The audio thread drives consumption from AudioTrack's clock. The network thread
authenticates and reorders independently. Media focus loss stops the service.

AudioTrack can consume a burst into its internal buffer faster than real time.
The audio thread therefore writes silence while the network queue is waiting to
reach its selected target, rather than blocking for packets. Once AudioTrack is
full and playing, blocking writes pace consumption at the hardware clock and leave
the network reserve intact. Legacy UDP missing sequence slots produce silence; starvation
re-primes the network queue while the output clock keeps running. Queue bounds and
duplicate/late checks still apply. Rebuffer silence is not an acoustic-quality guarantee.
The music network target is selectable at 200/400/800 ms, default 400 ms. Reliable
TCP uses a separate 400-record hard limit with upstream backpressure, not trimming.
Legacy UDP retains bounded reordering and loss concealment for compatibility/tools.
Receiver gain is applied only when it changes, keeping that work off the per-packet path.

`ClockedPcm` interpolates interleaved stereo PCM continuously across packet boundaries.
It smooths queue occupancy over one second and adjusts the source/output frame ratio
by 100 ppm per packet of reserve error. The ratio is limited to 0.995–1.005 and moves
by at most 5 ppm per 5 ms block. Both channels share the same phase. This gradually
matches independent PC/phone clocks without skipping whole packets. It is linear
interpolation, not a high-order mastering sample-rate converter; extreme clock
differences or network outages can still exhaust the reserve. Stream changes reset
interpolation state so an old packet cannot leak into a new stream.

The TCP receiver and legacy UDP/presence listener run on separate network threads;
neither performs playback. TCP authenticates both directions before resetting the
queue. Failed clients close without stopping the listener. See [wire format](protocol.md).
Authenticated keep-alives preserve a silent sender's ownership; an expired idle
connection releases the receiver after an unclean PC/network disappearance.

The receiver requests normal music playback rather than a low-latency fast track.
Its AudioTrack buffer is twice Android's reported minimum, with a floor of 500 ms.
Playback starts after filling to within one packet of that buffer;
the spare packet prevents a blocking write from deadlocking before `play()`.
This deliberately adds startup/output buffering for music. The displayed queue is
still measured from written frames and the playback head, not an acoustic latency claim.

For counters without waking the phone, run
`adb -s DEVICE shell dumpsys activity service com.jdt1.audiosink/.ReceiverService`.
The service dump includes playback state, queue sizes and counters, with no key or
audio contents. It also reports the longest interval between accepted packets,
including intentional sender pauses. The physical acceptance runner samples it during screen-off playback
and fails early if Android's underrun, lost, late, trimmed or rebuffer counters rise
during continuous test audio. It also requires one TCP connection, exposing hidden
reconnects. The dump includes transport, connection count and current clock correction.

The initial implementation uses an installed virtual cable rather than shipping
a custom kernel driver. A custom endpoint would add WDK development, signing and
compatibility testing; see [Microsoft's driver signing policy](https://learn.microsoft.com/en-us/windows-hardware/drivers/install/kernel-mode-code-signing-policy--windows-vista-and-later-).

## Commands

Run from the repository root:

```powershell
dotnet build windows/AudioSink.Windows -c Release
./windows/AudioSink.Windows/bin/Release/net10.0-windows/AudioSink.Windows.exe
dotnet test tests/AudioSink.Tests -c Release
./android/gradlew.bat -p android assembleDebug testDebugUnitTest lintDebug
java scripts/GenerateProtocolVector.java
python scripts/generate-control-vectors.py
```

For Linux CI use `bash android/gradlew -p android …`. Java 17+ is needed to generate
the fixture. The .NET tests run cross-platform; the sender and smoke tool require Windows.

The optional smoke tool exercises the real Windows audio APIs:

```powershell
dotnet run --project tests/AudioSink.Smoke -c Release -- --list
dotnet run --project tests/AudioSink.Smoke -c Release -- --capture-smoke "Steam Streaming Speakers"
dotnet run --project tests/AudioSink.Smoke -c Release -- --screenshot docs/images/windows-sender.png
```

`--capture-smoke` plays a quiet 440 Hz tone to the explicitly named output. It captures
that endpoint, runs the production sender, receives UDP on localhost, and requires
300 sequential authenticated packets with sustained nonzero PCM. Use an unused virtual
output to avoid audible playback or interfering with existing audio.

To send a test tone directly to a listening receiver:

```powershell
dotnet run --project tests/AudioSink.Smoke -c Release -- --tone PHONE_IP PAIRING_KEY 15
```

For a physical-device test through the production Windows capture/sender, set
`AUDIOSINK_TEST_KEY` in the process environment and run:

```powershell
dotnet run --project tests/AudioSink.Smoke -c Release -- --stream-smoke PHONE_IP 150 "Steam Streaming Speakers"
```

This plays a quiet 440 Hz test tone into the named Windows render endpoint, captures
it through WASAPI and sends it to the real phone over LAN. It does not change the
Windows default output. Check the phone's counters and AudioTrack state separately;
ask a listener to confirm audible quality. Remove the environment variable after testing.
`--tone PHONE_IP - 15` also reads `AUDIOSINK_TEST_KEY` instead of a command-line key.
Do not commit live keys, UI dumps containing them or other private device data.

## Runtime acceptance checklist

- Install on the physical Galaxy A32 and record its Android/One UI version.
- Verify the per-phone output on Windows 11 with at least two simultaneous apps;
  preserve the existing default output during endpoint creation.
- Confirm start, stop, repeated reconnect, IP change, invalid key and sender disappearance.
- Test screen-off playback for an hour, incoming call/audio-focus loss and battery behaviour.
- Measure delay and dropout rate at all three buffer settings on real Wi-Fi.
- Test music silence/resume, packet loss and clock mismatch over long sessions.
- Test wired headphones; measure Bluetooth separately if used.

Build and protocol tests do not replace these device checks.

## Package a prototype

With `ANDROID_HOME` set, run `./scripts/Package.ps1`. It builds and checks Android,
publishes a self-contained Windows x64 folder, copies dependency notices, and writes
the ZIP, debug APK and `SHA256SUMS.txt` to `_local/release/`. Release APKs use the
local Android debug key at this stage; CI debug APKs may use a different key and
cannot necessarily update a previously installed release without uninstalling it.
Stable release signing is still to be configured.

## Receiver monitor

`WaveformHistory` holds 1,024 stereo min/max bins of 96 frames each (2 ms).
The audio thread appends only bytes accepted by AudioTrack. The UI copies bounded
arrays, draws batched line segments and polls at 20 Hz only while visible. No audio
recording, bitmap generation or UI work runs on the audio thread. Min/max copy and
append use short synchronized sections; memory use does not grow with stream duration.

`PlaybackMonitor` reads the unsigned AudioTrack playback head, handles 32-bit wrap,
and subtracts it from successfully written frames to estimate Android's queue.
Network packets are counted separately. One in-flight 5 ms write can be outside both
queue counts. Track detach is synchronized with UI reads before releasing AudioTrack.
The head is not a measured acoustic/DAC timestamp; see the official
[AudioTrack reference](https://developer.android.com/reference/android/media/AudioTrack).
The spectrum-like envelope is a waveform, not an FFT or loudness measurement.

For distinct stereo envelopes in a visual smoke test, use `--monitor-tone HOST - 45`
with `AUDIOSINK_TEST_KEY` set. This sends quiet, smoothly modulated 440/660 Hz channels
directly over UDP. It tests receiver rendering; `--stream-smoke` separately exercises
the production Windows WASAPI capture and sender.

To exercise the running patchbay from an independent playback process, use
`--play-output "Audio Sink - Galaxy A32" 30 440`. This helper only renders ordinary
shared-mode Windows audio. The running patchbay performs capture and transport.
Run another helper at 660 Hz to check two concurrent playback clients. Do not use
`--stream-smoke` concurrently with a patchbay for the same receiver: that starts a
second network sender, and the receiver deliberately accepts only one audio session.
