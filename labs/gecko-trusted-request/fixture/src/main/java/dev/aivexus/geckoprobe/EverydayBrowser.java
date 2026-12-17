package dev.aivexus.geckoprobe;

import android.app.Activity;
import android.os.Bundle;
import android.widget.Button;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.TextView;
import org.mozilla.geckoview.*;

// Internal migration only. Uses stock Gecko TLS and its exclusive profile.
public final class EverydayBrowser extends Activity {
    private GeckoSession session;
    private GeckoView engine;
    private EditText address;
    private String current = "";
    private Button shield;
    private TextView status;
    private PublicTrackerGrant policy;
    private PublicTrackerGrant.Commit browserCommit;
    private WebExtension extension;
    private boolean visible, ready, on;
    private long generation;
    private static native int startEverydayMatcher();
    private static native int matchEveryday(String target, String source);
    private final java.util.concurrent.ThreadPoolExecutor worker = new java.util.concurrent.ThreadPoolExecutor(
        1, 1, 0, java.util.concurrent.TimeUnit.MILLISECONDS, new java.util.concurrent.ArrayBlockingQueue<>(4));


    @Override protected void onCreate(Bundle state) {
        super.onCreate(state);
        var root = new LinearLayout(this);
        root.setOrientation(LinearLayout.VERTICAL);
        status = new TextView(this);
        status.setText("Anteprima interna · Filtro pixel disattivato");
        root.addView(status);
        setContentView(root);
        var runtime = Probe.openEverydayRuntime(getApplicationContext());
        if (runtime == null) {
            status.setText("Riavvia ADS Kill prima di passare dal test sintetico alla navigazione reale.");
            return;
        }
        session = new GeckoSession();
        engine = new GeckoView(this);
        policy = new PublicTrackerGrant(session);
        shield = new Button(this);
        shield.setText("Attiva filtro pixel per questo sito");
        shield.setEnabled(false);
        shield.setOnClickListener(v -> {
            if (on) {
                policy.revoke();
                policy.committed(browserCommit);
                on = false;
            } else if (ready && visible && browserCommit != null) {
                var site = new HttpsNavigation(false).parse(current);
                if (site == null) return;
                var expected = browserCommit;
                new android.app.AlertDialog.Builder(this)
                    .setTitle("Attivare il filtro per questo sito?")
                    .setMessage(site.origin() + "\\nSolo alcuni pixel di tracciamento di terze parti. Non è Brave Shields.")
                    .setNegativeButton("Annulla", null)
                    .setPositiveButton("Attiva", (dialog, which) -> {
                        if (visible && ready && browserCommit == expected && policy.enable(engine.getSession(), expected))
                            on = true;
                        renderShield();
                    }).show();
            }
            renderShield();
        });
        root.addView(shield);
        var toolbar = new LinearLayout(this);
        address = dev.aivexus.adskill.BrowserAddressToolbar.attach(this, toolbar, this::submit);
        root.addView(toolbar);
        var back = new Button(this);
        back.setText("Indietro");
        back.setEnabled(false);
        back.setOnClickListener(v -> session.goBack());
        root.addView(back);
        root.addView(engine, new LinearLayout.LayoutParams(-1, 0, 1));
        session.setNavigationDelegate(new GeckoSession.NavigationDelegate() {
            @Override public GeckoResult<AllowOrDeny> onLoadRequest(GeckoSession source, LoadRequest req) {
                if (source != session || req.target == TARGET_WINDOW_NEW || !EverydayAddress.allowed(req.uri))
                    return GeckoResult.deny();
                resetCommit();
                return GeckoResult.allow();
            }
            @Override public void onLocationChange(GeckoSession source, String url,
                    java.util.List<GeckoSession.PermissionDelegate.ContentPermission> permissions, Boolean gesture) {
                if (source != session || !EverydayAddress.allowed(url)) return;
                if (!current.equals(url)) resetCommit();
                current = url;
                if (!address.hasFocus()) address.setText(current);
            }
            @Override public void onCanGoBack(GeckoSession source, boolean canGoBack) {
                if (source == session) back.setEnabled(canGoBack);
            }
        });
        session.open(runtime);
        engine.setSession(session);
        connectFilter(runtime);
    }

    private void submit() {
        var destination = EverydayAddress.resolve(address.getText().toString());
        if (destination == null) {
            address.setError("Usa un indirizzo HTTPS pubblico o digita una ricerca");
            return;
        }
        address.clearFocus();
        getSystemService(android.view.inputmethod.InputMethodManager.class)
                .hideSoftInputFromWindow(address.getWindowToken(), 0);
        resetCommit();
        session.loadUri(destination.url());
    }

    private void renderShield() {
        if (shield == null) return;
        shield.setText(on ? "Metti in pausa filtro pixel" : "Attiva filtro pixel per questo sito");
        shield.setEnabled(visible && ready && browserCommit != null);
        status.setText(on ? "Filtro pixel mirato attivo per questo documento" : "Anteprima interna · Filtro pixel disattivato");
    }

