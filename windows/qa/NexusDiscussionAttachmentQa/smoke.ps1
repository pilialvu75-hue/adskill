$ErrorActionPreference='Stop'
if ($env:GITHUB_ACTIONS -cne 'true' -or $env:RUNNER_ENVIRONMENT -cne 'github-hosted') { throw 'Disposable hosted runner only' }
$chunk=[guid]::NewGuid().ToString('N').Substring(0,8)
$user='AKTxtQA'+$chunk
$parent=[Environment]::GetFolderPath('CommonDocuments')
$root=Join-Path $parent ('AdsKillAttachmentQA'+$chunk)
if ($root -notmatch '^C:\\Users\\Public\\Documents\\AdsKillAttachmentQA[a-f0-9]{8}$' -or (Test-Path -LiteralPath $root)) { throw 'Fresh synthetic root required' }
$account=$child=$null
$cleanupFailed=$false
$verified=$false
try {
    $password=ConvertTo-SecureString ("aB#3"+[Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(24))) -AsPlainText -Force
    $account=New-LocalUser -Name $user -Password $password -Description 'Disposable hosted Nexus attachment QA'
    New-Item -Path $root -ItemType Directory | Out-Null
    $sid=$account.SID.Value
    & icacls $root /inheritance:r /grant:r '*S-1-5-32-544:(OI)(CI)F' '*S-1-5-18:(OI)(CI)F' ("*"+$sid+":(OI)(CI)RX") | Out-Null
    if ($LASTEXITCODE) { throw 'Synthetic root ACL failed' }
    $source=(Resolve-Path attachment-qa-dist/NexusDiscussionAttachmentQa.exe).Path
    $exe=Join-Path $root 'NexusDiscussionAttachmentQa.exe'
    Copy-Item -LiteralPath $source -Destination $exe
    if ((Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash -cne (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash) { throw 'Staged QA executable mismatch' }
    $out=Join-Path $root 'qa.log';$err=Join-Path $root 'qa.err'
    foreach ($log in @($out,$err)) {
        New-Item -Path $log -ItemType File | Out-Null
        & icacls $log /grant:r ("*"+$sid+":M") | Out-Null
        if ($LASTEXITCODE) { throw 'Synthetic log ACL failed' }
    }
    $credential=[PSCredential]::new(($env:COMPUTERNAME+'\'+$user),$password)
    $env:ADS_DISCUSSION_ATTACHMENT_QA='synthetic-local'
    $child=Start-Process -FilePath $exe -WorkingDirectory $root -Credential $credential -LoadUserProfile -WindowStyle Hidden -PassThru -RedirectStandardOutput $out -RedirectStandardError $err
    if (!$child.WaitForExit(100000)) { throw 'Synthetic attachment QA watchdog' }
    $lines=@(Get-Content -LiteralPath $out)
    if ($child.ExitCode -ne 0) {
        $diagnoses=@($lines | Where-Object { $_ -cmatch '^NEXUS_ATTACHMENT_UI_FAILURE [a-z0-9-]+( [A-Za-z0-9-]+)?$' })
        foreach($line in $diagnoses){Write-Host $line}
        throw ('Synthetic attachment QA failed exit '+$child.ExitCode)
    }
    if (@($lines | Where-Object { $_ -ceq 'NEXUS_ATTACHMENT_UI_MODAL_OK index+2 parts; native confirmations; picker fixtures only' }).Count -ne 2 -or
        @($lines | Where-Object { $_ -ceq 'NEXUS_ATTACHMENT_UI_TURNS_OK exact first turn and fresh second recipient; simulated tabs' }).Count -ne 2 -or
        @($lines | Where-Object { $_ -ceq 'NEXUS_ATTACHMENT_UI_TAMPER_REVOKED' }).Count -ne 1 -or
        @($lines | Where-Object { $_ -ceq 'NEXUS_ATTACHMENT_UI_MEMBERSHIP_REVOKED' }).Count -ne 1 -or
        @($lines | Where-Object { $_ -ceq 'NEXUS_ATTACHMENT_UI_PASS real dialogs/receipts/clipboard; local picker and shell fixtures; no provider' }).Count -ne 1) { throw 'Native attachment UI receipts mismatch' }
    $lines | Where-Object { $_ -cmatch '^NEXUS_ATTACHMENT_UI_(MODAL_OK|TURNS_OK|TAMPER_REVOKED|MEMBERSHIP_REVOKED|PASS)( .*)?$' } | ForEach-Object {Write-Host $_}
    $verified=$true
} finally {
    try {
        if ($child -and !$child.HasExited) { Stop-Process -InputObject $child -Force; if(!$child.WaitForExit(5000)){throw 'Synthetic process did not reap'} }
    } catch { $cleanupFailed=$true }
    if ($account) {
        try {
            for ($n=0;$n -lt 10;$n++) {
                $own=Get-CimInstance Win32_UserProfile -Filter ("SID='"+$account.SID.Value+"'")
                if (!$own -or !$own.Loaded) {break}
                Start-Sleep -Seconds 1
            }
            if ($own -and $own.Loaded) {throw 'Exact synthetic profile still loaded'}
            if ($own) {$own | Remove-CimInstance}
        } catch { $cleanupFailed=$true }
        try { Remove-LocalUser -SID $account.SID } catch {$cleanupFailed=$true}
    }
    try {
        if(Test-Path -LiteralPath $root) {
            $resolved=(Resolve-Path -LiteralPath $root).Path
            if($resolved -cne $root -or $resolved -notmatch '^C:\\Users\\Public\\Documents\\AdsKillAttachmentQA[a-f0-9]{8}$') {throw 'Cleanup target mismatch'}
            Remove-Item -LiteralPath $resolved -Recurse -Force
        }
    } catch { $cleanupFailed=$true }
    if($cleanupFailed){throw 'Synthetic attachment QA cleanup incomplete'}
}
if(!$verified){throw 'Synthetic attachment QA verification absent'}
