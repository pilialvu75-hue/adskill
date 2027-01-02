using Microsoft.Web.WebView2.Core;
using System.Text.Json;
using System.Drawing;
using System.Windows.Forms;

namespace AdsKill.Windows;

internal sealed partial class BrowserTab
{
    private readonly Button _cosmeticButton = new() {
        Text="ADS Kill", AccessibleName="Chiudi pubblicità ADS Kill",
        Dock=DockStyle.Right,Width=100,Enabled=false
    };
    private readonly Button _cosmeticRestore = new() {
        Text="Ripristina",AccessibleName="Ripristina e dimentica pubblicità ADS Kill",
        Dock=DockStyle.Right,Width=100,Enabled=false
    };
    private readonly Label _cosmeticFeedback = new() {
        Dock=DockStyle.Fill,AutoEllipsis=true,AccessibleName="Esito pubblicità ADS Kill",
        TextAlign=ContentAlignment.MiddleLeft
    };
    private readonly string _cosmeticStateKey=Guid.NewGuid().ToString("N");
    private object _cosmeticEpoch=new();
    private bool _cosmeticBusy,_cosmeticHidden;
    private BrowserCosmeticPanels.Rule? _cosmeticActiveRule;
    private static readonly Lazy<string> CosmeticScript = new(()=>{
        using var stream=typeof(BrowserTab).Assembly.GetManifestResourceStream("AdsKill.Windows.BrowserCosmeticPanels.js")
            ?? throw new InvalidOperationException("Bundled cosmetic control missing");
        using var reader=new StreamReader(stream);
        return reader.ReadToEnd();
    });
    private static BrowserCosmeticPanels.Store CosmeticStore()=>new(WindowsAppData.PathFor("cosmetic-panels-v1.txt"));
    private static BrowserCosmeticPanels.ManualStore ManualCosmeticStore()=>new(WindowsAppData.PathFor("cosmetic-manual-v1.txt"));
    private sealed record CosmeticDocument(CoreWebView2 Core,string Page,string Origin,ulong NavigationId,object Epoch);

    private void MountCosmeticControls()
    {
        if (IsPublicAuditTab) return;
        var footer=new Panel {Dock=DockStyle.Bottom,Height=34};
        footer.Controls.Add(_cosmeticFeedback);
        footer.Controls.Add(_cosmeticRestore);
        footer.Controls.Add(_cosmeticButton);
        // Keep the existing navigation status as a separate, unchanged line.
        int index=Controls.GetChildIndex(_status);
        Controls.Add(footer);
        Controls.SetChildIndex(footer,index);
        _cosmeticButton.Click+=async (_,_)=>await CosmeticPreview();
        _cosmeticRestore.Click+=async (_,_)=>await CosmeticUndo();
        _address.TextChanged+=(_,_)=>RefreshCosmeticControls();
        VisibleChanged+=(_,_)=>{
            if (!Visible) _cosmeticEpoch=new();
            RefreshCosmeticControls();
            if (Visible) _=CosmeticRecall();
        };
    }

    private CosmeticDocument? CurrentCosmetic()
    {
        try {
        if (IsPublicAuditTab || IsDisposed || Disposing || !Visible || _isBlank ||
            _view.CoreWebView2 is not { } core || _completedDocument is not { } page ||
            _lastTopLevelNavigation is not { } nav || !HasApprovedDocument(core) ||
            !string.Equals(core.Source,page,StringComparison.Ordinal) ||
            !string.Equals(_address.Text,page,StringComparison.Ordinal) ||
            BrowserCosmeticPanels.EligibleOrigin(page) is not { } origin ||
            core.Profile.IsInPrivateModeEnabled) return null;
        return new(core,page,origin,nav,_cosmeticEpoch);
        } catch {return null;}
    }

    private bool CurrentCosmetic(CosmeticDocument context)
    {
        try {
            return CurrentCosmetic() is { } current &&
                ReferenceEquals(current.Core,context.Core) && ReferenceEquals(current.Epoch,context.Epoch) &&
                current.NavigationId==context.NavigationId && current.Page==context.Page;
        } catch {return false;}
    }

    private void RefreshCosmeticControls()
    {
        if (IsPublicAuditTab || IsDisposed || Disposing) return;
        CosmeticDocument? context=null;
        try {context=CurrentCosmetic();}catch {}
        string? origin=context?.Origin;
        _cosmeticButton.Enabled=origin is not null && !_cosmeticBusy && !_cosmeticHidden;
        bool remembered=false;
        if(context is not null) try { remembered=CosmeticStore().Get(context.Origin) is not null || ManualCosmeticStore().Get(context.Page) is not null; } catch {}
        _cosmeticRestore.Enabled=origin is not null && !_cosmeticBusy && (_cosmeticHidden || remembered);
        if(origin is null) _cosmeticFeedback.Text="";
    }

