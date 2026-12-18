package dev.aivexus.geckoprobe;

import android.app.Activity;
import android.os.Bundle;
import android.util.Log;
import org.mozilla.geckoview.*;
import java.io.File;
import java.io.FileOutputStream;

public final class Probe extends Activity {
    private static final String TAG = "ADSKILL_GECKO";
    private GeckoView view;
    private WebExtension extension;
    private final java.util.ArrayList<Tab> tabs = new java.util.ArrayList<>();
    private Tab selected;
    private long visibleEpoch;
    private int serial;
    private android.widget.Button tabButton, backButton, forwardButton;
    private android.app.AlertDialog consent;
    private static final class Tab {
        final GeckoSession session = new GeckoSession();
        final RequestBoundary boundary = new RequestBoundary(true);
        final CommittedPublicDocument persistence = new CommittedPublicDocument(session);
        long nativeGeneration;
        final boolean filtering;
        final int id;
        final HttpsNavigation policy = new HttpsNavigation(true);
        String loading = "", location = "", priorCommit = "", nextCommit = "";
        boolean navigating, committed, back, forward;
        long epoch;
        long approvedFixtureEpoch = -1;
        GeckoSession.HistoryDelegate.HistoryList historyState;
        int engineTab = -1;
        Tab(int id, boolean filtering) { this.id = id; this.filtering = filtering; }
    }
    private static GeckoRuntime fixtureRuntime, everydayRuntime;
    static GeckoRuntime openEverydayRuntime(android.content.Context context) {
        if (fixtureRuntime != null) return null;
        if (everydayRuntime == null) {
            // Only the emulator's app-private test harness can select this separate profile.
            // No Intent flag and never import the root into the ordinary profile.
            var candidate = new File(context.getFilesDir(), "everyday-controlled-https");
            boolean controlled = "ranchu".equals(android.os.Build.HARDWARE)
                    && (context.getApplicationInfo().flags & android.content.pm.ApplicationInfo.FLAG_DEBUGGABLE) != 0
                    && new File(candidate, "run-controlled").isFile();
            var profile = controlled ? candidate : new File(context.getFilesDir(), "everyday-no-fixture-root");
            if (!profile.isDirectory() && !profile.mkdirs()) return null;
            everydayRuntime = GeckoRuntime.create(context, new GeckoRuntimeSettings.Builder()
                    .arguments(new String[]{"-profile", profile.getAbsolutePath()}).build());
        }
        return everydayRuntime;
    }
    private android.widget.EditText address;
    private volatile boolean rendererReady;
    private static final String TOP = "https://localhost:18443/page";
    private static final String COLLECTOR = "https://localhost:18444";
    private static native int startMatcher();
    private static native int runMatcher(String target, String source, int kind);
    private final java.util.concurrent.ThreadPoolExecutor work = new java.util.concurrent.ThreadPoolExecutor(
            1, 1, 0, java.util.concurrent.TimeUnit.MILLISECONDS,
            new java.util.concurrent.ArrayBlockingQueue<>(4));

