using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace AdsKill.Windows;

internal sealed class BrowserForm : Form
{
    private readonly WebView2 _view = new() { Dock = DockStyle.Fill };
    private readonly TextBox _address = new() { Dock = DockStyle.Fill, PlaceholderText = "https://esempio.it/" };
    private readonly Button _open = new() { Text = "Apri", Enabled = false, AutoSize = true };
    private readonly Button _back = new() { Text = "‹", AccessibleName = "Indietro", Enabled = false, AutoSize = true };
    private readonly Button _forward = new() { Text = "›", AccessibleName = "Avanti", Enabled = false, AutoSize = true };
    private readonly Button _reload = new() { Text = "↻", AccessibleName = "Ricarica", Enabled = false, AutoSize = true };
    private readonly Label _status = new() { Text = "Avvio browser…", Dock = DockStyle.Bottom, Height = 26 };
    private string? _approvedOrigin;

    internal BrowserForm()
    {
        if (HostsElevation.IsElevated()) throw new InvalidOperationException("Il browser non può essere eseguito come amministratore.");
        Text = "ADS Kill — Navigazione HTTPS";
        Width = 1050; Height = 750;
        var bar = new TableLayoutPanel { Dock = DockStyle.Top, Height = 36, ColumnCount = 5, RowCount = 1 };
        for (int i = 0; i < 5; i++)
            bar.ColumnStyles.Add(i == 3 ? new ColumnStyle(SizeType.Percent, 100) : new ColumnStyle(SizeType.AutoSize));
        bar.Controls.Add(_back, 0, 0);
        bar.Controls.Add(_forward, 1, 0);
        bar.Controls.Add(_reload, 2, 0);
        bar.Controls.Add(_address, 3, 0);
        bar.Controls.Add(_open, 4, 0);
        Controls.Add(_view); Controls.Add(_status); Controls.Add(bar);
        _open.Click += (_, _) => OpenAddress();
        _back.Click += (_, _) => { if (_view.CoreWebView2 is { CanGoBack: true } core) core.GoBack(); };
        _forward.Click += (_, _) => { if (_view.CoreWebView2 is { CanGoForward: true } core) core.GoForward(); };
        _reload.Click += (_, _) => { if (_view.CoreWebView2 is { } core && HasApprovedDocument(core)) core.Reload(); };
        _address.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter && _open.Enabled) { e.SuppressKeyPress = true; OpenAddress(); } };
        Shown += async (_, _) => await InitializeAsync();
    }

    private async Task InitializeAsync()
    {
#if ADSKILL_UI_SMOKE
        string stage = "runtime-version";
#endif
        try {
            var runtimeVersion = CoreWebView2Environment.GetAvailableBrowserVersionString();
#if ADSKILL_UI_SMOKE
            SmokeLog("EVERGREEN_RUNTIME=" + runtimeVersion);
#endif
            var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "AdsKill", "browser-profile");
#if ADSKILL_UI_SMOKE
            if (IsDisposableSmoke) {
                // Start-Process -Credential may leave environment variables from the runner.
                // Use only the registered profile of the synthetic account for this fixture.
                stage = "private-profile";
                var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (!System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(profile), @"^AdsKillQA[a-fA-F0-9]{8}$"))
                    throw new InvalidOperationException("Disposable account profile not resolved");
                folder = Path.Combine(profile, "AppData", "Local", "AdsKill", "browser-profile");
                Directory.CreateDirectory(folder);
                SmokeLog("WEBVIEW_PROFILE=" + folder);
            }
            stage = "environment";
            var options = new CoreWebView2EnvironmentOptions();
            if (IsDisposableSmoke)
                options.AdditionalBrowserArguments = "--host-resolver-rules=\"MAP browser-qa.example.test 127.0.0.1, MAP * ~NOTFOUND\" --no-proxy-server";
            var env = await CoreWebView2Environment.CreateAsync(userDataFolder: folder, options: options);
