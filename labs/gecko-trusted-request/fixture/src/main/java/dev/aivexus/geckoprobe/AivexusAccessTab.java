package dev.aivexus.geckoprobe;

import java.net.URI;

/** Per-tab managed entry. Never export actual Access URL, title, or query from the tab. */
final class AivexusAccessTab {
    private static final String FRONT = "https://aivexus.pages.dev";
    private static final String ID = "https://aivexus-pages.cloudflareaccess.com";
    private String exactReturn;
    private boolean identitySeen;

    boolean active() { return exactReturn != null; }

    boolean begin(String url) {
        var site = new HttpsNavigation(false).parse(url);
        if (site == null || !FRONT.equals(site.origin())) return false;
        var uri = URI.create(url);
        if (uri.getRawQuery() != null || uri.getRawFragment() != null) return false;
        exactReturn = url.equals(FRONT) ? FRONT + "/" : url;
        return true;
    }

    boolean admit(String url, boolean redirect) {
        var site = new HttpsNavigation(false).parse(url);
        if (!active() || site == null) return false;
        if (exactReturn.equals(url)) return true;
        if (!ID.equals(site.origin()) || (!identitySeen && !redirect)) return false;
        var uri = URI.create(url);
        String path = uri.getRawPath();
        if (uri.getRawFragment() != null || path == null || !path.startsWith("/cdn-cgi/access/")
                || !path.matches("/cdn-cgi/access/[A-Za-z0-9._/-]+")
                || path.contains("..") || path.contains("//")) return false;
        identitySeen = true;
        return true;
    }
}