    @Override public void onCreate(Bundle state) {
        super.onCreate(state);
        try {
            Log.i(TAG, "START_ACTIVITY");
            if (everydayRuntime != null) { finish(); return; }
            System.loadLibrary("brave_probe");
            Log.i(TAG, "NATIVE_LOADED");
            if (fixtureRuntime == null) {
                var context = getApplicationContext();
                var profile = new File(context.getFilesDir(), "synthetic");
                if (!profile.isDirectory() && !profile.mkdirs()) throw new IllegalStateException();
                try (var source = context.getAssets().open("cert9.db");
                     var sink = new FileOutputStream(new File(profile, "cert9.db"))) {
                    source.transferTo(sink);
                }
                fixtureRuntime = GeckoRuntime.create(context, new GeckoRuntimeSettings.Builder()
                        .arguments(new String[] { "-profile", profile.getAbsolutePath() }).build());
            }
            var runtime = fixtureRuntime;
            view = new GeckoView(this);
            var shell = new android.widget.LinearLayout(this);
            shell.setOrientation(android.widget.LinearLayout.VERTICAL);
            getWindow().setSoftInputMode(android.view.WindowManager.LayoutParams.SOFT_INPUT_ADJUST_RESIZE);
            if (android.os.Build.VERSION.SDK_INT >= 30) {
                getWindow().setDecorFitsSystemWindows(false);
                shell.setOnApplyWindowInsetsListener((v, insets) -> {
                    var bounds = insets.getInsets(android.view.WindowInsets.Type.systemBars()
                            | android.view.WindowInsets.Type.displayCutout() | android.view.WindowInsets.Type.ime());
                    v.setPadding(bounds.left, bounds.top, bounds.right, bounds.bottom);
                    return android.view.WindowInsets.CONSUMED;
                });
            } else shell.setFitsSystemWindows(true);
            var tools = new android.widget.LinearLayout(this);
            address = dev.aivexus.adskill.BrowserAddressToolbar.attach(this, tools, this::openFromToolbar);
            tabButton = new android.widget.Button(this);
            tabButton.setText("Schede");
            tabButton.setContentDescription("Schede");
            tabButton.setEnabled(false);
            tabButton.setOnClickListener(v -> showTabs());
            tools.addView(tabButton);
            shell.addView(tools);
            var nav = new android.widget.LinearLayout(this);
            backButton = navigationButton(nav, "←", "Indietro", false);
            forwardButton = navigationButton(nav, "→", "Avanti", true);
            shell.addView(nav);
            shell.addView(view, new android.widget.LinearLayout.LayoutParams(-1, 0, 1));
            setContentView(shell);
            address.setEnabled(false);
            runtime.getWebExtensionController().ensureBuiltIn(
                    "resource://android/assets/probe/", "controlled-probe@aivexus.test")
                .accept(installed -> {
                    if (isDestroyed()) return;
                    extension = installed;
                    Log.i(TAG, "EXTENSION_READY");
                    extension.setMessageDelegate(new WebExtension.MessageDelegate() {
                        @Override public GeckoResult<Object> onMessage(String app, Object payload,
                                WebExtension.MessageSender sender) {
                            if (!"probe".equals(app) || !(payload instanceof org.json.JSONObject row))
                                return GeckoResult.fromValue(null);
                            // Only the fixture labels, never raw request URLs, are logged.
                            var labels = new org.json.JSONObject();
                            for (String key : new String[] {"case", "type", "method", "frame", "parent",
                                    "origin", "document", "tab", "redirected", "privateFlag"})
                                try { labels.put(key, row.opt(key)); } catch (org.json.JSONException ignored) {}
                            Log.i(TAG, labels.toString());
                            int id = row.optInt("tabId", -1);
                            if (id < 0) return GeckoResult.fromValue(null);
                            Tab tab = null;
                            for (Tab candidate : tabs) if (candidate.engineTab == id) {
                                if (tab != null) return GeckoResult.fromValue(null);
                                tab = candidate;
                            }
                            if (tab == null) return GeckoResult.fromValue(null);
                            var boundary = tab.boundary;
                            if ("main_frame".equals(row.optString("type"))) {
                                boundary.invalidate();
                                return GeckoResult.fromValue(null);
                            }
                            if (tab != selected) return GeckoResult.fromValue(null);
                            RequestBoundary.Kind kind = switch (row.optString("type")) {
                                case "script" -> RequestBoundary.Kind.SCRIPT;
                                case "image" -> RequestBoundary.Kind.IMAGE;
                                case "stylesheet" -> RequestBoundary.Kind.STYLESHEET;
                                default -> null;
                            };
                            var input = boundary.forMatcher(new RequestBoundary.Request(
                                    row.optString("rawTarget"), row.optString("rawDocument"), row.optString("rawOrigin"),
                                    kind, row.optString("method"), row.optInt("tabId", -1), row.optInt("frameId", -2),
                                    row.optInt("parentFrameId", -2), !"false".equals(row.optString("privateFlag")),
                                    row.optBoolean("redirected", true)));
                            if (input == null) {
                                if ("/denied.js".equals(row.optString("case")) && !tab.filtering)
                                    Log.i(TAG, "NO_GRANT_TAB=" + tab.id);
                                return GeckoResult.fromValue(null);
                            }
                            final Tab decisionTab = tab;
                            final int uiTab = tab.id;
                            int which = switch (row.optString("case")) {
                                case "/denied.js" -> 1;
                                case "/denied-exception.js" -> 2;
                                default -> 0;
                            };
                            GeckoResult<Object> decision = new GeckoResult<>();
                            try {
                                work.execute(() -> {
                                    long start = System.nanoTime();
                                    long cpuStart = android.os.Debug.threadCpuTimeNanos();
                                    int verdict = boundary.current(input)
                                        ? runMatcher(input.target(), input.source(), input.kind().ordinal()) : -1;
                                    long micros = (System.nanoTime() - start) / 1000;
                                    Log.i(TAG, "matcher fixture=" + which + " result=" + verdict
                                            + " callback_us=" + micros + " worker_cpu_us=" + (android.os.Debug.threadCpuTimeNanos() - cpuStart) / 1000 + " ui_tab=" + uiTab);
                                    runOnUiThread(() -> decision.complete(verdict == 1 && selected == decisionTab && boundary.current(input)));
                                });
                            } catch (java.util.concurrent.RejectedExecutionException busy) {
                                return GeckoResult.fromValue(null);
                            }
                            return decision;
                        }
                    }, "probe");
                    work.execute(() -> {
                        long before = android.os.Debug.getPss();
                        long start = System.nanoTime();
                        int started = startMatcher();
                        boolean ready = false;
                        // The bounded matcher constructs its engine off-thread.
                        // A bounded warmup avoids claiming protection while cold.
                        for (int attempt = 0; started == 1 && attempt < 20; attempt++) {
                            int match = runMatcher(COLLECTOR + "/denied.js", TOP, 0);
                            if (match == 1 && runMatcher(COLLECTOR + "/denied-exception.js", TOP, 0) == 0) { ready = true; break; }
                            if (match == 0) break;
                            android.os.SystemClock.sleep(10);
                        }
                        long after = android.os.Debug.getPss();
                        Log.i(TAG, "matcher startup=" + started + " ready=" + ready
                                + " startup_us=" + (System.nanoTime() - start) / 1000
                                + " app_pss_before_kib=" + before + " after_kib=" + after
                                + " (snapshots, not peak)");
                        if (ready) runOnUiThread(() -> {
                            if (isDestroyed()) return;
                            rendererReady = true;
                            addTab(true);
                            address.setEnabled(true);
                            tabButton.setEnabled(true);
                            Log.i(TAG, "BRAVE_TOOLBAR_READY");
                        });
                    });
                }, error -> Log.i(TAG, "INSTALL_ERROR:" + error.getClass().getSimpleName()));
        } catch (Exception | LinkageError e) {
            Log.e(TAG, "START_ERROR:" + e.getClass().getSimpleName(), e);
        }
    }
    private void addTab(boolean filtering) {
        var tab = new Tab(++serial, filtering);
        tab.boundary.ready(rendererReady);
        tabs.add(tab);
        tab.session.getWebExtensionController().setMessageDelegate(extension, new WebExtension.MessageDelegate() {
            @Override public GeckoResult<Object> onMessage(String app, Object payload,
                    WebExtension.MessageSender sender) {
                if (!"bind".equals(app) || !tabs.contains(tab) || !tab.navigating
                        || tab.engineTab >= 0 || sender.session != tab.session
                        || !sender.isTopLevel() || sender.environmentType != WebExtension.MessageSender.ENV_TYPE_CONTENT_SCRIPT
                        || !TOP.equals(sender.url)
                        || !(payload instanceof org.json.JSONObject row)
                        || !TOP.equals(row.optString("document")))
                    return GeckoResult.fromValue(false);
                int id = row.optInt("tabId", -1);
                if (id < 0 || tabs.stream().anyMatch(other -> other.engineTab == id))
                    return GeckoResult.fromValue(false);
                tab.engineTab = id;
                maybeAuthorize(tab);
                return GeckoResult.fromValue(true);
            }
        }, "bind");
        tab.session.setContentDelegate(new GeckoSession.ContentDelegate() {
            @Override public void onContextMenu(GeckoSession source, int x, int y, ContextElement element) {
                var lease = new DownloadLease(tab, tab.epoch, visibleEpoch);
                if (source != tab.session || !canDownload(lease)) return;
                var link = downloadTarget(element.linkUri);
                if (link == null || downloadBusy) return;
                new android.app.AlertDialog.Builder(Probe.this)
                    .setTitle("Scarica allegato Gecko")
                    .setMessage("Scarica senza cookie: " + link)
                    .setNegativeButton("Annulla", null)
                    .setPositiveButton("Scarica", (dialog, which) -> {
                        if (canDownload(lease) && !downloadBusy) fetchDownload(lease, link);
                    }).show();
            }
        });
        tab.session.setNavigationDelegate(new GeckoSession.NavigationDelegate() {
            @Override public GeckoResult<AllowOrDeny> onLoadRequest(GeckoSession source, LoadRequest request) {
                return source == tab.session && tabs.contains(tab) ? requestNavigation(tab, request)
                        : GeckoResult.deny();
            }
            @Override public void onCanGoBack(GeckoSession source, boolean value) {
                tab.back = value;
                Log.i(TAG, "CAN_BACK tab=" + tab.id + " enabled=" + value);
                if (selected == tab) syncNavigation();
            }
            @Override public void onCanGoForward(GeckoSession source, boolean value) {
                tab.forward = value;
                Log.i(TAG, "CAN_FORWARD tab=" + tab.id + " enabled=" + value);
                if (selected == tab) syncNavigation();
            }
            @Override public void onLocationChange(GeckoSession source, String url,
                    java.util.List<GeckoSession.PermissionDelegate.ContentPermission> permissions, Boolean gesture) {
                if (source != tab.session || !tabs.contains(tab)) return;
                if (!tab.location.equals(url)) {
                    tab.boundary.invalidate();
                    tab.epoch++;
                }
                tab.location = tab.policy.parse(url) == null ? "" : url;
                tab.persistence.location(source, tab.nativeGeneration, tab.location);
                if (selected == tab) address.setText(tab.location);
                Log.i(TAG, "LOCATION tab=" + tab.id + " fixture=" + fixtureLabel(tab.location));
            }
        });
        tab.session.setHistoryDelegate(new GeckoSession.HistoryDelegate() {
            @Override public void onHistoryStateChange(GeckoSession source, HistoryList history) {
                if (source == tab.session && tabs.contains(tab)) {
                    tab.historyState = history;
                    Log.i(TAG, "HISTORY_STATE count=" + history.size());
                }
            }
        });
        tab.session.setProgressDelegate(new GeckoSession.ProgressDelegate() {
            @Override public void onSessionStateChange(GeckoSession source, GeckoSession.SessionState state) {
                if (source == tab.session && tabs.contains(tab) && !state.isEmpty()) tab.historyState = state;
            }
            @Override public void onPageStart(GeckoSession source, String url) {
                if (source != tab.session || !tabs.contains(tab)) return;
                tab.boundary.invalidate();
                tab.epoch++;
                tab.loading = tab.policy.parse(url) == null ? "" : url;
                tab.nativeGeneration = tab.persistence.start(source, tab.loading, CommittedPublicDocument.Surface.LAB);
                tab.persistence.location(source, tab.nativeGeneration, tab.location);
            }
            @Override public void onPageStop(GeckoSession source, boolean success) {
                if (source != tab.session || !tabs.contains(tab)) return;
                tab.committed = tab.navigating && success && TOP.equals(tab.loading) && TOP.equals(tab.location);
                tab.persistence.stop(source, tab.nativeGeneration, success);
                if (tab.persistence.currentPublic(selected == null ? null : selected.session, tab.nativeGeneration) != null)
                    throw new IllegalStateException("Synthetic navigation cannot enter public history");
                // Session-local traversal only, not the persistence seam.
                if (success && tab.loading.equals(tab.location)) tab.policy.committed(tab.location);
                if (tab.committed) maybeAuthorize(tab);
                else tab.boundary.invalidate();
            }
        });
        tab.session.open(fixtureRuntime);
        selectTab(tab);
    }

