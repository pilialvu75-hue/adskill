using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace AdsKill.Windows;

internal sealed class BrowserForm : Form
{
    private const int MaxTabs = 8;
    private readonly Panel _tabHost = new() { Dock = DockStyle.Fill };
    private readonly TabControl _tabs = new() {
        Dock = DockStyle.Fill, AccessibleName = "Schede del browser", ShowToolTips = true,
        SizeMode = TabSizeMode.Fixed, DrawMode=TabDrawMode.OwnerDrawFixed, TabIndex=0
    };
    private readonly Button _newTab = new() {
        Text = "+", AccessibleName = "Nuova scheda", AccessibleDescription = "Apri una nuova scheda (Ctrl+T)",
        Width = 32, Visible=false, TabIndex=1
    };
    private bool _layingOutTabStrip;
    private bool _closingTab;
    private readonly Dictionary<TabPage,Button> _tabCloseButtons = [];
    private readonly ToolTip _tabCloseTips = new();
    private readonly BrowserChromePalette _tabChrome = BrowserChromePalette.Select(
        BrowserAppearance.NativeDarkAtStartup,BrowserAppearance.HighContrastAtStartup,BrowserChromePalette.System());
    private readonly Button _homeButton = new() { Text = "Home", AutoSize = true };
    private readonly Button _close = new() { Text = "Chiudi scheda", AutoSize = true };
    private readonly Button _reopen = new() {
        Text = "↶", AccessibleName = "Riapri ultima scheda",
        AccessibleDescription = "Riapre l\u0027ultima pagina HTTPS consentita (Ctrl+Maiusc+T)",
        Width = 36, Enabled = false
    };
    private readonly NexusGroup _nexusGroup = new();
    private Form? _nexusSharedAudit;
    private object _nexusTabEpoch = new();
    private readonly Dictionary<TabPage,int> _nexusIds = [];
    private int _nextNexusId;
    private readonly Button _nexus = new() { Text = "Nexus", AccessibleName = "AIVEXUS Nexus", AutoSize = true };
    private readonly Button _settings = new() { Text = "Impostazioni e protezione", AutoSize = true };
    private readonly Button _menuButton = new() {
        Text = "⋮", AccessibleName = "Menu principale", AccessibleDescription = "Aspetto e impostazioni", Width = 32
    };
    private readonly ContextMenuStrip _browserMenu = new();
    private bool _menuKeyboardActivation;
    private readonly Label _count = new() { AutoSize = true, Padding = new(6, 8, 6, 0) };
    private bool _ready;
    private string? _recentClosedPage;