#else
            var env = await CoreWebView2Environment.CreateAsync(userDataFolder: folder);
#endif
            if (IsDisposed) return;
            #if ADSKILL_UI_SMOKE
            stage = "controller";
            #endif
            await _view.EnsureCoreWebView2Async(env);
            #if ADSKILL_UI_SMOKE
            stage = "settings/events";
            #endif
            if (IsDisposed) return;
            var core = _view.CoreWebView2;
            core.Settings.AreHostObjectsAllowed = false;
            core.Settings.IsWebMessageEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.IsPasswordAutosaveEnabled = false;
            core.Settings.IsGeneralAutofillEnabled = false;
            core.NavigationStarting += GuardNavigate;
            core.FrameNavigationStarting += GuardNavigate;
            core.NewWindowRequested += (_, e) => e.Handled = true;
            core.DownloadStarting += (_, e) => e.Cancel = true;
            core.LaunchingExternalUriScheme += (_, e) => e.Cancel = true;
            core.PermissionRequested += (_, e) => { e.State = CoreWebView2PermissionState.Deny; e.SavesInProfile = false; };
            core.HistoryChanged += (_, _) => UpdateNavigationButtons(core);
            core.NavigationCompleted += (_, e) => {
                _status.Text = e.IsSuccess ? "Pagina HTTPS" : "Navigazione non completata.";
                if (e.IsSuccess && BrowserAddress.TryAddress(core.Source, out Uri? uri) && BrowserAddress.Origin(uri!) == _approvedOrigin)
                    _address.Text = core.Source;
                UpdateNavigationButtons(core);
            };
            _status.Text = "HTTPS. Per aprire un altro sito, inseriscilo nella barra.";
            _open.Enabled = true;
        } catch (WebView2RuntimeNotFoundException) {
            if (!IsDisposed) _status.Text = "Microsoft Edge WebView2 Runtime non trovato.";
        } catch (Exception ex) {
#if ADSKILL_UI_SMOKE
            SmokeLog($"INIT_STAGE={stage} type={ex.GetType().Name} hr=0x{ex.HResult:X8}");
#endif
            if (!IsDisposed) _status.Text = "Impossibile inizializzare il browser WebView2.";
        }
    }

    private bool HasApprovedDocument(CoreWebView2 core) =>
        _approvedOrigin is not null && BrowserAddress.TryAddress(core.Source, out Uri? uri) &&
        BrowserAddress.Origin(uri!) == _approvedOrigin;

    private void UpdateNavigationButtons(CoreWebView2 core)
    {
        bool approved = HasApprovedDocument(core);
        _back.Enabled = approved && core.CanGoBack;
        _forward.Enabled = approved && core.CanGoForward;
        _reload.Enabled = approved;
    }

    private void GuardNavigate(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (!BrowserAddress.TryAddress(e.Uri, out Uri? uri) || BrowserAddress.Origin(uri!) != _approvedOrigin) {
            e.Cancel = true;
            _status.Text = "Indirizzo bloccato. Per cambiare sito, digita il suo URL HTTPS.";
        }
    }
    private void OpenAddress()
    {
        if (_view.CoreWebView2 is null || !BrowserAddress.TryAddress(_address.Text, out Uri? uri)) {
            _status.Text = "Inserisci un indirizzo valido HTTPS."; return;
        }
        _approvedOrigin = BrowserAddress.Origin(uri!);
        _view.CoreWebView2.Navigate(uri!.AbsoluteUri);
    }

