<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/jdt-logo-horizontaal-tagline-kleur-op-donker.svg">
    <img src="assets/jdt-logo-horizontaal-tagline-kleur.svg" alt="JDT Engineering" width="460">
  </picture>
</p>

<h1 align="center">Android Audio Sink</h1>

<p align="center"><img src="assets/app/audio-sink.svg" alt="Audio Sink app icon" width="104" height="104"></p>

<p align="center"><img src="assets/spectrumlijn.svg" alt="" width="100%"></p>

Stream Windows 11 audio to Android over Wi-Fi or Ethernet. Pair once, then select
the phone's **Audio Sink** output in Windows. Each connected phone gets its own
temporary sound output. Initial target: Samsung Galaxy A32, primarily for music.

## Status

**Windows patchbay prototype, v0.4.0-alpha.1.** Saved phone pairings, automatic
reconnection and a separate output per online receiver. The Android build includes
the matching ASC1 presence protocol and stereo monitor; see [Windows patchbay setup](docs/windows-patchbay.md).
See [validation](docs/validation.md) for what was actually tested.
Physical Galaxy A32 playback over Wi-Fi is confirmed. Long-session stability and end-to-end latency remain unmeasured.

- Stereo PCM, 48 kHz, 16 bit. No lossy compression; roughly 1.6 Mbit/s plus transport overhead.
- AES-GCM authenticated audio with a randomly generated pairing key.
- Compact Linux-inspired stereo monitor: real waveform, playback cursor, dBFS peaks, live queue sizes and transport counters.
- Android foreground playback, notification Stop action and receiver gain control.
- Reliable encrypted TCP music transport, selectable 200/400/800 ms network reserve and smooth clock correction.
- Windows tray patchbay, encrypted saved keys, authenticated presence and automatic output cleanup.
- Reuses the compatible Steam audio driver already installed on the test PC; no driver is bundled.

> [!NOTE]
> The patchbay requires an already installed compatible Steam audio driver.
> A clean-PC driver installer remains unfinished. Native ASIO, protected audio,
> exclusive-mode applications and apps pinned to another output are not covered by
> an “everything works” guarantee. See [compatibility](docs/setup.md#compatibility).

## Download and use

Get the APK and self-contained Windows x64 ZIP from
[Releases](https://github.com/jdt1/android-audiosink/releases).
The APK is a debug-signed prototype for sideloading, not a Play Store release.
Update both apps together for v0.4 reliable TCP; see [protocol](docs/protocol.md).
Older v0.3 releases use legacy UDP. Saved pairings can be reused after updating.

1. Use the [patchbay setup guide](docs/windows-patchbay.md) and its driver prerequisites.
2. Install the matching Android APK and tap **Start listening**.
3. Run `AudioSink.Windows.exe` and allow the administrator prompt to manage outputs.
4. Enter the phone IP/key from **Connection**, choose an optional name and **Pair phone**.
5. Select **Audio Sink - <phone>** in Windows sound settings and play music.

Close the window to keep streaming in the tray. Use **Quit and remove outputs**
from the tray menu to stop. The v0.2 manual sender remains in Releases; its legacy
VAC Lite workflow is in [setup](docs/setup.md). The v0.2 APK does not answer ASC1
challenges; update both apps to matching versions before pairing.

For desktop and Start menu shortcuts, run the bundle's `Install-Windows.ps1`.
After a reboot, open **Audio Sink** again and start listening on the phone.
Saved pairings reconnect while the app runs; automatic startup is not enabled.

![Windows patchbay](docs/images/windows-patchbay.png)

<img src="docs/images/android-receiver.png" alt="Audio Sink monitor with a live stereo test signal" width="360">

## Build and verify

Requirements: Windows 11, .NET SDK 10, JDK 17 or 21, Android SDK 35 and Build Tools 35.0.0.
Set `ANDROID_HOME` to the SDK directory. Android Studio can open `android/` directly.
Android 8.0/API 26 and later are targeted; the physical A32 runs Android 13/API 33.

```powershell
dotnet build windows/AudioSink.Windows -c Release
dotnet test tests/AudioSink.Tests -c Release
./android/gradlew.bat -p android assembleDebug testDebugUnitTest lintDebug
```

Build outputs: `windows/AudioSink.Windows/bin/Release/net10.0-windows/` and
`android/app/build/outputs/apk/debug/app-debug.apk`.
The Gradle wrapper version and distribution checksum are pinned.

To prepare a Windows bundle without requiring .NET on the destination PC:

```powershell
dotnet publish windows/AudioSink.Windows -c Release -r win-x64 --self-contained true -o _local/dist/windows
```

See [development](docs/development.md) for protocol fixtures, audio smoke tests and screenshots.
GitHub Actions builds both apps and runs the automated checks on every push and pull request.

## Layout

| Path | Purpose |
|---|---|
| `android/` | Android app, receiver, jitter buffer and Java tests |
| `windows/` | Windows UI, WASAPI sender and shared packet encoder |
| `tests/` | .NET tests, audio smoke tool and shared protocol fixture |
| `scripts/` | Reproducible fixture generation |
| `docs/` | Setup, architecture, protocol and verification evidence |
| `assets/` | Unmodified JDT branding |
| `.github/` | Build and test automation |
| `_local/` | Ignored builds, temporary files and emulator data |

## Decisions and next work

Wi-Fi/LAN only; no USB transport. A third-party virtual driver is acceptable only
with a free private-use option. The repository is under **jdt1**, explicitly requested
by the owner rather than the organisation default in draft SOP-001.

Next: provide a clean-PC driver installer, qualify longer listening sessions and acoustic delay,
add discovery and richer receiver feedback, and prepare stable signing/update
credentials. Reliable music transport uses bounded backpressure and gradual stereo
resampling; outages longer than the buffered reserve still require rebuffering.

Branding assets come unchanged from `jdtengineering/jdt-branding` at `2e95eb0`.
Third-party components and licence notices are in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

## Licence and contributing

Code, documentation and the original Audio Sink app mark are [MIT licensed](LICENSE).
JDT corporate marks and third-party components retain their own terms; see
[branding](assets/BRANDING.md) and [notices](THIRD_PARTY_NOTICES.md).
Read [contributing](CONTRIBUTING.md) and the [security policy](SECURITY.md) before
filing reports. [Public-readiness notes](docs/public-readiness.md) record the audit
scope and the remaining prototype limits.

<p align="center"><img src="assets/spectrumlijn.svg" alt="" width="100%"></p>

<p align="center"><sub>JDT Engineering · Contactweg 47 · 1014 AN Amsterdam · <a href="https://jdtengineering.nl">jdtengineering.nl</a></sub></p>
