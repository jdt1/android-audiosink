# Handoff: Windows patchbay and Android presence

Date: 2026-11-18. Windows work is isolated in branch
`feature/windows-phone-outputs`, worktree `../android-audiosink-windows`.
The physical phone is reserved for the other agent and was not touched by this work.

## Android integration

Standalone Android integration commit: **`a6e3b0a`**. It can be cherry-picked
without the Windows UI changes. Resolve any ReceiverService overlap by retaining
both agents' lifecycle changes and the ASC1 handler described below.

Only `ControlCodec.java`, its unit test, and a small `ReceiverService.java` patch
are needed for the Windows tool. The UI, waveform, buffer target and audio format
are unchanged. The version bump is provisional; reconcile it with any newer
Android release rather than lowering a version code.

The receiver accepts authenticated ASC1 presence requests on its existing UDP
40100 socket, responds to the sender address, and keeps a UUID in private pairing
preferences. `audioReady` is true after AudioTrack initialization and false when
the playback thread exits. Presence does not claim or reset the audio session.
See [the exact wire format and independent fixtures](protocol.md#asc1-authenticated-presence).

Merge this extension into the other agent's Android branch before installing on
the physical phone. The original v0.2 APK cannot pair with the new Windows patchbay.
The other agent owns physical installation and listening validation. Do not
overwrite their current APK or touch their ADB connection from this worktree.

## Windows delivery

The self-contained EXE is in `_local/dist/windows/AudioSink.Windows.exe`; the ZIP
and emulator-tested debug APK are in `_local/release/`. Keep the extracted Windows
folder together. The driver prerequisite is already present on this workstation.
See [setup, limitations and test commands](windows-patchbay.md).

The patchbay creates per-phone outputs only after authenticated presence, persists
keys with DPAPI, removes offline outputs, reconnects saved devices, and runs in
the system tray. Quit from the tray to stop and remove outputs. A watchdog cleans
up after an abrupt manager-process exit. The existing Steam endpoint is untouched.

## Validation boundary

Real Windows audio APIs and a dedicated Android 14 emulator were exercised.
No physical-phone test belongs to this Windows change. Clean-PC driver setup,
ASIO/exclusive/protected audio and long-session physical Wi-Fi quality remain
outside the validated scope. See [validation](validation.md).
