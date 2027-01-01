param([Parameter(Mandatory=$true)][string]$Root)
$ErrorActionPreference='Stop'
if($Root -notmatch '^C:\\Users\\Public\\Documents\\AdsKillAttachmentQA[a-f0-9]{8}$') { throw 'Synthetic staging path required' }
$status=Join-Path $Root 'driver.status'
$stage='Entry'
function Record([string]$state,[string]$kind) {
    if($state -cnotmatch '^(Entry|Identity|Profile|Temp|NativeStart|NativeWait|NativeExit|Reap)$' -or
       $kind -cnotmatch '^(Entered|Complete|ExitZero|ExitNonzero|[A-Za-z][A-Za-z0-9]{0,80}Exception)$') {return}
    [IO.File]::WriteAllText($status,("NEXUS_ATTACHMENT_DRIVER "+$state+" "+$kind),[Text.Encoding]::ASCII)
}
$child=$null
try {
    Record $stage 'Entered'
    $stage='Identity';Record $stage 'Entered'
    $identity=[Security.Principal.WindowsIdentity]::GetCurrent()
    if($identity.Name.Split('\')[-1] -cnotmatch '^AKTxtQA[a-f0-9]{8}$' -or ([Security.Principal.WindowsPrincipal]::new($identity)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'Synthetic standard identity required' }
    $stage='Profile';Record $stage 'Entered'
    $profile=[Environment]::GetFolderPath('UserProfile')
    $local=[Environment]::GetFolderPath('LocalApplicationData')
    if(!$profile -or !$local -or !(Split-Path -Leaf $profile).StartsWith('AKTxtQA',[StringComparison]::OrdinalIgnoreCase) -or !$local.StartsWith($profile+'\',[StringComparison]::OrdinalIgnoreCase)) { throw 'Synthetic profile unavailable' }
    $stage='Temp';Record $stage 'Entered'
    $temp=Join-Path $local ('AttachmentQaTemp-'+[guid]::NewGuid().ToString('N'))
    New-Item -Path $temp -ItemType Directory | Out-Null
    $env:TEMP=$temp;$env:TMP=$temp;$env:DOTNET_BUNDLE_EXTRACT_BASE_DIR=Join-Path $temp 'bundle'
    $env:GITHUB_ACTIONS='true';$env:RUNNER_ENVIRONMENT='github-hosted';$env:ADS_DISCUSSION_ATTACHMENT_QA='synthetic-local'
    $exe=Join-Path $Root 'NexusDiscussionAttachmentQa.exe'
    $out=Join-Path $Root 'qa.log';$err=Join-Path $Root 'qa.err'
    $stage='NativeStart';Record $stage 'Entered'
    $child=Start-Process -FilePath $exe -WorkingDirectory $Root -WindowStyle Hidden -PassThru -RedirectStandardOutput $out -RedirectStandardError $err
    $stage='NativeWait';Record $stage 'Entered'
    if(!$child.WaitForExit(95000)){throw 'Synthetic native process watchdog'}
    $stage='NativeExit';Record $stage $(if($child.ExitCode -eq 0){'ExitZero'}else{'ExitNonzero'})
    exit $child.ExitCode
} catch {
    Record $stage ($_.Exception.GetType().Name)
    exit 1
} finally {
    if($child -and !$child.HasExited){
        try {
            Stop-Process -InputObject $child -Force
            if(!$child.WaitForExit(5000)){throw 'Synthetic native process did not reap'}
        } catch {Record 'Reap' ($_.Exception.GetType().Name);throw}
    }
}
