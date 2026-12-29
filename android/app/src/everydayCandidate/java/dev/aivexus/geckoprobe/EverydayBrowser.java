package dev.aivexus.geckoprobe;

import android.app.Activity;
import dev.aivexus.adskill.ScreenshotProtection;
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
    private Button back, forward, reload, newTabButton, tabsButton;
    private dev.aivexus.adskill.BrowserLoadingSpinner loadingSpinner;
    private TextView titleView;
    private long selectionEpoch;
    private final java.util.LinkedHashMap<GeckoSession, Tab> tabs = new java.util.LinkedHashMap<>();
    private static final int MAX_TABS = 4;
    private int serial;
    private final RecentlyClosedTab recentlyClosed = new RecentlyClosedTab();
    private final NexusGroup nexus = new NexusGroup();
    private NexusGroupDialog nexusInterface;
    private static final class Tab {
        dev.aivexus.adskill.FavoriteResume.ReadingSession reading;
        final int label;
        String address = "", title = "";
        String addressError;
        boolean back, forward;
        boolean localStart = true;
        String nativeLoadingUrl;
        boolean mozillaTracking;
        int zoomLevel = 100;
        String verifiedForCopy, favoriteLoading, favoriteLoaded;
        String siteReadyUrl; // Local, site-only readiness: never a full-document grant.
        boolean siteReadyFailed;
        PublicTrackerGrant.Commit proof;
        final AivexusAccessTab access = new AivexusAccessTab();
        final java.util.LinkedHashSet<String> recent = new java.util.LinkedHashSet<>();
        Tab(int label) { this.label = label; }
    }
    private EverydayRefreshView engine;
    private dev.aivexus.adskill.EverydayHomeView home;
    private EditText address;
    private LinearLayout browserRoot;
    private dev.aivexus.adskill.AddressClearControl addressClear;
    private dev.aivexus.adskill.FavoriteToolbarControl favoriteTool;
    private String current = "";
    private Button shield;
    private TextView status;
    private EverydayFindBar findBar;
    private PublicTrackerGrant policy;
    private PublicTrackerGrant.Commit browserCommit;
    private static final int PICK_SAVED = 420;
    private static final int NEXUS_SUMMARY = 421;
    private Runnable nexusSummaryReturn;
    private Button pageTools;
    private android.widget.ImageButton homeTool, siteTool;
    private boolean keepRecent;
    // The signed daily browser keeps its document/attachment proof without running the lab matcher.
    private boolean experimentalFilterBuild() { return getPackageName().endsWith(".dailyqa"); }
    private EverydayLocalHistory localHistory;
    private WebExtension extension;
    private final FavoriteMethodAccess favoriteMethod=new FavoriteMethodAccess();
    private dev.aivexus.adskill.FavoriteMethodLease methodLease;
    private dev.aivexus.adskill.FavoriteResume.ReadingSession methodFlow;
    private GeckoSession methodSession;
    private final EverydayCosmeticAction cosmetic = new EverydayCosmeticAction();
    private Button hidePanelTool;
    private boolean visible, ready, on;
    private android.window.OnBackInvokedCallback browserSystemBack;
    private long generation, favoriteMenuEpoch;
    private EverydayAttachment downloads;
    private WebExtension.Port downloadProofPort;
    private final android.os.Handler downloadUi = new android.os.Handler(android.os.Looper.getMainLooper());
    private final java.util.Map<String, Runnable> pendingDownloadProof = new java.util.HashMap<>();
    private static native int startEverydayMatcher();
    private static native int matchEveryday(String target, String source);
    private final java.util.concurrent.ThreadPoolExecutor worker = new java.util.concurrent.ThreadPoolExecutor(
        1, 1, 0, java.util.concurrent.TimeUnit.MILLISECONDS, new java.util.concurrent.ArrayBlockingQueue<>(4));


    @Override protected void onCreate(Bundle state) {
        dev.aivexus.adskill.BrowserStart.theme(this);
        super.onCreate(state);
        ScreenshotProtection.apply(getWindow(), false);
        localHistory = new EverydayLocalHistory(this);
        var root = new LinearLayout(this);
        browserRoot = root;
        root.setOrientation(LinearLayout.VERTICAL);
        status = new TextView(this);
        status.setAccessibilityLiveRegion(android.view.View.ACCESSIBILITY_LIVE_REGION_POLITE);
        status.setText(experimentalFilterBuild() ? "Anteprima interna · Filtro pixel disattivato" : "Browser ADS Kill");
        status.setVisibility(experimentalFilterBuild() ? android.view.View.VISIBLE : android.view.View.GONE);
        root.addView(status);
        titleView = new TextView(this);
        titleView.setVisibility(android.view.View.GONE);
        root.addView(titleView);
        getWindow().setSoftInputMode(android.view.WindowManager.LayoutParams.SOFT_INPUT_ADJUST_RESIZE);
        setContentView(root);
        dev.aivexus.adskill.BrowserStart.fit(this, root);
        runtime = EverydayRuntime.open(getApplicationContext());
        if (runtime == null) {
            status.setText("Motore Gecko non disponibile.");
            status.setVisibility(android.view.View.VISIBLE);
            return;
        }
        engine = new EverydayRefreshView(this, this::refreshFromPull);
        engine.setImportantForAutofill(android.view.View.IMPORTANT_FOR_AUTOFILL_YES);
        engine.setAutofillEnabled(dev.aivexus.adskill.BrowserStart.everydayAutofill(this));
        shield = new Button(this);
        shield.setText("Attiva filtro pixel per questo sito");
        shield.setEnabled(false);
        shield.setOnClickListener(v -> {
            if (on) {
                policy.revoke();
                policy.committed(browserCommit);
                on = false;
            } else if (ready && visible && browserCommit != null) {
                var site = new HttpsNavigation().parse(current);
                if (site == null) return;
                var expected = browserCommit;
                long selectedVersion = selectionEpoch;
                new dev.aivexus.adskill.CaptureDialogBuilder(this)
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
        if (!experimentalFilterBuild()) shield.setVisibility(android.view.View.GONE);
        root.addView(shield);
        var toolbar = new LinearLayout(this);
        toolbar.setImportantForAutofill(android.view.View.IMPORTANT_FOR_AUTOFILL_NO_EXCLUDE_DESCENDANTS);
        homeTool = dev.aivexus.adskill.BrowserAddressToolbar.icon(this, toolbar,
                dev.aivexus.adskill.R.drawable.browser_home,
                menuText("Home", "Accueil", "Home", "Inicio"), this::showLocalStart);
        address = dev.aivexus.adskill.BrowserAddressToolbar.attach(this, toolbar, this::submit);
        var field = (LinearLayout) address.getParent();
        siteTool = dev.aivexus.adskill.BrowserAddressToolbar.icon(this, field,
                dev.aivexus.adskill.R.drawable.browser_site_information,
                menuText("Informazioni sul sito", "Informations sur le site", "Site information", "Información del sitio"),
                this::showSiteInformation);
        field.removeView(siteTool);
        field.addView(siteTool, 0, siteTool.getLayoutParams());
        addressClear = dev.aivexus.adskill.AddressClearControl.attach(toolbar, address, () -> {
            var tab = tabs.get(session);
            return tab != null && !tab.access.active() && (favoriteTool == null || !favoriteTool.visible());
        });
        favoriteTool = new dev.aivexus.adskill.FavoriteToolbarControl(this, field, address,
                this::currentFavoriteTarget, this::currentSavableOrigin, this::settledFavoriteSite,
                () -> selectionEpoch + ":" + generation, this::refreshAddressClear);
        pageTools = dev.aivexus.adskill.BrowserAddressToolbar.menu(this, toolbar,
                menuText("Menu del browser", "Menu du navigateur", "Browser menu", "Menú del navegador"),
                this::showPageTools);
        root.addView(toolbar);
        findBar = new EverydayFindBar(this, dev.aivexus.adskill.BrowserStart.language(this));
        root.addView(findBar.view());
        var canvas = new android.widget.FrameLayout(this);
        canvas.addView(engine, new android.widget.FrameLayout.LayoutParams(-1, -1));
        home = new dev.aivexus.adskill.EverydayHomeView(this, this::openSavedSites,
                EverydayBrowser::savedHomePage, this::openHomeShortcut);
        canvas.addView(home, new android.widget.FrameLayout.LayoutParams(-1, -1));
        root.addView(canvas, new LinearLayout.LayoutParams(-1, 0, 1));
        var navigation = new LinearLayout(this);
        navigation.setImportantForAutofill(android.view.View.IMPORTANT_FOR_AUTOFILL_NO);
        back = chromeButton(navigation, "‹", menuText("Indietro", "Précédent", "Back", "Atrás"), this::goBackInSelectedPage);
        forward = chromeButton(navigation, "›", menuText("Avanti", "Suivant", "Forward", "Adelante"), () -> {
            if (session != null && tabs.get(session).forward) {
                if(methodFlow!=null)rejectFavoriteMethod(false);
                tabs.get(session).siteReadyUrl = null;
                tabs.get(session).siteReadyFailed = false;
                resetCommit();
                session.goForward();
            }
        });
        reload = chromeButton(navigation, "↻", menuText("Ricarica", "Actualiser", "Reload", "Recargar"), () -> {
            reloadSelectedPage();
        });
        loadingSpinner = new dev.aivexus.adskill.BrowserLoadingSpinner(this, navigation, reload,
                menuText("Caricamento pagina", "Chargement de la page", "Page loading", "Cargando página"));
        newTabButton = chromeButton(navigation, "+", menuText("Nuova scheda", "Nouvel onglet", "New tab", "Nueva pestaña"),
                () -> { if (tabs.size() < MAX_TABS) openTab(); });
        tabsButton = chromeButton(navigation, "0", menuText("Scegli scheda", "Choisir un onglet", "Choose tab", "Elegir pestaña"), this::showTabs);
        hidePanelTool = chromeButton(navigation, "◫", menuText("Nascondi un riquadro", "Masquer un encart",
                "Hide a panel", "Ocultar un recuadro"), this::hidePanel);
        hidePanelTool.setEnabled(false);
        root.addView(navigation);
        downloads = new EverydayAttachment(this, runtime);
        openTab();
        cosmetic.connect(runtime, () -> !isDestroyed(), this::refreshCosmeticAction);
        connectFilter(runtime);
        if(!experimentalFilterBuild())favoriteMethod.connect(runtime,this::armFavoriteMethod,new FavoriteMethodAccess.Listener(){
            @Override public void armed(String nonce,int tab) {
                if(!methodCurrent()||!methodLease.arm(nonce,tab))methodUnavailable();
            }
            @Override public void verified(String nonce,int tab,String digest) {
                if(!methodCurrent()||!methodLease.receipt(methodFlow.id,selectionEpoch,tab,nonce,digest,
                        android.os.SystemClock.elapsedRealtime())){rejectFavoriteMethod(false);return;}
                android.util.Log.d("FavoriteMethod","NATIVE_GET_RECEIPT");
                finishFavoriteMethod();
            }
            @Override public void unavailable(){methodUnavailable();}
            @Override public void rejected(){rejectFavoriteMethod(false);}
        });
        if (state == null) acceptInbound(getIntent(), false);
        // Do not retain an external address in the stored Activity intent.
        setIntent(new android.content.Intent());
    }

    @Override protected void onNewIntent(android.content.Intent intent) {
        super.onNewIntent(intent);
        acceptInbound(intent, true);
    }

    private void acceptInbound(android.content.Intent intent, boolean newTab) {
        String target = dev.aivexus.adskill.BrowserRoute.internalAddress(this, intent);
        if (target == null || session == null) return;
        if (!EverydayAddress.allowed(target)) {
            android.widget.Toast.makeText(this, "Indirizzo non aperto dal browser Everyday.",
                    android.widget.Toast.LENGTH_SHORT).show();
            return;
        }
        if (newTab) {
            if (tabs.size() >= MAX_TABS) {
                android.widget.Toast.makeText(this, "Chiudi una scheda prima di aprire un nuovo link.",
                        android.widget.Toast.LENGTH_SHORT).show();
                return;
            }
            openTab();
        }
        loadAddress(target);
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

    private Button chromeButton(LinearLayout row, String glyph, String label, Runnable action) {
        var control = new Button(this);
        control.setText(glyph);
        control.setTextSize(20);
        control.setContentDescription(label);
        control.setTooltipText(label);
        control.setAllCaps(false);
        var ripple = new android.util.TypedValue();
        if (getTheme().resolveAttribute(android.R.attr.selectableItemBackground, ripple, true))
            control.setBackgroundResource(ripple.resourceId);
        control.setMinHeight(Math.round(48 * getResources().getDisplayMetrics().density));
        control.setOnClickListener(v -> action.run());
        addBalanced(row, control);
        return control;
    }

    private boolean canGoBackInSelectedPage() {
        var tab = tabs.get(session);
        return visible && tab != null && !tab.localStart && !tab.access.active()
                && tab.addressError == null && tab.back && engine.getSession() == session;
    }

    private boolean goBackInSelectedPage() {
        if (!canGoBackInSelectedPage()) return false;
        if(methodFlow!=null)rejectFavoriteMethod(false);
        tabs.get(session).siteReadyUrl = null;
        tabs.get(session).siteReadyFailed = false;
        resetCommit();
        session.goBack();
        return true;
    }

    private void syncSystemBack() {
        if (android.os.Build.VERSION.SDK_INT < 33) return;
        if (canGoBackInSelectedPage()) {
            if (browserSystemBack == null) {
                browserSystemBack = this::goBackInSelectedPage;
                getOnBackInvokedDispatcher().registerOnBackInvokedCallback(
                        android.window.OnBackInvokedDispatcher.PRIORITY_DEFAULT, browserSystemBack);
            }
        } else if (browserSystemBack != null) {
            getOnBackInvokedDispatcher().unregisterOnBackInvokedCallback(browserSystemBack);
            browserSystemBack = null;
        }
    }

    @SuppressWarnings("deprecation")  // Kept for API 29–32.
    @Override public void onBackPressed() {
        if (!goBackInSelectedPage()) super.onBackPressed();
    }

    private void reloadSelectedPage() {
        var tab = tabs.get(session);
        if (!visible || tab == null || tab.localStart || tab.access.active() || tab.addressError != null
                || current.isEmpty() || engine.getSession() != session) return;
        clearFavoriteMethod();
        tab.siteReadyUrl = null;
        tab.siteReadyFailed = false;
        resetCommit();
        session.reload();
    }

    /** Snapshot the committed browser document; an in-flight gesture cannot follow tab/URL changes. */
    private Runnable refreshFromPull() {
        var selected = session;
        var tab = tabs.get(selected);
        var proof = browserCommit;
        if (!visible || tab == null || tab.localStart || tab.access.active() || tab.addressError != null
                || proof == null || proof.session() != selected || !proof.ordinary()
                || !current.equals(proof.document()) || EverydayMozillaProtection.excluded(current)
                || engine.getSession() != selected) return null;
        long selection = selectionEpoch, navigation = generation;
        return () -> {
            if (visible && engine.hasWindowFocus() && session == selected && browserCommit == proof && selection == selectionEpoch
                    && navigation == generation && !tab.access.active()) reloadSelectedPage();
        };
    }

    private void refreshAddressClear() { if (addressClear != null) addressClear.refresh(); }
    private void refreshFavoriteToolbar() { if (favoriteTool != null) favoriteTool.refresh(); }
    private void reloadFavoriteToolbar() { if (favoriteTool != null) favoriteTool.invalidate(); }

    private void renderLoading() {
        var tab = tabs.get(session);
        if (loadingSpinner != null) loadingSpinner.show(visible && tab != null
                && !tab.localStart && tab.nativeLoadingUrl != null
                && !current.equals(tab.siteReadyUrl));
    }

    private void renderPosition() {
        renderLoading();
        ScreenshotProtection.apply(getWindow(), screenshotMandatory());
        if (nexusInterface != null) nexusInterface.protectIfContextChanged();
        refreshFavoriteToolbar();
        refreshAddressClear();
        syncSystemBack();
        var tab = tabs.get(session);
        if (tab == null || titleView == null) return;
        boolean start = tab.localStart && !tab.access.active();
        home.setVisibility(start ? android.view.View.VISIBLE : android.view.View.GONE);
        engine.setVisibility(start ? android.view.View.GONE : android.view.View.VISIBLE);
        if (start) home.refreshShortcuts();
        if (homeTool != null) homeTool.setEnabled(!tab.access.active() && !start);
        if (siteTool != null) siteTool.setEnabled(siteInformationOrigin() != null);
        if (tabsButton != null) {
            tabsButton.setText(Integer.toString(tabs.size()));
            newTabButton.setEnabled(tabs.size() < MAX_TABS);
        }
        if (tab.access.active()) {
            titleView.setVisibility(android.view.View.VISIBLE);
            titleView.setSingleLine(true);
            titleView.setText("AIVEXUS · scheda di accesso");
            back.setEnabled(false); forward.setEnabled(false); reload.setEnabled(false);
            return;
        }
        if (tab.addressError != null) {
            titleView.setVisibility(android.view.View.VISIBLE);
            titleView.setSingleLine(false);
            titleView.setMaxLines(3);
            titleView.setText(tab.addressError);
            back.setEnabled(false); forward.setEnabled(false); reload.setEnabled(false);
            return;
        }
        titleView.setVisibility(android.view.View.GONE);
        back.setEnabled(canGoBackInSelectedPage());
        forward.setEnabled(!start && tab.forward);
        reload.setEnabled(!start && !tab.address.isEmpty());
    }

    private void openTab() { openTab(false); }

    private void openTab(boolean mozillaProtection) {
        var candidate = new GeckoSession();
        var tab = new Tab(++serial);
        if (mozillaProtection) {
            candidate.getSettings().setUseTrackingProtection(true);
            tab.mozillaTracking = true;
        }
        tabs.put(candidate, tab);
        candidate.setContentDelegate(new GeckoSession.ContentDelegate() {
            @Override public void onTitleChange(GeckoSession source, String title) {
                if (source != candidate || !tabs.containsKey(candidate)) return;
                if (tab.access.active() || tab.localStart) return;
                tab.title = safeTitle(title);
                if (source == session) renderPosition();
            }
            @Override public void onContextMenu(GeckoSession source, int x, int y, ContextElement element) {
                var proof = browserCommit;
                if (source != candidate || candidate != session || !visible || proof == null || downloads == null)
                    return;
                long selected = selectionEpoch, navigation = generation;
                var origin = new HttpsNavigation().parse(proof.document());
                if (origin == null || !current.equals(proof.document())) return;
                var lease = new EverydayAttachment.Lease(proof, origin.origin(), selected, navigation);
                downloads.offer(lease, element.linkUri);
            }
        });
        candidate.setProgressDelegate(new GeckoSession.ProgressDelegate() {
            @Override public void onPageStart(GeckoSession source, String url) {
                if (source != candidate) return;
                tab.siteReadyUrl = null;
                tab.favoriteLoaded = null;
                tab.favoriteLoading = url;
                tab.nativeLoadingUrl = url;
                if (source == session) { renderLoading(); refreshFavoriteToolbar(); }
            }
            @Override public void onPageStop(GeckoSession source, boolean success) {
                if (source != candidate) return;
                tab.favoriteLoaded = success ? tab.favoriteLoading : null;
                if (!success) {
                    tab.siteReadyUrl = null;
                    tab.siteReadyFailed = true;
                }
                tab.favoriteLoading = null;
                tab.nativeLoadingUrl = null;
                if (source == session) { renderLoading(); refreshFavoriteToolbar(); }
            }
        });
        candidate.setNavigationDelegate(new GeckoSession.NavigationDelegate() {
            @Override public GeckoResult<AllowOrDeny> onLoadRequest(GeckoSession source, LoadRequest req) {
                if (source == session && ScreenshotProtection.sensitiveAddress(req.uri)) ScreenshotProtection.apply(getWindow(), true);
                if (source != candidate || tab.localStart || req.target == TARGET_WINDOW_NEW || !EverydayAddress.allowed(req.uri))
                    return GeckoResult.deny();
                if (tab.mozillaTracking && EverydayMozillaProtection.excluded(req.uri)) {
                    if (source == session && visible)
                        android.widget.Toast.makeText(EverydayBrowser.this,
                                "Per accedere ad AIVEXUS usa una nuova scheda senza protezione Mozilla.",
                                android.widget.Toast.LENGTH_SHORT).show();
                    return GeckoResult.deny();
                }
                if (tab.access.active()) {
                    if (source != session) return GeckoResult.deny();
                    tab.siteReadyUrl = null;
                    tab.siteReadyFailed = true;
                    resetCommit();
                    return tab.access.admit(req.uri, req.isRedirect) ? GeckoResult.allow() : GeckoResult.deny();
                }
                observeReadingRequest(tab, source, req);
                tab.siteReadyUrl = null;
                // Do not recover a failed same-URL custom error document simply
                // because it emits a new load callback. A new accepted navigation
                // or an explicit user/browser action opens a fresh readiness scope.
                if (!req.isRedirect && (!req.uri.equals(tab.address)
                        || req.hasUserGesture || req.isDirectNavigation)) tab.siteReadyFailed = false;
                tab.addressError = null;
                tab.proof = null;
                tab.verifiedForCopy = null;
                tab.zoomLevel = 100;
                if (source == session) resetCommit();
                return GeckoResult.allow();
            }
            @Override public GeckoResult<String> onLoadError(GeckoSession source, String url, WebRequestError error) {
                if (source != candidate) return null;
                tab.siteReadyUrl = null;
                if (url.equals(tab.nativeLoadingUrl) || url.equals(tab.address)) tab.siteReadyFailed = true;
                if (url.equals(tab.nativeLoadingUrl)) tab.nativeLoadingUrl = null;
                if (source == session) { renderLoading(); refreshFavoriteToolbar(); }
                if (tab.access.active() || !EverydayAddress.allowed(url)) return null;
                if(source==session)clearFavoriteMethod();
                tab.reading = null;
                tab.favoriteLoading = tab.favoriteLoaded = null;
                var explanation = EverydayLoadError.explain(error);
                // No URL, certificate data, origin exception, outbound fallback or copied secrets.
                return explanation == null ? null : GeckoResult.fromValue(explanation.html());
            }
            @Override public void onLocationChange(GeckoSession source, String url,
                    java.util.List<GeckoSession.PermissionDelegate.ContentPermission> permissions, Boolean gesture) {
                if (source != candidate || tab.localStart || tab.access.active() || !EverydayAddress.allowed(url)) return;
                if (!tab.address.equals(url)) {
                    tab.siteReadyUrl = null;
                    tab.proof = null;
                tab.verifiedForCopy = null;
                tab.zoomLevel = 100;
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
        clearFavoriteMethod();
        if (session != null && session != next && tabs.get(session) != null) tabs.get(session).reading = null;
        if (findBar != null) findBar.close();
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
        if (favoriteTool != null) favoriteTool.endEditing();
        renderPosition();
        renderShield();
    }

    private void showTabs() {
        if(methodFlow!=null&&methodFlow.pendingMethodRequired())rejectFavoriteMethod(false);
        else clearFavoriteMethod();
        var cards = new java.util.ArrayList<EverydayTabOverview.Card>();
        for (var entry : tabs.entrySet()) {
            var selected = entry.getKey();
            var tab = entry.getValue();
            boolean managed = tab.access.active();
            cards.add(new EverydayTabOverview.Card(tab.label, managed ? "" : tab.title,
                    managed ? "" : EverydayTabOverview.host(tab.address), selected == session, managed,
                    () -> { if (selected != session) chooseTab(selected); },
                    () -> closeOverviewTab(selected)));
        }
        boolean room = tabs.size() < MAX_TABS;
        EverydayTabOverview.show(this, cards, room ? this::openTab : null,
                room && recentlyClosed.peek(android.os.SystemClock.elapsedRealtime()) != null
                        ? this::reopenClosedTab : null,
                menuText("Riapri l’ultima scheda", "Rouvrir le dernier onglet",
                        "Reopen last tab", "Reabrir la última pestaña"));
    }

    // Nexus receives only monotonic tab labels, never a site URL, title or session.
    private void showNexus() {
        if (!visible || isFinishing() || isDestroyed()) return;
        nexusInterface = new NexusGroupDialog(this, nexus,
                () -> {
                    var ids = new java.util.ArrayList<Integer>();
                    for (var tab : tabs.values()) ids.add(tab.label);
                    return ids;
                },
                id -> {
                    if (!visible) return;
                    for (var entry : tabs.entrySet()) {
                        if (entry.getValue().label == id) { chooseTab(entry.getKey()); return; }
                    }
                }, this::nexusOrdinaryCaptureContext,
                () -> visible && !isFinishing() && !isDestroyed() && session != null && tabs.containsKey(session),
                this::launchNexusSummary);
        nexusInterface.show();
    }

    // A one-shot fullscreen Activity receives only typed redacted counts and local serials.
    // The host's mandatory screenshot protection is never removed for this operation.
    private void launchNexusSummary(NexusGroupDialog.Summary summary, Runnable back) {
        if (!nexusOrdinaryCaptureContext() || nexusSummaryReturn != null) { back.run(); return; }
        nexusSummaryReturn = back;
        try {
            startActivityForResult(NexusScreenshotActivity.intent(this, summary), NEXUS_SUMMARY);
        } catch (android.content.ActivityNotFoundException | SecurityException unavailable) {
            nexusSummaryReturn = null;
            back.run();
        }
    }

    // Only classify native session state; never expose or inspect a website's content or identity.
    private boolean screenshotMandatory() {
        for (var entry : tabs.entrySet()) {
            if (entry.getValue().access.active() || entry.getKey().getSettings().getUsePrivateMode()
                    || ScreenshotProtection.sensitiveAddress(entry.getValue().address)) return true;
        }
        return ScreenshotProtection.sensitiveAddress(current);
    }
    private boolean nexusOrdinaryCaptureContext() {
        return visible && session != null && tabs.containsKey(session) && !isFinishing() && !isDestroyed()
                && ScreenshotProtection.canSuspend(getWindow()) && !screenshotMandatory();
    }

    private void reopenClosedTab() {
        if (!visible || tabs.size() >= MAX_TABS) return;
        var entry = recentlyClosed.take(android.os.SystemClock.elapsedRealtime());
        if (entry == null || (entry.mozilla() && !EverydayMozillaProtection.standard(runtime))) {
            showTabs();
            return;
        }
        openTab(entry.mozilla());
        loadAddress(entry.url());
    }

    private void closeOverviewTab(GeckoSession closed) {
        var tab = tabs.get(closed);
        if (tab == null) return;
        var proof = tab.proof;
        recentlyClosed.remember(tab.address,
                proof != null && proof.ordinary() && proof.session() == closed && proof.document().equals(tab.address),
                tab.access.active(), tab.mozillaTracking, android.os.SystemClock.elapsedRealtime());
        var choices = new java.util.ArrayList<>(tabs.keySet());
        int index = choices.indexOf(closed);
        boolean active = closed == session;
        if (active) {
            clearFavoriteMethod();
            if (findBar != null) findBar.close();
            engine.releaseSession();
            session = null;
        }
        tabs.remove(closed);
        nexus.forget(tab.label);
        if (extension != null) {
            closed.getWebExtensionController().setMessageDelegate(extension, null, "pixelproof");
            if (!experimentalFilterBuild())
                closed.getWebExtensionController().setMessageDelegate(extension, null, "sitefavoriteproof");
        }
        closed.close();
        if (active) {
            choices.remove(closed);
            if (choices.isEmpty()) openTab();
            else chooseTab(choices.get(Math.min(index, choices.size() - 1)));
        } else renderPosition();
        showTabs();
    }

    private String cleanCopy() {
        var tab = tabs.get(session);
        if (!visible || tab == null || engine == null || engine.getSession() != session
                || !current.equals(tab.verifiedForCopy)) return null;
        return CleanPublicCopy.sanitize(current);
    }

    private String menuText(String it, String fr, String en, String es) {
        return switch (dev.aivexus.adskill.BrowserStart.language(this)) {
            case "it" -> it;
            case "fr" -> fr;
            case "es" -> es;
            default -> en;
        };
    }

    private void openSavedSites() {
        startActivityForResult(new android.content.Intent(this,
                dev.aivexus.adskill.SavedLinksActivity.class).putExtra(
                        dev.aivexus.adskill.SavedLinksActivity.GECKO_HOME_ONLY, true), PICK_SAVED);
    }

    private void showLocalStart() {
        var selected = session;
        var tab = tabs.get(selected);
        if (!visible || tab == null || tab.localStart || tab.access.active()
                || engine.getSession() != selected) return;
        // The native home replaces the visible page but keeps this tab/session identity.
        // Revoke document-scoped grants and never navigate Gecko to an unapproved local URI.
        tab.localStart = true;
        tab.siteReadyUrl = null;
        tab.siteReadyFailed = false;
        tab.nativeLoadingUrl = null;
        clearFavoriteMethod();
        tab.reading = null;
        tab.address = "";
        tab.title = "";
        tab.addressError = null;
        current = "";
        resetCommit();
        selected.stop();
        dismissAddressEditor();
        address.setText("");
        renderPosition();
    }

    private String siteInformationOrigin() {
        var selected = session;
        var tab = tabs.get(selected);
        var proof = browserCommit;
        if (!visible || selected == null || tab == null || tab.localStart || tab.access.active()
                || selected.getSettings().getUsePrivateMode() || engine.getSession() != selected
                || proof == null || proof != tab.proof || proof.session() != selected
                || !proof.ordinary() || !current.equals(proof.document())) return null;
        try {
            var uri = java.net.URI.create(proof.document());
            if (!"https".equalsIgnoreCase(uri.getScheme()) || uri.getRawUserInfo() != null
                    || uri.getHost() == null) return null;
            return "https://" + uri.getHost().toLowerCase(java.util.Locale.ROOT)
                    + (uri.getPort() < 0 || uri.getPort() == 443 ? "" : ":" + uri.getPort());
        } catch (IllegalArgumentException invalid) { return null; }
    }

    private void showSiteInformation() {
        var origin = siteInformationOrigin();
        if (origin == null) return;
        var message = new StringBuilder(origin).append("\n\n")
                .append(menuText("Indirizzo HTTPS. Stato del certificato non mostrato.",
                        "Adresse HTTPS. État du certificat non affiché.",
                        "HTTPS address. Certificate status not shown.",
                        "Dirección HTTPS. No se muestra el estado del certificado."));
        if (EverydayMozillaProtection.standard(runtime)) message.append("\n\n").append(mozillaStatus(session));
        new dev.aivexus.adskill.CaptureDialogBuilder(this)
                .setTitle(menuText("Informazioni sul sito", "Informations sur le site", "Site information", "Información del sitio"))
                .setMessage(message.toString())
                .setPositiveButton(menuText("Chiudi", "Fermer", "Close", "Cerrar"), null)
                .show();
    }

    private String currentFavoriteTarget() {
        var tab = tabs.get(session);
        if (!visible || session == null || tab == null || tab.localStart || tab.access.active()
                || session.getSettings().getUsePrivateMode() || engine.getSession() != session
                || !current.equals(tab.favoriteLoaded)
                || dev.aivexus.adskill.SavedHomeShortcut.page(current) == null) return null;
        return currentSavableOrigin() == null ? null : current;
    }

    /** Menu-only candidate, from the actual foreground native URL, never editable input. */
    private String manualFavoriteSite() {
        var tab = tabs.get(session);
        if (!visible || session == null || tab == null || tab.localStart || tab.access.active()
                || tab.addressError != null || session.getSettings().getUsePrivateMode()
                || engine.getSession() != session || current == null || !current.equals(tab.address)
                || !current.contentEquals(address.getText()) || !EverydayAddress.allowed(current)
                || ScreenshotProtection.sensitiveAddress(current)
                || (tab.favoriteLoading == null && tab.favoriteLoaded == null)) return null;
        return dev.aivexus.adskill.SavedHomeShortcut.siteForExplicitSave(current);
    }

    private String settledFavoriteSite() {
        var tab = tabs.get(session);
        String origin = manualFavoriteSite();
        if (origin == null || tab == null || tab.siteReadyFailed) return null;
        // A separate browser-verified interactive document can offer only its site
        // origin before slow resources finish. No page/reading/refresh proof is granted.
        if (current.equals(tab.siteReadyUrl)) return origin;
        if (tab.favoriteLoading != null || tab.nativeLoadingUrl != null) return null;
        return dev.aivexus.adskill.SavedHomeShortcut.settledSite(origin, tab.favoriteLoaded, current);
    }

    private void showPageTools() {
        if(methodFlow!=null&&methodFlow.pendingMethodRequired()){
            if(!preserveCommittedLegacyManual())rejectFavoriteMethod(false);
        }else clearFavoriteMethod();
        long request = ++favoriteMenuEpoch;
        String target = currentFavoriteTarget();
        if (target == null) { renderPageTools(null, null); return; }
        var proof = browserCommit;
        var active = session;
        long selection = selectionEpoch;
        dev.aivexus.adskill.SavedLinksActivity.favoriteState(this, target, currentSavableOrigin(), saved -> {
            if (!visible || request != favoriteMenuEpoch || active != session || selection != selectionEpoch
                    || isFinishing() || isDestroyed()) return;
            if (browserCommit != proof || !target.equals(currentFavoriteTarget())) renderPageTools(null, null);
            else renderPageTools(target, saved);
        });
    }

    private void renderPageTools(String favorite, dev.aivexus.adskill.SavedLinksActivity.FavoritePageState savedFavorite) {
        var popup = new EverydayMenuSheet(this);
        if (favorite != null && savedFavorite != null) {
            var proof = browserCommit;
            long selection = selectionEpoch;
            boolean readingPage = dev.aivexus.adskill.FavoriteResume.supported(favorite);
            boolean pageBookmark = readingPage || savedFavorite.saved()
                    && !savedFavorite.savedUrl().equals(currentSavableOrigin());
            java.util.function.BooleanSupplier stillSelected = () -> visible && browserCommit == proof
                    && selection == selectionEpoch && favorite.equals(currentFavoriteTarget());
            String label = savedFavorite.saved()
                    ? pageBookmark
                        ? menuText("Pagina nei preferiti · Modifica", "Page dans les favoris · Modifier",
                                "Page bookmarked · Edit", "Página en favoritos · Editar")
                        : menuText("Sito nei preferiti · Modifica", "Site dans les favoris · Modifier",
                                "Site bookmarked · Edit", "Sitio en favoritos · Editar")
                    : readingPage
                        ? menuText("Aggiungi pagina ai preferiti", "Ajouter la page aux favoris",
                                "Bookmark this page", "Añadir página a favoritos")
                        : menuText("Aggiungi sito ai preferiti", "Ajouter le site aux favoris",
                                "Bookmark this site", "Añadir sitio a favoritos");
            popup.item(savedFavorite.saved() ? "★" : "☆", label, true, () -> {
                if (!stillSelected.getAsBoolean()) return;
                if (savedFavorite.saved()) dev.aivexus.adskill.SavedLinksActivity.editFavorite(
                        this, savedFavorite.savedUrl(), stillSelected);
                else if (readingPage) dev.aivexus.adskill.SavedLinksActivity.savePublicPage(this, favorite, this::reloadFavoriteToolbar);
                else dev.aivexus.adskill.SavedLinksActivity.savePublicOrigin(this, currentSavableOrigin(), this::reloadFavoriteToolbar);
            });
        } else {
            String origin = manualFavoriteSite();
            if (origin != null) {
                var offeredSession = session;
                var offeredTab = tabs.get(offeredSession);
                String offeredUrl = current;
                long offeredGeneration = generation, offeredSelection = selectionEpoch;
                java.util.function.BooleanSupplier stillSelected = () ->
                        session == offeredSession && tabs.get(session) == offeredTab
                        && generation == offeredGeneration && selectionEpoch == offeredSelection
                        && offeredUrl.equals(current) && origin.equals(manualFavoriteSite());
                popup.item("☆", menuText("Aggiungi ai preferiti", "Ajouter aux favoris",
                        "Add to favorites", "Añadir a favoritos"), true, () ->
                        dev.aivexus.adskill.SavedLinksActivity.confirmPublicOriginFavorite(
                                this, origin, stillSelected, this::reloadFavoriteToolbar));
            }
        }
        var selected = session;
        var selectedTab = tabs.get(selected);
        if (selectedTab != null && selectedTab.reading != null) {
            var reading = selectedTab.reading;
            popup.item("✓", "Salva questo punto", true, () -> {
                var store = new dev.aivexus.adskill.FavoriteResume(this);
                var proof = browserCommit;
                boolean saved = visible && selected == session && engine.getSession() == selected
                        && !selected.getSettings().getUsePrivateMode() && !selectedTab.access.active()
                        && selectedTab.reading == reading
                        && proof != null && proof.ordinary() && proof == selectedTab.proof
                        && current.equals(proof.document()) && reading.save(store, current);
                android.widget.Toast.makeText(this, saved ? "Punto salvato" :
                        "Questa pagina non è idonea per una ripresa sicura", android.widget.Toast.LENGTH_SHORT).show();
            });
        }

        popup.item("◴", menuText("Cronologia", "Historique", "History", "Historial"), true, this::showRecent);
        popup.item("☆", menuText("Preferiti", "Favoris", "Bookmarks", "Favoritos"), true,
                this::openSavedSites);
        popup.item("◎", "AIVEXUS Nexus", true, this::showNexus);
        popup.quick(dev.aivexus.adskill.BrowserStart.settingsLabel(this), true,
                () -> dev.aivexus.adskill.BrowserStart.settings(this));
        if (browserCommit != null && selectedTab != null && !selectedTab.access.active()) {
            popup.heading(menuText("Pagina", "Page", "Page", "Página"));
            popup.item("+", menuText("Salva sito", "Enregistrer le site", "Save site", "Guardar sitio"),
                    currentSavableOrigin() != null, () -> {
                        String origin = currentSavableOrigin();
                        if (origin != null) dev.aivexus.adskill.SavedLinksActivity.savePublicOrigin(this, origin, this::reloadFavoriteToolbar);
                    });
            if (EverydayMozillaProtection.standard(runtime)) {
                popup.heading(mozillaStatus(selected));
                popup.item("◈", selectedTab.mozillaTracking
                        ? menuText("Disattiva protezione Mozilla", "Désactiver la protection Mozilla", "Turn off Mozilla protection", "Desactivar la protección de Mozilla")
                        : menuText("Attiva protezione Mozilla", "Activer la protection Mozilla", "Turn on Mozilla protection", "Activar la protección de Mozilla"),
                        selectedTab.mozillaTracking || canEnableMozilla(selected, selectedTab), () -> {
                            if (selected != session || tabs.get(selected) != selectedTab || !visible) return;
                            if (selectedTab.mozillaTracking) {
                                selected.getSettings().setUseTrackingProtection(false);
                                selectedTab.mozillaTracking = false;
                                renderShield();
                            } else if (canEnableMozilla(selected, selectedTab)) {
                                var proof = browserCommit;
                                long selection = selectionEpoch;
                                new dev.aivexus.adskill.CaptureDialogBuilder(this)
                                        .setTitle("Protezione antitracciamento Mozilla")
                                        .setMessage("Modalità standard, solo per questa scheda finché resta aperta. "
                                                + "Non è Brave Shields e non blocca gli annunci nei video. "
                                                + "Non si applica alla scheda di accesso AIVEXUS o a Tor.")
                                        .setNegativeButton("Annulla", null)
                                        .setPositiveButton("Attiva", (dialog, which) -> {
                                            if (selection == selectionEpoch && proof == browserCommit
                                                    && canEnableMozilla(selected, selectedTab)) {
                                                selected.getSettings().setUseTrackingProtection(true);
                                                selectedTab.mozillaTracking = true;
                                                renderShield();
                                            }
                                        }).show();
                            }
                        });
            }
            var findProof = browserCommit;
            popup.item("⌕", menuText("Trova nella pagina", "Rechercher dans la page", "Find in page", "Buscar en la página"),
                    canFindInPage(selected, selectedTab, findProof),
                    () -> {
                        if (canFindInPage(selected, selectedTab, findProof))
                            findBar.open(selected.getFinder(), () -> canFindInPage(selected, selectedTab, findProof));
                    });
            popup.item("+", menuText("Aumenta zoom", "Zoom avant", "Zoom in", "Acercar"), browserCommit != null, () -> zoom(1));
            popup.item("−", menuText("Riduci zoom", "Zoom arrière", "Zoom out", "Alejar"), browserCommit != null, () -> zoom(-1));
            popup.item("↺", menuText("Ripristina zoom", "Réinitialiser le zoom", "Reset zoom", "Restablecer zoom"), browserCommit != null, () -> zoom(0));
            popup.item("⧉", menuText("Copia link pulito", "Copier le lien nettoyé", "Copy clean link", "Copiar enlace limpio"),
                    cleanCopy() != null, () -> {
                        var url = cleanCopy();
                        if (url != null) {
                            var payload = android.content.ClipData.newPlainText("Link HTTPS", url);
                            var extras = new android.os.PersistableBundle();
                            extras.putBoolean("android.content.extra.IS_SENSITIVE", true);
                            payload.getDescription().setExtras(extras);
                            var clipboard = getSystemService(android.content.ClipboardManager.class);
                            clipboard.setPrimaryClip(payload);
                            android.widget.Toast.makeText(this,"Link pulito copiato",android.widget.Toast.LENGTH_SHORT).show();
                        }
                    });
        }
        popup.heading(menuText("Privacy", "Confidentialité", "Privacy", "Privacidad"));
        popup.item("◎", menuText("Lettore Tor integrato (solo testo)", "Lecteur Tor intégré (texte seul)",
                "Built-in Tor reader (text only)", "Lector Tor integrado (solo texto)"), true,
                () -> startActivity(new android.content.Intent(this, dev.aivexus.adskill.TorReaderActivity.class)));
        popup.item("▣", ScreenshotProtection.label(this), !screenshotMandatory(),
                () -> ScreenshotProtection.toggle(this, this::screenshotMandatory, this::renderPosition));
        popup.show();
    }

    private boolean canHidePanel() {
        var selected = session;
        var tab = tabs.get(selected);
        var proof = browserCommit;
        return cosmetic.ready(selected) && canFindInPage(selected, tab, proof)
                && tab.addressError == null && !EverydayMozillaProtection.excluded(current);
    }

    private void refreshCosmeticAction() {
        if (hidePanelTool != null) hidePanelTool.setEnabled(canHidePanel());
    }

    private void hidePanel() {
        if (canHidePanel() && engine.hasWindowFocus()) cosmetic.click(session);
    }

    private boolean canFindInPage(GeckoSession selected, Tab tab, PublicTrackerGrant.Commit proof) {
        return findBar != null && visible && selected != null && selected == session
                && engine.getSession() == selected && tabs.get(selected) == tab && tab != null
                && !tab.localStart && !tab.access.active() && !selected.getSettings().getUsePrivateMode()
                && proof != null && proof.ordinary() && proof == browserCommit && tab.proof == proof
                && proof.session() == selected && current.equals(proof.document());
    }

    private void zoom(int direction) {
        var tab = tabs.get(session);
        var proof = browserCommit;
        if (!visible || tab == null || proof == null || tab.proof != proof || downloadProofPort == null) return;
        int[] levels = {80,90,100,110,125,150,175};
        int index = 2;
        for (int i=0;i<levels.length;i++) if (levels[i] == tab.zoomLevel) index = i;
        int wanted = direction == 0 ? 100 : levels[Math.max(0, Math.min(levels.length-1,index+direction))];
        long epoch = selectionEpoch;
        String nonce = java.util.UUID.randomUUID().toString();
        try {
            var request = new org.json.JSONObject();
            request.put("nonce",nonce); request.put("tab",proof.tab());
            request.put("id",proof.documentId()); request.put("url",proof.document());
            request.put("zoom",wanted);
            pendingDownloadProof.put(nonce,() -> {
                if (visible && browserCommit == proof && tabs.get(session) == tab && epoch == selectionEpoch) {
                    tab.zoomLevel = wanted;
                    android.widget.Toast.makeText(this,"Zoom " + wanted + "%",android.widget.Toast.LENGTH_SHORT).show();
                }
            });
            downloadUi.postDelayed(() -> pendingDownloadProof.remove(nonce),1500);
            downloadProofPort.postMessage(request);
        } catch (org.json.JSONException | RuntimeException ignored) { pendingDownloadProof.remove(nonce); }
    }

    private void showRecent() {
        var dialog = new dev.aivexus.adskill.CaptureDialogBuilder(this).setTitle("Cronologia della scheda");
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
        if (keepRecent) dialog.setPositiveButton("Sul dispositivo", (d, i) -> showLocalHistory());
        else dialog.setNeutralButton("Sul dispositivo", (d, i) -> showLocalHistory());
        dialog.setNegativeButton("Chiudi", null).show();
    }

    private void showLocalHistory() {
        var dialog = new dev.aivexus.adskill.CaptureDialogBuilder(this)
                .setTitle("Cronologia sul dispositivo");
        if (!localHistory.enabled()) {
            dialog.setMessage("Disattivata. Ricorda fino a 30 home HTTPS su questo dispositivo, "
                    + "senza sincronizzarle o recuperare la vecchia cronologia.")
                    .setPositiveButton("Attiva sul dispositivo", (d, i) -> {
                        if (!localHistory.enable()) historyWarning();
                    });
        } else {
            String[] entries = localHistory.entries();
            if (entries.length == 0) dialog.setMessage("Nessun sito sul dispositivo");
            else dialog.setItems(entries, (d, i) -> {
                if (session == null || !localHistory.contains(entries[i])) return;
                address.setText(entries[i]);
                submit();
            });
            dialog.setNeutralButton("Disattiva e cancella", (d, i) -> {
                if (!localHistory.disable()) historyWarning();
            });
            dialog.setPositiveButton("Svuota cronologia", (d, i) -> {
                if (!localHistory.clear()) historyWarning();
            });
        }
        dialog.setNegativeButton("Chiudi", null).show();
    }

    private void historyWarning() {
        android.widget.Toast.makeText(this, "Impossibile aggiornare la cronologia locale",
                android.widget.Toast.LENGTH_LONG).show();
    }

    private void recordRecent(Tab tab) {
        if ((!keepRecent && !localHistory.enabled()) || !visible || tabs.get(session) != tab) return;
        String origin = currentSavableOrigin();
        if (origin == null) return;
        localHistory.record(origin);
        if (!keepRecent) return;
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

    private static String savedHomePage(String link) {
        String page = dev.aivexus.adskill.SavedHomeShortcut.page(link);
        return page != null && EverydayAddress.allowed(page) ? page : null;
    }

    private void openHomeShortcut(String link) {
        var selected = session;
        var tab = tabs.get(selected);
        String page = savedHomePage(link);
        if (!visible || tab == null || !tab.localStart || tab.access.active() || page == null) return;
        long selection = selectionEpoch;
        dev.aivexus.adskill.SavedLinksActivity.resolveShortcut(this, link, favorite -> {
            if (!visible || selected != session || tab != tabs.get(session) || selection != selectionEpoch
                    || !tab.localStart || tab.access.active()) return;
            openFavorite(favorite);
        });
    }

    private void openFavorite(dev.aivexus.adskill.SavedLinksActivity.FavoriteOpen favorite) {
        var tab = tabs.get(session);
        String link = favorite.destination();
        String page = savedHomePage(link);
        if (tab == null || tab.access.active() || page == null || !EverydayAddress.allowed(page)) {
            android.widget.Toast.makeText(this, "Questo preferito non si può aprire qui: serve un indirizzo HTTPS pubblico senza dati di accesso.",
                    android.widget.Toast.LENGTH_LONG).show();
            return;
        }
        var flow = favorite.reading(this);
        if (favorite.id() > 0 && (flow == null || !page.equals(link))) {
            android.widget.Toast.makeText(this, "Ripresa modificata: riapri il preferito.",
                    android.widget.Toast.LENGTH_SHORT).show();
            return;
        }
        if (flow != null && session.getSettings().getUsePrivateMode()) return;
        dismissAddressEditor();
        loadAddress(page, flow);
    }

    private String currentSavableOrigin() {
        var proof = browserCommit;
        if (!visible || proof == null || !proof.ordinary() || session == null
                || !tabs.containsKey(session) || tabs.get(session).proof != proof) return null;
        String shown = tabs.get(session).address;
        return proof.session() == session && proof.document().equals(shown) ? publicOrigin(shown) : null;
    }

    /** A validated browser action transfers native focus, not merely the IME. */
    private void dismissAddressEditor() {
        // With no focusable destination, Android can immediately re-focus its
        // first EditText after clearFocus(). Give the browser a neutral target.
        browserRoot.setFocusableInTouchMode(true);
        browserRoot.requestFocus();
        address.clearFocus();
        getSystemService(android.view.inputmethod.InputMethodManager.class)
                .hideSoftInputFromWindow(address.getWindowToken(), 0);
    }

    private void submit() {
        var tab = tabs.get(session);
        if (tab != null && tab.access.active()) {
            address.setError("Apri una nuova scheda per navigare fuori dall’accesso AIVEXUS");
            return;
        }
        var destination = EverydayAddress.resolve(address.getText().toString());
        if (destination == null) {
            String hint = EverydayAddress.invalidHint(address.getText().toString());
            address.setError(hint);
            if (tab != null) tab.addressError = hint;
            renderPosition();
            return;
        }
        dismissAddressEditor();
        loadAddress(destination.url());
    }

    private boolean canEnableMozilla(GeckoSession selected, Tab tab) {
        var proof = browserCommit;
        return visible && selected != null && selected == session && tabs.get(selected) == tab
                && !tab.access.active() && proof != null && proof.session() == selected
                && proof.document().equals(current) && CommittedPublicDocument.ordinaryAddress(current)
                && !EverydayMozillaProtection.excluded(current);
    }

    private void loadAddress(String url) { loadAddress(url, null); }

    private void loadAddress(String url, dev.aivexus.adskill.FavoriteResume.ReadingSession reading) {
        clearFavoriteMethod();
        if (ScreenshotProtection.sensitiveAddress(url)) ScreenshotProtection.apply(getWindow(), true);
        var tab = tabs.get(session);
        if (tab == null) return;
        if (tab.mozillaTracking && EverydayMozillaProtection.excluded(url)) {
            if (tabs.size() >= MAX_TABS || !EverydayMozillaProtection.aivexusEntry(url)) {
                address.setError("Apri AIVEXUS in una nuova scheda senza protezione Mozilla");
                return;
            }
            openTab(); // A new GeckoSession, never grant inheritance or a dynamic downgrade.
            tab = tabs.get(session);
            if (tab == null) return;
            reading = null; // No reading lease crosses into a newly opened session.
        }
        tab.reading = reading;
        tab.siteReadyUrl = null;
        tab.siteReadyFailed = false;
        resetCommit();
        if (favoriteTool != null) favoriteTool.endEditing();
        tab.localStart = false;
        tab.addressError = null;
        renderPosition();
        if (tab.access.begin(url)) {
            tab.address = "";
            tab.title = "";
            current = "";
            address.setText("");
            renderPosition();
        }
        session.loadUri(url);
    }

    /** Report the active Gecko session setting, not a count of network events. */
    private String mozillaStatus(GeckoSession selected) {
        return selected != null && selected.getSettings().getUseTrackingProtection()
                ? menuText("Mozilla Standard attiva · questa scheda", "Mozilla Standard active · cet onglet",
                        "Mozilla Standard on · this tab", "Mozilla Estándar activa · esta pestaña")
                : menuText("Mozilla Standard non attiva · questa scheda", "Mozilla Standard inactive · cet onglet",
                        "Mozilla Standard off · this tab", "Mozilla Estándar inactiva · esta pestaña");
    }

    private void renderShield() {
        refreshFavoriteToolbar();
        refreshCosmeticAction();
        if (pageTools != null) pageTools.setEnabled(visible && session != null);
        if (siteTool != null) siteTool.setEnabled(siteInformationOrigin() != null);
        if (!experimentalFilterBuild()) {
            var tab = tabs.get(session);
            boolean tracking = tab != null && !tab.localStart && !tab.access.active()
                    && EverydayMozillaProtection.standard(runtime)
                    && session.getSettings().getUseTrackingProtection();
            status.setText(tracking ? mozillaStatus(session) : "");
            status.setVisibility(tracking ? android.view.View.VISIBLE : android.view.View.GONE);
            return;
        }
        if (shield == null) return;
        shield.setText(on ? "Metti in pausa filtro pixel" : "Attiva filtro pixel per questo sito");
        shield.setEnabled(visible && ready && browserCommit != null);
        status.setText(on ? "Filtro pixel mirato attivo per questo documento" : "Anteprima interna · Filtro pixel disattivato");
    }

    private void resetCommit() {
        if (findBar != null) findBar.close();
        invalidateDownloads(false);
        generation++;
        browserCommit = null;
        if (session != null && tabs.containsKey(session)) {
            tabs.get(session).proof = null;
            tabs.get(session).verifiedForCopy = null;
        }
        on = false;
        if (policy != null) policy.revoke();
        renderShield();
    }

    private void bindContent(WebExtension installed, GeckoSession candidate) {
        if (!experimentalFilterBuild()) bindSiteProof(installed, candidate);
        candidate.getWebExtensionController().setMessageDelegate(installed, new WebExtension.MessageDelegate() {
            @Override public GeckoResult<Object> onMessage(String app, Object message, WebExtension.MessageSender sender) {
                if (!"pixelproof".equals(app) || !tabs.containsKey(candidate) || tabs.get(candidate).localStart || tabs.get(candidate).access.active() || sender.session != candidate || candidate != session || !sender.isTopLevel()
                        || sender.environmentType != WebExtension.MessageSender.ENV_TYPE_CONTENT_SCRIPT
                        || !(message instanceof org.json.JSONObject obj) || engine.getSession() != session
                        || !current.equals(sender.url) || !current.equals(obj.optString("url")))
                    return GeckoResult.fromValue(false);
                var documentId = obj.optString("id");
                int tab = obj.optInt("tab", -1);
                if (tab < 0 || !documentId.matches("[0-9a-fA-F-]{36}") || !obj.optBoolean("ordinary"))
                    return GeckoResult.fromValue(false);
                if (browserCommit != null && browserCommit.documentId().equals(documentId)
                        && tab == browserCommit.tab()) return GeckoResult.fromValue(true);
                // A new browser-owned commit never inherits this document's grant.
                resetCommit();
                browserCommit = new PublicTrackerGrant.Commit(session, generation, tab, documentId, current,
                        CommittedPublicDocument.ordinaryAddress(current) && obj.optBoolean("ordinary"));
                policy.committed(browserCommit);
                if (!browserCommit.ordinary()) browserCommit = null;
                tabs.get(candidate).proof = browserCommit;
                tabs.get(candidate).verifiedForCopy = current;
                commitReading(tabs.get(candidate), current);
                recordRecent(tabs.get(candidate));
                renderShield();
                return GeckoResult.fromValue(true);
            }
        }, "pixelproof");
    }

    private void bindSiteProof(WebExtension installed, GeckoSession candidate) {
        candidate.getWebExtensionController().setMessageDelegate(installed, new WebExtension.MessageDelegate() {
            @Override public GeckoResult<Object> onMessage(String app, Object message, WebExtension.MessageSender sender) {
                var tab = tabs.get(candidate);
                if (!"sitefavoriteproof".equals(app) || tab == null || tab.siteReadyFailed || sender.session != candidate
                        || candidate != session || !sender.isTopLevel()
                        || sender.environmentType != WebExtension.MessageSender.ENV_TYPE_CONTENT_SCRIPT
                        || !(message instanceof org.json.JSONObject obj)
                        || sender.url == null || !sender.url.equals(obj.optString("sourceUrl"))
                        || !current.equals(obj.optString("url"))
                        || !obj.optString("id").matches("[0-9a-fA-F-]{36}")
                        || obj.optInt("tab", -1) < 0 || !obj.optBoolean("ordinary"))
                    return GeckoResult.fromValue(false);
                // The same browser-owned document can retain its original conduit
                // URL after pushState. Only the exact current URI from the verified
                // site-only frame receipt is accepted; both URLs must be safe and
                // share the canonical origin. This never updates browserCommit.
                String origin = manualFavoriteSite();
                if (origin == null || !origin.equals(dev.aivexus.adskill.SavedHomeShortcut.siteForExplicitSave(sender.url)))
                    return GeckoResult.fromValue(false);
                tab.siteReadyUrl = current;
                renderLoading();
                refreshFavoriteToolbar();
                return GeckoResult.fromValue(true);
            }
        }, "sitefavoriteproof");
    }

    private void connectFilter(GeckoRuntime runtime) {
        final boolean experimental = experimentalFilterBuild();
        if (experimental) {
            try { System.loadLibrary("brave_everyday"); }
            catch (LinkageError unavailable) { return; }
        }
        String asset = experimental ? "public-tracker" : "release-proof";
        String id = experimental ? "adskill-public-pixels@aivexus.test" : "adskill-release-proof@aivexus.test";
        runtime.getWebExtensionController().ensureBuiltIn("resource://android/assets/" + asset + "/",
            id).accept(installed -> {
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
                if (!experimental) return;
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
        if (engine != null) engine.setAutofillEnabled(dev.aivexus.adskill.BrowserStart.everydayAutofill(this));
        visible = true;
        var selected = tabs.get(session);
        if (selected != null && browserCommit != null) commitReading(selected, current);
        reloadFavoriteToolbar();
        renderPosition();
        if (home != null && home.getVisibility() == android.view.View.VISIBLE) home.refreshShortcuts();
        renderShield();
        if (nexusSummaryReturn != null) {
            Runnable back = nexusSummaryReturn;
            nexusSummaryReturn = null;
            back.run();
        }
    }

    @Override protected void onPause() {
        if (findBar != null) findBar.close();
        recentlyClosed.clear();
        clearFavoriteMethod();
        for (Tab tab : tabs.values()) tab.reading = null;
        visible = false;
        renderLoading();
        syncSystemBack();
        if (engine != null) engine.cancelRefreshGesture();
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

    private void observeReadingRequest(Tab tab, GeckoSession source, GeckoSession.NavigationDelegate.LoadRequest req) {
        var flow = tab.reading;
        if (flow == null) return;
        if (source == session && flow.initialRequest(req.uri, !req.isRedirect && req.isDirectNavigation)) return;
        // Only a deliberate link on the last verified reading page can move the selected bookmark.
        if(visible&&source==session&&browserCommit!=null&&browserCommit.ordinary()
                &&flow.current(browserCommit.document())
                &&flow.nextRequest(req.triggerUri,req.uri,req.hasUserGesture&&!req.isRedirect&&!req.isDirectNavigation)){
            if(flow.pendingMethodRequired()){
                boolean ready=methodCurrent()&&methodFlow==flow&&methodLease.readyForNativeBegin();
                if(!ready){
                    android.util.Log.d("FavoriteMethod","NATIVE_BEGIN_UNAVAILABLE");
                    // The prior manual-only contract is independent of the optional method grant.
                    // Keep only an old eligible deliberate navigation in memory, awaiting its exact
                    // native document commit; unrelated generic paths still fail closed.
                    if(hasWindowFocus()&&source==session&&engine.getSession()==source
                            &&!tab.localStart&&!tab.access.active()&&!source.getSettings().getUsePrivateMode()
                            &&flow.preserveLegacyManualPending(new dev.aivexus.adskill.FavoriteResume(this),req.uri)){
                        clearFavoriteMethod();
                        android.util.Log.d("FavoriteMethod","LEGACY_MANUAL_PENDING_ONLY");return;
                    }
                    rejectFavoriteMethod(true);tab.reading=null;return;
                }
                if(!methodLease.begin(flow.id,selectionEpoch,generation,browserCommit.tab(),
                        browserCommit.documentId(),req.triggerUri,req.uri,true,android.os.SystemClock.elapsedRealtime())){
                    android.util.Log.d("FavoriteMethod","NATIVE_BEGIN_MISMATCH");
                    rejectFavoriteMethod(false);tab.reading=null;return;
                }
                android.util.Log.d("FavoriteMethod","NATIVE_BEGIN_OK");
                var started=methodLease;
                downloadUi.postDelayed(()->{if(methodLease==started&&methodFlow==flow&&flow.pendingMethodRequired()){
                    android.util.Log.d("FavoriteMethod","NATIVE_METHOD_TIMEOUT");
                    if(!preserveCommittedLegacyManual())rejectFavoriteMethod(true);
                }},20_100);
            }else if(source==session&&methodLease!=null)clearFavoriteMethod();
            return;
        }
        if(source==session)clearFavoriteMethod();
        tab.reading=null;
    }

    private void commitReading(Tab tab, String actual) {
        var flow = tab.reading;
        if (!visible) return; // An explicit Favorites result may have arrived just before onResume.
        if(flow==null)return;
        if(browserCommit==null||!browserCommit.ordinary()||!actual.equals(browserCommit.document())){
            tab.reading=null;clearFavoriteMethod();return;
        }
        if(flow.pendingMethodRequired()){
            if(!methodCurrent()||methodFlow!=flow||!methodLease.commit(flow.id,selectionEpoch,generation,
                    browserCommit.tab(),actual,browserCommit.documentId(),android.os.SystemClock.elapsedRealtime())){
                rejectFavoriteMethod(false);tab.reading=null;return;
            }
            android.util.Log.d("FavoriteMethod","NATIVE_COMMIT_OK");
            finishFavoriteMethod();return;
        }
        if(!flow.commit(new dev.aivexus.adskill.FavoriteResume(this),actual)){
            tab.reading=null;clearFavoriteMethod();return;
        }
        armFavoriteMethod();
    }

    private boolean methodCurrent() {
        var tab=tabs.get(session);
        return methodLease!=null&&methodFlow!=null&&methodSession==session&&visible&&hasWindowFocus()
                &&tab!=null&&tab.reading==methodFlow&&!tab.localStart&&!tab.access.active()
                &&session!=null&&!session.getSettings().getUsePrivateMode()&&engine.getSession()==session
                &&methodFlow.authorized(new dev.aivexus.adskill.FavoriteResume(this));
    }

    private void clearFavoriteMethod() {
        if(methodLease!=null)methodLease.invalidate();
        methodLease=null;methodFlow=null;methodSession=null;
        favoriteMethod.clear();
    }

    // A grant/arm failure before any pending navigation must not destroy the currently
    // verified old manual-reading lease. Explicit network rejection after begin does.
    private void methodUnavailable() {
        if(methodFlow!=null&&methodFlow.pendingMethodRequired())rejectFavoriteMethod(false);
        else clearFavoriteMethod();
    }

    /** Preserve old explicit Save only once its exact foreground document is already committed.
     * Invoked for missing proof/timeout or an explicit page-menu interaction, never on a
     * rejected network method/redirect/mismatch. Does not write progress. */
    private boolean preserveCommittedLegacyManual() {
        if(!methodCurrent())return false;
        var proof=browserCommit;
        var flow=methodFlow;
        if(proof==null||!proof.ordinary()||proof.session()!=session||!proof.document().equals(current))return false;
        var store=new dev.aivexus.adskill.FavoriteResume(this);
        if(!flow.preserveLegacyManualPending(store,current)||!flow.commit(store,current))return false;
        clearFavoriteMethod();
        android.util.Log.d("FavoriteMethod","LEGACY_MANUAL_COMMIT_ONLY");
        return true;
    }

    private void rejectFavoriteMethod(boolean inform) {
        var tab=tabs.get(methodSession);
        if(tab!=null&&tab.reading==methodFlow)tab.reading=null;
        clearFavoriteMethod();
        if(inform&&visible)android.widget.Toast.makeText(this,menuText(
                "Ripresa non verificabile: il punto precedente è conservato.",
                "Reprise non vérifiable : le point précédent est conservé.",
                "Resume could not be verified; the previous point is kept.",
                "Reanudación no verificable: se conserva el punto anterior."),android.widget.Toast.LENGTH_SHORT).show();
    }

    private void armFavoriteMethod() {
        var tab=tabs.get(session);var proof=browserCommit;
        if(experimentalFilterBuild()||methodLease!=null||!visible||!hasWindowFocus()||tab==null||
                session==null||tab.localStart||tab.access.active()||session.getSettings().getUsePrivateMode()
                ||engine.getSession()!=session||proof==null||!proof.ordinary()||proof.session()!=session
                ||!proof.document().equals(current)||tab.reading==null||!tab.reading.methodScope()
                ||!tab.reading.current(current)||!tab.reading.authorized(new dev.aivexus.adskill.FavoriteResume(this)))return;
        String scope=dev.aivexus.adskill.FavoriteAutomaticPoint.origin(tab.reading.original);
        if(scope==null||!scope.equals(dev.aivexus.adskill.FavoriteAutomaticPoint.origin(current)))return;
        String nonce=java.util.UUID.randomUUID().toString().replace("-","");
        var lease=new dev.aivexus.adskill.FavoriteMethodLease(tab.reading.id,selectionEpoch,generation,
                proof.tab(),tab.reading.original,current,proof.documentId(),nonce);
        methodLease=lease;methodFlow=tab.reading;methodSession=session;
        if(!favoriteMethod.arm(scope,proof.tab(),nonce)){
            android.util.Log.d("FavoriteMethod","NATIVE_ARM_UNAVAILABLE");
            lease.invalidate();methodLease=null;methodFlow=null;methodSession=null;
        }
    }

    private void finishFavoriteMethod() {
        if(!methodCurrent()){rejectFavoriteMethod(false);return;}
        var proof=browserCommit;
        if(proof==null||!proof.ordinary()||proof.session()!=session||!proof.document().equals(current))return;
        String actual=methodLease.take(methodFlow.id,selectionEpoch,proof.tab(),
                proof.document(),proof.documentId(),
                android.os.SystemClock.elapsedRealtime());
        if(actual==null)return;
        var flow=methodFlow;var tab=tabs.get(methodSession);
        methodLease=null;methodFlow=null;methodSession=null;
        if(tab==null||tab.reading!=flow||!flow.commit(new dev.aivexus.adskill.FavoriteResume(this),actual,true)){
            if(tab!=null)tab.reading=null;favoriteMethod.clear();return;
        }
        if(flow.methodScope())armFavoriteMethod();
        else favoriteMethod.clear();
    }

    @Override public void onWindowFocusChanged(boolean focused) {
        super.onWindowFocusChanged(focused);
        if(!focused){
            if(methodFlow!=null&&methodFlow.pendingMethodRequired())rejectFavoriteMethod(false);
            else clearFavoriteMethod();
        }else armFavoriteMethod();
    }

    @Override protected void onActivityResult(int request, int result, android.content.Intent data) {
        super.onActivityResult(request, result, data);
        if (request == NEXUS_SUMMARY) return; // resume reopens the prior local workspace
        if (request == PICK_SAVED) {
            if (result != RESULT_OK || data == null || session == null) return;
            openFavorite(dev.aivexus.adskill.SavedLinksActivity.FavoriteOpen.from(data));
            return;
        }
        if (downloads != null) downloads.onActivityResult(request, result, data);
    }

    @Override protected void onDestroy() {
        nexusSummaryReturn = null;
        clearFavoriteMethod();
        favoriteMethod.dispose();
        cosmetic.dispose();
        if (findBar != null) findBar.close();
        invalidateDownloads(false);
        if (extension != null) {
            extension.setMessageDelegate(null,"attachmentproof");
            if (experimentalFilterBuild()) extension.setMessageDelegate(null,"pixelfilter");
            for (GeckoSession tab : tabs.keySet()) {
                tab.getWebExtensionController().setMessageDelegate(extension,null,"pixelproof");
                if (!experimentalFilterBuild())
                    tab.getWebExtensionController().setMessageDelegate(extension,null,"sitefavoriteproof");
            }
        }
        worker.shutdownNow();
        if (engine != null) engine.releaseSession();
        for (GeckoSession tab : tabs.keySet()) tab.close();
        tabs.clear();
        nexus.clear();
        super.onDestroy();
    }
}
