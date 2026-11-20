param([string]$BundleDirectory)
$ErrorActionPreference = 'Stop'
if (-not $BundleDirectory) {
    $BundleDirectory = if (Test-Path -LiteralPath (Join-Path $PSScriptRoot 'AudioSink.Windows.exe')) {
        $PSScriptRoot
    } else { Join-Path $PSScriptRoot '../_local/dist/windows' }
}
$source = (Resolve-Path -LiteralPath $BundleDirectory).Path
if (-not (Test-Path -LiteralPath (Join-Path $source 'AudioSink.Windows.exe'))) {
    throw 'Select the extracted Windows bundle containing AudioSink.Windows.exe.'
}
if (Get-Process -Name AudioSink.Windows -ErrorAction SilentlyContinue) {
    throw 'Quit Audio Sink using its tray menu before installing an update.'
}
$driver = Get-CimInstance Win32_PnPSignedDriver | Where-Object {
    $_.DeviceName -eq 'Steam Streaming Speakers' -and $_.IsSigned
}
if (-not $driver) {
    throw 'The compatible Steam Streaming Speakers driver is required. This installer does not install or download a driver. See WINDOWS-PATCHBAY.md.'
}
$destination = Join-Path $env:LOCALAPPDATA 'JDT/AudioSink/app'
if ($source.TrimEnd('\', '/') -eq $destination.TrimEnd('\', '/')) {
    throw 'Extract the update to another folder before running this installer.'
}
New-Item -ItemType Directory -Path $destination -Force | Out-Null
Copy-Item -Path (Join-Path $source '*') -Destination $destination -Recurse -Force
$shell = New-Object -ComObject WScript.Shell
foreach ($folder in @([Environment]::GetFolderPath('Desktop'), [Environment]::GetFolderPath('Programs'))) {
    $shortcut = $shell.CreateShortcut((Join-Path $folder 'Audio Sink.lnk'))
    $shortcut.TargetPath = Join-Path $destination 'AudioSink.Windows.exe'
    $shortcut.WorkingDirectory = $destination
    $shortcut.Description = 'Stream Windows audio to your paired Android phone over LAN'
    $shortcut.Save()
}
Write-Output "Installed: $destination"
Write-Output 'Open Audio Sink from the desktop or Start menu and allow its administrator prompt.'
Write-Output 'Saved pairings are preserved. Automatic startup and Windows default audio settings are unchanged.'
