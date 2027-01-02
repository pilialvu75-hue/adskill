$ErrorActionPreference='Stop'
if ($env:GITHUB_ACTIONS -cne 'true' -or $env:RUNNER_ENVIRONMENT -cne 'github-hosted') { throw 'Only run in disposable hosted Actions' }
$chunk = [guid]::NewGuid().ToString('N').Substring(0,8)
$user = 'AKWinQA' + $chunk
$root = Join-Path ([Environment]::GetFolderPath('CommonDocuments')) ('AdsKillBrowserQA' + $chunk)
$temp = Join-Path $env:RUNNER_TEMP ('ads-kill-browser-' + $chunk)
$account = $server = $child = $null
New-Item $temp -ItemType Directory | Out-Null
try {
    $certTool = 'C:\Program Files\Git\usr\bin\openssl.exe'
    & $certTool req -x509 -newkey rsa:2048 -nodes -days 1 -subj '/CN=example.net' -addext 'subjectAltName=DNS:example.net,DNS:rejected.example.net' -addext 'extendedKeyUsage=serverAuth' -keyout "$temp/leaf.key" -out "$temp/leaf.pem"
    if ($LASTEXITCODE) { throw 'Fixture certificate generation failed' }
    $server = Start-Process python -ArgumentList '-u','windows/qa/combined-fixture.py',"$temp/leaf.pem","$temp/leaf.key" -RedirectStandardOutput "$temp/fixture.log" -RedirectStandardError "$temp/fixture.err" -PassThru
    for ($i=0; $i -lt 20; $i++) {
      if ($server.HasExited) { Get-Content "$temp/fixture.err"; throw 'TLS fixture exited' }
      if ((Test-Path "$temp/fixture.log") -and (Select-String -Quiet -SimpleMatch 'FIXTURE_READY' "$temp/fixture.log")) { break }
      Start-Sleep -Seconds 1
    }
    if (!(Select-String -Quiet -SimpleMatch 'FIXTURE_READY' "$temp/fixture.log")) { throw 'TLS fixture not ready on loopback' }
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
    Copy-Item windows/qa/combined-driver.ps1 $root
    $credential = [PSCredential]::new(($env:COMPUTERNAME + '\' + $user),$password)
    $pwsh = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
    $child = Start-Process $pwsh -ArgumentList '-NoLogo','-NoProfile','-NonInteractive','-STA','-File',"$root\combined-driver.ps1",'-Root',$root -WorkingDirectory $root -Credential $credential -LoadUserProfile -PassThru
    $finished = $child.WaitForExit(170000)
    $lines = Get-Content "$root\result.txt"
    $hits = Get-Content "$temp\fixture.log"
    $lines | Write-Host
    $hits | Write-Host
    if (!$finished) { throw 'Standard account driver did not finish in time' }
    if ($child.ExitCode -ne 0) { throw ('Standard account driver failed: ' + $child.ExitCode) }
    foreach ($marker in @('NON_ELEVATED_SYNTHETIC_ENTRY','PROFILE_READY_NO_TRUST_CHANGES','NATIVE_COMPACT_ADDRESS_CHROME','NATIVE_ADDRESS_X_EXACT_SAME_TAB','NATIVE_TAB_STRIP_PLUS_PHYSICAL_OPEN_ADJACENT','NATIVE_TAB_STRIP_MAX8_RESIZE_KEYBOARD_LIMIT_CLOSE','NATIVE_TAB_STRIP_SINGLE_RESTORED_AFTER_CLOSE','NATIVE_TAB_CLOSE_BACKGROUND_PRESERVES_ACTIVE','NATIVE_TAB_CLOSE_SELECTED_RIGHTMOST','NATIVE_TAB_CLOSE_KEYBOARD_MIDDLE_NEXT','NATIVE_TAB_CLOSE_LAST_REPLACEMENT','NATIVE_TAB_CLOSE_DARK_RELAUNCH','NATIVE_NEXUS_ENTRY_NO_ACCOUNT_LINK','NATIVE_NEXUS_TWO_OPAQUE_TABS','NATIVE_NEXUS_LOCAL_ALIAS','NATIVE_NEXUS_CHATGPT_DISTINCT','NATIVE_NEXUS_CUSTOM_RECIPIENT','NATIVE_NEXUS_INTENT_REVOKED','NATIVE_NEXUS_FULL_READ_NO_ACTION','NATIVE_NEXUS_CANCEL_NO_ACTION','NATIVE_NEXUS_COPY_SELECTED_EXISTING_TAB','DISCUSSION_GENERAL_QUESTION_PREVIEW','DISCUSSION_MODELESS_SAME_CASE','DISCUSSION_LOCAL_COPY_ATTRIBUTED_REPLY','DISCUSSION_LIVE_RECIPIENT_REVOKED','HOME_TILE_EXPLICIT_EXACT_SAVED_URL','SAVED_PAGE_EXACT_RELAUNCH_OPEN','UNTRUSTED_LOOPBACK_REJECTED')) {
        if ($lines -cnotcontains $marker) { throw "Missing $marker" }
    }
    if (@($hits | Where-Object { $_ -clike 'FIXTURE /read/*' -or $_ -ceq 'UNAPPROVED_REQUEST' }).Count -ne 0) { throw 'Untrusted fixture received an application-level request' }
    Write-Host 'PASS: normal packaged Windows EXE, exact saved page opening after relaunch, and rejection of untrusted loopback TLS.'
} finally {
    if ($child -and !$child.HasExited) { Stop-Process -Id $child.Id -Force -ErrorAction Continue }
    if ($server -and !$server.HasExited) { Stop-Process -Id $server.Id -Force -ErrorAction Continue }
    if ($account) {
        Get-CimInstance Win32_UserProfile -Filter ("SID='" + $account.SID.Value + "'") | Remove-CimInstance -ErrorAction Continue
        Remove-LocalUser -SID $account.SID -ErrorAction Continue
    }
    if (Test-Path $root) { Remove-Item $root -Recurse -Force -ErrorAction Continue }
    Remove-Item $temp -Recurse -Force -ErrorAction Continue
}
