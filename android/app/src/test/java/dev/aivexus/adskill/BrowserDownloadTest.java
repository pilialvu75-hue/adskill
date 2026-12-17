package dev.aivexus.adskill;

import static org.junit.Assert.*;
import org.junit.Test;
import java.io.*;
import java.net.*;
import java.security.cert.Certificate;
import javax.net.ssl.HttpsURLConnection;

public final class BrowserDownloadTest {
    @Test public void ordinaryFileAndRedirectRejection() throws Exception {
        var url = BrowserDownload.target("https://reader.example/notes.txt", "reader.example:443");
        assertNotNull(url);
        assertEquals("notes.txt", BrowserDownload.name(url));
        assertNull(BrowserDownload.target("https://reader.example/notes.txt?token=1", "reader.example:443"));
        assertNull(BrowserDownload.target("https://other.example/notes.txt", "reader.example:443"));
        assertNull(BrowserDownload.target("http://reader.example/notes.txt", "reader.example:443"));
        var out = new ByteArrayOutputStream();
        var ordinary = new Response(200);
        BrowserDownload.transfer(ordinary, out);
        assertArrayEquals(new byte[] {1, 2, 3}, out.toByteArray());
        assertFalse(ordinary.getInstanceFollowRedirects());
        var redirect = new Response(302);
        try {
            BrowserDownload.transfer(redirect, new ByteArrayOutputStream());
            fail("redirect must be refused");
        } catch (IOException expected) {
            assertFalse(redirect.opened);
        }
    }

    private static final class Response extends HttpsURLConnection {
        final int code;
        boolean opened;
        Response(int status) throws Exception { super(new URI("https://reader.example/notes.txt").toURL()); code = status; }
        @Override public int getResponseCode() { return code; }
        @Override public InputStream getInputStream() { opened = true; return new ByteArrayInputStream(new byte[] {1,2,3}); }
        @Override public void connect() {}
        @Override public void disconnect() {}
        @Override public boolean usingProxy() { return false; }
        @Override public String getCipherSuite() { return ""; }
        @Override public Certificate[] getLocalCertificates() { return null; }
        @Override public Certificate[] getServerCertificates() { return null; }
    }
}
