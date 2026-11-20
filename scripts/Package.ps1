param([ValidatePattern('^[0-9]+\.[0-9]+\.[0-9]+(?:-[a-zA-Z0-9.]+)?$')][string]$Version = '0.4.0-alpha.1')
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path $PSScriptRoot -Parent
Push-Location $repoRoot
try {
    dotnet publish windows/AudioSink.Windows -c Release -r win-x64 --self-contained true -o _local/dist/windows
    if ($LASTEXITCODE -ne 0) { throw 'Windows publish failed' }
    & ./android/gradlew.bat -p android assembleDebug testDebugUnitTest lintDebug
    if ($LASTEXITCODE -ne 0) { throw 'Android checks failed' }
    Copy-Item THIRD_PARTY_NOTICES.md _local/dist/windows/THIRD_PARTY_NOTICES.md
    Copy-Item LICENSE _local/dist/windows/LICENSE
    New-Item -ItemType Directory -Force _local/dist/windows/assets | Out-Null
    Copy-Item assets/BRANDING.md _local/dist/windows/assets/BRANDING.md
    $dotnetRoot = Split-Path (Get-Command dotnet).Source -Parent
    Copy-Item (Join-Path $dotnetRoot 'LICENSE.txt') _local/dist/windows/DOTNET-LICENSE.txt
    Copy-Item (Join-Path $dotnetRoot 'ThirdPartyNotices.txt') _local/dist/windows/DOTNET-ThirdPartyNotices.txt
    @'
Audio Sink - Windows patchbay prototype

1. Install the matching v0.4 Android build and tap Start listening.
2. Run AudioSink.Windows.exe from this extracted folder and allow the administrator prompt.
3. Enter the phone IPv4 address and pairing key, then Pair phone.
4. Select Audio Sink - <phone name> in Windows sound settings.

Optional local installation: run Install-Windows.ps1 from PowerShell. It creates
desktop and Start menu shortcuts and preserves saved pairings. After reboot,
open Audio Sink again; automatic startup is not enabled.

Requires the compatible Steam Streaming Speakers driver already installed on the PC.
No driver is bundled. A clean-PC driver installer is not part of this prototype.
Each connected phone gets its own output. Offline phones lose their output.
Closing the window keeps streaming in the tray; use Quit and remove outputs to stop.

Setup: see WINDOWS-PATCHBAY.md included in this folder.
Downloads and limitations: https://github.com/jdt1/android-audiosink/releases

This is an unsigned Windows prototype. The APK is debug-signed for sideloading.
Keep all files in this folder together. No separate .NET installation is needed.
'@ | Set-Content -Encoding utf8 _local/dist/windows/START-HERE.txt
    Copy-Item docs/windows-patchbay.md _local/dist/windows/WINDOWS-PATCHBAY.md
    Copy-Item scripts/Install-Windows.ps1 _local/dist/windows/Install-Windows.ps1
    $revision = git rev-parse HEAD
    if ($LASTEXITCODE -ne 0) { throw 'Cannot identify source revision' }
    $sourceState = if (git status --porcelain) { 'uncommitted changes' } else { 'clean' }
    @("Version: $Version", "Source commit: $revision", "Source state: $sourceState") |
        Set-Content -Encoding utf8 _local/dist/windows/BUILD-INFO.txt
    New-Item -ItemType Directory -Force _local/release | Out-Null
    $zip = "_local/release/audiosink-windows-x64-$Version.zip"
    $apk = "_local/release/audiosink-android-$Version.apk"
    Compress-Archive -Path _local/dist/windows/* -DestinationPath $zip -Force
    Copy-Item android/app/build/outputs/apk/debug/app-debug.apk $apk -Force
    @($zip,$apk) | ForEach-Object {
        $hash = Get-FileHash -LiteralPath $_ -Algorithm SHA256
        $hash.Hash.ToLowerInvariant() + '  ' + (Split-Path $_ -Leaf)
    } | Set-Content -Encoding ascii _local/release/SHA256SUMS.txt
    Get-Item $zip,$apk | Select-Object Name,Length
} finally { Pop-Location }
