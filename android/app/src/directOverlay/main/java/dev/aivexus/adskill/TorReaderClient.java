package dev.aivexus.adskill;

import java.io.ByteArrayOutputStream;
import java.io.EOFException;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.net.InetAddress;
import java.net.InetSocketAddress;
import java.net.Socket;
import java.net.URI;
import java.nio.charset.StandardCharsets;
import java.util.Locale;
import javax.net.ssl.SSLSocket;
import javax.net.ssl.SSLSocketFactory;

/** One read-only request over Tor's loopback SOCKS port. No resolver or direct route. */
final class TorReaderClient {
    static final int LIMIT = 256 * 1024;
    private static final int TIMEOUT = 8_000;
    private static final int ONION_RENDEZVOUS_TIMEOUT = 30_000;
    static final class ReaderFailure extends IOException {
        final String safeMessage;
        ReaderFailure(String safeMessage, IOException cause) {
            super(safeMessage, cause);
            this.safeMessage = safeMessage;
        }
    }
    record Page(String text, boolean html) {}
    record Target(String host, int port, boolean tls, String path) {}

    static Target target(String input) {
        if (input == null || input.length() > 2_048) return null;
        final URI uri;
        try { uri = URI.create(input.trim()); }
        catch (IllegalArgumentException ex) { return null; }
        if (uri.getHost() == null || uri.getRawUserInfo() != null || uri.getRawQuery() != null
                || uri.getRawFragment() != null) return null;
        String host = uri.getHost().toLowerCase(Locale.ROOT);
        if (host.length() > 253 || host.endsWith(".") || host.matches("[0-9.]+")
                || !host.matches("[a-z0-9-]+(?:\\.[a-z0-9-]+)+")) return null;
        boolean onion = host.endsWith(".onion");
        if (onion && !host.matches("[a-z2-7]{56}\\.onion")) return null;
        if (!onion && (host.endsWith(".local") || host.endsWith(".localhost")
                || host.endsWith(".internal") || host.endsWith(".home.arpa"))) return null;
        boolean tls = "https".equalsIgnoreCase(uri.getScheme());
        int port = tls ? 443 : 80;
        if ((!tls && !(onion && "http".equalsIgnoreCase(uri.getScheme())))
                || (uri.getPort() != -1 && uri.getPort() != port)) return null;
        String path = URI.create(uri.toASCIIString()).getRawPath();
        if (path == null || path.isEmpty()) path = "/";
        return new Target(host, port, tls, path);
    }

    static int loopbackPort(String listener) {
        if (listener == null || !listener.matches("\"127\\.0\\.0\\.1:[0-9]{1,5}\"")) return -1;
        int port = Integer.parseInt(listener.substring(11, listener.length() - 1));
        return port >= 1024 && port <= 65535 ? port : -1;
    }

    static final class Session {
        private Socket active;
        private boolean cancelled;

        synchronized void cancel() {
            cancelled = true;
            if (active != null) {
                try { active.close(); } catch (IOException ignored) { /* closed */ }
            }
        }

        Page fetch(Target target, int socksPort) throws IOException {
            if (socksPort < 1024 || socksPort > 65535 || target == null)
                throw new IOException("No verified Tor port");
            try (Socket tunnel = new Socket(java.net.Proxy.NO_PROXY)) {
                synchronized (this) {
                    if (cancelled || active != null) throw new IOException("Session closed");
                    active = tunnel;
                }
                try {
                    tunnel.connect(new InetSocketAddress(InetAddress.getByAddress(new byte[]{127,0,0,1}), socksPort), TIMEOUT);
                    tunnel.setSoTimeout(target.host().endsWith(".onion") ? ONION_RENDEZVOUS_TIMEOUT : TIMEOUT);
                    negotiate(tunnel.getInputStream(), tunnel.getOutputStream(), target);
                } catch (java.net.SocketTimeoutException timeout) {
                    throw new ReaderFailure("Tempo scaduto durante il collegamento al sito tramite Tor.", timeout);
                } catch (IOException unavailable) {
                    throw new ReaderFailure("Tor non è riuscito a raggiungere il sito.", unavailable);
                }
                tunnel.setSoTimeout(TIMEOUT);
                if (!target.tls()) return readablePage(tunnel, target);
                SSLSocketFactory factory = (SSLSocketFactory) SSLSocketFactory.getDefault();
                try (SSLSocket tls = (SSLSocket) factory.createSocket(tunnel, target.host(), target.port(), true)) {
                    var parameters = tls.getSSLParameters();
                    parameters.setEndpointIdentificationAlgorithm("HTTPS");
                    tls.setSSLParameters(parameters);
                    try { tls.startHandshake(); }
                    catch (IOException unavailable) {
                        throw new ReaderFailure("Connessione HTTPS non verificata.", unavailable);
                    }
                    return readablePage(tls, target);
                }
            } finally {
                cancel();
            }
        }
    }