    private void BindCosmeticCore(CoreWebView2 core)
    {
        // Called after the real navigation policy/status handlers are installed.
        // E.g. a denied navigation must not authorize script on its destination.
        if (IsPublicAuditTab) return;
        void Revoke() { _cosmeticEpoch=new(); _cosmeticHidden=false; _cosmeticActiveRule=null; _cosmeticFeedback.Text=""; RefreshCosmeticControls(); }
        core.NavigationStarting+=(_,e)=>{if(!e.Cancel)Revoke();};
        core.SourceChanged+=(_,e)=>{if(_completedDocument!=core.Source)Revoke();};
        core.NavigationCompleted+=(_,e)=>{
            RefreshCosmeticControls();
            if(e.IsSuccess && e.HttpStatusCode is >=200 and <300) _=CosmeticRecall();
        };
    }

    private async Task<BrowserCosmeticPanels.Receipt?> CosmeticCommand(CosmeticDocument d,string command,
        object? rule=null)
    {
        if (!CurrentCosmetic(d)) return null;
        try {
            // Fixed packaged function and JSON literals only. Never enable web
            // messaging, host objects, DevTools or page-provided code.
            string arguments=string.Join(",",new[]{
                JsonSerializer.Serialize(d.Page),JsonSerializer.Serialize(_cosmeticStateKey),
                JsonSerializer.Serialize(command),JsonSerializer.Serialize(rule,BrowserCosmeticPanels.Json)
            });
            string result=await d.Core.ExecuteScriptAsync("("+CosmeticScript.Value+")("+arguments+")");
            return CurrentCosmetic(d)?BrowserCosmeticPanels.Parse(result):null;
        } catch {return null;}
    }

    private async Task CosmeticDiagnostic(CosmeticDocument d)
    {
        if(!CurrentCosmetic(d))return;
        var consent=MessageBox.Show(FindForm(),
            "Nessun riquadro è stato nascosto. Vuoi vedere una diagnosi locale della struttura pubblicitaria?\nMostra soltanto categorie tecniche, non URL, testo, identificativi o contenuto dei frame. Nulla viene salvato o inviato.",
            "ADS Kill – Diagnosi facoltativa",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2);
        if(consent!=DialogResult.Yes||!CurrentCosmetic(d))return;
        BrowserCosmeticPanels.Diagnostic? report=null;
        try {
            string arguments=string.Join(",",new[]{
                JsonSerializer.Serialize(d.Page),JsonSerializer.Serialize(_cosmeticStateKey),
                JsonSerializer.Serialize("diagnose"),"null"
            });
            string result=await d.Core.ExecuteScriptAsync("("+CosmeticScript.Value+")("+arguments+")");
            if(CurrentCosmetic(d))report=BrowserCosmeticPanels.ParseDiagnostic(result);
        }catch {}
        if(!CurrentCosmetic(d))return;
        MessageBox.Show(FindForm(),report is null?"Diagnosi locale non disponibile; nessuna modifica.":
            BrowserCosmeticPanels.DiagnosticText(report),"ADS Kill – Diagnosi locale",MessageBoxButtons.OK,MessageBoxIcon.Information);
    }

    private async Task CosmeticPreview()
    {
        if(_cosmeticBusy)return;
        _cosmeticEpoch=new(); // native action supersedes a pending automatic recall
        if(CurrentCosmetic() is not { } d)return;
        _cosmeticBusy=true;
        RefreshCosmeticControls();
        try {
            var result=await CosmeticCommand(d,"preview");
            if(!CurrentCosmetic(d))return;
            if(result?.Status!="preview" || result.Rule is not { } rule || BrowserCosmeticPanels.IsManualKind(rule.Kind)) {
                _cosmeticFeedback.Text=result?.Status=="ambiguous"?"Più riquadri: nessuno nascosto.":"Nessun riquadro pubblicitario idoneo.";
                if((result?.Status is "none" or "ambiguous") && BrowserCosmeticPanels.ManualScope(d.Page) is not null) {
                    var manual=MessageBox.Show(FindForm(),
                        "Riconoscimento automatico non riuscito.\nSì: seleziona l'immagine o il titolo della pubblicità.\nNo: diagnosi locale facoltativa.\nAnnulla: nessuna modifica.",
                        "ADS Kill – Selezione manuale",MessageBoxButtons.YesNoCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button3);
                    if(!CurrentCosmetic(d))return;
                    if(manual==DialogResult.Yes){await CosmeticManualPick(d);return;}
                    if(manual==DialogResult.No)await CosmeticDiagnostic(d);
                }else await CosmeticDiagnostic(d);
                return;
            }
            await CosmeticConfirm(d,rule);
        } catch {if(CurrentCosmetic(d))_cosmeticFeedback.Text="Nessuna modifica confermata.";}
        finally { _cosmeticBusy=false; RefreshCosmeticControls(); }
    }

