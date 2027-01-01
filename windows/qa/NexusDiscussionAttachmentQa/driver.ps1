param([Parameter(Mandatory=$true)][string]$Root)
$ErrorActionPreference='Stop'
$identity=[Security.Principal.WindowsIdentity]::GetCurrent()
if($identity.Name.Split('\')[-1] -cnotmatch '^AKTxtQA[a-f0-9]{8}$' -or ([Security.Principal.WindowsPrincipal]::new($identity)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'Synthetic standard identity required' }
if($Root -notmatch '^C:\\Users\\Public\\Documents\\AdsKillAttachmentQA[a-f0-9]{8}$') { throw 'Synthetic staging path required' }
$profile=[Environment]::GetFolderPath('UserProfile')
$local=[Environment]::GetFolderPath('LocalApplicationData')
if(!$profile -or !$local -or !(Split-Path -Leaf $profile).StartsWith('AKTxtQA',[StringComparison]::OrdinalIgnoreCase) -or !$local.StartsWith($profile+'\',[StringComparison]::OrdinalIgnoreCase)) { throw 'Synthetic profile unavailable' }
$temp=Join-Path $local ('AttachmentQaTemp-'+[guid]::NewGuid().ToString('N'))
New-Item -Path $temp -ItemType Directory | Out-Null
$env:TEMP=$temp;$env:TMP=$temp;$env:DOTNET_BUNDLE_EXTRACT_BASE_DIR=Join-Path $temp 'bundle'
$env:GITHUB_ACTIONS='true';$env:RUNNER_ENVIRONMENT='github-hosted';$env:ADS_DISCUSSION_ATTACHMENT_QA='synthetic-local'
$exe=Join-Path $Root 'NexusDiscussionAttachmentQa.exe'
$child=$null
try {
    $out=Join-Path $Root 'qa.log';$err=Join-Path $Root 'qa.err'
    $child=Start-Process -FilePath $exe -WorkingDirectory $Root -WindowStyle Hidden -PassThru -RedirectStandardOutput $out -RedirectStandardError $err
    if(!$child.WaitForExit(95000)){throw 'Synthetic native process watchdog'}
    exit $child.ExitCode
} finally {
    if($child -and !$child.HasExited){Stop-Process -InputObject $child -Force;if(!$child.WaitForExit(5000)){throw 'Synthetic native process did not reap'}}
}
