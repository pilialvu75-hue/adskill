$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -cne 'true') { throw 'Disposable CI only' }
$setup = (Resolve-Path installer-dist/AdsKill-Windows-v0.2.3-beta11-win-x64-Setup.exe).Path
$dir = Join-Path $env:LOCALAPPDATA 'Programs\AIVEXUS\ADS Kill'
$exe = Join-Path $dir 'AdsKill.Windows.exe'
$uninstall = Join-Path $dir 'unins000.exe'
$key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{09A3B174-2F56-469A-910E-CABC0D03858F}_is1'
$desktop = Join-Path ([Environment]::GetFolderPath('Desktop')) 'ADS Kill.lnk'
$start = Join-Path ([Environment]::GetFolderPath('Programs')) 'ADS Kill.lnk'
$profileFile = Join-Path $env:LOCALAPPDATA 'AdsKill\saved-sites-v1.txt'
foreach ($p in @($dir, $key, $desktop, $start, $profileFile)) {
  if (Test-Path -LiteralPath $p) { throw 'Refusing to overwrite an existing installation or Favorites' }
}
function Run-Quiet($path) {
  $p = Start-Process -FilePath $path -ArgumentList '/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART' -PassThru
  if (!$p.WaitForExit(90000)) { Stop-Process -Id $p.Id; throw 'Installer timed out' }
  if ($p.ExitCode -ne 0) { throw "Installer exit code: $($p.ExitCode)" }
}
Add-Type -AssemblyName System.Drawing
function Check-Brand($path) {
  $icon = [System.Drawing.Icon]::ExtractAssociatedIcon($path)
  if (!$icon) { throw 'Missing executable icon' }
  $bitmap = $icon.ToBitmap()
  try {
    $mint = 0
    for ($x = 0; $x -lt $bitmap.Width; $x++) {
      for ($y = 0; $y -lt $bitmap.Height; $y++) {
        $p = $bitmap.GetPixel($x,$y)
        if ($p.G -gt 180 -and $p.R -lt 100 -and $p.B -gt 110 -and $p.A -gt 200) { $mint++ }
      }
    }
    if ($mint -lt 8) { throw 'Expected Android-derived mint shield absent from icon' }
  } finally { $bitmap.Dispose(); $icon.Dispose() }
}
$null = New-Item -ItemType Directory -Force (Split-Path $profileFile)
'https://example.net/favorites/fixture' | Set-Content -LiteralPath $profileFile -Encoding ASCII
$initialDigest = (Get-FileHash -LiteralPath $profileFile -Algorithm SHA256).Hash
$expected = (Get-FileHash -LiteralPath 'dist/AdsKill.Windows.exe' -Algorithm SHA256).Hash
$app = $null
try {
  $oldSetup = Join-Path $env:RUNNER_TEMP 'AdsKill-Windows-v0.2.3-beta10-win-x64-Setup.exe'
  $oldUrl = 'https://github.com/pilialvu75-hue/adskill/releases/download/adskill-windows-v0.2.3-beta10/AdsKill-Windows-v0.2.3-beta10-win-x64-Setup.exe'
  Invoke-WebRequest -UseBasicParsing -Uri $oldUrl -OutFile $oldSetup -TimeoutSec 90
  if ((Get-FileHash -LiteralPath $oldSetup -Algorithm SHA256).Hash -ine
      'bd502b52360cf163d4c2d942ff73016b38960267906065e7f8ae9f7d3c0b5698') {
    throw 'Published beta10 Setup digest did not match'
  }
  Run-Quiet $oldSetup
  if ((Get-Item -LiteralPath $exe).VersionInfo.ProductVersion -notmatch '^0\.2\.3-beta10([+]|$)') {
    throw 'Expected published beta10 before replacement'
  }
  Run-Quiet $setup
  if (!(Test-Path -LiteralPath $key)) { throw 'Missing per-user uninstall registration' }
  if ((Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash -cne $expected) { throw 'Wrong installed executable' }
  Check-Brand $setup
  Check-Brand $exe
  $shell = New-Object -ComObject WScript.Shell
  foreach ($path in @($desktop, $start)) {
    if (!(Test-Path -LiteralPath $path)) { throw "Missing shortcut: $path" }
    $link = $shell.CreateShortcut($path)
    if ($link.TargetPath -ine $exe -or ($link.IconLocation -split ',')[0] -ine $exe -or $link.Arguments) { throw 'Incorrect shortcut target, icon or arguments' }
  }
  Start-Process -FilePath $desktop
  for ($i = 0; $i -lt 50; $i++) {
    $app = Get-Process -Name 'AdsKill.Windows' -ErrorAction SilentlyContinue |
      Where-Object { $_.Path -ieq $exe -and $_.MainWindowHandle -ne 0 } | Select-Object -First 1
    if ($app) { break }
    Start-Sleep -Milliseconds 250
  }
  if (!$app -or $app.MainWindowTitle -notmatch '^ADS Kill') { throw 'ADS Kill did not open from desktop shortcut' }
  $null = $app.CloseMainWindow()
  if (!$app.WaitForExit(5000)) { throw 'ADS Kill did not close normally' }
  Run-Quiet $setup
  if ((Get-FileHash -LiteralPath $profileFile -Algorithm SHA256).Hash -cne $initialDigest) { throw 'Favorites changed on reinstall' }
  if (!(Test-Path -LiteralPath $desktop) -or !(Test-Path -LiteralPath $start) -or !(Test-Path -LiteralPath $key)) { throw 'Reinstallation did not preserve the registered app' }
  Run-Quiet $uninstall
  foreach ($path in @($exe, $key, $desktop, $start)) {
    if (Test-Path -LiteralPath $path) { throw "Uninstall did not remove: $path" }
  }
  if ((Get-FileHash -LiteralPath $profileFile -Algorithm SHA256).Hash -cne $initialDigest) { throw 'Uninstall changed Favorites' }
  (Get-FileHash -LiteralPath $setup -Algorithm SHA256).Hash + '  ' + (Split-Path -Leaf $setup) |
    Set-Content -LiteralPath 'installer-dist/SHA256SUMS.txt' -Encoding ASCII
  Write-Host "PASS: verified published beta10 to beta11 per-user setup, native icons and shortcuts, desktop launch, in-place reinstall, uninstall and retained Favorites."
  Write-Host ("ADS Kill Setup Authenticode status: " + (Get-AuthenticodeSignature $setup).Status)
} finally {
  if ($app -and !$app.HasExited) { Stop-Process -Id $app.Id -ErrorAction SilentlyContinue }
}
