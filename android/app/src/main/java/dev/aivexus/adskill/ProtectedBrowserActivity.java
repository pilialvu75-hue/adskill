package dev.aivexus.adskill;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.Intent;
import android.graphics.Bitmap;
import android.os.Bundle;
import android.text.InputType;
import android.view.Gravity;
import android.view.MotionEvent;
import android.webkit.CookieManager;
import android.webkit.WebChromeClient;
import android.webkit.WebResourceRequest;
import android.webkit.WebResourceResponse;
import android.webkit.WebSettings;
import android.webkit.WebView;
import android.webkit.WebViewClient;
import android.widget.Button;
import android.widget.CheckBox;
import android.widget.EditText;
import android.widget.FrameLayout;
import android.widget.LinearLayout;
import android.widget.TextView;

import org.json.JSONArray;
import org.json.JSONException;
import org.json.JSONObject;

import java.io.ByteArrayInputStream;
import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.net.URI;

public final class ProtectedBrowserActivity extends Activity {
    private static final int OPEN_SAVED_LINK = 71;
    private static final String DEFAULT_STATUS = "Browser protetto beta · solo HTTPS · popup bloccati";

    private static final class Tab {
        final WebView web;
        final BrowserTabGuard guard = new BrowserTabGuard();
        String address = "";
        String status = DEFAULT_STATUS;
        int progress = 100;
        boolean mainFrameFailed;
        boolean picking;
        long readerNavigation;
        Tab(WebView web) { this.web = web; }
    }

    private final BrowserTabs<Tab> tabs = new BrowserTabs<>();
    private FrameLayout pages;
    private Button listTabs;
    private Button newTab;
    private Button closeTab;
    private Tab savedLinkTab;
    private boolean resumed;
    private long selectionEpoch;
    private EditText address;
    private TextView status;
    private Button approve;
    private Button backPage;
    private Button forwardPage;
    private Button reloadPage;
    private android.widget.ProgressBar loading;
    private android.content.SharedPreferences visits;
    private static final String HISTORY_ENABLED = "enabled";
    private static final String HISTORY_ENTRIES = "entries";
    private static final int MAX_HISTORY = 100;
    private boolean autoHide = true;
    private String readerScript;
    private ReaderOverlayRules overlayRules;
    private long overlayReset;

