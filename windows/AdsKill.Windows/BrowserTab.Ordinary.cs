using Microsoft.Web.WebView2.Core;

namespace AdsKill.Windows;

internal sealed partial class BrowserTab
{
    // Compatibility-only lane: an ordinary authenticated browser profile,
    // never selected for pinned file / inventory / Nexus native access.
    // No browser extension setup or TLS changes are performed here.
    private string? _ordinaryCandidate;

    private static bool PrepareOrdinaryProfile(string folder) {
        if(!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WEBVIEW2_USER_DATA_FOLDER")))return false;
        string path=Path.GetFullPath(folder);
        if(path.StartsWith(@"\\",StringComparison.Ordinal)||Path.GetPathRoot(path) is not {} root||new DriveInfo(root).DriveType!=DriveType.Fixed)return false;
        // Never follow a junction/symlink between the two data directories.
        for(DirectoryInfo? dir=new(path);dir is not null;dir=dir.Parent)
            if(dir.Exists&&dir.Attributes.HasFlag(FileAttributes.ReparsePoint))return false;
        Directory.CreateDirectory(path);
        return !File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint);
    }
    private static bool OrdinaryProfileMatches(CoreWebView2Environment env,string folder)=>
        string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(env.UserDataFolder)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)),StringComparison.OrdinalIgnoreCase);

    private bool BindOrdinaryCore(CoreWebView2 core,CoreWebView2Environment env)
    {
        if (!_ordinaryBrowsing || IsPublicAuditTab || core.Profile.IsInPrivateModeEnabled ||
            !OrdinaryProfileMatches(env,WindowsAppData.PathFor("browser-ordinary-profile")))
            return false;

        core.NavigationStarting+=(_,e)=>{
            var denial=OrdinaryBrowserAddress.Denial(e.Uri);
            bool report=denial is null||e.IsUserInitiated||(e.IsRedirected&&_lastTopLevelNavigation==e.NavigationId);
            if(report)_navigationStatus.Begin(e.NavigationId,denial);
            if(denial is not null||!OrdinaryBrowserAddress.TryAddress(e.Uri,out var destination)) {
                e.Cancel=true;
                if(report)_status.Text=denial??"Indirizzo non consentito.";
                StopReading(report?FavoriteProgress.Stage.DeniedReported:FavoriteProgress.Stage.DeniedBackground);
                return;
            }
            string origin=BrowserAddress.Origin(destination!);
            if(!string.Equals(_approvedOrigin,origin,StringComparison.Ordinal)) {
                StopReading();_nexusRecipientOriginEpoch=new();
                _approvedOrigin=origin;
            }
            if(_reading is {} reading&&!reading.Begin(e.NavigationId,
                reading.SourceForNext(_completedDocument,_address.Text,core.Source),
                e.Uri,e.IsUserInitiated,e.IsRedirected,e.NavigationKind==CoreWebView2NavigationKind.NewDocument,
                Visible,nativeReload:e.NavigationKind==CoreWebView2NavigationKind.Reload))StopReading();
            _manualChapterDocument=null;_manualErrorNavigation=null;
            _addressDisplay.BeginDocument();
            _completedDocument=_ordinaryLinkDocument=_reopenCandidate=_favoriteDocument=null;
            _externalOffer=null;_ownerHistory.Cancel();_redirectNavigation.Reset();
            _lastTopLevelNavigation=e.NavigationId;
            _ordinaryCandidate=destination!.AbsoluteUri;
            // Keep the existing stricter local favorite/read evidence grammar;
            // a compatible URL is not automatically a persistable bookmark.
            _normalDocument.Begin(e.NavigationId,_ordinaryCandidate,_approvedOrigin,
                e.NavigationKind is CoreWebView2NavigationKind.BackOrForward or CoreWebView2NavigationKind.Reload);
            RefreshFavorite();RefreshReadingAction();
            _status.Text="Caricamento pagina HTTPS…";
        };
        core.FrameNavigationStarting+=(_,e)=>{
            _reading?.Child(e.Uri);
            if(!OrdinaryBrowserAddress.FrameAllowed(e.Uri))e.Cancel=true;
        };
        core.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.Document,CoreWebView2WebResourceRequestSourceKinds.All);
        core.WebResourceRequested+=(_,e)=>{
            // Safety-only document policy, applies to legitimate child frames
            // and main navigations equally; do not infer missing Fetch Metadata.
            if(!OrdinaryBrowserAddress.FrameAllowed(e.Request.Uri)) {
                e.Response=env.CreateWebResourceResponse(null,403,"Navigation denied","Content-Type: text/plain\r\nCache-Control: no-store\r\n");
                return;
            }
            if(_reading is {} reading&&OrdinaryBrowserAddress.TryAddress(e.Request.Uri,out var candidate)&&
                BrowserAddress.Origin(candidate!)==_approvedOrigin) {
                try {reading.DocumentRequest(e.Request.Uri,e.Request.Method,
                    e.RequestedSourceKind==CoreWebView2WebResourceRequestSourceKinds.Document);}
                catch(Exception ex) when(ex is System.Runtime.InteropServices.COMException or NotImplementedException or InvalidOperationException) {
                    StopReading(FavoriteProgress.Stage.RequestEventUnavailable);
                }
            }
        };
        core.NewWindowRequested+=(_,e)=>{
            // Preserve explicit popup policy: no renderer window/opener or
            // unattended ad popup; an eligible main-frame click may offer
            // a separate owner-confirmed tab, not a propagated auth session.
            e.Handled=true;
            if(!e.IsUserInitiated||_isBlank||!Visible||_confirmingExternal||_confirmingRedirect||
                _externalOffer is not null||Environment.TickCount64<_nextExternalPrompt||
                _ordinaryLinkDocument is not {} page||!HasApprovedDocument(core)||page!=core.Source||page!=_address.Text)return;
            try {
                var frame=e.OriginalSourceFrameInfo;
                if(frame is null||BrowserAddress.PopupLinkProposal(page,e.Uri,_approvedOrigin,true,
                    frame.Source,frame.FrameId,core.FrameId) is not {} target||OrdinaryBrowserAddress.Denial(target) is not null)return;
                var offer=new ExternalOffer(page,target,null);
                _externalOffer=offer;
                BeginInvoke((Action)(()=>ConfirmExternalLink(core,offer)));
            } catch(Exception ex) when(ex is System.Runtime.InteropServices.COMException or NotImplementedException or InvalidOperationException) {
                if(_externalOffer is {NavigationId:null})_externalOffer=null;
            }
        };
        core.DownloadStarting+=(_,e)=>e.Cancel=true;
        core.LaunchingExternalUriScheme+=(_,e)=>e.Cancel=true;
        core.PermissionRequested+=(_,e)=>{e.State=CoreWebView2PermissionState.Deny;e.SavesInProfile=false;};
        core.SourceChanged+=(_,e)=>{
            if(e.IsNewDocument||_manualChapterDocument?.Address!=core.Source)_manualChapterDocument=null;
            _ownerHistory.Cancel();
            if(_ordinaryLinkDocument!=core.Source)_ordinaryLinkDocument=null;
            if(_reading is {} reading) {
                if(!e.IsNewDocument&&((_completedDocument is not null&&_completedDocument!=core.Source)||
                    reading.HasFragmentProof||reading.HasRouteCandidate)) {
                    if(!reading.ObserveSameDocument(_completedDocument,_address.Text,core.Source,Visible))StopReading();
                } else if(e.IsNewDocument&&(reading.HasFragmentProof||reading.HasRouteCandidate))
                    StopReading(FavoriteProgress.Stage.SameDocumentOther);
            }
            if(_completedDocument!=core.Source){_completedDocument=null;_externalOffer=null;}
            if(_favoriteDocument!=core.Source)_favoriteDocument=null;
            if(_reopenCandidate!=core.Source)_reopenCandidate=null;
            ApplyDisplayedAddress(_addressDisplay.SourceChanged(_address.Text,core.Source,_approvedOrigin,e.IsNewDocument,_isBlank,compatibility:true));
            RefreshFavorite();RefreshReadingAction();
        };
        core.HistoryChanged+=(_,_)=>UpdateNavigationButtons(core);
        core.DocumentTitleChanged+=(_,_)=>UpdatePageTitle(core);
        core.ContentLoading+=(_,e)=>{
            if(e.IsErrorPage)_manualErrorNavigation=e.NavigationId;
            _normalDocument.ContentLoading(e.NavigationId,core.Source,_approvedOrigin,e.IsErrorPage);
            _reading?.Content(e.NavigationId,core.Source,e.IsErrorPage);
        };
        core.DOMContentLoaded+=(_,e)=>{
            _normalDocument.DomLoaded(e.NavigationId,core.Source,_approvedOrigin);
            _reading?.Dom(e.NavigationId,core.Source);
        };
        core.NavigationCompleted+=(_,e)=>{
            var message=_navigationStatus.Complete(e.NavigationId,e.IsSuccess,e.WebErrorStatus.ToString());
            if(message is not null)_status.Text=message;
            var evidence=_normalDocument.Complete(e.NavigationId,core.Source,_approvedOrigin,e.IsSuccess,e.HttpStatusCode,
                e.WebErrorStatus==CoreWebView2WebErrorStatus.ConnectionAborted);
            bool exactCandidate=string.Equals(core.Source,_ordinaryCandidate,StringComparison.Ordinal);
            if(e.NavigationId==_lastTopLevelNavigation&&HasApprovedDocument(core)&&
                OrdinaryBrowserAddress.Denial(core.Source) is null&&
                (e.IsSuccess||(exactCandidate&&evidence==BrowserNormalDocument.Evidence.PartialHttp))) {
                // The latest successful approved source owns chrome even if
                // a same-document replacement changed its full address before
                // completion. Never promote that presentation to receipts.
                SetNavigatedAddress(core.Source,preserveDraft:true);
                _addressDisplay.MarkCompleted();
                if(exactCandidate&&evidence!=BrowserNormalDocument.Evidence.None) {
                    _reopenCandidate=SavedSites.Page(core.Source);
                    if(_reopenCandidate is not null) {
                        _favoriteDocument=core.Source;
                        _manualChapterDocument=Visible&&_address.Text==core.Source?
                            ManualChapterDocument.Capture(e.NavigationId,core.Source,_approvedOrigin,e.IsSuccess,evidence,
                                errorPage:_manualErrorNavigation==e.NavigationId):null;
                    }
                    _status.Text=evidence==BrowserNormalDocument.Evidence.PartialHttp?"Pagina HTTPS visibile; caricamento incompleto.":"Pagina HTTPS";
                }
                if(exactCandidate&&e.IsSuccess&&e.HttpStatusCode is >=200 and <300) {
                    _completedDocument=core.Source;
                    if(BrowserAddress.CommittedPublicHistoryPage(core.Source)==core.Source)_ordinaryLinkDocument=core.Source;
                } else if(exactCandidate&&evidence==BrowserNormalDocument.Evidence.KnownHistory&&
                    BrowserAddress.CommittedPublicHistoryPage(core.Source)==core.Source)_ordinaryLinkDocument=core.Source;
                UpdatePageTitle(core);
            } else if(e.NavigationId==_lastTopLevelNavigation&&OrdinaryBrowserAddress.TryAddress(core.Source,out var actual)&&
                OrdinaryBrowserAddress.Denial(core.Source) is null) {
                // A failed redirect may leave the preceding document visible.
                // Restore display/navigation only, never its old evidence.
                _approvedOrigin=BrowserAddress.Origin(actual!);
            }
            if(_reading is {} reading)reading.Complete(e.NavigationId,core.Source,
                evidence==BrowserNormalDocument.Evidence.FullHttp&&_completedDocument==core.Source,Visible);
            RefreshFavorite();RefreshReadingAction();UpdateNavigationButtons(core);
        };
        return true;
    }
}