    private void resetCommit() {
        generation++;
        browserCommit = null;
        on = false;
        if (policy != null) policy.revoke();
        renderShield();
    }

    private void connectFilter(GeckoRuntime runtime) {
        try { System.loadLibrary("brave_probe"); }
        catch (LinkageError unavailable) { return; }
        runtime.getWebExtensionController().ensureBuiltIn("resource://android/assets/public-tracker/",
            "adskill-public-pixels@aivexus.test").accept(installed -> {
                if (isDestroyed()) return;
                extension = installed;
                session.getWebExtensionController().setMessageDelegate(installed, new WebExtension.MessageDelegate() {
                    @Override public GeckoResult<Object> onMessage(String app, Object message, WebExtension.MessageSender sender) {
                        if (!"pixelproof".equals(app) || sender.session != session || !sender.isTopLevel()
                                || sender.environmentType != WebExtension.MessageSender.ENV_TYPE_CONTENT_SCRIPT
                                || !(message instanceof org.json.JSONObject obj) || engine.getSession() != session
                                || !current.equals(sender.url) || !current.equals(obj.optString("url")))
                            return GeckoResult.fromValue(false);
                        var documentId = obj.optString("id");
                        int tab = obj.optInt("tab", -1);
                        if (browserCommit != null && browserCommit.documentId().equals(documentId)
                                && tab == browserCommit.tab()) return GeckoResult.fromValue(true);
                        // A new browser-owned commit never inherits this document's grant.
                        resetCommit();
                        browserCommit = new PublicTrackerGrant.Commit(session, generation, tab, documentId, current,
                                CommittedPublicDocument.ordinaryAddress(current) && obj.optBoolean("ordinary"));
                        policy.committed(browserCommit);
                        if (!browserCommit.ordinary()) browserCommit = null;
                        renderShield();
                        return GeckoResult.fromValue(browserCommit != null);
                    }
                }, "pixelproof");
                installed.setMessageDelegate(new WebExtension.MessageDelegate() {
                    @Override public GeckoResult<Object> onMessage(String app, Object message, WebExtension.MessageSender sender) {
                        if (!"pixelfilter".equals(app) || sender.session != null || !visible || !ready || !on
                                || !(message instanceof org.json.JSONObject obj)) return GeckoResult.fromValue(false);
                        var e = new PublicTrackerGrant.Event(obj.optInt("tab", -1), obj.optString("id"),
                                obj.optString("doc"), obj.optString("origin"), obj.optString("url"),
                                obj.optString("method"), obj.optString("kind"), obj.optInt("frame", -2),
                                obj.optInt("parent", -2), !obj.optBoolean("ordinary"), !obj.optBoolean("firstLeg"));
                        var input = policy.admit(engine.getSession(), e);
                        if (input == null) return GeckoResult.fromValue(false);
                        GeckoResult<Object> reply = new GeckoResult<>();
                        try {
                            worker.execute(() -> {
                                int verdict = matchEveryday(input.target(), input.source());
                                android.util.Log.i("ADSKILL_PIXEL_INTERNAL", verdict == 1 ? "PIXEL_MATCH_BLOCK" : "PIXEL_MATCH_FALLBACK");
                                runOnUiThread(() -> reply.complete(verdict == 1 && visible && on
                                        && policy.current(engine.getSession(), input)));
                            });
                        } catch (java.util.concurrent.RejectedExecutionException busy) { return GeckoResult.fromValue(false); }
                        return reply;
                    }
                }, "pixelfilter");
                worker.execute(() -> {
                    boolean initialized = startEverydayMatcher() == 1;
                    for (int attempt = 0; initialized && attempt < 30; attempt++) {
                        int selftest = matchEveryday("https://www.google-analytics.com/collect", "https://www.mozilla.org/");
                        if (selftest == 1) {
                            runOnUiThread(() -> { if (!isDestroyed()) { ready = true; renderShield(); } });
                            return;
                        }
                        if (selftest == 0) return;
                        android.os.SystemClock.sleep(10);
                    }
                });
            }, ignored -> {});
    }

    @Override protected void onResume() {
        super.onResume();
        visible = true;
        renderShield();
    }

    @Override protected void onPause() {
        visible = false;
        if (policy != null) {
            policy.revoke();
            policy.committed(browserCommit);
        }
        on = false;
        renderShield();
        super.onPause();
    }

    @Override protected void onDestroy() {
        if (extension != null) {
            extension.setMessageDelegate(null,"pixelfilter");
            session.getWebExtensionController().setMessageDelegate(extension,null,"pixelproof");
        }
        worker.shutdownNow();
        if (engine != null) engine.releaseSession();
        if (session != null) session.close();
        super.onDestroy();
    }
}
