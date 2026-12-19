param([Parameter(Mandatory=$true)][string]$Root)
$ErrorActionPreference = 'Stop'
if ($Root -notmatch '^C:\\Users\\Public\\Documents\\AdsKillBrowserQA[a-f0-9]{8}$') { throw 'Unexpected disposable fixture pathname' }
$result = Join-Path $Root 'result.txt'
function Mark([string]$line) { Add-Content -LiteralPath $result -Value $line }
$p = $null
try {
    $id = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = [Security.Principal.WindowsPrincipal]::new($id)
    if ($principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator) -or
        -not $id.Name.Split('\')[-1].StartsWith('AKWinQA')) { throw 'Expected only a synthetic non-admin identity' }
    Mark 'NON_ELEVATED_SYNTHETIC_ENTRY'
    # A new synthetic user may receive an empty known-folder value before first use.
    $name = $id.Name.Split('\')[-1]
    $profile = [Environment]::GetFolderPath('UserProfile','DoNotVerify')
    if (!$profile -or [IO.Path]::GetFileName($profile) -cne $name) {
        $profile = Join-Path (Join-Path $env:SystemDrive 'Users') $name
    }
    if (!(Test-Path -LiteralPath $profile -PathType Container)) { throw 'Synthetic profile was not loaded' }
    $local = Join-Path $profile 'AppData\Local'
    $env:LOCALAPPDATA = $local
    $env:TEMP = Join-Path $local 'Temp'
    $env:TMP = $env:TEMP
    $env:DOTNET_BUNDLE_EXTRACT_BASE_DIR = Join-Path $local 'AdskillBundleQA'
    foreach ($key in @('WEBVIEW2_BROWSER_EXECUTABLE_FOLDER','WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS','WEBVIEW2_USER_DATA_FOLDER','HTTPS_PROXY','HTTP_PROXY','ALL_PROXY','NO_PROXY')) {
        if ([Environment]::GetEnvironmentVariable($key)) { throw ('Unexpected browser/transport override: ' + $key) }
    }
    New-Item $env:TEMP, $env:DOTNET_BUNDLE_EXTRACT_BASE_DIR -ItemType Directory -Force | Out-Null
    $folder = [Environment]::GetFolderPath('LocalApplicationData','DoNotVerify')
    if (!$folder -or !$folder.StartsWith(($profile + '\'), [StringComparison]::OrdinalIgnoreCase)) { $folder = $local }
    $data = Join-Path $folder 'AdsKill'
    if (!$data.StartsWith(($profile + '\'), [StringComparison]::OrdinalIgnoreCase) -or (Test-Path $data)) { throw 'Expected pristine user data location' }
    $saved = Join-Path $data 'saved-sites-v1.txt'
    Mark 'PROFILE_READY_NO_TRUST_CHANGES'
    Add-Type -AssemblyName UIAutomationClient
    Add-Type -AssemblyName UIAutomationTypes
    Add-Type -AssemblyName System.Windows.Forms

    # Process-only synthetic routing; there are no external browser endpoints.
    $env:WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS = '--host-resolver-rules="MAP example.net 127.0.0.1, MAP example.org 127.0.0.1, MAP * ~NOTFOUND" --no-proxy-server'
    $env:HTTPS_PROXY = 'http://127.0.0.1:1'
    $env:HTTP_PROXY = $env:HTTPS_PROXY
    $env:ALL_PROXY = $env:HTTPS_PROXY
    Add-Type -AssemblyName System.Windows.Forms
    Add-Type -AssemblyName UIAutomationClient
    Add-Type -AssemblyName UIAutomationTypes
$native = @'
using System;
using System.Runtime.InteropServices;
using System.Text;
public static class SavedSitesSmoke {
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern void mouse_event(uint flags,uint x,uint y,uint data,UIntPtr extra);
    [DllImport("user32.dll")] private static extern IntPtr GetDlgItem(IntPtr h,int id);
    public static bool Pointer(IntPtr expected,int x,int y,bool right) {
        if (GetForegroundWindow()!=expected || !SetCursorPos(x,y)) return false;
        mouse_event(right?8u:2u,0,0,0,UIntPtr.Zero);
        mouse_event(right?16u:4u,0,0,0,UIntPtr.Zero);
        return true;
    }
    public static bool Choose(IntPtr dialog,int id) {
        if (GetForegroundWindow()!=dialog || GetDlgItem(dialog,id)==IntPtr.Zero) return false;
        return Post(dialog,0x0111,(IntPtr)id,GetDlgItem(dialog,id));
    }
    private delegate bool EnumFn(IntPtr h, IntPtr context);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumFn callback, IntPtr context);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, EnumFn callback, IntPtr context);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr h);
    public static bool Enabled(IntPtr h) { return h != IntPtr.Zero && IsWindowEnabled(h); }
    public static string Text(IntPtr h) { return h == IntPtr.Zero ? "" : Caption(h); }
    [DllImport("user32.dll")] private static extern IntPtr GetParent(IntPtr h);
    [DllImport("user32.dll")] private static extern int GetDlgCtrlID(IntPtr h);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] private static extern int GetClassName(IntPtr h, StringBuilder s, int cap);
    [DllImport("user32.dll", CharSet=CharSet.Unicode, EntryPoint="SendMessageTimeoutW")] private static extern IntPtr TextOut(IntPtr h,uint msg,UIntPtr w,StringBuilder s,uint flags,uint ms,out UIntPtr result);
    [DllImport("user32.dll", CharSet=CharSet.Unicode, EntryPoint="SendMessageTimeoutW")] private static extern IntPtr TextIn(IntPtr h,uint msg,UIntPtr w,string s,uint flags,uint ms,out UIntPtr result);
    [DllImport("user32.dll", EntryPoint="SendMessageTimeoutW")] private static extern IntPtr Number(IntPtr h,uint msg,UIntPtr w,IntPtr l,uint flags,uint ms,out UIntPtr result);
    [DllImport("user32.dll", EntryPoint="PostMessageW")] private static extern bool Post(IntPtr h,uint msg,IntPtr w,IntPtr l);
    private static string Caption(IntPtr h) {
        var b = new StringBuilder(512);
        UIntPtr result;
        if (TextOut(h,0x000D,(UIntPtr)512,b,2,500,out result) == IntPtr.Zero) return "";
        return b.ToString();
    }
    public static IntPtr Window(uint process, string titleStart) {
        IntPtr found=IntPtr.Zero;
        EnumWindows(delegate(IntPtr h, IntPtr _) {
            uint owner;
            GetWindowThreadProcessId(h,out owner);
            if (owner!=process || !IsWindowVisible(h) || !Caption(h).StartsWith(titleStart,StringComparison.Ordinal)) return true;
            found=h; return false;
        },IntPtr.Zero);
        return found;
    }
    public static IntPtr Child(IntPtr window, string type, string name) {
        IntPtr found=IntPtr.Zero;
        EnumChildWindows(window,delegate(IntPtr h, IntPtr _) {
            if (!IsWindowVisible(h)) return true;
            var cls=new StringBuilder(200);
            GetClassName(h,cls,cls.Capacity);
            if (cls.ToString().IndexOf(type,StringComparison.OrdinalIgnoreCase)<0 ||
               (!String.IsNullOrEmpty(name) && Caption(h)!=name)) return true;
            found=h; return false;
        },IntPtr.Zero);
        return found;
    }
    public static int VisibleButtonCount(IntPtr window, string name) {
        int count=0;
        EnumChildWindows(window,delegate(IntPtr h, IntPtr _) {
            if (IsWindowVisible(h)) {
                var cls=new StringBuilder(200);
                GetClassName(h,cls,cls.Capacity);
                if (cls.ToString().IndexOf("BUTTON",StringComparison.OrdinalIgnoreCase)>=0 &&
                    Caption(h)==name) count++;
            }
            return true;
        },IntPtr.Zero);
        return count;
    }
    public static bool Click(IntPtr button) {
        // BN_CLICKED to the WinForms parent; unlike synchronous Invoke it does not wait on a modal dialog.
        return Post(GetParent(button),0x0111,(IntPtr)(GetDlgCtrlID(button)&0xffff),button);
    }
    public static bool SetText(IntPtr edit,string text) {
        UIntPtr result;
        return TextIn(edit,0x000C,UIntPtr.Zero,text,2,500,out result)!=IntPtr.Zero && result!=UIntPtr.Zero;
    }
    public static bool SelectOnlyItem(IntPtr list) {
        UIntPtr n;
        if (Number(list,0x018B,UIntPtr.Zero,IntPtr.Zero,2,500,out n)==IntPtr.Zero || n.ToUInt64()!=1) return false;
        return Number(list,0x0186,UIntPtr.Zero,IntPtr.Zero,2,500,out n)!=IntPtr.Zero && n.ToUInt64()==0;
    }
}
'@
Add-Type -TypeDefinition $native
    function Window([string]$name) {
        return Wait-Until { [SavedSitesSmoke]::Window($p.Id,$name) } $name
    }
    function Wait-Until([scriptblock]$probe,[string]$stage) {
        for ($i=0; $i -lt 100; $i++) {
            $found = & $probe
            if (($found -is [IntPtr] -and $found -ne [IntPtr]::Zero) -or ($found -is [bool] -and $found)) { return $found }
            Start-Sleep -Milliseconds 250
        }
        throw "Fixture did not reach: $stage"
    }
    function Invoke-Ui([IntPtr]$parent,[string]$name) {
        $button = Wait-Until {
            $candidate = [SavedSitesSmoke]::Child($parent,'BUTTON',$name)
            if ([SavedSitesSmoke]::Enabled($candidate)) { $candidate }
        } $name
        if (![SavedSitesSmoke]::Click($button)) { throw "Button dispatch failed: $name" }
    }
    function Set-Url([IntPtr]$window,[string]$url) {
        $input = Wait-Until { [SavedSitesSmoke]::Child($window,'EDIT','') } 'address box'
        if (![SavedSitesSmoke]::SetText($input,$url)) { throw 'Synthetic address was not entered' }
    }
    function Counts([string]$case) {
        $raw = @(Get-Content (Join-Path $Root 'fixture.log'))
        if ($raw -ccontains 'UNAPPROVED_REQUEST') { throw 'Fixture received an unexpected endpoint' }
        $dest = @($raw | Where-Object { $_ -clike 'DEST *' })
        if ($case -eq 'before' -and $dest.Count -ne 0) { throw 'Destination reached before explicit confirmation' }
        if ($case -eq 'after' -and ($dest.Count -ne 1 -or $dest[0] -cne 'DEST /read/1')) { throw 'Expected exactly one confirmed destination' }
    }
    function Hit-Link([string]$caption, [bool]$right) {
        $rootNode = [Windows.Automation.AutomationElement]::FromHandle($browser)
        $name = [Windows.Automation.PropertyCondition]::new(
            [Windows.Automation.AutomationElement]::NameProperty, $caption)
        $null = Wait-Until {
            $link = $rootNode.FindFirst([Windows.Automation.TreeScope]::Descendants,$name)
            if (!$link -or $link.Current.IsOffscreen) { return $false }
            $rect = $link.Current.BoundingRectangle
            if ($rect.IsEmpty) { return $false }
            [SavedSitesSmoke]::Pointer($browser,[int]($rect.X+$rect.Width/2),[int]($rect.Y+$rect.Height/2),$right)
        } $caption
    }
    function Confirm-Window {
        return Wait-Until { [SavedSitesSmoke]::Window($p.Id, 'Apri link verso un altro sito') } 'native confirmation'
    }
    $p = Start-Process -FilePath (Join-Path $Root 'AdsKill.Windows.exe') -PassThru
    $browser = Window 'ADS Kill — Navigazione HTTPS'
    $null = Wait-Until { [SavedSitesSmoke]::Enabled([SavedSitesSmoke]::Child($browser,'BUTTON','Apri')) } 'normal browser ready'
    function Open-Source {
        Set-Url $browser 'https://example.net/landing'
        Invoke-Ui $browser 'Apri'
        $null = Wait-Until { [SavedSitesSmoke]::Child($browser,'STATIC','Pagina HTTPS') } 'closed trusted TLS navigation'
    }
    Open-Source
    Counts 'before'
    if ([SavedSitesSmoke]::Window($p.Id,'Apri link verso un altro sito') -ne [IntPtr]::Zero) { throw 'Synthetic DOM event unexpectedly opened confirmation' }
    Hit-Link 'Synthetic popup' $false
    Start-Sleep -Milliseconds 300
    Counts 'before'
    Hit-Link 'Synthetic redirect' $false
    Start-Sleep -Milliseconds 500
    Counts 'before'
    Open-Source
    Hit-Link 'Synthetic framed link' $false
    Start-Sleep -Milliseconds 300
    Counts 'before'
    Hit-Link 'Synthetic outside link' $false
    Start-Sleep -Milliseconds 300
    Counts 'before'
    Hit-Link 'Synthetic outside link' $true
    $dialog = Confirm-Window
    Counts 'before'
    if (![SavedSitesSmoke]::Choose($dialog,7)) { throw 'Cancel not delivered to native confirmation' }
    $null = Wait-Until { [SavedSitesSmoke]::Window($p.Id,'Apri link verso un altro sito') -eq [IntPtr]::Zero } 'decline closed confirmation'
    Counts 'before'
    Hit-Link 'Synthetic outside link' $true
    $dialog = Confirm-Window
    Counts 'before'
    if (![SavedSitesSmoke]::Choose($dialog,6)) { throw 'Approval not delivered to native confirmation' }
    $null = Wait-Until {
        $edit = [SavedSitesSmoke]::Child($browser,'EDIT','')
        [SavedSitesSmoke]::Text($edit) -ceq 'https://example.org/read/1' -and
            [SavedSitesSmoke]::Child($browser,'STATIC','Pagina HTTPS') -ne [IntPtr]::Zero
    } 'native confirmation opens exact protected destination in new tab'
    Counts 'after'
    Mark 'CONFIRMED_CROSS_SITE_ZERO_BEFORE_ONE_AFTER'
} catch {
    Mark ('FAIL line ' + $_.InvocationInfo.ScriptLineNumber + ': ' + $_.Exception.GetType().Name + ' ' + $_.Exception.Message)
    throw
} finally {
    if ($p -and !$p.HasExited) { Stop-Process -Id $p.Id -ErrorAction SilentlyContinue }
}
