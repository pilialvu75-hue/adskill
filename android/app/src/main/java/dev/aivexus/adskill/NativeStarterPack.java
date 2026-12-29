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

    static final int EXPORT_REQUEST = 174;

    static void previewExport(Activity activity, java.util.function.Consumer<String> save) {
        try {
            var info = activity.getPackageManager().getPackageInfo(activity.getPackageName(), 0);
            String report = StarterDiagnostics.exportReport(prefs(activity).getString(HISTORY, ""),
                info.versionName, java.util.UUID.randomUUID().toString());
            new CaptureDialogBuilder(activity)
                .setTitle(UiPrefs.text(activity, "diag_export_title"))
                .setMessage(UiPrefs.text(activity, "diag_export_notice") + "\n\n" + report)
                .setPositiveButton(UiPrefs.text(activity, "diag_export_save"), (dialog, which) -> save.accept(report))
                .setNegativeButton(android.R.string.cancel, null).show();
        } catch (Exception ignored) {
            android.widget.Toast.makeText(activity, UiPrefs.text(activity, "diag_export_failed"), 
                android.widget.Toast.LENGTH_LONG).show();
        }
    }

    static boolean chooseExport(Activity activity) {
        try {
            var intent = new android.content.Intent(android.content.Intent.ACTION_CREATE_DOCUMENT)
                .addCategory(android.content.Intent.CATEGORY_OPENABLE)
                .setType("application/json")
                .putExtra(android.content.Intent.EXTRA_TITLE, "adskill-diagnostics.json");
            activity.startActivityForResult(intent, EXPORT_REQUEST);
            return true;
        } catch (RuntimeException ignored) {
            android.widget.Toast.makeText(activity, UiPrefs.text(activity, "diag_export_failed"), 
                android.widget.Toast.LENGTH_LONG).show();
            return false;
        }
    }

    static void saveExport(Activity activity, int result, android.content.Intent data, String report) {
        if (result != Activity.RESULT_OK) return;
        if (data == null || data.getData() == null || report == null) {
            android.widget.Toast.makeText(activity, UiPrefs.text(activity, "diag_export_failed"),
                android.widget.Toast.LENGTH_LONG).show();
            return;
        }
        try (var output = activity.getContentResolver().openOutputStream(data.getData(), "wt")) {
            if (output == null) throw new java.io.IOException("No export stream");
            output.write(report.getBytes(java.nio.charset.StandardCharsets.UTF_8));
            output.flush();
        } catch (Exception ignored) {
            android.widget.Toast.makeText(activity, UiPrefs.text(activity, "diag_export_failed"), 
                android.widget.Toast.LENGTH_LONG).show();
            return;
        }
        android.widget.Toast.makeText(activity, UiPrefs.text(activity, "diag_export_saved"), 
            android.widget.Toast.LENGTH_LONG).show();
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