    private void maybeAuthorize(Tab tab) {
        if (!tab.committed || tab.engineTab < 0) return;
        tab.approvedFixtureEpoch = tab.epoch;
        if (tab.filtering)
            tab.boundary.authorize(new RequestBoundary.Approved(TOP, tab.engineTab, false, true));
        Log.i(TAG, "COMMITTED_TOOLBAR_DOCUMENT tab=" + tab.id + " filtered=" + tab.filtering);
    }

    private void selectTab(Tab tab) {
        if (selected != null) {
            view.releaseSession();
        }
        selected = tab;
        visibleEpoch++;
        view.setSession(tab.session);
        if (consent != null) consent.dismiss();
        address.setText(tab.location);
        syncNavigation();
        Log.i(TAG, "SELECT_TAB=" + tab.id);
    }

    private void showTabs() {
        var snapshot = new java.util.ArrayList<>(tabs);
        String[] entries = snapshot.stream().map(tab -> "Scheda " + tab.id).toArray(String[]::new);
        var dialog = new android.app.AlertDialog.Builder(this)
            .setTitle("Schede")
            .setItems(entries, (d, index) -> selectTab(snapshot.get(index)))
            .setNeutralButton("Nuova scheda", (d, which) -> { if (tabs.size() < 2) addTab(false); })
            .setNegativeButton("Chiudi corrente", (d, which) -> {
                var closed = selected;
                view.releaseSession();
                selected = null;
                destroyTab(closed);
                if (tabs.isEmpty()) addTab(true);
                else selectTab(tabs.get(0));
            }).create();
        dialog.show();
    }

