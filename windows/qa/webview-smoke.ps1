$ErrorActionPreference = 'Stop'
$d = Join-Path $env:RUNNER_TEMP 'adskill-win-smoke'
New-Item $d -ItemType Directory -Force | Out-Null
$openSsl = 'C:\Program Files\Git\usr\bin\openssl.exe'
$server = $null
$cert = $null
$child = $null
$account = $null
$qaDir = $null
$username = "AdsKillQA" + [Guid]::NewGuid().ToString("N").Substring(0,8)
try {
    & $openSsl req -x509 -newkey rsa:2048 -nodes -days 1 -subj '/CN=browser-qa.example.test' -addext 'subjectAltName=DNS:browser-qa.example.test' -addext 'extendedKeyUsage=serverAuth' -keyout "$d/leaf.key" -out "$d/leaf.pem"
    if ($LASTEXITCODE) { throw 'Fixture certificate generation failed' }
    & $openSsl x509 -in "$d/leaf.pem" -outform DER -out "$d/leaf.cer"
    if ($LASTEXITCODE) { throw 'Fixture certificate conversion failed' }
    Write-Host "Start trusted fixture certificate installation on disposable runner"
    $cert = [Security.Cryptography.X509Certificates.X509Certificate2]::new("$d/leaf.cer")
    $trusted = Start-Process certutil.exe -ArgumentList '-f','-addstore','Root',"$d/leaf.cer" -PassThru -RedirectStandardOutput "$d/trust.log" -RedirectStandardError "$d/trust.err"
    if (!$trusted.WaitForExit(20000)) { Stop-Process -Id $trusted.Id -Force; throw 'Timed out importing the fixture CA' }
    Get-Content "$d/trust.log"
    if ($trusted.ExitCode -ne 0) { Get-Content "$d/trust.err"; throw 'Fixture cert was not trusted' }
    Write-Host "Disposable trust installed; starting loopback"
    $server = Start-Process python -ArgumentList '-u','windows/qa/browser_fixture.py',"$d/leaf.pem","$d/leaf.key" -RedirectStandardOutput "$d/server.log" -RedirectStandardError "$d/server.err" -PassThru
    for ($i=0; $i -lt 30; $i++) {
      if ($server.HasExited) { Get-Content "$d/server.err"; throw 'TLS fixture exited' }
      if (Test-Path "$d/server.log") { if (Select-String -Quiet -SimpleMatch 'FIXTURE_READY' "$d/server.log") { break } }
      Start-Sleep -Seconds 1
    }
    if (!(Select-String -Quiet -SimpleMatch 'FIXTURE_READY' "$d/server.log")) { throw 'TLS fixture not ready on loopback' }
    $password = ConvertTo-SecureString ("aB#3" + [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(24))) -AsPlainText -Force
    $account = New-LocalUser -Name $username -Password $password -Description 'Disposable hosted runner WebView2 smoke'
    $sid = $account.SID.Value
    if (!(Get-LocalGroupMember -SID ([Security.Principal.SecurityIdentifier]::new('S-1-5-32-545')) | Where-Object SID -eq $account.SID)) { Add-LocalGroupMember -SID ([Security.Principal.SecurityIdentifier]::new('S-1-5-32-545')) -Member $account }
    $qaDir = Join-Path ([Environment]::GetFolderPath('CommonDocuments')) $username
    New-Item $qaDir -ItemType Directory | Out-Null
    $out = Join-Path $qaDir 'result.txt'
    & icacls $qaDir /inheritance:r /grant:r '*S-1-5-32-544:(OI)(CI)F' '*S-1-5-18:(OI)(CI)F' ("*"+$sid+":(OI)(CI)RX") | Out-Null
    if ($LASTEXITCODE) { throw 'Set QA folder ACL failed' }
    New-Item $out -ItemType File | Out-Null
    & icacls $out /grant:r ("*"+$sid+":(M)") | Out-Null
    if ($LASTEXITCODE) { throw 'Set QA result ACL failed' }
    Copy-Item ./qa-dist/* $qaDir -Recurse
    $credential = [PSCredential]::new("${env:COMPUTERNAME}\$username",$password)
    Write-Host "Launching dedicated local standard account with LoadUserProfile, caller session $([Diagnostics.Process]::GetCurrentProcess().SessionId)"
    try {
        $child = Start-Process (Join-Path $qaDir 'AdsKill.Windows.exe') -ArgumentList '--qa-browser' -WorkingDirectory $qaDir -Credential $credential -LoadUserProfile -PassThru
    } catch { throw ('Credential launch failed: ' + $_.Exception.GetBaseException().Message) }
    if (!$child.WaitForExit(110000)) { throw 'Dedicated local account UI did not finish in 110 seconds' }
    $exit = $child.ExitCode
    Write-Host ('QA_CHILD_EXIT=' + $exit)
    $lines = Get-Content $out
    $lines | Write-Host
    Get-Content "$d/server.log"
    if ($lines -notcontains "IDENTITY_SID=$sid") { throw 'UI SID missing or does not match local test account' }
    $profile = Get-CimInstance Win32_UserProfile -Filter "SID='$sid'"
    if (!$profile -or $lines -notcontains ("USERPROFILE=" + $profile.LocalPath)) { throw 'UI did not use registered local user profile' }
    $path = Join-Path $profile.LocalPath 'AppData\Local\AdsKill\browser-profile'
    if ($lines -notcontains "WEBVIEW_PROFILE=$path") { throw 'WebView profile not created in disposable account' }
    $owner = (Get-Acl -LiteralPath $path).GetOwner([Security.Principal.SecurityIdentifier]).Value
    if ($owner -ne $sid) { throw 'WebView profile is not owned by disposable local account' }
    Write-Host 'WEBVIEW_PROFILE_OWNER_MATCH=True'
    if ($exit -ne 0) { throw "Non-elevated UI failed (exit $exit)" }
    foreach ($marker in @('NON_ELEVATED=True','INTERACTIVE=True','EVERGREEN_RUNTIME=','TOOLBAR_TLS_FIRST_OK','HOST_BRIDGE_BLOCKED','NAV_BACK_FORWARD_RELOAD_OK','CROSS_ORIGIN_BLOCKED')) {
        if (!(Select-String -Quiet -SimpleMatch $marker $out)) { throw "Missing $marker" }
    }
    $requests = Select-String -SimpleMatch 'FIXTURE /two' "$d/server.log"
    if ($requests.Count -lt 2) { throw 'Reload did not reach local TLS fixture' }
} finally {
    if ($child -and !$child.HasExited) { Stop-Process -Id $child.Id -Force -ErrorAction Continue }
    if ($server -and !$server.HasExited) { Stop-Process -Id $server.Id -Force -ErrorAction Continue }
    if ($cert) { Remove-Item ("Cert:\LocalMachine\Root\" + $cert.Thumbprint) -Force -ErrorAction Continue }
    if ($account) {
        Get-CimInstance Win32_UserProfile -Filter ("SID='" + $account.SID.Value + "'") | Remove-CimInstance -ErrorAction Continue
        Remove-LocalUser -SID $account.SID -ErrorAction Continue
    }
    if ($qaDir) { Remove-Item $qaDir -Recurse -Force -ErrorAction Continue }
    Remove-Item $d -Recurse -Force -ErrorAction Continue
}
