package dev.aivexus.adskill;

import android.app.Activity;
import android.content.Context;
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
import android.widget.EditText;
import android.widget.FrameLayout;
import android.widget.LinearLayout;
import android.widget.ImageButton;
import android.widget.PopupMenu;
import android.view.Menu;
import android.view.View;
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
        final ProtectedAutofillWebView web;
        final BrowserTabGuard guard = new BrowserTabGuard();
        volatile BrowserTrackerShield trackerShield = new BrowserTrackerShield(null, false);
        String address = "";
        String visiblePage, favoriteFinishedPage;
        FavoriteResume.ReadingSession reading;
        String dormantSite;
        volatile boolean forcedHome;
        URI accessSource;
        String accessOffer;
        RedirectConsent.Offer redirectOffer;
        RedirectConsent.Flow redirectFlow;
        boolean privateEntry;
        boolean authReaderSuspended;
        boolean clearOnPublicCommit;
        boolean returningFromRedirect;
        String status = DEFAULT_STATUS;
        int progress = 100;
        String nativeLoadingUrl;
        boolean mainFrameFailed;
        boolean picking;
        ClassicPullRefresh pullRefresh;
        long readerNavigation;
        Tab(ProtectedAutofillWebView web) { this.web = web; }
    }

    private final BrowserTabs<Tab> tabs = new BrowserTabs<>();
    private FrameLayout pages;
    private EverydayHomeView localHome;
    private LinearLayout browserShell;
    private LinearLayout addressTools;
    private View navigationDivider;
    private LinearLayout findBar;
    private EditText findTerm;
    private Tab findTab;
    private URI findPage;
    private Button listTabs;
    private ImageButton backControl;
    private ImageButton forwardControl;
    private ImageButton reloadControl;
    private ImageButton homeControl, siteControl;
    private Tab savedLinkTab;
    private static final int SAVE_FILE = 83;
    private static final java.util.concurrent.Executor FILE_IO = java.util.concurrent.Executors.newSingleThreadExecutor();
    private java.io.File pendingFile;
    private boolean savingFile;
    private boolean resumed;
    private long selectionEpoch, favoriteMenuEpoch;
    private EditText address;
    private AddressClearControl addressClear;
    private FavoriteToolbarControl favoriteTool;
    private TextView status;
    private Button approve;
    private android.widget.ProgressBar loading;
    private BrowserLoadingSpinner loadingSpinner;
    private android.content.SharedPreferences visits;
    private android.content.SharedPreferences tabRestore;
    private static final String RESTORE_ENABLED = "enabled";
    private static final String RESTORE_SNAPSHOT = "sites_v1";
    private static final String ADDRESS_BAR_AT_BOTTOM = "address_bar_at_bottom";
    private static final String HISTORY_ENABLED = "enabled";
    private static final String AUTOFILL_ENABLED = "android_password_autofill_enabled";
    private static final String HISTORY_ENTRIES = "entries";
    private static final int MAX_HISTORY = 100;
    private static final String AUTO_HIDE = "auto_hide_reader_overlays";
    private static final String TRACKER_EXCEPTIONS = "tracker_shield_origin_exceptions";
    private static final int MAX_TRACKER_EXCEPTIONS = 100;
    private boolean autoHide = true;
    private boolean autofillEnabled;
    private String readerScript;
    private ReaderOverlayRules overlayRules;
    private ImageButton newTabControl;
    private long overlayReset;

    @Override public void onCreate(Bundle state) {
        BrowserStart.theme(this);
        super.onCreate(state);
        ScreenshotProtection.apply(getWindow(), false);
        overlayRules = new ReaderOverlayRules(this);
        visits = getSharedPreferences("private_browser_history", MODE_PRIVATE);
        autoHide = visits.getBoolean(AUTO_HIDE, true);
        autofillEnabled = visits.getBoolean(AUTOFILL_ENABLED, false);
        tabRestore = getSharedPreferences("private_normal_tab_restore", MODE_PRIVATE);
        LinearLayout shell = new LinearLayout(this);
        browserShell = shell;
        shell.setOrientation(LinearLayout.VERTICAL);
        // A bottom toolbar must remain above the keyboard and system navigation.
        getWindow().setSoftInputMode(android.view.WindowManager.LayoutParams.SOFT_INPUT_ADJUST_RESIZE);
        if (android.os.Build.VERSION.SDK_INT < 30) shell.setFitsSystemWindows(true);
        LinearLayout tools = new LinearLayout(this);
        addressTools = tools;
        tools.setGravity(Gravity.CENTER_VERTICAL);
        tools.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO_EXCLUDE_DESCENDANTS);
        homeControl = BrowserAddressToolbar.icon(this, tools, R.drawable.browser_home,
                chromeText("Home", "Accueil", "Home", "Inicio"), this::showLocalStart);
        address = BrowserAddressToolbar.attach(this, tools, this::submitAddress);
        var field = (LinearLayout) address.getParent();
        siteControl = BrowserAddressToolbar.icon(this, field, R.drawable.browser_site_information,
                chromeText("Informazioni sul sito", "Informations sur le site", "Site information", "Información del sitio"),
                this::showSiteInformation);
        field.removeView(siteControl);
        field.addView(siteControl, 0, siteControl.getLayoutParams());
        addressClear = AddressClearControl.attach(tools, address, () -> {
            Tab tab = tabs.active();
            return tab != null && !tab.privateEntry && tab.redirectOffer == null && tab.accessOffer == null
                    && (favoriteTool == null || !favoriteTool.visible());
        });
        favoriteTool = new FavoriteToolbarControl(this, field, address,
                () -> currentFavoriteTarget(tabs.active()), () -> null,
                () -> settledFavoriteSite(tabs.active()), () -> {
                    Tab selected = tabs.active();
                    return selectionEpoch + ":" + (selected == null ? -1 : selected.readerNavigation);
                }, this::refreshAddressClear);
        var menu = BrowserAddressToolbar.menu(this, tools, UiPrefs.text(this, "browser_menu"), () -> {});
        menu.setOnClickListener(this::showBrowserMenu);
        shell.addView(tools);
        loading = new android.widget.ProgressBar(this, null, android.R.attr.progressBarStyleHorizontal);
        loading.setVisibility(android.view.View.GONE);
        shell.addView(loading, new LinearLayout.LayoutParams(-1, dp(3)));
        status = new TextView(this);
        status.setMaxLines(2);
        status.setEllipsize(android.text.TextUtils.TruncateAt.END);
        renderStatus(DEFAULT_STATUS);
        shell.addView(status);
        approve = new Button(this);
        approve.setText("Apri il dominio indicato");
        approve.setVisibility(Button.GONE);
        shell.addView(approve);
        createFindBar(shell);
        pages = new FrameLayout(this);
        localHome = new EverydayHomeView(this, this::openBookmarks, SavedHomeShortcut::page, this::openHomeFavorite);
        pages.addView(localHome, new FrameLayout.LayoutParams(-1, -1));
        shell.addView(pages, new LinearLayout.LayoutParams(-1, 0, 1));
        View divider = new View(this);
        navigationDivider = divider;
        divider.setBackgroundColor(UiPrefs.dark(this) ? 0xff33465a : 0xffe2e5e9);
        shell.addView(divider, new LinearLayout.LayoutParams(-1, dp(1)));
        LinearLayout navigation = new LinearLayout(this);
        navigation.setBackgroundColor(UiPrefs.card(this));
        navigation.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO_EXCLUDE_DESCENDANTS);
        shell.addView(navigation, new LinearLayout.LayoutParams(-1, dp(48)));
        backControl = navigationButton(navigation, R.drawable.browser_back, UiPrefs.text(this, "browser_back"),
            ignored -> visitHistory(-1));
        forwardControl = navigationButton(navigation, R.drawable.browser_forward, UiPrefs.text(this, "browser_forward"),
            ignored -> visitHistory(1));
        reloadControl = navigationButton(navigation, R.drawable.browser_reload, UiPrefs.text(this, "browser_reload"),
            ignored -> reloadActivePage());
        loadingSpinner = new BrowserLoadingSpinner(this, navigation, reloadControl,
                chromeText("Caricamento pagina", "Chargement de la page", "Page loading", "Cargando página"));
        newTabControl = navigationButton(navigation, R.drawable.browser_add, UiPrefs.text(this, "browser_new_tab"), ignored -> addTab());
        listTabs = toolbarButton(navigation, "1", "Schede", this::showTabPicker);
        positionAddressBar(visits.getBoolean(ADDRESS_BAR_AT_BOTTOM, false));
        setContentView(shell);
        BrowserStart.fit(this, shell);
        try (var asset = getAssets().open("reader-overlay.js")) {
            var bytes = new ByteArrayOutputStream();
            byte[] buffer = new byte[4096];
            for (int n; (n = asset.read(buffer)) != -1; ) bytes.write(buffer, 0, n);
            readerScript = new String(bytes.toByteArray(), StandardCharsets.UTF_8);
        } catch (IOException ignored) { readerScript = null; }
        approve.setOnClickListener(v -> {
            Tab tab = tabs.active();
            if (tab == null) return;
            if (tab.dormantSite != null) {
                open(tab, BrowserGuard.https(tab.dormantSite));
                return;
            }
            if (tab.guard.pending() == null && tab.redirectOffer != null) {
                confirmRedirect(tab);
                return;
            }
            if (tab.guard.pending() == null && tab.accessOffer != null) {
                confirmAccessSignIn(tab);
                return;
            }
            URI target = tab.guard.takePending();
            renderApproval(tab);
            if (target != null) open(tab, target);
        });
        restoreDormantTabs();
        Intent launch = getIntent();
        if (state == null && launch != null) {
            if (SystemBrowserEntryActivity.SYSTEM_HTTPS.equals(launch.getAction())) {
                URI target = InboundBrowserUrl.accepts(launch.getDataString());
                setIntent(new Intent(this, ProtectedBrowserActivity.class));
                if (target != null) {
                    prepareExplicitLaunchTab();
                    open(tabs.active(), target);
                }
            } else {
                if (BrowserGuard.https(launch.getStringExtra(SavedLinksActivity.LINK)) != null)
                    prepareExplicitLaunchTab();
                openSavedLink(tabs.active(), launch);
            }
        }
    }

    private Tab createTab() {
        ProtectedAutofillWebView web = new ProtectedAutofillWebView(this);
        Tab tab = new Tab(web);
        web.setAutofillEligibility(() -> isAutofillPageEligible(tab));
        web.setDownloadListener((url, agent, disposition, mime, size) -> offerFile(tab, url));
        tab.pullRefresh = new ClassicPullRefresh(web, () -> pullRefreshProof(tab), () -> {
            if (pullRefreshProof(tab) != null) reloadActivePage();
        });
        web.setOnTouchListener((v, event) -> {
            if (!isActive(tab) || !tab.picking) {
                tab.pullRefresh.observe(event);
                return false;
            }
            tab.pullRefresh.cancel();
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
                if (progress == 100 && isActive(tab)) {
                    refreshFavoriteToolbar();
                    tab.pullRefresh.prepare(pullRefreshProof(tab));
                }
            }

            @Override public boolean onCreateWindow(WebView view, boolean dialog,
                    boolean userGesture, android.os.Message resultMsg) {
                setStatus(tab, "Finestra aggiuntiva bloccata");
                return false;
            }
        });
        web.setWebViewClient(new WebViewClient() {
            @Override public boolean shouldOverrideUrlLoading(WebView view, WebResourceRequest request) {
                if (tab.guard.closed() || tab.forcedHome) return true;
                URI target = BrowserGuard.https(request.getUrl().toString());
                if (!request.isForMainFrame()) return !tab.guard.allows(target) && target == null;
                observeReadingRequest(tab, view, request, target);
                if (tab.guard.allows(target)) {
                    if (tab.redirectFlow == null && tab.privateEntry && isActive(tab) && resumed
                            && "GET".equals(request.getMethod()) && request.hasGesture() && !request.isRedirect()) {
                        tab.privateEntry = false;
                        tab.authReaderSuspended = false;
                        tab.visiblePage = null;
                    }
                    rememberAccessSource(tab, target);
                    renderApproval(tab);
                    return false;
                }
                tab.redirectOffer = null;
                long now = android.os.SystemClock.elapsedRealtime();
                boolean foregroundRedirect = isActive(tab) && resumed
                    && RedirectConsent.eligible(true, request.isRedirect(), request.getMethod(), target);
                if (request.isRedirect()) {
                    tab.authReaderSuspended = true;
                    tab.picking = false;
                }
                if (foregroundRedirect && tab.redirectFlow != null
                        && tab.redirectFlow.returnsTo(target, now) && !tab.returningFromRedirect
                        && authorizeTab(tab, target)) {
                    tab.returningFromRedirect = true;
                    tab.accessOffer = null;
                    renderApproval(tab);
                    return false; // Let WebView run the existing GET; do not reconstruct it.
                }
                if (foregroundRedirect && !tab.returningFromRedirect && tab.accessSource != null
                        && tab.guard.allows(tab.accessSource) && RedirectConsent.publicUrl(tab.accessSource) != null
                        && (tab.redirectFlow == null || tab.redirectFlow.canContinue(now))) {
                    tab.redirectOffer = new RedirectConsent.Offer(target, now, tab.readerNavigation);
                    tab.web.postDelayed(() -> {
                        if (tab.redirectOffer != null && !tab.redirectOffer.valid(
                                android.os.SystemClock.elapsedRealtime(), tab.readerNavigation)) {
                            tab.redirectOffer = null;
                            tab.accessOffer = null;
                            renderApproval(tab);
                        }
                    }, RedirectConsent.OFFER_MS);
                }
                tab.accessOffer = foregroundRedirect
                        && AccessSignIn.matches(tab.accessSource, target, tab.guard.origin())
                    ? AccessSignIn.browserUrl(tab.accessSource) : null;
                blockedNavigation(tab, target,
                    "GET".equals(request.getMethod()) && request.hasGesture() && !request.isRedirect());
                return true;
            }

            @Override public WebResourceResponse shouldInterceptRequest(
                    WebView view, WebResourceRequest request) {
                URI target = BrowserGuard.https(request.getUrl().toString());
                boolean mainFrame = request.isForMainFrame();
                if (!tab.forcedHome && !BrowserGuard.isOnionHost(request.getUrl().getHost())
                        && !tab.guard.blocks(target, mainFrame)
                        && !tab.trackerShield.intercept(target, mainFrame, request.getMethod())) return null;
                return new WebResourceResponse("text/plain", "UTF-8", 403, "Blocked",
                    java.util.Collections.emptyMap(), new ByteArrayInputStream(new byte[0]));
            }

            @Override public void onReceivedError(WebView view, WebResourceRequest request,
                    android.webkit.WebResourceError error) {
                if (!tab.guard.closed() && request.isForMainFrame()) {
                    tab.mainFrameFailed = true;
                    finishLoading(tab, request.getUrl().toString());
                    tab.reading = null;
                    if (isActive(tab)) refreshFavoriteToolbar();
                    tab.web.updateAutofillImportance();
                    persistNormalTabs();
                }
            }

            @Override public void onReceivedHttpError(WebView view, WebResourceRequest request,
                    WebResourceResponse error) {
                if (!tab.guard.closed() && request.isForMainFrame()) {
                    tab.mainFrameFailed = true;
                    finishLoading(tab, request.getUrl().toString());
                    tab.reading = null;
                    if (isActive(tab)) refreshFavoriteToolbar();
                    tab.web.updateAutofillImportance();
                    persistNormalTabs();
                }
            }

            @Override public void onPageFinished(WebView view, String url) {
                if (tab.guard.closed() || tab.forcedHome) return;
                if (url.equals(view.getUrl())) finishLoading(tab, url);
                if (!tab.mainFrameFailed && url.equals(view.getUrl()) && !tab.privateEntry) {
                    tab.favoriteFinishedPage = url;
                    commitReading(tab, view, url);
                    recordVisit(tab, url);
                }

                applyReader(tab, view, url);
                renderNavigation(tab);
            }

            @Override public void onPageCommitVisible(WebView view, String url) {
                if (!tab.guard.closed() && !tab.forcedHome) {
                    if (url.equals(view.getUrl()) && tab.guard.allows(BrowserGuard.https(url))) {
                        tab.visiblePage = url;
                        if (tab.privateEntry) {
                            view.clearHistory();
                            if (tab.returningFromRedirect) {
                                tab.redirectFlow = null;
                                tab.returningFromRedirect = false;
                            }
                        } else {
                            if (tab.clearOnPublicCommit) {
                                view.clearHistory();
                                tab.clearOnPublicCommit = false;
                            }
                        }
                    }
                    renderProgress(tab);
                    commitReading(tab, view, url);
                    applyReader(tab, view, url);
                    renderNavigation(tab);
                    persistNormalTabs();
                }
            }

            @Override public void doUpdateVisitedHistory(WebView view, String url, boolean reload) {
                super.doUpdateVisitedHistory(view, url, reload);
                if (tab.guard.closed() || tab.forcedHome) return;
                URI visited = BrowserGuard.https(url);
                if (tab.reading != null && !tab.reading.expects(url)) tab.reading = null;
                if (tab.guard.allows(visited)) {
                    // A blocked 30x may notify history for its still-current source page.
                    // Keep the offer only for that very source; any new entry invalidates it.
                    if (tab.redirectOffer == null || tab.accessSource == null || !java.util.Objects.equals(RedirectConsent.publicUrl(tab.accessSource),
                            RedirectConsent.publicUrl(visited))) {
                        tab.readerNavigation++;
                        if (tab.accessOffer == null || tab.redirectOffer != null) rememberAccessSource(tab, visited);
                    }
                }
                tab.guard.clearPending();
                renderApproval(tab);

                applyReader(tab, view, url);
            }

            @Override public void onPageStarted(WebView view, String url, Bitmap icon) {
                if (isActive(tab) && ScreenshotProtection.sensitiveAddress(url)) ScreenshotProtection.apply(getWindow(), true);
                if (findTab == tab) closeFindBar();
                if (tab.forcedHome) { stopLoading(tab); return; }
                if (tab.guard.closed()) return;
                tab.readerNavigation++;
                tab.pullRefresh.documentChanged();
                if (tab.reading != null && !tab.reading.acceptsStart(url)) tab.reading = null;
                tab.visiblePage = null;
                tab.favoriteFinishedPage = null;
                tab.picking = false;
                tab.guard.clearPending();
                URI target = BrowserGuard.https(url);
                if (!tab.guard.allows(target)) {
                    tab.reading = null;
                    stopLoading(tab);
                    blockedNavigation(tab, target, false);
                    return;
                }
                rememberAccessSource(tab, target);
                renderApproval(tab);
                tab.mainFrameFailed = false;
                tab.nativeLoadingUrl = url;
                renderProgress(tab);
                setStatus(tab, DEFAULT_STATUS);
                tab.address = tab.privateEntry ? "https://" + BrowserGuard.origin(target) : url;
                if (isActive(tab) && (tab.privateEntry || !address.hasFocus())) address.setText(tab.address);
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
        if (isActive(tab)) renderStatus(value);
    }

    private void renderStatus(String value) {
        status.setText(value);
        status.setVisibility(DEFAULT_STATUS.equals(value) ? android.view.View.GONE : android.view.View.VISIBLE);
    }

    private void renderProgress(Tab tab) {
        if (!isActive(tab)) return;
        loading.setProgress(tab.progress);
        loading.setVisibility(tab.progress < 100
            ? android.view.View.VISIBLE : android.view.View.GONE);
        if (loadingSpinner != null) loadingSpinner.show(resumed && !isHome(tab)
                && tab.nativeLoadingUrl != null && !visibleCommit(tab));
    }

    private boolean visibleCommit(Tab tab) {
        return !tab.mainFrameFailed && tab.visiblePage != null && tab.visiblePage.equals(tab.web.getUrl());
    }

    private void finishLoading(Tab tab, String url) {
        if (tab.nativeLoadingUrl == null || url == null
                || !(url.equals(tab.nativeLoadingUrl) || url.equals(tab.visiblePage))) return;
        tab.nativeLoadingUrl = null;
        renderProgress(tab);
    }

    private void stopLoading(Tab tab) {
        tab.nativeLoadingUrl = null;
        tab.web.stopLoading();
        renderProgress(tab);
    }

    private void renderApproval(Tab tab) {
        if (isActive(tab)) updateScreenshotProtection();
        if (addressClear != null) addressClear.refresh();
        if (!isActive(tab)) return;
        URI pending = tab.guard.pending();
        if (tab.dormantSite != null) approve.setText("Riapri sito");
        else if (pending != null) approve.setText("Apri " + BrowserGuard.origin(pending));
        else if (tab.redirectOffer != null) approve.setText("Continua in ADS Kill");
        else if (tab.accessOffer != null) approve.setText("Accedi ad AIVEXUS nel browser");
        approve.setVisibility(tab.dormantSite != null || pending != null || tab.redirectOffer != null || tab.accessOffer != null
            ? Button.VISIBLE : Button.GONE);
        renderNavigation(tab);
        persistNormalTabs();
    }

    private static boolean isHome(Tab tab) {
        return tab != null && !tab.privateEntry && tab.dormantSite == null
                && (tab.forcedHome || tab.guard.origin() == null);
    }

    private void renderHome(Tab tab) {
        if (localHome == null) return;
        boolean home = isHome(tab);
        localHome.setVisibility(home ? View.VISIBLE : View.GONE);
        tab.web.setVisibility(home ? View.GONE : View.VISIBLE);
        if (home) {
            localHome.bringToFront();
            localHome.refreshShortcuts();
        }
    }

    private void refreshAddressClear() { if (addressClear != null) addressClear.refresh(); }
    private void refreshFavoriteToolbar() { if (favoriteTool != null) favoriteTool.refresh(); }
    private void reloadFavoriteToolbar() { if (favoriteTool != null) favoriteTool.invalidate(); }

    private void renderNavigation(Tab tab) {
        if (!isActive(tab)) return;
        updateScreenshotProtection();
        refreshFavoriteToolbar();
        refreshAddressClear();
        tab.pullRefresh.prepare(pullRefreshProof(tab));
        renderHome(tab);
        tab.web.updateAutofillImportance();
        enableShortcut(backControl, historyTarget(tab, -1) != null);
        enableShortcut(forwardControl, historyTarget(tab, 1) != null);
        enableShortcut(reloadControl, !tab.privateEntry && activeReaderPage(tab) != null);
        enableShortcut(homeControl, canShowLocalStart(tab));
        enableShortcut(siteControl, siteInformationOrigin(tab) != null);
    }

    private String chromeText(String it, String fr, String en, String es) {
        return switch (BrowserStart.language(this)) {
            case "it" -> it;
            case "fr" -> fr;
            case "es" -> es;
            default -> en;
        };
    }

    private boolean canShowLocalStart(Tab tab) {
        return isActive(tab) && !isHome(tab) && !authSuspendsReader(tab)
                && tab.redirectFlow == null && tab.guard.pending() == null;
    }

    private void showLocalStart() {
        var tab = tabs.active();
        if (!resumed || !canShowLocalStart(tab)) return;
        closeFindBar();
        tab.forcedHome = true;
        tab.reading = null;
        tab.dormantSite = null;
        tab.address = "";
        tab.visiblePage = null;
        tab.accessSource = null;
        tab.readerNavigation++;
        tab.picking = false;
        tab.progress = 100;
        stopLoading(tab);
        tab.web.onPause();
        address.clearFocus();
        getSystemService(android.view.inputmethod.InputMethodManager.class)
                .hideSoftInputFromWindow(address.getWindowToken(), 0);
        address.setText("");
        setStatus(tab, DEFAULT_STATUS);
        renderProgress(tab);
        renderApproval(tab);
    }

    private String siteInformationOrigin(Tab tab) {
        if (!isActive(tab) || !resumed || isHome(tab) || tab.mainFrameFailed || authSuspendsReader(tab)
                || tab.guard.pending() != null || tab.visiblePage == null
                || !tab.visiblePage.equals(tab.web.getUrl())) return null;
        URI page = activeReaderPage(tab);
        return page == null ? null : "https://" + BrowserGuard.origin(page);
    }

    private void showSiteInformation() {
        var tab = tabs.active();
        var origin = siteInformationOrigin(tab);
        if (origin == null) return;
        var message = new StringBuilder(origin).append("\n\n")
                .append(chromeText("Indirizzo HTTPS. Stato del certificato non mostrato.",
                        "Adresse HTTPS. État du certificat non affiché.",
                        "HTTPS address. Certificate status not shown.",
                        "Dirección HTTPS. No se muestra el estado del certificado."));
        if (!CookieManager.getInstance().acceptThirdPartyCookies(tab.web)) {
            message.append("\n\n").append(chromeText("Cookie di terze parti bloccati",
                    "Cookies tiers bloqués", "Third-party cookies blocked", "Cookies de terceros bloqueadas"));
        }
        new CaptureDialogBuilder(this)
                .setTitle(chromeText("Informazioni sul sito", "Informations sur le site", "Site information", "Información del sitio"))
                .setMessage(message.toString())
                .setPositiveButton(chromeText("Chiudi", "Fermer", "Close", "Cerrar"), null)
                .show();
    }

    private static void enableShortcut(View view, boolean enabled) {
        view.setEnabled(enabled);
        view.setAlpha(enabled ? 1f : .45f);
    }

    private void deactivate(Tab tab) {
        if (findTab == tab) closeFindBar();
        if (tab == null) return;
        tab.address = address.getText().toString();
        tab.reading = null;
        tab.accessOffer = null;
        tab.redirectOffer = null;
        tab.guard.clearPending();
        tab.picking = false;
        tab.web.onPause();
        tab.web.setVisibility(android.view.View.GONE);
        tab.web.updateAutofillImportance();
    }

    private void refreshTabUi() {
        updateScreenshotProtection();
        selectionEpoch++;
        Tab tab = tabs.active();
        listTabs.setText(Integer.toString(tabs.size()));
        if (newTabControl != null) enableShortcut(newTabControl, tabs.canAdd());
        listTabs.setContentDescription(UiPrefs.format(this, "browser_tabs_count", tabs.size(), BrowserTabs.LIMIT));
        if (tab == null) return;
        ((android.view.inputmethod.InputMethodManager) getSystemService(INPUT_METHOD_SERVICE))
            .hideSoftInputFromWindow(address.getWindowToken(), 0);
        address.clearFocus();
        address.setText(tab.address);
        if (favoriteTool != null) favoriteTool.endEditing();
        renderStatus(tab.status);
        tab.web.setVisibility(android.view.View.VISIBLE);
        if (resumed && !tab.forcedHome) tab.web.onResume();
        renderProgress(tab);
        renderApproval(tab);

        syncReader(tab);
    }

    private void addTab() {
        if (!tabs.canAdd()) return;
        deactivate(tabs.active());
        Tab tab = tabs.add(this::createTab);
        pages.addView(tab.web, new FrameLayout.LayoutParams(-1, -1));
        refreshTabUi();
    }

    private void restoreDormantTabs() {
        var restored = RestoredBrowserTabs.decode(tabRestore.getBoolean(RESTORE_ENABLED, false)
            ? tabRestore.getString(RESTORE_SNAPSHOT, "") : "");
        Tab selected = null;
        for (int i = 0; i < restored.homes().size(); i++) {
            Tab tab = tabs.add(this::createTab);
            tab.dormantSite = restored.homes().get(i);
            tab.status = "Scheda ripristinata: " + tab.dormantSite;
            tab.web.setVisibility(View.GONE);
            pages.addView(tab.web, new FrameLayout.LayoutParams(-1, -1));
            if (i == restored.selected()) selected = tab;
        }
        if (tabs.size() == 0) addTab();
        else {
            if (selected != null) tabs.select(selected);
            refreshTabUi();
        }
    }

    private void prepareExplicitLaunchTab() {
        if (tabs.active() != null && tabs.active().dormantSite != null && tabs.canAdd()) addTab();
    }

    private void persistNormalTabs() {
        if (!tabRestore.getBoolean(RESTORE_ENABLED, false)) return;
        var homes = new java.util.ArrayList<String>();
        int selected = -1;
        for (Tab tab : tabs.snapshot()) {
            String home = tab.dormantSite;
            if (home == null) {
                if (tab.mainFrameFailed || authSuspendsReader(tab) || tab.redirectFlow != null
                        || tab.guard.pending() != null || tab.visiblePage == null
                        || !tab.visiblePage.equals(tab.web.getUrl())
                        || !tab.guard.allows(BrowserGuard.https(tab.visiblePage))) continue;
                home = RestoredBrowserTabs.fromCommitted(tab.visiblePage);
            }
            if (home == null) continue;
            if (tab == tabs.active()) selected = homes.size();
            homes.add(home);
        }
        String encoded = RestoredBrowserTabs.encode(homes, selected);
        if (!encoded.equals(tabRestore.getString(RESTORE_SNAPSHOT, ""))) {
            var editor = tabRestore.edit();
            if (encoded.isEmpty()) editor.remove(RESTORE_SNAPSHOT);
            else editor.putString(RESTORE_SNAPSHOT, encoded);
            editor.apply();
        }
    }

    private void showTabRestore() {
        boolean enabled = tabRestore.getBoolean(RESTORE_ENABLED, false);
        new CaptureDialogBuilder(this).setTitle("Ripristino schede normali")
            .setMessage("Ricorda solo le home HTTPS delle schede normali sul dispositivo. "
                + "Non conserva la pagina esatta, gli accessi o le schede Tor. "
                + "Nessun sito viene caricato finché non tocchi «Riapri sito».")
            .setNegativeButton("Chiudi", null)
            .setPositiveButton(enabled ? "Disattiva" : "Attiva", (dialog, button) -> {
                var editor = tabRestore.edit().putBoolean(RESTORE_ENABLED, !enabled);
                if (enabled) editor.remove(RESTORE_SNAPSHOT);
                editor.apply();
                if (!enabled) persistNormalTabs();
            }).show();
    }

    private void showTabPicker() {
        var listed = tabs.snapshot();
        if (listed.isEmpty()) return;
        var cards = new java.util.ArrayList<BrowserTabOverview.Card>();
        for (int i = 0; i < listed.size(); i++) {
            Tab tab = listed.get(i);
            boolean hidden = authSuspendsReader(tab) || tab.clearOnPublicCommit;
            String origin = tab.guard.origin();
            String host = !hidden && origin != null ? BrowserTabOverview.host("https://" + origin) : "";
            boolean committed = !hidden && !tab.mainFrameFailed && tab.visiblePage != null
                    && tab.visiblePage.equals(tab.web.getUrl());
            if (!hidden && tab.dormantSite != null) host = BrowserTabOverview.host(tab.dormantSite);
            String title = committed ? tab.web.getTitle()
                    : !host.isBlank() && tab.dormantSite != null ? "Da riaprire: " + host : "";
            cards.add(new BrowserTabOverview.Card(i + 1, title == null ? "" : title, host,
                    tab == tabs.active(), hidden, () -> {
                        if (tab == tabs.active() || !tabs.contains(tab)) return;
                        deactivate(tabs.active());
                        tabs.select(tab);
                        refreshTabUi();
                    }, () -> closeTab(tab)));
        }
        BrowserTabOverview.show(this, cards, tabs.canAdd() ? this::addTab : null, null, "");
    }

    private void disposeTab(Tab tab) {
        if (findTab == tab) closeFindBar();
        tab.guard.close();
        tab.redirectOffer = null;
        tab.accessOffer = null;
        tab.accessSource = null;
        tab.redirectFlow = null;
        tab.visiblePage = null;
        tab.picking = false;
        stopLoading(tab);
        tab.web.onPause();
        pages.removeView(tab.web);
        tab.web.destroy();
    }

    private void closeActiveTab() { closeTab(tabs.active()); }

    private void closeTab(Tab selected) {
        Tab tab = tabs.remove(selected);
        if (tab == null) return;
        disposeTab(tab);
        if (tabs.active() == null) addTab();
        else refreshTabUi();
    }

    static boolean autofillPreference(Context context) {
        return context.getSharedPreferences("private_browser_history", MODE_PRIVATE)
                .getBoolean(AUTOFILL_ENABLED, false);
    }

    static void setAutofillPreference(Context context, boolean enabled) {
        context.getSharedPreferences("private_browser_history", MODE_PRIVATE)
                .edit().putBoolean(AUTOFILL_ENABLED, enabled).apply();
    }

    @Override protected void onResume() {
        super.onResume();
        updateScreenshotProtection();
        autofillEnabled = autofillPreference(this);
        resumed = true;
        reloadFavoriteToolbar();
        Tab tab = tabs.active();
        if (tab != null) {
            if (!tab.forcedHome) tab.web.onResume();
            renderProgress(tab);
            tab.web.updateAutofillImportance();
            // Activity resume is not a native document commit. Do not feed stale
            // pre-navigation error/URL state into a freshly opened reading lease.
            String current = tab.web.getUrl();
            if (FavoriteResume.hasExactCommitReceipt(current, tab.visiblePage, tab.favoriteFinishedPage))
                commitReading(tab, tab.web, current);
            renderNavigation(tab);
        }
    }

    @Override public void onWindowFocusChanged(boolean focused) {
        super.onWindowFocusChanged(focused);
        Tab tab = tabs.active();
        if (tab == null || tab.pullRefresh == null) return;
        if (!focused) tab.pullRefresh.cancel();
        else tab.pullRefresh.prepare(pullRefreshProof(tab));
    }

    @Override protected void onPause() {
        closeFindBar();
        resumed = false;
        if (loadingSpinner != null) loadingSpinner.show(false);
        refreshFavoriteToolbar();
        Tab tab = tabs.active();
        if (tab != null) {
            tab.reading = null;
            tab.guard.clearPending();
            tab.redirectOffer = null;
            tab.accessOffer = null;
            tab.picking = false;
            tab.pullRefresh.cancel();
            selectionEpoch++;
            renderApproval(tab);
            tab.web.onPause();
        }
        super.onPause();
    }

    private boolean downloadVisible(Tab tab) {
        return resumed && isActive(tab) && !authSuspendsReader(tab) && !tab.mainFrameFailed
            && tab.guard.pending() == null && tab.visiblePage != null
            && tab.visiblePage.equals(tab.web.getUrl()) && tab.visiblePage.equals(address.getText().toString());
    }

    private void offerFile(Tab tab, String raw) {
        URI url = BrowserDownload.target(raw, tab.guard.origin());
        if (url == null || savingFile || !downloadVisible(tab)) return;
        long nav = tab.readerNavigation;
        long select = selectionEpoch;
        new CaptureDialogBuilder(this).setTitle("Scarica questo file")
            .setMessage("Scarica senza inviare password o cookie:\n\n" + url.toASCIIString())
            .setNegativeButton("Annulla", null)
            .setPositiveButton("Scarica", (dialog, button) -> {
                if (savingFile || select != selectionEpoch || nav != tab.readerNavigation
                        || !downloadVisible(tab) || !tab.guard.allows(url)) return;
                savingFile = true;
                FILE_IO.execute(() -> stageDownload(tab, url, nav, select));
            }).show();
    }

    private void stageDownload(Tab tab, URI url, long nav, long select) {
        java.io.File temp = null;
        try {
            temp = java.io.File.createTempFile("adskill-download-", ".part", getCacheDir());
            try (var out = new java.io.FileOutputStream(temp)) {
                BrowserDownload.fetch(url, out);
            }
            final var file = temp;
            runOnUiThread(() -> {
                if (!downloadVisible(tab) || select != selectionEpoch || nav != tab.readerNavigation) {
                    file.delete();
                    savingFile = false;
                    return;
                }
                pendingFile = file;
                try {
                    startActivityForResult(new Intent(Intent.ACTION_CREATE_DOCUMENT)
                        .addCategory(Intent.CATEGORY_OPENABLE).setType("application/octet-stream")
                        .putExtra(Intent.EXTRA_TITLE, BrowserDownload.name(url)), SAVE_FILE);
                } catch (android.content.ActivityNotFoundException | SecurityException unavailable) {
                    pendingFile.delete();
                    pendingFile = null;
                    savingFile = false;
                    setStatus(tab, "Selettore file non disponibile");
                }
            });
        } catch (java.io.IOException | SecurityException failure) {
            if (temp != null) temp.delete();
            runOnUiThread(() -> {
                savingFile = false;
                setStatus(tab, "Download non riuscito o non consentito");
            });
        }
    }

    private void saveStagedFile(int resultCode, Intent data) {
        var file = pendingFile;
        pendingFile = null;
        var target = data == null ? null : data.getData();
        Tab tab = tabs.active();
        if (file == null || resultCode != RESULT_OK || target == null || !"content".equals(target.getScheme())) {
            if (file != null) file.delete();
            savingFile = false;
            setStatus(tab, "Salvataggio annullato");
            return;
        }
        FILE_IO.execute(() -> {
            boolean saved = false;
            try (var in = new java.io.FileInputStream(file);
                 var out = getContentResolver().openOutputStream(target, "w")) {
                if (out != null) {
                    byte[] chunk = new byte[8192];
                    int count;
                    while ((count = in.read(chunk)) != -1) out.write(chunk, 0, count);
                    out.flush();
                    saved = true;
                }
            } catch (java.io.IOException | SecurityException failure) {
                saved = false;
            } finally {
                file.delete();
            }
            boolean success = saved;
            runOnUiThread(() -> {
                savingFile = false;
                setStatus(tab, success ? "File salvato" : "Impossibile salvare il file");
            });
        });
    }

    @Override protected void onActivityResult(int requestCode, int resultCode, Intent data) {
        super.onActivityResult(requestCode, resultCode, data);
        if (requestCode == SAVE_FILE) {
            saveStagedFile(resultCode, data);
            return;
        }
        if (requestCode == OPEN_SAVED_LINK) {
            Tab tab = savedLinkTab;
            savedLinkTab = null;
            if (resultCode == RESULT_OK && isActive(tab)) openSavedLink(tab, data);
        }
    }

    private void saveCurrentPage() {
        Tab tab = tabs.active();
        URI page = activeReaderPage(tab);
        if (page == null || tab.privateEntry) {
            setStatus(tab, tab != null && tab.privateEntry ? "Le pagine di accesso non si salvano"
                : "Apri prima una pagina da salvare");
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
                if (!isFinishing() && !isDestroyed()) {
                    setStatus(tab, feedback);
                    reloadFavoriteToolbar();
                }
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
        AlertDialog.Builder dialog = new CaptureDialogBuilder(this).setTitle("Cronologia locale")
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
                new CaptureDialogBuilder(this).setTitle("Cancellare tutta la cronologia?")
                    .setMessage("I preferiti non saranno cancellati.")
                    .setNegativeButton("Annulla", null)
                    .setPositiveButton("Cancella", (confirm, button) -> {
                        visits.edit().remove(HISTORY_ENTRIES).apply();
                        setStatus(tab, "Cronologia cancellata");
                    }).show());
        }
        dialog.show();
    }

    private int dp(int value) {
        return Math.round(value * getResources().getDisplayMetrics().density);
    }

    private void styleShortcut(View view, String description, View.OnClickListener action) {
        android.util.TypedValue ripple = new android.util.TypedValue();
        if (getTheme().resolveAttribute(android.R.attr.selectableItemBackground, ripple, true)) {
            view.setBackgroundResource(ripple.resourceId);
        }
        view.setContentDescription(description);
        view.setTooltipText(description);
        view.setOnClickListener(action);
    }

    private Button toolbarButton(LinearLayout row, String label, String description, Runnable action) {
        Button button = new Button(this);
        button.setText(label);
        button.setTextSize(18);
        button.setMinWidth(0);
        button.setMinimumWidth(0);
        button.setPadding(0, 0, 0, 0);
        styleShortcut(button, description, v -> action.run());
        row.addView(button, new LinearLayout.LayoutParams(dp(48), dp(48)));
        return button;
    }

    private ImageButton navigationButton(LinearLayout row, int icon, String title, View.OnClickListener action) {
        ImageButton button = new ImageButton(this);
        button.setImageResource(icon);
        button.setImageTintList(android.content.res.ColorStateList.valueOf(UiPrefs.textColor(this)));
        styleShortcut(button, title, action);
        row.addView(button, new LinearLayout.LayoutParams(0, dp(48), 1));
        return button;
    }

    private void reloadActivePage() {
        Tab tab = tabs.active();
        URI page = activeReaderPage(tab);
        if (page == null || tab.privateEntry) return;
        tab.reading = null;
        rememberAccessSource(tab, page);
        tab.guard.clearPending();
        renderApproval(tab);
        tab.web.reload();
    }

    private void openBookmarks() {
        Tab tab = tabs.active();
        if (tab == null) return;
        savedLinkTab = tab;
        startActivityForResult(new Intent(this, SavedLinksActivity.class), OPEN_SAVED_LINK);
    }

    private void positionAddressBar(boolean bottom) {
        int position = browserShell.indexOfChild(addressTools);
        if (!bottom && position == 0) return;
        if (bottom && position + 1 == browserShell.indexOfChild(navigationDivider)) return;
        var params = addressTools.getLayoutParams();
        if (address.hasFocus()) {
            var keyboard = getSystemService(android.view.inputmethod.InputMethodManager.class);
            if (keyboard != null && address.getWindowToken() != null)
                keyboard.hideSoftInputFromWindow(address.getWindowToken(), 0);
            address.clearFocus();
        }
        browserShell.removeView(addressTools);
        int target = bottom ? browserShell.indexOfChild(navigationDivider) : 0;
        browserShell.addView(addressTools, target, params);
    }

    private void changeAddressBarPosition(boolean bottom) {
        positionAddressBar(bottom);
        visits.edit().putBoolean(ADDRESS_BAR_AT_BOTTOM, bottom).apply();
    }

    private void createFindBar(LinearLayout shell) {
        findBar = new LinearLayout(this);
        findBar.setGravity(Gravity.CENTER_VERTICAL);
        findBar.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO_EXCLUDE_DESCENDANTS);
        findBar.setVisibility(View.GONE);
        findTerm = new EditText(this);
        findTerm.setSingleLine(true);
        findTerm.setSaveEnabled(false);
        findTerm.setTextSize(16);
        findTerm.setHint("Trova nella pagina");
        findTerm.setContentDescription("Testo da trovare nella pagina");
        findTerm.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
        findTerm.setImeOptions(android.view.inputmethod.EditorInfo.IME_ACTION_SEARCH
            | android.view.inputmethod.EditorInfo.IME_FLAG_NO_PERSONALIZED_LEARNING);
        findTerm.setFilters(new android.text.InputFilter[] { new android.text.InputFilter.LengthFilter(160) });
        findBar.addView(findTerm, new LinearLayout.LayoutParams(0, dp(48), 1));
        toolbarButton(findBar, "↑", "Risultato precedente", () -> stepFind(false));
        toolbarButton(findBar, "↓", "Risultato successivo", () -> stepFind(true));
        toolbarButton(findBar, "×", "Chiudi ricerca nella pagina", this::closeFindBar);
        findTerm.addTextChangedListener(new android.text.TextWatcher() {
            @Override public void beforeTextChanged(CharSequence s, int start, int count, int after) {}
            @Override public void onTextChanged(CharSequence s, int start, int before, int count) {
                if (!canFind()) return;
                if (s.length() == 0) findTab.web.clearMatches();
                else findTab.web.findAllAsync(s.toString());
            }
            @Override public void afterTextChanged(android.text.Editable s) {}
        });
        findTerm.setOnEditorActionListener((view, action, event) -> {
            if (action != android.view.inputmethod.EditorInfo.IME_ACTION_SEARCH) return false;
            ((android.view.inputmethod.InputMethodManager) getSystemService(INPUT_METHOD_SERVICE))
                .hideSoftInputFromWindow(findTerm.getWindowToken(), 0);
            return true;
        });
        shell.addView(findBar);
    }

    private boolean canFind() {
        return findTab != null && isActive(findTab) && findPage.equals(overlayPage(findTab));
    }

    private void showFindBar(Tab tab) {
        URI page = overlayPage(tab);
        if (!isActive(tab) || page == null) return;
        closeFindBar();
        findPage = page;
        findTab = tab;
        findBar.setVisibility(View.VISIBLE);
        findTerm.requestFocus();
        ((android.view.inputmethod.InputMethodManager) getSystemService(INPUT_METHOD_SERVICE))
            .showSoftInput(findTerm, android.view.inputmethod.InputMethodManager.SHOW_IMPLICIT);
    }

    private void stepFind(boolean forward) {
        if (canFind() && findTerm.length() > 0) findTab.web.findNext(forward);
    }

    private void closeFindBar() {
        if (findTab == null) return;
        findTab.web.clearMatches();
        findTab = null;
        findPage = null;
        if (findTerm.hasFocus()) {
            ((android.view.inputmethod.InputMethodManager) getSystemService(INPUT_METHOD_SERVICE))
                .hideSoftInputFromWindow(findTerm.getWindowToken(), 0);
            findTerm.clearFocus();
        }
        findTerm.setText("");
        findBar.setVisibility(View.GONE);
    }

    private ClassicPullRefresh.Proof pullRefreshProof(Tab tab) {
        String page = currentFavoriteTarget(tab);
        if (page == null || tab.picking || findTab == tab || !hasWindowFocus()) return null;
        return new ClassicPullRefresh.Proof(page, tab.readerNavigation, selectionEpoch);
    }

    private String currentFavoriteTarget(Tab tab) {
        if (tab == null || !resumed || !isActive(tab) || tab.progress < 100
                || tab.guard.pending() != null || tab.visiblePage == null
                || !tab.visiblePage.equals(tab.favoriteFinishedPage) || !tab.visiblePage.equals(tab.web.getUrl()))
            return null;
        URI page = overlayPage(tab);
        if (page == null) return null;
        String url = page.toASCIIString();
        return SavedHomeShortcut.page(url) != null ? url : null;
    }

    /** The overflow fallback suggests a site only, never a document or reading proof. */
    private String manualFavoriteSite(Tab tab) {
        if (tab == null || !resumed || !isActive(tab) || isHome(tab) || tab.forcedHome
                || tab.guard.closed() || tab.guard.pending() != null || authSuspendsReader(tab)
                || tab.clearOnPublicCommit || tab.mainFrameFailed) return null;
        String url = tab.web.getUrl();
        if (url == null || !url.equals(tab.address) || !url.contentEquals(address.getText())
                || ScreenshotProtection.sensitiveAddress(url) || !tab.guard.allows(BrowserGuard.https(url))) return null;
        return SavedHomeShortcut.siteForExplicitSave(url);
    }

    private String settledFavoriteSite(Tab tab) {
        String origin = manualFavoriteSite(tab);
        if (origin == null || tab == null) return null;
        if (visibleCommit(tab)) return origin; // Site-only, never exact page/reading proof.
        if (tab.progress < 100 || tab.nativeLoadingUrl != null) return null;
        return SavedHomeShortcut.settledSite(origin, tab.favoriteFinishedPage, tab.visiblePage);
    }

    private boolean screenshotMandatory() {
        Tab tab = tabs.active();
        return tab != null && (authSuspendsReader(tab) || tab.clearOnPublicCommit
                || ScreenshotProtection.sensitiveAddress(tab.address)
                || ScreenshotProtection.sensitiveAddress(tab.visiblePage));
    }
    private void updateScreenshotProtection() {
        ScreenshotProtection.apply(getWindow(), screenshotMandatory());
    }
    private void showBrowserMenu(View anchor) {
        Tab tab = tabs.active();
        long request = ++favoriteMenuEpoch;
        String target = currentFavoriteTarget(tab);
        if (target == null) { renderBrowserMenu(anchor, null, null); return; }
        long navigation = tab.readerNavigation, selection = selectionEpoch;
        SavedLinksActivity.favoriteState(this, target, null, saved -> {
            if (!resumed || request != favoriteMenuEpoch || !isActive(tab) || selection != selectionEpoch
                    || !anchor.isAttachedToWindow() || isFinishing() || isDestroyed()) return;
            if (navigation != tab.readerNavigation || !target.equals(currentFavoriteTarget(tab)))
                renderBrowserMenu(anchor, null, null);
            else renderBrowserMenu(anchor, target, saved);
        });
    }

    private void renderBrowserMenu(View anchor, String favorite, SavedLinksActivity.FavoritePageState savedFavorite) {
        Tab tab = tabs.active();
        boolean pageOpen = activeReaderPage(tab) != null;
        PopupMenu popup = new PopupMenu(this, anchor);
        Menu menu = popup.getMenu();
        if (favorite != null && savedFavorite != null && tab != null) {
            long navigation = tab.readerNavigation, selection = selectionEpoch;
            java.util.function.BooleanSupplier stillSelected = () -> navigation == tab.readerNavigation
                    && selection == selectionEpoch && favorite.equals(currentFavoriteTarget(tab));
            menuAction(menu, savedFavorite.saved()
                    ? chromeText("★ Pagina nei preferiti · Modifica", "★ Page dans les favoris · Modifier",
                            "★ Page bookmarked · Edit", "★ Página en favoritos · Editar")
                    : chromeText("☆ Aggiungi pagina ai preferiti", "☆ Ajouter la page aux favoris",
                            "☆ Bookmark this page", "☆ Añadir página a favoritos"), true, () -> {
                        if (!stillSelected.getAsBoolean()) return;
                        if (savedFavorite.saved()) SavedLinksActivity.editFavorite(this, savedFavorite.savedUrl(), stillSelected);
                        else saveCurrentPage();
                    });
        } else {
            String origin = manualFavoriteSite(tab);
            if (origin != null) {
                String offeredUrl = tab.web.getUrl();
                long navigation = tab.readerNavigation, selection = selectionEpoch;
                java.util.function.BooleanSupplier stillSelected = () ->
                        isActive(tab) && navigation == tab.readerNavigation && selection == selectionEpoch
                        && offeredUrl.equals(tab.web.getUrl()) && origin.equals(manualFavoriteSite(tab));
                menuAction(menu, chromeText("Aggiungi ai preferiti", "Ajouter aux favoris",
                        "Add to favorites", "Añadir a favoritos"), true, () ->
                        SavedLinksActivity.confirmPublicOriginFavorite(this, origin, stillSelected,
                                this::reloadFavoriteToolbar));
            }
        }
        if (tab != null && tab.reading != null && currentFavoriteTarget(tab) != null) {
            var reading = tab.reading;
            menuAction(menu, "Salva questo punto", true, () -> {
                String current = currentFavoriteTarget(tab);
                boolean saved = current != null && tab.reading == reading
                        && reading.save(new FavoriteResume(this), current);
                setStatus(tab, saved ? "Punto salvato" : "Questa pagina non è idonea per una ripresa sicura");
            });
        }
        Menu tabMenu = menu.addSubMenu("Schede");
        menuAction(tabMenu, "Nuova scheda", tabs.canAdd(), () -> addTab());
        menuAction(tabMenu, "Chiudi scheda", tab != null, this::closeActiveTab);
        menuAction(tabMenu, "Ripristino schede normali", true, this::showTabRestore);
        if (tab != null && (tab.redirectFlow != null || tab.redirectOffer != null))
            menuAction(tabMenu, "Annulla reindirizzamento", true, () -> cancelRedirectTab(tab));

        Menu pageMenu = menu.addSubMenu("Pagina e zoom");
        menuAction(pageMenu, "Aumenta zoom", pageOpen, () -> tab.web.zoomIn());
        menuAction(pageMenu, "Riduci zoom", pageOpen, () -> tab.web.zoomOut());
        menuAction(pageMenu, "Apri in Tor Browser (app esterna)", torTarget(tab) != null, () -> confirmTorHandoff(tab));
        menuAction(pageMenu, "Copia link senza tracciamento", cleanCopyTarget(tab) != null,
            () -> copyCleanLink(tab));

        menuAction(pageMenu, "Password e compilazione automatica", true, this::showPasswordAutofill);
        boolean addressAtBottom = visits.getBoolean(ADDRESS_BAR_AT_BOTTOM, false);
        menuAction(pageMenu, addressAtBottom ? "Barra indirizzi in alto" : "Barra indirizzi in basso",
            true, () -> changeAddressBarPosition(!addressAtBottom));

        menuAction(pageMenu, "Trova nella pagina", overlayPage(tab) != null, () -> showFindBar(tab));

        Menu library = menu.addSubMenu("Preferiti e cronologia");
        menuAction(library, "Salva pagina", pageOpen && !tab.privateEntry, this::saveCurrentPage);
        menuAction(library, "Salva link copiato", tab != null, () ->
            SavedLinksActivity.saveCopied(this, feedback -> setStatus(tab, feedback)));
        menuAction(menu, "Preferiti", tab != null, this::openBookmarks);
        menuAction(menu, "Cronologia", tab != null, this::showHistory);
        Menu protectionMenu = menu.addSubMenu("Protezione pagina");
        addProtectionItems(protectionMenu, tab);
        menuAction(protectionMenu, ScreenshotProtection.label(this), !screenshotMandatory(),
                () -> ScreenshotProtection.toggle(this, this::screenshotMandatory, this::updateScreenshotProtection));
        // Debug-only bridge: no extras, navigation data, or authentication carried into Gecko.
        if (getPackageName().endsWith(".bravelab")
                && (getApplicationInfo().flags & android.content.pm.ApplicationInfo.FLAG_DEBUGGABLE) != 0) {
            Intent internalGecko = new Intent().setClassName(getPackageName(), "dev.aivexus.geckoprobe.Probe");
            Intent everydayGecko = new Intent().setClassName(getPackageName(), "dev.aivexus.geckoprobe.EverydayBrowser");
            if (everydayGecko.resolveActivity(getPackageManager()) != null)
                menuAction(menu, "Navigazione e ricerca Gecko · QA", true, () -> startActivity(everydayGecko));
            if (internalGecko.resolveActivity(getPackageManager()) != null)
                menuAction(menu, "Gecko HTTPS · QA interno", true, () -> startActivity(internalGecko));
        }
        Menu tor = menu.addSubMenu("Tor");
        menuAction(tor, "Lettore Tor integrato (solo testo)", new java.io.File(getApplicationInfo().nativeLibraryDir, "libtor.so").isFile(), () ->
            startActivity(new Intent(this, TorReaderActivity.class)));
        menuAction(tor, "Avvia Tor Browser (app esterna)", true, this::startTorWithoutAddress);
        menuAction(tor, "Nuovo indirizzo in Tor Browser (app esterna)", true, this::promptPrivateTorAddress);
        menuAction(menu, BrowserStart.settingsLabel(this), true, () -> BrowserStart.settings(this));
        popup.show();
    }

    private boolean isAutofillPageEligible(Tab tab) {
        if (!autofillEnabled || !resumed || !isActive(tab) || tab.mainFrameFailed
                || tab.guard.pending() != null || tab.accessOffer != null || tab.redirectOffer != null
                || tab.visiblePage == null)
            return false;
        String displayed = tab.web.getUrl();
        return tab.visiblePage.equals(displayed) && tab.guard.allows(BrowserGuard.https(displayed));
    }

    private void showPasswordAutofill() {
        var manager = getSystemService(android.view.autofill.AutofillManager.class);
        boolean available = manager != null && manager.isEnabled();
        String serviceStatus = available
            ? "Android ha un servizio di compilazione attivo."
            : "Non risulta un servizio attivo. Nelle Impostazioni di Android cerca «Compilazione automatica»"
                + " e scegli un gestore compatibile, ad esempio Google se disponibile.";
        new CaptureDialogBuilder(this)
            .setTitle("Password e compilazione automatica")
            .setMessage((autofillEnabled ? "Attiva" : "Disattivata") + " in ADS Kill.\n\n"
                + serviceStatus + "\n\nIl gestore scelto da Android decide se proporre il salvataggio"
                + " o il riempimento nei moduli compatibili. ADS Kill non salva password"
                + " e non importa quelle di un altro browser.")
            .setNegativeButton("Chiudi", null)
            .setPositiveButton(autofillEnabled ? "Disattiva" : "Attiva", (dialog, button) -> {
                autofillEnabled = !autofillEnabled;
                visits.edit().putBoolean(AUTOFILL_ENABLED, autofillEnabled).apply();
                for (Tab tab : tabs.snapshot()) tab.web.updateAutofillImportance();
            }).show();
    }

    private String cleanCopyTarget(Tab tab) {
        if (!isActive(tab) || !resumed || tab.privateEntry || tab.mainFrameFailed || tab.guard.pending() != null
                || tab.visiblePage == null || !tab.visiblePage.equals(tab.web.getUrl())
                || !tab.visiblePage.equals(address.getText().toString())) return null;
        return CleanCopyLink.forVisiblePage(tab.visiblePage, tab.guard.origin());
    }

    private void copyCleanLink(Tab tab) {
        // Recheck because the menu can outlive the page/tab it was opened on.
        String clean = cleanCopyTarget(tab);
        if (clean == null) return;
        android.content.ClipboardManager clipboard = getSystemService(android.content.ClipboardManager.class);
        if (clipboard == null) return;
        var clip = android.content.ClipData.newPlainText("Link ADS Kill", clean);
        var extras = new android.os.PersistableBundle();
        extras.putBoolean(android.content.ClipDescription.EXTRA_IS_SENSITIVE, true);
        clip.getDescription().setExtras(extras);
        clipboard.setPrimaryClip(clip);
        if (android.os.Build.VERSION.SDK_INT < 33) setStatus(tab, "Link copiato");
    }

    private String torTarget(Tab tab) {
        if (!isActive(tab) || !resumed || tab.privateEntry || tab.mainFrameFailed || tab.guard.pending() != null
                || tab.visiblePage == null || !tab.visiblePage.equals(tab.web.getUrl())
                || !tab.visiblePage.equals(address.getText().toString())) return null;
        return TorHandoff.target(tab.visiblePage, tab.guard.origin());
    }

    private void confirmTorHandoff(Tab tab) {
        String target = torTarget(tab);
        if (target == null) return;
        long navigation = tab.readerNavigation;
        long selection = selectionEpoch;
        new CaptureDialogBuilder(this, true)
            .setTitle("Apri in Tor Browser (app esterna)")
            .setMessage("Apri questo indirizzo nell’app Tor Browser separata? La visita già fatta in ADS Kill non passa da Tor."
                + "\n\n" + target + "\n\nI parametri e il frammento dell’indirizzo non saranno inviati.")
            .setNegativeButton("Annulla", null)
            .setPositiveButton("Apri in Tor Browser (app esterna)", (dialog, button) -> {
                if (navigation != tab.readerNavigation || selection != selectionEpoch
                        || !target.equals(torTarget(tab))) return;
                launchTorBrowser(target);
            })
            .show();
    }

    private void promptPrivateTorAddress() {
        if (!resumed) return;
        EditText url = new EditText(this);
        url.setHint("https://esempio.org");
        url.setContentDescription("Indirizzo HTTPS per Tor Browser");
        url.setSingleLine(true);
        url.setInputType(android.text.InputType.TYPE_CLASS_TEXT
            | android.text.InputType.TYPE_TEXT_VARIATION_URI
            | android.text.InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
        url.setSaveEnabled(false);
        url.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO);
        url.setFilters(new android.text.InputFilter[] { new android.text.InputFilter.LengthFilter(2048) });
        AlertDialog entry = new CaptureDialogBuilder(this, true)
            .setTitle("Nuovo indirizzo in Tor Browser (app esterna)")
            .setMessage("Inserisci un indirizzo HTTPS. ADS Kill non lo caricherà né lo aggiungerà alla cronologia.")
            .setView(url)
            .setNegativeButton("Annulla", null)
            .setPositiveButton("Continua", null)
            .create();
        entry.setOnShowListener(ignored -> entry.getButton(AlertDialog.BUTTON_POSITIVE)
            .setOnClickListener(button -> {
                if (!resumed) return;
                String target = TorHandoff.newAddress(url.getText().toString());
                if (target == null) {
                    url.setError("Inserisci un indirizzo HTTPS completo, non una ricerca.");
                    return;
                }
                url.setText("");
                entry.dismiss();
                new CaptureDialogBuilder(this, true)
                    .setTitle("Apri in Tor Browser (app esterna)")
                    .setMessage("Questo indirizzo sarà aperto soltanto nell’app Tor Browser separata."
                        + "\n\n" + target + "\n\nI parametri e il frammento non saranno inviati.")
                    .setNegativeButton("Annulla", null)
                    .setPositiveButton("Apri in Tor Browser (app esterna)", (dialog, choice) -> {
                        if (resumed) launchTorBrowser(target);
                    }).show();
            }));
        entry.show();
    }

    private void startTorWithoutAddress() {
        if (!resumed) return;
        try {
            Intent launch = getPackageManager().getLaunchIntentForPackage(TorHandoff.PACKAGE);
            android.content.ComponentName component = launch == null ? null : launch.getComponent();
            if (component == null || !TorHandoff.PACKAGE.equals(component.getPackageName())) {
                showTorUnavailable();
                return;
            }
            // Construct a fresh launcher intent. No tab URL, referrer, profile or extra is sent.
            startActivity(Intent.makeMainActivity(component));
        } catch (android.content.ActivityNotFoundException | SecurityException unavailable) {
            showTorUnavailable();
        }
    }

    private void launchTorBrowser(String target) {
        Intent handoff = new Intent(Intent.ACTION_VIEW, android.net.Uri.parse(target))
            .addCategory(Intent.CATEGORY_BROWSABLE).setPackage(TorHandoff.PACKAGE);
        try {
            startActivity(handoff);
        } catch (android.content.ActivityNotFoundException | SecurityException unavailable) {
            showTorUnavailable();
        }
    }

    private void showTorUnavailable() {
        new CaptureDialogBuilder(this)
            .setTitle("Tor Browser non disponibile")
            .setMessage("Installa o abilita la versione stabile ufficiale di Tor Browser per Android"
                + " (torproject.org). Non verrà aperto nessun altro browser.")
            .setPositiveButton("OK", null)
            .show();
    }

    private void showProtectionMenu(View anchor) {
        PopupMenu popup = new PopupMenu(this, anchor);
        addProtectionItems(popup.getMenu(), tabs.active());
        popup.show();
    }

    private void addProtectionItems(Menu menu, Tab tab) {
        boolean pageOpen = overlayPage(tab) != null;
        menuAction(menu, "Protezione anti-tracciamento", activeReaderPage(tab) != null, () -> showTrackerShield(tab));
        menuAction(menu, tab != null && tab.picking ? "Annulla selezione" : "Nascondi un riquadro",
                pageOpen && readerScript != null, () -> {
            tab.picking = !tab.picking;
            setStatus(tab, tab.picking ? "Tocca il riquadro da nascondere: sarà ricordato solo se riconoscibile"
                : "Selezione annullata");
        });
        menuAction(menu, "Regole ricordate", pageOpen && readerScript != null, this::showRememberedRules);
        menuAction(menu, autoHide ? "Disattiva filtro ManhuaPlus" : "Attiva filtro ManhuaPlus",
                readerScript != null && (tab == null || !authSuspendsReader(tab)), () -> {
            autoHide = !autoHide;
            visits.edit().putBoolean(AUTO_HIDE, autoHide).apply();
            for (Tab live : tabs.snapshot()) syncReader(live);
        });
    }

    private java.util.Set<String> trackerExceptions() {
        return new java.util.HashSet<>(visits.getStringSet(TRACKER_EXCEPTIONS, java.util.Collections.emptySet()));
    }

    private boolean authorizeTab(Tab tab, URI target) {
        if (!tab.guard.authorize(target)) return false;
        String origin = tab.guard.origin();
        boolean enabled = !trackerExceptions().contains(origin);
        var previous = tab.trackerShield;
        if (!origin.equals(previous.origin) || enabled != previous.enabled)
            tab.trackerShield = new BrowserTrackerShield(origin, enabled);
        return true;
    }

    private void showTrackerShield(Tab tab) {
        if (!isActive(tab) || activeReaderPage(tab) == null) return;
        var current = tab.trackerShield;
        if (current.origin == null) return;
        new CaptureDialogBuilder(this).setTitle("Protezione anti-tracciamento")
            .setMessage((current.enabled ? "Filtro tracker: attivo" : "Filtro tracker: in pausa per questo sito")
                + "\nSito: " + current.origin
                + "\nRichieste di tracciamento bloccate in questa scheda: " + current.count()
                + "\nI cookie di terze parti restano bloccati. Il filtro DNS e le altre protezioni non cambiano.")
            .setNegativeButton("Chiudi", null)
            .setPositiveButton(current.enabled ? "Metti in pausa per questo sito" : "Riattiva per questo sito",
                (dialog, which) -> setTrackerShieldForOrigin(tab, current))
            .show();
    }

    private void setTrackerShieldForOrigin(Tab tab, BrowserTrackerShield previous) {
        if (!isActive(tab) || tab.trackerShield != previous
                || !previous.origin.equals(tab.guard.origin())) return;
        var exceptions = trackerExceptions();
        if (previous.enabled && exceptions.size() >= MAX_TRACKER_EXCEPTIONS) {
            setStatus(tab, "Limite di eccezioni raggiunto. Riattiva il filtro su un altro sito.");
            return;
        }
        if (previous.enabled) exceptions.add(previous.origin);
        else exceptions.remove(previous.origin);
        visits.edit().putStringSet(TRACKER_EXCEPTIONS, exceptions).apply();
        // Refresh any other open tab on this exact origin; nothing is sent out.
        for (Tab live : tabs.snapshot()) {
            if (previous.origin.equals(live.guard.origin()))
                live.trackerShield = new BrowserTrackerShield(previous.origin, !previous.enabled);
        }
        setStatus(tab, previous.enabled ? "Filtro tracker in pausa per questo sito"
            : "Filtro tracker attivo per le prossime richieste");
    }

    private void menuAction(Menu menu, String title, boolean enabled, Runnable action) {
        Tab tab = tabs.active();
        menu.add(Menu.NONE, Menu.FIRST + menu.size(), Menu.NONE, title).setEnabled(enabled).setOnMenuItemClickListener(item -> {
            if (isActive(tab) && item.isEnabled()) action.run();
            return true;
        });
    }

    private void submitAddress() {
        Tab tab = tabs.active();
        if (tab == null) return;
        String input = address.getText().toString();
        if (input.trim().isEmpty()) return;
        URI target = BrowserAddress.resolve(input);
        if (target == null) {
            rememberAccessSource(tab, null);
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
        if (tab == null || isHome(tab) || tab.guard.closed() || tab.privateEntry || tab.clearOnPublicCommit) return null;
        android.webkit.WebBackForwardList history = tab.web.copyBackForwardList();
        int index = history.getCurrentIndex() + offset;
        return index >= 0 && index < history.getSize()
            ? BrowserGuard.https(history.getItemAtIndex(index).getUrl()) : null;
    }

    private void visitHistory(int offset) {
        Tab tab = tabs.active();
        URI target = historyTarget(tab, offset);
        if (target == null) return;
        stopLoading(tab);
        tab.reading = null;
        tab.visiblePage = null;
        tab.readerNavigation++;
        tab.picking = false;
        if (!authorizeTab(tab, target)) return;
        rememberAccessSource(tab, target);
        renderApproval(tab);
        tab.address = target.toASCIIString();
        address.setText(tab.address);
        setStatus(tab, "Browser protetto · " + tab.guard.origin());
        tab.web.goBackOrForward(offset);
    }

    private void openHomeFavorite(String link) {
        Tab tab = tabs.active();
        if (!resumed || !isHome(tab)) return;
        long selection = selectionEpoch;
        SavedLinksActivity.resolveShortcut(this, link, favorite -> {
            if (resumed && isActive(tab) && isHome(tab) && selection == selectionEpoch)
                openFavorite(tab, favorite);
        });
    }

    private void openSavedLink(Tab tab, Intent data) {
        if (tab != null && data != null) openFavorite(tab, SavedLinksActivity.FavoriteOpen.from(data));
    }

    private void openFavorite(Tab tab, SavedLinksActivity.FavoriteOpen favorite) {
        URI target = BrowserGuard.https(favorite.destination());
        if (!isActive(tab) || target == null) return;
        var reading = favorite.reading(this);
        if (favorite.id() > 0 && (reading == null || !favorite.destination().equals(SavedHomeShortcut.page(favorite.destination())))) {
            setStatus(tab, "Ripresa modificata: riapri il preferito.");
            return;
        }
        open(tab, target, reading);
    }

    private void observeReadingRequest(Tab tab, WebView view, WebResourceRequest request, URI target) {
        var flow = tab.reading;
        if (flow == null) return;
        String next = request.getUrl().toString();
        boolean ordinaryGet = isActive(tab) && !authSuspendsReader(tab) && tab.guard.allows(target)
                && "GET".equals(request.getMethod()) && !request.isRedirect();
        if (ordinaryGet && flow.initialRequest(next, true)) return;
        String previous = tab.visiblePage;
        if (ordinaryGet && resumed && !tab.mainFrameFailed && previous != null
                && previous.equals(view.getUrl()) && flow.current(previous)
                && flow.nextRequest(previous, next, request.hasGesture())) return;
        tab.reading = null;
    }

    private void commitReading(Tab tab, WebView view, String url) {
        var flow = tab.reading;
        if (flow == null) return;
        if (authSuspendsReader(tab) || tab.mainFrameFailed || tab.guard.pending() != null) {
            tab.reading = null; return;
        }
        // Both normal callbacks must agree, regardless of their ordering. Never
        // persist a point while this tab is inactive or its Activity is paused.
        if (!resumed || !isActive(tab) || !url.equals(tab.favoriteFinishedPage)
                || !url.equals(tab.visiblePage) || !url.equals(view.getUrl())) return;
        // Any pending generic navigation was accepted only by ordinaryGet in observeReadingRequest.
        if (!flow.commit(new FavoriteResume(this), url,true)) tab.reading = null;
    }

    private URI activeReaderPage(Tab tab) {
        if (tab == null || isHome(tab) || tab.guard.closed()) return null;
        URI page = BrowserGuard.https(tab.web.getUrl());
        return tab.guard.allows(page) ? page : null;
    }

    private static boolean authSuspendsReader(Tab tab) {
        return tab.authReaderSuspended || tab.privateEntry || tab.redirectOffer != null || tab.accessOffer != null;
    }

    private URI overlayPage(Tab tab) {
        // Re-enable only on an ordinary committed page, never on a canceled or awaiting auth hop.
        if (tab == null || authSuspendsReader(tab) || tab.mainFrameFailed || tab.visiblePage == null) return null;
        return activeReaderPage(tab);
    }

    private void runOverlayJs(Tab tab, URI page, String js, android.webkit.ValueCallback<String> reply) {
        if (page == null || !page.equals(overlayPage(tab))) return;
        // The asynchronous evaluator must also reject execution in a subsequent document.
        String expected = JSONObject.quote(page.toASCIIString());
        tab.web.evaluateJavascript("(function(){if(location.href!==new URL(" + expected
            + ").href)return null;\n" + js + "\n})()", reply);
    }

    private String rememberedScript(URI page, JSONArray acceptedRule) {
        return "window.__adsKillReader?.setRemembered("
            + JSONObject.quote(ReaderOverlayRules.pageOrigin(page)) + ","
            + JSONObject.quote(ReaderOverlayRules.pagePath(page)) + ","
            + overlayRules.read(page).toString() + "," + (acceptedRule == null ? "null" : acceptedRule.toString()) + ");";
    }

    private void applyReader(Tab tab, WebView view, String url) {
        if (readerScript == null || tab.mainFrameFailed || url == null || !url.equals(view.getUrl())) return;
        URI page = BrowserGuard.https(url);
        if (page == null || !page.equals(overlayPage(tab))) return;
        runOverlayJs(tab, page, readerScript + "\nwindow.__adsKillReader?.setAuto("
            + autoHide + ");" + rememberedScript(page, null), null);
    }

    private void syncReader(Tab tab) {
        URI page = overlayPage(tab);
        if (readerScript == null || page == null) return;
        runOverlayJs(tab, page, "window.__adsKillReader?.setAuto(" + autoHide
            + ");" + rememberedScript(page, null), null);
    }

    private void hidePickedOverlay(Tab tab, float x, float y) {
        URI page = overlayPage(tab);
        if (page == null) return;
        String url = tab.web.getUrl();
        long navigation = tab.readerNavigation;
        long reset = overlayReset;
        long selection = selectionEpoch;
        String pick = "window.__adsKillReader?.pick(" + x + "," + y + ","
            + Math.max(1, tab.web.getWidth()) + ")";
        runOverlayJs(tab, page, "return " + pick + ";", raw -> {
            if (!isActive(tab) || selection != selectionEpoch || navigation != tab.readerNavigation
                    || reset != overlayReset || !url.equals(tab.web.getUrl())
                    || !page.equals(overlayPage(tab))) return;
            try {
                if (raw != null && raw.length() <= 1500 && raw.startsWith("{")) {
                    JSONObject result = new JSONObject(raw);
                    if (!ReaderOverlayRules.pageOrigin(page).equals(result.optString("origin")) ||
                            !ReaderOverlayRules.pagePath(page).equals(result.optString("path"))) return;
                    JSONArray rule = result.optJSONArray("rule");
                    boolean saved = overlayRules.remember(page, rule);
                    if (saved) runOverlayJs(tab, page, rememberedScript(page, rule), null);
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
        URI page = overlayPage(tab);
        if (page == null) {
            setStatus(tab, "Apri prima il sito da gestire");
            return;
        }
        String site = ReaderOverlayRules.pageOrigin(page);
        new CaptureDialogBuilder(this)
            .setTitle("Regole ricordate")
            .setMessage("Elimina i riquadri ricordati manualmente per " + site
                + "? Il filtro automatico di ManhuaPlus non cambia.")
            .setNegativeButton("Annulla", null)
            .setPositiveButton("Elimina per questo sito", (dialog, button) -> {
                if (!isActive(tab) || !page.equals(overlayPage(tab))) return;
                overlayReset++;
                overlayRules.resetSite(page);
                for (Tab live : tabs.snapshot()) {
                    URI current = overlayPage(live);
                    if (current != null && site.equals(ReaderOverlayRules.pageOrigin(current)))
                        runOverlayJs(live, current, rememberedScript(current, null), null);
                }
                setStatus(tab, "Regole ricordate eliminate per " + site);
            })
            .show();
    }

    private void rememberAccessSource(Tab tab, URI source) {
        tab.accessOffer = null;
        tab.redirectOffer = null;
        String publicSource = RedirectConsent.publicUrl(source);
        tab.accessSource = publicSource == null ? null : BrowserGuard.https(publicSource);
    }

    private boolean redirectSourceMatchesAddress(Tab tab) {
        URI displayed = BrowserGuard.https(tab.address);
        if (!tab.guard.allows(displayed) || !tab.guard.allows(tab.accessSource)) return false;
        return tab.privateEntry || java.util.Objects.equals(RedirectConsent.publicUrl(displayed),
            RedirectConsent.publicUrl(tab.accessSource));
    }

    private boolean canConfirmRedirect(Tab tab, RedirectConsent.Offer offer, String shownAddress,
            long selection) {
        long now = android.os.SystemClock.elapsedRealtime();
        return isActive(tab) && resumed && selection == selectionEpoch && tab.redirectOffer == offer
            && offer.valid(now, tab.readerNavigation)
            && shownAddress.equals(address.getText().toString()) && shownAddress.equals(tab.address)
            && tab.guard.pending() == null && redirectSourceMatchesAddress(tab)
            && (tab.redirectFlow == null || tab.redirectFlow.canContinue(now));
    }

    private void confirmRedirect(Tab tab) {
        RedirectConsent.Offer offer = tab.redirectOffer;
        String shownAddress = address.getText().toString();
        long selection = selectionEpoch;
        if (offer == null || !canConfirmRedirect(tab, offer, shownAddress, selection)) {
            tab.redirectOffer = null;
            renderApproval(tab);
            return;
        }
        URI original = tab.redirectFlow == null ? tab.accessSource : tab.redirectFlow.original;
        var confirm = new CaptureDialogBuilder(this, true)
            .setTitle("Continua in ADS Kill")
            .setMessage("La pagina ha richiesto il passaggio a:\nhttps://" + BrowserGuard.origin(offer.target)
                + "\n\nControlla il sito prima di inserire credenziali. Il permesso vale solo per questa"
                + " scheda e permette il ritorno alla pagina iniziale: " + RedirectConsent.publicUrl(original)
                + ". Gli altri passaggi restano bloccati finché non li approvi.")
            .setNegativeButton("Annulla", (dialog, button) -> {
                if (isActive(tab) && tab.redirectOffer == offer) cancelRedirectTab(tab);
            })
            .setPositiveButton("Consenti e continua", (dialog, button) -> {
                if (!canConfirmRedirect(tab, offer, shownAddress, selection)) return;
                long now = android.os.SystemClock.elapsedRealtime();
                if (tab.redirectFlow == null)
                    tab.redirectFlow = new RedirectConsent.Flow(tab.accessSource, now, 1);
                else tab.redirectFlow = tab.redirectFlow.next();
                tab.privateEntry = true;
                tab.returningFromRedirect = false;
                tab.clearOnPublicCommit = true;
                tab.visiblePage = null;
                tab.readerNavigation++;
                tab.picking = false;
                stopLoading(tab);
                if (!authorizeTab(tab, offer.target)) return;
                rememberAccessSource(tab, offer.target);
                tab.address = "https://" + BrowserGuard.origin(offer.target);
                address.setText(tab.address);
                renderApproval(tab);
                setStatus(tab, "Browser protetto · " + tab.guard.origin());
                tab.web.loadUrl(offer.target.toASCIIString());
            });
        if (tab.accessOffer != null)
            confirm.setNeutralButton("Browser esterno", (dialog, button) -> {
                if (canConfirmRedirect(tab, offer, shownAddress, selection)) confirmAccessSignIn(tab);
            });
        confirm.show();
    }

    private void confirmAccessSignIn(Tab tab) {
        String url = tab.accessOffer;
        if (url == null || !isActive(tab) || !resumed || tab.guard.pending() != null
                || !url.equals(AccessSignIn.browserUrl(BrowserGuard.https(address.getText().toString())))) return;
        long selection = selectionEpoch;
        long navigation = tab.readerNavigation;
        new CaptureDialogBuilder(this, true)
            .setTitle("Accedi ad AIVEXUS")
            .setMessage("Apri questo indirizzo nel browser predefinito? Potrai usare il suo gestore"
                + " di password se il metodo di accesso lo consente. ADS Kill non riceve password"
                + " o sessioni da quel browser.\n\n" + url)
            .setNegativeButton("Annulla", null)
            .setPositiveButton("Apri nel browser", (dialog, button) -> {
                if (!isActive(tab) || !resumed || selection != selectionEpoch
                        || navigation != tab.readerNavigation || tab.guard.pending() != null
                        || !url.equals(tab.accessOffer)
                        || !url.equals(AccessSignIn.browserUrl(BrowserGuard.https(address.getText().toString()))))
                    return;
                try {
                    Intent intent = ExternalSignInBrowser.create(getPackageManager(), url, getPackageName());
                    if (intent != null) {
                        startActivity(intent);
                        return;
                    }
                } catch (android.content.ActivityNotFoundException | SecurityException unavailable) {
                    // Fail closed rather than sending the address to another app.
                }
                new CaptureDialogBuilder(this, true)
                    .setTitle("Browser predefinito non disponibile")
                    .setMessage("Scegli un altro browser predefinito in Android o apri manualmente"
                        + " l’indirizzo qui sotto nel tuo browser di fiducia. ADS Kill non ha"
                        + " inviato l’indirizzo a un’altra app.\n\n" + url)
                    .setPositiveButton("OK", null)
                    .show();
            })
            .show();
    }

    private void blockedNavigation(Tab tab, URI target, boolean directClick) {
        tab.guard.blocked(target, directClick && resumed && isActive(tab));
        renderApproval(tab);
        setStatus(tab, tab.redirectOffer != null ? "Reindirizzamento HTTPS in attesa di conferma"
            : tab.accessOffer != null ? "Accesso AIVEXUS disponibile nel browser esterno"
            : target == null ? "Navigazione non HTTPS bloccata"
            : "Passaggio bloccato verso " + BrowserGuard.origin(target));
    }

    private void cancelRedirectTab(Tab tab) {
        if (!isActive(tab)) return;
        tabs.replaceActive(this::createTab);
        disposeTab(tab);
        Tab replacement = tabs.active();
        replacement.status = "Reindirizzamento annullato";
        pages.addView(replacement.web, new FrameLayout.LayoutParams(-1, -1));
        refreshTabUi();
    }

    private void open(Tab tab, URI target) { open(tab, target, null); }

    private void open(Tab tab, URI target, FavoriteResume.ReadingSession reading) {
        if (!isActive(tab) || target == null) return;
        tab.reading = null;
        boolean fromHome = tab.forcedHome;
        tab.dormantSite = null;
        tab.redirectFlow = null;
        tab.privateEntry = false;
        tab.authReaderSuspended = false;
        tab.returningFromRedirect = false;
        tab.visiblePage = null;
        tab.readerNavigation++;
        tab.picking = false;
        stopLoading(tab);
        if (!authorizeTab(tab, target)) return;
        tab.favoriteFinishedPage = null;
        tab.reading = reading;
        tab.forcedHome = false;
        if (fromHome && resumed) tab.web.onResume();
        rememberAccessSource(tab, target);
        renderApproval(tab);
        tab.address = target.toASCIIString();
        address.setText(tab.address);
        if (favoriteTool != null) favoriteTool.endEditing();
        setStatus(tab, "Browser protetto · " + tab.guard.origin());
        // This is an accepted native load, not a tentative gesture. A WebView
        // main-frame onPageStarted callback may arrive only after response headers.
        tab.nativeLoadingUrl = tab.address;
        renderProgress(tab);
        tab.web.loadUrl(tab.address);
    }

    @SuppressWarnings("deprecation")
    @Override public void onBackPressed() {
        if (findTab != null) {
            closeFindBar();
            return;
        }
        Tab tab = tabs.active();
        // Keep the system back action within the already approved origin.
        if (isActive(tab) && (tab.redirectFlow != null || tab.redirectOffer != null)) {
            cancelRedirectTab(tab);
            return;
        }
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
        if (pendingFile != null) pendingFile.delete();
        pendingFile = null;
        savedLinkTab = null;
        Tab tab;
        while ((tab = tabs.removeActive()) != null) disposeTab(tab);
        super.onDestroy();
    }
}
