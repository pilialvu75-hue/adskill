$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -cne 'true' -or $env:RUNNER_ENVIRONMENT -cne 'github-hosted') { throw 'Disposable hosted CI only' }
$smokeClock = [Diagnostics.Stopwatch]::StartNew()
$smokeStage = 'initialization'
$smokeLogId = [guid]::NewGuid().ToString('N')
$lastQuietLog = $null
# This step has a fixed 480-second workflow timeout. Reserve 30 seconds for
# reporting/cleanup; never extend any existing individual timeout.
function Get-StageWaitMs([long]$elapsedMs,[int]$capMs) {
  $remaining = 450000L - $elapsedMs
  if ($remaining -le 0) { return 0 }
  return [int][Math]::Min([long]$capMs,$remaining)
}
function Begin-SmokeStage([string]$name) {
  $script:smokeStage = $name
  Write-Host ("SMOKE_STAGE_BEGIN {0} elapsed_ms={1}" -f $name,$smokeClock.ElapsedMilliseconds)
  if ((Get-StageWaitMs $smokeClock.ElapsedMilliseconds 90000) -le 0) {
    throw ("Overall smoke budget exhausted before " + $name)
  }
}
function End-SmokeStage {
  Write-Host ("SMOKE_STAGE_END {0} elapsed_ms={1}" -f $smokeStage,$smokeClock.ElapsedMilliseconds)
  if ((Get-StageWaitMs $smokeClock.ElapsedMilliseconds 90000) -le 0) {
    throw ("Overall smoke budget exhausted at " + $smokeStage)
  }
}
Begin-SmokeStage 'pristine-profile-and-inputs'
$setup = (Resolve-Path installer-dist/AdsKill-Windows-v0.2.3-beta14-win-x64-Setup.exe).Path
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
function Run-Quiet($path,[string]$stage) {
  Begin-SmokeStage $stage
  $script:lastQuietLog = Join-Path $env:RUNNER_TEMP ("adskill-smoke-{0}-{1}.log" -f $smokeLogId,$stage)
  $p = Start-Process -FilePath $path -ArgumentList '/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART',('/LOG="' + $lastQuietLog + '"') -PassThru
  $wait = Get-StageWaitMs $smokeClock.ElapsedMilliseconds 90000
  if ($wait -le 0 -or !$p.WaitForExit($wait)) {
    if (!$p.HasExited) { Stop-Process -Id $p.Id }
    throw "Installer timed out: $stage"
  }
  if ($p.ExitCode -ne 0) { throw "Installer exit code: $($p.ExitCode) ($stage)" }
  End-SmokeStage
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
End-SmokeStage
$app = $null
try {
  $oldSetup = Join-Path $env:RUNNER_TEMP 'AdsKill-Windows-v0.2.3-beta13-win-x64-Setup.exe'
  $oldUrl = 'https://github.com/pilialvu75-hue/adskill/releases/download/adskill-windows-v0.2.3-beta13/AdsKill-Windows-v0.2.3-beta13-win-x64-Setup.exe'
  Begin-SmokeStage 'predecessor-download-and-digest'
  $downloadSeconds = [int][Math]::Floor((Get-StageWaitMs $smokeClock.ElapsedMilliseconds 90000) / 1000)
  if ($downloadSeconds -lt 1) { throw 'Overall smoke budget exhausted before predecessor download' }
  Invoke-WebRequest -UseBasicParsing -Uri $oldUrl -OutFile $oldSetup -TimeoutSec $downloadSeconds
  if ((Get-FileHash -LiteralPath $oldSetup -Algorithm SHA256).Hash -ine
      '3c3a2222e3933b42d3cf394d2f1de53c10e1ff65a0abab184b8a8bd0f5fd89a3') {
    throw 'Published beta13 Setup digest did not match'
  }
  End-SmokeStage
  Run-Quiet $oldSetup 'predecessor-install'
  Begin-SmokeStage 'predecessor-version'
  if ((Get-Item -LiteralPath $exe).VersionInfo.ProductVersion -notmatch '^0\.2\.3-beta13([+]|$)') {
    throw 'Expected published beta13 before replacement'
  }
  End-SmokeStage
  Run-Quiet $setup 'candidate-install'
  Begin-SmokeStage 'candidate-registration-hash-brand-shortcuts'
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
  End-SmokeStage
  Begin-SmokeStage 'desktop-shortcut-launch'
  Start-Process -FilePath $desktop
  for ($i = 0; $i -lt 50; $i++) {
    if ((Get-StageWaitMs $smokeClock.ElapsedMilliseconds 250) -le 0) { throw 'Overall smoke budget exhausted during shortcut launch' }
    $app = Get-Process -Name 'AdsKill.Windows' -ErrorAction SilentlyContinue |
      Where-Object { $_.Path -ieq $exe -and $_.MainWindowHandle -ne 0 } | Select-Object -First 1
    if ($app) { break }
    $sleep = Get-StageWaitMs $smokeClock.ElapsedMilliseconds 250
    if ($sleep -le 0) { throw 'Overall smoke budget exhausted during shortcut launch' }
    Start-Sleep -Milliseconds $sleep
  }
  if (!$app -or $app.MainWindowTitle -notmatch '^ADS Kill') { throw 'ADS Kill did not open from desktop shortcut' }
  End-SmokeStage
  Begin-SmokeStage 'normal-app-close'
  $null = $app.CloseMainWindow()
  $closeWait = Get-StageWaitMs $smokeClock.ElapsedMilliseconds 5000
  if ($closeWait -le 0 -or !$app.WaitForExit($closeWait)) { throw 'ADS Kill did not close normally' }
  End-SmokeStage
  Run-Quiet $setup 'candidate-reinstall'
  Begin-SmokeStage 'reinstall-favorites-and-registration'
  if ((Get-FileHash -LiteralPath $profileFile -Algorithm SHA256).Hash -cne $initialDigest) { throw 'Favorites changed on reinstall' }
  if (!(Test-Path -LiteralPath $desktop) -or !(Test-Path -LiteralPath $start) -or !(Test-Path -LiteralPath $key)) { throw 'Reinstallation did not preserve the registered app' }
  End-SmokeStage
  Run-Quiet $uninstall 'candidate-uninstall'
  Begin-SmokeStage 'uninstall-removal-and-favorites'
  foreach ($path in @($exe, $key, $desktop, $start)) {
    if (Test-Path -LiteralPath $path) { throw "Uninstall did not remove: $path" }
  }
  if ((Get-FileHash -LiteralPath $profileFile -Algorithm SHA256).Hash -cne $initialDigest) { throw 'Uninstall changed Favorites' }
  End-SmokeStage
  Begin-SmokeStage 'setup-checksum-and-authenticode'
  (Get-FileHash -LiteralPath $setup -Algorithm SHA256).Hash + '  ' + (Split-Path -Leaf $setup) |
    Set-Content -LiteralPath 'installer-dist/SHA256SUMS.txt' -Encoding ASCII
  Write-Host ("ADS Kill Setup Authenticode status: " + (Get-AuthenticodeSignature $setup).Status)
  End-SmokeStage
  Write-Host "PASS: verified published beta13 to beta14 per-user setup, native icons and shortcuts, desktop launch, in-place reinstall, uninstall and retained Favorites."
} catch {
  Write-Host ("SMOKE_STAGE_FAILED {0} elapsed_ms={1}" -f $smokeStage,$smokeClock.ElapsedMilliseconds)
  if ($lastQuietLog -and (Test-Path -LiteralPath $lastQuietLog -PathType Leaf)) {
    Write-Host ("SMOKE_LAST_INSTALLER_LOG " + (Split-Path -Leaf $lastQuietLog))
    Get-Content -LiteralPath $lastQuietLog -Tail 32 -ErrorAction Continue |
      ForEach-Object { Write-Host ("SMOKE_INSTALLER " + $_) }
  }
  throw
} finally {
  if ($app -and !$app.HasExited) { Stop-Process -Id $app.Id -ErrorAction SilentlyContinue }
}
