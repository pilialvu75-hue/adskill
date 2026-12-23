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
    $env:WEBVIEW2_USER_DATA_FOLDER = Join-Path $local 'AdskillWebViewQA'
    $env:WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS = '--host-resolver-rules="MAP example.net 127.0.0.1, MAP rejected.example.net 127.0.0.1, MAP * ~NOTFOUND" --no-proxy-server'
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
    Mark 'PROFILE_READY_NO_TRUST_CHANGES'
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
            if (!IsWindowVisible(h)) return true;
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
        $browser = Window 'ADS Kill — Navigazione HTTPS'
        Invoke-Ui $browser 'Impostazioni e protezione'
        $main = Window 'Ads Kill — Windows'
        $null = Wait-Until { [SavedSitesSmoke]::Child($main,'BUTTON','Scarica ZIP portatile') } 'explicit portable ZIP choice'
        $null = Wait-Until {
            $setup = [SavedSitesSmoke]::Child($main,'BUTTON','Apri pagina del Setup')
            [SavedSitesSmoke]::Enabled($setup)
        } 'available Setup release page without a network check'
        Invoke-Ui $main 'Siti salvati'
        return Window 'Siti salvati'
    }
    function Set-Url([IntPtr]$window,[string]$url) {
        $input = Wait-Until { [SavedSitesSmoke]::Child($window,'EDIT','') } 'address box'
        if (![SavedSitesSmoke]::SetText($input,$url)) { throw 'Synthetic address was not entered' }
    }
    $exe = Join-Path $Root 'AdsKill.Windows.exe'
    $first = 'https://example.net/read/1'
    $p = Start-Process -FilePath $exe -PassThru
    # Observe the actual native Nexus entry, not a WebView or test-only hook.
    $browser = Window 'ADS Kill — Navigazione HTTPS'
    Invoke-Ui $browser 'Nexus'
    $nexus = Window 'AIVEXUS Nexus'
    $null = Wait-Until { [SavedSitesSmoke]::Child($nexus,'BUTTON','Applica gruppo') } 'native group selection'
    $null = Wait-Until { [SavedSitesSmoke]::Child($nexus,'BUTTON','Inoltra con anteprima') } 'native preview action'
    $null = Wait-Until { [SavedSitesSmoke]::Child($nexus,'STATIC','Chat locale · account non collegati. Le etichette sono scelte da te, non identità verificate.') } 'unverified identity notice'
    Invoke-Ui $nexus 'Chiudi'
    Mark 'NATIVE_NEXUS_ENTRY_NO_ACCOUNT_LINK'
    $dialog = Open-Saved
    Set-Url $dialog $first
    Invoke-Ui $dialog 'Salva sito'
    $null = Wait-Until {
        if ([SavedSitesSmoke]::Child($dialog,'STATIC','Operazione locale non riuscita.') -ne [IntPtr]::Zero) {
            throw 'The packaged app reported local storage unavailable'
        }
        if ([SavedSitesSmoke]::Child($dialog,'STATIC','Profilo Windows non disponibile.') -ne [IntPtr]::Zero) {
            throw 'The packaged app could not resolve the Windows profile'
        }
        if ([SavedSitesSmoke]::Child($dialog,'STATIC','Indirizzo non valido, già salvato o elenco pieno.') -ne [IntPtr]::Zero) {
            throw 'The packaged app rejected the synthetic bookmark text'
        }
        [SavedSitesSmoke]::Child($dialog,'STATIC','Pagina salvata.') -ne [IntPtr]::Zero
    } 'saved page confirmation'
    Mark 'PACKAGED_SAVE_CONFIRMED'
    Stop-Process -Id $p.Id
    if (!$p.WaitForExit(6000)) { throw 'Candidate did not stop' }
    $p = Start-Process -FilePath $exe -PassThru
    $browser = Window 'ADS Kill — Navigazione HTTPS'
    $null = Wait-Until {
        $tile = [SavedSitesSmoke]::Child($browser,'BUTTON','example.net/read/1')
        [SavedSitesSmoke]::Enabled($tile)
    } 'saved page tile appears on blank home'
    $address = [SavedSitesSmoke]::Child($browser,'EDIT','')
    if ([SavedSitesSmoke]::Text($address) -cne '') { throw 'Saved page was navigated before tapping its home tile' }
    Invoke-Ui $browser 'example.net/read/1'
    $null = Wait-Until {
        $address = [SavedSitesSmoke]::Child($browser,'EDIT','')
        [SavedSitesSmoke]::Text($address) -ceq $first -and
            [SavedSitesSmoke]::Child($browser,'STATIC','Navigazione non completata.') -ne [IntPtr]::Zero
    } 'exact saved home tile submitted and rejected untrusted TLS'
    Mark 'HOME_TILE_EXPLICIT_EXACT_SAVED_URL'
    $dialog = Open-Saved
    $list = Wait-Until { [SavedSitesSmoke]::Child($dialog,'LISTBOX','') } 'restored list'
    if (![SavedSitesSmoke]::SelectOnlyItem($list)) { throw 'Bookmark did not persist' }
    Invoke-Ui $dialog 'Apri pagina'
    $browser = Window 'ADS Kill — Navigazione HTTPS'
    $null = Wait-Until {
        $address = [SavedSitesSmoke]::Child($browser,'EDIT','')
        $open = [SavedSitesSmoke]::Child($browser,'BUTTON','Apri')
        [SavedSitesSmoke]::Text($address) -ceq $first -and [SavedSitesSmoke]::Enabled($open)
    } 'browser initialized with exact saved page after relaunch'
    Mark 'SAVED_PAGE_EXACT_RELAUNCH_OPEN'
    $null = Wait-Until {
        [SavedSitesSmoke]::Child($browser,'STATIC','Navigazione non completata.')
    } 'untrusted loopback TLS rejected in normal package'
    Mark 'UNTRUSTED_LOOPBACK_REJECTED'
} catch {
    Mark ('FAIL line ' + $_.InvocationInfo.ScriptLineNumber + ': ' + $_.Exception.GetType().Name + ' ' + $_.Exception.Message)
    throw
} finally {
    if ($p -and !$p.HasExited) { Stop-Process -Id $p.Id -ErrorAction SilentlyContinue }
}
