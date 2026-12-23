package dev.aivexus.adskill;

import android.app.Activity;
import android.app.ActivityManager;
import android.app.AlertDialog;
import android.app.ApplicationExitInfo;
import android.content.Context;
import android.content.SharedPreferences;
import android.os.Build;
import android.os.Debug;
import android.os.StatFs;

import java.text.DateFormat;
import java.util.Date;
import java.util.Locale;
import java.util.concurrent.atomic.AtomicBoolean;

final class NativeStarterPack {
    private static final String HISTORY = "safe_events_v1";
    private static final AtomicBoolean STARTED = new AtomicBoolean();
    private NativeStarterPack() {}

    private static SharedPreferences prefs(Context context) {
        return context.getSharedPreferences("adskill_starter_diagnostics", Context.MODE_PRIVATE);
    }

    static void start(Context context) {
        if (STARTED.compareAndSet(false, true)) record(context, StarterDiagnostics.Event.APP_STARTED);
    }

    static synchronized void record(Context context, StarterDiagnostics.Event event) {
        var data = prefs(context);
        data.edit().putString(HISTORY, StarterDiagnostics.append(
            data.getString(HISTORY, ""), event, System.currentTimeMillis())).apply();
    }

    static void show(Activity activity, String installedVersion) {
        var snapshot = new StringBuilder(installedVersion).append("\nAndroid ")
            .append(Build.VERSION.SDK_INT).append(" · ").append(AdsVpnService.active ? "VPN ON" : "VPN OFF");
        var manager = activity.getSystemService(ActivityManager.class);
        if (manager != null) {
            var mem = new ActivityManager.MemoryInfo();
            manager.getMemoryInfo(mem);
            snapshot.append(String.format(Locale.ROOT, "\nRAM: %d / %d MiB",
                mem.availMem / 1048576L, mem.totalMem / 1048576L));
        }
        snapshot.append("\nHeap Java: ")
            .append((Runtime.getRuntime().totalMemory() - Runtime.getRuntime().freeMemory()) / 1048576L)
            .append(" MiB · Heap native: ").append(Debug.getNativeHeapAllocatedSize() / 1048576L)
            .append(" MiB");
        try {
            long available = new StatFs(activity.getFilesDir().getPath()).getAvailableBytes() / 1048576L;
            snapshot.append("\n").append(UiPrefs.text(activity, "diag_storage")).append(": ")
                .append(available).append(" MiB");
        } catch (RuntimeException ignored) { }

        var clock = DateFormat.getDateTimeInstance(DateFormat.SHORT, DateFormat.SHORT);
        snapshot.append("\n\n").append(UiPrefs.text(activity, "diag_events"));
        var history = StarterDiagnostics.read(prefs(activity).getString(HISTORY, ""));
        for (int i = history.size() - 1; i >= 0 && i >= history.size() - 16; i--) {
            var entry = history.get(i);
            snapshot.append("\n").append(clock.format(new Date(entry.minute() * 60000L)))
                .append(" · ").append(entry.event().name());
        }
        if (Build.VERSION.SDK_INT >= 30 && manager != null) {
            snapshot.append("\n\n").append(UiPrefs.text(activity, "diag_exit_history"));
            try {
                for (var exit : manager.getHistoricalProcessExitReasons(activity.getPackageName(), 0, 3)) {
                    snapshot.append("\n").append(clock.format(new Date(exit.getTimestamp())))
                        .append(" · ").append(safeReason(exit.getReason()));
                }
            } catch (RuntimeException ignored) { }
        }
        new CaptureDialogBuilder(activity)
            .setTitle(UiPrefs.text(activity, "diag_title"))
            .setMessage(snapshot.toString())
            .setPositiveButton(android.R.string.ok, null).show();
    }

    private static String safeReason(int reason) {
        return switch (reason) {
            case ApplicationExitInfo.REASON_CRASH, ApplicationExitInfo.REASON_CRASH_NATIVE -> "CRASH";
            case ApplicationExitInfo.REASON_ANR -> "ANR";
            case ApplicationExitInfo.REASON_LOW_MEMORY -> "LOW_MEMORY";
            case ApplicationExitInfo.REASON_USER_REQUESTED -> "USER_REQUESTED";
            default -> "OTHER";
        };
    }
}