    private void destroyTab(Tab tab) {
        tab.boundary.ready(false);
        tab.persistence.invalidate();
        tabs.remove(tab);
        tab.session.getWebExtensionController().setMessageDelegate(extension, null, "bind");
        tab.session.close();
        Log.i(TAG, "CLOSED_TAB=" + tab.id);
    }

    private static String fixtureLabel(String url) {
        return TOP.equals(url) ? "A" : "https://127.0.0.1:18444/cross".equals(url) ? "B" : "other";
    }

    private android.widget.Button navigationButton(android.widget.LinearLayout row, String glyph,
            String label, boolean forward) {
        var button = new android.widget.Button(this);
        button.setEnabled(false);
        button.setText(glyph);
        button.setContentDescription(label);
        button.setOnClickListener(v -> {
            var tab = selected;
            if (tab == null || !(forward ? tab.forward : tab.back)) return;
            if (consent != null) consent.dismiss();
            tab.boundary.invalidate();
            tab.persistence.invalidate();
            tab.epoch++;
            var history = tab.historyState;
            String adjacent = forward ? tab.nextCommit : tab.priorCommit;
            if (history != null) {
                int current = history.getCurrentIndex();
                int next = current + (forward ? 1 : -1);
                if (current >= 0 && current < history.size() && next >= 0 && next < history.size()
                        && tab.location.equals(history.get(current).getUri())) adjacent = history.get(next).getUri();
            }
            if (!tab.policy.historyGesture(adjacent)) {
                Log.i(TAG, "HISTORY_TARGET_UNAVAILABLE"); return;
            }
            Log.i(TAG, "HISTORY_UI direction=" + (forward ? "forward" : "back") + " fixture=" + fixtureLabel(adjacent));
            if (forward) tab.session.goForward(); else tab.session.goBack();
        });
        row.addView(button);
        return button;
    }

