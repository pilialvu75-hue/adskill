package dev.aivexus.adskill;

import java.net.URI;

/** Identifies the observed AIVEXUS Access flow, never opts a redirect into WebView. */
final class AccessSignIn {
    private static final String APP_ORIGIN = "aivexus.pages.dev:443";
    private static final String LOGIN_ORIGIN = "aivexus-pages.cloudflareaccess.com:443";
    private static final String LOGIN_PATH = "/cdn-cgi/access/login/aivexus.pages.dev";

    private AccessSignIn() {}

    static boolean matches(URI source, URI blocked, String approvedOrigin) {
        return source != null && blocked != null && APP_ORIGIN.equals(approvedOrigin)
            && browserUrl(source) != null
            && BrowserGuard.allowNavigation(LOGIN_ORIGIN, BrowserGuard.https(blocked.toASCIIString()))
            && LOGIN_PATH.equals(blocked.getRawPath());
    }

    static String browserUrl(URI source) {
        if (source == null || !BrowserGuard.allowNavigation(APP_ORIGIN, BrowserGuard.https(source.toASCIIString())))
            return null;
        return source.toASCIIString().split("[?#]", 2)[0];
    }
}
