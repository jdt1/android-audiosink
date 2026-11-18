<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/jdt-logo-horizontaal-tagline-kleur-op-donker.svg">
    <img src="assets/jdt-logo-horizontaal-tagline-kleur.svg" alt="JDT Engineering" width="460">
  </picture>
</p>

<h1 align="center">Android Audio Sink</h1>

<p align="center"><img src="assets/spectrumlijn.svg" alt="" width="100%"></p>

Stream Windows 11 audio to an Android phone over Wi-Fi or Ethernet. A virtual
audio cable provides a normal Windows sound output; the sender forwards its audio
to the phone. Initial target: Samsung Galaxy A32, primarily for music.

## Status

**Prototype, v0.2.0-alpha.1.** Windows sender and Android receiver with a live audio monitor.
See [validation](docs/validation.md) for what was actually tested.
Physical Galaxy A32 playback over Wi-Fi is confirmed. Long-session stability and end-to-end latency remain unmeasured.

- Stereo PCM, 48 kHz, 16 bit. No lossy compression; about 1.6 Mbit/s including UDP/IP headers.
- AES-GCM authenticated audio with a randomly generated pairing key.
- Compact Linux-inspired stereo monitor: real waveform, playback cursor, dBFS peaks, live queue sizes and transport counters.
- Android foreground playback, notification Stop action and receiver gain control.
- Selectable 40/80/120 ms network buffer; bounded packet reordering and loss recovery.
- Windows capture-device mode for a virtual cable, plus output mirroring for testing.

> [!NOTE]
> Normal applications can use the virtual cable as the Windows default output.
> This project does not install its own audio driver. Native ASIO, protected audio,
> exclusive-mode applications and apps pinned to another output are not covered by
> an “everything works” guarantee. See [compatibility](docs/setup.md#compatibility).

## Download and use

Get the APK and self-contained Windows x64 ZIP from
[Releases](https://github.com/jdt1/android-audiosink/releases).
The APK is a debug-signed prototype for sideloading, not a Play Store release.

1. Follow the [setup guide](docs/setup.md). Install **Virtual Audio Cable Lite**
   from its [official download page](https://vac.muzychenko.net/en/download.htm).
   The Lite edition is free for private home use unrelated to income generation.
   Select **Lite**, not the time-limited Trial. Its separate vendor licence applies.
2. Select the cable's playback endpoint as your Windows default output.
3. Install Audio Sink on the phone, connect it to the same LAN and tap **Start listening**.
4. Run `AudioSink.Windows.exe`. Open **Connection** on the phone for its IP and pairing key. Enter both on Windows. Select the
   cable's **Input** entry and click **Start streaming**.
5. Play music in any application using that Windows output. Start with the 80 ms buffer.

For an initial test without installing a driver, select **Mirror output** for
your current Windows speaker device. This also leaves audio playing on that device.

![Windows sender](docs/images/windows-sender.png)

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

Next: verify the installed VAC Lite route, measure long-session clock drift and packet loss, improve
pairing/discovery, add receiver feedback to Windows, and prepare stable signing/update
credentials. Current clock correction drops excess queued audio and re-buffers on
underruns; it is not a smooth adaptive resampler.

Branding assets come unchanged from `jdtengineering/jdt-branding` at `2e95eb0`.
Third-party components and licence notices are in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

<p align="center"><img src="assets/spectrumlijn.svg" alt="" width="100%"></p>

<p align="center"><sub>JDT Engineering · Contactweg 47 · 1014 AN Amsterdam · <a href="https://jdtengineering.nl">jdtengineering.nl</a></sub></p>