    private async Task CosmeticManualPick(CosmeticDocument d)
    {
        if(!CurrentCosmetic(d)||BrowserCosmeticPanels.ManualScope(d.Page) is null||FindForm() is not { } owner)return;
        BrowserCosmeticPanels.PickGeometry Snapshot(){
            var rect=_view.RectangleToScreen(_view.ClientRectangle);
            return new(rect.X,rect.Y,rect.Width,rect.Height,_view.DeviceDpi,_view.ZoomFactor);
        }
        var geometry=Snapshot();
        if(!geometry.Usable)return;
        bool CurrentGeometry()=>CurrentCosmetic(d)&&geometry.Matches(Snapshot());
        var bounds=new Rectangle(geometry.X,geometry.Y,geometry.Width,geometry.Height);
        BrowserCosmeticPickWindow.PointFraction? point;
        using(var picker=new BrowserCosmeticPickWindow(bounds,CurrentGeometry)){
            // Any observed host move/resize/DPI/zoom invalidates this pick even
            // if the rectangle is restored before the pending release.
            EventHandler moved=(_,_)=>picker.Revoke();
            EventHandler<EventArgs> zoom=(_,_)=>picker.Revoke();
            DpiChangedEventHandler dpi=(_,_)=>picker.Revoke();
            owner.LocationChanged+=moved;owner.SizeChanged+=moved;owner.DpiChanged+=dpi;
            _view.LocationChanged+=moved;_view.SizeChanged+=moved;_view.DpiChangedAfterParent+=moved;_view.ZoomFactorChanged+=zoom;
            try{
                if(picker.ShowDialog(owner)!=DialogResult.OK)return;
                point=picker.Selected;
            }finally{
                owner.LocationChanged-=moved;owner.SizeChanged-=moved;owner.DpiChanged-=dpi;
                _view.LocationChanged-=moved;_view.SizeChanged-=moved;_view.DpiChangedAfterParent-=moved;_view.ZoomFactorChanged-=zoom;
            }
        }
        if(point is null||!CurrentGeometry())return;
        var result=await CosmeticCommand(d,"pick",point);
        if(!CurrentCosmetic(d))return;
        if(result?.Status!="preview"||result.Rule is not { } rule||!BrowserCosmeticPanels.IsManualKind(rule.Kind)){
            _cosmeticFeedback.Text="Selezione non idonea: nessun riquadro nascosto.";
            await CosmeticDiagnostic(d);return;
        }
        await CosmeticConfirm(d,rule);
    }

