# Development

## Architecture

```mermaid
flowchart LR
  Apps[Windows applications] --> Engine[Windows audio engine]
  Engine --> Cable[Virtual audio cable]
  Cable --> Sender[WASAPI capture and AES-GCM sender]
  Sender -->|UDP over LAN| Receiver[Android receiver]
  Receiver --> Buffer[Bounded jitter buffer]
  Buffer --> Track[AudioTrack]
  Track --> Output[Android media output]
```

The Windows Forms application uses NAudio 2.2.1 for WASAPI capture and requests
48 kHz stereo PCM16. Its bounded channel keeps network I/O off the capture callback.
Packet counters advance before queue drops, so the receiver can detect lost audio.
Output mirroring uses WASAPI loopback on the explicitly selected render endpoint.

Android uses Java, platform UI and AudioTrack; no UI framework dependency is needed.
A user-started `mediaPlayback` foreground service owns the socket, playback thread,
audio focus and wake/Wi-Fi locks. The notification provides a Stop action.
The audio thread drives consumption from AudioTrack's clock. The network thread
authenticates and reorders independently. Media focus loss stops the service.

The initial implementation uses an installed virtual cable rather than shipping
a custom kernel driver. A custom endpoint would add WDK development, signing and
compatibility testing; see [Microsoft's driver signing policy](https://learn.microsoft.com/en-us/windows-hardware/drivers/install/kernel-mode-code-signing-policy--windows-vista-and-later-).

## Commands

Run from the repository root:

```powershell
dotnet run --project windows/AudioSink.Windows
dotnet test tests/AudioSink.Tests -c Release
./android/gradlew.bat -p android assembleDebug testDebugUnitTest lintDebug
java scripts/GenerateProtocolVector.java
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

The key is passed on the command line only in this developer tool. The normal UI does
not expose it as a process argument. Do not commit live keys or logs containing them.

## Runtime acceptance checklist

- Install on the physical Galaxy A32 and record its Android/One UI version.
- Verify VAC Lite on Windows 11 with the default output and at least two simultaneous apps.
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