    private static void negotiate(InputStream in, OutputStream out, Target target) throws IOException {
        out.write(new byte[]{5, 1, 0});
        out.flush();
        if (read(in) != 5 || read(in) != 0) throw new IOException("Tor SOCKS unavailable");
        byte[] domain = target.host().getBytes(StandardCharsets.US_ASCII);
        out.write(new byte[]{5, 1, 0, 3, (byte) domain.length});
        out.write(domain);
        out.write(new byte[]{(byte) (target.port() >>> 8), (byte) target.port()});
        out.flush();
        if (read(in) != 5 || read(in) != 0 || read(in) != 0)
            throw new IOException("Tor circuit did not connect");
        int type = read(in);
        int size = switch (type) {
            case 1 -> 4;
            case 3 -> read(in);
            case 4 -> 16;
            default -> throw new IOException("Invalid SOCKS address");
        };
        for (int i = 0; i < size + 2; i++) read(in);
    }

    private static int read(InputStream data) throws IOException {
        int value = data.read();
        if (value < 0) throw new EOFException();
        return value;
    }

    private static String line(InputStream data) throws IOException {
        var line = new ByteArrayOutputStream();
        while (line.size() < 4_096) {
            int value = read(data);
            if (value == '\r') {
                if (read(data) != '\n') throw new IOException("Invalid HTTP line");
                return line.toString(StandardCharsets.ISO_8859_1.name());
            }
            if (value < 32 && value != '\t') throw new IOException("Invalid HTTP line");
            line.write(value);
        }
        throw new IOException("Long HTTP line");
    }

    private static Page readablePage(Socket channel, Target target) throws IOException {
        try { return readPage(channel, target); }
        catch (ReaderFailure alreadyClassified) { throw alreadyClassified; }
        catch (IOException unsupported) {
            throw new ReaderFailure("Il sito ha risposto, ma la pagina non è leggibile in solo testo.", unsupported);
        }
    }

    private static Page readPage(Socket channel, Target target) throws IOException {
        final long deadline = System.nanoTime() + java.util.concurrent.TimeUnit.SECONDS.toNanos(15);
        var out = channel.getOutputStream();
        var in = new java.io.BufferedInputStream(channel.getInputStream());
        out.write(("GET " + target.path() + " HTTP/1.0\r\nHost: " + target.host()
            + "\r\nAccept: text/html, text/plain\r\nAccept-Encoding: identity"
            + "\r\nConnection: close\r\nUser-Agent: ADS-Kill-Tor-Reader/1\r\n\r\n")
            .getBytes(StandardCharsets.US_ASCII));
        out.flush();
        if (!line(in).matches("HTTP/1\\.[01] 200(?: .*)?"))
            throw new ReaderFailure("La pagina non è disponibile direttamente. I reindirizzamenti sono disattivati.", null);
        String mime = "";
        int contentLength = -1;
        boolean ended = false;
        int headers = 0;
        for (int i = 0; i < 40 && System.nanoTime() < deadline; i++) {
            String header = line(in);
            if ((headers += header.length()) > 12_288) throw new IOException("Too many headers");
            if (header.isEmpty()) { ended = true; break; }
            int split = header.indexOf(':');
            if (split < 1) throw new IOException("Invalid header");
            String name = header.substring(0, split).trim().toLowerCase(Locale.ROOT);
            String value = header.substring(split + 1).trim().toLowerCase(Locale.ROOT);
            if (name.equals("content-type")) {
                if (!mime.isEmpty()) throw new IOException("Conflicting MIME");
                mime = value.split(";", 2)[0].trim();
            } else if (name.equals("content-length")) {
                if (contentLength != -1 || !value.matches("[0-9]{1,6}"))
                    throw new IOException("Invalid content length");
                contentLength = Integer.parseInt(value);
            } else if (name.equals("transfer-encoding") || (name.equals("content-encoding") && !value.equals("identity"))) {
                throw new IOException("Unsupported HTTP encoding");
            }
        }
        if (!ended || !(mime.equals("text/plain") || mime.equals("text/html")) || contentLength > LIMIT)
            throw new IOException("Not a supported text page");
        var body = new ByteArrayOutputStream();
        byte[] buffer = new byte[4_096];
        while (contentLength < 0 || body.size() < contentLength) {
            if (System.nanoTime() >= deadline) throw new IOException("Reader deadline");
            int remaining = contentLength < 0 ? LIMIT + 1 - body.size() : contentLength - body.size();
            int n = in.read(buffer, 0, Math.min(remaining, buffer.length));
            if (n < 0) break;
            body.write(buffer, 0, n);
            if (body.size() > LIMIT) throw new IOException("Text page too large");
        }
        if (contentLength >= 0 && body.size() != contentLength) throw new EOFException();
        return new Page(body.toString(StandardCharsets.UTF_8.name()), mime.equals("text/html"));
    }
}
