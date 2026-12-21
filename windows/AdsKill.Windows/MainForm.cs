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
    private readonly Label _filterDiagnostic;
    private readonly Button _checkFiltering;
    private readonly Label _updateStatus;
    private readonly Button _checkUpdates;
    private readonly Button _downloadUpdate;
    private GithubReleaseUpdater.ReleaseInfo? _newRelease;
    private readonly CancellationTokenSource _updateCancel = new();
    private readonly System.Windows.Forms.Timer _timer;
    private bool _hostsBusy;

    internal string? PendingSavedPage { get; private set; }

    public MainForm(bool fromBrowser = false)
    {
        Text = "Ads Kill — Windows 0.2.3 beta 2";
        Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Width = 635;
        Height = 835;
        MinimumSize = new Size(580, 465);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(247, 250, 253);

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
                ForeColor = Color.FromArgb(25, 45, 67),
                Margin = new Padding(0, 5, 0, 7)
            };
            outer.Controls.Add(label);
            return label;
        }

        AddLabel("Ads Kill", 25, true, 49);
        AddLabel("Filtro HOSTS (30 domini) • Windows 11 x64 • beta 0.2.3-2", 11, false, 34);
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
                Close();
            } else {
                OpenBrowser(page);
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
        var setup = new Button { Text = "Apri pagina del Setup", Width = 247, Height = 42 };
        setup.Click += (_, _) => OpenSetupReleasePage();
        updatesRow.Controls.Add(setup);
        outer.Controls.Add(_downloadUpdate);
        _checkUpdates.Click += async (_, _) => await CheckUpdatesAsync();
        _downloadUpdate.Click += async (_, _) => await DownloadUpdateAsync();
        // Reopening settings never starts another update check. The elevated
        // standalone maintenance dashboard keeps its established behaviour.
        if (!fromBrowser) Shown += async (_, _) => await CheckUpdatesAsync();
        AddLabel((fromBrowser ? "Controllo delle versioni su richiesta; scaricamento su conferma "
            : "Controllo delle versioni all'avvio; scaricamento su conferma ")
            + "con verifica SHA-256 per lo ZIP portatile. Il pulsante Setup apre la pagina "
            + "GitHub nel browser. Il file Setup.exe si scarica e si avvia manualmente; "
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


    private void OpenBrowser(string? savedPage = null)
    {
        if (HostsElevation.IsElevated()) {
            MessageBox.Show(this, "Chiudi e riapri ADS Kill senza Esegui come amministratore.");
            return;
        }
        using var window = new BrowserForm(savedPage);
        window.ShowDialog(this);
    }

    private async Task CheckFilterAsync()
    {
        _checkFiltering.Enabled = false;
        _filterDiagnostic.Text = "Verifica in corso: risoluzione DNS Windows su 4 domini campione...";
        try
        {
            _filterDiagnostic.Text = await HostsDiagnostics.RunAsync(_updateCancel.Token);
        }
        catch (OperationCanceledException) { _filterDiagnostic.Text = "Verifica annullata."; }
        catch (Exception ex) { _filterDiagnostic.Text = "Verifica non riuscita: " + ex.Message; }
        finally { if (!IsDisposed && !Disposing) _checkFiltering.Enabled = true; }
    }

    private async Task CheckUpdatesAsync()
    {
        _checkUpdates.Enabled = false;
        _downloadUpdate.Enabled = false;
        _newRelease = null;
        _updateStatus.Text = "Controllo GitHub in corso...";
        try
        {
            _newRelease = await GithubReleaseUpdater.CheckAsync(_updateCancel.Token);
            if (_newRelease is null)
                _updateStatus.Text = "Nessuna nuova versione Windows verificabile.";
            else
            {
                _updateStatus.Text = "Disponibile: " + _newRelease.Tag;
                _downloadUpdate.Enabled = true;
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { _updateStatus.Text = "Controllo non riuscito: " + e.Message; }
        finally { if (!IsDisposed && !Disposing) _checkUpdates.Enabled = true; }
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
            _status.ForeColor = enabled ? Color.DarkGreen : Color.DarkRed;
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