    private void syncNavigation() {
        backButton.setEnabled(selected != null && selected.back);
        forwardButton.setEnabled(selected != null && selected.forward);
    }

    private GeckoResult<AllowOrDeny> requestNavigation(Tab tab, GeckoSession.NavigationDelegate.LoadRequest r) {
        var result = tab.policy.decide(r.uri, tab.location, r.triggerUri, r.isDirectNavigation,
                r.isRedirect, r.hasUserGesture, r.target == GeckoSession.NavigationDelegate.TARGET_WINDOW_NEW);
        Log.i(TAG, "NAV_ADMISSION fixture=" + fixtureLabel(r.uri) + " decision=" + result
                + " redirect=" + r.isRedirect + " direct=" + r.isDirectNavigation);
        if (result == HttpsNavigation.Decision.PROMPT && selected == tab) requestConsent(tab, r.uri);
        if (result != HttpsNavigation.Decision.ALLOW) return GeckoResult.deny();
        tab.boundary.invalidate();
        tab.persistence.invalidate();
        tab.epoch++;
        return GeckoResult.allow();
    }

    private void requestConsent(Tab tab, String next) {
        if (consent != null) consent.dismiss();
        long epoch = tab.epoch;
        consent = new android.app.AlertDialog.Builder(this).setTitle("Aprire un altro sito?")
                .setMessage(tab.policy.parse(next).origin())
                .setNegativeButton("Resta qui", (d, which) -> Log.i(TAG, "ORIGIN_CONSENT_DENIED"))
                .setPositiveButton("Apri sito", (d, which) -> {
                    if (selected == tab && tabs.contains(tab) && tab.epoch == epoch && !isDestroyed()) {
                        Log.i(TAG, "ORIGIN_CONSENT_ACCEPTED");
                        loadFromUi(tab, next);
                    }
                }).create();
        consent.show();
    }

