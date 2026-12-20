package dev.aivexus.adskill;

import android.app.Activity;
import android.content.pm.ApplicationInfo;
import android.os.Bundle;
import android.view.View;
import android.widget.Button;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;

/** Explicit two-tap route from browser chrome, not an external entry point. */
public final class QuickUpdateActivity extends Activity {
    private TextView status;
    private Button action;
    private UpdateClient.Release offered;
    private boolean checkOnFirstResume, foreground, checking, downloading, staged;
    private boolean openInstallerWhenForeground;

    @Override public void onCreate(Bundle state) {
        BrowserStart.theme(this);
        super.onCreate(state);
        checkOnFirstResume = state == null;
        var scroll = new ScrollView(this);
        scroll.setFillViewport(true);
        var column = new LinearLayout(this);
        column.setOrientation(LinearLayout.VERTICAL);
        column.setPadding(dp(18), dp(24), dp(18), dp(24));
        scroll.addView(column);
        var title = new TextView(this);
        title.setText(BrowserStart.updateLabel(this));
        title.setTextSize(25);
        title.setAccessibilityHeading(true);
        title.setTextColor(UiPrefs.textColor(this));
        column.addView(title);
        status = new TextView(this);
        status.setTextColor(UiPrefs.secondary(this));
        status.setText(t(debug() ? "debug_no_inplace" : "signed_update_ready"));
        status.setPadding(0, dp(12), 0, dp(12));
        status.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        column.addView(status);
        action = new Button(this);
        action.setText(t("check_updates"));
        action.setAllCaps(false);
        action.setMinHeight(dp(48));
        action.setOnClickListener(v -> {
            if (!foreground || !alive()) return;
            if (staged) UpdateClient.requestInstall(this);
            else beginCheck();
        });
        column.addView(action);
        var back = new Button(this);
        back.setText(t("cancel"));
        back.setAllCaps(false);
        back.setMinHeight(dp(48));
        back.setOnClickListener(v -> finish());
        column.addView(back);
        setContentView(scroll);
        BrowserStart.fit(this, scroll);
    }

    @Override protected void onResume() {
        super.onResume();
        foreground = true;
        if (checkOnFirstResume) {
            checkOnFirstResume = false;
            beginCheck();
        }
        advanceIfVisible();
    }

    @Override protected void onPause() {
        foreground = false;
        super.onPause();
    }

    private boolean debug() {
        return (getApplicationInfo().flags & ApplicationInfo.FLAG_DEBUGGABLE) != 0;
    }
    private boolean alive() { return !isFinishing() && !isDestroyed(); }
    private String t(String key) { return UiPrefs.text(this, key); }
    private int dp(int value) { return Math.round(value * getResources().getDisplayMetrics().density); }
    private void event(StarterDiagnostics.Event value) { NativeStarterPack.record(this, value); }

    private void beginCheck() {
        if (!foreground || !alive() || checking || downloading || staged || offered != null) return;
        event(StarterDiagnostics.Event.UPDATE_CHECK);
        action.setEnabled(false);
        status.setText(t("checking"));
        checking = true;
        UpdateClient.check(this, new UpdateClient.Result() {
            @Override public void ready(UpdateClient.Release release) {
                if (!alive()) return;
                checking = false;
                if (release == null) {
                    event(StarterDiagnostics.Event.UPDATE_CURRENT);
                    retryWith(t("no_updates"));
                    return;
                }
                event(StarterDiagnostics.Event.UPDATE_OFFERED);
                offered = release;
                advanceIfVisible();
            }
            @Override public void error(String message) {
                if (!alive()) return;
                checking = false;
                event(StarterDiagnostics.Event.UPDATE_CHECK_UNAVAILABLE);
                retryWith(message);
            }
        });
    }

    private void advanceIfVisible() {
        if (!foreground || !alive()) return;
        if (offered != null) {
            var release = offered;
            offered = null;
            beginDownload(release);
        }
        if (openInstallerWhenForeground) {
            openInstallerWhenForeground = false;
            // Do not open the system permission screen automatically.
            // If already authorized, still use Android's confirmation UI.
            if (getPackageManager().canRequestPackageInstalls())
                UpdateClient.requestInstall(this);
        }
    }

    private void beginDownload(UpdateClient.Release release) {
        if (!foreground || !alive() || debug()) return;
        downloading = true;
        var version = UiPrefs.format(this, "new_version", release.version());
        status.setText(version + "\n" + t("download_progress"));
        event(StarterDiagnostics.Event.UPDATE_DOWNLOAD);
        UpdateClient.download(this, release, new UpdateClient.DownloadResult() {
            @Override public void ready() {
                if (!alive()) return;
                downloading = false;
                staged = true;
                event(StarterDiagnostics.Event.UPDATE_STAGED);
                status.setText(version + "\n" + t("download_ready"));
                action.setText(t("install"));
                action.setEnabled(true);
                openInstallerWhenForeground = true;
                advanceIfVisible();
            }
            @Override public void error(String message) {
                if (!alive()) return;
                downloading = false;
                event(StarterDiagnostics.Event.UPDATE_DOWNLOAD_FAILED);
                retryWith(message);
            }
        });
    }

    private void retryWith(String message) {
        status.setText(message);
        action.setText(t("check_updates"));
        action.setEnabled(true);
    }
}
