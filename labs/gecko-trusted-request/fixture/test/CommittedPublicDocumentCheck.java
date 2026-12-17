package dev.aivexus.geckoprobe;
import static dev.aivexus.geckoprobe.CommittedPublicDocument.Surface.*;

public final class CommittedPublicDocumentCheck {
    private static final String PUBLIC = "https://news.example.com/articles/today";
    public static void main(String[] args) {
        var session = new Object();
        var other = new Object();
        var d = new CommittedPublicDocument(session);
        long id = d.start(session, PUBLIC, PUBLIC_BROWSER);
        d.location(session, id, PUBLIC);
        if (d.currentPublic(session,id) != null) throw new AssertionError("before success");
        d.stop(session, id, true);
        if (d.currentPublic(session,id) == null || d.currentPublic(other,id) != null)
            throw new AssertionError("wrong visible session or missing public document");
        d.invalidate();
        d.stop(session,id,true);
        if (d.currentPublic(session,id) != null) throw new AssertionError("stale");
        for (var context : new CommittedPublicDocument.Surface[]{UNKNOWN, PRIVATE_BROWSER, AUTH, TOR, LAB})
            checkDenied(d, session, PUBLIC, context);
        for (String address : new String[]{
            "http://news.example.com/", "about:blank", "data:text/plain,fixture", "https://localhost:18443/page",
            "https://127.0.0.1/", "https://a.internal/", "https://service.onion/",
            "https://news.example.com/articles?code=fixture", "https://news.example.com/articles#token",
            "https://news.example.com/cdn-cgi/access/login", "https://news.example.com/%6cogin",
            "https://accounts.example.com/", "https://news.example.com/oauth2/callback",
            "https://user@news.example.com/"}) checkDenied(d, session, address, PUBLIC_BROWSER);
        id = d.start(session, PUBLIC, PUBLIC_BROWSER);
        d.location(session,id,PUBLIC + "/other");
        d.stop(session,id,true);
        if (d.currentPublic(session,id) != null) throw new AssertionError("mismatched location");
        id = d.start(session, PUBLIC, PUBLIC_BROWSER);
        d.location(session,id,PUBLIC);
        d.stop(session,id,false);
        if (d.currentPublic(session,id) != null) throw new AssertionError("unsuccessful load");
        System.out.println("Committed-public seam passed; synthetic host-only tests, no requests");
    }
    private static void checkDenied(CommittedPublicDocument d, Object session, String address,
            CommittedPublicDocument.Surface context) {
        long id = d.start(session,address,context);
        d.location(session,id,address);
        d.stop(session,id,true);
        if (d.currentPublic(session,id) != null) throw new AssertionError(context + " eligible");
    }
}