    private void openFromToolbar() {
        var tab = selected;
        String next = address.getText().toString().strip();
        if (!rendererReady || tab == null || tab.policy.parse(next) == null) return;
        var origin = tab.policy.parse(tab.location);
        if (origin != null && !origin.origin().equals(tab.policy.parse(next).origin())) {
            requestConsent(tab, next);
            return;
        }
        loadFromUi(tab, next);
    }

    private void loadFromUi(Tab tab, String next) {
        if (!tab.location.equals(next) && tab.policy.parse(tab.location) != null) {
            // Retain only the exact previous successful in-session URL while Gecko's
            // asynchronous history snapshot is pending. Policy checks its successful commit again.
            tab.priorCommit = tab.location;
            tab.nextCommit = next;
        }
        tab.boundary.invalidate();
        tab.persistence.invalidate();
        tab.epoch++;
        tab.navigating = true;
        tab.policy.direct(next);
        address.clearFocus();
        getSystemService(android.view.inputmethod.InputMethodManager.class)
                .hideSoftInputFromWindow(address.getWindowToken(), 0);
        tab.session.loadUri(next);
        Log.i(TAG, "NAVIGATION_FROM_TOOLBAR tab=" + tab.id);
    }

    private static final int SAVE_GECKO_DOWNLOAD = 84;
    private static final java.util.concurrent.Executor DOWNLOAD_IO =
        java.util.concurrent.Executors.newSingleThreadExecutor();
    private java.io.File stagedDownload;
    private boolean downloadBusy;
    private DownloadLease stagedLease;
    private record DownloadLease(Tab tab, long epoch, long visibleEpoch) {}
    private boolean canDownload(DownloadLease lease) {
        if (lease == null || isDestroyed() || isFinishing()) return false;
        var tab = lease.tab();
        return visibleEpoch == lease.visibleEpoch() && selected == tab && tabs.contains(tab) && view.getSession() == tab.session
                && tab.committed && tab.engineTab >= 0 && TOP.equals(tab.loading)
                && TOP.equals(tab.location) && tab.approvedFixtureEpoch == lease.epoch() && tab.epoch == lease.epoch();
    }

    private static java.net.URI downloadTarget(String link) {
        if (link == null || link.length() > 2048) return null;
        try {
            var uri = java.net.URI.create(link);
            var top = java.net.URI.create(TOP);
            String path = uri.getRawPath();
            return "https".equals(uri.getScheme()) && top.getRawAuthority().equals(uri.getRawAuthority())
                && uri.getRawQuery() == null && uri.getRawFragment() == null
                && "/gecko-note.txt".equals(path) ? uri : null;
        } catch (IllegalArgumentException invalid) { return null; }
    }

    private void fetchDownload(DownloadLease lease, java.net.URI link) {
        downloadBusy = true;
        var fetcher = new GeckoWebExecutor(fixtureRuntime);
        fetcher.fetch(new WebRequest.Builder(link.toASCIIString()).build(),
            GeckoWebExecutor.FETCH_FLAGS_ANONYMOUS | GeckoWebExecutor.FETCH_FLAGS_NO_REDIRECTS).then(response -> {
            DOWNLOAD_IO.execute(() -> stageDownload(lease, link, response));
            return null;
        }, error -> {
            runOnUiThread(() -> downloadFailed());
            return null;
        });
    }

