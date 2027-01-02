param([switch]$CausalLab)
$ErrorActionPreference='Stop'
if ($env:GITHUB_ACTIONS -cne 'true' -or $env:RUNNER_ENVIRONMENT -cne 'github-hosted') { throw 'Only run in disposable hosted Actions' }
if (@(Get-NetTCPConnection -State Listen -ErrorAction Stop | Where-Object LocalPort -eq 443).Count -ne 0) { throw 'Closed fixture port is already in use' }
$chunk=[guid]::NewGuid().ToString('N').Substring(0,8)
$user='AKWinQA'+$chunk
$root=Join-Path ([Environment]::GetFolderPath('CommonDocuments')) ('AdsKillInventoryQA'+$chunk)
$temp=Join-Path $env:RUNNER_TEMP ('ads-kill-inventory-'+$chunk)
if ($root -notmatch '^C:\\Users\\Public\\Documents\\AdsKillInventoryQA[a-f0-9]{8}$' -or (Test-Path $root) -or (Test-Path $temp)) { throw 'Expected fresh synthetic fixture paths' }
$account=$server=$child=$cert=$childStarted=$null
$cleanupFailed=$false
$verified=$false
function Stop-Reap([Diagnostics.Process]$process) {
    if (!$process) { return }
    if (!$process.HasExited) { Stop-Process -InputObject $process -Force }
    if (!$process.WaitForExit(5000)) { throw 'Exact synthetic process did not reap' }
}
function Find-OwnedNative([Diagnostics.Process]$driver,[datetime]$started,[string]$sid,[string]$expectedExe) {
    if (!$driver) { return $null }
    # Narrow recovery only: exact created driver parent, exact executable
    # name/path, exact fresh synthetic SID and creation identity.
    $found=@(Get-CimInstance Win32_Process -Filter ("ParentProcessId="+$driver.Id+" AND Name='NexusInventoryNativeQa.exe'"))
    if ($found.Count -eq 0) { return $null }
    if ($found.Count -ne 1) { throw 'Unexpected synthetic native child count' }
    $entry=$found[0]
    if (![string]::Equals($entry.ExecutablePath,$expectedExe,[StringComparison]::OrdinalIgnoreCase) -or
        ([datetime]$entry.CreationDate).ToUniversalTime() -lt $started) { throw 'Synthetic child identity mismatch' }
    $owner=Invoke-CimMethod -InputObject $entry -MethodName GetOwnerSid
    if ($owner.ReturnValue -ne 0 -or $owner.Sid -cne $sid) { throw 'Synthetic child owner mismatch' }
    try { $native=[Diagnostics.Process]::GetProcessById([int]$entry.ProcessId) } catch [ArgumentException] { return $null }
    $null=$native.Handle
    if ($native.HasExited) { return $null }
    if (![string]::Equals($native.MainModule.FileName,$expectedExe,[StringComparison]::OrdinalIgnoreCase) -or
        [Math]::Abs(($native.StartTime.ToUniversalTime()-([datetime]$entry.CreationDate).ToUniversalTime()).TotalSeconds) -gt 2) { throw 'Synthetic native process identity changed' }
    return $native
}
New-Item $temp -ItemType Directory | Out-Null
try {
    $certTool='C:\Program Files\Git\usr\bin\openssl.exe'
    & $certTool req -x509 -newkey rsa:2048 -nodes -days 1 -subj '/CN=api.github.com' -addext 'subjectAltName=DNS:api.github.com' -addext 'extendedKeyUsage=serverAuth' -keyout "$temp/leaf.key" -out "$temp/leaf.pem" 2> "$temp/cert.err"
    if ($LASTEXITCODE) { throw 'Fixture certificate generation failed' }
    & $certTool x509 -in "$temp/leaf.pem" -outform DER -out "$temp/leaf.cer"
    if ($LASTEXITCODE) { throw 'Fixture certificate conversion failed' }
    $cert=[Security.Cryptography.X509Certificates.X509Certificate2]::new("$temp/leaf.cer")
    $trusted=Start-Process certutil.exe -ArgumentList '-f','-addstore','Root',"$temp/leaf.cer" -PassThru -RedirectStandardOutput "$temp/trust.log" -RedirectStandardError "$temp/trust.err"
    if (!$trusted.WaitForExit(20000)) { Stop-Reap $trusted; throw 'Ephemeral fixture certificate import timed out' }
    if ($trusted.ExitCode -ne 0) { throw 'Ephemeral fixture trust import failed' }
    $password=ConvertTo-SecureString ("aB#3"+[Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(24))) -AsPlainText -Force
    $account=New-LocalUser -Name $user -Password $password -Description 'Disposable hosted Nexus inventory QA'
    New-Item $root -ItemType Directory | Out-Null
    $sid=$account.SID.Value
    & icacls $root /inheritance:r /grant:r '*S-1-5-32-544:(OI)(CI)F' '*S-1-5-18:(OI)(CI)F' ("*"+$sid+":(OI)(CI)RX") | Out-Null
    if ($LASTEXITCODE) { throw 'Synthetic folder ACL failed' }
    foreach ($log in @('native.log','native.err','driver.status')) {
        New-Item (Join-Path $root $log) -ItemType File | Out-Null
        & icacls (Join-Path $root $log) /grant:r ("*"+$sid+":(M)") | Out-Null
        if ($LASTEXITCODE) { throw 'Synthetic result ACL failed' }
    }
    . "$PSScriptRoot/nexus-inventory-native-digest.ps1"
    $dist=(Resolve-Path nexus-inventory-qa-dist).Path
    $sourceDigest=Assert-InventoryDigest (Join-Path $dist 'NexusInventoryNativeQa.exe') (Join-Path $dist 'SHA256SUMS.txt')
    Copy-Item nexus-inventory-qa-dist/NexusInventoryNativeQa.exe,nexus-inventory-qa-dist/SHA256SUMS.txt,windows/qa/nexus-inventory-native-driver.ps1,windows/qa/nexus-inventory-native-digest.ps1,windows/qa/nexus-inventory-native-process.ps1 -Destination $root
    $stagedDigest=Assert-InventoryDigest (Join-Path $root 'NexusInventoryNativeQa.exe') (Join-Path $root 'SHA256SUMS.txt')
    if ($stagedDigest -cne $sourceDigest) { throw 'Staged native QA executable differs from build receipt' }
    $stop=Join-Path $temp 'server.stop'
    if($CausalLab){
        New-Item (Join-Path $root 'causal.phase') -ItemType File | Out-Null
        & icacls (Join-Path $root 'causal.phase') /grant:r ("*"+$sid+":(M)") | Out-Null
        if ($LASTEXITCODE) { throw 'Synthetic causal phase ACL failed' }
    }
    $timeoutTrace=Join-Path $temp "fixture.timeout"
    $serverArgs=@('-u','windows/qa/nexus-inventory-fixture.py',"$temp/leaf.pem","$temp/leaf.key",$stop,$timeoutTrace)
    if($CausalLab){$serverArgs[1]='windows/qa/nexus-inventory-causal-lab.py';$serverArgs+=@($sid,(Join-Path $root 'causal.phase'),(Join-Path $root 'NexusInventoryNativeQa.exe'),(Join-Path $temp 'causal.trace'))}
    $server=Start-Process python -ArgumentList $serverArgs -RedirectStandardOutput "$temp/fixture.log" -RedirectStandardError "$temp/fixture.err" -PassThru
    for ($i=0;$i -lt 20;$i++) {
        if ($server.HasExited) { throw 'Closed TLS fixture exited' }
        if ((Test-Path "$temp/fixture.log") -and (Select-String -Quiet -SimpleMatch 'NEXUS_INDEX_FIXTURE_READY' "$temp/fixture.log")) { break }
        Start-Sleep -Seconds 1
    }
    if ($server.HasExited -or !(Select-String -Quiet -SimpleMatch 'NEXUS_INDEX_FIXTURE_READY' "$temp/fixture.log")) { throw 'Closed TLS fixture not ready' }
    $credential=[PSCredential]::new(($env:COMPUTERNAME+'\'+$user),$password)
    $pwsh=Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
    $child=Start-Process $pwsh -ArgumentList '-NoLogo','-NoProfile','-NonInteractive','-STA','-File',"$root\nexus-inventory-native-driver.ps1",'-Root',$root -WorkingDirectory $root -Credential $credential -LoadUserProfile -PassThru
    $childStarted=$child.StartTime.ToUniversalTime()
    if (!$child.WaitForExit(150000)) { throw 'Synthetic inventory driver exceeded watchdog' }
    if ($child.ExitCode -ne 0) { throw ('Synthetic inventory driver failed exit '+$child.ExitCode) }
    if (Find-OwnedNative $child $childStarted $sid (Join-Path $root 'NexusInventoryNativeQa.exe')) { throw 'Native QA process not reaped by its driver' }
    if ($server.HasExited) { throw 'Closed TLS fixture exited unexpectedly' }
    # Freeze exact server-side observations before reading the receipt.
    # A failed/hung stop is never a successful qualification.
    New-Item -Path $stop -ItemType File | Out-Null
    if (!$server.WaitForExit(8000)) { throw 'Closed TLS fixture did not settle on stop' }
    if ($server.ExitCode -ne 0) { throw 'Closed TLS fixture stop failed' }
    $receipt=@(python -B windows/qa/nexus-inventory-receipts.py "$temp/fixture.log" "$root/native.log")
    if ($LASTEXITCODE -ne 0 -or $receipt.Count -ne 1 -or $receipt[0] -cne 'NEXUS_INDEX_RECEIPTS_PASS') { throw 'Closed inventory receipt mismatch' }
    $verified=$true
} finally {
    # Only the exact created processes, cert and profile/account are affected.
    # No raw response, credentials, command line or unrelated process logging.
    try { Stop-Reap $child } catch { $cleanupFailed=$true }
    try {
        if ($child -and $account -and $childStarted) {
            $owned=Find-OwnedNative $child $childStarted $account.SID.Value (Join-Path $root 'NexusInventoryNativeQa.exe')
            if ($owned) { Stop-Reap $owned }
        }
    } catch { $cleanupFailed=$true }
    try { Stop-Reap $server } catch { $cleanupFailed=$true }
    if (!$verified) {
        try {
            $diag=@(python -B windows/qa/nexus-inventory-receipts.py --diagnose "$temp/fixture.log" "$root/native.log" "$root/driver.status" 2>$null)
            # Strict finite grammar before reporting failure-only context.
            if ($LASTEXITCODE -eq 0 -and $diag.Count -eq 1 -and $diag[0] -cmatch '^NEXUS_INDEX_DIAG driver=(Missing|Invalid|Profile|InheritedTransport|Policy|TempPaths|RouteSetup|Digest|ReceiptOpen|ReceiptFormat|ExeOpen|Hash|Mismatch|ProcessStart|NativeHandle|WaitNative|NativeExitUnavailable|NativeExit1|NativeExit2|NativeExitOther|NativeReaped|Reap) native=(Missing|Invalid|Pass|EnvironmentGuard|IdentityGuard|EnvironmentCreate|NormalControl|Inventory|PrivateRefusal|Revocation) wire=(Missing|Invalid|Observed) prefix=[0-7] other=([0-9]|[12][0-9]|3[0-2]) unexpected=([0-9]|[12][0-9]|3[0-2]) stopped=[01] exact=[01]$') {
                Write-Host $diag[0]
            } else { Write-Host 'NEXUS_INDEX_DIAG_UNAVAILABLE' }
        } catch { Write-Host 'NEXUS_INDEX_DIAG_UNAVAILABLE' }
        try {
            $reason=@(python -B windows/qa/nexus-inventory-receipts.py --diagnose-reasons "$temp/fixture.log" "$temp/fixture.err" 2>$null)
            $count='([0-9]|[12][0-9]|3[0-2])'
            $grammar='^NEXUS_INDEX_REASONS state=(Observed|Missing|Invalid) first=(none|'+$count+') expected=('+ $count+':){6}'+$count+' reasons=('+ $count+':){9}'+$count+'$'
            if ($LASTEXITCODE -eq 0 -and $reason.Count -eq 1 -and $reason[0] -cmatch $grammar) {
                Write-Host $reason[0]
            } else { Write-Host 'NEXUS_INDEX_REASONS_UNAVAILABLE' }
        } catch { Write-Host 'NEXUS_INDEX_REASONS_UNAVAILABLE' }
        try {
            $timing=@(python -B windows/qa/nexus-inventory-receipts.py --diagnose-timeouts "$temp/fixture.log" "$temp/fixture.err" "$temp/fixture.timeout" 2>$null)
            $count='([0-9]|[12][0-9]|3[0-2])'
            $grammar='^NEXUS_INDEX_TIMEOUTS state=(Observed|Missing|Invalid) stages=('+ $count+':){5}'+$count+'$'
            if ($LASTEXITCODE -eq 0 -and $timing.Count -eq 1 -and $timing[0] -cmatch $grammar) {
                Write-Host $timing[0]
            } else { Write-Host 'NEXUS_INDEX_TIMEOUTS_UNAVAILABLE' }
        } catch { Write-Host 'NEXUS_INDEX_TIMEOUTS_UNAVAILABLE' }
    }
    if($CausalLab){
        $trace=Join-Path $temp 'causal.trace'
        if(Test-Path -LiteralPath $trace){
            $lines=@(Get-Content -LiteralPath $trace)
            $grammar='^NEXUS_CAUSAL_CONNECTION n=([1-9]|[12][0-9]|3[0-2]) owner=(RuntimeLineage|RuntimeSidOnly|Native|OtherSid|OtherImage|Unknown) phase=(BeforeEnvironment|EnvironmentReady|BeforeController|ControllerReady|BeforeSeed|SeedNavigation|SeedRequest|SeedCompleted|BeforeEcho|EchoNavigation|EchoRequest|EchoCompleted|Strict|Unknown) terminal=(REQUEST_LINE_ZERO|REQUEST_LINE_SOME|HEADERS_SOME|RESPONSE|FLUSH|UNKNOWN|Http|Finished)
            $certPath="Cert:\LocalMachine\Root\"+$cert.Thumbprint
            if (Test-Path $certPath) { Remove-Item -LiteralPath $certPath -Force }
            if (Test-Path $certPath) { throw 'Ephemeral certificate still present' }
        }
    } catch { $cleanupFailed=$true }
    if ($account) {
        try {
            # Wait for the own disposable profile, never kill another process.
            for ($n=0;$n -lt 10;$n++) {
                $own=Get-CimInstance Win32_UserProfile -Filter ("SID='"+$account.SID.Value+"'")
                if (!$own -or !$own.Loaded) { break }
                Start-Sleep -Seconds 1
            }
            if ($own -and $own.Loaded) { throw 'Synthetic profile still loaded' }
            if ($own) { $own | Remove-CimInstance }
        } catch { $cleanupFailed=$true }
        try { Remove-LocalUser -SID $account.SID } catch { $cleanupFailed=$true }
    }
    try { if (Test-Path $root) { Remove-Item -LiteralPath $root -Recurse -Force } } catch { $cleanupFailed=$true }
    try { if (Test-Path $temp) { Remove-Item -LiteralPath $temp -Recurse -Force } } catch { $cleanupFailed=$true }
    if ($cleanupFailed) { throw 'Synthetic inventory fixture cleanup incomplete' }
}
if (!$verified) { throw 'Closed inventory verification absent' }
Write-Host 'NEXUS_INDEX_RECEIPTS_PASS'

            if($lines.Count -eq 0 -or $lines.Count -gt 32 -or @($lines|Where-Object {$_ -cnotmatch $grammar}).Count -ne 0){Write-Host 'NEXUS_CAUSAL_TRACE_INVALID'}else{$lines|Write-Host}
        }else{Write-Host 'NEXUS_CAUSAL_TRACE_MISSING'}
    }
    try {
        if ($cert) {
            $certPath="Cert:\LocalMachine\Root\"+$cert.Thumbprint
            if (Test-Path $certPath) { Remove-Item -LiteralPath $certPath -Force }
            if (Test-Path $certPath) { throw 'Ephemeral certificate still present' }
        }
    } catch { $cleanupFailed=$true }
    if ($account) {
        try {
            # Wait for the own disposable profile, never kill another process.
            for ($n=0;$n -lt 10;$n++) {
                $own=Get-CimInstance Win32_UserProfile -Filter ("SID='"+$account.SID.Value+"'")
                if (!$own -or !$own.Loaded) { break }
                Start-Sleep -Seconds 1
            }
            if ($own -and $own.Loaded) { throw 'Synthetic profile still loaded' }
            if ($own) { $own | Remove-CimInstance }
        } catch { $cleanupFailed=$true }
        try { Remove-LocalUser -SID $account.SID } catch { $cleanupFailed=$true }
    }
    try { if (Test-Path $root) { Remove-Item -LiteralPath $root -Recurse -Force } } catch { $cleanupFailed=$true }
    try { if (Test-Path $temp) { Remove-Item -LiteralPath $temp -Recurse -Force } } catch { $cleanupFailed=$true }
    if ($cleanupFailed) { throw 'Synthetic inventory fixture cleanup incomplete' }
}
if (!$verified) { throw 'Closed inventory verification absent' }
Write-Host 'NEXUS_INDEX_RECEIPTS_PASS'
