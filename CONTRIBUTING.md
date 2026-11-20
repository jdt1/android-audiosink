# Contributing

Audio Sink is an early Windows 11 and Android music-streaming prototype. Start with
the [architecture](docs/development.md), [protocol](docs/protocol.md),
[validation record](docs/validation.md) and [driver prerequisites](docs/windows-patchbay.md).

Open an issue describing the problem before proposing a large change. For bugs,
include the OS/app versions, receiver model, selected buffer, steps to reproduce
and the receiver's non-secret counters. State whether the result came from a build,
emulator, physical device or listening test. Remove pairing keys, IP addresses,
device identifiers and personal information from attachments.

## Development checks

```powershell
dotnet test tests/AudioSink.Tests -c Release
dotnet build tests/AudioSink.IntegrationTests -c Release
./android/gradlew.bat -p android assembleDebug testDebugUnitTest lintDebug
```

Android requires JDK 17/21 and SDK 35; Windows builds require .NET SDK 10.
Linux CI can run the Java/.NET protocol tests, but cannot validate the Windows
audio driver or physical phone route. See [icon generation](assets/BRANDING.md)
when changing artwork.

Keep capture, network and playback work on separate threads with bounded queues.
Protocol changes must update both implementations, the wire documentation and
shared fixtures/tests. Hardware tests are explicit opt-in: never access a connected
device as part of ordinary unit tests. Do not commit keys, recordings, local
settings, driver packages, APKs, ZIPs or private device dumps.

Keep pull requests focused and explain the observed behavior and validation.
Contributions to project code, documentation and original application artwork are
provided under [MIT](LICENSE). Third-party and corporate brand assets retain the
terms in [third-party notices](THIRD_PARTY_NOTICES.md) and [branding](assets/BRANDING.md).
