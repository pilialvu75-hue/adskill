using System.Windows.Forms;

namespace AdsKill.Windows;

internal sealed class SavedSitesDialog : Form
{
    internal string? SelectedPage { get; private set; }
    internal string? SelectedProgressAnchor { get; private set; }
    internal string? ActivatedCurrentAnchor { get; private set; }

    internal SavedSitesDialog(string? currentPage = null)
    {
        Text = "Siti salvati";
        Width = 568; Height = 540;
        StartPosition = FormStartPosition.CenterParent;
        var root = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll=true, Padding = new(12) };
        Controls.Add(root);
        root.Controls.Add(new Label { Text = "Salva pagine HTTPS senza parametri o dati di accesso.", Width = 520 });
        var current = SavedSites.Page(currentPage);
        SavedSites sites;
        FavoriteProgress.Store progress;
        BookmarkNames labels;
        try {
            string favorites=WindowsAppData.PathFor("saved-sites-v1.txt");
            sites=new SavedSites(favorites);
            progress=new FavoriteProgress.Store(favorites,WindowsAppData.PathFor("favorite-progress-v1.json"));
            labels=new BookmarkNames(favorites,WindowsAppData.PathFor("favorite-labels-v1"));
        } catch(IOException) {
            root.Controls.Add(new Label {Text="Profilo Windows non disponibile.",AutoSize=true});return;
        }
        // Exact bookmark first, otherwise only one opted-in same-series item.
        string? candidate=current;
        try {if(current is not null)candidate=progress.AnchorFor(current)??current;}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) { }
        var input = new TextBox {
            Width = 515, PlaceholderText = "https://esempio.it/articolo",
            AccessibleName = "Indirizzo del preferito", Text = candidate ?? "", ReadOnly = candidate is not null
        };
        var list = new ListBox { Width = 515, Height = 225, HorizontalScrollbar=true };
        List<string> pages=[];
        string? SelectedOriginal(){int index=list.SelectedIndex;return index>=0&&index<pages.Count?pages[index]:null;}
        string Display(string page) {
            try {if(labels.Get(page) is {} name)return name+" — "+page;}catch(IOException){}catch(UnauthorizedAccessException){}
            return page;
        }
        var status = new Label { Width = 520, Height=36 };
        root.Controls.Add(input); root.Controls.Add(list);
        var bar = new FlowLayoutPanel { Width = 515, Height = 40 };
        root.Controls.Add(bar);
        var reading = new FlowLayoutPanel {Width=515,Height=39};
        var remember=new Button{Text="Ricorda avanzamento",AutoSize=true,Enabled=false};
        var resume=new Button{Text="Riprendi lettura",AutoSize=true,Enabled=false};
        var reset=new Button{Text="Azzera avanzamento",AutoSize=true,Enabled=false};
        var originalButton=new Button{Text="Apri originale",AutoSize=true,Enabled=false};
        reading.Controls.AddRange([remember,resume,reset,originalButton]);
        root.Controls.Add(reading);
        var readingStatus=new Label{Width=515,Height=34,AccessibleName="Stato avanzamento lettura"};
        root.Controls.Add(readingStatus);root.Controls.Add(status);
        void Run(Action operation) {
            try { operation(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.ExternalException) {
                status.Text = "Operazione locale non riuscita.";
            }
        }
        void RefreshReading() {
            remember.Enabled=resume.Enabled=reset.Enabled=originalButton.Enabled=false;remember.Text="Ricorda avanzamento";
            readingStatus.Text="I preferiti normali non memorizzano avanzamento.";
            if(SelectedOriginal() is not string original||!FavoriteProgress.Supported(original))return;
            try {
                var state=progress.Get(original);
                remember.Enabled=true;
                if(state is null) {readingStatus.Text="Avanzamento capitoli disattivato.";return;}
                remember.Text="Disattiva avanzamento";resume.Enabled=reset.Enabled=originalButton.Enabled=true;
                readingStatus.Text="Avanzamento locale: "+new Uri(state.Last).AbsolutePath.Split('/').Where(x=>x.Length!=0).Last()+
                    ". Indirizzo originale invariato.";
            } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
                readingStatus.Text="Avanzamento locale non disponibile.";
            }
        }
        void Reload(string? select=null) {
            list.Items.Clear();
            pages=sites.Read();
            list.Items.AddRange(pages.Select(page=>(object)Display(page)).ToArray());
            var target=select??candidate;
            if (target is not null) list.SelectedIndex = pages.IndexOf(target);
            RefreshReading();
        }
        list.SelectedIndexChanged+=(_,_)=>RefreshReading();
        bool Confirm(string message)=>MessageBox.Show(this,message,"Avanzamento lettura",
            MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes;
        void OpenSelected(string original,bool useProgress) {
            var state=useProgress?progress.Get(original):null;
            SelectedProgressAnchor=state?.Original;
            SelectedPage=SavedSites.Page(state?.Last??original);
            if(SelectedPage is null){status.Text="Questa pagina non è apribile nella navigazione protetta.";return;}
            DialogResult=DialogResult.OK;
        }
        void Add(string caption, Action action) {
            var b = new Button { Text = caption, AutoSize = true };
            b.Click += (_,_) => Run(action);
            bar.Controls.Add(b);
        }
        Add("Salva sito", () => {
            var page=SavedSites.Page(input.Text);
            // A re-added original may never inherit an old progress grant.
            if(page is not null&&!sites.Read().Contains(page,StringComparer.Ordinal)){
                labels.Clear(page);progress.Disable(page);
            }
            bool saved=sites.Save(input.Text);
            status.Text=saved?"Pagina salvata.":"Indirizzo non valido, già salvato o elenco pieno.";
            Reload(saved?page:null);
        });
        if (current is null) Add("Apri pagina", () => {
            if (SelectedOriginal() is string page) OpenSelected(page,true);
        });
        originalButton.Click+=(_,_)=>Run(()=>{
            if(SelectedOriginal() is string page)OpenSelected(page,false);
        });
        Add("Copia indirizzo", () => { if (SelectedOriginal() is string page) { Clipboard.SetText(page); status.Text = "Indirizzo copiato."; } });
        Add("Rimuovi sito", () => {
            if(SelectedOriginal() is string page) {
                // Invalidate consent first; removal must not leave a reusable
                // reading identity behind if the exact URL is later re-added.
                progress.Disable(page);
                if(sites.Remove(page)){
                    Reload();labels.Clear(page);status.Text="Sito rimosso.";
                }
            }
        });
        remember.Click+=(_,_)=>Run(()=>{
            if(SelectedOriginal() is not string original||!FavoriteProgress.Supported(original))return;
            if(progress.Get(original) is not null) {
                if(!Confirm("Disattivare il ricordo del capitolo per questo preferito? Il suo indirizzo originale resta salvato."))return;
                progress.Disable(original);ActivatedCurrentAnchor=null;
            } else {
                if(!Confirm("Ricordare localmente l'avanzamento solo per questa serie e questo sito? Il preferito originale resta invariato. Si registra soltanto un capitolo successivo aperto deliberatamente e caricato con successo."))return;
                if(progress.Enable(original) is not {} state)return;
                if(current==state.Last)ActivatedCurrentAnchor=state.Original;
            }
            RefreshReading();
        });
        resume.Click+=(_,_)=>Run(()=>{
            if(SelectedOriginal() is string page&&progress.Get(page) is not null)OpenSelected(page,true);
        });
        reset.Click+=(_,_)=>Run(()=>{
            if(SelectedOriginal() is not string page||progress.Get(page) is null)return;
            if(!Confirm("Azzera il punto di lettura e torna al capitolo originale? Il ricordo rimane attivo."))return;
            progress.Reset(page);ActivatedCurrentAnchor=null;RefreshReading();
        });
        Run(()=>Reload());
        if (candidate is not null) {
            ActiveControl = list.SelectedIndex >= 0
                ? list
                : bar.Controls.OfType<Button>().First();
        }
    }
}
