$ErrorActionPreference='Stop'
if ($env:GITHUB_ACTIONS -cne 'true' -or $env:RUNNER_ENVIRONMENT -cne 'github-hosted') { throw 'Disposable hosted runner only' }
$chunk=[guid]::NewGuid().ToString('N').Substring(0,8)
$user='AKTxtQA'+$chunk
$parent=[Environment]::GetFolderPath('CommonDocuments')
$root=Join-Path $parent ('AdsKillAttachmentQA'+$chunk)
if ($root -notmatch '^C:\\Users\\Public\\Documents\\AdsKillAttachmentQA[a-f0-9]{8}$' -or (Test-Path -LiteralPath $root)) { throw 'Fresh synthetic root required' }
$account=$child=$childStarted=$null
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
    $driverStatus=Join-Path $root 'driver.status';$driverOut=Join-Path $root 'driver.stdout';$driverErr=Join-Path $root 'driver.stderr'
    foreach ($log in @($out,$err,$driverStatus,$driverOut,$driverErr)) {
        New-Item -Path $log -ItemType File | Out-Null
        & icacls $log /grant:r ("*"+$sid+":M") | Out-Null
        if ($LASTEXITCODE) { throw 'Synthetic log ACL failed' }
    }
    $credential=[PSCredential]::new(($env:COMPUTERNAME+'\'+$user),$password)
    Copy-Item -LiteralPath windows/qa/NexusDiscussionAttachmentQa/driver.ps1 -Destination $root
    $powershell=Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
    $child=Start-Process -FilePath $powershell -ArgumentList '-NoLogo','-NoProfile','-NonInteractive','-STA','-File',"$root\driver.ps1",'-Root',$root -WorkingDirectory $root -Credential $credential -LoadUserProfile -WindowStyle Hidden -PassThru -RedirectStandardOutput $driverOut -RedirectStandardError $driverErr
    $null=$child.Handle
    $childStarted=$child.StartTime.ToUniversalTime()
    if (!$child.WaitForExit(115000)) { throw 'Synthetic attachment QA driver watchdog' }
    $lines=@(Get-Content -LiteralPath $out)
    $diagnostics=@($lines | Where-Object { $_ -cmatch '^NEXUS_ATTACHMENT_UI_DIAG case-[123] [a-z0-9-]+ [A-Za-z0-9-]+$' } | Select-Object -First 120)
    foreach($line in $diagnostics){Write-Host $line}
    $allowedReceipts=@(
        'NEXUS_ATTACHMENT_UI_MODAL_OK index+2 parts; native confirmations; picker fixtures only',
        'NEXUS_ATTACHMENT_UI_TURNS_OK exact first turn and fresh second recipient; simulated tabs',
        'NEXUS_ATTACHMENT_UI_RECOPY_EXACT_PENDING',
        'NEXUS_ATTACHMENT_UI_TAMPER_REVOKED',
        'NEXUS_ATTACHMENT_UI_MEMBERSHIP_REVOKED',
        'NEXUS_ATTACHMENT_UI_TRANSCRIPT_EXACT_LOCAL',
        'NEXUS_ATTACHMENT_UI_PASS real dialogs/receipts/clipboard; local picker and shell fixtures; no provider'
    )
    $partialReceipts=@($lines | Where-Object { $allowedReceipts -ccontains $_ })
    $expectedClosures=@(
        'NEXUS_ATTACHMENT_UI_CLOSE case-1 before-close',
        'NEXUS_ATTACHMENT_UI_CLOSE case-1 after-close',
        'NEXUS_ATTACHMENT_UI_CLOSE case-1 after-dispose',
        'NEXUS_ATTACHMENT_UI_CLOSE case-2 before-close',
        'NEXUS_ATTACHMENT_UI_CLOSE case-2 after-close',
        'NEXUS_ATTACHMENT_UI_CLOSE case-2 after-dispose'
    )
    $closures=@($lines | Where-Object { $expectedClosures -ccontains $_ })
    foreach($line in $closures){Write-Host $line}
    $driverReceipt=(Get-Content -LiteralPath $driverStatus -Raw)
    if ($null -eq $child.ExitCode -or $child.ExitCode -ne 0 -or $driverReceipt -cne 'NEXUS_ATTACHMENT_DRIVER NativeExit ExitZero') {
        if($driverReceipt -cmatch '^NEXUS_ATTACHMENT_DRIVER (Entry|Identity|Profile|ProfileInit|Temp|NativeStart|NativeWait|NativeExit|Reap) (Entered|Complete|ExitZero|ExitNonzero|[A-Za-z][A-Za-z0-9]{0,80}Exception)$') {
            Write-Host $driverReceipt
        } else {
            $stderr=((Get-Content -LiteralPath $driverErr -TotalCount 20) -join "\n")
            $kind=if($stderr -match 'PSSecurityException|running scripts is disabled'){ 'SecurityException' }elseif($stderr -match 'ParserError|ParseException'){ 'ParseException' }elseif($stderr -match 'Access is denied|UnauthorizedAccessException'){ 'UnauthorizedAccessException' }else{'Unavailable'}
            Write-Host ("NEXUS_ATTACHMENT_DRIVER NoEntry "+$kind)
        }
        $diagnoses=@($lines | Where-Object { $_ -cmatch '^NEXUS_ATTACHMENT_UI_FAILURE [a-z0-9-]+( [A-Za-z0-9-]+)?$' })
        foreach($line in $partialReceipts){Write-Host $line}
        foreach($line in $diagnoses){Write-Host $line}
        throw ('Synthetic attachment QA failed exit '+$child.ExitCode)
    }
    if (@($lines | Where-Object { $_ -ceq 'NEXUS_ATTACHMENT_UI_MODAL_OK index+2 parts; native confirmations; picker fixtures only' }).Count -ne 2 -or
        @($lines | Where-Object { $_ -ceq 'NEXUS_ATTACHMENT_UI_TURNS_OK exact first turn and fresh second recipient; simulated tabs' }).Count -ne 2 -or
        @($lines | Where-Object { $_ -ceq 'NEXUS_ATTACHMENT_UI_RECOPY_EXACT_PENDING' }).Count -ne 2 -or
        @($lines | Where-Object { $_ -ceq 'NEXUS_ATTACHMENT_UI_TAMPER_REVOKED' }).Count -ne 1 -or
        @($lines | Where-Object { $_ -ceq 'NEXUS_ATTACHMENT_UI_MEMBERSHIP_REVOKED' }).Count -ne 1 -or
        @($lines | Where-Object { $_ -ceq 'NEXUS_ATTACHMENT_UI_TRANSCRIPT_EXACT_LOCAL' }).Count -ne 1 -or
        @($lines | Where-Object { $_ -ceq 'NEXUS_ATTACHMENT_UI_PASS real dialogs/receipts/clipboard; local picker and shell fixtures; no provider' }).Count -ne 1 -or
        @($lines | Where-Object { $_ -clike 'NEXUS_ATTACHMENT_UI_FAILURE*' }).Count -ne 0 -or
        ($closures -join '|') -cne ($expectedClosures -join '|')) {
        Write-Host $driverReceipt
        foreach($line in $partialReceipts){Write-Host $line}
        foreach($line in @($lines | Where-Object { $_ -cmatch '^NEXUS_ATTACHMENT_UI_FAILURE [a-z0-9-]+( [A-Za-z0-9-]+)?$' })) {Write-Host $line}
        Write-Host ("NEXUS_ATTACHMENT_UI_RECEIPT_COUNT "+$lines.Count)
        throw 'Native attachment UI receipts mismatch'
    }
    $partialReceipts | ForEach-Object {Write-Host $_}
    $verified=$true
} finally {
    try {
        if ($child -and !$child.HasExited) { Stop-Process -InputObject $child -Force; if(!$child.WaitForExit(5000)){throw 'Synthetic process did not reap'} }
    } catch { $cleanupFailed=$true }
    # Reap only a still-running exact executable started by this exact driver,
    # after checking path, start time and synthetic SID; no unrelated process.
    try {
        if($child -and $account -and $childStarted) {
            $found=@(Get-CimInstance Win32_Process -Filter ("ParentProcessId="+$child.Id+" AND Name='NexusDiscussionAttachmentQa.exe'"))
            if($found.Count -gt 1){throw 'Unexpected QA child count'}
            if($found.Count -eq 1) {
                $entry=$found[0]
                $expected=Join-Path $root 'NexusDiscussionAttachmentQa.exe'
                if(!$entry.ExecutablePath.Equals($expected,[StringComparison]::OrdinalIgnoreCase) -or
                    ([datetime]$entry.CreationDate).ToUniversalTime() -lt $childStarted){throw 'Synthetic child identity mismatch'}
                $owner=Invoke-CimMethod -InputObject $entry -MethodName GetOwnerSid
                if($owner.ReturnValue -ne 0 -or $owner.Sid -cne $account.SID.Value){throw 'Synthetic child owner mismatch'}
                $owned=[Diagnostics.Process]::GetProcessById([int]$entry.ProcessId);$null=$owned.Handle
                if(!$owned.HasExited){Stop-Process -InputObject $owned -Force;if(!$owned.WaitForExit(5000)){throw 'Synthetic child did not reap'}}
            }
        }
    } catch {$cleanupFailed=$true}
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
