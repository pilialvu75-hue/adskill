using System.Drawing;
using System.Windows.Forms;

namespace AdsKill.Windows;

// Native compact editor anchored to the star. No DOM interaction or implicit
// save on open; closing/escape leaves the draft unchanged.
internal sealed class BookmarkBubble : Form
{
    internal string? SelectedPage {get;private set;}
    internal string? SelectedProgressAnchor {get;private set;}
    internal FavoriteProgress.Entry? ActivatedCurrentProgress {get;private set;}
    internal FavoriteProgress.Entry? SelectedProgressEntry {get;private set;}
    internal bool OpenManager {get;private set;}
    internal bool ManualPointMarked {get;private set;}

    internal BookmarkBubble(string page, Rectangle anchor, Func<bool> current,Func<string> readingDiagnostic,Func<bool> manualCurrent)
    {
        Text="Preferito";
        FormBorderStyle=FormBorderStyle.FixedToolWindow;
        ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;
        ClientSize=new(420,320);
        var root=new FlowLayoutPanel {Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,Padding=new(10)};
        Controls.Add(root);
        Label Line(string text,int height=22)=>new(){Text=text,Width=395,Height=height,AutoEllipsis=true};
        var name=new TextBox{Width=390,MaxLength=BookmarkNames.MaxTitleChars,AccessibleName="Nome del preferito",PlaceholderText="Nome facoltativo"};
        string files=WindowsAppData.PathFor("saved-sites-v1.txt");
        var catalog=new FavoriteCatalog(files,WindowsAppData.PathFor("favorite-labels-v1"),
            WindowsAppData.PathFor("favorite-progress-v1.json"));
        var resolved=catalog.Resolve(page);
        string original=resolved.Original;
        var snapshot=resolved.Saved;
        bool related=snapshot is not null&&original!=page;
        // The current page and the old reading anchor must never be confused.
        // Saving the current URL is a separate, owner-clicked local operation.
        var currentUrl=Line("Indirizzo pagina corrente:\r\n"+page,48);
        currentUrl.UseMnemonic=false;currentUrl.AccessibleName="Indirizzo pagina corrente: "+page;
        currentUrl.Visible=related;root.Controls.Add(currentUrl);
        var separate=Button("Salva questa pagina separatamente");
        separate.AccessibleName="Salva questa pagina separatamente";
        separate.AccessibleDescription="Salva l'indirizzo corrente come nuovo preferito, senza cambiare l'avanzamento collegato.";
        separate.Visible=separate.Enabled=related;root.Controls.Add(separate);
        var ambiguity=Line("Più avanzamenti per questa serie: nessuno selezionato. Salva questa pagina o scegli Altri preferiti.",46);
        ambiguity.Visible=resolved.Ambiguous;root.Controls.Add(ambiguity);
        root.Controls.Add(Line(related?"Nome del preferito collegato (originale)":"Nome"));
        if(related)name.AccessibleName="Nome del preferito collegato";
        root.Controls.Add(name);
        var url=Line(original,34);url.UseMnemonic=false;
        url.AccessibleName="Indirizzo originale del preferito: "+original;root.Controls.Add(url);
        var heading=Line("",22);root.Controls.Add(heading);
        var buttons=new FlowLayoutPanel{Width=395,Height=34,WrapContents=false};
        var readingButtons=new FlowLayoutPanel{Width=395,Height=72,WrapContents=true};
        var status=Line("",34);status.UseMnemonic=false;
        root.Controls.Add(buttons);root.Controls.Add(readingButtons);root.Controls.Add(status);
        Button Button(string text)=>new(){Text=text,AutoSize=true};
        var done=Button("Fine");var remove=Button("Rimuovi");var cancel=Button("Annulla");var more=Button("Altri preferiti");
        buttons.Controls.AddRange([done,remove,cancel,more]);
        var remember=Button("Ricorda avanzamento");var resume=Button("Riprendi lettura");
        var reset=Button("Azzera avanzamento");var openOriginal=Button("Apri originale");
        readingButtons.Controls.AddRange([remember,resume,reset,openOriginal]);
        var markAddress=Button("Ricorda questo indirizzo capitolo");
        markAddress.Visible=false;markAddress.AccessibleName="Ricorda questo indirizzo capitolo";
        root.Controls.Add(markAddress);
        var diagnostic=Button("Diagnostica lettura");
        diagnostic.Click+=(_,_)=>MessageBox.Show(this,readingDiagnostic(),"Diagnostica lettura",
            MessageBoxButtons.OK,MessageBoxIcon.Information);
        root.Controls.Add(diagnostic);
        AcceptButton=done;CancelButton=cancel;cancel.DialogResult=DialogResult.Cancel;
        bool StillCurrent()
        {
            if(current())return true;
            status.Text="La pagina è cambiata. Riapri la stellina.";
            done.Enabled=remove.Enabled=remember.Enabled=resume.Enabled=reset.Enabled=openOriginal.Enabled=markAddress.Enabled=separate.Enabled=false;
            return false;
        }
        void Run(Action action)
        {
            if(!StillCurrent())return;
            try {action();}
            catch(Exception e) when (e is IOException or UnauthorizedAccessException) {status.Text="Operazione locale non riuscita.";}
        }
        void Stale()
        {
            status.Text="Il preferito è cambiato. Riapri la stellina.";
            done.Enabled=remove.Enabled=remember.Enabled=resume.Enabled=reset.Enabled=openOriginal.Enabled=markAddress.Enabled=separate.Enabled=false;
        }
        bool Point(out FavoriteProgress.Entry? point)
        {
            point=null;
            if(snapshot is null){if(catalog.IsAbsent(original))return true;Stale();return false;}
            if(catalog.TryProgress(snapshot,out point))return true;
            Stale();return false;
        }
        void Refresh()
        {
            if(!Point(out var point))return;
            bool exists=snapshot is not null;
            heading.Text=!exists?"Nuovo preferito":point is null?"Preferito salvato":
                (point.Manual?"Indirizzo segnato a mano: ":"Capitolo ricordato: ")+new Uri(point.Last).AbsolutePath.TrimEnd('/').Split('/').Last();
            remove.Enabled=exists;remember.Enabled=exists&&FavoriteProgress.Supported(original);
            remember.Text=point is null?"Ricorda avanzamento":"Disattiva avanzamento";
            resume.Enabled=reset.Enabled=openOriginal.Enabled=point is not null;
            bool reader=FavoriteProgress.Supported(original)&&exists;
            readingButtons.Visible=reader;
            diagnostic.Visible=reader;
            bool canMark=reader&&point is not null&&FavoriteProgress.NextWholeChapterRoute(point.Last,page)&&manualCurrent();
            markAddress.Visible=markAddress.Enabled=canMark;
            ClientSize=new(420,(reader?(canMark?390:352):240)+(related?84:resolved.Ambiguous?52:0));Place();
        }
        bool Confirm(string message)=>MessageBox.Show(this,message,"Avanzamento lettura",
            MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes&&StillCurrent();
        void Open(bool usePoint)
        {
            if(snapshot is null||!Point(out var point)||usePoint&&point is null)return;
            SelectedProgressEntry=usePoint?point:null;
            SelectedProgressAnchor=SelectedProgressEntry?.Original;SelectedPage=SelectedProgressEntry?.Last??original;
            DialogResult=DialogResult.OK;
        }
        done.Click+=(_,_)=>Run(()=>{
            var desired=BookmarkNames.Normalize(name.Text);
            if(desired is null){status.Text="Nome non valido (massimo 120 caratteri).";return;}
            // A stale resolved anchor cannot become a new bookmark from
            // another chapter. Only the exact visible page may be saved.
            if(snapshot is null&&original!=page){Stale();return;}
            var result=catalog.SaveOrRename(original,snapshot,desired);
            if(result==FavoriteCatalog.Result.Stale){Stale();return;}
            if(result!=FavoriteCatalog.Result.Saved){status.Text="Indirizzo non valido o elenco pieno.";return;}
            DialogResult=DialogResult.OK;
        });
        separate.Click+=(_,_)=>Run(()=>{
            if(!related||snapshot is null)return;
            // Do not use the linked original's name or snapshot for the new
            // page. This will refuse an exact page concurrently saved by
            // another process, rather than rename/overwrite it.
            var result=catalog.SaveOrRename(page,null,"");
            if(result==FavoriteCatalog.Result.Stale){Stale();return;}
            if(result!=FavoriteCatalog.Result.Saved){status.Text="Indirizzo non valido o elenco pieno.";return;}
            ActivatedCurrentProgress=null;DialogResult=DialogResult.OK;
        });
        remove.Click+=(_,_)=>Run(()=>{
            if(snapshot is null)return;
            var result=catalog.Remove(snapshot);
            if(result==FavoriteCatalog.Result.Stale){Stale();return;}
            if(result!=FavoriteCatalog.Result.Removed)return;
            ActivatedCurrentProgress=null;DialogResult=DialogResult.OK;
        });
        remember.Click+=(_,_)=>Run(()=>{
            if(snapshot is null||!FavoriteProgress.Supported(original)||!Point(out var point))return;
            if(point is null) {
                if(!Confirm("Ricordare localmente l'avanzamento solo per questa serie? L'indirizzo originale resta invariato."))return;
                if(!catalog.ChangeProgress(snapshot,null,FavoriteCatalog.ProgressAction.Enable,out var enabled)){Stale();return;}
                if(enabled is not null&&enabled.Last==page)ActivatedCurrentProgress=enabled;
            } else {
                if(!Confirm("Disattivare il ricordo del capitolo? L'indirizzo originale resta salvato."))return;
                if(!catalog.ChangeProgress(snapshot,point,FavoriteCatalog.ProgressAction.Disable,out _)){Stale();return;}
                ActivatedCurrentProgress=null;
            }
            Refresh();
        });
        reset.Click+=(_,_)=>Run(()=>{
            if(snapshot is null||!Point(out var point)||point is null||
                !Confirm("Azzera l'avanzamento e torna al capitolo originale? Il ricordo rimane attivo."))return;
            if(!catalog.ChangeProgress(snapshot,point,FavoriteCatalog.ProgressAction.Reset,out _)){Stale();return;}
            ActivatedCurrentProgress=null;Refresh();
        });
        markAddress.Click+=(_,_)=>Run(()=>{
            if(snapshot is null||!manualCurrent()||!Point(out var point)||point is null||
                !FavoriteProgress.NextWholeChapterRoute(point.Last,page))return;
            if(!Confirm("Ricordare questo indirizzo capitolo come segnalibro locale?\r\n\r\n"+page+
                "\r\n\r\nNon verifica il contenuto o la lettura; non ricarica la pagina. L'indirizzo originale resta invariato.")||
                !manualCurrent())return;
            if(!catalog.MarkAddress(snapshot,point,page,out _)){Stale();return;}
            ActivatedCurrentProgress=null;ManualPointMarked=true;Refresh();
            status.Text="Indirizzo capitolo segnato a mano.";
        });
        resume.Click+=(_,_)=>Run(()=>Open(true));openOriginal.Click+=(_,_)=>Run(()=>Open(false));
        more.Click+=(_,_)=>{OpenManager=true;DialogResult=DialogResult.Cancel;};
        try{name.Text=snapshot?.Name??"";Refresh();}
        catch(Exception e) when(e is IOException or UnauthorizedAccessException){status.Text="Metadati locali non disponibili.";remove.Enabled=remember.Enabled=resume.Enabled=reset.Enabled=openOriginal.Enabled=markAddress.Enabled=separate.Enabled=false;}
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
