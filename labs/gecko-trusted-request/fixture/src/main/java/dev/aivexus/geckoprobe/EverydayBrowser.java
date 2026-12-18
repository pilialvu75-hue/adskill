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
    private Button back, forward, reload;
    private TextView titleView;
    private long selectionEpoch;
    private final java.util.LinkedHashMap<GeckoSession, Tab> tabs = new java.util.LinkedHashMap<>();
    private int serial;
    private static final class Tab {
        final int label;
        String address = "", title = "";
        boolean back, forward;
        PublicTrackerGrant.Commit proof;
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
    private WebExtension extension;
    private boolean visible, ready, on;
    private long generation;
    private EverydayAttachment downloads;
    private WebExtension.Port downloadProofPort;
    private final android.os.Handler downloadUi = new android.os.Handler(android.os.Looper.getMainLooper());
    private final java.util.Map<String, Runnable> pendingDownloadProof = new java.util.HashMap<>();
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
        titleView = new TextView(this);
        titleView.setSingleLine(true);
        titleView.setEllipsize(android.text.TextUtils.TruncateAt.END);
        titleView.setText("Pagina: nuova scheda");
        root.addView(titleView);
        setContentView(root);
        runtime = Probe.openEverydayRuntime(getApplicationContext());
        if (runtime == null) {
            status.setText("Riavvia ADS Kill prima di passare dal test sintetico alla navigazione reale.");
            return;
        }
        engine = new GeckoView(this);
        engine.setImportantForAutofill(android.view.View.IMPORTANT_FOR_AUTOFILL_YES);
        engine.setAutofillEnabled(false);
        var autofill = new Button(this);
        autofill.setText("Attiva compilazione automatica Android");
        autofill.setOnClickListener(v -> {
            boolean enable = !engine.getAutofillEnabled();
            engine.setAutofillEnabled(enable);
            autofill.setText(enable ? "Disattiva compilazione automatica Android"
                    : "Attiva compilazione automatica Android");
        });
        autofill.setImportantForAutofill(android.view.View.IMPORTANT_FOR_AUTOFILL_NO);
        root.addView(autofill);
        if (getPackageName().endsWith(".bravelab")
                && (getApplicationInfo().flags & android.content.pm.ApplicationInfo.FLAG_DEBUGGABLE) != 0
                && new java.io.File(getFilesDir(), "everyday-controlled-https/run-controlled").isFile()) {
            engine.addOnLayoutChangeListener((v, l, t, r, b, ol, ot, or, ob) -> {
                int[] loc = new int[2];
                engine.getLocationOnScreen(loc);
                android.util.Log.i("ADSKILL_GECKO_AUTH", "fixture_surface " + loc[0] + " " + loc[1]);
            });
        }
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
        toolbar.setImportantForAutofill(android.view.View.IMPORTANT_FOR_AUTOFILL_NO_EXCLUDE_DESCENDANTS);
        address = dev.aivexus.adskill.BrowserAddressToolbar.attach(this, toolbar, this::submit);
        root.addView(toolbar);
        var navigation = new LinearLayout(this);
        back = action(navigation, "Indietro", () -> {
            if (session != null && tabs.get(session).back) { resetCommit(); session.goBack(); }
        });
        forward = action(navigation, "Avanti", () -> {
            if (session != null && tabs.get(session).forward) { resetCommit(); session.goForward(); }
        });
        reload = action(navigation, "Ricarica", () -> {
            if (session != null && !current.isEmpty()) { resetCommit(); session.reload(); }
        });
        action(navigation, "Schede Gecko", this::showTabs);
        root.addView(navigation);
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
        addBalanced(links, saveSite);
        addBalanced(links, favorites);
        action(links, "Lettore Tor", () -> {
            // Intent carries no URL, history, cookies, headers, or session ID.
            startActivity(new android.content.Intent(this, dev.aivexus.adskill.TorReaderActivity.class));
        });
        root.addView(links);
        root.addView(engine, new LinearLayout.LayoutParams(-1, 0, 1));
        downloads = new EverydayAttachment(this, runtime);
        openTab();
        connectFilter(runtime);
    }

    private Button action(LinearLayout row, String label, Runnable click) {
        var button = new Button(this);
        button.setText(label);
        button.setOnClickListener(view -> click.run());
        addBalanced(row, button);
        return button;
    }

    private static void addBalanced(LinearLayout row, Button button) {
        button.setAllCaps(false);
        button.setMinWidth(0);
        button.setMinimumWidth(0);
        button.setPadding(3, 0, 3, 0);
        row.addView(button, new LinearLayout.LayoutParams(0,-2,1));
    }

    private static String safeTitle(String title) {
        if (title == null) return "";
        var result = new StringBuilder();
        title.codePoints().filter(ch -> !Character.isISOControl(ch)
                && Character.getType(ch) != Character.FORMAT).limit(96).forEach(result::appendCodePoint);
        return result.toString().strip();
    }

    private void renderPosition() {
        var tab = tabs.get(session);
        if (tab == null || titleView == null) return;
        titleView.setText("Pagina: " + (tab.title.isEmpty() ? (tab.address.isEmpty() ? "nuova scheda" : tab.address) : tab.title));
        back.setEnabled(tab.back);
        forward.setEnabled(tab.forward);
        reload.setEnabled(!tab.address.isEmpty());
    }

    private void openTab() {
        var candidate = new GeckoSession();
        var tab = new Tab(++serial);
        tabs.put(candidate, tab);
        candidate.setContentDelegate(new GeckoSession.ContentDelegate() {
            @Override public void onTitleChange(GeckoSession source, String title) {
                if (source != candidate || !tabs.containsKey(candidate)) return;
                tab.title = safeTitle(title);
                if (source == session) renderPosition();
            }
            @Override public void onContextMenu(GeckoSession source, int x, int y, ContextElement element) {
                var proof = browserCommit;
                if (source != candidate || candidate != session || !visible || proof == null || downloads == null)
                    return;
                long selected = selectionEpoch, navigation = generation;
                var origin = new HttpsNavigation(false).parse(proof.document());
                if (origin == null || !current.equals(proof.document())) return;
                var lease = new EverydayAttachment.Lease(proof, origin.origin(), selected, navigation);
                downloads.offer(lease, element.linkUri);
            }
        });
        candidate.setNavigationDelegate(new GeckoSession.NavigationDelegate() {
            @Override public GeckoResult<AllowOrDeny> onLoadRequest(GeckoSession source, LoadRequest req) {
                if (source != candidate || req.target == TARGET_WINDOW_NEW || !(EverydayAddress.allowed(req.uri) || qaAutofillUrl(req.uri)))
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
                    tab.title = "";
                    if (source == session) resetCommit();
                }
                tab.address = url;
                if (source == session) {
                    current = url;
                    if (!address.hasFocus()) address.setText(current);
                    renderPosition();
                }
            }
            @Override public void onCanGoBack(GeckoSession source, boolean canGoBack) {
                if (source != candidate) return;
                tab.back = canGoBack;
                if (source == session) renderPosition();
            }
            @Override public void onCanGoForward(GeckoSession source, boolean canGoForward) {
                if (source != candidate) return;
                tab.forward = canGoForward;
                if (source == session) renderPosition();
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
        invalidateDownloads(false);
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
        renderPosition();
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

    private boolean qaAutofillUrl(String url) {
        return getPackageName().endsWith(".bravelab")
                && (getApplicationInfo().flags & android.content.pm.ApplicationInfo.FLAG_DEBUGGABLE) != 0
                && new java.io.File(getFilesDir(), "everyday-controlled-https/run-autofill").isFile()
                && java.util.Set.of("https://localhost:18443/login", "https://localhost:18443/submit",
                    "https://localhost:18443/success", "https://localhost:18443/logout").contains(url);
    }

    private void submit() {
        String requested = address.getText().toString();
        if ("https://localhost:18443/login".equals(requested) && qaAutofillUrl(requested)) {
            address.clearFocus();
            getSystemService(android.view.inputmethod.InputMethodManager.class)
                    .hideSoftInputFromWindow(address.getWindowToken(), 0);
            resetCommit();
            session.loadUri(requested);
            return;
        }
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
        invalidateDownloads(false);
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
                    @Override public void onConnect(WebExtension.Port port) {
                        downloadProofPort = port;
                        port.setDelegate(new WebExtension.PortDelegate() {
                            @Override public void onPortMessage(Object message, WebExtension.Port source) {
                                if (source != downloadProofPort || !(message instanceof org.json.JSONObject row)) return;
                                var accepted = pendingDownloadProof.remove(row.optString("nonce"));
                                if (accepted != null && row.optBoolean("current")) accepted.run();
                            }
                            @Override public void onDisconnect(WebExtension.Port source) {
                                if (downloadProofPort == source) {
                                    downloadProofPort = null;
                                    pendingDownloadProof.clear();
                                }
                            }
                        });
                    }
                }, "attachmentproof");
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
        invalidateDownloads(true);
        if (policy != null) {
            policy.revoke();
            policy.committed(browserCommit);
        }
        on = false;
        renderShield();
        super.onPause();
    }

    boolean leaseCurrent(EverydayAttachment.Lease lease, boolean foreground) {
        return lease != null && (!foreground || visible) && !isDestroyed() && !isFinishing()
            && lease.commit() == browserCommit && lease.commit().session() == session && session != null
            && engine.getSession() == session && lease.selection() == selectionEpoch
            && lease.generation() == generation && current.equals(lease.commit().document());
    }

    void verifyForDownload(EverydayAttachment.Lease lease, Runnable accepted) {
        if (!leaseCurrent(lease, true) || downloadProofPort == null) {
            android.util.Log.i("ADSKILL_EVERYDAY_DL","ATTACH_PROOF_UNAVAILABLE");
            return;
        }
        String nonce = java.util.UUID.randomUUID().toString();
        try {
            var request = new org.json.JSONObject();
            request.put("nonce", nonce);
            request.put("tab", lease.commit().tab());
            request.put("id", lease.commit().documentId());
            request.put("url", lease.commit().document());
            pendingDownloadProof.put(nonce, () -> {
                if (leaseCurrent(lease, true)) {
                    android.util.Log.i("ADSKILL_EVERYDAY_DL","ATTACH_PROOF_VERIFIED");
                    accepted.run();
                }
            });
            downloadUi.postDelayed(() -> pendingDownloadProof.remove(nonce), 1500);
            downloadProofPort.postMessage(request);
        } catch (org.json.JSONException | RuntimeException stale) {
            pendingDownloadProof.remove(nonce);
        }
    }

    private void invalidateDownloads(boolean background) {
        pendingDownloadProof.clear();
        if (downloads != null) downloads.invalidate(background);
    }

    @Override protected void onActivityResult(int request, int result, android.content.Intent data) {
        super.onActivityResult(request, result, data);
        if (request == PICK_SAVED) {
            if (request != PICK_SAVED || result != RESULT_OK || data == null || session == null) return;
            String link = data.getStringExtra(dev.aivexus.adskill.SavedLinksActivity.LINK);
            String origin = publicOrigin(link);
            if (origin == null || !(origin.equals(link) || origin.substring(0, origin.length() - 1).equals(link))) {
                android.widget.Toast.makeText(this, "In questa anteprima si riaprono solo le home HTTPS salvate",
                        android.widget.Toast.LENGTH_LONG).show();
                return;
            }
            address.setText(origin);
            submit();
            return;
        }
        if (downloads != null) downloads.onActivityResult(request, result, data);
    }

    @Override protected void onDestroy() {
        invalidateDownloads(false);
        if (extension != null) {
            extension.setMessageDelegate(null,"attachmentproof");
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
