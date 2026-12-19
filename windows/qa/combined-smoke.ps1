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
    & $certTool x509 -in "$temp/leaf.pem" -outform DER -out "$temp/leaf.cer"
    if ($LASTEXITCODE) { throw 'Fixture certificate conversion failed' }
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
    Copy-Item "$temp/leaf.cer" $root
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
    foreach ($marker in @('NON_ELEVATED_SYNTHETIC_ENTRY','TRUST_CURRENT_USER_ONLY','SAVED_PAGE_EXACT_RELAUNCH_OPEN','BROWSER_BACK_FORWARD_RELOAD_AND_CROSS_GUARD')) {
        if ($lines -cnotcontains $marker) { throw "Missing $marker" }
    }
    $observed = @($hits | Where-Object { $_ -clike 'FIXTURE /read/*' })
    if (($observed -join ',') -cne 'FIXTURE /read/1,FIXTURE /read/2,FIXTURE /read/1,FIXTURE /read/2,FIXTURE /read/2') { throw 'Unexpected loopback navigation order or missing reload' }
    if ($hits -ccontains 'UNAPPROVED_REQUEST') { throw 'Unapproved origin received a request' }
    Write-Host 'PASS: normal packaged Windows EXE, exact saved page after relaunch, HTTPS navigation, Back, Forward and Reload, cross-origin refused.'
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
