"""An ephemeral compile check for the actual pinned GeckoView, not an app-facing feature."""
from pathlib import Path
p=Path("../../../android/app/src/everydayCandidate/java/dev/aivexus/geckoprobe")
def one(path,old,new):
    text=path.read_text()
    assert text.count(old)==1, old
    path.write_text(text.replace(old,new))
runtime=p/"EverydayRuntime.java"
one(runtime,"import org.mozilla.geckoview.GeckoRuntime;","import org.mozilla.geckoview.GeckoRuntime;\nimport org.mozilla.geckoview.ContentBlocking;")
one(runtime, "        runtime = GeckoRuntime.create(app,new GeckoRuntimeSettings.Builder()", """
        var unchanged = new ContentBlocking.Settings.Builder().build();
        var configured = new ContentBlocking.Settings.Builder()
                .enhancedTrackingProtectionCategory(ContentBlocking.EtpCategory.STANDARD).build();
        if (unchanged.getCookieBehavior() != configured.getCookieBehavior()
                || unchanged.getCookieBehaviorPrivateMode() != configured.getCookieBehaviorPrivateMode()
                || unchanged.getCookiePurging() != configured.getCookiePurging()
                || unchanged.getEnhancedTrackingProtectionLevel() != configured.getEnhancedTrackingProtectionLevel()
                || unchanged.getAntiTrackingCategories() != configured.getAntiTrackingCategories())
            throw new IllegalStateException("Standard altered baseline privacy preferences");
        android.util.Log.i("ADSKILL_ETP", "SETTINGS_MATCH");
        runtime = GeckoRuntime.create(app,new GeckoRuntimeSettings.Builder().contentBlocking(configured)""")
browser=p/"EverydayBrowser.java"
one(browser,"        root.addView(shield);","""        root.addView(shield);
        var etp = new Button(this);
        etp.setText("Attiva protezione Gecko QA");
        etp.setOnClickListener(v -> {
            if (session == null || !visible) return;
            var s = session.getSettings();
            s.setUseTrackingProtection(!s.getUseTrackingProtection());
            boolean active = s.getUseTrackingProtection();
            android.util.Log.i("ADSKILL_ETP", active ? "SESSION_ON" : "SESSION_OFF");
            etp.setText(active ? "Disattiva protezione Gecko QA" : "Attiva protezione Gecko QA");
        });
        root.addView(etp);""")
one(browser,"        var candidate = new GeckoSession();","""        var candidate = new GeckoSession();
        candidate.getSettings().setUseTrackingProtection(false);
        if (candidate.getSettings().getUseTrackingProtection())
            throw new IllegalStateException("Expected session opt-in");
        android.util.Log.i("ADSKILL_ETP", "SESSION_INITIAL_OFF");
        candidate.setContentBlockingDelegate(new ContentBlocking.Delegate() {
            @Override public void onContentBlocked(GeckoSession session, ContentBlocking.BlockEvent event) {
                if ("https://doubleclick.net/etp-pixel-after.png".equals(event.uri)
                        && event.isBlocking() && event.getAntiTrackingCategory() != ContentBlocking.AntiTracking.NONE)
                    android.util.Log.i("ADSKILL_ETP", "NATIVE_BLOCK");
            }
        });""")
