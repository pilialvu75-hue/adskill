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
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x,int y);
    [DllImport("user32.dll")] private static extern void mouse_event(uint flags,uint x,uint y,uint data,UIntPtr extra);
    [StructLayout(LayoutKind.Sequential)] private struct Point {public int X,Y;}
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Point p);
    public static bool PointerButton(IntPtr browser,IntPtr button,int x,int y) {
        if(GetForegroundWindow()!=browser||!Enabled(button)||
           WindowFromPoint(new Point {X=x,Y=y})!=button||!SetCursorPos(x,y))return false;
        mouse_event(2u,0,0,0,UIntPtr.Zero);
        mouse_event(4u,0,0,0,UIntPtr.Zero);return true;
    }
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr h);
    public static int WindowDpi(IntPtr h) { return (int)GetDpiForWindow(h); }
    public static bool HeaderSiblings(IntPtr tabs,IntPtr plus) {
        return tabs!=IntPtr.Zero&&plus!=IntPtr.Zero&&GetParent(tabs)==GetParent(plus)&&FitsParent(plus);
    }
    public static int VisiblePlusCount(IntPtr window) {
        int count=0;
        EnumChildWindows(window,delegate(IntPtr h,IntPtr _) {
            if(IsWindowVisible(h)){
                var cls=new StringBuilder(200);GetClassName(h,cls,cls.Capacity);
                if(cls.ToString().IndexOf("BUTTON",StringComparison.OrdinalIgnoreCase)>=0&&Caption(h)=="+")++count;
            }return true;
        },IntPtr.Zero);
        return count;
    }
    public static int TabCount(IntPtr tabs) {
        UIntPtr result;
        if(Number(tabs,0x1304,UIntPtr.Zero,IntPtr.Zero,2,500,out result)==IntPtr.Zero)return -1;
        return unchecked((int)result.ToUInt64());
    }
    public static bool WindowSize(IntPtr h,int width,int height) {
        Rect r;return GetWindowRect(h,out r)&&r.Right-r.Left==width&&r.Bottom-r.Top==height;
    }
    [DllImport("user32.dll")] private static extern int GetDlgCtrlID(IntPtr h);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr h,out Rect rect);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int cx,int cy,uint flags);
    [DllImport("user32.dll", EntryPoint="GetWindowLongW")] private static extern int GetWindowLong(IntPtr h,int index);
    public static IntPtr Popup(uint pid,IntPtr browser) {
        IntPtr found=IntPtr.Zero;
        EnumWindows(delegate(IntPtr h,IntPtr _) {
            uint owner;
            GetWindowThreadProcessId(h,out owner);
            if(h==browser||owner!=pid||!IsWindowVisible(h)||(GetWindowLong(h,-16)&unchecked((int)0x80000000))==0) return true;
            var cls=new StringBuilder(200);
            GetClassName(h,cls,cls.Capacity);
            if(!cls.ToString().StartsWith("WindowsForms10.Window",StringComparison.Ordinal)) return true;
            found=h; return false;
        },IntPtr.Zero);
        return found;
    }
    public static bool FitsParent(IntPtr h) {
        Rect child,parent;
        return h!=IntPtr.Zero && GetWindowRect(h,out child) && GetWindowRect(GetParent(h),out parent) &&
            child.Left>=parent.Left && child.Right<=parent.Right && child.Top>=parent.Top && child.Bottom<=parent.Bottom;
    }
    public static bool Resize(IntPtr h,int width,int height) { return SetWindowPos(h,IntPtr.Zero,0,0,width,height,0x0016); }
    public static bool AddressLayout(IntPtr edit,IntPtr clear,IntPtr star,IntPtr plus) {
        if(edit==IntPtr.Zero||clear==IntPtr.Zero||star==IntPtr.Zero||plus==IntPtr.Zero) return false;
        var field=GetParent(edit);
        var bar=GetParent(field);
        if(field!=GetParent(clear)||bar!=GetParent(star)||bar==GetParent(plus)) return false;
        Rect e,c,f,b,s,p;
        if(!GetWindowRect(edit,out e)||!GetWindowRect(clear,out c)||!GetWindowRect(field,out f)||
            !GetWindowRect(bar,out b)||!GetWindowRect(star,out s)||!GetWindowRect(plus,out p)) return false;
        return e.Left>=f.Left && c.Right<=f.Right && e.Right<=c.Left &&
            e.Right-e.Left>=75 && s.Left>=f.Right && s.Right<=b.Right && p.Bottom<=b.Top &&
            p.Right-p.Left<=50 && s.Top>=b.Top && s.Bottom<=b.Bottom && c.Top>=f.Top && c.Bottom<=f.Bottom;
    }
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left,Top,Right,Bottom; }
    [DllImport("user32.dll", EntryPoint="SendMessageTimeoutW")] private static extern IntPtr GetRect(IntPtr h,uint msg,UIntPtr w,ref Rect rect,uint flags,uint ms,out UIntPtr result);
    [DllImport("user32.dll", CharSet=CharSet.Unicode, EntryPoint="SendMessageTimeoutW")] private static extern IntPtr ItemText(IntPtr h,uint msg,UIntPtr w,StringBuilder text,uint flags,uint ms,out UIntPtr result);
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
        return FindChild(window,type,name,false);
    }
    public static IntPtr ChildStartsWith(IntPtr window, string type, string name) {
        return FindChild(window,type,name,true);
    }
    private static IntPtr FindChild(IntPtr window, string type, string name, bool prefix) {
        IntPtr found=IntPtr.Zero;
        EnumChildWindows(window,delegate(IntPtr h, IntPtr _) {
            if (!IsWindowVisible(h)) return true;
            var cls=new StringBuilder(200);
            GetClassName(h,cls,cls.Capacity);
            if (cls.ToString().IndexOf(type,StringComparison.OrdinalIgnoreCase)<0 ||
               (!String.IsNullOrEmpty(name) && (prefix ? !Caption(h).StartsWith(name,StringComparison.Ordinal) : Caption(h)!=name))) return true;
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
    public static int TabIndex(IntPtr tabs) {
        UIntPtr result;
        if (Number(tabs,0x130B,UIntPtr.Zero,IntPtr.Zero,2,500,out result)==IntPtr.Zero) return -1;
        return unchecked((int)result.ToUInt64());
    }
    public static int ComboCount(IntPtr combo) {
        UIntPtr result;
        if (Number(combo,0x146,UIntPtr.Zero,IntPtr.Zero,2,500,out result)==IntPtr.Zero) return -1;
        return unchecked((int)result.ToUInt64());
    }
    public static string ComboText(IntPtr combo, int index) {
        var b=new StringBuilder(512);
        UIntPtr result;
        if (ItemText(combo,0x148,(UIntPtr)(uint)index,b,2,500,out result)==IntPtr.Zero) return "";
        return b.ToString();
    }
    public static bool SelectCombo(IntPtr combo, int index) {
        if (index<0 || index>=ComboCount(combo)) return false;
        UIntPtr result;
        if (Number(combo,0x14E,(UIntPtr)(uint)index,IntPtr.Zero,2,500,out result)==IntPtr.Zero || result.ToUInt64()!=(ulong)index) return false;
        return Post(GetParent(combo),0x111,(IntPtr)((GetDlgCtrlID(combo)&0xffff)|(1<<16)),combo);
    }
    public static int ListCount(IntPtr list) {
        UIntPtr result;
        if (Number(list,0x018B,UIntPtr.Zero,IntPtr.Zero,2,500,out result)==IntPtr.Zero) return -1;
        return unchecked((int)result.ToUInt64());
    }
    public static int ListIndex(IntPtr list) {
        UIntPtr result;
        if (Number(list,0x0188,UIntPtr.Zero,IntPtr.Zero,2,500,out result)==IntPtr.Zero) return -2;
        return unchecked((int)result.ToUInt64());
    }
    public static string ListText(IntPtr list, int index) {
        if (index<0 || index>=ListCount(list)) return "";
        UIntPtr result;
        if (Number(list,0x018A,(UIntPtr)(uint)index,IntPtr.Zero,2,500,out result)==IntPtr.Zero || result.ToUInt64()>255) return "";
        var b=new StringBuilder(256);
        if (ItemText(list,0x0189,(UIntPtr)(uint)index,b,2,500,out result)==IntPtr.Zero || result.ToUInt64()>255) return "";
        return b.ToString();
    }
    public static bool ClickCheckedItem(IntPtr list, int index) { return ClickListItem(list,index); }
    public static bool ClickListItem(IntPtr list, int index) {
        var rect=new Rect();
        UIntPtr result;
        if (GetRect(list,0x198,(UIntPtr)(uint)index,ref rect,2,500,out result)==IntPtr.Zero || unchecked((int)result.ToUInt64())<0) return false;
        int x=rect.Left+8, y=(rect.Top+rect.Bottom)/2;
        var xy=(IntPtr)((x&0xffff)|((y&0xffff)<<16));
        return Post(list,0x201,(IntPtr)1,xy) && Post(list,0x202,IntPtr.Zero,xy);
    }
    public static int CheckState(IntPtr btn) {
        UIntPtr result;
        if (Number(btn,0xf0,UIntPtr.Zero,IntPtr.Zero,2,500,out result)==IntPtr.Zero) return -1;
        return unchecked((int)result.ToUInt64());
    }
    public static bool ToggleCheck(IntPtr btn) { return Post(btn,0xf5,IntPtr.Zero,IntPtr.Zero); }
    public static bool SelectOnlyItem(IntPtr list) {
        UIntPtr n;
        if (Number(list,0x018B,UIntPtr.Zero,IntPtr.Zero,2,500,out n)==IntPtr.Zero || n.ToUInt64()!=1) return false;
        return Number(list,0x0186,UIntPtr.Zero,IntPtr.Zero,2,500,out n)!=IntPtr.Zero && n.ToUInt64()==0;
    }
}
'@
Add-Type -TypeDefinition $native
    Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes,System.Windows.Forms
    function Named-Control([IntPtr]$parent,[string]$name) {
        return Wait-Until {
            $root = [System.Windows.Automation.AutomationElement]::FromHandle($parent)
            $cond = [System.Windows.Automation.PropertyCondition]::new(
                [System.Windows.Automation.AutomationElement]::NameProperty,$name)
            $found = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$cond)
            if ($found -and $found.Current.NativeWindowHandle) { [IntPtr]$found.Current.NativeWindowHandle }
        } $name
    }
    function Toggle-Pattern([IntPtr]$handle) {
        $element=[System.Windows.Automation.AutomationElement]::FromHandle($handle)
        return [System.Windows.Automation.TogglePattern]$element.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern)
    }
    function Is-Checked([IntPtr]$handle) {
        return (Toggle-Pattern $handle).Current.ToggleState -eq [System.Windows.Automation.ToggleState]::On
    }
    function Pick-Combo([IntPtr]$parent,[string]$name,[int]$index) {
        $combo = Named-Control $parent $name
        if (![SavedSitesSmoke]::SelectCombo($combo,$index)) { throw "Cannot select $name" }
        Start-Sleep -Milliseconds 200
        return $combo
    }
    function Pick-List([IntPtr]$parent,[string]$name,[int]$index) {
        $list=Named-Control $parent $name
        if ($index -lt 0 -or $index -ge [SavedSitesSmoke]::ListCount($list) -or
            ![SavedSitesSmoke]::ClickListItem($list,$index)) { throw "Cannot select $name" }
        $null=Wait-Until { [SavedSitesSmoke]::ListIndex($list) -eq $index } ("selected "+$name)
        return $list
    }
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
        $main = Window ('Ads Kill — Windows ' + $versionLabel)
        if ([SavedSitesSmoke]::Text($main) -cne ('Ads Kill — Windows ' + $versionLabel)) { throw 'Incorrect installed version in window title' }
        $null = Wait-Until { [SavedSitesSmoke]::Child($main,'STATIC',('Filtro HOSTS (30 domini) • Windows 11 x64 • ' + $versionLabel)) } 'actual assembly version in settings label'
        Mark 'SETTINGS_VERSION_MATCHES_PACKAGED_BINARY'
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
    $productVersion = (Get-Item -LiteralPath $exe).VersionInfo.ProductVersion -replace '\+.*$', ''
    if ($productVersion -cmatch '^(\d+\.\d+\.\d+)(?:-beta([1-9]\d*))?$') {
        $versionLabel = if ($Matches[2]) { $Matches[1] + ' beta ' + $Matches[2] } else { $Matches[1] }
    } else { throw 'Unexpected packaged binary version' }
    $themeFile = Join-Path $data "appearance-v1.txt"
    $first = 'https://example.net/read/1'
    $p = Start-Process -FilePath $exe -PassThru
    # Full native Nexus interaction, with blank synthetic tabs only.
    $browser = Window 'ADS Kill — Navigazione HTTPS'
    # Exercise the actual compact toolbar at the supported minimum width.
    if (![SavedSitesSmoke]::Resize($browser,560,420)) { throw 'Cannot resize test browser' }
    $edit = Wait-Until { [SavedSitesSmoke]::Child($browser,'EDIT','') } 'native address field'
    $clear = Named-Control $browser 'Cancella indirizzo'
    $star = Wait-Until { [SavedSitesSmoke]::Child($browser,'BUTTON','☆') } 'visible empty favorite'
    $plus = Wait-Until { [SavedSitesSmoke]::Child($browser,'BUTTON','+') } 'compact new tab'
    $plusNode=[System.Windows.Automation.AutomationElement]::FromHandle($plus)
    if ($plusNode.Current.Name -cne 'Nuova scheda') { throw 'New tab button lost its accessible name' }
    if (!$plusNode.Current.IsKeyboardFocusable) { throw 'New tab button is not keyboard focusable' }
    if ([SavedSitesSmoke]::Enabled($star)) { throw 'Empty home must not be a favorite candidate' }
    if ([SavedSitesSmoke]::Child($browser,'BUTTON','Nuova scheda') -ne [IntPtr]::Zero) { throw 'Old textual new tab button remains' }
    $null=Wait-Until { [SavedSitesSmoke]::AddressLayout($edit,$clear,$star,$plus) } 'compact address chrome remains in bounds'
    if (![SavedSitesSmoke]::SetText($edit,'https://example.net/read/1')) { throw 'Cannot enter synthetic address' }
    if ([SavedSitesSmoke]::Enabled($star)) { throw 'Typed but unvisited URL became favorite eligible' }
    # The tab X and address X intentionally share the familiar glyph. A caption
    # lookup could close the tab and then mistake its disposed edit for empty.
    $stripBeforeClear=Wait-Until {[SavedSitesSmoke]::Child($browser,'SysTabControl32','')} 'native strip before address clear'
    $tabsBeforeClear=[SavedSitesSmoke]::TabCount($stripBeforeClear)
    $legacyClear=[SavedSitesSmoke]::Child($browser,'BUTTON','×')
    if($legacyClear -ne [IntPtr]::Zero){
        $legacyName=[Windows.Automation.AutomationElement]::FromHandle($legacyClear).Current.Name
        Mark ('NATIVE_ADDRESS_X_OLD_CAPTION_TARGET '+$legacyName+' sameAddress='+($legacyClear -eq $clear))
    }
    if(![SavedSitesSmoke]::Enabled($clear) -or ![SavedSitesSmoke]::Click($clear)){throw 'Exact accessible address clear dispatch failed'}
    $null=Wait-Until {
        [SavedSitesSmoke]::Child($browser,'EDIT','') -eq $edit -and
        [SavedSitesSmoke]::TabCount($stripBeforeClear) -eq $tabsBeforeClear -and
        [SavedSitesSmoke]::Text($edit) -ceq '' -and ![SavedSitesSmoke]::Enabled($star)
    } 'in-field clear empties same native draft without closing tab or favoriting it'
    Mark 'NATIVE_ADDRESS_X_EXACT_SAME_TAB'
    Mark 'NATIVE_COMPACT_ADDRESS_CHROME'
    function Open-Appearance {
        $menu = Wait-Until { [SavedSitesSmoke]::Child($browser,'BUTTON','⋮') } 'compact main menu'
        $menuNode=[System.Windows.Automation.AutomationElement]::FromHandle($menu)
        if ($menuNode.Current.Name -cne 'Menu principale' -or !$menuNode.Current.IsKeyboardFocusable -or
            ![SavedSitesSmoke]::FitsParent($menu)) { throw 'Main menu must be reachable and accessible' }
        # A posted parent BN_CLICKED did not enter the real menu focus loop
        # in the synthetic session. Focus the actual keyboard-accessible
        # button and press Space, then anchor UIA on its visible popup HWND.
        $null=Wait-Until {
            try {
                $menuNode.SetFocus()
                $focused=[System.Windows.Automation.AutomationElement]::FocusedElement
                $focused -and [IntPtr]$focused.Current.NativeWindowHandle -eq $menu
            } catch [System.Windows.Automation.ElementNotAvailableException] { $false }
        } 'keyboard focus on main menu'
        [System.Windows.Forms.SendKeys]::SendWait(' ')
        $popup=Wait-Until { [SavedSitesSmoke]::Popup($p.Id,$browser) } 'real native menu popup'
        $nameCond=[System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::NameProperty,'Aspetto')
        $popupNode=[System.Windows.Automation.AutomationElement]::FromHandle($popup)
        $item=$popupNode.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$nameCond)
        $names=@($popupNode.FindAll([System.Windows.Automation.TreeScope]::Descendants,
            [System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_.Current.Name })
        Mark ('APPEARANCE_POPUP_UIA ' + ($names -join '|'))
        [System.Windows.Forms.SendKeys]::SendWait('{HOME}')
        $null=Wait-Until {
            $focused=[System.Windows.Automation.AutomationElement]::FocusedElement
            ($focused -and $focused.Current.ProcessId -eq $p.Id -and $focused.Current.Name -ceq 'Aspetto') -or
                ($item -and $item.Current.Name -ceq 'Aspetto' -and $item.Current.HasKeyboardFocus)
        } 'actual accessible Aspetto menu focus'
        Mark 'APPEARANCE_MENU_FOCUS Aspetto'
        # Enter must invoke the real first menu item and present its dialog.
        [System.Windows.Forms.SendKeys]::SendWait('{ENTER}')
        return Window 'Aspetto'
    }
    function Theme-Radio([IntPtr]$dialog,[string]$name) {
        $radio=Wait-Until { [SavedSitesSmoke]::Child($dialog,'BUTTON',$name) } ('theme ' + $name)
        $node=[System.Windows.Automation.AutomationElement]::FromHandle($radio)
        if ($node.Current.ControlType -ne [System.Windows.Automation.ControlType]::RadioButton) {
            throw ('Appearance choice is not an accessible radio button: ' + $name)
        }
        # .NET 10 RadioButtonAccessibleObject.SelectionItem maps IsSelected
        # directly to the managed Checked property; BM_GETCHECK is not this.
        return [System.Windows.Automation.SelectionItemPattern]$node.GetCurrentPattern(
            [System.Windows.Automation.SelectionItemPattern]::Pattern)
    }
    function Expect-Theme([IntPtr]$dialog,[string]$name) {
        $radio=Theme-Radio $dialog $name
        $others=@('Sistema','Chiaro','Scuro') | Where-Object { $_ -cne $name } |
            ForEach-Object { Theme-Radio $dialog $_ }
        $null=Wait-Until {
            $radio.Current.IsSelected -and @($others | Where-Object { $_.Current.IsSelected }).Count -eq 0
        } ('exact mutually exclusive selected theme ' + $name)
    }
    function Save-Theme([IntPtr]$dialog,[string]$name,[string]$value) {
        $radio=Theme-Radio $dialog $name
        $radio.Select()
        Expect-Theme $dialog $name
        Invoke-Ui $dialog 'Salva tema'
        $null=Wait-Until {
            (Test-Path -LiteralPath $themeFile) -and (Get-Content -LiteralPath $themeFile -Raw) -ceq $value
        } ('persisted theme ' + $name)
    }
    $appearance=Open-Appearance
    Expect-Theme $appearance 'Sistema'
    $null=Wait-Until { [SavedSitesSmoke]::Child($appearance,'STATIC','Preferenza applicata all''avvio: Sistema') } 'native default system preference'
    Save-Theme $appearance 'Chiaro' 'light'
    Save-Theme $appearance 'Scuro' 'dark'
    $null=Wait-Until { [SavedSitesSmoke]::Child($appearance,'STATIC','Tema salvato. Riapri ADS Kill per applicare la scelta.') } 'no forced restart notice'
    Invoke-Ui $appearance 'Chiudi'
    $null=Wait-Until { [SavedSitesSmoke]::Window($p.Id,'Aspetto') -eq [IntPtr]::Zero } 'appearance closed; process remains'
    Mark 'APPEARANCE_MENU_DEFAULT_AND_PERSISTED_CHOICES'
    if (![SavedSitesSmoke]::Resize($browser,1050,750)) { throw 'Cannot restore test browser' }
    Invoke-Ui $browser '+'
    $tabsNative = Wait-Until { [SavedSitesSmoke]::Child($browser,'SysTabControl32','') } 'native browser tab control'
    $null = Wait-Until { [SavedSitesSmoke]::TabIndex($tabsNative) -eq 1 } 'second blank native tab'
    Invoke-Ui $browser 'Nexus'
    $nexus = Window 'AIVEXUS Nexus'
    $null = Wait-Until { [SavedSitesSmoke]::Child($nexus,'STATIC','Chat locale · account non collegati. Le etichette sono scelte da te, non identità verificate.') } 'unverified identity notice'
    # Verify the explicit provisional button exists; do not activate an external browser in closed QA.
    $null = Named-Control $nexus 'Apri Gemini nel browser di sistema'
    $groupList = Named-Control $nexus 'Schede del gruppo'
    foreach ($index in @(0,1)) {
        if (![SavedSitesSmoke]::ClickCheckedItem($groupList,$index)) { throw 'Synthetic group checkbox click failed' }
        Start-Sleep -Milliseconds 250
    }
    Invoke-Ui $nexus 'Applica gruppo'
    $member = Named-Control $nexus 'Scheda partecipante'
    $null = Wait-Until { [SavedSitesSmoke]::ListCount($member) -eq 2 } 'two selected opaque tab serials'
    if ([SavedSitesSmoke]::ListIndex($member) -ne -1) { throw 'Participant selection must default empty' }
    if ([SavedSitesSmoke]::ListText($member,0) -cne 'Scheda 1' -or
        [SavedSitesSmoke]::ListText($member,1) -cne 'Scheda 2') { throw ('Unexpected tab identities: '+[SavedSitesSmoke]::ListText($member,0)+' | '+[SavedSitesSmoke]::ListText($member,1)) }
    Mark 'NATIVE_NEXUS_TWO_OPAQUE_TABS'
    $null = Pick-List $nexus 'Scheda partecipante' 0
    $null = Pick-Combo $nexus 'Etichetta locale' 1
    Invoke-Ui $nexus 'Salva etichetta'
    $null = Wait-Until { [SavedSitesSmoke]::ListText($member,0) -ceq 'Scheda 1 · Dudù' } 'user-assigned alias label'
    Mark 'NATIVE_NEXUS_LOCAL_ALIAS'
    # Windows parity: a separate local ChatGPT preset, then a custom name
    # on the explicit forwarding recipient. No account or page is read.
    $null = Pick-List $nexus 'Scheda partecipante' 1
    $null = Pick-Combo $nexus 'Etichetta locale' 2
    Invoke-Ui $nexus 'Salva etichetta'
    $null = Wait-Until { [SavedSitesSmoke]::ListText($member,1) -ceq 'Scheda 2 · ChatGPT' } 'distinct local ChatGPT preset'
    Mark 'NATIVE_NEXUS_CHATGPT_DISTINCT'
    $null = Pick-List $nexus 'Scheda partecipante' 0
    $localName = Named-Control $nexus 'Etichetta personalizzata'
    if (![SavedSitesSmoke]::SetText($localName,'Revisore locale')) { throw 'Synthetic local label could not be entered' }
    Invoke-Ui $nexus 'Salva nome personalizzato'
    $null = Wait-Until { [SavedSitesSmoke]::ListText($member,0) -ceq 'Scheda 1 · Revisore locale' } 'custom local name on exact recipient'
    Mark 'NATIVE_NEXUS_CUSTOM_RECIPIENT'
    $null = Pick-List $nexus 'Scheda partecipante' 0
    $repo = Named-Control $nexus 'Repository esatto'
    if (![SavedSitesSmoke]::SetText($repo,'owner/repo')) { throw 'Synthetic repository could not be entered' }
    Invoke-Ui $nexus 'Leggi intenti locali'
    $audit = Wait-Until {
        $candidate=[SavedSitesSmoke]::Child($nexus,'BUTTON','Lettura / audit')
        if ([SavedSitesSmoke]::Enabled($candidate)) { $candidate }
    } 'local intent checkbox'
    (Toggle-Pattern $audit).Toggle()
    $null = Wait-Until { Is-Checked $audit } 'checked local intent'
    Invoke-Ui $nexus 'Salva intenti in memoria'
    $null = Wait-Until { [SavedSitesSmoke]::Child($nexus,'STATIC','Intenzioni salvate solo in memoria.') } 'saved local intent notice'
    Invoke-Ui $nexus 'Leggi intenti locali'
    $null = Wait-Until { [SavedSitesSmoke]::Child($nexus,'STATIC','Solo intenzioni locali; nessun grant GitHub.') } 'read local intent notice'
    if (!(Is-Checked $audit)) { throw 'Saved local intention not restored' }
    Invoke-Ui $nexus 'Revoca tutto'
    $null = Wait-Until { !(Is-Checked $audit) } 'local intent revoked'
    Mark 'NATIVE_NEXUS_INTENT_REVOKED'
    $ownerMessage = 'Synthetic Nexus owner message only. ' + ('whole text verification ' * 6) + 'END FULL MESSAGE'
    $input = Named-Control $nexus 'Contenuto inserito da te'
    if (![SavedSitesSmoke]::SetText($input,$ownerMessage)) { throw 'Synthetic owner text could not be entered' }
    Invoke-Ui $nexus 'Aggiungi alla chat'
    $timeline = Named-Control $nexus 'Conversazione locale'
    $null = Wait-Until { [SavedSitesSmoke]::SelectOnlyItem($timeline) } 'owner message in native timeline'
    $sentinel = 'Nexus synthetic clipboard sentinel'
    [System.Windows.Forms.Clipboard]::SetText($sentinel)
    Invoke-Ui $nexus 'Leggi messaggio'
    $detail = Window 'Messaggio locale'
    $null = Wait-Until { [SavedSitesSmoke]::Child($detail,'STATIC',$ownerMessage) } 'complete text beyond timeline excerpt'
    $null = Wait-Until { [SavedSitesSmoke]::Child($detail,'STATIC','Tu') } 'owner provenance in detail'
    Invoke-Ui $detail 'Chiudi'
    $null = Wait-Until { [SavedSitesSmoke]::Window($p.Id,'Messaggio locale') -eq [IntPtr]::Zero } 'reading closed'
    if ([System.Windows.Forms.Clipboard]::GetText() -cne $sentinel -or [SavedSitesSmoke]::TabIndex($tabsNative) -ne 1) {
        throw 'Read-only message unexpectedly affected clipboard or browser selection'
    }
    Mark 'NATIVE_NEXUS_FULL_READ_NO_ACTION'
    $null = Pick-Combo $nexus 'Destinatario manuale' 0
    Invoke-Ui $nexus 'Inoltra con anteprima'
    $preview = Window 'Anteprima → Scheda 1 · Revisore locale'
    $null = Wait-Until { [SavedSitesSmoke]::Child($preview,'EDIT',$ownerMessage) } 'exact preview text'
    Invoke-Ui $preview 'Annulla'
    $null = Wait-Until { [SavedSitesSmoke]::Window($p.Id,'Anteprima →') -eq [IntPtr]::Zero } 'preview canceled'
    if ([System.Windows.Forms.Clipboard]::GetText() -cne $sentinel -or [SavedSitesSmoke]::TabIndex($tabsNative) -ne 1) {
        throw 'Canceled preview changed clipboard or browser selection'
    }
    Mark 'NATIVE_NEXUS_CANCEL_NO_ACTION'
    Invoke-Ui $nexus 'Inoltra con anteprima'
    $preview = Window 'Anteprima → Scheda 1 · Revisore locale'
    $null = Wait-Until { [SavedSitesSmoke]::Child($preview,'EDIT',$ownerMessage) } 'exact repeated preview'
    Invoke-Ui $preview 'Copia e apri scheda'
    $null = Wait-Until { [SavedSitesSmoke]::Window($p.Id,'AIVEXUS Nexus') -eq [IntPtr]::Zero -and [SavedSitesSmoke]::TabIndex($tabsNative) -eq 0 } 'explicit existing recipient selected'
    if ([System.Windows.Forms.Clipboard]::GetText() -cne $ownerMessage) { throw 'Explicit copy did not match preview' }
    [System.Windows.Forms.Clipboard]::Clear()
    Mark 'NATIVE_NEXUS_COPY_SELECTED_EXISTING_TAB'
    Mark 'NATIVE_NEXUS_ENTRY_NO_ACCOUNT_LINK'
    # Actual packaged modeless discussion entry using the existing synthetic
    # standard account and ordinary blank tabs. No provider/auth/network calls.
    function Confirm-DiscussionYes {
        $confirm=Window 'AIVEXUS Nexus'
        $yes=Wait-Until {
            $candidate=[SavedSitesSmoke]::Child($confirm,'BUTTON','&Yes')
            if ($candidate -eq [IntPtr]::Zero) { $candidate=[SavedSitesSmoke]::Child($confirm,'BUTTON','Yes') }
            if ([SavedSitesSmoke]::Enabled($candidate)) { $candidate }
        } 'explicit owner confirmation on synthetic discussion'
        if (![SavedSitesSmoke]::Click($yes)) { throw 'Synthetic confirmation failed' }
        $null=Wait-Until { [SavedSitesSmoke]::Window($p.Id,'AIVEXUS Nexus') -eq [IntPtr]::Zero } 'confirmation closed'
    }
    Invoke-Ui $browser 'Nexus'
    $nexus=Window 'AIVEXUS Nexus'
    Invoke-Ui $nexus 'Discussione di gruppo · domanda unica'
    $choose=Window 'Scegli revisori per la discussione'
    $reviewers=Named-Control $choose 'Revisori scelti per la discussione'
    foreach ($index in @(0,1)) {
        if (![SavedSitesSmoke]::ClickCheckedItem($reviewers,$index)) { throw 'Synthetic reviewer selection failed' }
        Start-Sleep -Milliseconds 250
    }
    Invoke-Ui $choose 'Conferma revisori'
    $discussion=Window 'Nexus · discussione di gruppo'
    $null=Wait-Until {
        [SavedSitesSmoke]::Window($p.Id,'AIVEXUS Nexus') -eq [IntPtr]::Zero -and
        [SavedSitesSmoke]::Enabled($browser)
    } 'modeless discussion with enabled ordinary browser'
    $common='Chi e nato prima, l uovo o la gallina?'
    $question=Named-Control $discussion 'Domanda unica del gruppo'
    if (![SavedSitesSmoke]::SetText($question,$common)) { throw 'Synthetic discussion question could not be entered' }
    $null=Pick-Combo $discussion 'Revisore per la sintesi' 1
    Invoke-Ui $discussion 'Avvia discussione'
    Confirm-DiscussionYes
    Invoke-Ui $discussion 'Prepara prossimo turno'
    $discussionPreview=Named-Control $discussion 'Anteprima esatta del turno'
    $null=Wait-Until {
        $text=[SavedSitesSmoke]::Text($discussionPreview)
        $text.StartsWith('AIVEXUS-NEXUS DISCUSSION v1') -and $text.Contains('gallina')
    } 'common ordinary-question preview'
    Mark 'DISCUSSION_GENERAL_QUESTION_PREVIEW'
    Invoke-Ui $browser '+'
    $null=Wait-Until { [SavedSitesSmoke]::TabIndex($tabsNative) -eq 2 } 'new ordinary tab with discussion open'
    Invoke-Ui $browser 'Nexus'
    $null=Wait-Until { [SavedSitesSmoke]::Window($p.Id,'Nexus · discussione di gruppo') -eq $discussion } 'same discussion reactivated'
    if (-not ([SavedSitesSmoke]::Text($discussionPreview)).Contains('gallina')) { throw 'Modeless case lost exact question preview' }
    Mark 'DISCUSSION_MODELESS_SAME_CASE'
    Invoke-Ui $discussion 'Conferma copia e apri scheda'
    Confirm-DiscussionYes
    $null=Wait-Until { [SavedSitesSmoke]::TabIndex($tabsNative) -eq 0 } 'exact first reviewer tab'
    if (-not ([System.Windows.Forms.Clipboard]::GetText()).StartsWith('AIVEXUS-NEXUS DISCUSSION v1')) { throw 'Synthetic local clipboard receipt absent' }
    # Declare a synthetic transfer, never actually paste/send to an external site.
    Invoke-Ui $discussion 'Dichiaro lotto trasferito'
    Confirm-DiscussionYes
    $response=Named-Control $discussion 'Incolla risposta attribuita (max 1536 byte UTF-8)'
    if (![SavedSitesSmoke]::SetText($response,'Synthetic owner-attributed first reviewer answer')) { throw 'Synthetic response entry failed' }
    Invoke-Ui $discussion 'Importa risposta attribuita'
    Confirm-DiscussionYes
    $history=Named-Control $discussion 'Cronologia attribuita e sintesi (non verificata)'
    $null=Wait-Until { [SavedSitesSmoke]::Text($history).Contains('Synthetic owner-attributed first reviewer answer') } 'first attributed reply recorded'
    Mark 'DISCUSSION_LOCAL_COPY_ATTRIBUTED_REPLY'
    Invoke-Ui $discussion 'Prepara prossimo turno'
    $null=Wait-Until { ([SavedSitesSmoke]::Text($discussionPreview)).Contains('Turn 2/5') } 'second independent turn'
    # Close the exact native reviewer while the modeless case is live. A
    # new tab cannot inherit the recipient slot or stale preview.
    Invoke-Ui $browser 'Chiudi scheda'
    $null=Wait-Until {
        [SavedSitesSmoke]::ChildStartsWith($discussion,'STATIC','Partecipante, origine, intenzione o contesto cambiato.') -ne [IntPtr]::Zero -and
        [SavedSitesSmoke]::Text($discussionPreview) -ceq '' -and [SavedSitesSmoke]::Text($history) -ceq ''
    } 'live recipient revocation clears discussion'
    Mark 'DISCUSSION_LIVE_RECIPIENT_REVOKED'
    Invoke-Ui $discussion 'Chiudi'
    $null=Wait-Until { [SavedSitesSmoke]::Window($p.Id,'Nexus · discussione di gruppo') -eq [IntPtr]::Zero } 'revoked discussion closed'
    [System.Windows.Forms.Clipboard]::Clear()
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
    function HeaderClose([int]$index,[bool]$focus=$false) {
        $element=$null
        $null=Wait-Until {
            try {
                $root=[Windows.Automation.AutomationElement]::FromHandle($browser)
                $condition=[Windows.Automation.PropertyCondition]::new(
                    [Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::Button)
                $matches=@($root.FindAll([Windows.Automation.TreeScope]::Descendants,$condition) | Where-Object{
                    !$_.Current.IsOffscreen -and $_.Current.Name.StartsWith(('Chiudi scheda '+$index+': '),[StringComparison]::Ordinal)
                })
                if($matches.Count -ne 1){return $false}
                $script:closeNode=$matches[0]
                return $true
            } catch [Windows.Automation.ElementNotAvailableException]{return $false}
        } ('exact visible native X for tab '+$index)
        $element=$script:closeNode
        $handle=[IntPtr]$element.Current.NativeWindowHandle
        if($handle -eq [IntPtr]::Zero -or ![SavedSitesSmoke]::Enabled($handle)){throw 'Close X is not an enabled native control'}
        if($focus){
            $null=Wait-Until {
                try{
                    $element.SetFocus()
                    $focused=[Windows.Automation.AutomationElement]::FocusedElement
                    return $focused -and [IntPtr]$focused.Current.NativeWindowHandle -eq $handle
                }catch [Windows.Automation.ElementNotAvailableException]{return $false}
            } 'X actual native focus'
        }
        return $handle
    }
    function Expect-CloseButtons([int]$count) {
        $dpi=[SavedSitesSmoke]::WindowDpi($strip)
        if($dpi -lt 96){throw 'Native strip DPI not measured'}
        $null=Wait-Until {
            try{
                $tabNode=[Windows.Automation.AutomationElement]::FromHandle($strip)
                $tabCond=[Windows.Automation.PropertyCondition]::new(
                    [Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::TabItem)
                $tabItems=@($tabNode.FindAll([Windows.Automation.TreeScope]::Children,$tabCond) | Sort-Object {$_.Current.BoundingRectangle.Left})
                $root=[Windows.Automation.AutomationElement]::FromHandle($browser)
                $buttonCond=[Windows.Automation.PropertyCondition]::new(
                    [Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::Button)
                $buttons=@($root.FindAll([Windows.Automation.TreeScope]::Descendants,$buttonCond) | Where-Object{
                    !$_.Current.IsOffscreen -and $_.Current.Name -match '^Chiudi scheda [1-8]: '
                })
                if($tabItems.Count -ne $count -or $buttons.Count -ne $count){return $false}
                $plusBounds=[Windows.Automation.AutomationElement]::FromHandle($plus).Current.BoundingRectangle
                $editHandle=[SavedSitesSmoke]::Child($browser,'EDIT','')
                if($editHandle -eq [IntPtr]::Zero){return $false}
                $editBounds=[Windows.Automation.AutomationElement]::FromHandle($editHandle).Current.BoundingRectangle
                $maxRightGap=[Math]::Ceiling(9*$dpi/96)
                for($i=0;$i -lt $count;$i++){
                    $item=$tabItems[$i]
                    $expected='Chiudi scheda '+($i+1)+': '+$item.Current.Name
                    $matching=@($buttons|Where-Object{$_.Current.Name -ceq $expected})
                    if($matching.Count -ne 1){return $false}
                    $button=$matching[0];$rect=$button.Current.BoundingRectangle
                    $tab=$item.Current.BoundingRectangle
                    $handle=[IntPtr]$button.Current.NativeWindowHandle
                    if($rect.IsEmpty -or $handle -eq [IntPtr]::Zero -or
                        ![SavedSitesSmoke]::HeaderSiblings($strip,$handle) -or
                        !$button.Current.IsEnabled -or !$button.Current.IsKeyboardFocusable -or
                        [SavedSitesSmoke]::Text($handle) -cne '×' -or
                        $rect.Left -lt $tab.Left -or $rect.Right -gt $tab.Right -or
                        $rect.Top -lt $tab.Top -or $rect.Bottom -gt $tab.Bottom -or
                        $tab.Right-$rect.Right -gt $maxRightGap -or
                        $rect.Right -gt $plusBounds.Left -or $rect.Bottom -gt $editBounds.Top){
                        return $false
                    }
                }
                return $true
            }catch [Windows.Automation.ElementNotAvailableException]{return $false}
        } ('native per-tab X count/geometry for '+$count+' tabs')
        Mark ('NATIVE_TAB_CLOSE_GEOMETRY tabs='+$count+' dpi='+$dpi)
    }
    function Pointer-Close([int]$index) {
        $handle=HeaderClose $index $true
        $bounds=[Windows.Automation.AutomationElement]::FromHandle($handle).Current.BoundingRectangle
        if(![SavedSitesSmoke]::PointerButton($browser,$handle,[int]($bounds.X+$bounds.Width/2),[int]($bounds.Y+$bounds.Height/2))){
            throw 'Physical X did not hit intended native button'
        }
    }
    Mark 'PACKAGED_SAVE_CONFIRMED'
    Stop-Process -Id $p.Id
    if (!$p.WaitForExit(6000)) { throw 'Candidate did not stop' }
    $p = Start-Process -FilePath $exe -PassThru
    $browser = Window 'ADS Kill — Navigazione HTTPS'
    $appearance=Open-Appearance
    Expect-Theme $appearance 'Scuro'
    $null=Wait-Until { [SavedSitesSmoke]::Child($appearance,'STATIC','Preferenza applicata all''avvio: Scuro') } 'dark choice restored at startup'
    $null=Wait-Until { [SavedSitesSmoke]::Child($appearance,'STATIC','Tema nativo all''avvio: Scuro') } 'native dark mode active'
    Save-Theme $appearance 'Sistema' 'system'
    Invoke-Ui $appearance 'Chiudi'
    $null=Wait-Until { [SavedSitesSmoke]::Window($p.Id,'Aspetto') -eq [IntPtr]::Zero } 'appearance return to dark browser'
    Mark 'APPEARANCE_NATIVE_DARK_RELAUNCH_AND_SYSTEM_RESTORE'
    $strip=Wait-Until {[SavedSitesSmoke]::Child($browser,'SysTabControl32','')} 'dark native tab strip'
    $plus=Wait-Until {[SavedSitesSmoke]::Child($browser,'BUTTON','+')} 'dark native plus'
    Expect-CloseButtons 1
    Invoke-Ui $browser '+'
    $null=Wait-Until {[SavedSitesSmoke]::TabCount($strip) -eq 2 -and [SavedSitesSmoke]::TabIndex($strip) -eq 1} 'dark second tab'
    $null=Wait-Until {[SavedSitesSmoke]::Enabled([SavedSitesSmoke]::Child($browser,'BUTTON','Apri'))} 'dark second tab ready'
    Expect-CloseButtons 2
    $darkEdit=[SavedSitesSmoke]::Child($browser,'EDIT','')
    Pointer-Close 1
    $null=Wait-Until {[SavedSitesSmoke]::TabCount($strip) -eq 1 -and [SavedSitesSmoke]::TabIndex($strip) -eq 0 -and
        [SavedSitesSmoke]::Child($browser,'EDIT','') -eq $darkEdit} 'dark background X preserves active tab'
    Expect-CloseButtons 1
    Mark 'NATIVE_TAB_CLOSE_DARK_RELAUNCH'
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
            [SavedSitesSmoke]::ChildStartsWith($browser,'STATIC','Navigazione non completata (') -ne [IntPtr]::Zero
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
        [SavedSitesSmoke]::ChildStartsWith($browser,'STATIC','Navigazione non completata (')
    } 'untrusted loopback TLS rejected in normal package'
    Mark 'UNTRUSTED_LOOPBACK_REJECTED'
    # Use a distinct synthetic browser process after all existing opaque-ID
    # and saved-page gates. Their original identities and flows are unchanged.
    Stop-Process -Id $p.Id
    if(!$p.WaitForExit(6000)){throw 'Baseline browser did not stop before independent tab-strip scenario'}
    $p=Start-Process -FilePath $exe -PassThru
    $browser=Window 'ADS Kill — Navigazione HTTPS'
    if(![SavedSitesSmoke]::Resize($browser,560,420)){throw 'Cannot resize independent tab-strip browser'}
    $null=Wait-Until {[SavedSitesSmoke]::Enabled([SavedSitesSmoke]::Child($browser,'BUTTON','Apri'))} 'fresh independent native browser ready'
    $plus=Wait-Until {[SavedSitesSmoke]::Child($browser,'BUTTON','+')} 'independent new-tab button'
    # Actual native UIA header items, not an assumed item-width sum. Check
    # every visible tab, one real sibling button and a positive small gap
    # after the rightmost tab. Header placement must not cover the address.
    $strip=Wait-Until {[SavedSitesSmoke]::Child($browser,'SysTabControl32','')} 'native tab strip'
    function Expect-TabStrip([int]$count,[int]$width,[int]$height) {
        $null=Wait-Until {
            try {
                if([SavedSitesSmoke]::TabCount($strip) -ne $count -or
                   ![SavedSitesSmoke]::WindowSize($browser,$width,$height) -or
                   [SavedSitesSmoke]::VisiblePlusCount($browser) -ne 1 -or
                   ![SavedSitesSmoke]::HeaderSiblings($strip,$plus)){return $false}
                $tabNode=[Windows.Automation.AutomationElement]::FromHandle($strip)
                $condition=[Windows.Automation.PropertyCondition]::new(
                    [Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::TabItem)
                $items=@($tabNode.FindAll([Windows.Automation.TreeScope]::Children,$condition))
                if($items.Count -ne $count){return $false}
                $bounds=@()
                foreach($item in $items){
                    if($item.Current.IsOffscreen -or $item.Current.BoundingRectangle.IsEmpty -or
                       [string]::IsNullOrWhiteSpace($item.Current.Name)){return $false}
                    $bounds+=,$item.Current.BoundingRectangle
                }
                $last=$bounds|Sort-Object Right -Descending|Select-Object -First 1
                $first=$bounds|Sort-Object Left|Select-Object -First 1
                $node=[Windows.Automation.AutomationElement]::FromHandle($plus)
                $button=$node.Current.BoundingRectangle
                $stripBounds=$tabNode.Current.BoundingRectangle
                $gap=$button.Left-$last.Right
                if($node.Current.Name -cne 'Nuova scheda' -or $node.Current.IsOffscreen -or $button.IsEmpty -or
                   $node.Current.IsEnabled -ne ($count -lt 8) -or
                   ($count -lt 8 -and !$node.Current.IsKeyboardFocusable) -or
                   $first.Left -lt ($stripBounds.Left-2) -or $button.Right -gt $stripBounds.Right -or
                   $gap -lt 0 -or $gap -gt [Math]::Max(8,$button.Width/2) -or
                   $button.Top -lt ($last.Top-3) -or $button.Bottom -gt ($last.Bottom+3)){return $false}
                $currentEdit=[SavedSitesSmoke]::Child($browser,'EDIT','')
                if($currentEdit -eq [IntPtr]::Zero){return $false}
                $editRect=[Windows.Automation.AutomationElement]::FromHandle($currentEdit).Current.BoundingRectangle
                if($button.Bottom -gt $editRect.Top){return $false}
                $script:stripReceipt=('NATIVE_TAB_STRIP_GEOMETRY tabs='+$count+' window='+$width+'x'+$height+
                    ' gap='+[int]$gap+' plus='+[int]$button.Width+'x'+[int]$button.Height)
                return $true
            } catch [Windows.Automation.ElementNotAvailableException]{return $false}
        } ('exact native + after '+$count+' tabs at '+$width+'x'+$height)
        Mark $script:stripReceipt
        Expect-CloseButtons $count
    }
    Expect-TabStrip 1 560 420
    if(![SavedSitesSmoke]::Resize($browser,827,594)){throw 'Cannot resize to current ASUS-like window'}
    Expect-TabStrip 1 827 594
    $plusNode=[Windows.Automation.AutomationElement]::FromHandle($plus)
    $null=Wait-Until {
        try {$plusNode.SetFocus();$focused=[Windows.Automation.AutomationElement]::FocusedElement
            return ($focused -and [IntPtr]$focused.Current.NativeWindowHandle -eq $plus)
        }catch [Windows.Automation.ElementNotAvailableException]{return $false}
    } 'actual native + keyboard focus before pointer click'
    $plusRect=[Windows.Automation.AutomationElement]::FromHandle($plus).Current.BoundingRectangle
    if(![SavedSitesSmoke]::PointerButton($browser,$plus,[int]($plusRect.X+$plusRect.Width/2),[int]($plusRect.Y+$plusRect.Height/2))){
        throw 'Physical header + does not hit its actual native button'
    }
    $null=Wait-Until {[SavedSitesSmoke]::TabCount($strip) -eq 2 -and [SavedSitesSmoke]::TabIndex($strip) -eq 1} 'physical header + opened and selected second tab'
    $null=Wait-Until {[SavedSitesSmoke]::Enabled([SavedSitesSmoke]::Child($browser,'BUTTON','Apri'))} 'second native tab ready'
    Expect-TabStrip 2 827 594
    Mark 'NATIVE_TAB_STRIP_PLUS_PHYSICAL_OPEN_ADJACENT'
    for($count=3;$count -le 8;$count++){
        Invoke-Ui $browser '+'
        $null=Wait-Until {[SavedSitesSmoke]::TabCount($strip) -eq $count -and [SavedSitesSmoke]::TabIndex($strip) -eq ($count-1)} 'next native tab selected'
        $null=Wait-Until {[SavedSitesSmoke]::Enabled([SavedSitesSmoke]::Child($browser,'BUTTON','Apri'))} 'new native tab ready'
    }
    Expect-TabStrip 8 827 594
    if(![SavedSitesSmoke]::Resize($browser,560,420)){throw 'Cannot resize max native tab strip to minimum'}
    Expect-TabStrip 8 560 420
    $selectedEdit=[SavedSitesSmoke]::Child($browser,'EDIT','')
    Pointer-Close 2
    $null=Wait-Until {[SavedSitesSmoke]::TabCount($strip) -eq 7 -and [SavedSitesSmoke]::TabIndex($strip) -eq 6 -and
        [SavedSitesSmoke]::Child($browser,'EDIT','') -eq $selectedEdit} 'unselected exact X closes one without switching current browser'
    Expect-TabStrip 7 560 420
    Mark 'NATIVE_TAB_CLOSE_BACKGROUND_PRESERVES_ACTIVE'
    [System.Windows.Forms.SendKeys]::SendWait('^+{TAB}')
    $null=Wait-Until {[SavedSitesSmoke]::TabIndex($strip) -eq 5} 'selected middle native tab'
    $null=HeaderClose 6 $true
    [System.Windows.Forms.SendKeys]::SendWait(' ')
    $null=Wait-Until {[SavedSitesSmoke]::TabCount($strip) -eq 6 -and [SavedSitesSmoke]::TabIndex($strip) -eq 5 -and
        [SavedSitesSmoke]::Child($browser,'EDIT','') -eq $selectedEdit} 'keyboard X closes exact middle and selects original next browser'
    Expect-TabStrip 6 560 420
    Mark 'NATIVE_TAB_CLOSE_KEYBOARD_MIDDLE_NEXT'
    Pointer-Close 6
    $null=Wait-Until {[SavedSitesSmoke]::TabCount($strip) -eq 5 -and [SavedSitesSmoke]::TabIndex($strip) -eq 4} 'selected exact X selects preceding tab'
    Expect-TabStrip 5 560 420
    Mark 'NATIVE_TAB_CLOSE_SELECTED_RIGHTMOST'
    for($count=6;$count -le 8;$count++){
        Invoke-Ui $browser '+'
        $null=Wait-Until {[SavedSitesSmoke]::TabCount($strip) -eq $count -and [SavedSitesSmoke]::TabIndex($strip) -eq ($count-1)} 'restore native count'
        $null=Wait-Until {[SavedSitesSmoke]::Enabled([SavedSitesSmoke]::Child($browser,'BUTTON','Apri'))} 'restored native tab ready'
    }
    Expect-TabStrip 8 560 420
    $homeForKeys=Wait-Until {[SavedSitesSmoke]::Child($browser,'BUTTON','Home')} 'native keyboard focus target'
    $homeNode=[Windows.Automation.AutomationElement]::FromHandle($homeForKeys)
    $null=Wait-Until {
        try {$homeNode.SetFocus();$focused=[Windows.Automation.AutomationElement]::FocusedElement
            return ($focused -and [IntPtr]$focused.Current.NativeWindowHandle -eq $homeForKeys)
        }catch [Windows.Automation.ElementNotAvailableException]{return $false}
    } 'confirmed browser keyboard focus'
    [System.Windows.Forms.SendKeys]::SendWait('^t')
    Expect-TabStrip 8 560 420
    [System.Windows.Forms.SendKeys]::SendWait('^w')
    $null=Wait-Until {[SavedSitesSmoke]::TabCount($strip) -eq 7 -and [SavedSitesSmoke]::TabIndex($strip) -eq 6} 'Ctrl+W at limit selects preceding tab'
    Expect-TabStrip 7 560 420
    Mark 'NATIVE_TAB_STRIP_MAX8_RESIZE_KEYBOARD_LIMIT_CLOSE'
    for($count=6;$count -ge 1;$count--){
        Invoke-Ui $browser 'Chiudi scheda'
        $null=Wait-Until {[SavedSitesSmoke]::TabCount($strip) -eq $count -and [SavedSitesSmoke]::TabIndex($strip) -eq ($count-1)} 'closing exact selected native tab'
    }
    Expect-TabStrip 1 560 420
    Mark 'NATIVE_TAB_STRIP_SINGLE_RESTORED_AFTER_CLOSE'
    $originalEdit=[SavedSitesSmoke]::Child($browser,'EDIT','')
    Pointer-Close 1
    $null=Wait-Until {[SavedSitesSmoke]::TabCount($strip) -eq 1 -and [SavedSitesSmoke]::TabIndex($strip) -eq 0 -and
        [SavedSitesSmoke]::Child($browser,'EDIT','') -ne $originalEdit -and
        [SavedSitesSmoke]::Enabled([SavedSitesSmoke]::Child($browser,'BUTTON','Apri'))} 'last exact X creates one fresh blank tab'
    Expect-TabStrip 1 560 420
    Mark 'NATIVE_TAB_CLOSE_LAST_REPLACEMENT'
    # Existing address and later Nexus tests continue with original blank tab.
    $edit=Wait-Until {[SavedSitesSmoke]::Child($browser,'EDIT','')} 'restored original address'
    $clear=Named-Control $browser 'Cancella indirizzo'
    $star=Wait-Until {[SavedSitesSmoke]::Child($browser,'BUTTON','☆')} 'restored original empty star'
    $null=Wait-Until {[SavedSitesSmoke]::AddressLayout($edit,$clear,$star,$plus)} 'restored address chrome'

} catch {
    Mark ('FAIL line ' + $_.InvocationInfo.ScriptLineNumber + ': ' + $_.Exception.GetType().Name + ' ' + $_.Exception.Message)
    throw
} finally {
    if ($p -and !$p.HasExited) { Stop-Process -Id $p.Id -ErrorAction SilentlyContinue }
}
