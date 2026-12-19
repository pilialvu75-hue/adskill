param([Parameter(Mandatory=$true)][string]$Root)
$ErrorActionPreference = 'Stop'
if ($Root -notmatch '^C:\\Users\\Public\\Documents\\AdsKillBrowserQA[a-f0-9]{8}$') { throw 'Unexpected disposable fixture pathname' }
$result = Join-Path $Root 'result.txt'
function Mark([string]$line) { Add-Content -LiteralPath $result -Value $line }
$cert = $null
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
    $env:WEBVIEW2_USER_DATA_FOLDER = Join-Path $local 'AdskillWebViewQA'
    $env:WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS = '--host-resolver-rules="MAP example.net 127.0.0.1, MAP rejected.example.net 127.0.0.1, MAP * ~NOTFOUND" --no-proxy-server --force-renderer-accessibility'
    $env:HTTPS_PROXY = 'http://127.0.0.1:1'
    $env:HTTP_PROXY = $env:HTTPS_PROXY
    $env:ALL_PROXY = $env:HTTPS_PROXY
    $env:NO_PROXY = ''
    New-Item $env:TEMP, $env:DOTNET_BUNDLE_EXTRACT_BASE_DIR, $env:WEBVIEW2_USER_DATA_FOLDER -ItemType Directory -Force | Out-Null
    $folder = [Environment]::GetFolderPath('LocalApplicationData','DoNotVerify')
    if (!$folder -or !$folder.StartsWith(($profile + '\'), [StringComparison]::OrdinalIgnoreCase)) { $folder = $local }
    $data = Join-Path $folder 'AdsKill'
    if (!$data.StartsWith(($profile + '\'), [StringComparison]::OrdinalIgnoreCase) -or (Test-Path $data)) { throw 'Expected pristine user data location' }
    $saved = Join-Path $data 'saved-sites-v1.txt'
    $cert = [Security.Cryptography.X509Certificates.X509Certificate2]::new((Join-Path $Root 'leaf.cer'))
    Mark 'PROFILE_READY_FOR_USER_TRUST'
    $tool = Join-Path $env:SystemRoot 'System32\certutil.exe'
    $trust = Start-Process $tool -ArgumentList '-f','-user','-addstore','Root',(Join-Path $Root 'leaf.cer') -PassThru -WindowStyle Hidden
    if (!$trust.WaitForExit(14000)) {
        Stop-Process -Id $trust.Id -Force -ErrorAction SilentlyContinue
        throw 'Timed out importing the synthetic certificate into CurrentUser Root'
    }
    if ($trust.ExitCode -ne 0 -or !(Test-Path ("Cert:\CurrentUser\Root\" + $cert.Thumbprint))) {
        throw 'Synthetic certificate not trusted in CurrentUser Root'
    }
    Mark 'TRUST_CURRENT_USER_ONLY'
    Add-Type -AssemblyName UIAutomationClient
    Add-Type -AssemblyName UIAutomationTypes
$native = @'
using System;
using System.Runtime.InteropServices;
using System.Text;
public static class SavedSitesSmoke {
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
            var cls=new StringBuilder(200);
            GetClassName(h,cls,cls.Capacity);
            if (cls.ToString().IndexOf(type,StringComparison.OrdinalIgnoreCase)<0 ||
               (!String.IsNullOrEmpty(name) && Caption(h)!=name)) return true;
            found=h; return false;
        },IntPtr.Zero);
        return found;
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
    function Open-Saved {
        $main = Window 'Ads Kill'
        Invoke-Ui $main 'Siti salvati'
        return Window 'Siti salvati'
    }
    function Set-Url([IntPtr]$window,[string]$url) {
        $input = Wait-Until { [SavedSitesSmoke]::Child($window,'EDIT','') } 'address box'
        if (![SavedSitesSmoke]::SetText($input,$url)) { throw 'Synthetic address was not entered' }
    }
    function Expect-Page([IntPtr]$window,[string]$url) {
        $null = Wait-Until {
            $address = [SavedSitesSmoke]::Child($window,'EDIT','')
            $ok = [SavedSitesSmoke]::Child($window,'STATIC','Pagina HTTPS')
            [SavedSitesSmoke]::Text($address) -ceq $url -and $ok -ne [IntPtr]::Zero
        } ('rendered ' + ([Uri]$url).AbsolutePath)
    }
    function Invoke-WebLink([IntPtr]$window,[string]$name) {
        $rootNode=[Windows.Automation.AutomationElement]::FromHandle($window)
        $condition=[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty,$name)
        $deadline=[DateTime]::UtcNow.AddSeconds(12)
        do {
            $link=$rootNode.FindFirst([Windows.Automation.TreeScope]::Descendants,$condition)
            if ($link) {
                try {
                    $invoke=$link.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern)
                    $invoke.Invoke()
                    return
                } catch [InvalidOperationException] { }
            }
            Start-Sleep -Milliseconds 250
        } while ([DateTime]::UtcNow -lt $deadline)
        throw 'Visible page link could not be activated'
    }
    $exe = Join-Path $Root 'AdsKill.Windows.exe'
    $first = 'https://example.net/read/1'
    $second = 'https://example.net/read/2'
    $p = Start-Process -FilePath $exe -PassThru
    $dialog = Open-Saved
    Set-Url $dialog $first
    Invoke-Ui $dialog 'Salva sito'
    $null = Wait-Until { (Test-Path $saved) -and ((Get-Content $saved -Raw).Trim() -ceq $first) } 'exact saved page'
    Stop-Process -Id $p.Id
    if (!$p.WaitForExit(6000)) { throw 'Candidate did not stop' }
    $p = Start-Process -FilePath $exe -PassThru
    $dialog = Open-Saved
    $list = Wait-Until { [SavedSitesSmoke]::Child($dialog,'LISTBOX','') } 'restored list'
    if (![SavedSitesSmoke]::SelectOnlyItem($list) -or (Get-Content $saved -Raw).Trim() -cne $first) { throw 'Bookmark did not persist' }
    Invoke-Ui $dialog 'Apri pagina'
    $browser = Window 'ADS Kill — Navigazione HTTPS'
    Expect-Page $browser $first
    Mark 'SAVED_PAGE_EXACT_RELAUNCH_OPEN'
    Invoke-WebLink $browser 'Pagina due QA'
    Expect-Page $browser $second
    Invoke-Ui $browser '‹'
    Expect-Page $browser $first
    Invoke-Ui $browser '›'
    Expect-Page $browser $second
    Invoke-Ui $browser '↻'
    Expect-Page $browser $second
    Invoke-WebLink $browser 'Origine separata QA'
    Start-Sleep -Milliseconds 700
    if ([SavedSitesSmoke]::Text([SavedSitesSmoke]::Child($browser,'EDIT','')) -cne $second) { throw 'Unexpected different-origin address' }
    Mark 'BROWSER_BACK_FORWARD_RELOAD_AND_CROSS_GUARD'
} catch {
    Mark ('FAIL line ' + $_.InvocationInfo.ScriptLineNumber + ': ' + $_.Exception.GetType().Name + ' ' + $_.Exception.Message)
    throw
} finally {
    if ($p -and !$p.HasExited) { Stop-Process -Id $p.Id -ErrorAction SilentlyContinue }
    if ($cert) {
        $store = [Security.Cryptography.X509Certificates.X509Store]::new('Root','CurrentUser')
        $store.Open('ReadWrite')
        try { $store.Remove($cert) } finally { $store.Close() }
    }
}
