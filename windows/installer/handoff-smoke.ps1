param([string]$Root)
$ErrorActionPreference = 'Stop'
if (!$Root) {
  if ($env:GITHUB_ACTIONS -cne 'true' -or $env:RUNNER_ENVIRONMENT -cne 'github-hosted') {
    throw 'Only run in disposable hosted Actions'
  }
  $id = [guid]::NewGuid().ToString('N').Substring(0,8)
  $user = 'AKSetupQA' + $id
  $Root = Join-Path ([Environment]::GetFolderPath('CommonDocuments')) ('AdsKillSetupQA' + $id)
  $account = $child = $null
  try {
    $password = ConvertTo-SecureString ('aB#3' + [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(24))) -AsPlainText -Force
    $account = New-LocalUser -Name $user -Password $password -Description 'Disposable hosted ADS Kill Setup handoff test'
    $null = New-Item -ItemType Directory -Path $Root
    $sid = $account.SID.Value
    & icacls $Root /inheritance:r /grant:r '*S-1-5-32-544:(OI)(CI)F' '*S-1-5-18:(OI)(CI)F' ("*"+$sid+":(OI)(CI)RX") | Out-Null
    if ($LASTEXITCODE) { throw 'Set QA folder ACL failed' }
    $result = Join-Path $Root 'result.txt'
    $null = New-Item $result -ItemType File
    & icacls $result /grant:r ("*"+$sid+":(M)") | Out-Null
    if ($LASTEXITCODE) { throw 'Set QA result ACL failed' }
    $previous = Join-Path $Root 'PreviousSetup.exe'
    $url = 'https://github.com/pilialvu75-hue/adskill/releases/download/adskill-windows-v0.2.3-beta13/AdsKill-Windows-v0.2.3-beta13-win-x64-Setup.exe'
    Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile $previous -TimeoutSec 90
    if ((Get-FileHash $previous -Algorithm SHA256).Hash -ine '3c3a2222e3933b42d3cf394d2f1de53c10e1ff65a0abab184b8a8bd0f5fd89a3') {
      throw 'Published beta13 Setup digest did not match'
    }
    Copy-Item 'installer-dist/AdsKill-Windows-v0.2.3-beta14-win-x64-Setup.exe' (Join-Path $Root 'CandidateSetup.exe')
    (Get-FileHash 'dist/AdsKill.Windows.exe' -Algorithm SHA256).Hash | Set-Content (Join-Path $Root 'expected.txt') -Encoding ASCII
    Copy-Item $PSCommandPath (Join-Path $Root 'handoff.ps1')
    $credential = [PSCredential]::new(($env:COMPUTERNAME + '\' + $user),$password)
    $pwsh = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
    $child = Start-Process $pwsh -ArgumentList '-NoLogo','-NoProfile','-NonInteractive','-STA','-File',('"' + (Join-Path $Root 'handoff.ps1') + '"'),'-Root',('"' + $Root + '"') -WorkingDirectory $Root -Credential $credential -LoadUserProfile -PassThru
    $finished = $child.WaitForExit(170000)
    Get-Content $result | Write-Host
    if (!$finished -or $child.ExitCode -ne 0 -or (Get-Content $result) -cnotcontains 'HANDOFF_PASS') { throw 'Interactive Setup handoff failed' }
  } finally {
    if ($child -and !$child.HasExited) { Stop-Process -Id $child.Id -ErrorAction Continue }
    if ($account) {
      Get-CimInstance Win32_UserProfile -Filter ("SID='" + $account.SID.Value + "'") | Remove-CimInstance -ErrorAction Continue
      Remove-LocalUser -SID $account.SID -ErrorAction Continue
    }
    if (Test-Path $Root) { Remove-Item $Root -Recurse -Force -ErrorAction Continue }
  }
  return
}

if ($Root -notmatch '^C:\\Users\\Public\\Documents\\AdsKillSetupQA[a-f0-9]{8}$') { throw 'Unexpected disposable test path' }
$result = Join-Path $Root 'result.txt'
function Mark([string]$line) { Add-Content -LiteralPath $result -Value $line }
function Get-QaHash([string]$path) {
  $handle = [IO.File]::OpenRead($path)
  try {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($sha.ComputeHash($handle)).Replace('-','') }
    finally { $sha.Dispose() }
  } finally { $handle.Dispose() }
}
function Wait-Probe([scriptblock]$probe,[string]$stage) {
  for ($i=0; $i -lt 100; $i++) {
    $value = & $probe
    if ($value) { return $value }
    Start-Sleep -Milliseconds 250
  }
  throw "Did not reach: $stage"
}
$app = $newApp = $wizard = $null
try {
  $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
  $principal = [Security.Principal.WindowsPrincipal]::new($identity)
  if ($principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator) -or
      !$identity.Name.Split('\')[-1].StartsWith('AKSetupQA')) { throw 'Expected a synthetic standard account' }
  $profile = [Environment]::GetFolderPath('UserProfile','DoNotVerify')
  if (!(Test-Path $profile -PathType Container) -or [IO.Path]::GetFileName($profile) -cne $identity.Name.Split('\')[-1]) { throw 'Synthetic profile not active' }
  # Inno uses real Windows shell folders, not the process's LOCALAPPDATA override.
  # Initialize only the pristine disposable QA account; never change a real profile.
  if ($env:GITHUB_ACTIONS -cne 'true' -or $env:RUNNER_ENVIRONMENT -cne 'github-hosted') {
    throw 'Expected a disposable hosted QA account'
  }
  $env:USERPROFILE = $profile
  $env:HOMEDRIVE = [IO.Path]::GetPathRoot($profile).TrimEnd('\')
  $env:HOMEPATH = $profile.Substring($env:HOMEDRIVE.Length)
  $env:LOCALAPPDATA = Join-Path $profile 'AppData\Local'
  $env:APPDATA = Join-Path $profile 'AppData\Roaming'
  $qaDesktop = Join-Path $profile 'Desktop'
  $qaPrograms = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs'
  $null = New-Item $env:LOCALAPPDATA,$env:APPDATA,$qaDesktop,$qaPrograms -ItemType Directory -Force
  $knownFolders = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders'
  $null = New-Item -Path $knownFolders -Force
  foreach ($entry in @(
    @{ Value='Local AppData'; Folder='LocalApplicationData'; Path=$env:LOCALAPPDATA },
    @{ Value='AppData'; Folder='ApplicationData'; Path=$env:APPDATA },
    @{ Value='Desktop'; Folder='DesktopDirectory'; Path=$qaDesktop },
    @{ Value='Programs'; Folder='Programs'; Path=$qaPrograms }
  )) {
    $observed = [Environment]::GetFolderPath($entry.Folder)
    if ($observed -ine $entry.Path) {
      $null = New-ItemProperty -Path $knownFolders -Name $entry.Value -PropertyType ExpandString -Value $entry.Path -Force
    }
  }
  Mark 'SYNTHETIC_KNOWN_FOLDERS_INITIALIZED'
  $env:TEMP = Join-Path $env:LOCALAPPDATA 'Temp'
  $env:TMP = $env:TEMP
  $env:DOTNET_BUNDLE_EXTRACT_BASE_DIR = Join-Path $env:LOCALAPPDATA 'AdskillBundleQA'
  $env:WEBVIEW2_USER_DATA_FOLDER = Join-Path $env:LOCALAPPDATA 'AdskillWebViewQA'
  $env:HTTPS_PROXY = 'http://127.0.0.1:1'
  $env:HTTP_PROXY = $env:HTTPS_PROXY
  $env:ALL_PROXY = $env:HTTPS_PROXY
  $env:NO_PROXY = ''
  $null = New-Item $env:TEMP,$env:DOTNET_BUNDLE_EXTRACT_BASE_DIR,$env:WEBVIEW2_USER_DATA_FOLDER -ItemType Directory -Force
  $exe = Join-Path $env:LOCALAPPDATA 'Programs\AIVEXUS\ADS Kill\AdsKill.Windows.exe'
  $bookmarks = Join-Path $env:LOCALAPPDATA 'AdsKill\saved-sites-v1.txt'
  if ((Test-Path $exe) -or (Test-Path $bookmarks)) { throw 'Synthetic profile is not pristine' }
  $predecessorLog = Join-Path $env:TEMP 'adskill-predecessor-setup.log'
  $oldSetup = Start-Process (Join-Path $Root 'PreviousSetup.exe') -ArgumentList '/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART',('/LOG="' + $predecessorLog + '"') -PassThru
  if (!$oldSetup.WaitForExit(60000)) { throw 'Pinned predecessor Setup timed out' }
  if ($oldSetup.ExitCode -ne 0) { throw ("Pinned predecessor Setup did not install (exit " + $oldSetup.ExitCode + ")") }
  if ((Get-Item -LiteralPath $exe).VersionInfo.ProductVersion -notmatch '^0\.2\.3-beta13([+]|$)') { throw 'Expected published beta13 predecessor' }
  $expected = (Get-Content (Join-Path $Root 'expected.txt') -Raw).Trim()
  if ((Get-QaHash $exe) -ceq $expected) { throw 'Need a distinct predecessor' }
  $null = New-Item (Split-Path $bookmarks) -ItemType Directory -Force
  'https://example.net/favorites/handoff-fixture' | Set-Content -LiteralPath $bookmarks -Encoding ASCII
  $digest = (Get-QaHash $bookmarks)
  $app = Start-Process $exe -PassThru
  $null = Wait-Probe { $app.Refresh(); $app.MainWindowHandle -ne 0 } 'old installed browser running'
  Mark 'OLD_INSTALLED_BROWSER_RUNNING'

  # Inno's VCL wizard can omit its buttons from the UI Automation tree.
  # Use native controls from the exact Setup process family in this disposable user session.
  Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public static class AdsSetupQaUi {
    private delegate bool EnumFn(IntPtr hwnd, IntPtr param);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumFn callback, IntPtr param);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, EnumFn callback, IntPtr param);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr hwnd);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int length);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder text, int length);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll",SetLastError=true)] private static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint message, UIntPtr wparam, IntPtr lparam, uint flags, uint timeout, out UIntPtr result);
    public static string Text(IntPtr hwnd) { var s = new StringBuilder(240); GetWindowText(hwnd,s,s.Capacity); return s.ToString(); }
    public static string ClassName(IntPtr hwnd) { var s = new StringBuilder(128); GetClassName(hwnd,s,s.Capacity); return s.ToString(); }
    public static IntPtr[] Windows(int[] pids) {
        var list = new List<IntPtr>();
        EnumWindows((h,p) => { uint id; GetWindowThreadProcessId(h,out id);
            if (IsWindowVisible(h) && Array.IndexOf(pids,(int)id)>=0) list.Add(h); return true; },IntPtr.Zero);
        return list.ToArray();
    }
    public static IntPtr[] Buttons(IntPtr window) {
        var list = new List<IntPtr>();
        EnumChildWindows(window,(h,p) => {
            if (IsWindowVisible(h) && IsWindowEnabled(h) &&
                ClassName(h).IndexOf("Button",StringComparison.OrdinalIgnoreCase)>=0) list.Add(h);
            return true;
        },IntPtr.Zero);
        return list.ToArray();
    }
    [DllImport("user32.dll",SetLastError=true)] private static extern bool PostMessage(IntPtr hwnd,uint message,UIntPtr wparam,IntPtr lparam);
    public static bool IsChecked(IntPtr button) {
        UIntPtr value;
        return SendMessageTimeout(button,0xF0,UIntPtr.Zero,IntPtr.Zero,2,1000,out value)!=IntPtr.Zero && value.ToUInt64()==1;
    }
    public static bool QueueLongClick(IntPtr window,IntPtr button) {
        SetForegroundWindow(window);
        return IsWindowVisible(button) && IsWindowEnabled(button) && PostMessage(button,0xF5,UIntPtr.Zero,IntPtr.Zero);
    }
    // Install can synchronously perform RestartManager/installation. A
    // queued click is only a dispatch acknowledgement, never success proof.
    public static bool DispatchWizardAction(string action,Func<bool> shortClick,Func<bool> queueClick) {
        return string.Equals(action,"Install",StringComparison.Ordinal) ? queueClick() : shortClick();
    }
    public static bool ClickWizardAction(IntPtr window,IntPtr button,string action) {
        return DispatchWizardAction(action,() => Click(window,button),() => QueueLongClick(window,button));
    }
    public static bool DispatchContract() {
        int sync=0, queued=0;
        Func<bool> timedOut=() => { sync++; return false; };
        Func<bool> accepted=() => { queued++; return true; };
        if (!DispatchWizardAction("Install",timedOut,accepted) || sync!=0 || queued!=1) return false;
        // A failed post is not accepted and is never retried synchronously.
        Func<bool> refused=() => { queued++; return false; };
        if (DispatchWizardAction("Install",timedOut,refused) || sync!=0 || queued!=2) return false;
        // Normal Next and Finish continue to use responsive short clicks.
        Func<bool> responded=() => { sync++; return true; };
        return DispatchWizardAction("Next >",responded,refused) &&
               DispatchWizardAction("Finish",responded,refused) && sync==2 && queued==2;
    }
    public static bool Click(IntPtr window, IntPtr button) {
        SetForegroundWindow(window); UIntPtr value;
        return SendMessageTimeout(button,0xF5,UIntPtr.Zero,IntPtr.Zero,2,3500,out value)!=IntPtr.Zero;
    }
}
'@
  if (![AdsSetupQaUi]::DispatchContract()) { throw 'Wizard action dispatch contract failed' }
  Mark 'WIZARD_ASYNC_INSTALL_DISPATCH_CONTRACT'
  $candidateLog = Join-Path $env:TEMP 'adskill-candidate-setup.log'
  $wizard = Start-Process (Join-Path $Root 'CandidateSetup.exe') -ArgumentList '/LANG=english','/NORESTART',('/LOG="' + $candidateLog + '"') -PassThru
  $last = ''
  $observations = @{}
  $seenFinish = $false
  $installStarted = $false
  $confirmedCloseApplications = $false
  $deadline = [DateTime]::UtcNow.AddSeconds(65)
  while (!$wizard.HasExited -and [DateTime]::UtcNow -lt $deadline) {
    $pids = @($wizard.Id) + @(Get-CimInstance Win32_Process -Filter ("ParentProcessId = " + $wizard.Id) | ForEach-Object ProcessId)
    foreach ($window in [AdsSetupQaUi]::Windows([int[]]$pids)) {
      $title = [AdsSetupQaUi]::Text($window)
      $class = [AdsSetupQaUi]::ClassName($window)
      if ($observations.Count -lt 12 -and !$observations.ContainsKey($title+'|'+$class)) {
        $observations[$title+'|'+$class] = $true
        Mark ('WIZARD_WINDOW '+$class+' '+$title)
      }
      if ($title -notmatch '^Setup\s*-\s*ADS Kill(?:\s+0\.2\.3-beta14)?$' -or $class -ne 'TWizardForm') { continue }
      $buttons = [AdsSetupQaUi]::Buttons($window)
      foreach ($button in $buttons) {
        $name = [AdsSetupQaUi]::Text($button).Replace('&','').Trim()
        if ($name -notin @('Next >','Next','Install','Finish')) { continue }
        # On the synthetic Preparing page only, confirm the normal close option.
        # Post this click: Inno can handle installation synchronously on that event.
        if ($installStarted -and $name -in @('Next >','Next')) {
          if ($confirmedCloseApplications) { continue }
          $closeOption = $buttons | Where-Object { [AdsSetupQaUi]::Text($_).Replace('&','').Trim() -ceq 'Automatically close the applications' } | Select-Object -First 1
          if (!$closeOption) { continue }
          if (![AdsSetupQaUi]::IsChecked($closeOption)) {
            if (![AdsSetupQaUi]::Click($window,$closeOption)) { throw 'Close applications option did not respond' }
            if (![AdsSetupQaUi]::IsChecked($closeOption)) { throw 'Close applications option did not stay selected' }
          }
          if (![AdsSetupQaUi]::QueueLongClick($window,$button)) { throw 'Could not confirm the close applications page' }
          $confirmedCloseApplications = $true
          Mark 'WIZARD_NORMAL_CLOSE_CONFIRMED'
          break
        }
        if ($installStarted -and $name -cne 'Finish') { continue }
        $stamp = $name + ':' + $button.ToInt64()
        if ($stamp -ceq $last -and $name -notin @('Next >','Next')) { continue }
        if ($name -ceq 'Finish') {
          $seenFinish = $true
          if (!$app.WaitForExit(4000) -or $app.ExitCode -ne 0) { throw 'Old app did not exit normally before successful installation' }
          if ((Get-QaHash $exe) -cne $expected) { throw 'Wrong EXE at Finish' }
          if ((Get-Item -LiteralPath $exe).VersionInfo.ProductVersion -notmatch '^0\.2\.3-beta14([+]|$)') { throw 'Expected candidate beta14 at Finish' }
          Mark 'OLD_BROWSER_CLOSED_AND_REPLACED_AT_FINISH'
        }
        Mark ('WIZARD_ACTION '+$name)
        if (![AdsSetupQaUi]::ClickWizardAction($window,$button,$name)) { throw ('Native wizard action dispatch failed: '+$name) }
        if ($name -ceq 'Install') { $installStarted = $true }
        $last = $stamp
        Start-Sleep -Milliseconds 1100
        break
      }
    }
    Start-Sleep -Milliseconds 250
  }
  if (!$wizard.HasExited -or $wizard.ExitCode -ne 0 -or !$seenFinish) { throw 'Interactive Setup did not finish normally' }
  $newApp = Wait-Probe {
    Get-Process -Name AdsKill.Windows -ErrorAction SilentlyContinue |
      Where-Object { $_.Id -ne $app.Id -and $_.Path -ieq $exe -and $_.MainWindowHandle -ne 0 } | Select-Object -First 1
  } 'new installed browser launched by Finish'
  if ((Get-QaHash $bookmarks) -cne $digest) { throw 'Favorites changed on handoff' }
  Mark 'HANDOFF_PASS'
} catch {
  Mark ("FAIL: " + $_.Exception.Message)
  foreach ($log in @($predecessorLog,$candidateLog)) {
    if ($log -and (Test-Path -LiteralPath $log -PathType Leaf)) {
      Mark ("SETUP_LOG " + [IO.Path]::GetFileName($log))
      Get-Content -LiteralPath $log -Tail 32 | ForEach-Object { Mark ("SETUP_LOG " + $_) }
    }
  }
  exit 1
} finally {
  foreach ($process in @($newApp,$app,$wizard)) {
    if ($process -and !$process.HasExited) {
      $null = $process.CloseMainWindow()
      if (!$process.WaitForExit(4000)) { Stop-Process -Id $process.Id -ErrorAction Continue }
    }
  }
}
