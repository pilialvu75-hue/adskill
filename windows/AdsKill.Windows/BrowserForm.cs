using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace AdsKill.Windows;

internal sealed class BrowserForm : Form
{
    private readonly WebView2 _view = new() { Dock = DockStyle.Fill };
    private readonly TextBox _address = new() { Dock = DockStyle.Fill, PlaceholderText = "https://esempio.it/" };
    private readonly Button _open = new() { Text = "Apri", Enabled = false, Dock = DockStyle.Right };
    private readonly Label _status = new() { Text = "Avvio browser…", Dock = DockStyle.Bottom, Height = 26 };
    private string? _approvedOrigin;

    internal BrowserForm()
    {
        if (HostsElevation.IsElevated()) throw new InvalidOperationException("Il browser non può essere eseguito come amministratore.");
        Text = "ADS Kill — Navigazione HTTPS";
        Width = 1050; Height = 750;
        var bar = new Panel { Dock = DockStyle.Top, Height = 36 };
        bar.Controls.Add(_address);
        bar.Controls.Add(_open);
        Controls.Add(_view); Controls.Add(_status); Controls.Add(bar);
        _open.Click += (_, _) => OpenAddress();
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
                folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AdsKill", "browser-profile");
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
            core.NavigationCompleted += (_, e) => {
                _status.Text = e.IsSuccess ? "Pagina HTTPS" : "Navigazione non completata.";
                if (e.IsSuccess && BrowserAddress.TryAddress(core.Source, out Uri? uri) && BrowserAddress.Origin(uri!) == _approvedOrigin)
                    _address.Text = core.Source;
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
    private static bool IsDisposableSmoke => Environment.UserName.StartsWith("AdsKillQA", StringComparison.Ordinal) &&
        File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDocuments), Environment.UserName, "result.txt"));
    private static void SmokeLog(string line)
    {
        if (IsDisposableSmoke) File.AppendAllText(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDocuments), Environment.UserName, "result.txt"), line + Environment.NewLine);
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
            string reply = await core.ExecuteScriptAsync("typeof window.chrome?.webview?.postMessage");
            if (reply != "\"undefined\"") {
                // In some releases an exposed function rejects rather than disappearing.
                string rejected = await core.ExecuteScriptAsync(
                    "(() => { try { window.chrome.webview.postMessage('synthetic-fixture'); return false; } catch (_) { return true; } })()");
                if (rejected != "true") throw new InvalidOperationException("PAGE_WEB_MESSAGE_ACCEPTED");
            }
            Record("HOST_BRIDGE_BLOCKED");
            await core.ExecuteScriptAsync("document.querySelector('#local').click()");
            await WaitDocument("/two");
            core.GoBack();
            await WaitDocument("/one");
            core.GoForward();
            await WaitDocument("/two");
            core.Reload();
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
