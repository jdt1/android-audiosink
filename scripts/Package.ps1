param([ValidatePattern('^[0-9]+\.[0-9]+\.[0-9]+(?:-[a-zA-Z0-9.]+)?$')][string]$Version = '0.2.0-alpha.1')
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path $PSScriptRoot -Parent
Push-Location $repoRoot
try {
    dotnet publish windows/AudioSink.Windows -c Release -r win-x64 --self-contained true -o _local/dist/windows
    if ($LASTEXITCODE -ne 0) { throw 'Windows publish failed' }
    & ./android/gradlew.bat -p android assembleDebug testDebugUnitTest lintDebug
    if ($LASTEXITCODE -ne 0) { throw 'Android checks failed' }
    Copy-Item THIRD_PARTY_NOTICES.md _local/dist/windows/THIRD_PARTY_NOTICES.md
    $dotnetRoot = Split-Path (Get-Command dotnet).Source -Parent
    Copy-Item (Join-Path $dotnetRoot 'LICENSE.txt') _local/dist/windows/DOTNET-LICENSE.txt
    Copy-Item (Join-Path $dotnetRoot 'ThirdPartyNotices.txt') _local/dist/windows/DOTNET-ThirdPartyNotices.txt
    @'
Audio Sink - Windows sender prototype

1. Install the Android APK and tap Start listening on the phone.
2. Run AudioSink.Windows.exe from this extracted folder.
3. Enter the phone IPv4 address and pairing key, select your audio source, then Start streaming.

For a dedicated Windows output, install Virtual Audio Cable Lite (free for private home use),
set its playback endpoint as the Windows default and capture its Input entry in the sender.
Mirror output can test an existing output without a virtual cable.

Setup: https://github.com/jdt1/android-audiosink/blob/main/docs/setup.md
Downloads and limitations: https://github.com/jdt1/android-audiosink/releases

This is an unsigned Windows prototype. The APK is debug-signed for sideloading.
Keep all files in this folder together. No separate .NET installation is needed.
'@ | Set-Content -Encoding utf8 _local/dist/windows/START-HERE.txt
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
