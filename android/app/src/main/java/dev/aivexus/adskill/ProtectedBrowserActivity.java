package dev.aivexus.adskill;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.ClipData;
import android.content.ClipboardManager;
import android.content.SharedPreferences;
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

import java.io.ByteArrayInputStream;
import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.net.URI;
import java.util.List;

public final class ProtectedBrowserActivity extends Activity {
    private static final String SAVED_LINKS = "saved_links";
    private SharedPreferences bookmarkPrefs;
    private volatile String approvedOrigin;
    private URI pending;
    private WebView web;
    private EditText address;
    private TextView status;
    private Button approve;
    private boolean picking;
    private boolean autoHide = true;
    private String readerScript;

    @Override public void onCreate(Bundle state) {
        super.onCreate(state);
        bookmarkPrefs = getSharedPreferences("protected_browser", MODE_PRIVATE);
        LinearLayout shell = new LinearLayout(this);
        shell.setOrientation(LinearLayout.VERTICAL);
        shell.setFitsSystemWindows(true);
        LinearLayout tools = new LinearLayout(this);
        tools.setGravity(Gravity.CENTER_VERTICAL);
        address = new EditText(this);
        address.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_VARIATION_URI);
        address.setSingleLine(true);
        address.setHint("https://");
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
        LinearLayout bookmarkTools = new LinearLayout(this);
        Button saveCopied = new Button(this);
        saveCopied.setText("Salva link copiato");
        saveCopied.setOnClickListener(v -> saveCopiedLink());
        bookmarkTools.addView(saveCopied, new LinearLayout.LayoutParams(0, -2, 1));
        Button savedLinks = new Button(this);
        savedLinks.setText("Link salvati");
        savedLinks.setOnClickListener(v -> showSavedLinks());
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
        shell.addView(hide);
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
        hide.setOnClickListener(v -> {
            picking = !picking;
            status.setText(picking ? "Tocca il riquadro da nascondere (non aprirà il link)"
                : "Selezione annullata");
        });
        web.setOnTouchListener((v, event) -> {
            if (!picking) return false;
            if (event.getActionMasked() == MotionEvent.ACTION_CANCEL) picking = false;
            if (event.getActionMasked() == MotionEvent.ACTION_UP) {
                picking = false;
                String pick = "window.__adsKillReader ? window.__adsKillReader.pick("
                    + event.getX() + "," + event.getY() + "," + Math.max(1, web.getWidth())
                    + ") : false";
                web.evaluateJavascript(pick, result -> status.setText("true".equals(result)
                    ? "Riquadro nascosto fino al prossimo caricamento"
                    : "Nessun riquadro flottante selezionato"));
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
                if (readerScript != null && BrowserGuard.allowNavigation(
                        approvedOrigin, BrowserGuard.https(url))
                    && url.equals(view.getUrl())) {
                    view.evaluateJavascript(readerScript + "\nwindow.__adsKillReader?.setAuto("
                        + autoHide + ");", null);
                }
            }

            @Override public void onPageStarted(WebView view, String url, Bitmap icon) {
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
        open.setOnClickListener(v -> {
            String input = address.getText().toString().trim();
            URI target = BrowserGuard.https(input.contains("://") ? input : "https://" + input);
            if (target == null) {
                pending = null;
                approve.setVisibility(Button.GONE);
                status.setText("Inserisci un indirizzo HTTPS valido");
            } else {
                open(target);
                ((android.view.inputmethod.InputMethodManager)
                    getSystemService(INPUT_METHOD_SERVICE))
                    .hideSoftInputFromWindow(address.getWindowToken(), 0);
                address.clearFocus();
            }
        });
        approve.setOnClickListener(v -> { if (pending != null) open(pending); });
    }

    private void saveCopiedLink() {
        // Only the explicit button tap reads the clipboard; never coerce or dereference content.
        ClipboardManager clipboard = getSystemService(ClipboardManager.class);
        ClipData clip = clipboard == null ? null : clipboard.getPrimaryClip();
        if (clip == null || clip.getItemCount() == 0) {
            status.setText("Nessun link copiato negli appunti");
            return;
        }
        if (clip.getItemCount() != 1) {
            status.setText("Copia un solo link HTTPS");
            return;
        }
        ClipData.Item item = clip.getItemAt(0);
        CharSequence plainText = item.getText();
        String input = plainText != null ? plainText.toString()
            : item.getUri() == null ? null : item.getUri().toString();
        BrowserBookmarks bookmarks = loadSavedLinks();
        switch (bookmarks.save(input)) {
            case SAVED:
                persistSavedLinks(bookmarks);
                status.setText("Link copiato salvato");
                break;
            case DUPLICATE:
                status.setText("Link già salvato");
                break;
            case FULL:
                status.setText("Hai 50 link salvati. Elimina un link per aggiungerne un altro.");
                break;
            case INVALID:
                status.setText("Copia un indirizzo HTTPS valido, senza altro testo");
                break;
        }
    }

    private BrowserBookmarks loadSavedLinks() {
        return new BrowserBookmarks(bookmarkPrefs.getString(SAVED_LINKS, ""));
    }

    private void persistSavedLinks(BrowserBookmarks bookmarks) {
        bookmarkPrefs.edit().putString(SAVED_LINKS, bookmarks.serialize()).apply();
    }

    private void showSavedLinks() {
        List<String> links = loadSavedLinks().links();
        AlertDialog.Builder dialog = new AlertDialog.Builder(this).setTitle("Link salvati");
        if (links.isEmpty()) {
            dialog.setMessage("Nessun link salvato. Copia un indirizzo HTTPS e tocca Salva link copiato.");
        } else {
            dialog.setItems(links.toArray(new String[0]),
                (list, index) -> showSavedLinkActions(links.get(index)));
        }
        dialog.setNegativeButton("Chiudi", null).show();
    }

    private void showSavedLinkActions(String link) {
        new AlertDialog.Builder(this)
            .setTitle("Link salvato")
            .setMessage(link)
            .setPositiveButton("Apri nella lettura protetta", (dialog, which) -> {
                URI target = BrowserGuard.https(link);
                if (target != null) open(target);
            })
            .setNeutralButton("Elimina", (dialog, which) -> {
                BrowserBookmarks bookmarks = loadSavedLinks();
                if (bookmarks.remove(link)) {
                    persistSavedLinks(bookmarks);
                    status.setText("Link eliminato");
                }
                showSavedLinks();
            })
            .setNegativeButton("Indietro", (dialog, which) -> showSavedLinks())
            .show();
    }

    private void blockedNavigation(URI target, boolean directClick) {
        pending = directClick ? target : null;
        approve.setVisibility(pending != null ? Button.VISIBLE : Button.GONE);
        status.setText(target == null ? "Navigazione non HTTPS bloccata"
            : "Passaggio bloccato verso " + BrowserGuard.origin(target));
    }

    private void open(URI target) {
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
