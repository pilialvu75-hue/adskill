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
    Mark 'PROFILE_READY_NO_TRUST_CHANGES'
    Add-Type -AssemblyName UIAutomationClient
    Add-Type -AssemblyName UIAutomationTypes
    Add-Type -AssemblyName System.Windows.Forms

    # Process-only synthetic routing; there are no external browser endpoints.
    $env:WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS = '--host-resolver-rules="MAP manhuaplus.com 127.0.0.1, MAP jsc.adskeeper.com 127.0.0.1, MAP * ~NOTFOUND" --no-proxy-server'
    $env:HTTPS_PROXY = 'http://127.0.0.1:1'
    $env:HTTP_PROXY = $env:HTTPS_PROXY
    $env:ALL_PROXY = $env:HTTPS_PROXY
$native = @'
using System;
using System.Runtime.InteropServices;
using System.Text;
public static class SavedSitesSmoke {
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern void mouse_event(uint flags,uint x,uint y,uint data,UIntPtr extra);
    [DllImport("user32.dll")] private static extern IntPtr GetDlgItem(IntPtr h,int id);
    [DllImport("user32.dll", EntryPoint="SendMessageTimeoutW")]
    private static extern IntPtr QueryMessage(IntPtr h,uint msg,UIntPtr w,IntPtr l,uint flags,uint ms,out UIntPtr result);
    public static int TabCount(IntPtr tab) {
        UIntPtr result;
        if (QueryMessage(tab,0x1304,UIntPtr.Zero,IntPtr.Zero,2,500,out result)==IntPtr.Zero) return -1;
        return (int)result.ToUInt64();
    }
    public static int ComboCount(IntPtr combo) {
        UIntPtr result;
        if (QueryMessage(combo,0x0146,UIntPtr.Zero,IntPtr.Zero,2,500,out result)==IntPtr.Zero) return -1;
        return unchecked((int)result.ToUInt64());
    }
    public static int ListCount(IntPtr list) {
        UIntPtr result;
        if (QueryMessage(list,0x018B,UIntPtr.Zero,IntPtr.Zero,2,500,out result)==IntPtr.Zero) return -1;
        return unchecked((int)result.ToUInt64());
    }
    public static int ListIndex(IntPtr list) {
        UIntPtr result;
        if (QueryMessage(list,0x0188,UIntPtr.Zero,IntPtr.Zero,2,500,out result)==IntPtr.Zero) return -2;
        return unchecked((int)result.ToUInt64());
    }
    public static string ListText(IntPtr list, int index) {
        if (index<0 || index>=ListCount(list)) return "";
        UIntPtr result;
        if (QueryMessage(list,0x018A,(UIntPtr)(uint)index,IntPtr.Zero,2,500,out result)==IntPtr.Zero || result.ToUInt64()>255) return "";
        var b=new StringBuilder(256);
        if (TextOut(list,0x0189,(UIntPtr)(uint)index,b,2,500,out result)==IntPtr.Zero || result.ToUInt64()>255) return "";
        return b.ToString();
    }
    public static bool DefaultsNo(IntPtr dialog) {
        UIntPtr result;
        if (QueryMessage(dialog,0x0400,UIntPtr.Zero,IntPtr.Zero,2,500,out result)==IntPtr.Zero) return false;
        return (result.ToUInt64() & 0xffffffffUL)==0x534b0007UL;
    }
    public static bool Choose(IntPtr dialog,int id) {
        if (GetForegroundWindow()!=dialog || GetDlgItem(dialog,id)==IntPtr.Zero) return false;
        return Post(dialog,0x0111,(IntPtr)id,GetDlgItem(dialog,id));
    }
    public static bool ShowsDestination(IntPtr dialog,string target) {
        bool found=false;
        EnumChildWindows(dialog,delegate(IntPtr h, IntPtr _) {
            if (!IsWindowVisible(h)) return true;
            var cls=new StringBuilder(200);
            GetClassName(h,cls,cls.Capacity);
            if (cls.ToString().IndexOf("STATIC",StringComparison.OrdinalIgnoreCase)<0 ||
                !Caption(h).TrimEnd().EndsWith(target,StringComparison.Ordinal)) return true;
            found=true; return false;
        },IntPtr.Zero);
        return found;
    }
    public static bool ContainsCaption(IntPtr dialog,string value) {
        bool found=false;
        EnumChildWindows(dialog,delegate(IntPtr h, IntPtr _) {
            if (!IsWindowVisible(h)) return true;
            if (Caption(h).IndexOf(value,StringComparison.Ordinal)>=0) { found=true; return false; }
            return true;
        },IntPtr.Zero);
        return found;
    }
    public static IntPtr Foreground(uint process) {
        var h=GetForegroundWindow();uint pid;GetWindowThreadProcessId(h,out pid);
        return pid==process?h:IntPtr.Zero;
    }
    public static bool IsProcessWindow(IntPtr window,uint process) {
        uint pid;
        return window!=IntPtr.Zero && GetWindowThreadProcessId(window,out pid)!=0 && pid==process && IsWindowVisible(window);
    }
    public static bool Pointer(IntPtr expected,int x,int y) {
        if (GetForegroundWindow()!=expected || !SetCursorPos(x,y)) return false;
        mouse_event(2u,0,0,0,UIntPtr.Zero);
        mouse_event(4u,0,0,0,UIntPtr.Zero);
        return true;
    }
    private delegate bool EnumFn(IntPtr h, IntPtr context);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumFn callback, IntPtr context);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, EnumFn callback, IntPtr context);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr h);
    public static bool Close(IntPtr h) { return Post(h,0x0010,IntPtr.Zero,IntPtr.Zero); }
    public static bool Enabled(IntPtr h) { return h != IntPtr.Zero && IsWindowEnabled(h); }
    public static string Text(IntPtr h) { return h == IntPtr.Zero ? "" : Caption(h); }
    [DllImport("user32.dll")] private static extern IntPtr GetParent(IntPtr h);
    [DllImport("user32.dll")] private static extern int GetDlgCtrlID(IntPtr h);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] private static extern int GetClassName(IntPtr h, StringBuilder s, int cap);
    [DllImport("user32.dll", CharSet=CharSet.Unicode, EntryPoint="SendMessageTimeoutW")] private static extern IntPtr TextOut(IntPtr h,uint msg,UIntPtr w,StringBuilder s,uint flags,uint ms,out UIntPtr result);
    [DllImport("user32.dll", CharSet=CharSet.Unicode, EntryPoint="SendMessageTimeoutW")] private static extern IntPtr TextIn(IntPtr h,uint msg,UIntPtr w,string s,uint flags,uint ms,out UIntPtr result);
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
    public sealed class WindowMatch {
        public IntPtr Handle { get; private set; }
        public string Title { get; private set; }
        public WindowMatch(IntPtr handle,string title) { Handle=handle; Title=title; }
    }
    // A single observation: classify the exact caption captured during the
    // same enumeration, never an exact search followed by a prefix search.
    public static WindowMatch WindowSnapshot(uint process,string titleStart) {
        WindowMatch found=null;
        EnumWindows(delegate(IntPtr h, IntPtr _) {
            uint owner;
            GetWindowThreadProcessId(h,out owner);
            if (owner!=process || !IsWindowVisible(h)) return true;
            var caption=Caption(h);
            if (!caption.StartsWith(titleStart,StringComparison.Ordinal)) return true;
            found=new WindowMatch(h,caption); return false;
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
    function Hit-Link([string]$caption) {
        $rootNode = [Windows.Automation.AutomationElement]::FromHandle($browser)
        $name = [Windows.Automation.PropertyCondition]::new(
            [Windows.Automation.AutomationElement]::NameProperty, $caption)
        $null = Wait-Until {
            $link = $rootNode.FindFirst([Windows.Automation.TreeScope]::Descendants,$name)
            if (!$link -or $link.Current.IsOffscreen) { return $false }
            $rect = $link.Current.BoundingRectangle
            if ($rect.IsEmpty) { return $false }
            [SavedSitesSmoke]::Pointer($browser,[int]($rect.X+$rect.Width/2),[int]($rect.Y+$rect.Height/2))
        } $caption
    }
    function Submit-Address {
        # Tab disposal/recreation can post an asynchronous focus change after
        # the new native edit is visible. Send Enter only to confirmed focus.
        $null = Wait-Until {
            $address = [SavedSitesSmoke]::Child($browser,'EDIT','')
            if ($address -eq [IntPtr]::Zero) { return $false }
            try {
                $editNode = [Windows.Automation.AutomationElement]::FromHandle($address)
                $editNode.SetFocus()
                $focused = [Windows.Automation.AutomationElement]::FocusedElement
                return ($focused -and [IntPtr]$focused.Current.NativeWindowHandle -eq $address)
            } catch [Windows.Automation.ElementNotAvailableException] { return $false }
        } 'confirmed focus on the active browser address'
        [System.Windows.Forms.SendKeys]::SendWait('{ENTER}')
    }


    function Launch-Browser {
        $script:p=Start-Process -FilePath (Join-Path $Root 'AdsKill.Windows.exe') -PassThru
        $script:browser=Window 'ADS Kill — Navigazione HTTPS'
        $null=Wait-Until {[SavedSitesSmoke]::Enabled([SavedSitesSmoke]::Child($browser,'BUTTON','Apri'))} 'native browser ready'
    }
    function Open-Page([string]$path) {
        Set-Url $browser ('https://manhuaplus.com'+$path)
        Submit-Address
        $null=Wait-Until { [SavedSitesSmoke]::Child($browser,'STATIC','Pagina HTTPS') } 'successful HTTPS navigation'
    }
    function Feedback([string]$message) {
        $null=Wait-Until {[SavedSitesSmoke]::Child($browser,'STATIC',$message)} $message
    }
    function Proof-Count([string]$marker) {
        if(!(Test-Path (Join-Path $Root 'fixture.log'))) {return 0}
        return @(Get-Content (Join-Path $Root 'fixture.log') | Where-Object {$_ -ceq $marker}).Count
    }
    function Proof([string]$marker,[int]$count=1) {
        $null=Wait-Until {(Proof-Count $marker) -ge $count} $marker
    }
    function Confirm-Cosmetic([int]$answer) {
        Invoke-Ui $browser 'ADS Kill'
        $dialog=Window 'ADS Kill – Conferma pubblicità'
        if(![SavedSitesSmoke]::Choose($dialog,$answer)){throw 'Native cosmetic confirmation failed'}
        $null=Wait-Until {[SavedSitesSmoke]::Window($p.Id,'ADS Kill – Conferma pubblicità') -eq [IntPtr]::Zero} 'cosmetic confirmation closed'
    }
    Launch-Browser
    if([SavedSitesSmoke]::Enabled([SavedSitesSmoke]::Child($browser,'BUTTON','ADS Kill'))){throw 'Cosmetic action enabled on Home'}
    Open-Page '/read/954'
    Proof 'COSMETIC_proof_954_VISIBLE'
    Confirm-Cosmetic 2 # Cancel
    Start-Sleep -Milliseconds 500
    if((Proof-Count 'COSMETIC_proof_954_HIDDEN') -ne 0){throw 'Canceled native preview hid content'}
    Mark 'COSMETIC_NATIVE_CANCEL_NO_HIDE'
    Confirm-Cosmetic 7 # No: one-page hide
    Feedback 'Pubblicità nascosta in questa pagina.'
    Proof 'COSMETIC_proof_954_HIDDEN'
    Invoke-Ui $browser 'Ripristina'
    Feedback 'Ripristino completato; memoria rimossa.'
    Proof 'COSMETIC_proof_954_VISIBLE' 2
    Mark 'COSMETIC_NATIVE_HIDE_UNDO'
    Confirm-Cosmetic 6 # Yes: explicit remembered origin
    Feedback 'Pubblicità nascosta e ricordata.'
    Proof 'COSMETIC_proof_954_HIDDEN' 2
    $store=Join-Path $data 'cosmetic-panels-v1.txt'
    $null=Wait-Until {[bool]((Test-Path $store) -and (Get-Content $store -Raw).Trim() -ceq 'https://manhuaplus.com|adskeeper|DIV|868490')} 'exact scoped local rule'
    Open-Page '/read/957'
    Proof 'COSMETIC_proof_957_VISIBLE'
    Start-Sleep -Milliseconds 5500
    if((Proof-Count 'COSMETIC_proof_957_HIDDEN') -ne 0){throw 'Different slot was hidden'}
    Open-Page '/read/955'
    Feedback 'Pubblicità ricordata e nascosta.'
    Proof 'COSMETIC_proof_955_HIDDEN'
    Mark 'COSMETIC_NATIVE_EXACT_CHAPTER_RECALL'
    # Close and reopen the same packaged browser through its ordinary entry.
    if(!$p.CloseMainWindow()){throw 'Could not close the synthetic browser'}
    if(!$p.WaitForExit(10000)){throw 'Synthetic browser did not exit'}
    $p=$null
    Launch-Browser
    Open-Page '/read/955'
    Feedback 'Pubblicità ricordata e nascosta.'
    Proof 'COSMETIC_proof_955_HIDDEN' 2
    Mark 'COSMETIC_NATIVE_RELAUNCH_RECALL'
    Open-Page '/login'
    Proof 'COSMETIC_proof_login_VISIBLE'
    $null=Wait-Until {![SavedSitesSmoke]::Enabled([SavedSitesSmoke]::Child($browser,'BUTTON','ADS Kill'))} 'Sensitive login route denied'
    Start-Sleep -Milliseconds 500
    if((Proof-Count 'COSMETIC_proof_login_HIDDEN') -ne 0){throw 'Sensitive login hidden'}
    Open-Page '/read/955'
    Feedback 'Pubblicità ricordata e nascosta.'
    Proof 'COSMETIC_proof_955_HIDDEN' 3
    Invoke-Ui $browser 'Ripristina'
    Feedback 'Ripristino completato; memoria rimossa.'
    if(!(Test-Path -LiteralPath $store -PathType Leaf) -or (Get-Item -LiteralPath $store).Length -ne 0){throw 'Remembered rule still present after undo'}
    Open-Page '/read/956'
    Proof 'COSMETIC_proof_956_VISIBLE'
    Start-Sleep -Milliseconds 1000
    if((Proof-Count 'COSMETIC_proof_956_HIDDEN') -ne 0){throw 'Forgotten rule reappeared'}
    Mark 'COSMETIC_NATIVE_PROTECTED_AND_FORGET'
    Open-Page '/read/958'
    Proof 'COSMETIC_proof_958_VISIBLE'
    Invoke-Ui $browser 'ADS Kill'
    $prompt=Window 'ADS Kill – Diagnosi facoltativa'
    if(![SavedSitesSmoke]::DefaultsNo($prompt)){throw 'Diagnostic opt-in default must be No'}
    if(![SavedSitesSmoke]::Choose($prompt,7)){throw 'Diagnostic decline failed'}
    $null=Wait-Until {[SavedSitesSmoke]::Window($p.Id,'ADS Kill – Diagnosi facoltativa') -eq [IntPtr]::Zero} 'diagnostic decline closed'
    if([SavedSitesSmoke]::Window($p.Id,'ADS Kill – Diagnosi locale') -ne [IntPtr]::Zero){throw 'Diagnostic displayed without opt-in'}
    Feedback 'Nessun riquadro pubblicitario idoneo.'
    Invoke-Ui $browser 'ADS Kill'
    $prompt=Window 'ADS Kill – Diagnosi facoltativa'
    if(![SavedSitesSmoke]::Choose($prompt,6)){throw 'Diagnostic explicit opt-in failed'}
    $diag=Window 'ADS Kill – Diagnosi locale'
    foreach($wanted in @('loader=query','widget DIV/static','DIV/fixed','protection=frame','reject=loader')){
        if(![SavedSitesSmoke]::ContainsCaption($diag,$wanted)){throw "Missing bounded native receipt $wanted"}
    }
    foreach($forbidden in @('PRIVATE_FIXTURE_SECRET','PRIVATE_FRAME','https://','868490','123456')){
        if([SavedSitesSmoke]::ContainsCaption($diag,$forbidden)){throw 'Raw data reached native diagnostic'}
    }
    # Read-only informational dialog: close its exact verified native window (X/WM_CLOSE).
    # Unlike a consent choice this needs no button focus; its dismissal cannot grant anything.
    if(![SavedSitesSmoke]::IsProcessWindow($diag,$p.Id) -or [SavedSitesSmoke]::Text($diag) -cne 'ADS Kill – Diagnosi locale' -or ![SavedSitesSmoke]::Close($diag)){throw 'Cannot close exact local diagnostic'}
    $null=Wait-Until {[SavedSitesSmoke]::Window($p.Id,'ADS Kill – Diagnosi locale') -eq [IntPtr]::Zero} 'diagnostic dismissed'
    Start-Sleep -Milliseconds 500
    if((Proof-Count 'COSMETIC_proof_958_HIDDEN') -ne 0){throw 'Read-only diagnosis hid content'}
    if(!(Test-Path -LiteralPath $store -PathType Leaf) -or (Get-Item -LiteralPath $store).Length -ne 0){throw 'Read-only diagnosis saved memory'}
    Mark 'COSMETIC_NATIVE_DIAGNOSTIC_OPT_IN_READ_ONLY'
    Open-Page '/read/959'
    Proof 'COSMETIC_proof_959_VISIBLE'
    Confirm-Cosmetic 6
    Feedback 'Pubblicità nascosta e ricordata.'
    Proof 'COSMETIC_proof_959_HIDDEN'
    $null=Wait-Until {[bool]((Test-Path $store) -and (Get-Content $store -Raw).Trim() -ceq 'https://manhuaplus.com|adskeeper-wrapper|DIV|868490')} 'exact scoped wrapper rule'
    Open-Page '/read/961'
    Proof 'COSMETIC_proof_961_VISIBLE'
    Start-Sleep -Milliseconds 5500
    if((Proof-Count 'COSMETIC_proof_961_HIDDEN') -ne 0 -or (Proof-Count 'COSMETIC_proof_961_INVALID') -ne 0){throw 'Protected sibling hidden'}
    Open-Page '/read/960'
    Feedback 'Pubblicità ricordata e nascosta.'
    Proof 'COSMETIC_proof_960_HIDDEN'
    if(!$p.CloseMainWindow() -or !$p.WaitForExit(10000)){throw 'Wrapper memory cold launch prep failed'}
    $p=$null
    Launch-Browser
    Open-Page '/read/960'
    Feedback 'Pubblicità ricordata e nascosta.'
    Proof 'COSMETIC_proof_960_HIDDEN' 2
    $visibleBefore=Proof-Count 'COSMETIC_proof_960_VISIBLE'
    Invoke-Ui $browser 'Ripristina'
    Feedback 'Ripristino completato; memoria rimossa.'
    Proof 'COSMETIC_proof_960_VISIBLE' ($visibleBefore+1)
    if(!(Test-Path -LiteralPath $store -PathType Leaf) -or (Get-Item -LiteralPath $store).Length -ne 0){throw 'Wrapper memory not forgotten'}
    Mark 'COSMETIC_NATIVE_WRAPPER_CLOSE_RECALL_RELAUNCH_UNDO'

    function Pick-Point([string]$caption) {
        $rootNode=[Windows.Automation.AutomationElement]::FromHandle($browser)
        $condition=[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty,$caption)
        for($i=0;$i -lt 100;$i++){
            $hit=$rootNode.FindFirst([Windows.Automation.TreeScope]::Descendants,$condition)
            if($hit -and !$hit.Current.IsOffscreen){
                $r=$hit.Current.BoundingRectangle
                if(!$r.IsEmpty){return @([int]($r.X+$r.Width/2),[int]($r.Y+$r.Height/2))}
            }
            Start-Sleep -Milliseconds 250
        }
        throw "Missing synthetic pick target"
    }
    function Pick-Manual([int[]]$point) {
        Invoke-Ui $browser 'ADS Kill'
        $dialog=Window 'ADS Kill – Selezione manuale'
        if(![SavedSitesSmoke]::Choose($dialog,6)){throw 'Manual pick opt-in dispatch failed'}
        $overlay=Window 'ADS Kill – Seleziona pubblicità'
        if(![SavedSitesSmoke]::IsProcessWindow($overlay,$p.Id)){throw 'Unexpected selection overlay'}
        if(![SavedSitesSmoke]::Pointer($overlay,$point[0],$point[1])){throw 'Native overlay pointer not dispatched'}
        $null=Wait-Until {[SavedSitesSmoke]::Window($p.Id,'ADS Kill – Seleziona pubblicità') -eq [IntPtr]::Zero} 'manual selection consumed'
    }
    Open-Page '/manga/reader/chapter-962/'
    Proof 'COSMETIC_proof_962_VISIBLE'
    $manualStore=Join-Path $data 'cosmetic-manual-v1.txt'
    # Wrong target over independent error: the native overlay must consume
    # pointer down and up, and no document content may be hidden.
    $wrong=Pick-Point 'Legitimate error notice'
    Pick-Manual $wrong
    $diag=Window 'ADS Kill – Diagnosi facoltativa'
    if(![SavedSitesSmoke]::Choose($diag,7)){throw 'Wrong-target diagnosis decline failed'}
    $null=Wait-Until {[SavedSitesSmoke]::Window($p.Id,'ADS Kill – Diagnosi facoltativa') -eq [IntPtr]::Zero} 'wrong target dialog closed'
    Feedback 'Selezione non idonea: nessun riquadro nascosto.'
    if((Proof-Count 'COSMETIC_proof_962_HIDDEN') -ne 0 -or (Test-Path $manualStore)){throw 'Wrong target acquired memory or hid content'}
    $ad=Pick-Point 'Synthetic marked advertisement'
    Pick-Manual $ad
    $dialog=Window 'ADS Kill – Conferma pubblicità'
    if(![SavedSitesSmoke]::Choose($dialog,2)){throw 'Manual preview cancel failed'}
    $null=Wait-Until {[SavedSitesSmoke]::Window($p.Id,'ADS Kill – Conferma pubblicità') -eq [IntPtr]::Zero} 'manual preview cancel closed'
    if((Proof-Count 'COSMETIC_proof_962_HIDDEN') -ne 0 -or (Test-Path $manualStore)){throw 'Manual cancel acquired memory or hid content'}
    $ad=Pick-Point 'Synthetic marked advertisement'
    Pick-Manual $ad
    $dialog=Window 'ADS Kill – Conferma pubblicità'
    if(![SavedSitesSmoke]::Choose($dialog,6)){throw 'Manual remember confirmation failed'}
    $null=Wait-Until {[SavedSitesSmoke]::Window($p.Id,'ADS Kill – Conferma pubblicità') -eq [IntPtr]::Zero} 'manual remember closed'
    Feedback 'Pubblicità nascosta e ricordata.'
    Proof 'COSMETIC_proof_962_HIDDEN'
    $sha=[Security.Cryptography.SHA256]::Create()
    try{$digest=[BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes('/manga/reader/chapter-*'))).Replace('-','').ToLowerInvariant()}finally{$sha.Dispose()}
    $expected='https://manhuaplus.com|'+$digest+'|adskeeper-manual|DIV|868490'
    $null=Wait-Until {[bool]((Test-Path $manualStore) -and (Get-Content $manualStore -Raw).Trim() -ceq $expected)} 'separate scoped manual rule'
    Open-Page '/manga/other/chapter-965/'
    Proof 'COSMETIC_proof_965_VISIBLE'
    Start-Sleep -Milliseconds 1000
    if((Proof-Count 'COSMETIC_proof_965_HIDDEN') -ne 0){throw 'Manual memory leaked to other series'}
    Open-Page '/manga/reader/chapter-964/'
    Proof 'COSMETIC_proof_964_VISIBLE'
    Start-Sleep -Milliseconds 5500
    if((Proof-Count 'COSMETIC_proof_964_HIDDEN') -ne 0){throw 'Manual recall hid protected sibling'}
    Open-Page '/manga/reader/chapter-963/'
    Feedback 'Pubblicità ricordata e nascosta.'
    Proof 'COSMETIC_proof_963_HIDDEN'
    if(!$p.CloseMainWindow() -or !$p.WaitForExit(10000)){throw 'Manual scoped memory cold launch prep failed'}
    $p=$null
    Launch-Browser
    Open-Page '/manga/reader/chapter-963/'
    Feedback 'Pubblicità ricordata e nascosta.'
    Proof 'COSMETIC_proof_963_HIDDEN' 2
    $visibleBefore=Proof-Count 'COSMETIC_proof_963_VISIBLE'
    Invoke-Ui $browser 'Ripristina'
    Feedback 'Ripristino completato; memoria rimossa.'
    Proof 'COSMETIC_proof_963_VISIBLE' ($visibleBefore+1)
    if(!(Test-Path -LiteralPath $manualStore -PathType Leaf) -or (Get-Item -LiteralPath $manualStore).Length -ne 0){throw 'Manual memory not forgotten'}
    Mark 'COSMETIC_NATIVE_MANUAL_POINTER_SCOPE_UNDO'
    exit 0
} catch {
    Mark ('FAIL line '+$_.InvocationInfo.ScriptLineNumber+': '+$_.Exception.Message)
    exit 1
} finally {
    if($p -and !$p.HasExited) {Stop-Process -Id $p.Id -Force -ErrorAction Continue}
}
