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
        try {
            _ = CoreWebView2Environment.GetAvailableBrowserVersionString();
            var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "AdsKill", "browser-profile");
            var env = await CoreWebView2Environment.CreateAsync(userDataFolder: folder);
            if (IsDisposed) return;
            await _view.EnsureCoreWebView2Async(env);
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
                if (e.IsSuccess && TryAddress(core.Source, out Uri? uri) && Origin(uri!) == _approvedOrigin)
                    _address.Text = core.Source;
            };
            _status.Text = "HTTPS. Per aprire un altro sito, inseriscilo nella barra.";
            _open.Enabled = true;
        } catch (WebView2RuntimeNotFoundException) {
            if (!IsDisposed) _status.Text = "Microsoft Edge WebView2 Runtime non trovato.";
        } catch (Exception) {
            if (!IsDisposed) _status.Text = "Impossibile inizializzare il browser WebView2.";
        }
    }

    internal static bool TryAddress(string? text, out Uri? url)
    {
        url = null;
        if (text is null || text.Length > 4096 || text.Any(c => char.IsControl(c) || c == (char)92)
            || !Uri.TryCreate(text.Trim(), UriKind.Absolute, out var u) || u.Fragment.Length != 0
            || u.UserInfo.Length != 0 || !u.IsDefaultPort || u.Scheme != "https"
            || SavedSites.Home(u.GetLeftPart(UriPartial.Authority)) is null) return false;
        url = u;
        return true;
    }

    private static string Origin(Uri u) => u.GetLeftPart(UriPartial.Authority);
    private void GuardNavigate(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (!TryAddress(e.Uri, out Uri? uri) || Origin(uri!) != _approvedOrigin) {
            e.Cancel = true;
            _status.Text = "Indirizzo bloccato. Per cambiare sito, digita il suo URL HTTPS.";
        }
    }
    private void OpenAddress()
    {
        if (_view.CoreWebView2 is null || !TryAddress(_address.Text, out Uri? uri)) {
            _status.Text = "Inserisci un indirizzo valido HTTPS."; return;
        }
        _approvedOrigin = Origin(uri!);
        _view.CoreWebView2.Navigate(uri!.AbsoluteUri);
    }
}
