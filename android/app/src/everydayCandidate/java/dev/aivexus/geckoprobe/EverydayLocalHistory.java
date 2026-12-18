package dev.aivexus.geckoprobe;

import android.content.Context;
import android.util.AtomicFile;
import java.io.File;
import java.io.FileOutputStream;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.util.LinkedHashSet;

/** Local opt-in, independent of WebView and Android backup. Bounded and fail closed. UI thread only. */
final class EverydayLocalHistory {
    private static final int LIMIT = 30, MAX_BYTES = 10_240;
    private static final String HEADER = "enabled/v1\n";
    private final AtomicFile file;
    private boolean enabled;
    private final LinkedHashSet<String> homes = new LinkedHashSet<>();

    EverydayLocalHistory(Context context) {
        file = new AtomicFile(new File(context.getNoBackupFilesDir(), "everyday-history-v1"));
        try (var input = file.openRead()) {
            byte[] content = input.readNBytes(MAX_BYTES + 1);
            if (content.length > MAX_BYTES) return;
            String raw = new String(content, StandardCharsets.UTF_8);
            if (!raw.startsWith(HEADER)) return;
            var parsed = new LinkedHashSet<String>();
            for (String line : raw.substring(HEADER.length()).split("\n")) {
                if (line.isEmpty()) continue;
                if (!valid(line) || !parsed.add(line) || parsed.size() > LIMIT) return;
            }
            homes.addAll(parsed);
            enabled = true;
        } catch (IOException ignored) {
            // A missing or unreadable record does not opt in.
        }
    }

    static boolean valid(String origin) {
        if (origin == null || origin.length() > 310 || !CommittedPublicDocument.ordinaryAddress(origin)) return false;
        var uri = java.net.URI.create(origin);
        String host = uri.getHost().toLowerCase(java.util.Locale.ROOT);
        // AIVEXUS is a protected Access entry even if visited through an ordinary tab.
        return !host.equals("aivexus.pages.dev") && !host.endsWith(".cloudflareaccess.com")
                && origin.equals("https://" + host + "/");
    }

    boolean enabled() { return enabled; }
    String[] entries() { return homes.toArray(String[]::new); }
    boolean contains(String origin) { return enabled && homes.contains(origin); }

    boolean enable() {
        enabled = true;
        if (write()) return true;
        enabled = false;
        return false;
    }

    boolean clear() {
        homes.clear();
        if (!enabled || write()) return true;
        return disable();
    }

    boolean disable() {
        homes.clear();
        enabled = false;
        file.delete();
        File base = file.getBaseFile();
        return !base.exists() && !new File(base.getPath() + ".bak").exists()
                && !new File(base.getPath() + ".new").exists();
    }

    void record(String origin) {
        if (!enabled || !valid(origin)) return;
        homes.remove(origin);
        homes.add(origin);
        if (homes.size() > LIMIT) homes.remove(homes.iterator().next());
        if (!write()) disable();
    }

    private boolean write() {
        FileOutputStream stream = null;
        try {
            stream = file.startWrite();
            var data = HEADER + (homes.isEmpty() ? "" : String.join("\n", homes) + "\n");
            stream.write(data.getBytes(StandardCharsets.UTF_8));
            file.finishWrite(stream);
            return true;
        } catch (IOException e) {
            if (stream != null) file.failWrite(stream);
            return false;
        }
    }
}
