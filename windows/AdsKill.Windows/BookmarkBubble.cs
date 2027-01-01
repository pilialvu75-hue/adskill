using System.Drawing;
using System.Windows.Forms;

namespace AdsKill.Windows;

// Native compact editor anchored to the star. No DOM interaction or implicit
// save on open; closing/escape leaves the draft unchanged.
internal sealed class BookmarkBubble : Form
{
    internal string? SelectedPage {get;private set;}
    internal string? SelectedProgressAnchor {get;private set;}
    internal string? ActivatedCurrentAnchor {get;private set;}
    internal bool OpenManager {get;private set;}

    internal BookmarkBubble(string page, Rectangle anchor, Func<bool> current)
    {
        Text="Preferito";
        FormBorderStyle=FormBorderStyle.FixedToolWindow;
        ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;
        ClientSize=new(420,320);
        var root=new FlowLayoutPanel {Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,Padding=new(10)};
        Controls.Add(root);
        Label Line(string text,int height=22)=>new(){Text=text,Width=395,Height=height,AutoEllipsis=true};
        root.Controls.Add(Line("Nome"));
        var name=new TextBox{Width=390,MaxLength=BookmarkNames.MaxTitleChars,AccessibleName="Nome del preferito",PlaceholderText="Nome facoltativo"};
        root.Controls.Add(name);
        string files=WindowsAppData.PathFor("saved-sites-v1.txt");
        var favorites=new SavedSites(files);
        var progress=new FavoriteProgress.Store(files,WindowsAppData.PathFor("favorite-progress-v1.json"));
        var labels=new BookmarkNames(files,WindowsAppData.PathFor("favorite-labels-v1"));
        string original=page;
        try {original=progress.AnchorFor(page)??page;}catch(Exception e)when(e is IOException or UnauthorizedAccessException){}
        var url=Line(original,34);url.AccessibleName="Indirizzo originale del preferito";root.Controls.Add(url);
        var heading=Line("",22);root.Controls.Add(heading);
        var buttons=new FlowLayoutPanel{Width=395,Height=34,WrapContents=false};
        var readingButtons=new FlowLayoutPanel{Width=395,Height=72,WrapContents=true};
        var status=Line("",34);status.AccessibleName="Stato preferito";
        root.Controls.Add(buttons);root.Controls.Add(readingButtons);root.Controls.Add(status);
        Button Button(string text)=>new(){Text=text,AutoSize=true};
        var done=Button("Fine");var remove=Button("Rimuovi");var cancel=Button("Annulla");var more=Button("Altri preferiti");
        buttons.Controls.AddRange([done,remove,cancel,more]);
        var remember=Button("Ricorda avanzamento");var resume=Button("Riprendi lettura");
        var reset=Button("Azzera avanzamento");var openOriginal=Button("Apri originale");
        readingButtons.Controls.AddRange([remember,resume,reset,openOriginal]);
        AcceptButton=done;CancelButton=cancel;cancel.DialogResult=DialogResult.Cancel;
        bool StillCurrent()
        {
            if(current())return true;
            status.Text="La pagina è cambiata. Riapri la stellina.";
            done.Enabled=remove.Enabled=remember.Enabled=resume.Enabled=reset.Enabled=openOriginal.Enabled=false;
            return false;
        }
        void Run(Action action)
        {
            if(!StillCurrent())return;
            try {action();}
            catch(Exception e) when (e is IOException or UnauthorizedAccessException) {status.Text="Operazione locale non riuscita.";}
        }
        bool Exists()=>favorites.Read().Contains(original,StringComparer.Ordinal);
        void Refresh()
        {
            bool exists=Exists();
            var point=exists?progress.Get(original):null;
            heading.Text=!exists?"Nuovo preferito":point is null?"Preferito salvato":
                "Capitolo ricordato: "+new Uri(point.Last).AbsolutePath.TrimEnd('/').Split('/').Last();
            remove.Enabled=exists;remember.Enabled=exists&&FavoriteProgress.Supported(original);
            remember.Text=point is null?"Ricorda avanzamento":"Disattiva avanzamento";
            resume.Enabled=reset.Enabled=openOriginal.Enabled=point is not null;
            bool reader=FavoriteProgress.Supported(original)&&exists;
            readingButtons.Visible=reader;
            ClientSize=new(420,reader?320:240);Place();
        }
        bool Confirm(string message)=>MessageBox.Show(this,message,"Avanzamento lettura",
            MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes&&StillCurrent();
        void Open(bool usePoint)
        {
            if(!Exists())return;
            var point=usePoint?progress.Get(original):null;
            if(usePoint&&point is null)return;
            SelectedProgressAnchor=point?.Original;SelectedPage=point?.Last??original;
            DialogResult=DialogResult.OK;
        }
        done.Click+=(_,_)=>Run(()=>{
            var desired=BookmarkNames.Normalize(name.Text);
            if(desired is null){status.Text="Nome non valido (massimo 120 caratteri).";return;}
            if(!Exists()) {
                // A stale resolved anchor cannot become a new bookmark from
                // another chapter. Only the exact visible page may be saved.
                if(original!=page){status.Text="Preferito cambiato. Riapri la stellina.";return;}
                labels.Clear(original);
                progress.Disable(original);
                if(!favorites.Save(original)){status.Text="Indirizzo non valido o elenco pieno.";return;}
            }
            if(!labels.Set(original,desired)){status.Text="Nome non conservato.";return;}
            DialogResult=DialogResult.OK;
        });
        remove.Click+=(_,_)=>Run(()=>{
            if(!Exists())return;
            progress.Disable(original);
            if(!favorites.Remove(original))return;
            ActivatedCurrentAnchor=null;
            // Delete only the label for this exact immutable address.
            try {labels.Clear(original);}catch(Exception e)when(e is IOException or UnauthorizedAccessException) {
                status.Text="Preferito rimosso; nome locale non eliminabile.";Refresh();return;
            }
            DialogResult=DialogResult.OK;
        });
        remember.Click+=(_,_)=>Run(()=>{
            if(!Exists()||!FavoriteProgress.Supported(original))return;
            var point=progress.Get(original);
            if(point is null) {
                if(!Confirm("Ricordare localmente l'avanzamento solo per questa serie? L'indirizzo originale resta invariato.")||!Exists()||progress.Get(original)is not null)return;
                if(progress.Enable(original) is {} enabled&&enabled.Last==page)ActivatedCurrentAnchor=enabled.Original;
            } else {
                if(!Confirm("Disattivare il ricordo del capitolo? L'indirizzo originale resta salvato.")||progress.Get(original)!=point)return;
                progress.Disable(original);ActivatedCurrentAnchor=null;
            }
            Refresh();
        });
        reset.Click+=(_,_)=>Run(()=>{
            var point=progress.Get(original);
            if(point is null||!Confirm("Azzera l'avanzamento e torna al capitolo originale? Il ricordo rimane attivo.")||progress.Get(original)!=point)return;
            progress.Reset(original);ActivatedCurrentAnchor=null;Refresh();
        });
        resume.Click+=(_,_)=>Run(()=>Open(true));openOriginal.Click+=(_,_)=>Run(()=>Open(false));
        more.Click+=(_,_)=>{OpenManager=true;DialogResult=DialogResult.Cancel;};
        try{name.Text=labels.Get(original)??"";Refresh();}
        catch(Exception e) when(e is IOException or UnauthorizedAccessException){status.Text="Metadati locali non disponibili.";remove.Enabled=remember.Enabled=resume.Enabled=reset.Enabled=openOriginal.Enabled=false;}
        void Place() {
            // Place below the star if possible, otherwise above; clamp to the
            // working monitor, never spill off-screen.
            var area=Screen.FromRectangle(anchor).WorkingArea;
            int x=Math.Max(area.Left,Math.Min(anchor.Left,area.Right-Width));
            int y=anchor.Bottom+Height<=area.Bottom?anchor.Bottom:Math.Max(area.Top,anchor.Top-Height);
            Location=new(x,y);
        }
        Place();
    }
}
