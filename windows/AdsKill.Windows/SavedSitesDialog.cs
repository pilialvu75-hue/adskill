using System.Windows.Forms;

namespace AdsKill.Windows;

internal sealed class SavedSitesDialog : Form
{
    internal string? SelectedPage { get; private set; }

    internal SavedSitesDialog(string? currentPage = null)
    {
        Text = "Siti salvati";
        Width = 568; Height = 430;
        StartPosition = FormStartPosition.CenterParent;
        var root = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new(12) };
        Controls.Add(root);
        root.Controls.Add(new Label { Text = "Salva pagine HTTPS senza parametri o dati di accesso.", Width = 520 });
        var candidate = SavedSites.Page(currentPage);
        var input = new TextBox {
            Width = 515, PlaceholderText = "https://esempio.it/articolo",
            AccessibleName = "Indirizzo del preferito", Text = candidate ?? "", ReadOnly = candidate is not null
        };
        var list = new ListBox { Width = 515, Height = 225 };
        var status = new Label { Width = 520 };
        root.Controls.Add(input); root.Controls.Add(list);
        var bar = new FlowLayoutPanel { Width = 515, Height = 40 };
        root.Controls.Add(bar); root.Controls.Add(status);
        SavedSites sites;
        try { sites = new SavedSites(WindowsAppData.PathFor("saved-sites-v1.txt")); }
        catch (IOException) { status.Text = "Profilo Windows non disponibile."; return; }
        void Run(Action operation) {
            try { operation(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.ExternalException) {
                status.Text = "Operazione locale non riuscita.";
            }
        }
        void Reload() {
            list.Items.Clear();
            list.Items.AddRange(sites.Read().Cast<object>().ToArray());
            if (candidate is not null) list.SelectedIndex = list.Items.IndexOf(candidate);
        }
        void Add(string caption, Action action) {
            var b = new Button { Text = caption, AutoSize = true };
            b.Click += (_,_) => Run(action);
            bar.Controls.Add(b);
        }
        Add("Salva sito", () => { status.Text = sites.Save(input.Text) ? "Pagina salvata." : "Indirizzo non valido, già salvato o elenco pieno."; Reload(); });
        if (candidate is null) Add("Apri pagina", () => {
            if (list.SelectedItem is not string page) return;
            SelectedPage = SavedSites.Page(page);
            if (SelectedPage is null) { status.Text = "Questa pagina non è apribile nella navigazione protetta."; return; }
            DialogResult = DialogResult.OK;
        });
        Add("Copia indirizzo", () => { if (list.SelectedItem is string page) { Clipboard.SetText(page); status.Text = "Indirizzo copiato."; } });
        Add("Rimuovi sito", () => { if (list.SelectedItem is string page && sites.Remove(page)) { Reload(); status.Text = "Sito rimosso."; } });
        Run(Reload);
        if (candidate is not null) {
            ActiveControl = list.SelectedIndex >= 0
                ? list
                : bar.Controls.OfType<Button>().First();
        }
    }
}
