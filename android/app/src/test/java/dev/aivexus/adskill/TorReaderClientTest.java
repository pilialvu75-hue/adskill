package dev.aivexus.adskill;

import static org.junit.Assert.*;
import java.io.DataInputStream;
import java.io.IOException;
import java.net.InetAddress;
import java.net.ServerSocket;
import java.nio.charset.StandardCharsets;
import java.util.concurrent.Executors;
import java.util.concurrent.TimeUnit;
import org.junit.Test;

public final class TorReaderClientTest {
    private static final String ONION = "a".repeat(56) + ".onion";

    @Test public void acceptsOnlyExplicitSafeReaderDestinations() {
        assertNotNull(TorReaderClient.target("https://example.test/"));
        assertNotNull(TorReaderClient.target("http://" + ONION + "/path"));
        for (String invalid : new String[]{"http://example.test/", "http://example.onion/",
            "https://127.0.0.1/", "https://localhost/", "https://dev.local/",
            "https://example.test:444/", "https://person@example.test/",
            "https://example.test/?token=secret", "https://example.test/#secret", "file:///test",
            "https://example.test./", "https://example.test/%0d%0a"}) {
            var target = TorReaderClient.target(invalid);
            if (invalid.endsWith("%0d%0a")) assertEquals("/%0d%0a", target.path()); // transmitted escaped
            else assertNull(invalid, target);
        }
        assertEquals(48321, TorReaderClient.loopbackPort("\"127.0.0.1:48321\""));
        assertEquals(-1, TorReaderClient.loopbackPort("\"0.0.0.0:48321\""));
        assertEquals(-1, TorReaderClient.loopbackPort("\"127.0.0.1:99999\""));
        assertEquals(-1, TorReaderClient.loopbackPort("\"127.0.0.1:48321\" \"0.0.0.0:1234\""));
    }

    @Test public void onionNameAndRequestTravelOnlyThroughSocks() throws Exception {
        var target = TorReaderClient.target("http://" + ONION + "/read%20only");
        var page = roundTrip(target, "HTTP/1.0 200 OK\r\nContent-Type: text/plain\r\n"
            + "Content-Length: 9\r\n\r\nTor works", true);
        assertEquals("Tor works", page.text());
        assertFalse(page.html());
    }

    @Test public void refusesRedirectAndOversizeWithoutAnotherConnection() throws Exception {
        var target = TorReaderClient.target("http://" + ONION + "/read%20only");
        assertThrows(IOException.class, () -> roundTrip(target,
            "HTTP/1.0 302 Found\r\nLocation: https://unvisited.test/\r\n\r\n", true));
        assertThrows(IOException.class, () -> roundTrip(target,
            "HTTP/1.0 200 OK\r\nContent-Type: text/plain\r\nContent-Length: 263000\r\n\r\n", true));
        assertThrows(IOException.class, () -> roundTrip(target, "", false));
        var stopped = new TorReaderClient.Session();
        stopped.cancel();
        assertThrows(IOException.class, () -> stopped.fetch(target, 56321));
    }

    @Test public void httpsRequiresAuthenticatedTlsAndSendsNoPlaintextOriginRequest() throws Exception {
        var target = TorReaderClient.target("https://absent-fixture.test/");
        assertThrows(IOException.class, () -> roundTrip(target, "", true));
    }

    private static TorReaderClient.Page roundTrip(TorReaderClient.Target target, String reply, boolean allow)
            throws Exception {
        var worker = Executors.newSingleThreadExecutor();
        try (var endpoint = new ServerSocket(0, 1, InetAddress.getByAddress(new byte[]{127,0,0,1}))) {
            endpoint.setSoTimeout(3000);
            var fixture = worker.submit(() -> {
                try (var proxy = endpoint.accept()) {
                    proxy.setSoTimeout(3000);
                    var in = new DataInputStream(proxy.getInputStream());
                    var out = proxy.getOutputStream();
                    assertArrayEquals(new byte[]{5, 1, 0}, in.readNBytes(3));
                    out.write(new byte[]{5, 0});
                    assertArrayEquals(new byte[]{5, 1, 0, 3}, in.readNBytes(4));
                    var hostname = new String(in.readNBytes(in.readUnsignedByte()), StandardCharsets.US_ASCII);
                    assertEquals(target.host(), hostname);
                    assertEquals(target.port(), in.readUnsignedShort());
                    if (!allow) {
                        out.write(new byte[]{5, 4, 0, 1, 0,0,0,0,0,0});
                        return null;
                    }
                    out.write(new byte[]{5, 0, 0, 1, 0,0,0,0,0,0});
                    if (target.tls()) {
                        assertEquals(22, in.readUnsignedByte()); // TLS handshake, not GET
                        out.write("HTTP/1.0 200 OK\r\n\r\n".getBytes(StandardCharsets.US_ASCII));
                        return null;
                    }
                    var headers = new StringBuilder();
                    while (!headers.toString().endsWith("\r\n\r\n") && headers.length() < 2048)
                        headers.append((char) in.readUnsignedByte());
                    assertTrue(headers.toString().startsWith("GET /read%20only HTTP/1.0\r\n"));
                    assertTrue(headers.toString().contains("\r\nHost: " + target.host() + "\r\n"));
                    assertFalse(headers.toString().toLowerCase().contains("cookie:"));
                    out.write(reply.getBytes(StandardCharsets.US_ASCII));
                }
                return null;
            });
            try { return new TorReaderClient.Session().fetch(target, endpoint.getLocalPort()); }
            finally { fixture.get(5, TimeUnit.SECONDS); }
        } finally { worker.shutdownNow(); }
    }
}
