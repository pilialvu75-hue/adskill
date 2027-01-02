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
    // Only the exact synthetic process's informational diagnostic can use
    // the full bounded receipt. No text is returned/logged by this helper.
    public static bool DiagnosticContainsCaption(IntPtr dialog,uint process,string value) {
        if (!IsProcessWindow(dialog,process) || Caption(dialog)!="ADS Kill – Diagnosi locale") return false;
        bool found=false,valid=true;
        EnumChildWindows(dialog,delegate(IntPtr h, IntPtr _) {
            if (!IsWindowVisible(h)) return true;
            var cls=new StringBuilder(200);
            GetClassName(h,cls,cls.Capacity);
            if (!cls.ToString().Equals("Static",StringComparison.OrdinalIgnoreCase)) return true;
            UIntPtr length,read;
            if (QueryMessage(h,0x000E,UIntPtr.Zero,IntPtr.Zero,2,500,out length)==IntPtr.Zero || length.ToUInt64()>4096UL) {valid=false;return false;}
            int count=(int)length.ToUInt64(); 
            var b=new StringBuilder(count+1);
            if (TextOut(h,0x000D,(UIntPtr)(uint)(count+1),b,2,500,out read)==IntPtr.Zero ||
                read.ToUInt64()!=(ulong)count || b.Length!=count) {valid=false;return false;}
            if(b.ToString().IndexOf(value,StringComparison.Ordinal)>=0)found=true;
            return true;
        },IntPtr.Zero);
        if(!valid)throw new InvalidOperationException("Bounded diagnostic receipt could not be read exactly");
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
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left,Top,Right,Bottom; }
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window,out Rect rect);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window,IntPtr insert,int x,int y,int cx,int cy,uint flags);
    public static bool LeftHeld() { return (GetAsyncKeyState(1)&unchecked((short)0x8000))!=0; }
    public static bool PointerDown(IntPtr expected,int x,int y) {
        if(GetForegroundWindow()!=expected||LeftHeld()||!SetCursorPos(x,y))return false;
        mouse_event(2u,0,0,0,UIntPtr.Zero);return true;
    }
    public static void PointerUp() { mouse_event(4u,0,0,0,UIntPtr.Zero); }
    public static bool MovePointer(int x,int y) { return SetCursorPos(x,y); }
    public static bool Activate(IntPtr window) { return GetForegroundWindow()==window||SetForegroundWindow(window); }
    public static bool Focused(IntPtr window) { return GetForegroundWindow()==window; }
    public static int[] Bounds(IntPtr window) {
        Rect r;if(!GetWindowRect(window,out r))return null;
        return new[]{r.Left,r.Top,r.Right-r.Left,r.Bottom-r.Top};
    }
    public static bool MoveResize(IntPtr window,int x,int y,int width,int height) {
        // Closed native QA only: no activation or z-order changes.
        return SetWindowPos(window,IntPtr.Zero,x,y,width,height,0x0014);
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
        if(![SavedSitesSmoke]::DiagnosticContainsCaption($diag,$p.Id,$wanted)){throw "Missing bounded native receipt $wanted"}
    }
    foreach($forbidden in @('PRIVATE_FIXTURE_SECRET','PRIVATE_FRAME','https://','868490','123456')){
        if([SavedSitesSmoke]::DiagnosticContainsCaption($diag,$p.Id,$forbidden)){throw 'Raw data reached native diagnostic'}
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
    function Begin-Manual {
        Invoke-Ui $browser 'ADS Kill'
        $dialog=Window 'ADS Kill – Selezione manuale'
        if(![SavedSitesSmoke]::Choose($dialog,6)){throw 'Manual pick opt-in dispatch failed'}
        $overlay=Window 'ADS Kill – Seleziona pubblicità'
        if(![SavedSitesSmoke]::IsProcessWindow($overlay,$p.Id)){throw 'Unexpected selection overlay'}
        $null=Wait-Until {[SavedSitesSmoke]::Focused($overlay) -and ![SavedSitesSmoke]::Enabled($browser)} 'modal overlay foreground and disabled owner'
        return $overlay
    }
    function Pick-Manual([int[]]$point) {
        $overlay=Begin-Manual
        if(![SavedSitesSmoke]::Pointer($overlay,$point[0],$point[1])){throw 'Native overlay pointer not dispatched'}
        $null=Wait-Until {[SavedSitesSmoke]::Window($p.Id,'ADS Kill – Seleziona pubblicità') -eq [IntPtr]::Zero} 'manual selection consumed'
    }
    function Hold-Check([IntPtr]$overlay) {
        if(![SavedSitesSmoke]::LeftHeld() -or ![SavedSitesSmoke]::IsProcessWindow($overlay,$p.Id) -or [SavedSitesSmoke]::Enabled($browser)){
            throw 'Picker released the owner while a real pointer press was held'
        }
    }
    function Released-StillModal([IntPtr]$overlay) {
        $null=Wait-Until {![SavedSitesSmoke]::LeftHeld()} 'physical release observed'
        Start-Sleep -Milliseconds 100
        if(![SavedSitesSmoke]::IsProcessWindow($overlay,$p.Id) -or [SavedSitesSmoke]::Enabled($browser)){
            throw 'Picker re-enabled owner before post-release settling interval'
        }
    }
    function Await-CancelledPick {
        $null=Wait-Until { [SavedSitesSmoke]::Window($p.Id,'ADS Kill – Seleziona pubblicità') -eq [IntPtr]::Zero -and
            [SavedSitesSmoke]::Enabled($browser) -and [SavedSitesSmoke]::Enabled([SavedSitesSmoke]::Child($browser,'BUTTON','ADS Kill')) } 'cancelled picker released only after pointer settle'
        if([SavedSitesSmoke]::Window($p.Id,'ADS Kill – Conferma pubblicità') -ne [IntPtr]::Zero -or
           (Proof-Count 'COSMETIC_proof_962_HIDDEN') -ne 0 -or (Proof-Count 'COSMETIC_proof_962_INVALID') -ne 0 -or (Test-Path $manualStore)){
            throw 'Cancelled picker exposed a preview, changed content, forwarded input or saved memory'
        }
    }
    Open-Page '/manga/reader/chapter-962/'
    Proof 'COSMETIC_proof_962_VISIBLE'
    $manualStore=Join-Path $data 'cosmetic-manual-v1.txt'
    # Real double-click burst: second press held while cursor moves outside
    # the overlay and back. The modal owner must remain disabled throughout.
    $ad=Pick-Point 'Synthetic marked advertisement'
    $overlay=Begin-Manual
    try{
        $burst=[System.Diagnostics.Stopwatch]::StartNew()
        if(![SavedSitesSmoke]::Pointer($overlay,$ad[0],$ad[1]) -or ![SavedSitesSmoke]::PointerDown($overlay,$ad[0],$ad[1])){
            throw 'Double-click burst dispatch failed'
        }
        if($burst.ElapsedMilliseconds -ge [System.Windows.Forms.SystemInformation]::DoubleClickTime){throw 'Second press was outside the real double-click interval'}
        $null=Wait-Until {[SavedSitesSmoke]::LeftHeld()} 'second real press held'
        $r=[SavedSitesSmoke]::Bounds($overlay)
        if(!$r -or ![SavedSitesSmoke]::MovePointer($r[0]+10,$r[1]+$r[3]+3)){throw 'Cannot move outside modal during second press'}
        Start-Sleep -Milliseconds 250
        Hold-Check $overlay
        if(![SavedSitesSmoke]::MovePointer($ad[0],$ad[1])){throw 'Cannot return pointer to original coordinate'}
    }finally{[SavedSitesSmoke]::PointerUp()}
    Released-StillModal $overlay
    Await-CancelledPick
    Mark 'COSMETIC_NATIVE_DOUBLE_PRESS_HELD_CANCEL'

    # Actual focus loss while held. The only other window is a disposable
    # QA form with no content/account; never click another process.
    $ad=Pick-Point 'Synthetic marked advertisement'
    $overlay=Begin-Manual
    $focus=New-Object System.Windows.Forms.Form
    $focus.Text='ADS Kill QA focus target'
    $focus.ShowInTaskbar=$false
    $focus.StartPosition=[Windows.Forms.FormStartPosition]::Manual
    $focus.Size=[System.Drawing.Size]::new(200,100)
    $focus.Location=[System.Drawing.Point]::new(10,10)
    try{
        try{
            if(![SavedSitesSmoke]::PointerDown($overlay,$ad[0],$ad[1])){throw 'Focus-loss press dispatch failed'}
            $null=Wait-Until {[SavedSitesSmoke]::LeftHeld()} 'focus-loss real press held'
            $focus.Show();$focus.Activate();[System.Windows.Forms.Application]::DoEvents()
            if(![SavedSitesSmoke]::IsProcessWindow($focus.Handle,[uint32]$PID)){throw 'Invalid isolated QA focus window'}
            if(![SavedSitesSmoke]::Activate($focus.Handle)){throw 'Could not activate isolated QA focus window'}
            $null=Wait-Until {[SavedSitesSmoke]::Focused($focus.Handle)} 'verified focus transfer while held'
            Start-Sleep -Milliseconds 300
            Hold-Check $overlay
            if(![SavedSitesSmoke]::MovePointer($ad[0],$ad[1])){throw 'Cannot place release over original document coordinate'}
        }finally{[SavedSitesSmoke]::PointerUp()}
        Released-StillModal $overlay
        Await-CancelledPick
    }finally{$focus.Close();$focus.Dispose()}
    if(![SavedSitesSmoke]::Activate($browser)){throw 'Could not return to exact synthetic browser after focus test'}
    $null=Wait-Until {[SavedSitesSmoke]::Focused($browser)} 'synthetic browser reactivated'
    Mark 'COSMETIC_NATIVE_FOCUS_LOSS_HELD_CANCEL'

    # Owner move and resize, restored to exactly original geometry before
    # release. Observing drift must revoke, not just compare final position.
    $ad=Pick-Point 'Synthetic marked advertisement'
    $overlay=Begin-Manual
    $original=[SavedSitesSmoke]::Bounds($browser)
    if(!$original){throw 'Missing original synthetic host bounds'}
    try{
        if(![SavedSitesSmoke]::PointerDown($overlay,$ad[0],$ad[1])){throw 'Geometry-loss press dispatch failed'}
        $null=Wait-Until {[SavedSitesSmoke]::LeftHeld()} 'geometry-loss real press held'
        if(![SavedSitesSmoke]::MoveResize($browser,$original[0]+24,$original[1]+18,$original[2]-16,$original[3]-12)){throw 'Host move/resize failed'}
        $null=Wait-Until { ([SavedSitesSmoke]::Bounds($browser) -join ',') -cne ($original -join ',') } 'verified actual host geometry drift'
        Start-Sleep -Milliseconds 200
        Hold-Check $overlay
        if(![SavedSitesSmoke]::MoveResize($browser,$original[0],$original[1],$original[2],$original[3])){throw 'Host restore failed'}
        $null=Wait-Until { ([SavedSitesSmoke]::Bounds($browser) -join ',') -ceq ($original -join ',') } 'exact host geometry restored before release'
        Hold-Check $overlay
    }finally{
        [SavedSitesSmoke]::PointerUp()
        if(([SavedSitesSmoke]::Bounds($browser) -join ',') -cne ($original -join ',')){
            $null=[SavedSitesSmoke]::MoveResize($browser,$original[0],$original[1],$original[2],$original[3])
        }
    }
    Released-StillModal $overlay
    Await-CancelledPick
    Mark 'COSMETIC_NATIVE_GEOMETRY_DRIFT_HELD_CANCEL'

    $ad=Pick-Point 'Synthetic marked advertisement'
    $overlay=Begin-Manual
    try{
        if(![SavedSitesSmoke]::PointerDown($overlay,$ad[0],$ad[1])){throw 'Escape press dispatch failed'}
        $null=Wait-Until {[SavedSitesSmoke]::LeftHeld()} 'Escape real press held'
        [System.Windows.Forms.SendKeys]::SendWait('{ESC}')
        Start-Sleep -Milliseconds 250
        Hold-Check $overlay
    }finally{[SavedSitesSmoke]::PointerUp()}
    Released-StillModal $overlay
    Await-CancelledPick
    Mark 'COSMETIC_NATIVE_ESCAPE_HELD_CANCEL'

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

    Open-Page '/manga/shadowreader/chapter-966/'
    Proof 'COSMETIC_proof_966_VISIBLE'
    $wrong=Pick-Point 'Legitimate error notice'
    Pick-Manual $wrong
    $diag=Window 'ADS Kill – Diagnosi facoltativa'
    if(![SavedSitesSmoke]::Choose($diag,7)){throw 'Shadow wrong-target diagnosis decline failed'}
    $null=Wait-Until {[SavedSitesSmoke]::Window($p.Id,'ADS Kill – Diagnosi facoltativa') -eq [IntPtr]::Zero} 'shadow wrong target dialog closed'
    Feedback 'Selezione non idonea: nessun riquadro nascosto.'
    if((Proof-Count 'COSMETIC_proof_966_HIDDEN') -ne 0 -or (Get-Item $manualStore).Length -ne 0){throw 'Shadow wrong target acquired memory or hid content'}
    $ad=Pick-Point 'Synthetic shadow advertisement'
    Pick-Manual $ad
    $dialog=Window 'ADS Kill – Conferma pubblicità'
    if(![SavedSitesSmoke]::Choose($dialog,2)){throw 'Shadow preview cancel failed'}
    $null=Wait-Until {[SavedSitesSmoke]::Window($p.Id,'ADS Kill – Conferma pubblicità') -eq [IntPtr]::Zero} 'shadow preview cancel closed'
    if((Proof-Count 'COSMETIC_proof_966_HIDDEN') -ne 0 -or (Get-Item $manualStore).Length -ne 0){throw 'Shadow cancel acquired memory or hid content'}
    $ad=Pick-Point 'Synthetic shadow advertisement'
    Pick-Manual $ad
    $dialog=Window 'ADS Kill – Conferma pubblicità'
    if(![SavedSitesSmoke]::Choose($dialog,6)){throw 'Shadow remember confirmation failed'}
    $null=Wait-Until {[SavedSitesSmoke]::Window($p.Id,'ADS Kill – Conferma pubblicità') -eq [IntPtr]::Zero} 'shadow remember closed'
    Feedback 'Pubblicità nascosta e ricordata.'
    Proof 'COSMETIC_proof_966_HIDDEN'
    $sha=[Security.Cryptography.SHA256]::Create()
    try{$digest=[BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes('/manga/shadowreader/chapter-*'))).Replace('-','').ToLowerInvariant()}finally{$sha.Dispose()}
    $expected='https://manhuaplus.com|'+$digest+'|adskeeper-shadow|DIV|868490'
    $null=Wait-Until {[bool]((Test-Path $manualStore) -and (Get-Content $manualStore -Raw).Trim() -ceq $expected)} 'separate scoped shadow rule'
    if(!(Test-Path -LiteralPath $store -PathType Leaf) -or (Get-Item -LiteralPath $store).Length -ne 0){throw 'Shadow confirmation touched strict origin store'}
    # All actual native negative pages use the same remembered slot; none
    # may hide through a different origin/series or unproven shadow shape.
    foreach($page in @(968,969,970,971,972,973,974,975,976,977,978,979,980,981,982)){
        $series=if($page -eq 970){'shadowother'}else{'shadowreader'}
        Open-Page ('/manga/'+$series+'/chapter-'+$page+'/')
        Proof ('COSMETIC_proof_'+$page+'_VISIBLE')
        Start-Sleep -Milliseconds 5500
        if((Proof-Count ('COSMETIC_proof_'+$page+'_HIDDEN')) -ne 0 -or (Proof-Count ('COSMETIC_proof_'+$page+'_INVALID')) -ne 0){throw "Shadow negative page changed: $page"}
        if($page -in @(978,981,982)){
            Invoke-Ui $browser 'ADS Kill'
            $prompt=Window 'ADS Kill – Selezione manuale'
            if(![SavedSitesSmoke]::Choose($prompt,7)){throw 'Metadata diagnostic-only path failed'}
            $prompt=Window 'ADS Kill – Diagnosi facoltativa'
            if(![SavedSitesSmoke]::DefaultsNo($prompt) -or ![SavedSitesSmoke]::Choose($prompt,6)){throw 'Metadata diagnostic explicit opt-in failed'}
            $diag=Window 'ADS Kill – Diagnosi locale'
            $wanted=if($page -eq 978){'metadata=style0_class'}elseif($page -eq 981){'metadata=script_source_digits_over'}else{'metadata=style2_id'}
            foreach($caption in @('shadow=shadow_metadata',$wanted)){
                if(![SavedSitesSmoke]::DiagnosticContainsCaption($diag,$p.Id,$caption)){throw 'Missing bounded metadata diagnostic label'}
            }
            foreach($forbidden in @('PRIVATE_VENDOR_QUERY','https://','868490','ab123','AdskeeperC','12345678901234567890123')){
                if([SavedSitesSmoke]::DiagnosticContainsCaption($diag,$p.Id,$forbidden)){throw 'Raw metadata reached native diagnostic'}
            }
            if(![SavedSitesSmoke]::IsProcessWindow($diag,$p.Id) -or [SavedSitesSmoke]::Text($diag) -cne 'ADS Kill – Diagnosi locale' -or ![SavedSitesSmoke]::Close($diag)){throw 'Cannot close exact metadata diagnostic'}
            $null=Wait-Until {[SavedSitesSmoke]::Window($p.Id,'ADS Kill – Diagnosi locale') -eq [IntPtr]::Zero} 'metadata diagnosis dismissed'
            Feedback 'Nessun riquadro pubblicitario idoneo.'
            if((Proof-Count ('COSMETIC_proof_'+$page+'_HIDDEN')) -ne 0 -or (Proof-Count ('COSMETIC_proof_'+$page+'_INVALID')) -ne 0){throw 'Metadata diagnosis changed content or input'}
            if((Get-Content $manualStore -Raw).Trim() -cne $expected -or (Get-Item -LiteralPath $store).Length -ne 0){throw 'Metadata diagnosis changed learned memory'}
        }
    }
    Mark 'COSMETIC_NATIVE_METADATA_DIAGNOSTIC_READ_ONLY'
    Open-Page '/manga/shadowreader/chapter-967/'
    Feedback 'Pubblicità ricordata e nascosta.'
    Proof 'COSMETIC_proof_967_HIDDEN'
    if(!$p.CloseMainWindow() -or !$p.WaitForExit(10000)){throw 'Shadow memory cold launch prep failed'}
    $p=$null
    Launch-Browser
    Open-Page '/manga/shadowreader/chapter-967/'
    Feedback 'Pubblicità ricordata e nascosta.'
    Proof 'COSMETIC_proof_967_HIDDEN' 2
    $visibleBefore=Proof-Count 'COSMETIC_proof_967_VISIBLE'
    Invoke-Ui $browser 'Ripristina'
    Feedback 'Ripristino completato; memoria rimossa.'
    Proof 'COSMETIC_proof_967_VISIBLE' ($visibleBefore+1)
    if((Get-Item $manualStore).Length -ne 0){throw 'Shadow memory not forgotten'}
    if((Get-Item -LiteralPath $store).Length -ne 0){throw 'Shadow Undo touched strict origin store'}
    Mark 'COSMETIC_NATIVE_OPEN_SHADOW_POINTER_SCOPE_UNDO'

    # Separate creative-only path, with exact retained AdChoices header and
    # native close. Confirming a fixed-size residual must restore immediately.
    Open-Page '/manga/creativereader/chapter-985/'
    Proof 'COSMETIC_proof_985_VISIBLE'
    $ad=Pick-Point 'Synthetic creative advertisement'
    Pick-Manual $ad
    $dialog=Window 'ADS Kill – Conferma pubblicità'
    if(![SavedSitesSmoke]::ContainsCaption($dialog,'AdChoices') -or ![SavedSitesSmoke]::Choose($dialog,6)){throw 'Creative-only residual confirmation failed'}
    $null=Wait-Until {[SavedSitesSmoke]::Window($p.Id,'ADS Kill – Conferma pubblicità') -eq [IntPtr]::Zero} 'creative residual closed'
    Feedback 'Il contenitore resta di ostacolo: nessuna modifica mantenuta.'
    if((Proof-Count 'COSMETIC_proof_985_HIDDEN') -ne 0 -or (Proof-Count 'COSMETIC_proof_985_INVALID') -ne 0 -or (Get-Item $manualStore).Length -ne 0){throw 'Residual creative was hidden or remembered'}
    Mark 'COSMETIC_NATIVE_CREATIVE_RESIDUAL_ROLLBACK'

    Open-Page '/manga/creativereader/chapter-983/'
    Proof 'COSMETIC_proof_983_VISIBLE'
    $ad=Pick-Point 'Synthetic creative advertisement'
    Pick-Manual $ad
    $dialog=Window 'ADS Kill – Conferma pubblicità'
    if(![SavedSitesSmoke]::ContainsCaption($dialog,'AdChoices') -or ![SavedSitesSmoke]::Choose($dialog,2)){throw 'Creative preview cancel failed'}
    $null=Wait-Until {[SavedSitesSmoke]::Window($p.Id,'ADS Kill – Conferma pubblicità') -eq [IntPtr]::Zero} 'creative preview cancel closed'
    if((Proof-Count 'COSMETIC_proof_983_HIDDEN') -ne 0 -or (Get-Item $manualStore).Length -ne 0){throw 'Creative preview changed memory'}
    $ad=Pick-Point 'Synthetic creative advertisement'
    Pick-Manual $ad
    $dialog=Window 'ADS Kill – Conferma pubblicità'
    if(![SavedSitesSmoke]::ContainsCaption($dialog,'AdChoices') -or ![SavedSitesSmoke]::Choose($dialog,6)){throw 'Creative remember failed'}
    $null=Wait-Until {[SavedSitesSmoke]::Window($p.Id,'ADS Kill – Conferma pubblicità') -eq [IntPtr]::Zero} 'creative remember closed'
    Feedback 'Creatività nascosta e ricordata; ripristino automatico se cambia la struttura.'
    Proof 'COSMETIC_proof_983_HIDDEN'
    $sha=[Security.Cryptography.SHA256]::Create()
    try{$digest=[BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes('/manga/creativereader/chapter-*'))).Replace('-','').ToLowerInvariant()}finally{$sha.Dispose()}
    $expected='https://manhuaplus.com|'+$digest+'|adskeeper-shadow-creative|DIV|868490'
    $null=Wait-Until {[bool]((Test-Path $manualStore) -and (Get-Content $manualStore -Raw).Trim() -ceq $expected)} 'separate creative scope'
    if((Get-Item $store).Length -ne 0){throw 'Creative touched strict store'}

    foreach($page in @(986,987,988,989,991,992,993,994)){
        $series=if($page -eq 991){'creativeother'}else{'creativereader'}
        Open-Page ('/manga/'+$series+'/chapter-'+$page+'/')
        Proof ('COSMETIC_proof_'+$page+'_VISIBLE')
        Start-Sleep -Milliseconds 5500
        if((Proof-Count ('COSMETIC_proof_'+$page+'_HIDDEN')) -ne 0 -or (Proof-Count ('COSMETIC_proof_'+$page+'_INVALID')) -ne 0){throw "Creative negative changed: $page"}
        if($page -in @(992,993,994)){
            $ad=Pick-Point 'Synthetic creative advertisement'
            Pick-Manual $ad
            $diag=Window 'ADS Kill – Diagnosi facoltativa'
            if(![SavedSitesSmoke]::DefaultsNo($diag) -or ![SavedSitesSmoke]::Choose($diag,7)){throw 'Invalid script context not refused'}
            $null=Wait-Until {[SavedSitesSmoke]::Window($p.Id,'ADS Kill – Diagnosi facoltativa') -eq [IntPtr]::Zero} 'invalid script context decline closed'
            Feedback 'Selezione non idonea: nessun riquadro nascosto.'
            if((Proof-Count ('COSMETIC_proof_'+$page+'_HIDDEN')) -ne 0 -or (Proof-Count ('COSMETIC_proof_'+$page+'_INVALID')) -ne 0 -or (Get-Content $manualStore -Raw).Trim() -cne $expected -or (Get-Item $store).Length -ne 0){throw 'Invalid script context changed content or memory'}
        }
        if($page -eq 986){
            Invoke-Ui $browser 'ADS Kill'
            $prompt=Window 'ADS Kill – Selezione manuale'
            if(![SavedSitesSmoke]::Choose($prompt,7)){throw 'Creative diagnostic-only path failed'}
            $prompt=Window 'ADS Kill – Diagnosi facoltativa'
            if(![SavedSitesSmoke]::DefaultsNo($prompt) -or ![SavedSitesSmoke]::Choose($prompt,6)){throw 'Creative diagnostic opt-in failed'}
            $diag=Window 'ADS Kill – Diagnosi locale'
            if(![SavedSitesSmoke]::DiagnosticContainsCaption($diag,$p.Id,'creative=shadow_branch')){throw 'Missing finite creative refusal'}
            foreach($forbidden in @('PRIVATE_VENDOR_QUERY','https://','868490','ab123','logo,adchoices','onmouseover')){
                if([SavedSitesSmoke]::DiagnosticContainsCaption($diag,$p.Id,$forbidden)){throw 'Raw content in creative diagnosis'}
            }
            if(![SavedSitesSmoke]::IsProcessWindow($diag,$p.Id) -or [SavedSitesSmoke]::Text($diag) -cne 'ADS Kill – Diagnosi locale' -or ![SavedSitesSmoke]::Close($diag)){throw 'Cannot close exact creative diagnostic'}
            $null=Wait-Until {[SavedSitesSmoke]::Window($p.Id,'ADS Kill – Diagnosi locale') -eq [IntPtr]::Zero} 'creative diagnostic dismissed'
            if((Proof-Count 'COSMETIC_proof_986_HIDDEN') -ne 0 -or (Proof-Count 'COSMETIC_proof_986_INVALID') -ne 0 -or (Get-Content $manualStore -Raw).Trim() -cne $expected -or (Get-Item $store).Length -ne 0){throw 'Creative diagnosis changed content or memory'}
            Mark 'COSMETIC_NATIVE_CREATIVE_DIAGNOSTIC_READ_ONLY'
        }
    }
    Mark 'COSMETIC_NATIVE_CREATIVE_OPAQUE_CONTEXT_BOUNDARY'
    # Vendor exposure of retained AdChoices disarms and restores the card.
    Open-Page '/manga/creativereader/chapter-990/'
    Proof 'COSMETIC_proof_990_HIDDEN'
    Proof 'COSMETIC_proof_990_RETAINED'
    if((Proof-Count 'COSMETIC_proof_990_INVALID') -ne 0){throw 'AdChoices exposure interfered with native control'}
    Mark 'COSMETIC_NATIVE_CREATIVE_ADCHOICES_RETAINED'

    Open-Page '/manga/creativereader/chapter-984/'
    Feedback 'Creatività ricordata e nascosta; ripristino automatico se cambia la struttura.'
    Proof 'COSMETIC_proof_984_HIDDEN'
    if(!$p.CloseMainWindow() -or !$p.WaitForExit(10000)){throw 'Creative cold launch prep failed'}
    $p=$null
    Launch-Browser
    Open-Page '/manga/creativereader/chapter-984/'
    Feedback 'Creatività ricordata e nascosta; ripristino automatico se cambia la struttura.'
    Proof 'COSMETIC_proof_984_HIDDEN' 2
    $visibleBefore=Proof-Count 'COSMETIC_proof_984_VISIBLE'
    Invoke-Ui $browser 'Ripristina'
    Feedback 'Ripristino completato; memoria rimossa.'
    Proof 'COSMETIC_proof_984_VISIBLE' ($visibleBefore+1)
    if((Get-Item $manualStore).Length -ne 0 -or (Get-Item $store).Length -ne 0){throw 'Creative memory not forgotten'}
    Mark 'COSMETIC_NATIVE_CREATIVE_ONLY_SCOPE_UNDO'

    # The retained shell's unusual geometry is not the selected card. A
    # fixed residual is still rolled back before any rule may be remembered.
    Open-Page '/manga/overflowreader/chapter-997/'
    Proof 'COSMETIC_proof_997_VISIBLE'
    $ad=Pick-Point 'Synthetic creative advertisement'
    Pick-Manual $ad
    $dialog=Window 'ADS Kill – Conferma pubblicità'
    if(![SavedSitesSmoke]::ContainsCaption($dialog,'AdChoices') -or ![SavedSitesSmoke]::Choose($dialog,6)){throw 'Overflow residual confirmation failed'}
    $null=Wait-Until {[SavedSitesSmoke]::Window($p.Id,'ADS Kill – Conferma pubblicità') -eq [IntPtr]::Zero} 'overflow residual closed'
    Feedback 'Il contenitore resta di ostacolo: nessuna modifica mantenuta.'
    if((Proof-Count 'COSMETIC_proof_997_HIDDEN') -ne 0 -or (Proof-Count 'COSMETIC_proof_997_INVALID') -ne 0 -or (Get-Item $manualStore).Length -ne 0){throw 'Overflow residual hidden or remembered'}

    Open-Page '/manga/overflowreader/chapter-995/'
    Proof 'COSMETIC_proof_995_VISIBLE'
    $ad=Pick-Point 'Synthetic creative advertisement'
    Pick-Manual $ad
    $dialog=Window 'ADS Kill – Conferma pubblicità'
    if(![SavedSitesSmoke]::ContainsCaption($dialog,'AdChoices') -or ![SavedSitesSmoke]::Choose($dialog,6)){throw 'Narrow retained shell confirmation failed'}
    $null=Wait-Until {[SavedSitesSmoke]::Window($p.Id,'ADS Kill – Conferma pubblicità') -eq [IntPtr]::Zero} 'narrow shell confirm closed'
    Feedback 'Creatività nascosta e ricordata; ripristino automatico se cambia la struttura.'
    Proof 'COSMETIC_proof_995_HIDDEN'
    $sha=[Security.Cryptography.SHA256]::Create()
    try{$digest=[BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes('/manga/overflowreader/chapter-*'))).Replace('-','').ToLowerInvariant()}finally{$sha.Dispose()}
    $expected='https://manhuaplus.com|'+$digest+'|adskeeper-shadow-creative|DIV|868490'
    $null=Wait-Until {[bool]((Test-Path $manualStore) -and (Get-Content $manualStore -Raw).Trim() -ceq $expected)} 'exact overflow scope'
    if((Get-Item $store).Length -ne 0){throw 'Overflow touched strict store'}

    foreach($page in @(998,999,1000)){
        Open-Page ('/manga/overflowreader/chapter-'+$page+'/')
        Proof ('COSMETIC_proof_'+$page+'_VISIBLE')
        Start-Sleep -Milliseconds 5500
        if((Proof-Count ('COSMETIC_proof_'+$page+'_HIDDEN')) -ne 0 -or (Proof-Count ('COSMETIC_proof_'+$page+'_INVALID')) -ne 0){throw 'Overflow negative changed'}
        if($page -eq 998){
            $ad=Pick-Point 'Synthetic creative advertisement'
            Pick-Manual $ad
            $diag=Window 'ADS Kill – Diagnosi facoltativa'
            if(![SavedSitesSmoke]::DefaultsNo($diag) -or ![SavedSitesSmoke]::Choose($diag,7)){throw 'Nonadjacent close was accepted'}
            $null=Wait-Until {[SavedSitesSmoke]::Window($p.Id,'ADS Kill – Diagnosi facoltativa') -eq [IntPtr]::Zero} 'close refusal dialog closed'
            Feedback 'Selezione non idonea: nessun riquadro nascosto.'
        }
        if($page -eq 999){
            Invoke-Ui $browser 'ADS Kill'
            $prompt=Window 'ADS Kill – Selezione manuale'
            if(![SavedSitesSmoke]::Choose($prompt,7)){throw 'Partial card diagnostic failed'}
            $prompt=Window 'ADS Kill – Diagnosi facoltativa'
            if(![SavedSitesSmoke]::DefaultsNo($prompt) -or ![SavedSitesSmoke]::Choose($prompt,6)){throw 'Partial card diagnostic opt-in failed'}
            $diag=Window 'ADS Kill – Diagnosi locale'
            if(![SavedSitesSmoke]::DiagnosticContainsCaption($diag,$p.Id,'creative=card_geometry')){throw 'Missing finite card geometry refusal'}
            foreach($forbidden in @('PRIVATE_VENDOR_QUERY','https://','868490','ab123','logo,adchoices')){
                if([SavedSitesSmoke]::DiagnosticContainsCaption($diag,$p.Id,$forbidden)){throw 'Raw content in card diagnostic'}
            }
            if(![SavedSitesSmoke]::IsProcessWindow($diag,$p.Id) -or [SavedSitesSmoke]::Text($diag) -cne 'ADS Kill – Diagnosi locale' -or ![SavedSitesSmoke]::Close($diag)){throw 'Cannot close exact card diagnostic'}
            $null=Wait-Until {[SavedSitesSmoke]::Window($p.Id,'ADS Kill – Diagnosi locale') -eq [IntPtr]::Zero} 'card diagnostic dismissed'
        }
        if((Get-Content $manualStore -Raw).Trim() -cne $expected -or (Get-Item $store).Length -ne 0){throw 'Overflow refusal changed memory'}
    }

    Open-Page '/manga/overflowreader/chapter-996/'
    Feedback 'Creatività ricordata e nascosta; ripristino automatico se cambia la struttura.'
    Proof 'COSMETIC_proof_996_HIDDEN'
    if(!$p.CloseMainWindow() -or !$p.WaitForExit(10000)){throw 'Overflow cold launch prep failed'}
    $p=$null
    Launch-Browser
    Open-Page '/manga/overflowreader/chapter-996/'
    Feedback 'Creatività ricordata e nascosta; ripristino automatico se cambia la struttura.'
    Proof 'COSMETIC_proof_996_HIDDEN' 2
    $visibleBefore=Proof-Count 'COSMETIC_proof_996_VISIBLE'
    Invoke-Ui $browser 'Ripristina'
    Feedback 'Ripristino completato; memoria rimossa.'
    Proof 'COSMETIC_proof_996_VISIBLE' ($visibleBefore+1)
    if((Get-Item $manualStore).Length -ne 0 -or (Get-Item $store).Length -ne 0){throw 'Overflow memory not forgotten'}
    Mark 'COSMETIC_NATIVE_CREATIVE_RETAINED_SHELL_BOUNDARY_UNDO'
    # Existing real no-loader refusal: diagnostics must still describe the
    # independently present shadow fixture; no state or learned rule changes.
    Open-Page '/manga/overflowreader/chapter-1001/'
    Proof 'COSMETIC_proof_1001_VISIBLE'
    Invoke-Ui $browser 'ADS Kill'
    $prompt=Window 'ADS Kill – Selezione manuale'
    if(![SavedSitesSmoke]::Choose($prompt,7)){throw 'Missing loader diagnostic path failed'}
    $prompt=Window 'ADS Kill – Diagnosi facoltativa'
    if(![SavedSitesSmoke]::DefaultsNo($prompt) -or ![SavedSitesSmoke]::Choose($prompt,6)){throw 'Missing loader diagnostic opt-in failed'}
    $diag=Window 'ADS Kill – Diagnosi locale'
    foreach($required in @('loader=none','reject=loader','creative=shadow_topology','light=close_marker_init; close=exact; bootstrap=exact; local_loader=absent','root=known_metadata; card=known_type_w; context=known_endpoint','anchors=idealmedia_endpoint; header=adchoices_marker; card_visibility=bounded')){
       if(![SavedSitesSmoke]::DiagnosticContainsCaption($diag,$p.Id,$required)){throw ('Missing finite no-loader category: '+$required)}
    }
    foreach($forbidden in @('PRIVATE_VENDOR_QUERY','https://','868490','ab123','logo,adchoices','clck.idealmedia.io','/ghits/','PRIVATE_TEST')){
       if([SavedSitesSmoke]::DiagnosticContainsCaption($diag,$p.Id,$forbidden)){throw 'Raw content in missing loader diagnostic'}
    }
    if(![SavedSitesSmoke]::IsProcessWindow($diag,$p.Id) -or [SavedSitesSmoke]::Text($diag) -cne 'ADS Kill – Diagnosi locale' -or ![SavedSitesSmoke]::Close($diag)){throw 'Cannot close exact missing loader diagnostic'}
    $null=Wait-Until {[SavedSitesSmoke]::Window($p.Id,'ADS Kill – Diagnosi locale') -eq [IntPtr]::Zero} 'missing loader diagnostic dismissed'
    if((Proof-Count 'COSMETIC_proof_1001_HIDDEN') -ne 0 -or (Proof-Count 'COSMETIC_proof_1001_INVALID') -ne 0 -or (Get-Item $manualStore).Length -ne 0 -or (Get-Item $store).Length -ne 0){throw 'Missing loader diagnosis modified state'}
    $ad=Pick-Point 'Synthetic creative advertisement'
    Pick-Manual $ad
    $prompt=Window 'ADS Kill – Diagnosi facoltativa'
    if(![SavedSitesSmoke]::DefaultsNo($prompt) -or ![SavedSitesSmoke]::Choose($prompt,7)){throw 'Missing loader manual pick not refused'}
    $null=Wait-Until {[SavedSitesSmoke]::Window($p.Id,'ADS Kill – Diagnosi facoltativa') -eq [IntPtr]::Zero} 'missing loader manual refusal closed'
    Feedback 'Selezione non idonea: nessun riquadro nascosto.'
    if((Proof-Count 'COSMETIC_proof_1001_HIDDEN') -ne 0 -or (Proof-Count 'COSMETIC_proof_1001_INVALID') -ne 0 -or (Get-Item $manualStore).Length -ne 0 -or (Get-Item $store).Length -ne 0){throw 'Missing loader pick changed state'}
    Mark 'COSMETIC_NATIVE_MISSING_LOADER_INDEPENDENT_DIAGNOSTIC'
    exit 0
} catch {
    Mark ('FAIL line '+$_.InvocationInfo.ScriptLineNumber+': '+$_.Exception.Message)
    exit 1
} finally {
    if($p -and !$p.HasExited) {Stop-Process -Id $p.Id -Force -ErrorAction Continue}
}
