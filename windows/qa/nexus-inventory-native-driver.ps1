param([Parameter(Mandatory=$true)][string]$Root)
$ErrorActionPreference='Stop'
if ($Root -notmatch '^C:\\Users\\Public\\Documents\\AdsKillInventoryQA[a-f0-9]{8}$') { throw 'Unexpected inventory QA pathname' }
$id=[Security.Principal.WindowsIdentity]::GetCurrent()
$principal=[Security.Principal.WindowsPrincipal]::new($id)
$name=$id.Name.Split('\')[-1]
if ($principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator) -or $name -cnotmatch '^AKWinQA[a-f0-9]{8}$' -or
    $Root.Substring($Root.Length-8) -cne $name.Substring($name.Length-8)) { throw 'Expected exact synthetic non-admin identity' }
$statusPath=Join-Path $Root 'driver.status'
# Fixed best-effort diagnostic only; it neither grants nor changes authority.
function Mark([string]$stage) {
    try { Set-Content -LiteralPath $statusPath -Value $stage -Encoding ascii -ErrorAction Stop } catch {}
}
Mark 'Profile'
$profile=[Environment]::GetFolderPath('UserProfile','DoNotVerify')
if (!$profile -or [IO.Path]::GetFileName($profile) -cne $name) { $profile=Join-Path 'C:\Users' $name }
if ($profile -cne (Join-Path 'C:\Users' $name) -or !(Test-Path -LiteralPath $profile -PathType Container)) { throw 'Synthetic profile unavailable' }
if ((Get-Item -LiteralPath $profile).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Synthetic profile is a reparse point' }
Mark 'InheritedTransport'
# Refuse inherited transport overrides rather than inspect values.
if (@(Get-ChildItem Env: | Where-Object { $_.Name -like 'WEBVIEW2_*' -or $_.Name -in @('HTTPS_PROXY','HTTP_PROXY','ALL_PROXY','NO_PROXY') }).Count -ne 0) { throw 'Unexpected inherited transport override' }
Mark 'Policy'
foreach ($key in @('HKCU:\Software\Policies\Microsoft\Edge\WebView2','HKLM:\Software\Policies\Microsoft\Edge\WebView2','HKLM:\Software\WOW6432Node\Policies\Microsoft\Edge\WebView2')) {
    if (Test-Path -LiteralPath $key) { throw 'Unexpected WebView2 policy override' }
}
Mark 'TempPaths'
$local=Join-Path $profile 'AppData\Local'
$env:LOCALAPPDATA=$local
$env:TEMP=Join-Path $local 'Temp'
$env:TMP=$env:TEMP
$env:DOTNET_BUNDLE_EXTRACT_BASE_DIR=Join-Path $local 'AdsKillInventoryBundleQA'
New-Item $env:TEMP,$env:DOTNET_BUNDLE_EXTRACT_BASE_DIR -ItemType Directory -Force | Out-Null
if (@(Get-Item -LiteralPath $local,$env:TEMP,$env:DOTNET_BUNDLE_EXTRACT_BASE_DIR | Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint }).Count -ne 0) { throw 'Unexpected synthetic path reparse point' }
Mark 'RouteSetup'
# Process-only resolver mapping, exactly the closed fixture pattern. No normal
# browser profile, system proxy, hosts file, certificate bypass or public URL.
$env:WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS='--host-resolver-rules="MAP api.github.com 127.0.0.1, MAP * ~NOTFOUND" --no-proxy-server'
$env:HTTPS_PROXY='http://127.0.0.1:1'
$env:HTTP_PROXY=$env:HTTPS_PROXY
$env:ALL_PROXY=$env:HTTPS_PROXY
$env:NO_PROXY=''
$env:GITHUB_ACTIONS='true'
$env:RUNNER_ENVIRONMENT='github-hosted'
$env:ADS_NEXUS_INVENTORY_QA='closed-tls'
Mark 'Digest'
$exe=Join-Path $Root 'NexusInventoryNativeQa.exe'
$digest=(Get-Content -LiteralPath (Join-Path $Root 'SHA256SUMS.txt') -Raw).Trim()
if ($digest -cnotmatch '^[A-F0-9]{64}$' -or (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash -cne $digest) { throw 'Incorrect native QA executable digest' }
$p=$null
$nativeSuccess=$false
try {
    Mark 'ProcessStart'
    $p=Start-Process -FilePath $exe -WorkingDirectory $Root -RedirectStandardOutput (Join-Path $Root 'native.log') -RedirectStandardError (Join-Path $Root 'native.err') -PassThru
    Mark 'WaitNative'
    if (!$p.WaitForExit(120000)) { throw 'Native inventory QA exceeded bounded watchdog' }
    if ($p.ExitCode -ne 0) {
        switch ($p.ExitCode) { 1 { Mark 'NativeExit1' } 2 { Mark 'NativeExit2' } default { Mark 'NativeExitOther' } }
        throw ('Native inventory QA failed exit ' + $p.ExitCode)
    }
    $nativeSuccess=$true
} finally {
    if ($p) {
        try {
            if (!$p.HasExited) { Stop-Process -InputObject $p -Force -ErrorAction Stop }
            if (!$p.WaitForExit(5000)) { throw 'Exact native QA process did not reap' }
            if ($nativeSuccess) { Mark 'NativeReaped' }
        } catch { Mark 'Reap'; throw }
    }
}
