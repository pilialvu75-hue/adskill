using System.Drawing;
using System.Windows.Forms;

namespace AdsKill.Windows;

public sealed class MainForm : Form
{
    private readonly Label _status;
    private readonly Label _rules;
    private readonly Label _message;
    private readonly Button _enable;
    private readonly Button _disable;
    private readonly Button _reward;
    private static readonly AdsDiagnosticReport DiagnosticHistory = new();
    private readonly Label _filterDiagnostic;
    private readonly Button _checkFiltering;
    private readonly Label _updateStatus;
    private readonly Button _checkUpdates;
    private readonly Button _downloadUpdate;
    private readonly Button _setupUpdate;
    private string? _downloadedSetup;
    private GithubReleaseUpdater.ReleaseInfo? _newRelease;
    private readonly CancellationTokenSource _updateCancel = new();
    private readonly System.Windows.Forms.Timer _timer;
    private bool _hostsBusy;

    internal string? PendingSavedPage { get; private set; }
    internal string? PendingSavedProgressAnchor { get; private set; }

    public MainForm(bool fromBrowser = false)
    {
        var versionLabel = GithubReleaseUpdater.DisplayVersion(Application.ProductVersion);
        Text = $"Ads Kill — Windows {versionLabel}";
        Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Width = 635;
        Height = 835;
        MinimumSize = new Size(580, 465);
        StartPosition = FormStartPosition.CenterScreen;

        var outer = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            Padding = new Padding(24)
        };
        Controls.Add(outer);

