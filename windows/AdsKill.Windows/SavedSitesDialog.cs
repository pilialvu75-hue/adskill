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
        FavoriteCatalog catalog;
        try {
            string favorites=WindowsAppData.PathFor("saved-sites-v1.txt");
            catalog=new FavoriteCatalog(favorites,WindowsAppData.PathFor("favorite-labels-v1"),
                WindowsAppData.PathFor("favorite-progress-v1.json"));
        } catch(IOException) {
            root.Controls.Add(new Label {Text="Profilo Windows non disponibile.",AutoSize=true});return;
        }
        // Exact bookmark first, otherwise only one opted-in same-series item.
        string? candidate=current;
        try {if(current is not null)candidate=catalog.Resolve(current).Original;}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) { }
        var input = new TextBox {
            Width = 515, PlaceholderText = "https://esempio.it/articolo",
            AccessibleName = "Indirizzo del preferito", Text = candidate ?? "", ReadOnly = candidate is not null
        };
        var list = new ListBox { Width = 515, Height = 225, HorizontalScrollbar=true };
        IReadOnlyList<FavoriteCatalog.Snapshot> pages=[];
        FavoriteCatalog.Snapshot? SelectedEntry(){int index=list.SelectedIndex;return index>=0&&index<pages.Count?pages[index]:null;}
        string Display(FavoriteCatalog.Snapshot saved)=>saved.Name is {} name?name+" — "+saved.Original:saved.Original;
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
        var readingStatus=new Label{Width=515,Height=34,UseMnemonic=false};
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
            if(SelectedEntry() is not {} saved||!FavoriteProgress.Supported(saved.Original))return;
            try {
                if(!catalog.TryProgress(saved,out var state)){readingStatus.Text="Il preferito è cambiato. Riapri l'elenco.";return;}
                remember.Enabled=true;
                if(state is null) {readingStatus.Text="Avanzamento capitoli disattivato.";return;}
                remember.Text="Disattiva avanzamento";resume.Enabled=reset.Enabled=originalButton.Enabled=true;
                readingStatus.Text=(state.Manual?"Indirizzo segnato a mano: ":"Avanzamento locale: ")+new Uri(state.Last).AbsolutePath.Split('/').Where(x=>x.Length!=0).Last()+
                    ". Indirizzo originale invariato.";
            } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
                readingStatus.Text="Avanzamento locale non disponibile.";
            }
        }
        void Reload(string? select=null) {
            list.Items.Clear();
            pages=catalog.ReadEntries();
            list.Items.AddRange(pages.Select(page=>(object)Display(page)).ToArray());
            var target=select??candidate;
            if (target is not null) list.SelectedIndex = Array.FindIndex(pages.ToArray(),item=>item.Original==target);
            RefreshReading();
        }
        list.SelectedIndexChanged+=(_,_)=>RefreshReading();
        bool Confirm(string message)=>MessageBox.Show(this,message,"Avanzamento lettura",
            MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes;
        void Stale(){status.Text="Il preferito è cambiato. Selezionalo di nuovo.";Reload();}
        void OpenSelected(FavoriteCatalog.Snapshot saved,bool useProgress) {
            if(!catalog.TryProgress(saved,out var point)){Stale();return;}
            var state=useProgress?point:null;
            SelectedProgressAnchor=state?.Original;
            SelectedPage=SavedSites.Page(state?.Last??saved.Original);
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
            bool saved=page is not null&&catalog.SaveOrRename(page,null,"")==FavoriteCatalog.Result.Saved;
            status.Text=saved?"Pagina salvata.":"Indirizzo non valido, già salvato o elenco pieno.";
            Reload(saved?page:null);
        });
        if (current is null) Add("Apri pagina", () => {
            if (SelectedEntry() is {} saved) OpenSelected(saved,true);
        });
        originalButton.Click+=(_,_)=>Run(()=>{
            if(SelectedEntry() is {} saved)OpenSelected(saved,false);
        });
        Add("Copia indirizzo", () => {
            if(SelectedEntry() is not {} saved)return;
            if(!catalog.IsCurrent(saved)){Stale();return;}
            Clipboard.SetText(saved.Original);status.Text="Indirizzo copiato.";
        });
        Add("Rimuovi sito", () => {
            if(SelectedEntry() is not {} saved)return;
            var result=catalog.Remove(saved);
            if(result==FavoriteCatalog.Result.Removed){Reload();status.Text="Sito rimosso.";}
            else if(result==FavoriteCatalog.Result.Stale)Stale();
        });
        remember.Click+=(_,_)=>Run(()=>{
            if(SelectedEntry() is not {} saved||!FavoriteProgress.Supported(saved.Original))return;
            if(!catalog.TryProgress(saved,out var point)){Stale();return;}
            if(point is not null) {
                if(!Confirm("Disattivare il ricordo del capitolo per questo preferito? Il suo indirizzo originale resta salvato."))return;
                if(!catalog.ChangeProgress(saved,point,FavoriteCatalog.ProgressAction.Disable,out _)){Stale();return;}
                ActivatedCurrentAnchor=null;
            } else {
                if(!Confirm("Ricordare localmente l'avanzamento solo per questa serie e questo sito? Il preferito originale resta invariato. Si registra soltanto un capitolo successivo aperto deliberatamente e caricato con successo."))return;
                if(!catalog.ChangeProgress(saved,null,FavoriteCatalog.ProgressAction.Enable,out var state)){Stale();return;}
                if(state is not null&&current==state.Last)ActivatedCurrentAnchor=state.Original;
            }
            RefreshReading();
        });
        resume.Click+=(_,_)=>Run(()=>{
            if(SelectedEntry() is {} saved)OpenSelected(saved,true);
        });
        reset.Click+=(_,_)=>Run(()=>{
            if(SelectedEntry() is not {} saved)return;
            if(!catalog.TryProgress(saved,out var point)){Stale();return;}
            if(point is null||!Confirm("Azzera il punto di lettura e torna al capitolo originale? Il ricordo rimane attivo."))return;
            if(!catalog.ChangeProgress(saved,point,FavoriteCatalog.ProgressAction.Reset,out _)){Stale();return;}
            ActivatedCurrentAnchor=null;RefreshReading();
        });
        Run(()=>Reload());
        if (candidate is not null) {
            ActiveControl = list.SelectedIndex >= 0
                ? list
                : bar.Controls.OfType<Button>().First();
        }
    }
}
