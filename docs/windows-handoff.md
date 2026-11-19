# Windows and Android integration

Updated: 2026-11-19. The Windows patchbay branch includes the latest Android stereo
monitor plus the ASC1 presence extension. No cherry-pick into a separate Android
branch is needed. Both applications must come from the matching v0.3 bundle.

## Implementation

The receiver accepts authenticated ASC1 presence requests on UDP 40100, responds
to the sender, and stores a persistent UUID in its private pairing preferences.
`audioReady` is true after AudioTrack initialization and false when playback exits.
Presence does not claim or reset the audio session. See [protocol](protocol.md#asc1-authenticated-presence).

The Windows patchbay creates per-phone outputs after authenticated presence, stores
keys with DPAPI, removes offline outputs, and reconnects saved phones while running.
A watchdog cleans up after abrupt manager-process termination. The existing Steam
output and driver package are untouched.

## Local installation and use

The self-contained Windows bundle and matching APK are in `_local/release/`, with
SHA-256 checksums. `scripts/Install-Windows.ps1` installs a built bundle under
`%LOCALAPPDATA%\JDT\AudioSink\app` and creates desktop and Start menu shortcuts.
It requires the compatible Steam driver to be installed already.

After reboot, open **Audio Sink**, allow elevation, and tap **Start listening** on
the phone. Saved pairings reconnect. Select **Audio Sink - Galaxy A32** in Windows
or the application playing music. Closing the window keeps the patchbay in the
tray; **Quit and remove outputs** stops it. Automatic startup is not enabled.

## Validation and remaining limits

See [validation](validation.md) for dated physical, emulator and build evidence,
and [setup](windows-patchbay.md) for reproducible acceptance commands and RDP audio
troubleshooting. The earlier restriction reserving the phone for separate development
was superseded by the user's 2026-11-19 instruction to finish using this PC and phone.

A general clean-PC driver installer, stable release signing, measured acoustic
latency, battery qualification, and exhaustive ASIO/exclusive/protected-audio
compatibility remain outside this prototype. Synthetic audio and transport counters
are not a new listening-quality assessment.
