package dev.aivexus.geckoprobe;

import android.app.Activity;
import android.os.Bundle;
import android.util.Log;
import android.view.View;
import android.view.autofill.AutofillManager;
import android.widget.LinearLayout;
import org.mozilla.geckoview.*;
import java.io.File;
import java.io.FileOutputStream;
import java.util.Set;

/** Debug fixture, separate process and profile, and no existing browser data. */
public final class AuthProbe extends Activity {
    private static final String TAG = "ADSKILL_GECKO_AUTH";
    private static final String BASE = "https://localhost:18443";
    private static final String LOGIN = BASE + "/login";
    private static final Set<String> ALLOWED = Set.of(LOGIN, BASE + "/submit", BASE + "/success", BASE + "/logout");
    private static GeckoRuntime runtime;
    private GeckoSession session;
    private GeckoView renderer;
    private boolean loginRequested, formLoaded;
    private android.widget.EditText address;

    @Override public void onCreate(Bundle state) {
        super.onCreate(state);
        try {
            if (runtime == null) {
                var context = getApplicationContext();
                var profile = new File(context.getFilesDir(), "gecko-autofill-fixture");
                if (!profile.isDirectory() && !profile.mkdirs()) throw new IllegalStateException();
                try (var src = context.getAssets().open("cert9.db");
                     var dst = new FileOutputStream(new File(profile, "cert9.db"))) { src.transferTo(dst); }
                runtime = GeckoRuntime.create(context, new GeckoRuntimeSettings.Builder()
                    .arguments(new String[] {"-profile", profile.getAbsolutePath()}).build());
            }
            renderer = new GeckoView(this);
            renderer.addOnLayoutChangeListener((v, l, t, r, b, ol, ot, or, ob) -> {
                int[] loc = new int[2];
                renderer.getLocationOnScreen(loc);
                if (loc[0] >= 0 && loc[1] >= 0)
                    Log.i(TAG, "fixture_surface " + loc[0] + " " + loc[1]);
            });
            session = new GeckoSession();
            session.setNavigationDelegate(new GeckoSession.NavigationDelegate() {
                @Override public GeckoResult<AllowOrDeny> onLoadRequest(
                        GeckoSession source, GeckoSession.NavigationDelegate.LoadRequest request) {
                    return source == session && loginRequested && ALLOWED.contains(request.uri)
                        ? GeckoResult.allow() : GeckoResult.deny();
                }
                @Override public GeckoResult<AllowOrDeny> onSubframeLoadRequest(
                        GeckoSession source, GeckoSession.NavigationDelegate.LoadRequest request) {
                    return GeckoResult.deny();
                }
            });
            session.setProgressDelegate(new GeckoSession.ProgressDelegate() {
                private String page = "";
                @Override public void onPageStart(GeckoSession source, String url) {
                    page = source == session && ALLOWED.contains(url) ? url : "";
                }
                @Override public void onPageStop(GeckoSession source, boolean result) {
                    if (source != session || !result) return;
                    if (LOGIN.equals(page)) {
                        formLoaded = true;
                        Log.i(TAG, "controlled_tls_login_loaded");
                    } else if (formLoaded && (BASE + "/success").equals(page)) {
                        var manager = getSystemService(AutofillManager.class);
                        if (manager != null) manager.commit();
                        formLoaded = false;
                        Log.i(TAG, "controlled_tls_redirect_success");
                    }
                }
            });
            renderer.setSession(session);
            renderer.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_YES);
            renderer.setAutofillEnabled(true);
            var shell = new LinearLayout(this);
            shell.setOrientation(LinearLayout.VERTICAL);
            if (android.os.Build.VERSION.SDK_INT >= 30) shell.setOnApplyWindowInsetsListener((v, insets) -> {
                var bars = insets.getInsets(android.view.WindowInsets.Type.systemBars()
                    | android.view.WindowInsets.Type.ime());
                v.setPadding(bars.left, bars.top, bars.right, bars.bottom);
                return android.view.WindowInsets.CONSUMED;
            });
            var tools = new LinearLayout(this);
            tools.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO_EXCLUDE_DESCENDANTS);
            address = dev.aivexus.adskill.BrowserAddressToolbar.attach(this, tools, this::open);
            shell.addView(tools);
            shell.addView(renderer, new LinearLayout.LayoutParams(-1, 0, 1));
            getWindow().setSoftInputMode(android.view.WindowManager.LayoutParams.SOFT_INPUT_ADJUST_RESIZE);
            setContentView(shell);
            session.open(runtime);
            Log.i(TAG, "android_autofill_enabled=" + renderer.getAutofillEnabled());
        } catch (Exception | LinkageError failure) {
            Log.e(TAG, "auth_start_failed", failure);
        }
    }
    private void open() {
        if (loginRequested || !LOGIN.equals(address.getText().toString())) return;
        loginRequested = true;
        address.clearFocus();
        getSystemService(android.view.inputmethod.InputMethodManager.class)
                .hideSoftInputFromWindow(address.getWindowToken(), 0);
        session.loadUri(LOGIN);
    }
    @Override protected void onDestroy() {
        if (renderer != null) renderer.setAutofillEnabled(false);
        if (session != null) session.close();
        super.onDestroy();
    }
}