    @Override public void onCreate(Bundle state) {
        super.onCreate(state);
        overlayRules = new ReaderOverlayRules(this);
        visits = getSharedPreferences("private_browser_history", MODE_PRIVATE);
        LinearLayout shell = new LinearLayout(this);
        shell.setOrientation(LinearLayout.VERTICAL);
        shell.setFitsSystemWindows(true);
        LinearLayout tools = new LinearLayout(this);
        tools.setGravity(Gravity.CENTER_VERTICAL);
        address = new EditText(this);
        address.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_VARIATION_URI);
        address.setSingleLine(true);
        address.setHint("Cerca sul web o inserisci un indirizzo");
        address.setImeOptions(android.view.inputmethod.EditorInfo.IME_ACTION_GO);
        tools.addView(address, new LinearLayout.LayoutParams(0, -2, 1));
        Button open = new Button(this);
        open.setText("Apri");
        tools.addView(open);
        Button zoomOut = new Button(this);
        zoomOut.setText("−");
        zoomOut.setContentDescription("Riduci zoom");
        zoomOut.setMinWidth(0);
        Button zoomIn = new Button(this);
        zoomIn.setText("+");
        zoomIn.setContentDescription("Aumenta zoom");
        zoomIn.setMinWidth(0);
        int compact = Math.round(44 * getResources().getDisplayMetrics().density);
        tools.addView(zoomOut, new LinearLayout.LayoutParams(compact, -2));
        tools.addView(zoomIn, new LinearLayout.LayoutParams(compact, -2));
        shell.addView(tools);
        LinearLayout tabTools = new LinearLayout(this);
        listTabs = navigationButton(tabTools, "Schede", this::showTabPicker);
        newTab = navigationButton(tabTools, "Nuova scheda", () -> addTab());
        closeTab = navigationButton(tabTools, "Chiudi scheda", () -> closeActiveTab());
        shell.addView(tabTools);
        LinearLayout navigation = new LinearLayout(this);
        backPage = navigationButton(navigation, "Indietro", () -> visitHistory(-1));
        forwardPage = navigationButton(navigation, "Avanti", () -> visitHistory(1));
        reloadPage = navigationButton(navigation, "Ricarica", () -> {
            Tab tab = tabs.active();
            if (activeReaderPage(tab) != null) {
                tab.guard.clearPending();
                renderApproval(tab);
                tab.web.reload();
            }
        });
        shell.addView(navigation);
        loading = new android.widget.ProgressBar(this, null, android.R.attr.progressBarStyleHorizontal);
        loading.setVisibility(android.view.View.GONE);
        shell.addView(loading);
        LinearLayout bookmarkTools = new LinearLayout(this);
        Button saveCopied = new Button(this);
        saveCopied.setText("Salva link copiato");
        saveCopied.setOnClickListener(v -> {
            Tab tab = tabs.active();
            if (tab != null) SavedLinksActivity.saveCopied(this, feedback -> setStatus(tab, feedback));
        });
        bookmarkTools.addView(saveCopied, new LinearLayout.LayoutParams(0, -2, 1));
        Button savedLinks = new Button(this);
        savedLinks.setText("Link salvati");
        savedLinks.setOnClickListener(v -> {
            savedLinkTab = tabs.active();
            startActivityForResult(new Intent(this, SavedLinksActivity.class), OPEN_SAVED_LINK);
        });
        bookmarkTools.addView(savedLinks, new LinearLayout.LayoutParams(0, -2, 1));
        shell.addView(bookmarkTools);
        LinearLayout pageTools = new LinearLayout(this);
        navigationButton(pageTools, "Salva pagina", this::saveCurrentPage);
        navigationButton(pageTools, "Cronologia", this::showHistory);
        shell.addView(pageTools);
        status = new TextView(this);
        status.setText(DEFAULT_STATUS);
        shell.addView(status);
        approve = new Button(this);
        approve.setText("Apri il dominio indicato");
        approve.setVisibility(Button.GONE);
        shell.addView(approve);
        Button hide = new Button(this);
        hide.setText("Nascondi un riquadro");
        LinearLayout overlayTools = new LinearLayout(this);
        overlayTools.addView(hide, new LinearLayout.LayoutParams(0, -2, 1));
        Button remembered = new Button(this);
        remembered.setText("Regole ricordate");
        overlayTools.addView(remembered, new LinearLayout.LayoutParams(0, -2, 1));
        shell.addView(overlayTools);
        CheckBox autoOverlays = new CheckBox(this);
        autoOverlays.setText("Nascondi annunci flottanti su ManhuaPlus");
        autoOverlays.setChecked(autoHide);
        shell.addView(autoOverlays);
        pages = new FrameLayout(this);
        shell.addView(pages, new LinearLayout.LayoutParams(-1, 0, 1));
        setContentView(shell);
        try (var asset = getAssets().open("reader-overlay.js")) {
            var bytes = new ByteArrayOutputStream();
            byte[] buffer = new byte[4096];
            for (int n; (n = asset.read(buffer)) != -1; ) bytes.write(buffer, 0, n);
            readerScript = new String(bytes.toByteArray(), StandardCharsets.UTF_8);
        } catch (IOException ignored) { readerScript = null; }
        zoomOut.setOnClickListener(v -> {
            Tab tab = tabs.active();
            if (tab != null) tab.web.zoomOut();
        });
        zoomIn.setOnClickListener(v -> {
            Tab tab = tabs.active();
            if (tab != null) tab.web.zoomIn();
        });
        autoOverlays.setEnabled(readerScript != null);
        autoOverlays.setOnCheckedChangeListener((v, checked) -> {
            autoHide = checked;
            syncReader(tabs.active());
        });
        hide.setEnabled(readerScript != null);
        remembered.setEnabled(readerScript != null);
        remembered.setOnClickListener(v -> showRememberedRules());
        hide.setOnClickListener(v -> {
            Tab tab = tabs.active();
            if (tab == null) return;
            tab.picking = !tab.picking;
            setStatus(tab, tab.picking ? "Tocca il riquadro da nascondere: sarà ricordato solo se riconoscibile"
                : "Selezione annullata");
        });
        open.setOnClickListener(v -> submitAddress());
        address.setOnEditorActionListener((v, action, event) -> {
            if (action == android.view.inputmethod.EditorInfo.IME_ACTION_GO
                    || (event != null && event.getKeyCode() == android.view.KeyEvent.KEYCODE_ENTER
                        && event.getAction() == android.view.KeyEvent.ACTION_UP)) {
                submitAddress();
                return true;
            }
            return false;
        });
        approve.setOnClickListener(v -> {
            Tab tab = tabs.active();
            if (tab == null) return;
            URI target = tab.guard.takePending();
            renderApproval(tab);
            if (target != null) open(tab, target);
        });
        addTab();
        if (state == null) openSavedLink(tabs.active(), getIntent());
    }

    private Tab createTab() {
        WebView web = new WebView(this);
        Tab tab = new Tab(web);
        web.setOnTouchListener((v, event) -> {
            if (!isActive(tab) || !tab.picking) return false;
            if (event.getActionMasked() == MotionEvent.ACTION_CANCEL) tab.picking = false;
            if (event.getActionMasked() == MotionEvent.ACTION_UP) {
                tab.picking = false;
                hidePickedOverlay(tab, event.getX(), event.getY());
            }
            return true;
        });

        WebSettings settings = web.getSettings();
        settings.setJavaScriptEnabled(true);
        settings.setDomStorageEnabled(true);
        settings.setSupportZoom(true);
        settings.setBuiltInZoomControls(true);
        settings.setDisplayZoomControls(false);
        settings.setUseWideViewPort(true);
        settings.setLoadWithOverviewMode(true);
        settings.setAllowFileAccess(false);
        settings.setAllowContentAccess(false);
        settings.setMixedContentMode(WebSettings.MIXED_CONTENT_NEVER_ALLOW);
        settings.setSafeBrowsingEnabled(true);
        settings.setSupportMultipleWindows(true);
        settings.setJavaScriptCanOpenWindowsAutomatically(false);
        CookieManager.getInstance().setAcceptThirdPartyCookies(web, false);
        web.setWebChromeClient(new WebChromeClient() {
            @Override public void onProgressChanged(WebView view, int progress) {
                if (tab.guard.closed()) return;
                tab.progress = progress;
                renderProgress(tab);
            }

            @Override public boolean onCreateWindow(WebView view, boolean dialog,
                    boolean userGesture, android.os.Message resultMsg) {
                setStatus(tab, "Finestra aggiuntiva bloccata");
                return false;
            }
        });
        web.setWebViewClient(new WebViewClient() {
            @Override public boolean shouldOverrideUrlLoading(WebView view, WebResourceRequest request) {
                if (tab.guard.closed()) return true;
                URI target = BrowserGuard.https(request.getUrl().toString());
                if (tab.guard.allows(target)) return false;
                if (!request.isForMainFrame()) return target == null;
                blockedNavigation(tab, target, request.hasGesture() && !request.isRedirect());
                return true;
            }

            @Override public WebResourceResponse shouldInterceptRequest(
                    WebView view, WebResourceRequest request) {
                URI target = BrowserGuard.https(request.getUrl().toString());
                if (!tab.guard.blocks(target, request.isForMainFrame()))
                    return null;
                return new WebResourceResponse("text/plain", "UTF-8", 403, "Blocked",
                    java.util.Collections.emptyMap(), new ByteArrayInputStream(new byte[0]));
            }

            @Override public void onReceivedError(WebView view, WebResourceRequest request,
                    android.webkit.WebResourceError error) {
                if (!tab.guard.closed() && request.isForMainFrame()) tab.mainFrameFailed = true;
            }

            @Override public void onReceivedHttpError(WebView view, WebResourceRequest request,
                    WebResourceResponse error) {
                if (!tab.guard.closed() && request.isForMainFrame()) tab.mainFrameFailed = true;
            }

            @Override public void onPageFinished(WebView view, String url) {
                if (tab.guard.closed()) return;
                if (!tab.mainFrameFailed && url.equals(view.getUrl())) recordVisit(tab, url);
                if (isActive(tab)) refreshNavigation();
                if (readerScript != null && tab.guard.allows(BrowserGuard.https(url))
                    && url.equals(view.getUrl())) {
                    URI page = BrowserGuard.https(url);
                    view.evaluateJavascript(readerScript + "\nwindow.__adsKillReader?.setAuto("
                        + autoHide + ");" + rememberedScript(page, null), null);
                }
            }

            @Override public void doUpdateVisitedHistory(WebView view, String url, boolean reload) {
                super.doUpdateVisitedHistory(view, url, reload);
                if (tab.guard.closed()) return;
                tab.readerNavigation++;
                tab.guard.clearPending();
                renderApproval(tab);
                if (isActive(tab)) refreshNavigation();
                URI page = BrowserGuard.https(url);
                if (readerScript != null && tab.guard.allows(page)
                        && url.equals(view.getUrl())) {
                    view.evaluateJavascript(rememberedScript(page, null), null);
                }
            }

            @Override public void onPageStarted(WebView view, String url, Bitmap icon) {
                if (tab.guard.closed()) return;
                tab.readerNavigation++;
                tab.picking = false;
                tab.guard.clearPending();
                renderApproval(tab);
                URI target = BrowserGuard.https(url);
                if (!tab.guard.allows(target)) {
                    view.stopLoading();
                    blockedNavigation(tab, target, false);
                    return;
                }
                tab.mainFrameFailed = false;
                tab.address = url;
                if (isActive(tab)) address.setText(url);
            }
        });
        return tab;
    }

    private boolean isActive(Tab tab) {
        return tab != null && tabs.active() == tab && !tab.guard.closed();
    }

    private void setStatus(Tab tab, String value) {
        if (tab == null || tab.guard.closed()) return;
        tab.status = value;
        if (isActive(tab)) status.setText(value);
    }

    private void renderProgress(Tab tab) {
        if (!isActive(tab)) return;
        loading.setProgress(tab.progress);
        loading.setVisibility(tab.progress < 100
            ? android.view.View.VISIBLE : android.view.View.GONE);
    }

    private void renderApproval(Tab tab) {
        if (!isActive(tab)) return;
        URI pending = tab.guard.pending();
        if (pending != null) approve.setText("Apri " + BrowserGuard.origin(pending));
        approve.setVisibility(pending != null ? Button.VISIBLE : Button.GONE);
    }

    private void deactivate(Tab tab) {
        if (tab == null) return;
        tab.address = address.getText().toString();
        tab.guard.clearPending();
        tab.picking = false;
        tab.web.onPause();
        tab.web.setVisibility(android.view.View.GONE);
    }

    private void refreshTabUi() {
        selectionEpoch++;
        Tab tab = tabs.active();
        listTabs.setText("Schede (" + tabs.size() + "/" + BrowserTabs.LIMIT + ")");
        newTab.setEnabled(tabs.canAdd());
        closeTab.setEnabled(tab != null);
        if (tab == null) return;
        ((android.view.inputmethod.InputMethodManager) getSystemService(INPUT_METHOD_SERVICE))
            .hideSoftInputFromWindow(address.getWindowToken(), 0);
        address.clearFocus();
        address.setText(tab.address);
        status.setText(tab.status);
        tab.web.setVisibility(android.view.View.VISIBLE);
        if (resumed) tab.web.onResume();
        renderProgress(tab);
        renderApproval(tab);
        refreshNavigation();
        syncReader(tab);
    }

    private void addTab() {
        if (!tabs.canAdd()) return;
        deactivate(tabs.active());
        Tab tab = tabs.add(this::createTab);
        pages.addView(tab.web, new FrameLayout.LayoutParams(-1, -1));
        refreshTabUi();
    }

    private void showTabPicker() {
        var listed = tabs.snapshot();
        if (listed.isEmpty()) return;
        String[] labels = new String[listed.size()];
        for (int i = 0; i < listed.size(); i++) {
            Tab tab = listed.get(i);
            String origin = tab.guard.origin();
            labels[i] = origin == null ? "Nuova scheda" : origin;
        }
        new AlertDialog.Builder(this).setTitle("Scegli scheda")
            .setSingleChoiceItems(labels, listed.indexOf(tabs.active()), (dialog, index) -> {
                dialog.dismiss();
                Tab selected = listed.get(index);
                if (selected == tabs.active() || !tabs.contains(selected)) return;
                deactivate(tabs.active());
                tabs.select(selected);
                refreshTabUi();
            })
            .setNegativeButton("Annulla", null).show();
    }

    private void disposeTab(Tab tab) {
        tab.guard.close();
        tab.picking = false;
        tab.web.stopLoading();
        tab.web.onPause();
        pages.removeView(tab.web);
        tab.web.destroy();
    }

    private void closeActiveTab() {
        Tab tab = tabs.removeActive();
        if (tab == null) return;
        disposeTab(tab);
        if (tabs.active() == null) addTab();
        else refreshTabUi();
    }

    @Override protected void onResume() {
        super.onResume();
        resumed = true;
        Tab tab = tabs.active();
        if (tab != null) tab.web.onResume();
    }

    @Override protected void onPause() {
        resumed = false;
        Tab tab = tabs.active();
        if (tab != null) {
            tab.guard.clearPending();
            tab.picking = false;
            selectionEpoch++;
            renderApproval(tab);
            tab.web.onPause();
        }
        super.onPause();
    }

    @Override protected void onActivityResult(int requestCode, int resultCode, Intent data) {
        super.onActivityResult(requestCode, resultCode, data);
        if (requestCode == OPEN_SAVED_LINK) {
            Tab tab = savedLinkTab;
            savedLinkTab = null;
            if (resultCode == RESULT_OK && isActive(tab)) openSavedLink(tab, data);
        }
    }

    private void saveCurrentPage() {
        Tab tab = tabs.active();
        URI page = activeReaderPage(tab);
        if (page == null) {
            setStatus(tab, "Apri prima una pagina da salvare");
            return;
        }
        final String url = page.toASCIIString();
        SavedLinkDatabase.IO.execute(() -> {
            String result;
            try {
                switch (SavedLinkDatabase.get(this).save(url)) {
                    case SAVED: result = "Pagina salvata nei preferiti"; break;
                    case DUPLICATE: result = "Pagina già salvata"; break;
                    default: result = "Indirizzo non salvabile";
                }
            } catch (RuntimeException error) {
                result = "Salvataggio non riuscito";
            }
            final String feedback = result;
            runOnUiThread(() -> {
                if (!isFinishing() && !isDestroyed()) setStatus(tab, feedback);
            });
        });
    }

    private JSONArray readHistory() {
        try {
            return new JSONArray(visits.getString(HISTORY_ENTRIES, "[]"));
        } catch (JSONException ignored) {
            return new JSONArray();
        }
    }

    private void recordVisit(Tab tab, String url) {
        if (tab.guard.closed() || !visits.getBoolean(HISTORY_ENABLED, false)) return;
        String link = BrowserAddress.historyUrl(url, tab.guard.origin());
        if (link == null) return;
        JSONArray current = readHistory();
        if (link.equals(current.optString(0))) return;
        JSONArray next = new JSONArray().put(link);
        for (int i = 0; i < current.length() && next.length() < MAX_HISTORY; i++) {
            String prior = current.optString(i);
            if (!link.equals(prior) && BrowserGuard.https(prior) != null) next.put(prior);
        }
        visits.edit().putString(HISTORY_ENTRIES, next.toString()).apply();
    }

    private void showHistory() {
        Tab tab = tabs.active();
        boolean enabled = visits.getBoolean(HISTORY_ENABLED, false);
        JSONArray history = readHistory();
        java.util.ArrayList<String> links = new java.util.ArrayList<>();
        for (int i = 0; i < history.length() && i < MAX_HISTORY; i++) {
            String link = history.optString(i);
            if (BrowserGuard.https(link) != null) links.add(link);
        }
        AlertDialog.Builder dialog = new AlertDialog.Builder(this).setTitle("Cronologia locale")
            .setNegativeButton("Chiudi", null)
            .setNeutralButton(enabled ? "Disattiva" : "Attiva", (d, which) -> {
                visits.edit().putBoolean(HISTORY_ENABLED, !enabled).apply();
                setStatus(tab, enabled ? "Cronologia disattivata" : "Cronologia attivata");
            });
        if (links.isEmpty()) {
            dialog.setMessage(enabled
                ? "Nessuna pagina salvata. Gli indirizzi sono registrati senza parametri di ricerca."
                : "La cronologia è disattivata. Puoi attivarla da qui.");
        } else {
            dialog.setItems(links.toArray(new String[0]), (d, which) -> {
                URI target = BrowserGuard.https(links.get(which));
                if (target != null && isActive(tab)) open(tab, target);
            });
            dialog.setPositiveButton("Cancella", (d, which) ->
                new AlertDialog.Builder(this).setTitle("Cancellare tutta la cronologia?")
                    .setMessage("I preferiti non saranno cancellati.")
                    .setNegativeButton("Annulla", null)
                    .setPositiveButton("Cancella", (confirm, button) -> {
                        visits.edit().remove(HISTORY_ENTRIES).apply();
                        setStatus(tab, "Cronologia cancellata");
                    }).show());
        }
        dialog.show();
    }

    private Button navigationButton(LinearLayout row, String title, Runnable action) {
        Button button = new Button(this);
        button.setText(title);
        button.setOnClickListener(v -> action.run());
        row.addView(button, new LinearLayout.LayoutParams(0, -2, 1));
        return button;
    }


    private void submitAddress() {
        Tab tab = tabs.active();
        if (tab == null) return;
        String input = address.getText().toString();
        if (input.trim().isEmpty()) return;
        URI target = BrowserAddress.resolve(input);
        if (target == null) {
            tab.guard.clearPending();
            renderApproval(tab);
            setStatus(tab, "Inserisci una ricerca o un indirizzo HTTPS valido");
            return;
        }
        open(tab, target);
        ((android.view.inputmethod.InputMethodManager) getSystemService(INPUT_METHOD_SERVICE))
            .hideSoftInputFromWindow(address.getWindowToken(), 0);
        address.clearFocus();
    }

    private URI historyTarget(Tab tab, int offset) {
        if (tab == null || tab.guard.closed()) return null;
        android.webkit.WebBackForwardList history = tab.web.copyBackForwardList();
        int index = history.getCurrentIndex() + offset;
        return index >= 0 && index < history.getSize()
            ? BrowserGuard.https(history.getItemAtIndex(index).getUrl()) : null;
    }

    private void refreshNavigation() {
        Tab tab = tabs.active();
        backPage.setEnabled(historyTarget(tab, -1) != null);
        forwardPage.setEnabled(historyTarget(tab, 1) != null);
        reloadPage.setEnabled(activeReaderPage(tab) != null);
    }

    private void visitHistory(int offset) {
        Tab tab = tabs.active();
        URI target = historyTarget(tab, offset);
        if (target == null) return;
        tab.web.stopLoading();
        tab.readerNavigation++;
        tab.picking = false;
        tab.guard.authorize(target);
        renderApproval(tab);
        tab.address = target.toASCIIString();
        address.setText(tab.address);
        setStatus(tab, "Browser protetto · " + tab.guard.origin());
        tab.web.goBackOrForward(offset);
    }

    private void openSavedLink(Tab tab, Intent data) {
        if (tab == null || data == null) return;
        URI target = BrowserGuard.https(data.getStringExtra(SavedLinksActivity.LINK));
        if (target != null) open(tab, target);
    }

    private URI activeReaderPage(Tab tab) {
        if (tab == null || tab.guard.closed()) return null;
        URI page = BrowserGuard.https(tab.web.getUrl());
        return tab.guard.allows(page) ? page : null;
    }

    private String rememberedScript(URI page, JSONArray acceptedRule) {
        return "window.__adsKillReader?.setRemembered("
            + JSONObject.quote(ReaderOverlayRules.pageOrigin(page)) + ","
            + JSONObject.quote(ReaderOverlayRules.pagePath(page)) + ","
            + overlayRules.read(page).toString() + "," + (acceptedRule == null ? "null" : acceptedRule.toString()) + ");";
    }

    private void syncReader(Tab tab) {
        URI page = activeReaderPage(tab);
        if (readerScript == null || page == null) return;
        tab.web.evaluateJavascript("window.__adsKillReader?.setAuto(" + autoHide
            + ");" + rememberedScript(page, null), null);
    }

    private void hidePickedOverlay(Tab tab, float x, float y) {
        URI page = activeReaderPage(tab);
        if (page == null) return;
        String url = tab.web.getUrl();
        long navigation = tab.readerNavigation;
        long reset = overlayReset;
        long selection = selectionEpoch;
        String pick = "window.__adsKillReader?.pick(" + x + "," + y + ","
            + Math.max(1, tab.web.getWidth()) + ")";
        tab.web.evaluateJavascript(pick, raw -> {
            if (!isActive(tab) || selection != selectionEpoch || navigation != tab.readerNavigation
                    || reset != overlayReset || !url.equals(tab.web.getUrl())
                    || activeReaderPage(tab) == null) return;
            try {
                if (raw != null && raw.length() <= 1500 && raw.startsWith("{")) {
                    JSONObject result = new JSONObject(raw);
                    if (!ReaderOverlayRules.pageOrigin(page).equals(result.optString("origin")) ||
                            !ReaderOverlayRules.pagePath(page).equals(result.optString("path"))) return;
                    JSONArray rule = result.optJSONArray("rule");
                    boolean saved = overlayRules.remember(page, rule);
                    if (saved) tab.web.evaluateJavascript(rememberedScript(page, rule), null);
                    setStatus(tab, saved ? "Riquadro nascosto e ricordato"
                        : "Riquadro nascosto solo per questa visita: regola non salvabile");
                    return;
                }
            } catch (JSONException ignored) { }
            setStatus(tab, "Nessun riquadro flottante selezionato");
        });
    }

    private void showRememberedRules() {
        Tab tab = tabs.active();
        if (tab != null) tab.picking = false;
        URI page = activeReaderPage(tab);
        if (page == null) {
            setStatus(tab, "Apri prima il sito da gestire");
            return;
        }
        String site = ReaderOverlayRules.pageOrigin(page);
        new AlertDialog.Builder(this)
            .setTitle("Regole ricordate")
            .setMessage("Elimina i riquadri ricordati manualmente per " + site
                + "? Il filtro automatico di ManhuaPlus non cambia.")
            .setNegativeButton("Annulla", null)
            .setPositiveButton("Elimina per questo sito", (dialog, button) -> {
                overlayReset++;
                overlayRules.resetSite(page);
                for (Tab live : tabs.snapshot()) {
                    URI current = activeReaderPage(live);
                    if (current != null && site.equals(ReaderOverlayRules.pageOrigin(current)))
                        live.web.evaluateJavascript(rememberedScript(current, null), null);
                }
                setStatus(tab, "Regole ricordate eliminate per " + site);
            })
            .show();
    }

    private void blockedNavigation(Tab tab, URI target, boolean directClick) {
        tab.guard.blocked(target, directClick && resumed && isActive(tab));
        renderApproval(tab);
        setStatus(tab, target == null ? "Navigazione non HTTPS bloccata"
            : "Passaggio bloccato verso " + BrowserGuard.origin(target));
    }

    private void open(Tab tab, URI target) {
        if (!isActive(tab) || target == null) return;
        tab.readerNavigation++;
        tab.picking = false;
        tab.web.stopLoading();
        if (!tab.guard.authorize(target)) return;
        renderApproval(tab);
        tab.address = target.toASCIIString();
        address.setText(tab.address);
        setStatus(tab, "Browser protetto · " + tab.guard.origin());
        tab.web.loadUrl(tab.address);
    }

    @SuppressWarnings("deprecation")
    @Override public void onBackPressed() {
        Tab tab = tabs.active();
        // Keep the system back action within the already approved origin.
        URI previous = historyTarget(tab, -1);
        if (tab != null && tab.guard.allows(previous)) {
            visitHistory(-1);
        } else if (tabs.size() > 1) {
            closeActiveTab();
        } else {
            finish();
        }
    }

    @Override public void onDestroy() {
        savedLinkTab = null;
        Tab tab;
        while ((tab = tabs.removeActive()) != null) disposeTab(tab);
        super.onDestroy();
    }
}