#if ADSKILL_UI_SMOKE
    private static string? SmokeResultPath()
    {
        var directory = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
        var common = Path.TrimEndingDirectorySeparator(Environment.GetFolderPath(Environment.SpecialFolder.CommonDocuments));
        if (common.Length == 0 || !string.Equals(Path.GetDirectoryName(directory), common, StringComparison.OrdinalIgnoreCase) ||
            !System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(directory), @"^AdsKillQA[a-fA-F0-9]{8}$"))
            return null;
        var file = Path.Combine(directory, "result.txt");
        return File.Exists(file) ? file : null;
    }
    private static bool IsDisposableSmoke => SmokeResultPath() is not null;
    internal static void SmokeLog(string line)
    {
        if (SmokeResultPath() is { } path) File.AppendAllText(path, line + Environment.NewLine);
    }
    internal int SmokeResult { get; private set; } = 8;
    internal async Task RunSmokeAsync()
    {
        void Record(string line) => SmokeLog(line);
        const string home = "https://browser-qa.example.test";
        try {
            Record("NON_ELEVATED=" + !HostsElevation.IsElevated());
            Record("IDENTITY_SID=" + System.Security.Principal.WindowsIdentity.GetCurrent().User?.Value);
            Record("USERPROFILE=" + Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
            Record("SESSION=" + System.Diagnostics.Process.GetCurrentProcess().SessionId + " INTERACTIVE=" + Environment.UserInteractive);
            for (int i = 0; i < 80 && !_open.Enabled; i++) await Task.Delay(250);
            if (!_open.Enabled) throw new InvalidOperationException(_status.Text);
            var core = _view.CoreWebView2;
            if (core.Settings.AreHostObjectsAllowed || core.Settings.IsWebMessageEnabled) throw new InvalidOperationException("HOST_BRIDGE_ENABLED");
            async Task WaitDocument(string expected) {
                for (int i = 0; i < 50; i++) {
                    if (core.Source == home + expected &&
                        (await core.ExecuteScriptAsync("document.title")) == System.Text.Json.JsonSerializer.Serialize(expected))
                        return;
                    await Task.Delay(250);
                }
                throw new InvalidOperationException("Expected trusted TLS fixture document not observed");
            }
            _address.Text = home + "/one";
            _open.PerformClick();
            await WaitDocument("/one");
            Record("TOOLBAR_TLS_FIRST_OK");
            bool hostDelivery = false;
            EventHandler<CoreWebView2WebMessageReceivedEventArgs> observe = (_, _) => hostDelivery = true;
            core.WebMessageReceived += observe;
            try {
                // Older runtimes can retain a JavaScript stub. Read no message
                // content: test the native receiving event rather than a JS throw.
                await core.ExecuteScriptAsync(
                    "(() => { try { window.chrome?.webview?.postMessage('synthetic-fixture'); } catch (_) {} })()");
                await Task.Delay(750);
                if (hostDelivery) throw new InvalidOperationException("PAGE_WEB_MESSAGE_DELIVERED");
            } finally { core.WebMessageReceived -= observe; }
            Record("HOST_BRIDGE_BLOCKED");
            await core.ExecuteScriptAsync("document.querySelector('#local').click()");
            await WaitDocument("/two");
            if (!_back.Enabled) throw new InvalidOperationException("Toolbar Back unavailable");
            _back.PerformClick();
            await WaitDocument("/one");
            if (!_forward.Enabled) throw new InvalidOperationException("Toolbar Forward unavailable");
            _forward.PerformClick();
            await WaitDocument("/two");
            if (!_reload.Enabled) throw new InvalidOperationException("Toolbar Reload unavailable");
            _reload.PerformClick();
            await WaitDocument("/two");
            Record("NAV_BACK_FORWARD_RELOAD_OK");
            await core.ExecuteScriptAsync("document.querySelector('#cross').click()");
            for (int i = 0; i < 20 && !_status.Text.StartsWith("Indirizzo bloccato"); i++) await Task.Delay(100);
            if (core.Source != home + "/two" || !_status.Text.StartsWith("Indirizzo bloccato"))
                throw new InvalidOperationException("Cross-origin navigation not proven refused");
            Record("CROSS_ORIGIN_BLOCKED");
            SmokeResult = 0;
        } catch (Exception ex) { Record("FAIL " + ex.GetType().Name + ": " + ex.Message); }
        finally { Close(); }
    }
#endif
}
