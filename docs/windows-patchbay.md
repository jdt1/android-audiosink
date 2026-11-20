# Windows phone outputs

The Windows patchbay pairs once, remembers the receiver and exposes an ordinary
Windows playback output named **Audio Sink - <phone>** while it is connected.
Multiple phones get separate outputs and independent audio streams.

## Use

1. Extract the Windows bundle and run `AudioSink.Windows.exe`. Allow the Windows
   administrator prompt: creating and removing audio devices requires elevation.
2. Install the matching v0.4 Android build, open it and tap **Start listening**.
   The v0.3 APK supports presence but cannot receive the new reliable TCP stream.
3. In **Connection**, copy its IPv4 address and pairing key to Windows. Choose an
   optional output name, then **Pair phone**. Pairing requires an authenticated reply.
4. Select **Audio Sink - <name>** in Windows sound settings, or in a specific app.
   Windows may append `(Steam Streaming Speakers)` to the name.
5. Close the patchbay window to keep streaming in the tray. Use its tray menu
   **Quit and remove outputs** to stop completely.

Saved phones reconnect automatically while the patchbay is running. **Connect /
disconnect** suspends one phone; **Forget** removes its saved pairing. To change
an IP or key, pair the same phone again. A DHCP reservation avoids changing IPs.
Pairing keys are encrypted with Windows DPAPI for the current account. No live keys
are written to logs. The device identity is pinned, so a different receiver at the
same IP is not silently accepted.

For music, begin with the Android **400 ms** network preset. Stop listening to
change it to 200 or 800 ms. Android also maintains a separate output buffer of at
least 500 ms; these are reserve sizes, not measured acoustic latency. v0.4 transports
audio reliably over TCP and gradually matches the playback clocks. Long network
outages can still empty the reserve. The monitor shows the transport and current
clock correction in ppm; LOST/TRIM/REBUF should stay at zero during uninterrupted
TCP playback. Intentional stops and silence can legitimately increment REBUF.

### Install on this PC and restart after a reboot

The bundle includes `Install-Windows.ps1`. Run it from PowerShell:

```powershell
powershell -NoProfile -File .\Install-Windows.ps1
```

It checks for the existing signed Steam driver, copies the bundle to
`%LOCALAPPDATA%\JDT\AudioSink\app`, and creates desktop and Start menu shortcuts.
It preserves saved pairings and does not install drivers or enable automatic startup.
Quit the running patchbay from its tray menu before installing an update.

After a PC reboot, open **Audio Sink** from either shortcut and allow its administrator
prompt. Open Audio Sink on Android and tap **Start listening**. The saved phone
reconnects automatically; choose its output again if the playing app lost its route.

### Remote Desktop audio

