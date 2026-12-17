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
        BrowserDownload.copyResponse(200, 3, () -> new ByteArrayInputStream(new byte[] {1,2,3}), out);
        assertArrayEquals(new byte[] {1, 2, 3}, out.toByteArray());
        assertThrows(IOException.class, () -> BrowserDownload.copyResponse(302, 3, () -> {
            throw new AssertionError("Redirect body must not open");
        }, new ByteArrayOutputStream()));
    }
}
