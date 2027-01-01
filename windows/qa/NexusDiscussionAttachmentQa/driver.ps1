param([Parameter(Mandatory=$true)][string]$Root)
$ErrorActionPreference='Stop'
if($Root -notmatch '^C:\\Users\\Public\\Documents\\AdsKillAttachmentQA[a-f0-9]{8}$') { throw 'Synthetic staging path required' }
$status=Join-Path $Root 'driver.status'
$stage='Entry'
function Record([string]$state,[string]$kind) {
    if($state -cnotmatch '^(Entry|Identity|Profile|ProfileInit|Temp|NativeStart|NativeWait|NativeExit|Reap)$' -or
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
    $profile=[Environment]::GetFolderPath('UserProfile','DoNotVerify')
    if(!(Test-Path -LiteralPath $profile -PathType Container) -or
       [IO.Path]::GetFileName($profile) -cne $identity.Name.Split('\')[-1] -or
       [IO.Path]::GetFileName($Root).Substring('AdsKillAttachmentQA'.Length) -cne $identity.Name.Split('\')[-1].Substring('AKTxtQA'.Length) -or
       $env:GITHUB_ACTIONS -cne 'true' -or $env:RUNNER_ENVIRONMENT -cne 'github-hosted') { throw 'Synthetic profile not active' }
    # Reuse the qualified disposable-user launcher from windows/installer/handoff-smoke.ps1.
    # Initialize only this exact, freshly created standard user's known folders.
    $stage='ProfileInit';Record $stage 'Entered'
    $env:USERPROFILE=$profile
    $env:HOMEDRIVE=[IO.Path]::GetPathRoot($profile).TrimEnd('\')
    $env:HOMEPATH=$profile.Substring($env:HOMEDRIVE.Length)
    $env:LOCALAPPDATA=Join-Path $profile 'AppData\Local'
    $env:APPDATA=Join-Path $profile 'AppData\Roaming'
    $qaDesktop=Join-Path $profile 'Desktop'
    $qaPrograms=Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs'
    $null=New-Item $env:LOCALAPPDATA,$env:APPDATA,$qaDesktop,$qaPrograms -ItemType Directory -Force
    $knownFolders='HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders'
    $null=New-Item -Path $knownFolders -Force
    foreach($entry in @(
        @{Value='Local AppData';Folder='LocalApplicationData';Path=$env:LOCALAPPDATA},
        @{Value='AppData';Folder='ApplicationData';Path=$env:APPDATA},
        @{Value='Desktop';Folder='DesktopDirectory';Path=$qaDesktop},
        @{Value='Programs';Folder='Programs';Path=$qaPrograms}
    )) {
        $observed=[Environment]::GetFolderPath($entry.Folder)
        if($observed -ine $entry.Path) {
            $null=New-ItemProperty -Path $knownFolders -Name $entry.Value -PropertyType ExpandString -Value $entry.Path -Force
        }
    }
    Record $stage 'Complete'
    $stage='Temp';Record $stage 'Entered'
    $env:TEMP=Join-Path $env:LOCALAPPDATA 'Temp'
    $env:TMP=$env:TEMP
    $env:DOTNET_BUNDLE_EXTRACT_BASE_DIR=Join-Path $env:LOCALAPPDATA 'AdskillBundleAttachmentQA'
    $null=New-Item $env:TEMP,$env:DOTNET_BUNDLE_EXTRACT_BASE_DIR -ItemType Directory -Force
    $env:ADS_DISCUSSION_ATTACHMENT_QA='synthetic-local'
    $exe=Join-Path $Root 'NexusDiscussionAttachmentQa.exe'
    $out=Join-Path $Root 'qa.log';$err=Join-Path $Root 'qa.err'
    $stage='NativeStart';Record $stage 'Entered'
    $child=Start-Process -FilePath $exe -WorkingDirectory $Root -WindowStyle Hidden -PassThru -RedirectStandardError $err
    # Pin the handle before waiting: the existing inventory QA does this for
    # PowerShell 5.1 redirected child processes with otherwise nullable ExitCode.
    $null=$child.Handle
    $stage='NativeWait';Record $stage 'Entered'
    if(!$child.WaitForExit(95000)){throw 'Synthetic native process watchdog'}
    $stage='NativeExit';if($null -eq $child.ExitCode){throw 'Native exit unavailable'};Record $stage $(if($child.ExitCode -eq 0){'ExitZero'}else{'ExitNonzero'})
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