        Label AddLabel(string text, int size, bool bold = false, int height = 44)
        {
            var label = new Label
            {
                AutoSize = false,
                Width = 545,
                Height = height,
                Text = text,
                Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular),
                Margin = new Padding(0, 5, 0, 7)
            };
            outer.Controls.Add(label);
            return label;
        }

        AddLabel("Ads Kill", 25, true, 49);
        AddLabel($"Filtro HOSTS (30 domini) • Windows 11 x64 • {versionLabel}", 11, false, 34);
        _status = AddLabel("Verifica protezione...", 17, true, 39);
        _rules = AddLabel("Regole: " + HostsSections.Domains.Length + " domini", 11, false, 32);

        var buttons = new FlowLayoutPanel
        {
            Width = 545, Height = 52, FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false, Margin = new Padding(0, 8, 0, 8)
        };
        outer.Controls.Add(buttons);

        Button AddButton(string caption, int width)
        {
            var button = new Button
            {
                Text = caption,
                AutoSize = false,
                Width = width,
                Height = 42,
                FlatStyle = FlatStyle.System,
                Font = new Font("Segoe UI", 10)
            };
            buttons.Controls.Add(button);
            return button;
        }

        _enable = AddButton("Attiva blocco", 150);
        _disable = AddButton("Disattiva blocco", 158);
        _reward = AddButton("Ricompensa: 60 s", 175);
        _enable.Click += async (_, _) => await ChangeProtectionAsync(HostsCommand.Enable);
        _disable.Click += async (_, _) => await ChangeProtectionAsync(HostsCommand.Disable);
        _reward.Click += async (_, _) => await ChangeProtectionAsync(HostsCommand.Reward);

        _message = AddLabel("", 11, false, 73);
        AddLabel("VERIFICA REALE DEL FILTRO WINDOWS", 15, true, 35);
        _checkFiltering = new Button
        {
            Text = "Verifica regole HOSTS e DNS",
            Width = 282, Height = 42
        };
        outer.Controls.Add(_checkFiltering);
        _filterDiagnostic = AddLabel(
            "Il pulsante Protezione attiva conferma soltanto le regole HOSTS. " +
            "Non conferma il blocco di tutte le pubblicita, soprattutto dentro emulatori Android.",
            10, false, 128);
        _checkFiltering.Click += async (_, _) => await CheckFilterAsync();
        var exportDiagnostics = new Button { Text = "Diagnostica ADS Kill", Width = 282, Height = 42 };
        exportDiagnostics.Click += (_, _) => ExportDiagnostics();
        outer.Controls.Add(exportDiagnostics);
        AddLabel("WeWard in WEmulDroid/emulatore Android: il sistema Android puo ignorare " +
            "il file HOSTS del PC. Questa beta Windows NON filtra il traffico dentro " +
            "l'emulatore. Per testare WeWard li serve un blocco configurato nel sistema Android.",
            10, false, 110);
        var savedLinks = new Button { Text = "Siti salvati", Width = 172, Height = 38 };
        savedLinks.Click += (_, _) => {
            using var dialog = new SavedSitesDialog();
            if (dialog.ShowDialog(this) != DialogResult.OK || dialog.SelectedPage is not { } page) return;
            if (fromBrowser) {
                PendingSavedPage = page;
                PendingSavedProgressAnchor = dialog.SelectedProgressAnchor;
                Close();
            } else {
                OpenBrowser(page,dialog.SelectedProgressAnchor);
            }
        };
        outer.Controls.Add(savedLinks);
        if (fromBrowser) {
            var back = new Button { Text = "Torna al browser", Width = 172, Height = 38 };
            back.Click += (_, _) => Close();
            outer.Controls.Add(back);
        } else {
            var browser = new Button { Text = "Navigazione HTTPS", Width = 172, Height = 38 };
            browser.Click += (_, _) => OpenBrowser();
            outer.Controls.Add(browser);
        }

        AddLabel("AGGIORNAMENTI ADS KILL", 15, true, 35);
        _updateStatus = AddLabel(fromBrowser ? "Controllo aggiornamenti disponibile." :
            "Controllo automatico delle beta su GitHub...", 11, false, 45);
        var updatesRow = new FlowLayoutPanel {
            Width = 545, Height = 54, FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false
        };
        outer.Controls.Add(updatesRow);
        _checkUpdates = new Button { Text = "Controlla aggiornamenti",
            Width = 247, Height = 42 };
        _downloadUpdate = new Button { Text = "Scarica ZIP portatile",
            Width = 247, Height = 42, Enabled = false };
        updatesRow.Controls.Add(_checkUpdates);
        _setupUpdate = new Button { Text = "Apri pagina del Setup", Width = 247, Height = 42 };
        _setupUpdate.Click += async (_, _) => await PrepareOrInstallSetupAsync();
        updatesRow.Controls.Add(_setupUpdate);
        outer.Controls.Add(_downloadUpdate);
        _checkUpdates.Click += async (_, _) => await CheckUpdatesAsync();
        _downloadUpdate.Click += async (_, _) => await DownloadUpdateAsync();
        // Reopening settings never starts another update check. The elevated
        // standalone maintenance dashboard keeps its established behaviour.
        if (!fromBrowser) Shown += async (_, _) => await CheckUpdatesAsync();
        AddLabel((fromBrowser ? "Controllo delle versioni su richiesta; scaricamento su conferma "
            : "Controllo delle versioni all'avvio; scaricamento su conferma ")
            + "e verifica SHA-256. Preferisci il Setup per aggiornare la versione installata. "
            + "Lo ZIP è per la copia portatile. Il Setup si avvia solo su conferma; "
            + "non disattivare le protezioni di Windows.",
            10, false, 80);
        AddLabel("Nessuna VPN, driver, estensione browser o account richiesti.", 10, false, 37);
        AddLabel("Il filtro usa 0.0.0.0 e :: per domini pubblicitari espliciti. "
            + "Non elimina gli annunci incorporati nei video e può non funzionare con DNS sicuri o cache proprie.",
            10, false, 72);
        AddLabel("Le modifiche richiedono autorizzazione amministratore. "
            + "Ads Kill conserva il file HOSTS originale in C:\\ProgramData\\AdsKill\\backups. "
            + "Il pulsante Disattiva rimuove SOLO le proprie righe.",
            10, false, 78);

        _timer = new System.Windows.Forms.Timer { Interval = 1000 };
        _timer.Tick += (_, _) => RefreshState();
        _timer.Start();
        RefreshState();
    }


    private void OpenBrowser(string? savedPage = null,string? progressAnchor=null)
    {
        if (HostsElevation.IsElevated()) {
            MessageBox.Show(this, "Chiudi e riapri ADS Kill senza Esegui come amministratore.");
            return;
        }
        using var window = new BrowserForm(savedPage,progressAnchor);
        window.ShowDialog(this);
    }

    private async Task CheckFilterAsync()
    {
        _checkFiltering.Enabled = false;
        DiagnosticHistory.Add(new(AdsDiagnosticEventKind.HOSTS_CHECK_STARTED));
        _filterDiagnostic.Text = "Verifica in corso: risoluzione DNS Windows su 4 domini campione...";
        try
        {
            var result = await HostsDiagnostics.RunTypedAsync(_updateCancel.Token);
            DiagnosticHistory.Add(result.Event);
            _filterDiagnostic.Text = result.Display;
        }
        catch (OperationCanceledException) {
            DiagnosticHistory.Add(new(AdsDiagnosticEventKind.HOSTS_CANCELLED));
            _filterDiagnostic.Text = "Verifica annullata.";
        }
        catch (Exception ex) {
            DiagnosticHistory.Add(new(AdsDiagnosticEventKind.HOSTS_CHECK_FAILED));
            _filterDiagnostic.Text = "Verifica non riuscita: " + ex.Message;
        }
        finally { if (!IsDisposed && !Disposing) _checkFiltering.Enabled = true; }
    }

    private void ExportDiagnostics()
    {
        try
        {
            string report = DiagnosticHistory.Export(Application.ProductVersion, Guid.NewGuid());
            using var preview = new Form
            {
                Text = "Diagnostica ADS Kill", Width = 600, Height = 470,
                StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false
            };
            var notice = new Label
            {
                Text = "Anteprima del report. ADS Kill non lo invia: scegli tu dove salvarlo. Nessun URL, cronologia o ID dispositivo.",
                Dock = DockStyle.Top, Height = 65
            };
            var content = new TextBox
            {
                Text = report, Multiline = true, ReadOnly = true, WordWrap = true,
                ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill
            };
            var save = new Button { Text = "Salva report", DialogResult = DialogResult.OK, Width = 139 };
            var cancel = new Button { Text = "Annulla", DialogResult = DialogResult.Cancel, Width = 110 };
            var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 45 };
            actions.Controls.Add(save);
            actions.Controls.Add(cancel);
            preview.Controls.Add(content);
            preview.Controls.Add(notice);
            preview.Controls.Add(actions);
            preview.CancelButton = cancel;
            if (preview.ShowDialog(this) != DialogResult.OK) return;
            using var destination = new SaveFileDialog
            {
                FileName = "adskill-diagnostics.json", Filter = "JSON (*.json)|*.json",
                AddExtension = true, DefaultExt = "json", OverwritePrompt = true
            };
            if (destination.ShowDialog(this) != DialogResult.OK) return;
            File.WriteAllText(destination.FileName, report, new System.Text.UTF8Encoding(false));
            MessageBox.Show(this, "Report salvato nella destinazione scelta.", "Diagnostica ADS Kill");
        }
        catch (Exception)
        {
            MessageBox.Show(this, "Report non salvato. Esegui una verifica del filtro e riprova.", "Diagnostica ADS Kill");
        }
    }

    private async Task CheckUpdatesAsync()
    {
        _checkUpdates.Enabled = false;
        _downloadUpdate.Enabled = false;
        _newRelease = null;
        _downloadedSetup = null;
        _setupUpdate.Enabled = false;
        _updateStatus.Text = "Controllo GitHub in corso...";
        try
        {
            _newRelease = await GithubReleaseUpdater.CheckAsync(_updateCancel.Token);
            if (_newRelease is null)
                _updateStatus.Text = "Nessuna nuova versione Windows verificabile.";
            else
            {
                _updateStatus.Text = "Disponibile: " + _newRelease.Tag;
                _downloadUpdate.Enabled = _newRelease.Url is not null;
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { _updateStatus.Text = "Controllo non riuscito: " + e.Message; }
        finally {
            if (!IsDisposed && !Disposing) {
                _checkUpdates.Enabled = true;
                _setupUpdate.Enabled = true;
                UpdateSetupCaption();
            }
        }
    }

    private void UpdateSetupCaption() =>
        _setupUpdate.Text = _downloadedSetup is not null ? "Installa e riapri ADS Kill"
            : _newRelease?.Setup is not null ? "Scarica Setup" : "Apri pagina del Setup";

    private async Task PrepareOrInstallSetupAsync()
    {
        if (HostsElevation.IsElevated()) {
            MessageBox.Show(this, "Chiudi e riapri ADS Kill senza Esegui come amministratore.");
            return;
        }
        if (_newRelease?.Setup is not { } setup) {
            OpenSetupReleasePage();
            return;
        }
        if (_downloadedSetup is not null && MessageBox.Show(this,
                "Avviare il Setup verificato? Può chiederti di chiudere la versione installata. "
                    + "A installazione riuscita, lascia selezionato «Apri ADS Kill» e scegli «Fine».",
                "Installa ADS Kill", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;

        _checkUpdates.Enabled = _downloadUpdate.Enabled = _setupUpdate.Enabled = false;
        try {
            if (_downloadedSetup is null) {
                _updateStatus.Text = "Scaricamento e verifica del Setup...";
                _downloadedSetup = await GithubReleaseUpdater.DownloadSetupAsync(setup, _updateCancel.Token);
                _updateStatus.Text = "Setup verificato. Scegli «Installa e riapri ADS Kill».";
            } else {
                await GithubReleaseUpdater.LaunchVerifiedSetupAsync(setup, _downloadedSetup, _updateCancel.Token);
                _updateStatus.Text = "Prosegui nella finestra del Setup di Windows.";
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e) {
            _downloadedSetup = null;
            _updateStatus.Text = "Setup non avviato: " + e.Message;
            // Keep the manual official installer page available if verified
            // in-app download/execution failed or Windows blocked the file.
            if (!IsDisposed && !Disposing &&
                MessageBox.Show(this, "Aprire la pagina ufficiale del Setup nel browser? "
                    + "Non disattivare le protezioni di Windows.", "ADS Kill",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
                OpenSetupReleasePage();
        }
        finally {
            if (!IsDisposed && !Disposing) {
                _checkUpdates.Enabled = _setupUpdate.Enabled = true;
                _downloadUpdate.Enabled = _newRelease?.Url is not null;
                UpdateSetupCaption();
            }
        }
    }

    private void OpenSetupReleasePage()
    {
        // Never start the external browser from the elevated HOSTS dashboard.
        if (HostsElevation.IsElevated()) {
            MessageBox.Show(this, "Chiudi e riapri ADS Kill senza Esegui come amministratore.");
            return;
        }
        var page = GithubReleaseUpdater.GetSetupReleasePage(_newRelease?.Tag);
        if (page is null) {
            _updateStatus.Text = "Pagina del Setup non verificabile.";
            return;
        }
        try {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo {
                FileName = page.AbsoluteUri,
                UseShellExecute = true
            });
        }
        catch (System.ComponentModel.Win32Exception) {
            _updateStatus.Text = "Impossibile aprire la pagina del Setup nel browser.";
        }
    }

    private async Task DownloadUpdateAsync()
    {
        if (_newRelease is null) return;
        var release = _newRelease;
        if (MessageBox.Show(this,
            "Scaricare " + release.Tag + " da GitHub? La firma persistente non "
                + "è ancora configurata: l'installazione resterà manuale.",
            "Ads Kill — beta Windows", MessageBoxButtons.YesNo,
            MessageBoxIcon.Question) != DialogResult.Yes) return;
        _downloadUpdate.Enabled = false;
        _checkUpdates.Enabled = false;
        _setupUpdate.Enabled = false;
        try
        {
            _updateStatus.Text = "Scaricamento e verifica SHA-256...";
            var file = await GithubReleaseUpdater.DownloadAsync(release, _updateCancel.Token);
            _updateStatus.Text = "ZIP verificato in: " + file;
            MessageBox.Show(this, "Download verificato. Chiudi Ads Kill, estrai "
                + "lo ZIP e apri il nuovo AdsKill.Windows.exe.\n\n" + file,
                "Aggiornamento pronto", MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo {
                FileName = "explorer.exe",
                Arguments = "/select,\"" + file + "\"",
                UseShellExecute = true
            });
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { _updateStatus.Text = "Download non completato: " + e.Message; }
        finally
        {
            if (!IsDisposed && !Disposing) {
                _checkUpdates.Enabled = true;
                _downloadUpdate.Enabled = true;
                _setupUpdate.Enabled = true;
            }
        }
    }

    private async Task ChangeProtectionAsync(HostsCommand command)
    {
        if (_hostsBusy) return;
        _hostsBusy = true;
        RefreshState();
        _message.Text = command == HostsCommand.Reward
            ? "Conferma UAC. L'intervallo e il ripristino saranno gestiti dal processo HOSTS."
            : "Conferma UAC per modificare soltanto la sezione HOSTS di ADS Kill.";
        try {
            int exit = await HostsElevation.ApplyAsync(command);
            if (!IsDisposed) _message.Text = exit switch {
                0 => "Operazione completata.",
                3 => "Regole salvate; cache DNS non aggiornata. Riavvia il browser se necessario.",
                _ => "Operazione HOSTS non riuscita. Controlla lo stato prima di proseguire."
            };
        } catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) {
            if (!IsDisposed) _message.Text = "Autorizzazione annullata. Nessuna modifica applicata.";
        } catch (Exception) {
            if (!IsDisposed) _message.Text = "Impossibile avviare l'operazione HOSTS.";
        } finally {
            _hostsBusy = false;
            if (!IsDisposed) RefreshState();
        }
    }

    private void RefreshState()
    {
        try
        {
            bool enabled = HostsStore.IsProtected();
            _status.Text = enabled ? "● Regole HOSTS installate" : "○ Regole HOSTS disattivate";
            _status.ForeColor = BrowserAppearance.HighContrastAtStartup ? SystemColors.ControlText
                : BrowserAppearance.NativeDarkAtStartup
                    ? (enabled ? Color.LightGreen : Color.LightCoral)
                    : (enabled ? Color.DarkGreen : Color.DarkRed);
            _rules.Text = enabled
                ? HostsSections.Domains.Length + " domini pubblicitari nel file HOSTS"
                : "Regole Ads Kill non presenti nel file HOSTS";
            _enable.Enabled = !enabled && !_hostsBusy;
            _disable.Enabled = enabled && !_hostsBusy;
            _reward.Enabled = enabled && !_hostsBusy;
        }
        catch (Exception ex)
        {
            _status.Text = "Impossibile leggere il file HOSTS";
            _rules.Text = ex.Message;
            _enable.Enabled = false;
            _disable.Enabled = false;
            _reward.Enabled = false;
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _updateCancel.Cancel();
        _timer.Stop();
        base.OnFormClosing(e);
    }
}
