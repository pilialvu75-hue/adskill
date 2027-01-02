$ErrorActionPreference='Stop'
if ($env:GITHUB_ACTIONS -cne 'true' -or $env:RUNNER_ENVIRONMENT -cne 'github-hosted') { throw 'Only run in disposable hosted Actions' }
$chunk = [guid]::NewGuid().ToString('N').Substring(0,8)
$user = 'AKWinQA' + $chunk
$root = Join-Path ([Environment]::GetFolderPath('CommonDocuments')) ('AdsKillBrowserQA' + $chunk)
$temp = Join-Path $env:RUNNER_TEMP ('ads-kill-browser-' + $chunk)
$account = $child = $null
New-Item $temp -ItemType Directory | Out-Null
try {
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
    Copy-Item windows/qa/packaged-public-driver.ps1 $root
    $credential = [PSCredential]::new(($env:COMPUTERNAME + '\' + $user),$password)
    $pwsh = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
    $child = Start-Process $pwsh -ArgumentList '-NoLogo','-NoProfile','-NonInteractive','-STA','-File',"$root\packaged-public-driver.ps1",'-Root',$root -WorkingDirectory $root -Credential $credential -LoadUserProfile -PassThru
    $finished = $child.WaitForExit(170000)
    $lines = Get-Content "$root\result.txt"
    $lines | Write-Host
    if (!$finished) { throw 'Standard account driver did not finish in time' }
    if ($child.ExitCode -ne 0) { throw ('Standard account driver failed: ' + $child.ExitCode) }
    foreach ($marker in @('NON_ELEVATED_SYNTHETIC_ENTRY','PROFILE_READY_NO_TRUST_CHANGES','BROWSER_FIRST_BLANK_SINGLE_SETTINGS','CTRL_L_FOCUSED_AND_SELECTED_ADDRESS','ADDRESS_X_CLEARS_WITHOUT_NAVIGATION','ADDRESS_ENTER_FROM_KEYBOARD_COMPLETED','SETTINGS_PROTECTION_UPDATES_VISIBLE_RETURN_RETAINS_TAB','PACKAGED_EXAMPLE_COM_HTTPS_NAVIGATION_COMPLETED','NATIVE_DARK_TAB_X_GLYPH_CONTRAST_560','NATIVE_DARK_COMMITTED_ADDRESS_AND_GLYPH_CONTRAST_560','NATIVE_DARK_COMMITTED_ADDRESS_AND_GLYPH_CONTRAST_NORMAL','PACKAGED_TABS_NEW_SWITCH_CLOSE_AND_NO_AUTORESTORE','SEARCH_ENTER_EXPLICIT_DUCKDUCKGO_URL','LOCAL_HOME_WITH_NO_AUTORESTORE','LIVE_PUBLIC_ISOLATED_PENDING','LIVE_PUBLIC_RECIPIENT_WITHOUT_CONSENT_DENIED','LIVE_PUBLIC_GITHUB_EXACT_PREVIEW_NO_COPY','LIVE_PUBLIC_PREVIEW_CANCELLED_NO_COPY','NATIVE_LIGHT_TAB_X_GLYPH_CONTRAST_560','NATIVE_LIGHT_DRAFT_ADDRESS_AND_GLYPH_CONTRAST_560')) {
        if ($lines -cnotcontains $marker) { throw "Missing $marker" }
    }
    Write-Host 'PASS: normal packaged non-elevated Windows EXE started at a blank browser; Settings returned to the same tab, and native NavigationCompleted confirmed HTTPS to example.com; one exact real public GitHub file preview was verified and cancelled without copying or sending.'
} finally {
    if ($child -and !$child.HasExited) { Stop-Process -Id $child.Id -Force -ErrorAction Continue }
    if ($account) {
        Get-CimInstance Win32_UserProfile -Filter ("SID='" + $account.SID.Value + "'") | Remove-CimInstance -ErrorAction Continue
        Remove-LocalUser -SID $account.SID -ErrorAction Continue
    }
    if (Test-Path $root) { Remove-Item $root -Recurse -Force -ErrorAction Continue }
    Remove-Item $temp -Recurse -Force -ErrorAction Continue
}
