using AdsKill.Windows;

internal static class BrowserOwnerHistoryTests
{
    internal static void Run(Action<bool,string> verify)
    {
        const string search="https://duckduckgo.com/?q=Mozilla%20Firefox";
        const string form="https://duckduckgo.com/?q=Mozilla+Firefox&ia=web";
        const string different="https://duckduckgo.com/?q=Different+Query&ia=web";
        const string ddg="https://duckduckgo.com";
        const string ordinary="https://example.net/history-normal";
        const string origin="https://example.net";
        const string link="https://example.org/normalized-accept";
        verify(BrowserAddress.PublicSearchKey(search)==search&&BrowserAddress.PublicSearchKey(form)==search&&
            BrowserAddress.EquivalentPublicSearch(search,form)&&!BrowserAddress.EquivalentPublicSearch(search,different),
            "DDG exact percent/form web-mode normalization preserves only the same query");
        foreach(var bad in new[]{
            "https://duckduckgo.com/?q=Mozilla+Firefox&ia=web&token=x",
            "https://duckduckgo.com/?q=Mozilla+Firefox&q=Different",
            "https://duckduckgo.com/?q=Mozilla+Firefox&ia=images",
            "https://duckduckgo.com/?q=Mozilla%2BFirefox&ia=web",
            "https://duckduckgo.com/?q=Mozilla+Firefox&",
            "https://duckduckgo.com/login?q=Mozilla+Firefox&ia=web",
            "https://duckduckgo.com.evil.example.net/?q=Mozilla+Firefox&ia=web",
            "https://duckduckgo.com/?q=Mozilla+Firefox%20browser&ia=web"})
            verify(BrowserAddress.PublicSearchKey(bad) is null&&
                BrowserAddress.DirectLinkProposal(bad,link,new Uri(bad).GetLeftPart(UriPartial.Authority),true,false,true) is null,
                "same-query normalization rejects extra fields, ambiguous encoding and nonsearch sources");
        verify(BrowserAddress.DirectLinkProposal(form,link,ddg,true,false,true)==link&&
            BrowserAddress.DirectLinkProposal(form,link,ddg,false,false,true) is null&&
            BrowserAddress.DirectLinkProposal(form,link,ddg,true,true,true) is null&&
            BrowserAddress.NavigationDenial(link,ddg,false) is not null,
            "normalized public result only proposes exact external link; original guard remains");

        var h=new BrowserOwnerHistory();
        h.Remember(search);h.RememberEquivalentSearch(search,form);h.Remember(ordinary);
        h.RememberEquivalentSearch(form,different);
        h.Remember("https://accounts.google.com/signin");
        h.Remember("https://example.org/?token=sensitive");
        verify(!h.Consume(ordinary,form,origin,true,false,true,100),
            "renderer BackOrForward without native owner action cannot obtain approval");
        h.Arm(ordinary,origin,100);
        verify(h.Consume(ordinary,form,origin,true,false,true,101)&&
            !h.Consume(ordinary,form,origin,true,false,true,102),
            "one native history action consumes exact prior normalized public target only once");
        h.Arm(form,ddg,200);
        verify(h.Consume(form,ordinary,ddg,true,false,true,201),
            "native Forward may restore exact prior committed cross-origin target");
        foreach(var target in new[]{different,"https://accounts.google.com/signin","https://example.org/?token=sensitive",
            "https://example.org/uncommitted","https://example.net/history-normal#fragment"}) {
            h.Arm(ordinary,origin,300);
            verify(!h.Consume(ordinary,target,origin,true,false,true,301),
                "history refuses uncommitted, changed-query, login, token or fragment destinations");
        }
        foreach(var denied in new[]{
            (ordinary,origin,false,false,true,401L),
            (ordinary,origin,true,true,true,401L),
            (ordinary,origin,true,false,false,401L),
            (ordinary,origin,true,false,true,2501L),
            (form,origin,true,false,true,401L),
            (ordinary,ddg,true,false,true,401L)}) {
            h.Arm(ordinary,origin,400);
            verify(!h.Consume(denied.Item1,form,denied.Item2,denied.Item3,denied.Item4,denied.Item5,denied.Item6),
                "history receipt fails closed on wrong source, origin, event, redirect, visibility or expiry");
        }
        h.Arm(ordinary,origin,500);h.Cancel();
        verify(!h.Consume(ordinary,form,origin,true,false,true,501),"address edit/tab revoke cancels pending owner history");
        var doc=new BrowserNormalDocument();
        doc.Begin(1,form,ddg,true,exactOwnerHistory:true);
        verify(doc.Complete(1,form,ddg,true,0,false)==BrowserNormalDocument.Evidence.KnownHistory,
            "exact owner history can restore cached public query for ordinary chrome only");
        doc.Begin(2,form,ddg,true);
        verify(doc.Complete(2,form,ddg,true,0,false)==BrowserNormalDocument.Evidence.None,
            "arbitrary cache/renderer query cannot manufacture owner history evidence");

        const string moz="https://www.mozilla.org/fr/firefox/new/";
        const string final="https://www.firefox.com/fr/?redirect_source=mozilla-org";
        const string mozOrigin="https://www.mozilla.org";
        verify(BrowserAddress.RedirectProposal(moz,final,mozOrigin)==final&&
            BrowserAddress.NavigationDenial(final,mozOrigin,true) is not null&&
            BrowserAddress.PublicRedirectPage(final) is null&&SavedSites.Page(final) is null&&
            BrowserAddress.ConfirmedDirectPage(final) is null,
            "exact official Mozilla public migration is a proposal only, not a query bookmark or general direct grant");
        foreach(var bad in new[]{
            "https://www.firefox.com/en-US/?redirect_source=mozilla-org",
            "https://www.firefox.com/fr/?redirect_source=mozilla-org&token=x",
            "https://www.firefox.com/fr/?redirect_source=other",
            "https://www.firefox.com/fr/login?redirect_source=mozilla-org",
            "https://www.firefox.com.evil.example.net/fr/?redirect_source=mozilla-org",
            "https://www.firefox.com/fr/?redirect_source=mozilla-org#x"})
            verify(BrowserAddress.RedirectProposal(moz,bad,mozOrigin) is null,"Mozilla proposal refuses mismatched locale/path/host/query");
        verify(BrowserAddress.RedirectProposal("https://www.mozilla.org/fr/about/",final,mozOrigin) is null&&
            BrowserAddress.RedirectProposal("https://example.net/fr/firefox/new/",final,origin) is null,
            "Mozilla exception requires exact official paired source");
        var redirect=new ExplicitRedirectNavigation();
        redirect.BeginExplicit(moz);
        redirect.Observe(70,moz,mozOrigin,false,true,false,true);
        redirect.Observe(70,final,mozOrigin,true,true,true,true);
        var offer=redirect.Complete(70,false,true);
        verify(offer is not null&&redirect.IsCurrent(offer,moz,mozOrigin),
            "official migration proposal still requires exact canceled explicit redirect receipt");
        redirect.Discard(offer!);
        verify(!redirect.IsCurrent(offer!,moz,mozOrigin),"migration approval or decline consumes exact offer");
    }
}
