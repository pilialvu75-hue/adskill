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
    private GeckoRuntime runtime;
    private Button back;
    private long selectionEpoch;
    private final java.util.LinkedHashMap<GeckoSession, Tab> tabs = new java.util.LinkedHashMap<>();
    private int serial;
    private static final class Tab {
        final int label;
        String address = "";
        boolean back;
        PublicTrackerGrant.Commit proof;
        final java.util.LinkedHashSet<String> recent = new java.util.LinkedHashSet<>();
        Tab(int label) { this.label = label; }
    }
    private GeckoView engine;
    private EditText address;
    private String current = "";
    private Button shield;
    private TextView status;
    private PublicTrackerGrant policy;
    private PublicTrackerGrant.Commit browserCommit;
    private static final int PICK_SAVED = 420;
    private Button saveSite;
    private boolean keepRecent;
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
        runtime = Probe.openEverydayRuntime(getApplicationContext());
        if (runtime == null) {
            status.setText("Riavvia ADS Kill prima di passare dal test sintetico alla navigazione reale.");
            return;
        }
        engine = new GeckoView(this);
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
                long selectedVersion = selectionEpoch;
                new android.app.AlertDialog.Builder(this)
                    .setTitle("Attivare il filtro per questo sito?")
                    .setMessage(site.origin() + "\\nSolo alcuni pixel di tracciamento di terze parti. Non è Brave Shields.")
                    .setNegativeButton("Annulla", null)
                    .setPositiveButton("Attiva", (dialog, which) -> {
                        if (visible && ready && selectionEpoch == selectedVersion && browserCommit == expected && policy.enable(engine.getSession(), expected))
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
        back = new Button(this);
        back.setText("Indietro");
        back.setEnabled(false);
        back.setOnClickListener(v -> session.goBack());
        root.addView(back);
        var picker = new Button(this);
        picker.setText("Schede Gecko");
        picker.setOnClickListener(v -> showTabs());
        root.addView(picker);
        saveSite = new Button(this);
        saveSite.setText("Salva sito");
        saveSite.setEnabled(false);
        saveSite.setOnClickListener(v -> {
            String origin = currentSavableOrigin();
            if (origin != null)
                dev.aivexus.adskill.SavedLinksActivity.savePublicOrigin(this, origin);
        });
        var favorites = new Button(this);
        favorites.setText("Link salvati");
        favorites.setOnClickListener(v -> startActivityForResult(new android.content.Intent(this,
                dev.aivexus.adskill.SavedLinksActivity.class).putExtra(
                        dev.aivexus.adskill.SavedLinksActivity.GECKO_HOME_ONLY, true), PICK_SAVED));
        var links = new LinearLayout(this);
        links.addView(saveSite);
        links.addView(favorites);
        var history = new Button(this);
        history.setText("Cronologia");
        history.setOnClickListener(v -> showRecent());
        links.addView(history);
        root.addView(links);
        root.addView(engine, new LinearLayout.LayoutParams(-1, 0, 1));
        openTab();
        connectFilter(runtime);
    }

    private void openTab() {
        var candidate = new GeckoSession();
        var tab = new Tab(++serial);
        tabs.put(candidate, tab);
        candidate.setNavigationDelegate(new GeckoSession.NavigationDelegate() {
            @Override public GeckoResult<AllowOrDeny> onLoadRequest(GeckoSession source, LoadRequest req) {
                if (source != candidate || req.target == TARGET_WINDOW_NEW || !EverydayAddress.allowed(req.uri))
                    return GeckoResult.deny();
                tab.proof = null;
                if (source == session) resetCommit();
                return GeckoResult.allow();
            }
            @Override public void onLocationChange(GeckoSession source, String url,
                    java.util.List<GeckoSession.PermissionDelegate.ContentPermission> permissions, Boolean gesture) {
                if (source != candidate || !EverydayAddress.allowed(url)) return;
                if (!tab.address.equals(url)) {
                    tab.proof = null;
                    if (source == session) resetCommit();
                }
                tab.address = url;
                if (source == session) {
                    current = url;
                    if (!address.hasFocus()) address.setText(current);
                }
            }
            @Override public void onCanGoBack(GeckoSession source, boolean canGoBack) {
                if (source != candidate) return;
                tab.back = canGoBack;
                if (source == session) back.setEnabled(canGoBack);
            }
        });
        if (extension != null) bindContent(extension, candidate);
        candidate.open(runtime);
        chooseTab(candidate);
    }

    private void chooseTab(GeckoSession next) {
        var tab = tabs.get(next);
        if (tab == null) return;
        if (policy != null) policy.revoke();
        selectionEpoch++;
        on = false;
        browserCommit = tab.proof;
        policy = new PublicTrackerGrant(next);
        policy.committed(browserCommit);
        if (session != null) engine.releaseSession();
        session = next;
        engine.setSession(next);
        current = tab.address;
        address.setText(current);
        back.setEnabled(tab.back);
        renderShield();
    }

    private void showTabs() {
        var choices = new java.util.ArrayList<>(tabs.keySet());
        String[] labels = choices.stream().map(item -> "Scheda Gecko " + tabs.get(item).label)
                .toArray(String[]::new);
        new android.app.AlertDialog.Builder(this).setTitle("Schede Gecko")
            .setItems(labels, (dialog, index) -> chooseTab(choices.get(index)))
            .setNeutralButton("Nuova scheda Gecko", (dialog, which) -> { if (tabs.size() < 4) openTab(); })
            .setNegativeButton("Chiudi scheda Gecko", (dialog, which) -> {
                var closed = session;
                engine.releaseSession();
                session = null;
                tabs.remove(closed);
                if (extension != null) closed.getWebExtensionController().setMessageDelegate(extension, null, "pixelproof");
                closed.close();
                if (tabs.isEmpty()) openTab(); else chooseTab(tabs.keySet().iterator().next());
            }).show();
    }

    private void showRecent() {
        var dialog = new android.app.AlertDialog.Builder(this).setTitle("Cronologia della scheda");
        if (!keepRecent) {
            dialog.setMessage("Disattivata. Se la attivi, ricorda solo i siti visitati da ora in poi. "
                    + "Si cancella chiudendo la scheda o l’app.").setPositiveButton("Attiva cronologia",
                            (d, i) -> keepRecent = true);
        } else {
            var tab = tabs.get(session);
            String[] sites = tab == null ? new String[0] : tab.recent.toArray(String[]::new);
            if (sites.length == 0) dialog.setMessage("Nessun sito registrato nella scheda");
            else dialog.setItems(sites, (d, i) -> {
                if (!keepRecent || tabs.get(session) != tab || !tab.recent.contains(sites[i])) return;
                address.setText(sites[i]);
                submit();
            });
            dialog.setNeutralButton("Disattiva e svuota", (d, i) -> {
                keepRecent = false;
                for (Tab each : tabs.values()) each.recent.clear();
            });
        }
        dialog.setNegativeButton("Chiudi", null).show();
    }

    private void recordRecent(Tab tab) {
        if (!keepRecent || !visible || tabs.get(session) != tab) return;
        String origin = currentSavableOrigin();
        if (origin == null) return;
        tab.recent.remove(origin);
        tab.recent.add(origin);
        if (tab.recent.size() > 30) tab.recent.remove(tab.recent.iterator().next());
    }

    private static String publicOrigin(String url) {
        if (url == null || !CommittedPublicDocument.ordinaryAddress(url) || !EverydayAddress.allowed(url)) return null;
        try {
            var uri = java.net.URI.create(url);
            if (uri.getHost() == null || uri.getRawUserInfo() != null
                    || uri.getRawQuery() != null || uri.getRawFragment() != null) return null;
            return "https://" + uri.getHost().toLowerCase(java.util.Locale.ROOT)
                    + (uri.getPort() < 0 || uri.getPort() == 443 ? "" : ":" + uri.getPort()) + "/";
        } catch (IllegalArgumentException invalid) { return null; }
    }

    private String currentSavableOrigin() {
        var proof = browserCommit;
        if (!visible || proof == null || !proof.ordinary() || session == null
                || !tabs.containsKey(session) || tabs.get(session).proof != proof) return null;
        String shown = tabs.get(session).address;
        return proof.session() == session && proof.document().equals(shown) ? publicOrigin(shown) : null;
    }

    @Override protected void onActivityResult(int requestCode, int resultCode, android.content.Intent data) {
        super.onActivityResult(requestCode, resultCode, data);
        if (requestCode != PICK_SAVED || resultCode != RESULT_OK || data == null || session == null) return;
        String link = data.getStringExtra(dev.aivexus.adskill.SavedLinksActivity.LINK);
        String origin = publicOrigin(link);
        if (origin == null || !(origin.equals(link) || origin.substring(0, origin.length() - 1).equals(link))) {
            android.widget.Toast.makeText(this, "In questa anteprima si riaprono solo le home HTTPS salvate",
                    android.widget.Toast.LENGTH_LONG).show();
            return;
        }
        address.setText(origin);
        submit();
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
        if (saveSite != null) saveSite.setEnabled(currentSavableOrigin() != null);
        if (shield == null) return;
        shield.setText(on ? "Metti in pausa filtro pixel" : "Attiva filtro pixel per questo sito");
        shield.setEnabled(visible && ready && browserCommit != null);
        status.setText(on ? "Filtro pixel mirato attivo per questo documento" : "Anteprima interna · Filtro pixel disattivato");
    }

    private void resetCommit() {
        generation++;
        browserCommit = null;
        if (session != null && tabs.containsKey(session)) tabs.get(session).proof = null;
        on = false;
        if (policy != null) policy.revoke();
        renderShield();
    }

    private void bindContent(WebExtension installed, GeckoSession candidate) {
        candidate.getWebExtensionController().setMessageDelegate(installed, new WebExtension.MessageDelegate() {
            @Override public GeckoResult<Object> onMessage(String app, Object message, WebExtension.MessageSender sender) {
                if (!"pixelproof".equals(app) || sender.session != candidate || candidate != session || !sender.isTopLevel()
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
                tabs.get(candidate).proof = browserCommit;
                recordRecent(tabs.get(candidate));
                renderShield();
                return GeckoResult.fromValue(browserCommit != null);
            }
        }, "pixelproof");
    }

    private void connectFilter(GeckoRuntime runtime) {
        try { System.loadLibrary("brave_probe"); }
        catch (LinkageError unavailable) { return; }
        runtime.getWebExtensionController().ensureBuiltIn("resource://android/assets/public-tracker/",
            "adskill-public-pixels@aivexus.test").accept(installed -> {
                if (isDestroyed()) return;
                extension = installed;
                for (GeckoSession tab : tabs.keySet()) bindContent(installed, tab);
                installed.setMessageDelegate(new WebExtension.MessageDelegate() {
                    @Override public GeckoResult<Object> onMessage(String app, Object message, WebExtension.MessageSender sender) {
                        if (!"pixelfilter".equals(app) || sender.session != null || !visible || !ready || !on
                                || !(message instanceof org.json.JSONObject obj)) return GeckoResult.fromValue(false);
                        var e = new PublicTrackerGrant.Event(obj.optInt("tab", -1), obj.optString("id"),
                                obj.optString("doc"), obj.optString("origin"), obj.optString("url"),
                                obj.optString("method"), obj.optString("kind"), obj.optInt("frame", -2),
                                obj.optInt("parent", -2), !obj.optBoolean("ordinary"), !obj.optBoolean("firstLeg"));
                        var evaluator = policy;
                        long selectedVersion = selectionEpoch;
                        var input = evaluator.admit(engine.getSession(), e);
                        if (input == null) return GeckoResult.fromValue(false);
                        GeckoResult<Object> reply = new GeckoResult<>();
                        try {
                            worker.execute(() -> {
                                int verdict = matchEveryday(input.target(), input.source());
                                android.util.Log.i("ADSKILL_PIXEL_INTERNAL", verdict == 1 ? "PIXEL_MATCH_BLOCK" : "PIXEL_MATCH_FALLBACK");
                                runOnUiThread(() -> reply.complete(verdict == 1 && visible && on
                                        && selectionEpoch == selectedVersion && policy == evaluator
                                        && evaluator.current(engine.getSession(), input)));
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
            for (GeckoSession tab : tabs.keySet()) tab.getWebExtensionController().setMessageDelegate(extension,null,"pixelproof");
        }
        worker.shutdownNow();
        if (engine != null) engine.releaseSession();
        for (GeckoSession tab : tabs.keySet()) tab.close();
        tabs.clear();
        super.onDestroy();
    }
}
