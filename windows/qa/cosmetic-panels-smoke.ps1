$ErrorActionPreference='Stop'
if ($env:GITHUB_ACTIONS -cne 'true' -or $env:RUNNER_ENVIRONMENT -cne 'github-hosted') { throw 'Only run in disposable hosted Actions' }
$chunk = [guid]::NewGuid().ToString('N').Substring(0,8)
$user = 'AKWinQA' + $chunk
$root = Join-Path ([Environment]::GetFolderPath('CommonDocuments')) ('AdsKillBrowserQA' + $chunk)
$temp = Join-Path $env:RUNNER_TEMP ('ads-kill-browser-' + $chunk)
$account = $server = $child = $cert = $null
New-Item $temp -ItemType Directory | Out-Null
try {
    $certTool = 'C:\Program Files\Git\usr\bin\openssl.exe'
    & $certTool req -x509 -newkey rsa:2048 -nodes -days 1 -subj '/CN=manhuaplus.com' -addext 'subjectAltName=DNS:manhuaplus.com,DNS:jsc.adskeeper.com' -addext 'extendedKeyUsage=serverAuth' -keyout "$temp/leaf.key" -out "$temp/leaf.pem"
    if ($LASTEXITCODE) { throw 'Fixture certificate generation failed' }

    & $certTool x509 -in "$temp/leaf.pem" -outform DER -out "$temp/leaf.cer"
    if ($LASTEXITCODE) { throw 'Fixture certificate conversion failed' }
    $cert=[Security.Cryptography.X509Certificates.X509Certificate2]::new("$temp/leaf.cer")
    $trusted=Start-Process certutil.exe -ArgumentList '-f','-addstore','Root',"$temp/leaf.cer" -PassThru -RedirectStandardOutput "$temp/trust.log" -RedirectStandardError "$temp/trust.err"
    if (!$trusted.WaitForExit(20000)) { Stop-Process -Id $trusted.Id -Force; throw 'Timed out importing the ephemeral fixture certificate' }
    if ($trusted.ExitCode -ne 0) { throw 'Ephemeral fixture certificate could not be trusted' }
    $password = ConvertTo-SecureString ("aB#3" + [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(24))) -AsPlainText -Force
    $account = New-LocalUser -Name $user -Password $password -Description 'Disposable hosted Windows browser smoke'
    New-Item $root -ItemType Directory | Out-Null
    $sid = $account.SID.Value
    & icacls $root /inheritance:r /grant:r '*S-1-5-32-544:(OI)(CI)F' '*S-1-5-18:(OI)(CI)F' ("*"+$sid+":(OI)(CI)RX") | Out-Null
    if ($LASTEXITCODE) { throw 'Set QA folder ACL failed' }
    New-Item (Join-Path $root 'result.txt') -ItemType File | Out-Null
    & icacls (Join-Path $root 'result.txt') /grant:r ("*"+$sid+":(M)") | Out-Null
    if ($LASTEXITCODE) { throw 'Set QA result ACL failed' }
    Expand-Archive -LiteralPath 'qa-portable.zip' -DestinationPath $root
    $c = (Get-Content (Join-Path $root 'SHA256SUMS.txt') -Raw).Trim()
    if ($c -cnotmatch '^([A-F0-9]{64})  AdsKill\.Windows\.exe$' -or (Get-FileHash (Join-Path $root 'AdsKill.Windows.exe') -Algorithm SHA256).Hash -cne $Matches[1]) { throw 'Packaged EXE receipt mismatch' }
    $server = Start-Process python -ArgumentList '-u','windows/qa/cosmetic-panels-fixture.py',"$temp/leaf.pem","$temp/leaf.key" -RedirectStandardOutput "$root/fixture.log" -RedirectStandardError "$temp/fixture.err" -PassThru
    for ($i=0; $i -lt 20; $i++) {
      if ($server.HasExited) { Get-Content "$temp/fixture.err"; throw 'TLS fixture exited' }
      if ((Test-Path "$root/fixture.log") -and (Select-String -Quiet -SimpleMatch 'FIXTURE_READY' "$root/fixture.log")) { break }
      Start-Sleep -Seconds 1
    }
    if (!(Select-String -Quiet -SimpleMatch 'FIXTURE_READY' "$root/fixture.log")) { throw 'TLS fixture not ready on loopback' }
    Copy-Item windows/qa/cosmetic-panels-driver.ps1 $root
    $credential = [PSCredential]::new(($env:COMPUTERNAME + '\' + $user),$password)
    $pwsh = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
    $child = Start-Process $pwsh -ArgumentList '-NoLogo','-NoProfile','-NonInteractive','-STA','-File',"$root\cosmetic-panels-driver.ps1",'-Root',$root -WorkingDirectory $root -Credential $credential -LoadUserProfile -PassThru
    $finished = $child.WaitForExit(255000)
    $lines = Get-Content "$root\result.txt"
    $lines | Write-Host
    $hits = Get-Content "$root\fixture.log"
    $hits | Write-Host
    if (!$finished) { throw 'Standard account driver did not finish in time' }
    if ($child.ExitCode -ne 0) { throw ('Standard account driver failed: ' + $child.ExitCode) }

    foreach ($marker in @('NON_ELEVATED_SYNTHETIC_ENTRY','PROFILE_READY_NO_TRUST_CHANGES','COSMETIC_NATIVE_CANCEL_NO_HIDE','COSMETIC_NATIVE_HIDE_UNDO','COSMETIC_NATIVE_EXACT_CHAPTER_RECALL','COSMETIC_NATIVE_RELAUNCH_RECALL','COSMETIC_NATIVE_PROTECTED_AND_FORGET','COSMETIC_NATIVE_DIAGNOSTIC_OPT_IN_READ_ONLY','COSMETIC_NATIVE_WRAPPER_CLOSE_RECALL_RELAUNCH_UNDO','COSMETIC_NATIVE_MANUAL_POINTER_SCOPE_UNDO','COSMETIC_NATIVE_DOUBLE_PRESS_HELD_CANCEL','COSMETIC_NATIVE_FOCUS_LOSS_HELD_CANCEL','COSMETIC_NATIVE_GEOMETRY_DRIFT_HELD_CANCEL','COSMETIC_NATIVE_ESCAPE_HELD_CANCEL','COSMETIC_NATIVE_OPEN_SHADOW_POINTER_SCOPE_UNDO')) {
        if ($lines -cnotcontains $marker) {throw "Missing $marker"}
    }
    if (@($hits|Where-Object {$_ -clike '*_INVALID' -or $_ -ceq 'UNAPPROVED_REQUEST'}).Count -ne 0) {throw 'Protected error/media altered, unexpected ad close click or unapproved request'}
    Write-Host 'PASS: packaged native Windows cosmetic control, preview/cancel/hide/undo, exact remembered slot across chapters and real process restart, different slot/login and protected error/media untouched; closed synthetic TLS only.'
} finally {
    if ($child -and !$child.HasExited) { Stop-Process -Id $child.Id -Force -ErrorAction Continue }
    if ($server -and !$server.HasExited) { Stop-Process -Id $server.Id -Force -ErrorAction Continue }
    if ($cert) { Remove-Item ("Cert:\LocalMachine\Root\" + $cert.Thumbprint) -Force -ErrorAction Continue }
    if ($account) {
        Get-CimInstance Win32_UserProfile -Filter ("SID='" + $account.SID.Value + "'") | Remove-CimInstance -ErrorAction Continue
        Remove-LocalUser -SID $account.SID -ErrorAction Continue
    }
    if (Test-Path $root) { Remove-Item $root -Recurse -Force -ErrorAction Continue }
    Remove-Item $temp -Recurse -Force -ErrorAction Continue
}