    internal BrowserForm(string? selectedPage = null,string? progressAnchor=null)
    {
        if (HostsElevation.IsElevated())
            throw new InvalidOperationException("Il browser non può essere eseguito come amministratore.");
        Text = "ADS Kill — Navigazione HTTPS";
        Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Width = 1050; Height = 750;
        MinimumSize = new(560, 340);
        var actions = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 37, WrapContents = false };
        actions.Controls.Add(_homeButton);
        actions.Controls.Add(_close);
        actions.Controls.Add(_reopen);
        actions.Controls.Add(_nexus);
        actions.Controls.Add(_count);
        // Keep the compact menu reachable at minimum width, even if the long
        // existing settings shortcut needs more room.
        actions.Controls.Add(_menuButton);
        actions.Controls.Add(_settings);
        // Real native sibling header buttons; drawing only reserves title
        // space. The native TabControl owns selection/keyboard/accessibility.
        _tabHost.Controls.Add(_tabs);
        _tabHost.Controls.Add(_newTab);
        _newTab.BringToFront();
        var chrome=BrowserChromePalette.Select(BrowserAppearance.NativeDarkAtStartup,
            BrowserAppearance.HighContrastAtStartup,BrowserChromePalette.System());
        BrowserTab.StyleGlyph(_newTab,chrome.ButtonBack,chrome.ButtonText,chrome.ButtonHover,chrome.ButtonPressed,chrome.Border,true);
        _newTab.Click+=(_,_)=>AddTab();
        Controls.Add(_tabHost);
        Controls.Add(actions);
        _homeButton.Click += (_, _) => ShowHome();
        _close.Click += (_, _) => CloseTab();
        _reopen.Click += (_, _) => ReopenTab();
        _settings.Click += (_, _) => OpenSettings();
        _browserMenu.AccessibleName = "Menu principale";
        var appearanceItem = new ToolStripMenuItem("Aspetto") {
            AccessibleName = "Aspetto", AccessibleRole = AccessibleRole.MenuItem
        };
        appearanceItem.Click += (_, _) => {
            using var appearance = new AppearanceDialog();
            appearance.ShowDialog(this);
        };
        var settingsItem = new ToolStripMenuItem("Impostazioni e protezione") {
            AccessibleName = "Impostazioni e protezione", AccessibleRole = AccessibleRole.MenuItem
        };
        settingsItem.Click += (_, _) => OpenSettings();
        _browserMenu.Items.Add(appearanceItem);
        _browserMenu.Items.Add(settingsItem);
        // .NET 10 ContextMenuStrip has no owner item on its first opening.
        // Create the accessibility objects before it opens and give the
        // first command keyboard selection instead of leaving focus silent.
        _ = _browserMenu.AccessibilityObject;
        _ = appearanceItem.AccessibilityObject;
        _ = settingsItem.AccessibilityObject;
        _browserMenu.Opened += (_, _) => {
            if (_menuKeyboardActivation) appearanceItem.Select();
            _menuKeyboardActivation = false;
        };
        _menuButton.Click += (_, _) => ShowMainMenu(keyboard: false);
        _menuButton.KeyDown += (_, e) => {
            if (!e.Control && !e.Alt && (e.KeyCode is Keys.Space or Keys.Enter) && !_browserMenu.Visible) {
                e.SuppressKeyPress = true;
                ShowMainMenu(keyboard: true);
            }
        };
        _nexus.Click += (_, _) => OpenNexus();
        FormClosed += (_, _) => { _browserMenu.Dispose(); _tabCloseTips.Dispose(); _tabCloseButtons.Clear(); _nexusGroup.Clear(); _nexusIds.Clear(); };
        _tabs.DrawItem+=DrawTabHeader;
        _tabs.SelectedIndexChanged += (_, _) => { _nexusTabEpoch=new(); if(!_closingTab)ActivateTab(); };
        _tabs.HandleCreated+=(_,_)=>LayoutTabStrip();
        _tabs.SizeChanged+=(_,_)=>LayoutTabStrip();
        _tabs.FontChanged+=(_,_)=>LayoutTabStrip();
        _tabs.DpiChangedAfterParent+=(_,_)=>LayoutTabStrip();
        AddTab(selectedPage,progressAnchor:progressAnchor);
        Shown += (_, _) => { _ready = true; ActivateTab(); };
    }

    private void ShowMainMenu(bool keyboard)
    {
        _menuKeyboardActivation = keyboard;
        _browserMenu.Show(_menuButton, new Point(0, _menuButton.Height));
    }

    // WinForms' fixed native item width lets the last tab and the separate
    // accessible button share one real header at every supported size.
    // Reserve room before adding a tab so the native strip need not scroll.
    // Full titles remain in TabPage.Text/AccessibleName and its tooltip.
    private void LayoutTabStrip(int? prospectiveCount=null)
    {
        if(_layingOutTabStrip||IsDisposed||Disposing||!_tabs.IsHandleCreated||
            _tabs.TabCount==0||_tabs.ClientSize.Width<=0)return;
        _layingOutTabStrip=true;
        try {
            int Scale(int value)=>Math.Max(1,(int)Math.Round(value*_tabs.DeviceDpi/96.0));
            int width=_tabs.ClientSize.Width, count=prospectiveCount??_tabs.TabCount;
            int buttonWidth=Scale(32), gap=Scale(4), reserve=Scale(14);
            // Stable browser-tab width, capped by available space/count.
            // Do not change ItemSize for a page's title: WinForms briefly
            // resizes the native TabControl when ItemSize is set, which can
            // resize a live WebView and invalidate its cosmetic state.
            int desired=Scale(164);
            int itemWidth=Math.Max(1,Math.Min(desired,(width-buttonWidth-reserve)/count));
            int height=Math.Max(Scale(24),TextRenderer.MeasureText("Hg",_tabs.Font).Height+Scale(5));
            Rectangle last=Rectangle.Empty;
            // Use the native rectangles, not an assumed tab-pixel sum. A
            // selected themed tab may include a non-client edge expansion.
            for(int pass=0;pass<3;pass++) {
                var size=new Size(itemWidth,height);
                if(_tabs.ItemSize!=size)_tabs.ItemSize=size;
                last=_tabs.GetTabRect(_tabs.TabCount-1);
                int excess=last.Right+gap+buttonWidth-width;
                if(excess<=0)break;
                itemWidth=Math.Max(1,itemWidth-(excess/count+1));
            }
            LayoutTabCloseButtons();
            int top=Math.Max(0,last.Top),buttonHeight=last.Bottom-top;
            // During creation/disposal or a transient zero-size layout, do
            // not place a clickable rectangle over a tab or page. Size and
            // handle events place it as soon as the real header is available.
            if(last.IsEmpty||last.Left<0||last.Right+gap+buttonWidth>width||buttonHeight<=0) {
                _newTab.Visible=false;return;
            }
            _newTab.Bounds=new Rectangle(_tabs.Left+last.Right+gap,_tabs.Top+top,buttonWidth,buttonHeight);
            _newTab.Visible=true;
        } finally {_layingOutTabStrip=false;}
    }

    // Native tab header remains a real TabItem with its unabridged title.
    // Paint an elided title in the remaining space so the button never
    // obscures text or steals the rest of the tab's native hit area.
    private (Color Back,Color Text,Color Hover,Color Pressed) TabHeaderColors(bool selected)
    {
        if(BrowserAppearance.HighContrastAtStartup && selected)
            return (SystemColors.Highlight,SystemColors.HighlightText,SystemColors.Highlight,SystemColors.Highlight);
        return selected
            ? (_tabChrome.FieldBack,_tabChrome.FieldText,_tabChrome.FieldHover,_tabChrome.FieldPressed)
            : (_tabChrome.ButtonBack,_tabChrome.ButtonText,_tabChrome.ButtonHover,_tabChrome.ButtonPressed);
    }

    private void DrawTabHeader(object? sender,DrawItemEventArgs e)
    {
        if(e.Index<0||e.Index>=_tabs.TabCount||e.Bounds.Width<=0||e.Bounds.Height<=0)return;
        var page=_tabs.TabPages[e.Index];
        bool selected=_tabs.SelectedTab==page;
        var colors=TabHeaderColors(selected);
        using var fill=new SolidBrush(colors.Back);
        e.Graphics.FillRectangle(fill,e.Bounds);
        using var outline=new Pen(BrowserAppearance.HighContrastAtStartup && selected ? colors.Text : _tabChrome.Border);
        e.Graphics.DrawRectangle(outline,e.Bounds.Left,e.Bounds.Top,e.Bounds.Width-1,e.Bounds.Height-1);
        var close=BrowserTabCloseGeometry.CloseBounds(_tabs.GetTabRect(e.Index),_tabs.ClientSize.Width,_tabs.DeviceDpi);
        var title=Rectangle.Intersect(e.Bounds,BrowserTabCloseGeometry.TitleBounds(e.Bounds,close,_tabs.DeviceDpi));
        if(title.Width<=0||title.Height<=0)return;
        TextRenderer.DrawText(e.Graphics,page.Text,_tabs.Font,title,colors.Text,
            TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|
            TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.PreserveGraphicsClipping);
        if(selected&&_tabs.Focused)ControlPaint.DrawFocusRectangle(e.Graphics,title,colors.Text,colors.Back);
    }

    private void AddTabCloseButton(TabPage page)
    {
        var colors=TabHeaderColors(false);
        var button=new Button {Text="×",Visible=false,AutoSize=false,Margin=System.Windows.Forms.Padding.Empty,
            Padding=System.Windows.Forms.Padding.Empty,TabStop=true,AccessibleRole=AccessibleRole.PushButton};
        BrowserTab.StyleGlyph(button,colors.Back,colors.Text,colors.Hover,colors.Pressed,_tabChrome.Border,false);
        button.TextAlign=ContentAlignment.MiddleCenter;
        button.Click+=(_,_)=>CloseTab(page,restoreTabFocus:button.Focused);
        _tabCloseButtons.Add(page,button);
        _tabCloseTips.SetToolTip(button,"Chiudi scheda");
        _tabHost.Controls.Add(button);
        button.BringToFront();
    }

    private void LayoutTabCloseButtons()
    {
        for(int i=0;i<_tabs.TabCount;i++) {
            var page=_tabs.TabPages[i];
            if(!_tabCloseButtons.TryGetValue(page,out var button)||button.IsDisposed)continue;
            var bounds=BrowserTabCloseGeometry.CloseBounds(_tabs.GetTabRect(i),_tabs.ClientSize.Width,_tabs.DeviceDpi);
            button.Visible=!bounds.IsEmpty;
            button.TabStop=!bounds.IsEmpty;
            button.TabIndex=i+1;
            button.AccessibleName=$"Chiudi scheda {i+1}: {page.Text}";
            if(bounds.IsEmpty)continue;
            var colors=TabHeaderColors(_tabs.SelectedTab==page);
            button.BackColor=colors.Back;button.ForeColor=colors.Text;
            button.FlatAppearance.MouseOverBackColor=colors.Hover;
            button.FlatAppearance.MouseDownBackColor=colors.Pressed;
            bounds.Offset(_tabs.Left,_tabs.Top);
            if(button.Bounds!=bounds)button.Bounds=bounds;
            button.BringToFront();
        }
        _newTab.TabIndex=_tabs.TabCount+1;
        _newTab.BringToFront();
        _tabs.Invalidate();
    }

    private void RemoveTabCloseButton(TabPage page)
    {
        if(!_tabCloseButtons.Remove(page,out var button))return;
        button.Visible=false;
        _tabCloseTips.SetToolTip(button,null);
        _tabHost.Controls.Remove(button);
        button.Dispose();
    }

    private void AddTab(string? savedPage = null, bool confirmedExternal = false, NexusGitHubFile.Request? publicFile = null,string? progressAnchor=null)
    {
        if (_tabs.TabCount >= MaxTabs || IsDisposed || Disposing) return;
        var page = new TabPage("Nuova scheda") { ToolTipText = "Nuova scheda", AccessibleName = "Nuova scheda" };
        _nexusIds.Add(page, checked(++_nextNexusId));
        MountTab(page, savedPage, confirmedExternal, publicFile,progressAnchor);
        AddTabCloseButton(page);
        LayoutTabStrip(_tabs.TabCount+1);
        _tabs.TabPages.Add(page);
        _tabs.SelectedTab = page;
        ActivateTab();
    }

    private void MountTab(TabPage page, string? savedPage = null, bool confirmedExternal = false, NexusGitHubFile.Request? publicFile = null,string? progressAnchor=null)
    {
        var browser = new BrowserTab(savedPage, confirmedExternal, publicFile,progressAnchor) { Dock = DockStyle.Fill };
        browser.OpenConfirmedPage += target => {
            if (_tabs.SelectedTab != page || page.IsDisposed || IsDisposed || Disposing) return;
            if (_tabs.TabCount >= MaxTabs) {
                MessageBox.Show(this, "Chiudi una scheda per aprire il link.");
                return;
            }
            AddTab(target, confirmedExternal: true);
        };
        browser.TitleChanged += value => {
            if (!page.IsDisposed) {
                page.Text = value;
                page.ToolTipText = value;
                page.AccessibleName = value;
                if(_tabCloseButtons.TryGetValue(page,out var close) && !close.IsDisposed) {
                    var index=_tabs.TabPages.IndexOf(page);
                    if(index>=0)close.AccessibleName=$"Chiudi scheda {index+1}: {value}";
                    _tabs.Invalidate();
                }
            }
        };
        page.Controls.Add(browser);
    }

    private void ShowHome()
    {
        if (_tabs.SelectedTab is not { } page) return;
        // Dispose the old document instead of hiding a live WebView behind Home.
        if (page.Controls.Count > 0) page.Controls[0].Dispose();
        page.Text = page.ToolTipText = page.AccessibleName = "Nuova scheda";
        LayoutTabCloseButtons();
        MountTab(page);
        ActivateTab();
    }

    private IReadOnlyList<int> LiveNexusTabs() =>
        _tabs.TabPages.Cast<TabPage>().Where(p => !p.IsDisposed && _nexusIds.ContainsKey(p))
            .Select(p => _nexusIds[p]).ToArray();

    private bool OpenNexusTab(int id)
    {
        var page = _tabs.TabPages.Cast<TabPage>()
            .FirstOrDefault(p => !p.IsDisposed && _nexusIds.TryGetValue(p,out var serial) && serial == id);
        if (page is null) return false;
        _tabs.SelectedTab = page;
        ActivateTab();
        return true;
    }

    // Only the currently selected blank isolated pinned tab is eligible.
    // Consent and recipient are established before its first navigation.
    private NexusGitHubFile.Source? CurrentNexusGitHubSource() {
        if (_tabs.SelectedTab is not { Controls.Count: > 0 } page ||
            !_nexusIds.TryGetValue(page,out var id) || page.Controls[0] is not BrowserTab browser ||
            browser.PublicGitHubFileRequest() is not { } request) return null;
        var epoch=_nexusTabEpoch;
        bool IsCurrent() => !IsDisposed && !Disposing && ReferenceEquals(_nexusTabEpoch,epoch) &&
            _tabs.SelectedTab==page && !page.IsDisposed && page.Controls.Count>0 &&
            ReferenceEquals(page.Controls[0],browser) && _nexusIds.TryGetValue(page,out var liveId) && liveId==id &&
            browser.IsPublicCaptureIdentity(request);
        bool CompletedCurrent()=>IsCurrent() && browser.CurrentGitHubFile() is { } current && current.Request==request;
        return new(id,request,IsCurrent,CompletedCurrent,
            ()=>IsCurrent() && browser.PendingGitHubFileRequest()==request,async (authorized,cancel)=>{
            if (!IsCurrent() || !authorized()) return NexusGitHubFile.Stale(NexusGitHubFile.ReadFailureKind.SourceAuthority);
            var outcome=await browser.CaptureGitHubFile(request,()=>IsCurrent() && authorized(),cancel);
            return IsCurrent()&&authorized()?outcome:NexusGitHubFile.StaleAtDelivery(outcome,NexusGitHubFile.ReadFailureKind.SourceAuthority);
        });
    }

    private NexusInventorySource? CurrentNexusInventorySource() {
        if (_tabs.SelectedTab is not { Controls.Count: > 0 } page ||
            !_nexusIds.TryGetValue(page,out var id) || page.Controls[0] is not BrowserTab browser ||
            browser.CurrentInventoryContext() is not { } context) return null;
        var epoch=_nexusTabEpoch;
        bool IsCurrent() {
            try {
                if(IsDisposed||Disposing||!ReferenceEquals(_nexusTabEpoch,epoch)||
                    _tabs.SelectedTab!=page||page.IsDisposed||page.Controls.Count==0||
                    !ReferenceEquals(page.Controls[0],browser)||!_nexusIds.TryGetValue(page,out var liveId)||liveId!=id||
                    browser.CurrentInventoryContext() is not { } current)return false;
                return ReferenceEquals(current.Environment,context.Environment)&&ReferenceEquals(current.Core,context.Core)&&
                    current.Parent==context.Parent;
            } catch {return false;}
        }
        return new(id,IsCurrent,async (ticket,ownerConfirmedSystemNetwork,ownerCancel)=>{
            if(!ownerConfirmedSystemNetwork)return null;
            using var revoked=CancellationTokenSource.CreateLinkedTokenSource(ownerCancel);
            bool Current()=>NexusInventorySession.Current(_nexusGroup,ticket,id,LiveNexusTabs,IsCurrent,revoked.Token);
            if(!Current())return null;
            using var watcher=new System.Windows.Forms.Timer {Interval=150};
            void Revoke() {watcher.Stop();try{revoked.Cancel();}catch(AggregateException){}}
            EventHandler invalidated=(_,_)=>Revoke();
            FormClosingEventHandler closing=(_,_)=>Revoke();
            watcher.Tick+=(_,_)=>{if(!Current())Revoke();};
            _tabs.SelectedIndexChanged+=invalidated;
            page.Disposed+=invalidated;browser.Disposed+=invalidated;FormClosing+=closing;
            try {
                watcher.Start();
                var result=await NexusInventorySession.Read(context.Environment,context.Parent,_nexusGroup,ticket,id,
                    ownerConfirmedSystemNetwork,LiveNexusTabs,IsCurrent,revoked.Token);
                // Stop checking the pending ticket before its intentional
                // consumption; tab/source/form events still revoke promptly.
                watcher.Stop();
                // Keep the linked external token alive through receipt Take.
                return NexusInventorySession.TryAttach(result,_nexusGroup,ticket,id,LiveNexusTabs,IsCurrent,revoked.Token);
            } finally {
                watcher.Stop();_tabs.SelectedIndexChanged-=invalidated;
                page.Disposed-=invalidated;browser.Disposed-=invalidated;FormClosing-=closing;
            }
        });
    }

    private NexusSharedAuditRecipient? CurrentSharedAuditRecipient(int id) {
        if(IsDisposed||Disposing)return null;
        var page=_tabs.TabPages.Cast<TabPage>().FirstOrDefault(p=>!p.IsDisposed&&
            _nexusIds.TryGetValue(p,out var serial)&&serial==id);
        if(page is null||page.Controls.Count==0||page.Controls[0] is not BrowserTab tab||
            tab.IsPublicAuditTab||tab.IsDisposed||tab.Disposing)return null;
        return new(id,tab,tab.NexusRecipientOriginEpoch);
    }

    private void OpenNexus()
    {
        // Keep only one shared case per browser. The ordinary tabs remain
        // interactive; the Nexus button brings that case back into view.
        if(_nexusSharedAudit is {IsDisposed:false} existing) {
            if(existing.WindowState==FormWindowState.Minimized)existing.WindowState=FormWindowState.Normal;
            existing.Activate();return;
        }
        var page=_tabs.SelectedTab; var epoch=_nexusTabEpoch;
        using var dialog = new NexusWorkspaceDialog(_nexusGroup, LiveNexusTabs, OpenNexusTab, CurrentNexusGitHubSource,
            CurrentNexusInventorySource,CurrentSharedAuditRecipient);
        dialog.ShowDialog(this);
        if(dialog.RequestedSharedAuditCase is {} session) {
            ShowModelessNexus(NexusSharedAuditDialog.Create(session,()=>!IsDisposed&&!Disposing));
            return;
        }
        if(dialog.RequestedDiscussion is {} discussion) {
            ShowModelessNexus(NexusDiscussionDialog.Create(discussion,()=>!IsDisposed&&!Disposing));
            return;
        }
        // A public file must never use the authenticated normal profile.
        // Explicit preview opens one dedicated tab through the same browser environment.
        if (dialog.RequestedPublicFileLink is { } request) {
            if (!ReferenceEquals(_nexusTabEpoch,epoch) || page is null || page.IsDisposed ||
                _tabs.SelectedTab!=page || _tabs.TabCount>=MaxTabs ||
                _tabs.TabPages.Cast<TabPage>().Any(p=>p.Controls.Count>0 &&
                    p.Controls[0] is BrowserTab tab && tab.IsPublicAuditTab) ||
                NexusGitHubFile.ParseApi(request.ApiUrl)!=request) {
                MessageBox.Show(this,"Chiudi eventuale scheda audit pubblica e riprova. Nessuna navigazione effettuata.");
                return;
            }
            AddTab(publicFile:request);
        }
    }

    private void ShowModelessNexus(Form? auditWindow) {
        if(auditWindow is null) {
            MessageBox.Show(this,"Il gruppo o il contesto locale non è più autorizzato. Riapri Nexus e verifica.");
            return;
        }
        _nexusSharedAudit=auditWindow;
        auditWindow.Disposed+=(_,_)=>{if(ReferenceEquals(_nexusSharedAudit,auditWindow))_nexusSharedAudit=null;};
        try {auditWindow.Show(this);}
        catch {
            auditWindow.Dispose();MessageBox.Show(this,"Impossibile aprire il caso locale. Nessun dato è stato trasferito.");
        }
    }

    private void OpenSettings()
    {
        using var settings = new MainForm(fromBrowser: true);
        settings.ShowDialog(this);
        if (settings.PendingSavedPage is not { } page) { ActivateTab(); return; }
        if (_tabs.TabCount >= MaxTabs) {
            MessageBox.Show(this, "Chiudi una scheda per aprire il preferito.");
            return;
        }
        AddTab(page,progressAnchor:settings.PendingSavedProgressAnchor);
    }

    private void CloseTab()
    {
        if (_tabs.SelectedTab is { } page) CloseTab(page,restoreTabFocus:false);
    }

    private void CloseTab(TabPage page,bool restoreTabFocus)
    {
        if(_closingTab||IsDisposed||Disposing||page.IsDisposed||!_tabs.TabPages.Contains(page))return;
        var selected=_tabs.SelectedTab;
        int next=_tabs.TabPages.IndexOf(page);
        _closingTab=true;
        try {
            if (page.Controls.Count > 0 && page.Controls[0] is BrowserTab browser &&
                browser.CanReopenPage is { } recent) _recentClosedPage = recent;
            // Revoke the exact opaque membership, never a new page at its index.
            _nexusTabEpoch=new();
            if (_nexusIds.Remove(page, out var serial)) _nexusGroup.Forget(serial);
            RemoveTabCloseButton(page);
            _tabs.TabPages.Remove(page);
            page.Dispose();
            if (_tabs.TabCount == 0) AddTab();
            else if(selected!=null&&selected!=page&&_tabs.TabPages.Contains(selected)) {
                if(_tabs.SelectedTab!=selected)_tabs.SelectedTab=selected;
            } else _tabs.SelectedIndex=Math.Min(next,_tabs.TabCount-1);
        } finally {_closingTab=false;}
        ActivateTab();
        if(restoreTabFocus&&_tabs.CanFocus)_tabs.Focus();
    }

    private void ReopenTab()
    {
        if (_tabs.TabCount >= MaxTabs || _recentClosedPage is not { } page) return;
        _recentClosedPage = null;
        AddTab(page);
    }

    private void ActivateTab()
    {
        _count.Text = $"Schede: {_tabs.TabCount}/{MaxTabs}";
        _count.AccessibleName = _count.Text;
        _newTab.Enabled = _newTab.TabStop = _tabs.TabCount < MaxTabs;
        LayoutTabStrip();
        _close.Enabled = _tabs.TabCount != 0;
        _reopen.Enabled = _tabs.TabCount < MaxTabs && _recentClosedPage is not null;
        if (_ready && _tabs.SelectedTab is { Controls.Count: > 0 } page && page.Controls[0] is BrowserTab browser) browser.Activate();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (_menuButton.Focused && !_browserMenu.Visible && (keyData is Keys.Space or Keys.Enter)) {
            ShowMainMenu(keyboard: true);
            return true;
        }
        if ((keyData == (Keys.Control | Keys.Tab) || keyData == (Keys.Control | Keys.Shift | Keys.Tab))
            && _tabs.TabCount > 1) {
            var step = (keyData & Keys.Shift) != 0 ? -1 : 1;
            _tabs.SelectedIndex = (_tabs.SelectedIndex + step + _tabs.TabCount) % _tabs.TabCount;
            return true;
        }
        if (keyData == (Keys.Control | Keys.L) && _ready &&
            _tabs.SelectedTab is { Controls.Count: > 0 } selected &&
            selected.Controls[0] is BrowserTab browser && browser.FocusAddress()) return true;
        if (keyData == (Keys.Control | Keys.Shift | Keys.N)) { OpenNexus(); return true; }
        if (keyData == (Keys.Control | Keys.T)) { AddTab(); return true; }
        if (keyData == (Keys.Control | Keys.W)) { CloseTab(); return true; }
        if (keyData == (Keys.Control | Keys.Shift | Keys.T)) { ReopenTab(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}

internal sealed partial class BrowserTab : UserControl
{
    private readonly WebView2 _view = new() { Dock = DockStyle.Fill };
    private readonly TextBox _address = new() { Dock = DockStyle.Fill, PlaceholderText = "Cerca o digita un indirizzo", AccessibleName = "Cerca o digita un indirizzo" };
    private readonly BrowserAddressDisplay _addressDisplay = new();
    private bool _applyingNavigatedAddress;
    private readonly Button _open = new() { Text = "Apri", Enabled = false, AutoSize = true };
    private readonly Button _favorite = new() {
        Text = "☆", AccessibleName = "Salva nei preferiti", Enabled = false, TabStop = false,
        AccessibleDescription = "Disponibile dopo il caricamento di una pagina HTTPS salvabile",
        Width = 32, Dock = DockStyle.Fill
    };
    private string? _favoriteDocument;
    private ManualChapterDocument? _manualChapterDocument;
    private ulong? _manualErrorNavigation;
    private readonly Button _clear = new() {
        Text = "×", AccessibleName = "Cancella indirizzo", Enabled = false,
        Width = 28, Dock = DockStyle.Fill, Margin = Padding.Empty,
        FlatStyle = FlatStyle.Flat
    };
    private readonly FlowLayoutPanel _home = new() {
        Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false,
        AutoScroll = true, Padding = new(24), BackColor = SystemColors.Window, ForeColor = SystemColors.WindowText
    };
    private readonly FlowLayoutPanel _shortcuts = new() {
        FlowDirection = FlowDirection.LeftToRight, AutoSize = true, WrapContents = true
    };
    private bool _isBlank = true;
    private readonly Button _back = new() { Text = "‹", AccessibleName = "Indietro", Enabled = false, AutoSize = true };
    private readonly Button _forward = new() { Text = "›", AccessibleName = "Avanti", Enabled = false, AutoSize = true };
    private readonly Button _reload = new() { Text = "↻", AccessibleName = "Ricarica", Enabled = false, AutoSize = true };
    private readonly Label _status = new() { Text = "Avvio browser…", Dock = DockStyle.Bottom, Height = 26 };
    private string? _approvedOrigin;
    private object _nexusRecipientOriginEpoch=new();
    internal object NexusRecipientOriginEpoch=>_nexusRecipientOriginEpoch;
    private string? _selectedPage;
    private string? _selectedProgressAnchor;
    private FavoriteProgress.Session? _reading;
    private readonly Panel _readingAction=new(){Dock=DockStyle.Bottom,Height=34,Visible=false};
    private readonly Button _rememberChapter=new(){Dock=DockStyle.Right,AutoSize=true,Text="Ricorda questo capitolo",AccessibleName="Ricorda questo capitolo",AccessibleDescription="Ricarica la pagina HTTPS corrente e ricorda il capitolo solo dopo la verifica completa."};
    private readonly System.Windows.Forms.Timer _readingActionTimer=new(){Interval=1000};
    private readonly FavoriteProgress.Diagnostic _readingDiagnostic=new();
    private string? _reopenCandidate;
    private ulong? _lastTopLevelNavigation;
    private readonly BrowserNavigationStatus _navigationStatus = new();
    private readonly BrowserNormalDocument _normalDocument = new();
    private readonly BrowserOwnerHistory _ownerHistory = new();
    // Ordinary public link source only, not the pinned/Nexus receipt.
    private string? _ordinaryLinkDocument;
    private readonly ExplicitRedirectNavigation _redirectNavigation = new();
    private bool _confirmingRedirect;
    private sealed record ExternalOffer(string Source, string Destination, ulong? NavigationId);
    private string? _completedDocument;
    private GitHubFileDocument? _gitHubFileDocument, _gitHubFileCandidate;
    // Native open/read lease is shared even if a timed-out isolated tab closes.
    // Never open a second stream while the original native I/O is still pending.
    private static readonly NexusGitHubFile.ReadFlight<bool> _gitHubFileRead = NexusPublicAuditLease.FileRead;
    private readonly NexusGitHubFile.ResponseReceipt<object> _publicResponse = new();
    private NexusGitHubFile.EventCapture? _publicCapture;
    private CancellationTokenSource? _publicCaptureCancellation;
    private readonly NexusGitHubFile.Request? _publicFileRequest;
    private bool _publicProfileReady,_publicNavigationSent,_publicNavigationAccepted,_publicDocumentRequestSeen,_publicAuthBlocked,_publicCaptureAttempted;
    private NexusPublicAuditLease.ProfileTicket? _publicProfileTicket;
    private bool _publicInitializing;
    internal bool IsPublicAuditTab => _publicFileRequest is not null;

    internal sealed record GitHubFileDocument(NexusGitHubFile.Request Request, ulong NavigationId);
    private ExternalOffer? _externalOffer;
    private bool _confirmingExternal;
    private long _nextExternalPrompt;
    internal string? CanReopenPage => IsPublicAuditTab ? null : _reopenCandidate;
    private bool _started;
    // Exact environment/core used successfully by this normal BrowserTab.
    // No alternative environment or private profile is accepted as source.
    private CoreWebView2Environment? _normalEnvironment;
    private CoreWebView2? _normalInventoryCore;
    internal sealed record InventoryContext(CoreWebView2Environment Environment,CoreWebView2 Core,IntPtr Parent);
    internal InventoryContext? CurrentInventoryContext() {
        if(IsPublicAuditTab||IsDisposed||Disposing||!Visible||!IsHandleCreated||
            _normalEnvironment is not { } env||_normalInventoryCore is not { } core||
            !ReferenceEquals(_view.CoreWebView2,core))return null;
        try {
            return !core.Profile.IsInPrivateModeEnabled?new(env,core,Handle):null;
        } catch {return null;}
    }
    internal event Action<string>? TitleChanged;
    internal event Action<string>? OpenConfirmedPage;
    internal static void StyleGlyph(Button button, Color background, Color foreground,
        Color hover, Color pressed, Color border, bool framed)
    {
        button.FlatStyle = FlatStyle.Flat;
        button.UseVisualStyleBackColor = false;
        button.BackColor = background;
        button.ForeColor = foreground;
        button.FlatAppearance.BorderSize = framed ? 1 : 0;
        button.FlatAppearance.BorderColor = border;
        button.FlatAppearance.MouseOverBackColor = hover;
        button.FlatAppearance.MouseDownBackColor = pressed;
        ImproveChromeFont(button,11f);
    }

    private static void ImproveChromeFont(Control control,float minimumPoints)
    {
        if (BrowserAppearance.HighContrastAtStartup) return;
        var current=control.Font;
        var style=current.Style | FontStyle.Bold;
        if(!current.FontFamily.IsStyleAvailable(style)) style=current.Style;
        var bold=new Font(current.FontFamily,Math.Max(current.SizeInPoints,minimumPoints),style,GraphicsUnit.Point);
        control.Font=bold;
        control.Disposed+=(_,_)=>bold.Dispose();
    }

    internal BrowserTab(string? selectedPage, bool confirmedExternal = false,NexusGitHubFile.Request? publicFile = null,string? progressAnchor=null)
    {
        _publicFileRequest=publicFile;
        _selectedPage = confirmedExternal
            ? BrowserAddress.ConfirmedDirectPage(selectedPage)
            : SavedSites.Page(selectedPage);
        _selectedProgressAnchor = !confirmedExternal && publicFile is null ? progressAnchor : null;
        var bar = new TableLayoutPanel { Dock = DockStyle.Top, Height = 36, ColumnCount = 6, RowCount = 1 };
        // Keep the sole native row inside the visible toolbar. The default
        // implicit AutoSize row can outgrow a fixed-height TableLayoutPanel,
        // clipping centered glyphs while their HWND remains enabled.
        bar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        for (int i = 0; i < 6; i++)
            bar.ColumnStyles.Add(i == 3 ? new ColumnStyle(SizeType.Percent, 100) : new ColumnStyle(SizeType.AutoSize));
        bar.Controls.Add(_back, 0, 0);
        bar.Controls.Add(_forward, 1, 0);
        bar.Controls.Add(_reload, 2, 0);
        // One bordered field: the text and clear affordance share a native container.
        // WinForms dark mode can independently theme a native EDIT, its
        // parent and a Button visual style. Explicitly pair each surface with
        // its corresponding foreground instead of mixing those defaults.
        var chrome = BrowserChromePalette.Select(BrowserAppearance.NativeDarkAtStartup,
            BrowserAppearance.HighContrastAtStartup, BrowserChromePalette.System());
        var addressBox = new TableLayoutPanel {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1,
            BackColor = chrome.FieldBack, ForeColor = chrome.FieldText, BorderStyle = BorderStyle.FixedSingle,
            Margin = new Padding(3), Padding = Padding.Empty
        };
        addressBox.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        addressBox.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 28));
        addressBox.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _address.BorderStyle = BorderStyle.None;
        _address.BackColor = chrome.FieldBack;
        _address.ForeColor = chrome.FieldText;
        // A slightly heavier native face avoids thin antialiased strokes
        // disappearing at narrow widths. Never reduce the system font size,
        // and leave high contrast's own typography untouched.
        ImproveChromeFont(_address,10f);
        _address.Dock = DockStyle.None;
        _address.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _address.Margin = new Padding(6, 0, 3, 0);
        StyleGlyph(_clear, chrome.FieldBack, chrome.FieldText, chrome.FieldHover, chrome.FieldPressed, chrome.Border, false);
        StyleGlyph(_favorite, chrome.ButtonBack, chrome.ButtonText, chrome.ButtonHover, chrome.ButtonPressed, chrome.Border, true);
        addressBox.Controls.Add(_address, 0, 0);
        addressBox.Controls.Add(_clear, 1, 0);
        bar.Controls.Add(addressBox, 3, 0);
        bar.Controls.Add(_favorite, 4, 0);
        bar.Controls.Add(_open, 5, 0);
        var content = new Panel { Dock = DockStyle.Fill };
        var headline = new Label { Text = "ADS Kill", AutoSize = true, Margin = new(3, 3, 3, 4) };
        headline.Font = new Font(Font.FontFamily, 21, FontStyle.Bold);
        _home.Controls.Add(headline);
        _home.Controls.Add(new Label {
            Text = "Cerca o digita un indirizzo nella barra, poi premi Invio.",
            AutoSize = true, Margin = new(3, 3, 3, 18)
        });
        _home.Controls.Add(new Label { Text = "Preferiti", AutoSize = true, Margin = new(3, 3, 3, 6) });
        _home.Controls.Add(_shortcuts);
        _home.Resize += (_, _) => _shortcuts.MaximumSize = new(Math.Max(180, _home.ClientSize.Width - 32), 0);
        content.Controls.Add(_view);
        content.Controls.Add(_home);
        _home.BringToFront();
        Controls.Add(content); Controls.Add(_status); Controls.Add(bar);
        MountCosmeticControls();
        if(!IsPublicAuditTab) {
            _readingAction.BackColor=chrome.ButtonBack;
            StyleGlyph(_rememberChapter,chrome.ButtonBack,chrome.ButtonText,chrome.ButtonHover,chrome.ButtonPressed,chrome.Border,true);
            _readingAction.Controls.Add(_rememberChapter);
            Controls.Add(_readingAction);
            Controls.SetChildIndex(_readingAction,Controls.GetChildIndex(_status));
            _rememberChapter.Click+=(_,_)=>VerifyReadingChapter();
            _readingActionTimer.Tick+=(_,_)=>RefreshReadingAction();
        }
        Disposed+=(_,_)=>_readingActionTimer.Dispose();
        _open.Click += (_, _) => OpenAddress();
        _clear.Click += (_, _) => { _address.Clear(); _address.Focus(); };
        _address.TextChanged += (_, _) => {
            if (!_applyingNavigatedAddress) {
                _manualChapterDocument=null;
                _addressDisplay.AddressEdited(_address.Text);
                _ownerHistory.Cancel();
                if(_reading?.HasRouteVerification==true)StopReading(FavoriteProgress.Stage.SourceMismatch);
            }
            _clear.Enabled = !IsPublicAuditTab && _address.TextLength != 0;
            _redirectNavigation.InvalidateAddress(_address.Text);
            if (_externalOffer is { } offer &&
                !string.Equals(offer.Source, _address.Text, StringComparison.Ordinal))
                _externalOffer = null;
            RefreshFavorite();
        };
        VisibleChanged += (_, _) => {
            if (!Visible) {
                _manualChapterDocument=null;
                StopReading();
                _externalOffer = null;
                _ownerHistory.Cancel();
                _redirectNavigation.Reset();
                if (IsPublicAuditTab && _publicNavigationSent) AbortPublicCapture(NexusGitHubFile.ReadStage.Stale,NexusGitHubFile.ReadFailureKind.HiddenOrDisposed);
            }
        };
        _favorite.Click += (_, _) => OpenFavorite();
        _back.Click += (_, _) => { if (_view.CoreWebView2 is { CanGoBack: true } core && HasApprovedDocument(core)) BeginNativeHistory(core,core.GoBack,backOrForward:true); };
        _forward.Click += (_, _) => { if (_view.CoreWebView2 is { CanGoForward: true } core && HasApprovedDocument(core)) BeginNativeHistory(core,core.GoForward,backOrForward:true); };
        _reload.Click += (_, _) => { if (_view.CoreWebView2 is { } core && HasApprovedDocument(core)) BeginNativeHistory(core,core.Reload); };
        _address.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter && _open.Enabled) { e.SuppressKeyPress = true; OpenAddress(); } };
        if (IsPublicAuditTab) {
            _address.ReadOnly=true; _clear.Enabled=false; _open.Enabled=false;
            _favorite.Visible = false;
            _home.Visible=false; _status.Text="Audit pubblico: inizializzazione scheda isolata…";
            Disposed+=(_,_)=>{AbortPublicCapture(NexusGitHubFile.ReadStage.Stale,NexusGitHubFile.ReadFailureKind.HiddenOrDisposed);ReleasePublicProfile();};
        }
    }

    internal bool FocusAddress()
    {
        if (!_address.Focus()) return false;
        _address.SelectAll();
        return true;
    }

    internal void Activate()
    {
        if (IsDisposed || Disposing) return;
        RefreshHome();
        RefreshFavorite();
        if (!_started) {
            _started = true;
            _ = InitializeAsync();
        } else {
            if (IsPublicAuditTab) ShowPublicFileReady(); else OpenExplicitBookmarkWhenVisible();
        }
    }

    private void ReleasePublicProfile() {
        if (_publicProfileTicket is { } ticket && !_publicInitializing) {
            _publicProfileTicket=null;
            NexusPublicAuditLease.ReleaseProfile(ticket);
        }
    }

    private async Task InitializeAsync()
    {
        try {
            _ = CoreWebView2Environment.GetAvailableBrowserVersionString();
            var folder = WindowsAppData.PathFor("browser-profile");
            var env = await CoreWebView2Environment.CreateAsync(userDataFolder: folder);
            if (IsDisposed || Disposing) return;
            if (IsPublicAuditTab) {
                var ticket=NexusPublicAuditLease.TryAcquireProfile();
                if (ticket is null) {
                    _status.Text="Chiudi l'altra scheda audit pubblica.";return;
                }
                _publicProfileTicket=ticket;_publicInitializing=true;
                var options=env.CreateCoreWebView2ControllerOptions();
                options.ProfileName=NexusGitHubFile.IsolatedProfileName;
                options.IsInPrivateModeEnabled=true;
                await _view.EnsureCoreWebView2Async(env,options);
            } else await _view.EnsureCoreWebView2Async(env);
            if (IsDisposed || Disposing) return;
            var core = _view.CoreWebView2;
            core.Settings.AreHostObjectsAllowed = false;
            core.Settings.IsWebMessageEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.IsPasswordAutosaveEnabled = false;
            core.Settings.IsGeneralAutofillEnabled = false;
            if (!IsPublicAuditTab) BrowserAppearance.ApplyWebView(core);
            if (IsPublicAuditTab) {
                _publicProfileReady=VerifiedPublicProfile(core);
                if (!_publicProfileReady) { _status.Text="Profilo isolato non verificabile: audit bloccato.";return; }
                core.BasicAuthenticationRequested+=(_,e)=>{e.Cancel=true;_publicAuthBlocked=true;AbortPublicCapture(NexusGitHubFile.ReadStage.Stale,NexusGitHubFile.ReadFailureKind.AuthenticationBlocked);};
                core.ClientCertificateRequested+=(_,e)=>{e.Cancel=true;e.Handled=true;_publicAuthBlocked=true;AbortPublicCapture(NexusGitHubFile.ReadStage.Stale,NexusGitHubFile.ReadFailureKind.AuthenticationBlocked);};
                // The exact owner-consented navigation is armed before transport.
                // Open the response on this event's STA, not from a later click.
                // Never inspect request headers/cookies; retain no COM response.
                core.WebResourceResponseReceived+=(_,e)=>{
                    try {
                        if (e.Request.Uri!=_publicFileRequest!.ApiUrl) return;
                        if (_publicCapture is not { } capture || !capture.CanContinue() ||
                            !_publicProfileReady || _publicAuthBlocked || !_publicDocumentRequestSeen ||
                            !VerifiedPublicProfile(core) || !_publicResponse.BeginResponse(_gitHubFileCandidate)) {
                            AbortPublicCapture(NexusGitHubFile.ReadStage.Stale,NexusGitHubFile.ReadFailureKind.ResponseIdentity);return;
                        }
                        if (e.Request.Method!="GET") {
                            AbortPublicCapture(NexusGitHubFile.ReadStage.Stale,NexusGitHubFile.ReadFailureKind.ResponseMethod);return;
                        }
                        if (e.Response.StatusCode!=200) {
                            AbortPublicCapture(NexusGitHubFile.ReadStage.Stale,NexusGitHubFile.ReadFailureKind.ResponseStatus);return;
                        }
                        if (_gitHubFileCandidate is not { } candidate ||
                            candidate.Request!=_publicFileRequest || _lastTopLevelNavigation!=candidate.NavigationId) {
                            AbortPublicCapture(NexusGitHubFile.ReadStage.Stale,NexusGitHubFile.ReadFailureKind.ResponseIdentity);return;
                        }
                        var response=e.Response;
                        var headers=response.Headers;
                        if (!TrySingleHeader(headers,"Content-Type",out var type) ||
                            !TrySingleHeader(headers,"Content-Length",out var length) ||
                            !TrySingleHeader(headers,"Content-Encoding",out var encoding)) {
                            AbortPublicCapture(NexusGitHubFile.ReadStage.ResponseMetadata);return;
                        }
                        var admitted=NexusGitHubFile.AdmitResponseLength(type,length,encoding,headers.Contains("Transfer-Encoding"));
                        _publicResponse.Record(new object(),admitted);
                        if (admitted is not int count) {
                            AbortPublicCapture(NexusGitHubFile.ReadStage.ResponseMetadata);return;
                        }
                        bool ResponseCurrent()=>ReferenceEquals(_publicCapture,capture) &&
                            IsPublicCaptureIdentity(candidate.Request) && ReferenceEquals(_view.CoreWebView2,core) &&
                            ReferenceEquals(_gitHubFileCandidate,candidate) && _publicResponse.IsBound(candidate) &&
                            _lastTopLevelNavigation==candidate.NavigationId &&
                            string.Equals(_address.Text,candidate.Request.ApiUrl,StringComparison.Ordinal);
                        capture.BeginResponse(candidate.Request,count,()=>response.GetContentAsync(),ResponseCurrent,_gitHubFileRead);
                    } catch { AbortPublicCapture(NexusGitHubFile.ReadStage.Stale,NexusGitHubFile.ReadFailureKind.ResponseEvent); }
                };
            }
            core.NavigationStarting += (_, e) => {
                _manualChapterDocument=null;_manualErrorNavigation=null;
                if (IsPublicAuditTab && _publicNavigationAccepted) AbortPublicCapture(NexusGitHubFile.ReadStage.Stale,NexusGitHubFile.ReadFailureKind.NavigationRejected);
                _gitHubFileDocument=null;_gitHubFileCandidate=null;
                if (_publicFileRequest is { } pinned) {
                    if (_publicCapture?.CanContinue()!=true || !_publicProfileReady || _publicAuthBlocked || !NexusGitHubFile.CanNavigatePinned(pinned,e.Uri,
                        _publicNavigationSent,_publicNavigationAccepted,e.IsRedirected,e.NavigationKind==CoreWebView2NavigationKind.NewDocument)) {
                        e.Cancel=true;AbortPublicCapture(NexusGitHubFile.ReadStage.Stale,NexusGitHubFile.ReadFailureKind.NavigationRejected);return;
                    }
                    _publicNavigationAccepted=true;
                }
                // Only a native chrome Back/Forward click can advance this
                // one-use receipt. WebView's exact prior target must itself be
                // a previously committed ordinary public document.
                bool exactOwnerHistory=!IsPublicAuditTab && _ownerHistory.Consume(core.Source,e.Uri,_approvedOrigin,
                    e.NavigationKind==CoreWebView2NavigationKind.BackOrForward,e.IsRedirected,Visible,Environment.TickCount64);
                if(exactOwnerHistory && BrowserAddress.TryAddress(e.Uri,out var historyTarget)) {
                    var historyOrigin=BrowserAddress.Origin(historyTarget!);
                    if(historyOrigin!=_approvedOrigin) {
                        StopReading();
                        _nexusRecipientOriginEpoch=new();
                        _normalDocument.Reset(forgetKnown:true);
                        _redirectNavigation.Reset();
                        _approvedOrigin=historyOrigin;
                    }
                }
                // Keep the existing origin guard and the independent document
                // request filter authoritative. A gesture only suggests UI.
                var denial = BrowserAddress.NavigationDenial(e.Uri, _approvedOrigin, e.IsRedirected);
                // A background renderer attempt cannot replace the last
                // actual main document status. Keep real user clicks and the
                // approved top-level redirect chain diagnostic visible.
                bool report = IsPublicAuditTab || denial is null || e.IsUserInitiated ||
                    (e.IsRedirected && _lastTopLevelNavigation == e.NavigationId);
                if (report) _navigationStatus.Begin(e.NavigationId, denial);
                _redirectNavigation.Observe(e.NavigationId, e.Uri, _approvedOrigin, e.IsRedirected,
                    e.NavigationKind == CoreWebView2NavigationKind.NewDocument, denial is not null,
                    Visible && !_confirmingExternal && !_confirmingRedirect &&
                    Environment.TickCount64 >= _nextExternalPrompt);
                if (denial is not null) {
                    e.Cancel = true;
                    if (report) _status.Text = denial;
                }
                if (e.Cancel) {
                    StopReading(report?FavoriteProgress.Stage.DeniedReported:FavoriteProgress.Stage.DeniedBackground);
                    if (!_isBlank && Visible && !_confirmingExternal && !_confirmingRedirect && _externalOffer is null &&
                        Environment.TickCount64 >= _nextExternalPrompt &&
                        _ordinaryLinkDocument is { } page && HasApprovedDocument(core) &&
                        string.Equals(page, core.Source, StringComparison.Ordinal) &&
                        string.Equals(page, _address.Text, StringComparison.Ordinal) &&
                        BrowserAddress.DirectLinkProposal(page, e.Uri, _approvedOrigin,
                            e.IsUserInitiated, e.IsRedirected,
                            e.NavigationKind == CoreWebView2NavigationKind.NewDocument) is { } target) {
                        _externalOffer = new(page, target, e.NavigationId);
                    }
                    return;
                }
                // Bind opted-in local reading progress before clearing the
                // old exact native full-document receipt. No arbitrary search,
                // renderer route, redirect or background target is tracked.
                if (!IsPublicAuditTab && _reading is {} reading &&
                    !reading.Begin(e.NavigationId,
                        reading.SourceForNext(_completedDocument,_address.Text,core.Source),
                        e.Uri,e.IsUserInitiated,e.IsRedirected,
                        e.NavigationKind==CoreWebView2NavigationKind.NewDocument,Visible,
                        nativeReload:e.NavigationKind==CoreWebView2NavigationKind.Reload))
                    StopReading();
                RefreshReadingAction();
                // An actual permitted navigation invalidates the source, not a
                // denied attempt that leaves the previous document visible.
                _addressDisplay.BeginDocument();
                _completedDocument = null;
                _ordinaryLinkDocument=null;
                _externalOffer = null;
                _reopenCandidate = null;
                _favoriteDocument = null;
                RefreshFavorite();
                _lastTopLevelNavigation = e.NavigationId;
                if (!IsPublicAuditTab) {
                    _normalDocument.Begin(e.NavigationId,e.Uri,_approvedOrigin,
                        e.NavigationKind is CoreWebView2NavigationKind.BackOrForward or CoreWebView2NavigationKind.Reload,
                        exactOwnerHistory);
                    _status.Text="Caricamento pagina HTTPS…";
                }
                if (IsPublicAuditTab && NexusGitHubFile.StartDocument(e.Uri,e.IsRedirected,
                    e.NavigationKind==CoreWebView2NavigationKind.NewDocument,e.Cancel) is { } fileRequest)
                    _gitHubFileCandidate=new(fileRequest,e.NavigationId);
            };
            if (IsPublicAuditTab) core.FrameNavigationStarting+=(_,e)=>{e.Cancel=true;};
            else core.FrameNavigationStarting += GuardNavigate;
            // NavigationStarting also controls display, but may be too late
            // to prevent transport of a follow-up document request.
            core.AddWebResourceRequestedFilter("*", IsPublicAuditTab ? CoreWebView2WebResourceContext.All : CoreWebView2WebResourceContext.Document,
                CoreWebView2WebResourceRequestSourceKinds.All);
            core.WebResourceRequested += (_, e) => {
                if (_publicFileRequest is { } pinned) {
                    if (_publicCapture?.CanContinue()!=true || !_publicProfileReady || _publicAuthBlocked || !_publicNavigationSent ||
                        !NexusGitHubFile.CanLoadPinned(pinned,e.Request.Uri,e.Request.Method,
                          e.ResourceContext==CoreWebView2WebResourceContext.Document,_publicDocumentRequestSeen)) {
                        if (e.Request.Uri==pinned.ApiUrl) AbortPublicCapture(NexusGitHubFile.ReadStage.Stale,NexusGitHubFile.ReadFailureKind.RequestRejected);
                        e.Response=env.CreateWebResourceResponse(null,403,"Navigation denied","Content-Type: text/plain\r\nCache-Control: no-store\r\n");return;
                    }
                    _publicDocumentRequestSeen=true;
                }
                if (BrowserAddress.TryAddress(e.Request.Uri, out var document) &&
                    BrowserAddress.Origin(document!) == _approvedOrigin) {
                    if (IsPublicAuditTab) _publicResponse.NoteAllowed(_gitHubFileCandidate);
                    else if (_reading is {} reading && e.ResourceContext==CoreWebView2WebResourceContext.Document) {
                        try {
                            reading.DocumentRequest(e.Request.Uri,e.Request.Method,
                                e.RequestedSourceKind==CoreWebView2WebResourceRequestSourceKinds.Document);
                        } catch(Exception ex) when(ex is System.Runtime.InteropServices.COMException or NotImplementedException or InvalidOperationException) {
                            StopReading(FavoriteProgress.Stage.RequestEventUnavailable);
                        }
                    }
                    return;
                }
                e.Response = env.CreateWebResourceResponse(null, 403, "Navigation denied",
                    "Content-Type: text/plain\r\nCache-Control: no-store\r\n");
            };
            core.NewWindowRequested += (_, e) => {
                // Always block the renderer popup, including its opener and
                // any automatic target request. An explicit gesture may only
                // propose a fresh, isolated native tab through existing policy.
                e.Handled = true;
                if (IsPublicAuditTab || !e.IsUserInitiated || _isBlank || !Visible ||
                    _confirmingExternal || _confirmingRedirect || _externalOffer is not null ||
                    Environment.TickCount64 < _nextExternalPrompt ||
                    _ordinaryLinkDocument is not { } page || !HasApprovedDocument(core) ||
                    !string.Equals(page, core.Source, StringComparison.Ordinal) ||
                    !string.Equals(page, _address.Text, StringComparison.Ordinal)) return;
                try {
                    var frame = e.OriginalSourceFrameInfo;
                    if (frame is null ||
                        BrowserAddress.PopupLinkProposal(page, e.Uri, _approvedOrigin,
                            true, frame.Source, frame.FrameId, core.FrameId) is not { } target) return;
                    var offer = new ExternalOffer(page, target, null);
                    _externalOffer = offer;
                    // Defer native dialog until the event returns; do not
                    // attach or expose a WebView to requesting page script.
                    BeginInvoke((Action)(() => ConfirmExternalLink(core, offer)));
                }
                catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException
                    or NotImplementedException or InvalidOperationException) {
                    // Older/missing frame evidence cannot authorize a prompt.
                    if (_externalOffer is { NavigationId: null }) _externalOffer = null;
                }
            };
            core.DownloadStarting += (_, e) => e.Cancel = true;
            core.LaunchingExternalUriScheme += (_, e) => e.Cancel = true;
            core.PermissionRequested += (_, e) => { e.State = CoreWebView2PermissionState.Deny; e.SavesInProfile = false; };
            core.SourceChanged += (_, e) => {
                if(e.IsNewDocument||_manualChapterDocument?.Address!=core.Source)_manualChapterDocument=null;
                _ownerHistory.Cancel();
                // DDG replaces or adds its canonical public web-mode route
                // after the full document. Carry only the ordinary link
                // receipt for an exact same-query variant, never a generic
                // SPA route or the Nexus/pinned full-document authority.
                if (!IsPublicAuditTab && !e.IsNewDocument &&
                    _ordinaryLinkDocument is { } previous &&
                    BrowserAddress.EquivalentPublicSearch(previous,core.Source) && HasApprovedDocument(core)) {
                    _ownerHistory.RememberEquivalentSearch(previous,core.Source);
                    _ordinaryLinkDocument=core.Source;
                } else if(!string.Equals(_ordinaryLinkDocument,core.Source,StringComparison.Ordinal))
                    _ordinaryLinkDocument=null;
                // A verified bare chapter may keep only its local reading
                // lease through an exact same-document fragment. Every normal,
                // external and Nexus receipt is still cleared below. No route
                // can itself supply a chapter commit or a new origin approval.
                if (!IsPublicAuditTab && _reading is {} reading) {
                    if(!e.IsNewDocument &&
                        ((_completedDocument is not null && _completedDocument!=core.Source)||reading.HasFragmentProof||reading.HasRouteCandidate)) {
                        if(!reading.ObserveSameDocument(_completedDocument,_address.Text,core.Source,Visible))
                            StopReading();
                    } else if(e.IsNewDocument&&(reading.HasFragmentProof||reading.HasRouteCandidate))
                        StopReading(FavoriteProgress.Stage.SameDocumentOther);
                }
                if (!string.Equals(_completedDocument, core.Source, StringComparison.Ordinal)) {
                    _completedDocument = null;
                    _gitHubFileDocument = null;
                    _externalOffer = null;
                }
                if (!string.Equals(_favoriteDocument, core.Source, StringComparison.Ordinal))
                    _favoriteDocument = null;
                if (!string.Equals(_reopenCandidate, core.Source, StringComparison.Ordinal))
                    _reopenCandidate = null;
                // SPA routes can change the browser-owned source without
                // a new document's NavigationCompleted. Display only; do not
                // promote the route to a completed/favorite/consent document.
                var shown = _addressDisplay.SourceChanged(_address.Text, core.Source,
                    _approvedOrigin, e.IsNewDocument, _isBlank);
                ApplyDisplayedAddress(shown);
                RefreshFavorite();
                RefreshReadingAction();
            };
            core.HistoryChanged += (_, _) => UpdateNavigationButtons(core);
            core.DocumentTitleChanged += (_, _) => UpdatePageTitle(core);
            // These are actual main frame WebView2 events. A partial HTTP
            // result can restore local chrome only when both events matched
            // the same allowed top-level navigation, not a loaded frame.
            if (!IsPublicAuditTab) {
                core.ContentLoading += (_, e) => {
                    if(e.IsErrorPage)_manualErrorNavigation=e.NavigationId;
                    _normalDocument.ContentLoading(e.NavigationId,core.Source,_approvedOrigin,e.IsErrorPage);
                    _reading?.Content(e.NavigationId,core.Source,e.IsErrorPage);
                };
                core.DOMContentLoaded += (_, e) => {
                    _normalDocument.DomLoaded(e.NavigationId,core.Source,_approvedOrigin);
                    _reading?.Dom(e.NavigationId,core.Source);
                };
            }
            core.NavigationCompleted += (_, e) => {
                var message = _navigationStatus.Complete(e.NavigationId, e.IsSuccess, e.WebErrorStatus.ToString());
                var redirectOffer = _redirectNavigation.Complete(e.NavigationId, e.IsSuccess,
                    e.WebErrorStatus == CoreWebView2WebErrorStatus.OperationCanceled);
                if (redirectOffer is not null) {
                    if (message is not null) _status.Text = message;
                    if (IsCurrentRedirectOffer(redirectOffer)) {
                        // The renderer request is already canceled. Confirmation
                        // can only start a separate explicit address navigation.
                        BeginInvoke((Action)(() => ConfirmRedirect(redirectOffer)));
                    } else _redirectNavigation.Discard(redirectOffer);
                    RefreshFavorite();
                    UpdateNavigationButtons(core);
                    return;
                }
                if (_externalOffer is { } offer && offer.NavigationId == e.NavigationId) {
                    if (!e.IsSuccess && e.WebErrorStatus == CoreWebView2WebErrorStatus.OperationCanceled &&
                        IsCurrentOffer(core, offer)) {
                        _status.Text = "Link esterno bloccato; verifica la destinazione.";
                        // Native dialogs must run after WebView's event callback
                        // has returned. Never change approval from this event.
                        BeginInvoke((Action)(() => ConfirmExternalLink(core, offer)));
                    } else _externalOffer = null;
                    UpdateNavigationButtons(core);
                    return;
                }
                if (message is not null) _status.Text = message;
                var normalEvidence = IsPublicAuditTab ? BrowserNormalDocument.Evidence.None :
                    _normalDocument.Complete(e.NavigationId,core.Source,_approvedOrigin,e.IsSuccess,e.HttpStatusCode,
                        e.WebErrorStatus == CoreWebView2WebErrorStatus.ConnectionAborted);
                if (_lastTopLevelNavigation == e.NavigationId && HasApprovedDocument(core) &&
                    (e.IsSuccess || normalEvidence == BrowserNormalDocument.Evidence.PartialHttp)) {
                    // Never erase a genuinely unsent native draft typed after
                    // navigation began. Only explicit native chrome navigation
                    // abandons a previous one.
                    SetNavigatedAddress(core.Source, preserveDraft: true);
                    if (!IsPublicAuditTab && normalEvidence != BrowserNormalDocument.Evidence.None) {
                        _reopenCandidate=SavedSites.Page(core.Source);
                        if (_reopenCandidate is not null) {
                            _favoriteDocument=core.Source;
                            _manualChapterDocument=Visible&&_address.Text==core.Source?
                                ManualChapterDocument.Capture(e.NavigationId,core.Source,_approvedOrigin,e.IsSuccess,normalEvidence,
                                    errorPage:_manualErrorNavigation==e.NavigationId):null;
                        }
                        _addressDisplay.MarkCompleted();
                        if (normalEvidence == BrowserNormalDocument.Evidence.PartialHttp)
                            _status.Text="Pagina HTTPS visibile; caricamento incompleto.";
                        else _status.Text="Pagina HTTPS";
                    }
                    // Deliberately keep the existing exact HTTP success gate
                    // for external proposal and pinned audit authorization.
                    if (e.IsSuccess && e.HttpStatusCode is >= 200 and < 300) {
                        _addressDisplay.MarkCompleted();
                        _completedDocument = core.Source;
                        if(!IsPublicAuditTab && BrowserAddress.CommittedPublicHistoryPage(core.Source)==core.Source) {
                            _ownerHistory.Remember(core.Source);
                            _ordinaryLinkDocument=core.Source;
                        }
                        if (e.HttpStatusCode==200 && IsPublicAuditTab && _publicProfileReady && !_publicAuthBlocked && _publicDocumentRequestSeen && _gitHubFileCandidate is { } candidate &&
                            candidate.NavigationId==e.NavigationId && candidate.Request.ApiUrl==core.Source)
                            _gitHubFileDocument=candidate;
                    }
                    // An exact owner-approved cached history result can
                    // restore ordinary link authority only; Nexus still uses
                    // the separate full HTTP receipt above.
                    if(!IsPublicAuditTab && normalEvidence==BrowserNormalDocument.Evidence.KnownHistory &&
                        BrowserAddress.CommittedPublicHistoryPage(core.Source)==core.Source) {
                        _ownerHistory.Remember(core.Source);
                        _ordinaryLinkDocument=core.Source;
                    }
                    UpdatePageTitle(core);
                }
                if (IsPublicAuditTab && _publicCapture is { } capture && _publicFileRequest is { } pinned) {
                    var exact=_gitHubFileDocument is { } completed && completed.Request==pinned &&
                        completed.NavigationId==e.NavigationId && IsCurrentGitHubFile(completed);
                    if (!capture.NavigationCompleted(pinned,exact)) AbortPublicCapture(NexusGitHubFile.ReadStage.Stale,NexusGitHubFile.ReadFailureKind.CompletionIdentity);
                }
                if (!IsPublicAuditTab && _reading is {} activeReading) {
                    activeReading.Complete(e.NavigationId,core.Source,
                        normalEvidence==BrowserNormalDocument.Evidence.FullHttp &&
                        string.Equals(_completedDocument,core.Source,StringComparison.Ordinal),Visible);
                }
                RefreshFavorite();
                RefreshReadingAction();
                UpdateNavigationButtons(core);
            };
            BindCosmeticCore(core);
            if(!IsPublicAuditTab) {_normalEnvironment=env;_normalInventoryCore=core;}
            _status.Text = "HTTPS. Per aprire un altro sito, inseriscilo nella barra.";
            _open.Enabled = !IsPublicAuditTab;
            RefreshHome();
            if (IsPublicAuditTab) ShowPublicFileReady(); else OpenExplicitBookmarkWhenVisible();
        } catch (WebView2RuntimeNotFoundException) {
            if (!IsDisposed) _status.Text = "Microsoft Edge WebView2 Runtime non trovato.";
        } catch (Exception) {
            if (!IsDisposed) _status.Text = "Impossibile inizializzare il browser WebView2.";
        } finally {
            _publicInitializing=false;
            if (IsDisposed || Disposing) ReleasePublicProfile();
        }
    }

    internal NexusGitHubFile.Request? PublicGitHubFileRequest() =>
        _publicFileRequest is { } request && IsPublicCaptureIdentity(request)?request:null;

    internal NexusGitHubFile.Request? PendingGitHubFileRequest() =>
        !_publicCaptureAttempted && !_publicNavigationSent ? PublicGitHubFileRequest():null;

    internal bool IsPublicCaptureIdentity(NexusGitHubFile.Request request) =>
        IsPublicAuditTab && _publicFileRequest==request && NexusGitHubFile.ParseApi(request.ApiUrl)==request &&
        _publicProfileReady && !_publicAuthBlocked &&
        Visible && !IsDisposed && !Disposing && _view.CoreWebView2 is { } core && VerifiedPublicProfile(core);

    private void AbortPublicCapture(NexusGitHubFile.ReadStage stage,NexusGitHubFile.ReadFailureKind kind=NexusGitHubFile.ReadFailureKind.None) {
        _gitHubFileDocument=null;_publicResponse.Invalidate();
        _publicCapture?.Reject(new(stage,null,kind));
        _publicCaptureCancellation?.Cancel();
    }

    internal GitHubFileDocument? CurrentGitHubFile() =>
        _gitHubFileDocument is { } doc && IsCurrentGitHubFile(doc) ? doc : null;

    internal bool IsCurrentGitHubFile(GitHubFileDocument doc) =>
        IsPublicAuditTab && _publicProfileReady && !_publicAuthBlocked && !IsDisposed && !Disposing && !_isBlank && ReferenceEquals(_gitHubFileDocument,doc) &&
        _publicResponse.IsBound(doc) &&
        _view.CoreWebView2 is { } core && VerifiedPublicProfile(core) && NexusGitHubFile.IsCurrentDocument(doc.Request,core.Source,
            _completedDocument,_address.Text,HasApprovedDocument(core),Visible,true,
            _lastTopLevelNavigation,doc.NavigationId);

    private static bool TrySingleHeader(CoreWebView2HttpResponseHeaders headers,string name,out string? value) {
        value=null;
        if (!headers.Contains(name)) return true;
        using var iter=headers.GetHeaders(name);
        if (!iter.MoveNext()) return false;
        var item=iter.Current;
        if (!string.Equals(item.Key,name,StringComparison.OrdinalIgnoreCase) || iter.MoveNext()) return false;
        // A combined duplicate header value is rejected by the strict value
        // grammar. No enumeration of unrelated headers or raw logging.
        value=item.Value;
        return true;
    }

    internal async Task<NexusGitHubFile.ReadOutcome> CaptureGitHubFile(NexusGitHubFile.Request request,
        Func<bool> authorized,CancellationToken ownerCancel) {
        if (PendingGitHubFileRequest()!=request || !authorized() || ownerCancel.IsCancellationRequested)
            return NexusGitHubFile.Stale(NexusGitHubFile.ReadFailureKind.PendingAuthority);
        if (_gitHubFileRead.IsBusy) return new(NexusGitHubFile.ReadStage.LeaseBusy);
        _publicCaptureAttempted=true;
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ownerCancel);
        deadline.CancelAfter(TimeSpan.FromSeconds(4));
        var cancel=deadline.Token;
        var capture=new NexusGitHubFile.EventCapture(request,()=>IsPublicCaptureIdentity(request)&&authorized(),cancel);
        _publicCapture=capture;_publicCaptureCancellation=deadline;
        try {
            _address.Text=request.ApiUrl;
            OpenAddress(allowRedirectOffer:false,publicAuditStart:true);
            if (!_publicNavigationSent) {AbortPublicCapture(NexusGitHubFile.ReadStage.Stale,NexusGitHubFile.ReadFailureKind.NavigationNotSent);return NexusGitHubFile.Stale(NexusGitHubFile.ReadFailureKind.NavigationNotSent);}
            var outcome=await capture.Completion.WaitAsync(TimeSpan.FromSeconds(4),ownerCancel);
            var current=authorized() && IsPublicCaptureIdentity(request);
            var completedExactDocument=outcome.Stage==NexusGitHubFile.ReadStage.Content &&
                current && !cancel.IsCancellationRequested &&
                CurrentGitHubFile() is { } doc && doc.Request==request;
            var delivery=NexusGitHubFile.ValidateCaptureDelivery(outcome,current,
                completedExactDocument,cancel.IsCancellationRequested,ownerCancel.IsCancellationRequested);
            if (outcome.Stage==NexusGitHubFile.ReadStage.Content && delivery.Stage!=NexusGitHubFile.ReadStage.Content)
                AbortPublicCapture(delivery.Stage);
            return delivery;
        } catch(TimeoutException) {
            AbortPublicCapture(NexusGitHubFile.ReadStage.Timeout);return new(NexusGitHubFile.ReadStage.Timeout);
        } catch(OperationCanceledException) {
            AbortPublicCapture(NexusGitHubFile.ReadStage.Stale,NexusGitHubFile.ReadFailureKind.CaptureCancelled);return NexusGitHubFile.Stale(NexusGitHubFile.ReadFailureKind.CaptureCancelled);
        } catch(Exception ex) {
            AbortPublicCapture(NexusGitHubFile.ReadStage.ReadError);
            return NexusGitHubFile.ReadFailure(NexusGitHubFile.ReadStage.ReadError,ex);
        } finally {
            // The one navigation is consumed. The static lease continues to
            // own any unfinished native open/read; no later click can reopen it.
            _publicCapture=null;_publicCaptureCancellation=null;
        }
    }

    private string? FavoriteCandidate() =>
        !IsPublicAuditTab && !_isBlank && _favoriteDocument is { } document
        && string.Equals(document, _address.Text, StringComparison.Ordinal)
        && _view.CoreWebView2 is { } core && HasApprovedDocument(core)
        && string.Equals(document, core.Source, StringComparison.Ordinal)
            ? SavedSites.Page(document) : null;

    private void RefreshFavorite()
    {
        if (IsDisposed || Disposing) return;
        var page = FavoriteCandidate();
        bool available = false;
        if (page is not null) {
            try {
                var store = new SavedSites(WindowsAppData.PathFor("saved-sites-v1.txt"));
                bool exactSaved = store.Read().Contains(page, StringComparer.Ordinal);
                bool related=false,ambiguous=false;
                if(!exactSaved&&FavoriteProgress.Supported(page)) {
                    try {
                        var match=ProgressStore().ResolveAnchor(page);
                        exactSaved=match.Kind==FavoriteProgress.Store.AnchorKind.Exact;
                        related=match.Kind==FavoriteProgress.Store.AnchorKind.UniqueRelated;
                        ambiguous=match.Kind==FavoriteProgress.Store.AnchorKind.Ambiguous;
                    } catch(IOException){}catch(UnauthorizedAccessException){}
                }
                _favorite.Text = exactSaved||related ? "★" : "☆";
                _favorite.AccessibleName = exactSaved ? "Gestisci pagina nei preferiti" :
                    related ? "Gestisci preferito collegato" : "Salva nei preferiti";
                _favorite.AccessibleDescription = exactSaved ? "Pagina salvata: apri il gestore dei preferiti" :
                    related ? "Pagina corrente non salvata separatamente: gestisci il preferito collegato o salva questa pagina" :
                    ambiguous ? "Più avanzamenti per questa serie, nessuno selezionato: salva questa pagina o apri Altri preferiti" :
                    "Salva la pagina HTTPS corrente";
                available = true;
            } catch (IOException) {
                // Storage unavailable: never imply the page is or is not saved.
            } catch (UnauthorizedAccessException) { }
        }
        if (!available) {
            _favorite.Text = "☆";
            _favorite.AccessibleName = "Salva nei preferiti";
            _favorite.AccessibleDescription = "Disponibile dopo il caricamento di una pagina HTTPS salvabile";
        }
        _favorite.Visible = !IsPublicAuditTab;
        _favorite.Enabled = _favorite.TabStop = available;
    }

    private void OpenFavorite()
    {
        if (!Visible || !_favorite.Enabled || FavoriteCandidate() is not { } page) return;
        var core=_view.CoreWebView2;
        var document=_lastTopLevelNavigation;
        bool Current()=>!IsDisposed&&!Disposing&&Visible&&ReferenceEquals(core,_view.CoreWebView2)&&
            _lastTopLevelNavigation==document&&FavoriteCandidate()==page;
        var manualDocument=_manualChapterDocument;
        bool ManualCurrent()=>Current()&&core is not null&&manualDocument is not null&&
            ReferenceEquals(manualDocument,_manualChapterDocument)&&
            manualDocument.Current(_lastTopLevelNavigation,_address.Text,core.Source,_approvedOrigin,Visible,!IsPublicAuditTab);
        try {
            using var dialog=new BookmarkBubble(page,_favorite.RectangleToScreen(_favorite.ClientRectangle),Current,_readingDiagnostic.Summary,ManualCurrent);
            var choice=dialog.ShowDialog(this);
            if(dialog.ManualPointMarked){StopReading();_readingDiagnostic.Note(FavoriteProgress.Stage.OwnerMarkedAddress);}
            if(!Current()){RefreshFavorite();return;}
            if(dialog.OpenManager) {
                using var manager=new SavedSitesDialog();
                if(manager.ShowDialog(this)==DialogResult.OK&&manager.SelectedPage is {} selected&&Visible&&!IsDisposed&&!Disposing) {
                    OpenReadingBookmark(selected,manager.SelectedProgressAnchor);
                    return;
                }
            }
            if(choice==DialogResult.OK&&dialog.SelectedPage is {} destination) {
                OpenReadingBookmark(destination,dialog.SelectedProgressAnchor,dialog.SelectedProgressEntry);
                return;
            }
            if(Current()&&dialog.ActivatedCurrentProgress is {} grant) {
                StopReading();
                _readingDiagnostic.Start(FavoriteProgress.Stage.AttachRequested);
                try {
                    var store=ProgressStore();
                    if(store.Get(grant.Original)==grant) {
                        var reading=new FavoriteProgress.Session(store,grant,_readingDiagnostic);
                        if(reading.AttachExplicitCurrent(page,
                            string.Equals(_completedDocument,page,StringComparison.Ordinal)))_reading=reading;
                    } else _readingDiagnostic.Reject(FavoriteProgress.Stage.ConsentChanged);
                }catch(IOException){_readingDiagnostic.Reject(FavoriteProgress.Stage.StorageUnavailable);}
                 catch(UnauthorizedAccessException){_readingDiagnostic.Reject(FavoriteProgress.Stage.StorageUnavailable);}
            }
        }catch(IOException){_status.Text="Preferiti locali non disponibili.";}
         catch(UnauthorizedAccessException){_status.Text="Preferiti locali non disponibili.";}
        RefreshFavorite();
    }

    private void RefreshHome()
    {
        if (IsPublicAuditTab || !_isBlank) return;
        foreach (var old in _shortcuts.Controls.Cast<Control>().ToArray()) old.Dispose();
        IReadOnlyList<(string Original,string? Name)> pages=[];
        try {
            var catalog=new FavoriteCatalog(WindowsAppData.PathFor("saved-sites-v1.txt"),WindowsAppData.PathFor("favorite-labels-v1"),WindowsAppData.PathFor("favorite-progress-v1.json"));
            pages=catalog.HomeEntries();
        } catch (IOException) {
            // The browser remains usable if its local favorites cannot be read.
        } catch (UnauthorizedAccessException) { }
        foreach (var item in pages) {
            string page=item.Original;
            var uri = new Uri(page);
            var label = uri.IdnHost + (uri.AbsolutePath == "/" ? "" : uri.AbsolutePath);
            if(item.Name is {} name)label=name+" · "+uri.IdnHost;
            label=BookmarkNames.CropTileLabel(label);
            var tile = new Button {
                Text = label, UseMnemonic=false, AccessibleName = "Apri preferito: " + label, AccessibleDescription=page,
                AutoSize = true, MinimumSize = new(108, 38), Enabled = _open.Enabled
            };
            tile.Click += (_, _) => {
                if (!_isBlank || !_open.Enabled || !Visible) return;
                string destination=page;string? anchor=null;
                try {
                    if(ProgressStore().Get(page) is {} state){destination=state.Last;anchor=state.Original;}
                }catch(IOException){}catch(UnauthorizedAccessException){}
                OpenReadingBookmark(destination,anchor);
            };
            _shortcuts.Controls.Add(tile);
        }
        if (_shortcuts.Controls.Count == 0)
            _shortcuts.Controls.Add(new Label { Text = "Nessun preferito salvato.", AutoSize = true });
    }

    private void OpenExplicitBookmarkWhenVisible()
    {
        if (IsPublicAuditTab || !Visible || !_open.Enabled || _selectedPage is not { } page) return;
        _selectedPage = null;
        var anchor=_selectedProgressAnchor;_selectedProgressAnchor=null;
        OpenReadingBookmark(page,anchor);
    }

    private static FavoriteProgress.Store ProgressStore()=>new(
        WindowsAppData.PathFor("saved-sites-v1.txt"),WindowsAppData.PathFor("favorite-progress-v1.json"));
    private void StopReading(FavoriteProgress.Stage reason=FavoriteProgress.Stage.NativeNavigation)
    {
        _reading?.Revoke(reason);_reading=null;
        if(!IsDisposed&&!Disposing){_readingAction.Visible=false;_readingActionTimer.Stop();}
    }
    private void RefreshReadingAction()
    {
        if(IsDisposed||Disposing||IsPublicAuditTab)return;
        bool available=_reading is {} reading&&_view.CoreWebView2 is {} core&&
            HasApprovedDocument(core)&&reading.CanVerifyRoute(_address.Text,core.Source,Visible);
        _readingAction.Visible=available;
        if(available)_readingActionTimer.Start();else _readingActionTimer.Stop();
    }
    private void VerifyReadingChapter()
    {
        if(IsDisposed||Disposing||IsPublicAuditTab||!Visible||!_readingAction.Visible||
            _reading is not {} reading||_view.CoreWebView2 is not {} core||!HasApprovedDocument(core)||
            !reading.AuthorizeRouteVerification(_address.Text,core.Source,Visible)) {
            StopReading(FavoriteProgress.Stage.SourceMismatch);return;
        }
        // Exactly one native reload of the already displayed adjacent chapter.
        // No address navigation, origin consent, renderer input or network
        // request is authorized by the route or by rendering the button.
        _readingAction.Visible=false;_readingActionTimer.Stop();
        try {core.Reload();}
        catch {StopReading();_status.Text="Impossibile verificare il capitolo.";}
    }
    private void OpenReadingBookmark(string page,string? anchor,FavoriteProgress.Entry? expected=null)
    {
        StopReading();
        if(anchor is not null&&!IsPublicAuditTab) {
            _readingDiagnostic.Start(FavoriteProgress.Stage.ResumeRequested);
            try {
                var store=ProgressStore();
                if(store.Get(anchor) is {} state&&state.Last==page&&(expected is null||state==expected))
                    _reading=new(store,state,_readingDiagnostic);
                else _readingDiagnostic.Reject(FavoriteProgress.Stage.ConsentChanged);
            }catch(IOException){_readingDiagnostic.Reject(FavoriteProgress.Stage.StorageUnavailable);}
             catch(UnauthorizedAccessException){_readingDiagnostic.Reject(FavoriteProgress.Stage.StorageUnavailable);}
        }
        // A stale resume never obtains either a reading lease or a silent
        // fallback navigation. The owner can choose the original explicitly.
        if(anchor is not null&&_reading is null){_status.Text="Avanzamento cambiato. Riapri i siti salvati.";return;}
        _address.Text=page;
        OpenAddress(readingStart:_reading is not null);
    }

    private void UpdatePageTitle(CoreWebView2 core)
    {
        if (IsDisposed || Disposing || !HasApprovedDocument(core)) return;
        var title = string.Concat((core.DocumentTitle ?? "").Take(48).Select(ch => char.IsControl(ch) ||
            char.GetUnicodeCategory(ch) == System.Globalization.UnicodeCategory.Format ? ' ' : ch)).Trim();
        TitleChanged?.Invoke(title.Length == 0 ? "Pagina HTTPS" : title);
    }

    private bool HasApprovedDocument(CoreWebView2 core) =>
        _approvedOrigin is not null && BrowserAddress.TryAddress(core.Source, out Uri? uri) &&
        BrowserAddress.Origin(uri!) == _approvedOrigin;

    private void UpdateNavigationButtons(CoreWebView2 core)
    {
        bool approved = !IsPublicAuditTab && HasApprovedDocument(core);
        _back.Enabled = approved && core.CanGoBack;
        _forward.Enabled = approved && core.CanGoForward;
        _reload.Enabled = approved;
    }

    private void BeginNativeHistory(CoreWebView2 core,Action navigate,bool backOrForward=false)
    {
        // A deliberate Back/Forward/Reload is a native navigation choice,
        // not an unsolicited page route. Abandon any earlier unsubmitted
        // text (including a cleared address) before the operation starts.
        if (IsPublicAuditTab || !HasApprovedDocument(core)) return;
        SetNavigatedAddress(core.Source);
        _ownerHistory.Cancel();
        if(backOrForward&&Visible) _ownerHistory.Arm(core.Source,_approvedOrigin,Environment.TickCount64);
        try { navigate(); }
        catch { _ownerHistory.Cancel(); throw; }
    }

    private void GuardNavigate(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        // A same-target child request is ambiguous for the opt-in GET receipt.
        _reading?.Child(e.Uri);
        // Keep the existing network guard but do not report the frame's
        // rejection as a main-page failure.
        if (BrowserAddress.NavigationDenial(e.Uri, _approvedOrigin, e.IsRedirected) is not null)
            e.Cancel = true;
    }
    private bool IsCurrentOffer(CoreWebView2 core, ExternalOffer offer) =>
        !IsDisposed && !Disposing && Visible && ReferenceEquals(_externalOffer, offer) &&
        string.Equals(offer.Source, _ordinaryLinkDocument, StringComparison.Ordinal) &&
        string.Equals(offer.Source, core.Source, StringComparison.Ordinal) &&
        string.Equals(offer.Source, _address.Text, StringComparison.Ordinal) &&
        HasApprovedDocument(core);

    private void ConfirmExternalLink(CoreWebView2 core, ExternalOffer offer)
    {
        if (_confirmingExternal) return;
        if (!IsCurrentOffer(core, offer) || FindForm() is not { } owner ||
            owner.IsDisposed || owner.Disposing || Form.ActiveForm != owner) {
            if (ReferenceEquals(_externalOffer, offer)) _externalOffer = null;
            return;
        }
        _confirmingExternal = true;
        try {
            // The navigation may have been initiated by page script during a
            // gesture. Never claim this proves the selected anchor's identity.
            var choice = MessageBox.Show(owner,
                "La pagina propone questo indirizzo HTTPS. Aprirlo in una nuova scheda?\n\n" +
                    offer.Destination,
                "Apri link verso un altro sito", MessageBoxButtons.YesNo,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if (choice == DialogResult.Yes && IsCurrentOffer(core, offer) &&
                BrowserAddress.DirectLinkProposal(offer.Source, offer.Destination,
                    _approvedOrigin, true, false, true) == offer.Destination) {
                // The original document is still approved and visible. Restore
                // its status before the new tab takes focus.
                _status.Text = "Pagina HTTPS";
                // A new isolated navigation, without passing a popup window,
                // renderer referrer, or broad approval to the existing tab.
                OpenConfirmedPage?.Invoke(offer.Destination);
            } else if (IsCurrentOffer(core, offer)) {
                _status.Text = "Pagina HTTPS";
            }
        } finally {
            if (ReferenceEquals(_externalOffer, offer)) _externalOffer = null;
            _confirmingExternal = false;
            // Do not display back-to-back renderer-triggered prompts.
            _nextExternalPrompt = Environment.TickCount64 + 750;
        }
    }

    private bool IsCurrentRedirectOffer(ExplicitRedirectNavigation.Offer offer) =>
        !IsDisposed && !Disposing && Visible &&
        _lastTopLevelNavigation == offer.NavigationId &&
        _redirectNavigation.IsCurrent(offer, _address.Text, _approvedOrigin);

    private void ConfirmRedirect(ExplicitRedirectNavigation.Offer offer)
    {
        if (_confirmingRedirect) return;
        if (_confirmingExternal || !IsCurrentRedirectOffer(offer) || FindForm() is not { } owner ||
            owner.IsDisposed || owner.Disposing || Form.ActiveForm != owner) {
            _redirectNavigation.Discard(offer);
            return;
        }
        _confirmingRedirect = true;
        try {
            var choice = MessageBox.Show(owner,
                "Il sito ha proposto un reindirizzamento verso questo indirizzo HTTPS. Aprirlo direttamente?\n\n" +
                    offer.Destination,
                "Apri destinazione del reindirizzamento", MessageBoxButtons.YesNo,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if (choice == DialogResult.Yes && IsCurrentRedirectOffer(offer)) {
                _redirectNavigation.Discard(offer);
                _address.Text = offer.Destination;
                // The exact approved destination is a fresh top-level
                // navigation; never offer another hop in the same chain.
                OpenAddress(allowRedirectOffer: false);
            }
        } finally {
            _redirectNavigation.Discard(offer);
            _confirmingRedirect = false;
            _nextExternalPrompt = Environment.TickCount64 + 750;
        }
    }

    private void SetNavigatedAddress(string address, bool preserveDraft = false)
    {
        ApplyDisplayedAddress(_addressDisplay.SetNavigatedAddress(_address.Text, address, preserveDraft));
    }

    private void ApplyDisplayedAddress(string shown)
    {
        if (string.Equals(shown, _address.Text, StringComparison.Ordinal)) return;
        // Source and completion callbacks own presentation, not user editing.
        // TextChanged still invalidates consent and refreshes the favorite UI.
        _applyingNavigatedAddress = true;
        try { _address.Text = shown; }
        finally { _applyingNavigatedAddress = false; }
    }

    private static bool VerifiedPublicProfile(CoreWebView2 core) {
        try { return NexusGitHubFile.IsIsolatedProfile(core.Profile.ProfileName,core.Profile.IsInPrivateModeEnabled); }
        catch { return false; }
    }

    private void ShowPublicFileReady() {
        if (PendingGitHubFileRequest() is not { } request ||
            NexusGitHubFile.ParseApi(request.ApiUrl)!=request ||
            !BrowserAddress.TrySubmit(request.ApiUrl,out var uri) || uri?.AbsoluteUri!=request.ApiUrl) return;
        _address.Text=request.ApiUrl;
        _clear.Enabled=false;
        _status.Text="Scheda pubblica isolata pronta. Apri Nexus e conferma file e destinatario prima di navigare.";
        TitleChanged?.Invoke("Audit pubblico da confermare");
    }

    private void OpenAddress(bool allowRedirectOffer = true,bool publicAuditStart=false,bool readingStart=false)
    {
        if (IsPublicAuditTab && (!publicAuditStart || _publicCapture?.CanContinue()!=true || !_publicProfileReady || _publicNavigationSent ||
            _publicFileRequest?.ApiUrl!=_address.Text)) return;
        if (_view.CoreWebView2 is null || !BrowserAddress.TrySubmit(_address.Text, out Uri? uri)) {
            _status.Text = "Inserisci un indirizzo HTTPS valido o un testo da cercare."; return;
        }
        if(!readingStart)StopReading();
        _completedDocument = null;
        _ordinaryLinkDocument=null;
        _ownerHistory.Cancel();
        _externalOffer = null;
        _reopenCandidate = null;
        _favoriteDocument = null;
        _manualChapterDocument=null;
        RefreshFavorite();
        _lastTopLevelNavigation = null;
        _addressDisplay.BeginDocument();
        _navigationStatus.Reset();
        _redirectNavigation.Reset();
        var nextOrigin=BrowserAddress.Origin(uri!);
        if(!string.Equals(_approvedOrigin,nextOrigin,StringComparison.Ordinal)) {
            _nexusRecipientOriginEpoch=new();
            _normalDocument.Reset(forgetKnown:true);
        } else _normalDocument.Reset();
        _approvedOrigin=nextOrigin;
        SetNavigatedAddress(uri!.AbsoluteUri);
        _isBlank = false;
        _home.Visible = false;
        TitleChanged?.Invoke("Caricamento…");
        if (!IsPublicAuditTab) _status.Text="Caricamento pagina HTTPS…";
        if (allowRedirectOffer) _redirectNavigation.BeginExplicit(uri!.AbsoluteUri);
        if (IsPublicAuditTab) _publicNavigationSent=true;
        _view.CoreWebView2.Navigate(uri!.AbsoluteUri);
    }

}
