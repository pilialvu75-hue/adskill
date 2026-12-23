package dev.aivexus.geckoprobe;

import android.app.Activity;
import android.content.Intent;
import android.util.Log;
import java.io.*;
import java.net.URI;
import java.util.concurrent.Executors;
import org.mozilla.geckoview.*;

/** A staged anonymous HTTPS attachment; no WebView/Gecko session cookies or authenticated redirects. */
final class EverydayAttachment {
    private static final String TAG = "ADSKILL_EVERYDAY_DL";
    private static final int SAVE = 86;
    private static final java.util.concurrent.Executor IO = Executors.newSingleThreadExecutor();
    record Lease(PublicTrackerGrant.Commit commit, String origin, long selection, long generation) {}
    private final EverydayBrowser owner;
    private final GeckoRuntime runtime;
    private volatile long workEpoch;
    private boolean busy, awaitingPicker;
    private File staged;
    private Lease stagedLease;
    private long expiresAt;

    EverydayAttachment(EverydayBrowser owner, GeckoRuntime runtime) { this.owner = owner; this.runtime = runtime; }

    static URI target(String link, String requiredOrigin) {
        var parsed = new HttpsNavigation().parse(link);
        if (parsed == null || !parsed.origin().equals(requiredOrigin) || !CommittedPublicDocument.ordinaryAddress(link))
            return null;
        var uri = URI.create(link);
        var path = uri.getRawPath();
        return path != null && path.matches("/[A-Za-z0-9][A-Za-z0-9._-]{0,85}\\.(txt|pdf)") ? uri : null;
    }

    void offer(Lease lease, String link) {
        var uri = target(link, lease.origin());
        if (busy || uri == null || !owner.leaseCurrent(lease, true)) return;
        new dev.aivexus.adskill.CaptureDialogBuilder(owner)
            .setTitle("Scarica allegato HTTPS")
            .setMessage(uri.getRawPath().substring(1) + "\\nVerrà scaricato senza cookie.")
            .setNegativeButton("Annulla", null)
            .setPositiveButton("Scarica", (dialog, item) -> owner.verifyForDownload(lease, () -> fetch(lease,uri)))
            .show();
    }

    void invalidate(boolean background) {
        // Android's explicit SAF chooser is the only intentional pause after
        // download completion. No network or new download grant survives it.
        workEpoch++;
        if (background && awaitingPicker) return;
        busy = false;
        awaitingPicker = false;
        if (staged != null) staged.delete();
        staged = null;
        stagedLease = null;
    }

    private void fetch(Lease lease, URI link) {
        if (busy || !owner.leaseCurrent(lease,true)) return;
        busy = true;
        final long epoch = ++workEpoch;
        new GeckoWebExecutor(runtime).fetch(new WebRequest.Builder(link.toASCIIString()).build(),
            GeckoWebExecutor.FETCH_FLAGS_ANONYMOUS | GeckoWebExecutor.FETCH_FLAGS_NO_REDIRECTS).then(response -> {
                IO.execute(() -> stage(epoch,lease,link,response));
                return null;
            }, failure -> {
                owner.runOnUiThread(() -> failed(epoch)); return null;
            });
    }

    private void stage(long epoch, Lease lease, URI link, WebResponse response) {
        File temp = null;
        try (var in = response.body) {
            String disposition = response.headers.get("Content-Disposition"), mime = response.headers.get("Content-Type");
            boolean pdf = link.getPath().endsWith(".pdf");
            if (epoch != workEpoch || !response.isSecure || response.redirected || response.statusCode != 200
                    || !link.toASCIIString().equals(response.uri) || in == null || disposition == null
                    || !disposition.matches("(?i)attachment(?:;.*)?") || mime == null ||
                    !(pdf ? mime.matches("(?i)application/(pdf|octet-stream)(;.*)?") :
                        mime.matches("(?i)(text/plain|application/octet-stream)(;.*)?"))) throw new IOException();
            response.setReadTimeoutMillis(8_000);
            temp = File.createTempFile("adskill-everyday-", ".part", owner.getCacheDir());
            long deadline = System.nanoTime() + 45_000_000_000L;
            long count = 0;
            try (var out = new FileOutputStream(temp)) {
                byte[] buf = new byte[8192];
                for (int n; (n = in.read(buf)) != -1;) {
                    count += n;
                    if (epoch != workEpoch || count > 16L*1024*1024 || System.nanoTime() - deadline > 0)
                        throw new IOException();
                    out.write(buf, 0, n);
                }
            }
            final File complete = temp;
            owner.runOnUiThread(() -> {
                if (epoch != workEpoch || !owner.leaseCurrent(lease,true)) { complete.delete(); failed(epoch); return; }
                staged = complete;
                stagedLease = lease;
                awaitingPicker = true;
                expiresAt = android.os.SystemClock.elapsedRealtime() + 120_000;
                try {
                    owner.startActivityForResult(new Intent(Intent.ACTION_CREATE_DOCUMENT).addCategory(Intent.CATEGORY_OPENABLE)
                        .setType(pdf ? "application/pdf" : "text/plain")
                        .putExtra(Intent.EXTRA_TITLE,link.getRawPath().substring(1)), SAVE);
                } catch (RuntimeException unavailable) { invalidate(false); }
            });
        } catch (IOException | RuntimeException failure) {
            if (temp != null) temp.delete();
            owner.runOnUiThread(() -> failed(epoch));
        }
    }

    private void failed(long epoch) {
        if (epoch != workEpoch) return;
        busy = false;
        Log.i(TAG,"ATTACHMENT_REFUSED");
    }

    void onActivityResult(int request, int result, Intent data) {
        if (request != SAVE) return;
        File local = staged;
        Lease lease = stagedLease;
        staged = null; stagedLease = null; awaitingPicker = false; busy = false;
        var dest = data == null ? null : data.getData();
        if (local == null || result != Activity.RESULT_OK || !owner.leaseCurrent(lease,false)
                || android.os.SystemClock.elapsedRealtime() > expiresAt || dest == null || !"content".equals(dest.getScheme())) {
            if (local != null) local.delete();
            return;
        }
        IO.execute(() -> {
            try (var in = new FileInputStream(local); var out = owner.getContentResolver().openOutputStream(dest,"w")) {
                if (out == null) throw new IOException();
                byte[] buf = new byte[8192];
                for(int n; (n=in.read(buf))!=-1;) out.write(buf,0,n);
                out.flush();
                Log.i(TAG,"ATTACHMENT_SAVED");
            } catch (IOException | RuntimeException failure) { Log.i(TAG,"ATTACHMENT_REFUSED"); }
            finally { local.delete(); }
        });
    }
}
