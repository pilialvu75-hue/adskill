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

    @Override protected void onCreate(Bundle state) {
        super.onCreate(state);
        var root = new LinearLayout(this);
        root.setOrientation(LinearLayout.VERTICAL);
        var status = new TextView(this);
        status.setText("Anteprima interna · Filtro Brave non ancora attivo");
        root.addView(status);
        setContentView(root);
        var runtime = Probe.openEverydayRuntime(getApplicationContext());
        if (runtime == null) {
            status.setText("Riavvia ADS Kill prima di passare dal test sintetico alla navigazione reale.");
            return;
        }
        session = new GeckoSession();
        engine = new GeckoView(this);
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
                return source == session && req.target != TARGET_WINDOW_NEW && EverydayAddress.allowed(req.uri)
                        ? GeckoResult.allow() : GeckoResult.deny();
            }
            @Override public void onLocationChange(GeckoSession source, String url,
                    java.util.List<GeckoSession.PermissionDelegate.ContentPermission> permissions, Boolean gesture) {
                if (source != session || !EverydayAddress.allowed(url)) return;
                current = url;
                if (!address.hasFocus()) address.setText(current);
            }
            @Override public void onCanGoBack(GeckoSession source, boolean canGoBack) {
                if (source == session) back.setEnabled(canGoBack);
            }
        });
        session.open(runtime);
        engine.setSession(session);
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
        session.loadUri(destination.url());
    }

    @Override protected void onDestroy() {
        if (engine != null) engine.releaseSession();
        if (session != null) session.close();
        super.onDestroy();
    }
}