    private async Task CosmeticConfirm(CosmeticDocument d,BrowserCosmeticPanels.Rule rule)
    {
            bool manual=BrowserCosmeticPanels.IsManualKind(rule.Kind);
            if(!CurrentCosmetic(d)||manual&&BrowserCosmeticPanels.ManualScope(d.Page) is null)return;
            var choice=MessageBox.Show(FindForm(),
                rule.Kind=="adskeeper-shadow-creative"?"È evidenziata solo la creatività pubblicitaria. AdChoices e il pulsante X resteranno intatti.\nSì: nascondi e ricorda solo per questa serie, se non ostruisce più la pagina.\nNo: prova solo qui.\nAnnulla: non modificare nulla.":
                manual?"Il riquadro pubblicitario selezionato è evidenziato.\nSì: nascondi e ricorda solo per questa serie.\nNo: nascondi solo in questa pagina.\nAnnulla: non modificare nulla.":
                "Il riquadro pubblicitario riconosciuto è evidenziato.\nSì: nascondi e ricorda su questo sito (anche nei prossimi capitoli).\nNo: nascondi solo in questa pagina.\nAnnulla: non modificare nulla.",
                "ADS Kill – Conferma pubblicità",MessageBoxButtons.YesNoCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button3);
            if(!CurrentCosmetic(d))return;
            if(choice is not (DialogResult.Yes or DialogResult.No)) {
                await CosmeticCommand(d,"cancel");
                return;
            }
            var hidden=await CosmeticCommand(d,"hide",rule);
            if(!CurrentCosmetic(d))return;
            if(hidden?.Status!="hidden" || hidden.Rule!=rule) {
                _cosmeticFeedback.Text=hidden?.Status=="obstructed"?"Il contenitore resta di ostacolo: nessuna modifica mantenuta.":"Il riquadro è cambiato: nessuno nascosto.";
                return;
            }
            _cosmeticHidden=true;_cosmeticActiveRule=rule;
            bool remember=false;
            if(choice==DialogResult.Yes) try {remember=manual?ManualCosmeticStore().Set(d.Page,rule):CosmeticStore().Set(d.Origin,rule);} catch {}
            _cosmeticFeedback.Text=rule.Kind=="adskeeper-shadow-creative"?
                (remember?"Creatività nascosta e ricordata; ripristino automatico se cambia la struttura.":
                  choice==DialogResult.Yes?"Creatività nascosta; memoria non salvata. Ripristino automatico se cambia la struttura.":"Creatività nascosta in questa pagina; ripristino automatico se cambia la struttura."):
                remember?"Pubblicità nascosta e ricordata.":
                choice==DialogResult.Yes?"Pubblicità nascosta; memoria non salvata.":"Pubblicità nascosta in questa pagina.";
    }

    private async Task CosmeticUndo()
    {
        if(_cosmeticBusy)return;
        _cosmeticEpoch=new();
        if(CurrentCosmetic() is not { } d)return;
        _cosmeticBusy=true;
        RefreshCosmeticControls();
        try {
            bool forgotten=false;
            try {
                bool manual=BrowserCosmeticPanels.IsManualKind(_cosmeticActiveRule?.Kind) || (_cosmeticActiveRule is null&&ManualCosmeticStore().Get(d.Page) is not null);
                forgotten=manual?ManualCosmeticStore().Set(d.Page,null):CosmeticStore().Set(d.Origin,null);
            } catch {}
            var result=await CosmeticCommand(d,"undo");
            if(!CurrentCosmetic(d))return;
            if(result?.Status=="restored") {
                _cosmeticHidden=false;_cosmeticActiveRule=null;
                _cosmeticFeedback.Text=forgotten?"Ripristino completato; memoria rimossa.":"Ripristino completato; memoria non rimossa.";
            } else _cosmeticFeedback.Text="Ripristino non confermato.";
        } finally {_cosmeticBusy=false; RefreshCosmeticControls();}
    }

    private async Task CosmeticRecall()
    {
        if(_cosmeticBusy || _cosmeticHidden || CurrentCosmetic() is not { } d)return;
        BrowserCosmeticPanels.Rule? rule;
        try {rule=ManualCosmeticStore().Get(d.Page)??CosmeticStore().Get(d.Origin);}catch{return;}
        if(rule is null)return;
        // A widget can load a little after NavigationCompleted. Bounded attempts
        // only for the already explicitly saved exact slot, never a new match.
        foreach(int delay in new[]{0,500,1500,3000}) {
            if(delay!=0)await Task.Delay(delay);
            if(!CurrentCosmetic(d) || _cosmeticBusy || _cosmeticHidden)return;
            try {if((ManualCosmeticStore().Get(d.Page)??CosmeticStore().Get(d.Origin))!=rule)return;}catch{return;}
            _cosmeticBusy=true;RefreshCosmeticControls();
            BrowserCosmeticPanels.Receipt? result;
            try {result=await CosmeticCommand(d,"recall",rule);}
            finally {_cosmeticBusy=false;RefreshCosmeticControls();}
            if(!CurrentCosmetic(d))return;
            if(result?.Status=="hidden" && result.Rule==rule) {
                _cosmeticHidden=true;_cosmeticActiveRule=rule;
                _cosmeticFeedback.Text=rule.Kind=="adskeeper-shadow-creative"?"Creatività ricordata e nascosta; ripristino automatico se cambia la struttura.":"Pubblicità ricordata e nascosta.";
                RefreshCosmeticControls();return;
            }
            if(result?.Status=="obstructed"){_cosmeticFeedback.Text="Il contenitore resta di ostacolo: nessuna modifica mantenuta.";return;}
            if(result?.Status!="none")return;
        }
    }
}
