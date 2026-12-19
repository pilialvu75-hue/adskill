param([switch]$Child,[string]$Slot)
$ErrorActionPreference = 'Stop'
if ($Child) {
    $id = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = [Security.Principal.WindowsPrincipal]::new($id)
    if ($id.Name.Split('\')[-1] -notmatch '^AKTorQA[a-f0-9]{8}$' -or
        $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator) -or
        $Slot -notmatch '^C:\\Users\\Public\\Documents\\AdsKillTorQA[a-f0-9]{8}$') { throw 'Refusing a non-disposable or elevated launch' }
    $scratch = Join-Path $Slot 'scratch'
    $receipt = Join-Path $scratch 'receipt.txt'
    $worker = $null
    try {
        Add-Content -LiteralPath $receipt -Value 'NON_ELEVATED_CHILD_ENTRY'
        $env:TEMP = $scratch
        $env:TMP = $scratch
        $bin = Join-Path $Slot 'tor.exe'
        $sha = [Security.Cryptography.SHA256]::Create()
        $stream = [IO.File]::OpenRead($bin)
        try { $actual = [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-','') }
        finally { $stream.Dispose(); $sha.Dispose() }
        if ($actual -cne '67A4E82AF0FF88E04D0CDA06D185CE9F140001F182D485295F6E0442925ABF43') {
            throw 'Unexpected runtime bytes'
        }
        $stdout = Join-Path $scratch 'tor.txt'
        $stderr = Join-Path $scratch 'tor-err.txt'
        $worker = Start-Process -FilePath $bin -WorkingDirectory $scratch -ArgumentList @(
            '--defaults-torrc',(Join-Path $Slot 'empty.torrc'),'-f',(Join-Path $Slot 'offline.torrc'),
            '--DataDirectory',(Join-Path $scratch 'state')
        ) -RedirectStandardOutput $stdout -RedirectStandardError $stderr -PassThru -NoNewWindow
        Add-Content -LiteralPath $receipt -Value ('WORKER_PID=' + $worker.Id)
        $deadline = [DateTime]::UtcNow.AddSeconds(35)
        while (![IO.File]::Exists((Join-Path $Slot 'stop.flag'))) {
            if ($worker.HasExited) { throw ('Worker exited before explicit stop; code ' + $worker.ExitCode) }
            if ([DateTime]::UtcNow -gt $deadline) { throw 'Explicit stop signal was not received' }
            [Threading.Thread]::Sleep(200)
        }
        if ($worker.HasExited) { throw 'Worker was already gone when told to stop' }
        Stop-Process -Id $worker.Id -Force
        if (!$worker.WaitForExit(6000)) { throw 'Local stop did not complete' }
        Add-Content -LiteralPath $receipt -Value 'EXPLICIT_FORCE_STOP_OBSERVED'
    } catch {
        Add-Content -LiteralPath $receipt -Value ('FAIL ' + $_.Exception.GetType().Name + ': ' + $_.Exception.Message)
        throw
    } finally {
        if ($worker -and !$worker.HasExited) { Stop-Process -Id $worker.Id -Force -ErrorAction SilentlyContinue }
    }
    exit 0
}

if ($env:GITHUB_ACTIONS -cne 'true' -or $env:RUNNER_ENVIRONMENT -cne 'github-hosted') {
    throw 'Only run this audit on a disposable hosted Actions runner'
}
$chunk = [guid]::NewGuid().ToString('N').Substring(0,8)
$user = 'AKTorQA' + $chunk
$root = Join-Path ([Environment]::GetFolderPath('CommonDocuments')) ('AdsKillTorQA' + $chunk)
$scratch = Join-Path $root 'scratch'
$receipt = Join-Path $scratch 'receipt.txt'
$account = $launcher = $null
$workerPid = 0
$cleanupComplete = $false
try {
    $exe = (Resolve-Path './audit/runtime/tor.exe').Path
    if ((Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash -cne '67A4E82AF0FF88E04D0CDA06D185CE9F140001F182D485295F6E0442925ABF43') {
        throw 'Expected exact detached-signature-verified Tor runtime'
    }
    Write-Host ('WINDOWS_PE_AUTHENTICODE_STATUS=' + (Get-AuthenticodeSignature -LiteralPath $exe).Status)
    $pw = ConvertTo-SecureString ("aB#3" + [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(24))) -AsPlainText -Force
    $account = New-LocalUser -Name $user -Password $pw -Description 'Disposable Tor offline hosted audit'
    New-Item $root -ItemType Directory | Out-Null
    $sid = $account.SID.Value
    & icacls $root /inheritance:r /grant:r '*S-1-5-32-544:(OI)(CI)F' '*S-1-5-18:(OI)(CI)F' ("*"+$sid+":(OI)(CI)RX") | Out-Null
    if ($LASTEXITCODE) { throw 'Unable to confine runtime ACL' }
    New-Item $scratch -ItemType Directory | Out-Null
    & icacls $scratch /grant:r ("*"+$sid+":(OI)(CI)M") | Out-Null
    if ($LASTEXITCODE) { throw 'Unable to confine scratch ACL' }
    Copy-Item $exe (Join-Path $root 'tor.exe')
    Copy-Item $PSCommandPath (Join-Path $root 'worker.ps1')
    New-Item (Join-Path $root 'empty.torrc') -ItemType File | Out-Null
    @'
DisableNetwork 1
ClientOnly 1
SafeSocks 1
SafeLogging 1
SocksPort 0
ControlPort 0
HTTPTunnelPort 0
DNSPort 0
TransPort 0
NATDPort 0
ORPort 0
DirPort 0
Log notice stdout
'@ | Set-Content -LiteralPath (Join-Path $root 'offline.torrc') -Encoding ascii
    $credential = [PSCredential]::new(($env:COMPUTERNAME + '\' + $user),$pw)
    $powershell = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
    $launcher = Start-Process $powershell -ArgumentList '-NoLogo','-NoProfile','-NonInteractive','-File',"$root\worker.ps1",'-Child','-Slot',$root -WorkingDirectory $root -Credential $credential -LoadUserProfile -PassThru
    for ($i=0; $i -lt 100; $i++) {
        if ($launcher.HasExited) { throw 'Synthetic standard worker launcher exited early' }
        if (Test-Path -LiteralPath $receipt) {
            $line = Get-Content -LiteralPath $receipt | Where-Object { $_ -match '^WORKER_PID=\d+$' } | Select-Object -First 1
            if ($line) { $workerPid = [int]($line.Split('=')[1]); break }
        }
        Start-Sleep -Milliseconds 200
    }
    if ($workerPid -le 0) { throw 'Did not observe actual worker PID' }
    $running = Get-CimInstance Win32_Process -Filter "ProcessId=$workerPid"
    if (!$running -or $running.ExecutablePath -ine (Join-Path $root 'tor.exe')) { throw 'Worker image mismatch' }
    $owner = Invoke-CimMethod -InputObject $running -MethodName GetOwnerSid
    if ($owner.ReturnValue -ne 0 -or $owner.Sid -cne $sid) { throw 'Worker is not owned by the synthetic standard user' }
    $log = Join-Path $scratch 'tor.txt'
    $netstat = Join-Path $env:SystemRoot 'System32\netstat.exe'
    $samples = 0
    $internalPairSamples = 0
    for ($i=0; $i -lt 12; $i++) {
        if (!(Get-Process -Id $workerPid -ErrorAction SilentlyContinue)) { throw 'Worker became unavailable before stop request' }
        $connections = & $netstat -ano
        if ($LASTEXITCODE -ne 0) { throw 'Cannot sample Windows TCP/UDP endpoints' }
        $owned = @($connections | Where-Object { $_ -match ("^\s*(TCP|UDP)\s+.+\s+" + $workerPid + "\s*$") })
        # Libevent implements Windows socketpairs using temporary localhost TCP.
        # Allow only established reciprocal loopback peers in this same worker PID.
        $pairs = @{}
        foreach ($endpoint in $owned) {
            if ($endpoint -notmatch '^\s*TCP\s+(\S+)\s+(\S+)\s+ESTABLISHED\s+\d+\s*$') {
                throw 'Observed listener, UDP or non-established socket in disabled Tor worker'
            }
            $left = $Matches[1]; $right = $Matches[2]
            if ($left -notmatch '^(127\.0\.0\.1|\[::1\]):[1-9]\d*$' -or
                $right -notmatch '^(127\.0\.0\.1|\[::1\]):[1-9]\d*$') {
                throw 'Observed non-loopback endpoint in disabled Tor worker'
            }
            $pairs[$left + '|' + $right] = $left + '|' + $right
        }
        foreach ($pair in $pairs.Keys) {
            $ends = $pair.Split('|')
            if (!$pairs.ContainsKey($ends[1] + '|' + $ends[0])) {
                throw 'Observed loopback endpoint with no reciprocal peer in the worker'
            }
        }
        if ($pairs.Count -gt 0) { $internalPairSamples++ }
        $samples++
        Start-Sleep -Milliseconds 350
    }
    if (!(Test-Path $log) -or !(Select-String -Quiet -SimpleMatch 'DisableNetwork is set' $log)) {
        throw 'Did not observe Tor confirming DisableNetwork'
    }
    Write-Host "DISABLED_WORKER_STANDARD_USER_AND_NO_LISTENER_OR_NONLOOPBACK_SAMPLES=$samples"
    Write-Host "SAME_PROCESS_RECIPROCAL_LOOPBACK_IPC_SAMPLES=$internalPairSamples"
    New-Item (Join-Path $root 'stop.flag') -ItemType File | Out-Null
    if (!$launcher.WaitForExit(11000) -or $launcher.ExitCode -ne 0) { throw 'Explicit stop did not result in clean launcher exit' }
    if (Get-CimInstance Win32_Process -Filter "ProcessId=$workerPid" | Where-Object { $_.ExecutablePath -ieq (Join-Path $root 'tor.exe') }) {
        throw 'Worker process still exists after explicit stop'
    }
    if ((Get-Content -LiteralPath $receipt) -cnotcontains 'EXPLICIT_FORCE_STOP_OBSERVED') { throw 'Explicit worker stop marker missing' }
    Write-Host 'PASS: signed-archive Tor worker ran as synthetic non-admin with DisableNetwork, no observed listeners or outward sockets, and explicit process termination.'
} finally {
    if (Test-Path -LiteralPath $receipt) { Get-Content -LiteralPath $receipt | Where-Object { $_ -notmatch '^WORKER_PID=' } | Write-Host }
    if ($workerPid -gt 0) {
        Get-CimInstance Win32_Process -Filter "ProcessId=$workerPid" |
            Where-Object { $_.ExecutablePath -ieq (Join-Path $root 'tor.exe') } |
            ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
    }
    if ($launcher -and !$launcher.HasExited) { Stop-Process -Id $launcher.Id -Force -ErrorAction SilentlyContinue }
    if ($account) {
        Get-CimInstance Win32_UserProfile -Filter ("SID='" + $account.SID.Value + "'") | Remove-CimInstance -ErrorAction SilentlyContinue
        Remove-LocalUser -SID $account.SID -ErrorAction Stop
    }
    if (Test-Path -LiteralPath $root) { Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction Stop }
    if ((Test-Path -LiteralPath $root) -or (Get-LocalUser -Name $user -ErrorAction SilentlyContinue)) { throw 'Disposable artifacts failed cleanup' }
    Write-Host 'DISPOSABLE_RUNTIME_AND_ACCOUNT_REMOVED'
}