Remote Desktop can replace the local audio endpoints with **Remote Audio**. In that
session the patchbay cannot use its physical-PC driver endpoints. Configure the RDP
client's remote audio playback to **Play on remote computer**, then reconnect, or
run from the PC's local console. Disconnecting RDP alone can leave the user session
disconnected rather than attached to the console. No RDP policy is changed by Audio Sink.
Microsoft documents the playback choices in
[AudioRedirectionMode](https://learn.microsoft.com/en-us/windows/win32/termserv/imsrdpclientsecuredsettings-autoredirectionmode).

## Driver prerequisite

This prototype reuses the **already installed, Microsoft-signed Steam Streaming
Speakers driver** on the development Windows 11 PC. It creates its own device
instances and never modifies the existing Steam output or driver package. If Windows
automatically selects a newly-created endpoint as default, the patchbay restores
the previous selection during setup. No driver binary is bundled or downloaded; no fee is charged by
this project. This is not a redistributable driver licence or a tested clean-PC installer.
If the compatible driver is absent, Windows reports that prerequisite and removes
the incomplete device. A general free driver installer remains future work.

VAC Lite supports only one cable and cannot provide this per-phone behaviour.
The older v0.2 sender remains available in Releases for that manual route.
The investigated open Virtual Audio Driver 25.7.14 passed Authenticode verification
but failed `signtool verify /kp` against Microsoft's kernel signing policy here;
we did not install it or weaken Windows security settings.

## Presence and cleanup

- Authenticated, random challenge/response over the existing UDP 40100 socket.
- Probe interval 700 ms; response timeout 700 ms. Two misses remove the output
  (normally under three seconds, plus Windows device-removal time).
- No output until the correct receiver reports its playback thread ready.
- A stopped receiver, changed identity, explicit disconnect or normal quit removes
  the owned device. Reconnection recreates the same PnP instance for the same phone.
- A small elevated watchdog waits for the patchbay process to exit, including a
  crash, and cleans up owned devices. Startup also removes stale owned instances.
  Killing both processes or losing power can leave an instance until the next launch.

The driver exposes a capture endpoint as well as a render endpoint. The patchbay
uses only render loopback; both belong to the same temporary device and are removed
together. Outputs normally show Windows' driver suffix after the phone name.

## Compatibility and limits

Ordinary shared-mode WASAPI, MME and DirectSound playback uses the Windows mixer.
Apps pinned to another output still need that setting changed. Native ASIO,
exclusive-mode capture and protected audio are not guaranteed. An app may need to
reopen or reselect its audio device after a disconnect: Windows can assign a new
MMDevice endpoint ID when a removed PnP instance is recreated. This prototype does
not guarantee persistent per-application routing across reconnects. The tool does not force the global
default to a phone or automatically switch applications between phones.

The endpoint rename uses Windows' internal `IPolicyConfig` interface, tested on
this Windows 11 installation; it is not a Microsoft compatibility guarantee.
Audio stays AS01 PCM/AES-GCM, carried over authenticated TCP for v0.4 music.
Allow both TCP and UDP 40100 on the trusted LAN. Presence does not measure audio delivery, round-trip
audio latency or listening quality. Emulator results do not establish physical Wi-Fi quality.

## Isolated runtime tests

Use only the dedicated `audiosink_windows` AVD on **emulator-5582**. The integration
test refuses other serials and never enumerates or accesses a physical phone.
Quit the patchbay first. Install this branch's APK on that emulator, allow notifications, then:

```powershell
adb -s emulator-5582 emu redir add udp:40102:40100
dotnet build tests/AudioSink.IntegrationTests -c Release
# Run the resulting EXE elevated, with an absolute path to an ignored log:
AudioSink.IntegrationTests.exe --emulator-5582 C:\path\to\_local\integration.log
```

The test creates two outputs, checks their names and real WASAPI audio, removes
them, authenticates the emulator, rejects a wrong key, streams to Android, stops
the emulator receiver and checks removal, then restarts it and checks reconnection.
It changes only application-owned `ROOT\JDTAUDIOSINK\<32 hex digits>` devices.
The integration runner binds localhost UDP 40103 as a test relay because emulator
console redirection replies from a different ephemeral host port. This preserves
the production client's connected-peer check instead of weakening it for the test.

## Physical receiver acceptance

The same runner has an explicit physical-device mode. Quit the patchbay first, install
the matching APK, unlock the selected phone, and connect ADB to that device. Run elevated:

```powershell
AudioSink.IntegrationTests.exe --physical ADB_SERIAL PHONE_IPV4 600 C:\path\to\_local\physical.log
```

The duration is the screen-off streaming interval in seconds. The test sends a quiet
synthetic tone through the real per-phone Windows output over LAN, checks authentication
and defaults, tests silence/resume and three stop/reconnect cycles, and removes the
test output. It leaves the phone listening. ADB only controls and reads the specified
phone; audio does not travel through ADB. Logs contain counters, never pairing keys.
Append `--save-pairing` only to retain the tested phone in the Windows app's pairing store.
Packet and AudioTrack counters cannot establish subjective listening quality or latency.