    private void stageDownload(DownloadLease lease, java.net.URI link, WebResponse response) {
        java.io.File temp = null;
        try (var in = response.body) {
            String disposition = response.headers.get("Content-Disposition");
            if (!response.isSecure || response.redirected || response.statusCode != 200
                    || !link.toASCIIString().equals(response.uri) || in == null || disposition == null
                    || !disposition.matches("(?i)attachment(?:;.*)?")) throw new java.io.IOException("Not an attachment");
            response.setReadTimeoutMillis(12_000);
            temp = java.io.File.createTempFile("gecko-download-", ".part", getCacheDir());
            try (var out = new java.io.FileOutputStream(temp)) {
                byte[] buf = new byte[8192];
                long count = 0;
                long start = System.nanoTime();
                for (int n; (n = in.read(buf)) != -1;) {
                    count += n;
                    if (count > 32L * 1024 * 1024 || System.nanoTime() - start > 120_000_000_000L)
                        throw new java.io.IOException("Limit exceeded");
                    out.write(buf, 0, n);
                }
            }
            final var complete = temp;
            runOnUiThread(() -> {
                if (!canDownload(lease)) {
                    complete.delete();
                    downloadBusy = false;
                    return;
                }
                stagedDownload = complete;
                stagedLease = lease;
                try {
                    startActivityForResult(new android.content.Intent(android.content.Intent.ACTION_CREATE_DOCUMENT)
                        .addCategory(android.content.Intent.CATEGORY_OPENABLE).setType("application/octet-stream")
                        .putExtra(android.content.Intent.EXTRA_TITLE, link.getRawPath().substring(1)), SAVE_GECKO_DOWNLOAD);
                } catch (android.content.ActivityNotFoundException | SecurityException unavailable) {
                    complete.delete();
                    stagedDownload = null;
                    stagedLease = null;
                    downloadFailed();
                }
            });
        } catch (java.io.IOException | SecurityException invalid) {
            if (temp != null) temp.delete();
            runOnUiThread(this::downloadFailed);
        }
    }

    private void downloadFailed() {
        downloadBusy = false;
        Log.i(TAG, "GECKO_DL_REFUSED");
        if (!isDestroyed()) android.widget.Toast.makeText(this, "Allegato non scaricato", 0).show();
    }

    @Override protected void onActivityResult(int request, int result, android.content.Intent data) {
        super.onActivityResult(request, result, data);
        if (request != SAVE_GECKO_DOWNLOAD) return;
        var local = stagedDownload;
        stagedDownload = null;
        var lease = stagedLease;
        stagedLease = null;
        var dest = data == null ? null : data.getData();
        if (local == null || !canDownload(lease) || result != RESULT_OK || dest == null || !"content".equals(dest.getScheme())) {
            if (local != null) local.delete();
            downloadBusy = false;
            Log.i(TAG, "GECKO_DL_CANCELLED");
            return;
        }
        DOWNLOAD_IO.execute(() -> {
            try (var in = new java.io.FileInputStream(local); var out = getContentResolver().openOutputStream(dest, "w")) {
                if (out == null) throw new java.io.IOException("Missing document output");
                byte[] buf = new byte[8192];
                for (int n; (n = in.read(buf)) != -1;) out.write(buf, 0, n);
                out.flush();
                Log.i(TAG, "GECKO_DL_SAVED");
            } catch (java.io.IOException | SecurityException failure) {
                runOnUiThread(this::downloadFailed);
            } finally {
                local.delete();
                runOnUiThread(() -> downloadBusy = false);
            }
        });
    }

    @Override protected void onDestroy() {
        if (stagedDownload != null) stagedDownload.delete();
        stagedLease = null;
        rendererReady = false;
        if (consent != null) consent.dismiss();
        if (extension != null) extension.setMessageDelegate(null, "probe");
        if (selected != null) view.releaseSession();
        for (Tab tab : new java.util.ArrayList<>(tabs)) destroyTab(tab);
        work.shutdownNow();
        super.onDestroy();
    }
}
