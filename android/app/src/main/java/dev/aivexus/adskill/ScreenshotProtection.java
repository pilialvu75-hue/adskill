package dev.aivexus.adskill;

import android.app.Activity;
import android.app.AlertDialog;
import android.view.Window;
import android.view.WindowManager;
import android.widget.Button;
import java.util.WeakHashMap;
import java.util.function.BooleanSupplier;

/** Session-scoped application capture policy. Never remove an independently-owned secure flag. */
public final class ScreenshotProtection {
    private static final int SECURE = WindowManager.LayoutParams.FLAG_SECURE;
    private static final class State {
        boolean inherited, owned, mandatory;
        State(Window w) { inherited = (w.getAttributes().flags & SECURE) != 0; }
    }
    private static final WeakHashMap<Window, State> windows = new WeakHashMap<>();
    private static boolean suspended;
    private ScreenshotProtection() {}

    public static boolean suspended() { return suspended; }
    private static State state(Window window) {
        return windows.computeIfAbsent(window, State::new);
    }
    public static boolean canSuspend(Window window) {
        if (window == null) return false;
        State s = state(window);
        if (!s.owned && (window.getAttributes().flags & SECURE) != 0) s.inherited = true;
        return !s.inherited;
    }
    private static void refresh(Window window, State s) {
        if (!s.owned && (window.getAttributes().flags & SECURE) != 0) s.inherited = true;
        if (s.mandatory || !suspended || s.inherited) {
            if ((window.getAttributes().flags & SECURE) == 0) {
                window.addFlags(SECURE);
                s.owned = true;
            }
        } else if (s.owned) {
            window.clearFlags(SECURE);
            s.owned = false;
        }
    }
    private static void refreshAll() {
        // Snapshot because weak entries can disappear as dialog windows are disposed.
        for (Window w : new java.util.ArrayList<>(windows.keySet())) {
            State s = windows.get(w);
            if (w != null && s != null && w.peekDecorView() != null && w.peekDecorView().isAttachedToWindow()) refresh(w, s);
        }
    }

    /** Called only by app-owned ordinary activities/dialogs. Mandatory privacy always wins. */
    public static void apply(Window window, boolean mandatory) {
        if (window == null) return;
        State s = state(window);
        s.mandatory = mandatory;
        if (mandatory && suspended) { suspended = false; refreshAll(); }
        refresh(window, s);
    }
    public static boolean choose(Activity host, boolean allow, BooleanSupplier mandatory) {
        boolean protectedContext = mandatory.getAsBoolean();
        boolean allowed = !protectedContext && canSuspend(host.getWindow());
        suspended = allow && allowed;
        State s = state(host.getWindow());
        s.mandatory = protectedContext;
        refreshAll();
        refresh(host.getWindow(), s);
        return !allow || suspended;
    }
    public static void revoke() { suspended = false; refreshAll(); }

    private static String tr(Activity host, String it, String fr, String en, String es) {
        return switch (BrowserStart.language(host)) {
            case "it" -> it;
            case "fr" -> fr;
            case "es" -> es;
            default -> en;
        };
    }
    public static String label(Activity host) {
        return suspended
                ? tr(host, "Riattiva protezione screenshot", "Restaurer protection captures", "Restore screenshot protection", "Restaurar protección de capturas")
                : tr(host, "Sospendi protezione screenshot", "Suspendre protection captures", "Pause screenshot protection", "Pausar protección de capturas");
    }
    public static void toggle(Activity host, BooleanSupplier mandatory, Runnable updated) {
        if (suspended || mandatory.getAsBoolean() || !canSuspend(host.getWindow())) {
            choose(host, false, mandatory);
            updated.run();
            return;
        }
        var warning = new AlertDialog.Builder(host).setTitle(label(host))
                .setMessage(tr(host,
                        "Consenti screenshot delle schermate ordinarie di ADS Kill per questa sessione. Le informazioni visibili possono essere catturate; non condividere dati privati. Schede private, Tor, accessi e schermate sensibili restano protetti. La protezione si riattiva al riavvio.",
                        "Autorise les captures des écrans ordinaires ADS Kill pour cette session. Les informations visibles peuvent être capturées. Les onglets privés, Tor, accès et écrans sensibles restent protégés. La protection revient au redémarrage.",
                        "Allow screenshots of ordinary ADS Kill screens for this session. Visible information can be captured. Private tabs, Tor, sign-in and sensitive screens remain protected. Protection returns at restart.",
                        "Permite capturas de pantallas ordinarias de ADS Kill en esta sesión. La información visible puede capturarse. Pestañas privadas, Tor, accesos y pantallas sensibles siguen protegidas. La protección vuelve al reiniciar."))
                .setNegativeButton(android.R.string.cancel, null)
                .setPositiveButton(tr(host, "Consenti in questa sessione", "Autoriser pour cette session", "Allow for this session", "Permitir en esta sesión"), (d,w) -> {
                    choose(host, true, mandatory);
                    updated.run();
                }).create();
        if (warning.getWindow() != null) warning.getWindow().addFlags(SECURE);
        warning.show();
        if (warning.getWindow() != null) warning.getWindow().addFlags(SECURE);
    }
    public static Button button(Activity host, BooleanSupplier mandatory) {
        var b = new Button(host);
        b.setAllCaps(false);
        b.setText(label(host));
        b.setEnabled(!mandatory.getAsBoolean() && canSuspend(host.getWindow()));
        b.setOnClickListener(v -> toggle(host, mandatory, () -> b.setText(label(host))));
        return b;
    }

    /** Only obvious authentication surfaces, never inspect page content or log an address. */
    public static boolean sensitiveAddress(String url) {
        if (url == null || url.trim().isEmpty()) return false;
        try {
            var uri = java.net.URI.create(url);
            String host = String.valueOf(uri.getHost()).toLowerCase(java.util.Locale.ROOT);
            if (host.equals("aivexus.pages.dev") || host.endsWith(".aivexus.pages.dev")
                    || host.endsWith(".cloudflareaccess.com") || host.startsWith("accounts.")
                    || host.startsWith("login.") || host.startsWith("auth.")) return true;
            String path = String.valueOf(uri.getPath()).toLowerCase(java.util.Locale.ROOT);
            return java.util.Arrays.stream(path.split("/")).anyMatch(p -> p.matches(
                "login|log-in|signin|sign-in|oauth|oauth2|authorize|authorization|password|reset-password|verify|verification|2fa|mfa|token|access"));
        } catch (IllegalArgumentException ex) { return true; }
    }
}
