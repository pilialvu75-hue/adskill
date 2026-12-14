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
    private volatile String approvedOrigin;
    private URI pending;
    private WebView web;
    private EditText address;
    private TextView status;
    private Button approve;
    private Button backPage;
    private Button forwardPage;
    private Button reloadPage;
    private android.widget.ProgressBar loading;
    private boolean picking;
    private boolean autoHide = true;
    private String readerScript;
    private ReaderOverlayRules overlayRules;
    private long readerNavigation;
    private long overlayReset;

    @Override public void onCreate(Bundle state) {
        super.onCreate(state);
        overlayRules = new ReaderOverlayRules(this);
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
        LinearLayout navigation = new LinearLayout(this);
        backPage = navigationButton(navigation, "Indietro", () -> visitHistory(-1));
        forwardPage = navigationButton(navigation, "Avanti", () -> visitHistory(1));
        reloadPage = navigationButton(navigation, "Ricarica", () -> {
            if (activeReaderPage() != null) {
                pending = null;
                approve.setVisibility(Button.GONE);
                web.reload();
            }
        });
        shell.addView(navigation);
        loading = new android.widget.ProgressBar(this, null, android.R.attr.progressBarStyleHorizontal);
        loading.setVisibility(android.view.View.GONE);
        shell.addView(loading);
        LinearLayout bookmarkTools = new LinearLayout(this);
        Button saveCopied = new Button(this);
        saveCopied.setText("Salva link copiato");
        saveCopied.setOnClickListener(v -> SavedLinksActivity.saveCopied(this, status::setText));
        bookmarkTools.addView(saveCopied, new LinearLayout.LayoutParams(0, -2, 1));
        Button savedLinks = new Button(this);
        savedLinks.setText("Link salvati");
        savedLinks.setOnClickListener(v -> startActivityForResult(
            new Intent(this, SavedLinksActivity.class), OPEN_SAVED_LINK));
        bookmarkTools.addView(savedLinks, new LinearLayout.LayoutParams(0, -2, 1));
        shell.addView(bookmarkTools);
        status = new TextView(this);
        status.setText("Browser protetto beta · solo HTTPS · popup bloccati");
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
        web = new WebView(this);
        shell.addView(web, new LinearLayout.LayoutParams(-1, 0, 1));
        setContentView(shell);
        try (var asset = getAssets().open("reader-overlay.js")) {
            var bytes = new ByteArrayOutputStream();
            byte[] buffer = new byte[4096];
            for (int n; (n = asset.read(buffer)) != -1; ) bytes.write(buffer, 0, n);
            readerScript = new String(bytes.toByteArray(), StandardCharsets.UTF_8);
        } catch (IOException ignored) { readerScript = null; }
        zoomOut.setOnClickListener(v -> web.zoomOut());
        zoomIn.setOnClickListener(v -> web.zoomIn());
        autoOverlays.setEnabled(readerScript != null);
        autoOverlays.setOnCheckedChangeListener((v, checked) -> {
            autoHide = checked;
            web.evaluateJavascript("window.__adsKillReader?.setAuto(" + checked + ")", null);
        });
        hide.setEnabled(readerScript != null);
        remembered.setEnabled(readerScript != null);
        remembered.setOnClickListener(v -> showRememberedRules());
        hide.setOnClickListener(v -> {
            picking = !picking;
            status.setText(picking ? "Tocca il riquadro da nascondere: sarà ricordato solo se riconoscibile"
                : "Selezione annullata");
        });
        web.setOnTouchListener((v, event) -> {
            if (!picking) return false;
            if (event.getActionMasked() == MotionEvent.ACTION_CANCEL) picking = false;
            if (event.getActionMasked() == MotionEvent.ACTION_UP) {
                picking = false;
                hidePickedOverlay(event.getX(), event.getY());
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
                loading.setProgress(progress);
                loading.setVisibility(progress < 100 ? android.view.View.VISIBLE : android.view.View.GONE);
            }

            @Override public boolean onCreateWindow(WebView view, boolean dialog,
                    boolean userGesture, android.os.Message resultMsg) {
                status.setText("Finestra aggiuntiva bloccata");
                return false;
            }
        });
        web.setWebViewClient(new WebViewClient() {
            @Override public boolean shouldOverrideUrlLoading(WebView view, WebResourceRequest request) {
                URI target = BrowserGuard.https(request.getUrl().toString());
                if (BrowserGuard.allowNavigation(approvedOrigin, target)) return false;
                if (!request.isForMainFrame()) return target == null;
                blockedNavigation(target, request.hasGesture() && !request.isRedirect());
                return true;
            }

            @Override public WebResourceResponse shouldInterceptRequest(
                    WebView view, WebResourceRequest request) {
                URI target = BrowserGuard.https(request.getUrl().toString());
                if (!BrowserGuard.blockResource(approvedOrigin, target, request.isForMainFrame()))
                    return null;
                return new WebResourceResponse("text/plain", "UTF-8", 403, "Blocked",
                    java.util.Collections.emptyMap(), new ByteArrayInputStream(new byte[0]));
            }

            @Override public void onPageFinished(WebView view, String url) {
                refreshNavigation();
                if (readerScript != null && BrowserGuard.allowNavigation(
                        approvedOrigin, BrowserGuard.https(url))
                    && url.equals(view.getUrl())) {
                    URI page = BrowserGuard.https(url);
                    view.evaluateJavascript(readerScript + "\nwindow.__adsKillReader?.setAuto("
                        + autoHide + ");" + rememberedScript(page, null), null);
                }
            }

            @Override public void doUpdateVisitedHistory(WebView view, String url, boolean reload) {
                super.doUpdateVisitedHistory(view, url, reload);
                refreshNavigation();
                readerNavigation++;
                URI page = BrowserGuard.https(url);
                if (readerScript != null && BrowserGuard.allowNavigation(approvedOrigin, page)
                        && url.equals(view.getUrl())) {
                    view.evaluateJavascript(rememberedScript(page, null), null);
                }
            }

            @Override public void onPageStarted(WebView view, String url, Bitmap icon) {
                readerNavigation++;
                picking = false;
                URI target = BrowserGuard.https(url);
                if (!BrowserGuard.allowNavigation(approvedOrigin, target)) {
                    view.stopLoading();
                    blockedNavigation(target, false);
                    return;
                }
                address.setText(url);
            }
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
        refreshNavigation();
        approve.setOnClickListener(v -> { if (pending != null) open(pending); });
        if (state == null) openSavedLink(getIntent());
    }

    @Override protected void onActivityResult(int requestCode, int resultCode, Intent data) {
        super.onActivityResult(requestCode, resultCode, data);
        if (requestCode == OPEN_SAVED_LINK && resultCode == RESULT_OK) openSavedLink(data);
    }

    private Button navigationButton(LinearLayout row, String title, Runnable action) {
        Button button = new Button(this);
        button.setText(title);
        button.setOnClickListener(v -> action.run());
        row.addView(button, new LinearLayout.LayoutParams(0, -2, 1));
        return button;
    }

    private void submitAddress() {
        String input = address.getText().toString().trim();
        if (input.isEmpty()) return;
        URI target = BrowserGuard.https(input);
        if (target == null && !input.contains("://") && !input.matches("(?s).*\\s.*")) {
            URI host = BrowserGuard.https("https://" + input);
            if (host != null && (host.getHost().contains(".") || host.getHost().contains(":"))) {
                target = host;
            }
        }
        // Never send explicit URLs, credentials or unsupported schemes to a search provider.
        if (target == null && !input.contains("://") && !input.contains("@")
                && !input.contains("/") && !input.contains("\\")
                && !input.matches("(?is)^[a-z][a-z0-9+.-]*:.*")) {
            target = BrowserGuard.https("https://duckduckgo.com/?q="
                + android.net.Uri.encode(input));
        }
        if (target == null) {
            pending = null;
            approve.setVisibility(Button.GONE);
            status.setText("Inserisci una ricerca o un indirizzo HTTPS valido");
            return;
        }
        open(target);
        ((android.view.inputmethod.InputMethodManager) getSystemService(INPUT_METHOD_SERVICE))
            .hideSoftInputFromWindow(address.getWindowToken(), 0);
        address.clearFocus();
    }

    private URI historyTarget(int offset) {
        if (web == null) return null;
        android.webkit.WebBackForwardList history = web.copyBackForwardList();
        int index = history.getCurrentIndex() + offset;
        return index >= 0 && index < history.getSize()
            ? BrowserGuard.https(history.getItemAtIndex(index).getUrl()) : null;
    }

    private void refreshNavigation() {
        backPage.setEnabled(historyTarget(-1) != null);
        forwardPage.setEnabled(historyTarget(1) != null);
        reloadPage.setEnabled(activeReaderPage() != null);
    }

    private void visitHistory(int offset) {
        URI target = historyTarget(offset);
        if (target == null) return;
        web.stopLoading();
        readerNavigation++;
        picking = false;
        pending = null;
        approve.setVisibility(Button.GONE);
        approvedOrigin = BrowserGuard.origin(target);
        address.setText(target.toASCIIString());
        status.setText("Browser protetto · " + approvedOrigin);
        web.goBackOrForward(offset);
    }

    private void openSavedLink(Intent data) {
        if (data == null) return;
        URI target = BrowserGuard.https(data.getStringExtra(SavedLinksActivity.LINK));
        if (target != null) open(target);
    }

    private URI activeReaderPage() {
        URI page = BrowserGuard.https(web == null ? null : web.getUrl());
        return BrowserGuard.allowNavigation(approvedOrigin, page) ? page : null;
    }

    private String rememberedScript(URI page, JSONArray acceptedRule) {
        return "window.__adsKillReader?.setRemembered("
            + JSONObject.quote(ReaderOverlayRules.pageOrigin(page)) + ","
            + JSONObject.quote(ReaderOverlayRules.pagePath(page)) + ","
            + overlayRules.read(page).toString() + "," + (acceptedRule == null ? "null" : acceptedRule.toString()) + ");";
    }

    private void hidePickedOverlay(float x, float y) {
        URI page = activeReaderPage();
        if (page == null) return;
        String url = web.getUrl();
        long navigation = readerNavigation;
        long reset = overlayReset;
        String pick = "window.__adsKillReader?.pick(" + x + "," + y + ","
            + Math.max(1, web.getWidth()) + ")";
        web.evaluateJavascript(pick, raw -> {
            if (web == null || navigation != readerNavigation || reset != overlayReset ||
                    !url.equals(web.getUrl()) || activeReaderPage() == null) return;
            try {
                if (raw != null && raw.length() <= 1500 && raw.startsWith("{")) {
                    JSONObject result = new JSONObject(raw);
                    if (!ReaderOverlayRules.pageOrigin(page).equals(result.optString("origin")) ||
                            !ReaderOverlayRules.pagePath(page).equals(result.optString("path"))) return;
                    JSONArray rule = result.optJSONArray("rule");
                    boolean saved = overlayRules.remember(page, rule);
                    if (saved) web.evaluateJavascript(rememberedScript(page, rule), null);
                    status.setText(saved ? "Riquadro nascosto e ricordato"
                        : "Riquadro nascosto solo per questa visita: regola non salvabile");
                    return;
                }
            } catch (JSONException ignored) { }
            status.setText("Nessun riquadro flottante selezionato");
        });
    }

    private void showRememberedRules() {
        picking = false;
        URI page = activeReaderPage();
        if (page == null) {
            status.setText("Apri prima il sito da gestire");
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
                URI current = activeReaderPage();
                if (current != null && site.equals(ReaderOverlayRules.pageOrigin(current)))
                    web.evaluateJavascript(rememberedScript(current, null), null);
                status.setText("Regole ricordate eliminate per " + site);
            })
            .show();
    }

    private void blockedNavigation(URI target, boolean directClick) {
        pending = directClick ? target : null;
        approve.setVisibility(pending != null ? Button.VISIBLE : Button.GONE);
        status.setText(target == null ? "Navigazione non HTTPS bloccata"
            : "Passaggio bloccato verso " + BrowserGuard.origin(target));
    }

    private void open(URI target) {
        readerNavigation++;
        pending = null;
        picking = false;
        approve.setVisibility(Button.GONE);
        web.stopLoading();
        approvedOrigin = BrowserGuard.origin(target);
        String url = target.toASCIIString();
        address.setText(url);
        status.setText("Browser protetto · " + approvedOrigin);
        web.loadUrl(url);
    }

    @SuppressWarnings("deprecation")
    @Override public void onBackPressed() {
        // Avoid silently navigating back to a previously approved different origin.
        if (web != null && web.canGoBack()) {
            android.webkit.WebBackForwardList history = web.copyBackForwardList();
            int previous = history.getCurrentIndex() - 1;
            if (previous >= 0 && BrowserGuard.allowNavigation(approvedOrigin,
                    BrowserGuard.https(history.getItemAtIndex(previous).getUrl()))) {
                web.goBack();
                return;
            }
        }
        finish();
    }

    @Override public void onDestroy() {
        if (web != null) {
            web.stopLoading();
            ((LinearLayout) web.getParent()).removeView(web);
            web.destroy();
            web = null;
        }
        super.onDestroy();
    }
}
