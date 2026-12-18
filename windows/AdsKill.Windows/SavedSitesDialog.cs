using System.Windows.Forms;

namespace AdsKill.Windows;

internal sealed class SavedSitesDialog : Form
{
    internal SavedSitesDialog()
    {
        Text = "Siti salvati";
        Width = 568; Height = 430;
        StartPosition = FormStartPosition.CenterParent;
        var root = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new(12) };
        Controls.Add(root);
        root.Controls.Add(new Label { Text = "Salva solo la home HTTPS. Copia l'indirizzo e aprilo nel tuo browser.", Width = 520 });
        var input = new TextBox { Width = 515, PlaceholderText = "https://esempio.it/" };
        var list = new ListBox { Width = 515, Height = 225 };
        var status = new Label { Width = 520 };
        root.Controls.Add(input); root.Controls.Add(list);
        var bar = new FlowLayoutPanel { Width = 515, Height = 40 };
        root.Controls.Add(bar); root.Controls.Add(status);
        var sites = new SavedSites(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AdsKill", "saved-sites-v1.txt"));
        void Run(Action operation) {
            try { operation(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.ExternalException) {
                status.Text = "Operazione locale non riuscita.";
            }
        }
        void Reload() { list.Items.Clear(); list.Items.AddRange(sites.Read().Cast<object>().ToArray()); }
        void Add(string caption, Action action) {
            var b = new Button { Text = caption, AutoSize = true };
            b.Click += (_,_) => Run(action);
            bar.Controls.Add(b);
        }
        Add("Salva sito", () => { status.Text = sites.Save(input.Text) ? "Home salvata." : "Indirizzo non valido, già salvato o elenco pieno."; Reload(); });
        Add("Copia indirizzo", () => { if (list.SelectedItem is string home) { Clipboard.SetText(home); status.Text = "Indirizzo copiato."; } });
        Add("Rimuovi sito", () => { if (list.SelectedItem is string home && sites.Remove(home)) { Reload(); status.Text = "Sito rimosso."; } });
        Run(Reload);
    }
}
