package dev.aivexus.adskill;

import java.io.IOException;
import java.io.OutputStream;
import java.net.URI;
import javax.net.ssl.HttpsURLConnection;

/** One cookie-free HTTPS GET; never follow redirects. */
final class BrowserDownload {
    private static final long LIMIT = 32L * 1024 * 1024;

    static URI target(String raw, String origin) {
        URI uri = BrowserGuard.https(raw);
        if (!BrowserGuard.allowNavigation(origin, uri) || raw.length() > 2048
                || uri.getRawQuery() != null || uri.getRawFragment() != null
                || uri.getRawAuthority().endsWith(":")) return null;
        return uri;
    }

    static String name(URI uri) {
        String path = uri.getRawPath();
        String last = path.substring(path.lastIndexOf('/') + 1);
        return last.matches("[A-Za-z0-9][A-Za-z0-9._-]{0,89}") ? last : "download.bin";
    }

    static void fetch(URI url, OutputStream out) throws IOException {
        if (java.net.CookieHandler.getDefault() != null)
            throw new IOException("Ambient cookies configured");
        HttpsURLConnection con = (HttpsURLConnection) url.toURL().openConnection();
        transfer(con, out);
    }

    static void transfer(HttpsURLConnection con, OutputStream out) throws IOException {
        con.setInstanceFollowRedirects(false);
        con.setUseCaches(false);
        con.setRequestMethod("GET");
        con.setConnectTimeout(12_000);
        con.setReadTimeout(12_000);
        try {
            copyResponse(con.getResponseCode(), con.getContentLengthLong(), con::getInputStream, out);
        } finally { con.disconnect(); }
    }

    interface Body { java.io.InputStream open() throws IOException; }
    static void copyResponse(int code, long length, Body body, OutputStream out) throws IOException {
            if (code != 200 || length > LIMIT)
                throw new IOException("Download not permitted");
            try (var in = body.open()) {
                var chunk = new byte[8192];
                int count;
                long total = 0;
                long started = System.nanoTime();
                while ((count = in.read(chunk)) != -1) {
                    total += count;
                    if (total > LIMIT || System.nanoTime() - started > 120_000_000_000L)
                        throw new IOException("Download limit");
                    out.write(chunk, 0, count);
                }
            }
    }
}
