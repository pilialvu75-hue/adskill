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
    private readonly string? _selectedPage;

    internal BrowserForm(string? selectedPage = null)
    {
        if (HostsElevation.IsElevated()) throw new InvalidOperationException("Il browser non può essere eseguito come amministratore.");
        _selectedPage = SavedSites.Page(selectedPage);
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
            core.HistoryChanged += (_, _) => UpdateNavigationButtons(core);
            core.NavigationCompleted += (_, e) => {
                _status.Text = e.IsSuccess ? "Pagina HTTPS" : "Navigazione non completata.";
                if (e.IsSuccess && BrowserAddress.TryAddress(core.Source, out Uri? uri) && BrowserAddress.Origin(uri!) == _approvedOrigin)
                    _address.Text = core.Source;
                UpdateNavigationButtons(core);
            };
            _status.Text = "HTTPS. Per aprire un altro sito, inseriscilo nella barra.";
            _open.Enabled = true;
            if (_selectedPage is not null) {
                _address.Text = _selectedPage;
                OpenAddress();
            }
        } catch (WebView2RuntimeNotFoundException) {
            if (!IsDisposed) _status.Text = "Microsoft Edge WebView2 Runtime non trovato.";
        } catch (Exception) {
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

}
