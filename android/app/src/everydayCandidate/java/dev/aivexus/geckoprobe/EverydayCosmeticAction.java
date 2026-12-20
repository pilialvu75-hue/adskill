package dev.aivexus.geckoprobe;

import org.mozilla.geckoview.GeckoRuntime;
import org.mozilla.geckoview.GeckoSession;
import org.mozilla.geckoview.WebExtension;

import java.util.function.BooleanSupplier;

/** Packaged native action with only per-tab, user-granted document access. */
final class EverydayCosmeticAction {
    private static final String ID = "adskill-explicit-cosmetic@aivexus.test";
    private GeckoRuntime runtime;
    private WebExtension extension;
    private WebExtension.Action action;
    private GeckoSession scopedTo;

    void connect(GeckoRuntime owner, BooleanSupplier alive, Runnable changed) {
        runtime = owner;
        owner.getWebExtensionController().ensureBuiltIn(
                "resource://android/assets/explicit-cosmetic/", ID).accept(installed -> {
            if (!alive.getAsBoolean() || runtime != owner || installed == null) return;
            extension = installed;
            installed.setActionDelegate(new WebExtension.ActionDelegate() {
                @Override public void onBrowserAction(WebExtension sender, GeckoSession reported,
                                                       WebExtension.Action update) {
                    if (sender != extension) return;
                    action = update;
                    scopedTo = reported;
                    changed.run();
                }
            });
        }, error -> {});
    }

    boolean ready(GeckoSession session) {
        return session != null && action != null && runtime != null
                && (scopedTo == null || scopedTo == session);
    }

    void click(GeckoSession session) {
        if (!ready(session)) return;
        runtime.getWebExtensionController().setTabActive(session, true);
        action.click();
    }

    void dispose() {
        if (extension != null) extension.setActionDelegate(null);
        extension = null;
        runtime = null;
        action = null;
        scopedTo = null;
    }
}
