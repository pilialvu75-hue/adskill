package dev.aivexus.adskill;

import android.app.Activity;
import android.content.Context;
import android.content.Intent;
import android.os.Build;
import android.view.View;
import android.view.WindowInsets;

/** Local launcher, settings and window chrome. Does not change the browser role. */
public final class BrowserStart {
    private BrowserStart() {}

    public static boolean dark(Context context) { return UiPrefs.dark(context); }
    public static String language(Context context) { return UiPrefs.language(context); }

    private static final String EVERYDAY_AUTOFILL = "everyday_android_autofill";

    public static boolean everydayAutofill(Context context) {
        return UiPrefs.preferences(context).getBoolean(EVERYDAY_AUTOFILL, false);
    }

    public static void setEverydayAutofill(Context context, boolean enabled) {
        UiPrefs.preferences(context).edit().putBoolean(EVERYDAY_AUTOFILL, enabled).apply();
    }

    static final String FROM_BROWSER = "dev.aivexus.adskill.FROM_BROWSER_SETTINGS";

    static boolean isLauncher(Intent intent) {
        return intent != null && Intent.ACTION_MAIN.equals(intent.getAction())
                && intent.hasCategory(Intent.CATEGORY_LAUNCHER) && intent.getData() == null;
    }

    static void open(Activity activity, Intent everyday) {
        if (everyday != null) {
            try {
                activity.startActivity(everyday.addFlags(Intent.FLAG_ACTIVITY_REORDER_TO_FRONT));
                return;
            } catch (android.content.ActivityNotFoundException missing) {
                // A missing feature component falls back to the installed classic browser.
            }
        }
        activity.startActivity(new Intent(activity, ProtectedBrowserActivity.class)
                .addFlags(Intent.FLAG_ACTIVITY_REORDER_TO_FRONT));
    }

    public static void settings(Activity activity) {
        // No launcher category: this opens the existing settings/dashboard, not a new browser.
        activity.startActivity(new Intent(activity, MainActivity.class).putExtra(FROM_BROWSER, true));
    }

    public static void update(Activity activity) {
        activity.startActivity(new Intent(activity, QuickUpdateActivity.class));
    }

    public static String updateLabel(Context context) {
        return switch (language(context)) {
            case "it" -> "Aggiorna";
            case "fr" -> "Mettre à jour";
            case "es" -> "Actualizar";
            default -> "Update";
        };
    }

    public static String settingsLabel(Context context) {
        return switch (language(context)) {
            case "it" -> "Impostazioni";
            case "fr" -> "Paramètres";
            case "es" -> "Ajustes";
            default -> "Settings";
        };
    }

    public static void theme(Activity activity) {
        activity.setTheme(UiPrefs.dark(activity) ? android.R.style.Theme_Material_NoActionBar
                : android.R.style.Theme_Material_Light_NoActionBar);
    }

    public static void fit(Activity activity, View root) {
        if (Build.VERSION.SDK_INT < 30) return;
        var window = activity.getWindow();
        window.setDecorFitsSystemWindows(false);
        window.setStatusBarColor(UiPrefs.background(activity));
        window.setNavigationBarColor(UiPrefs.background(activity));
        var controller = window.getInsetsController();
        if (controller != null) {
            int light = android.view.WindowInsetsController.APPEARANCE_LIGHT_STATUS_BARS
                    | android.view.WindowInsetsController.APPEARANCE_LIGHT_NAVIGATION_BARS;
            controller.setSystemBarsAppearance(UiPrefs.dark(activity) ? 0 : light, light);
        }
        root.setBackgroundColor(UiPrefs.background(activity));
        int left = root.getPaddingLeft(), top = root.getPaddingTop();
        int right = root.getPaddingRight(), bottom = root.getPaddingBottom();
        root.setOnApplyWindowInsetsListener((view, insets) -> {
            var protectedArea = insets.getInsets(WindowInsets.Type.systemBars()
                    | WindowInsets.Type.displayCutout() | WindowInsets.Type.ime());
            view.setPadding(left + protectedArea.left, top + protectedArea.top,
                    right + protectedArea.right, bottom + protectedArea.bottom);
            return WindowInsets.CONSUMED;
        });
        root.requestApplyInsets();
    }
}
