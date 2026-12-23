package dev.aivexus.geckoprobe;

import android.app.Activity;
import android.app.Dialog;
import android.graphics.Color;
import android.graphics.Typeface;
import android.graphics.drawable.ColorDrawable;
import android.graphics.drawable.GradientDrawable;
import android.view.Gravity;
import android.view.View;
import android.view.Window;
import android.widget.Button;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;

/** System-dismissable sheet; only the quick-action footer is outside the scroll area. */
final class EverydayMenuSheet {
    private final Activity activity;
    private final Dialog dialog;
    private final LinearLayout panel, rows, footer;
    private final ScrollView scroll;

    EverydayMenuSheet(Activity activity) {
        this.activity = activity;
        dialog = new Dialog(activity);
        dialog.requestWindowFeature(Window.FEATURE_NO_TITLE);
        dialog.setCanceledOnTouchOutside(true);
        panel = column();
        panel.setPadding(dp(12), dp(8), dp(12), dp(8));
        var bg = new GradientDrawable();
        bg.setColor(color(Color.rgb(32, 33, 36), Color.rgb(246, 248, 252)));
        bg.setCornerRadius(dp(20));
        panel.setBackground(bg);
        scroll = new ScrollView(activity);
        scroll.setFillViewport(false);
        rows = column();
        scroll.addView(rows);
        panel.addView(scroll, new LinearLayout.LayoutParams(-1, 0, 1));
        footer = column();
        panel.addView(footer, new LinearLayout.LayoutParams(-1, -2));
        dialog.setContentView(panel);
    }

    void heading(String label) {
        var heading = new TextView(activity);
        heading.setText(label);
        heading.setTextColor(color(Color.rgb(195, 206, 225), Color.rgb(57, 75, 100)));
        heading.setTextSize(14);
        heading.setTypeface(null, Typeface.BOLD);
        if (android.os.Build.VERSION.SDK_INT >= 28) heading.setAccessibilityHeading(true);
        heading.setPadding(dp(12), dp(12), dp(12), dp(4));
        rows.addView(heading, new LinearLayout.LayoutParams(-1, -2));
    }

    void item(String icon, String label, boolean enabled, Runnable route) {
        var button = button(label, enabled, route);
        var mark = new TextView(activity);
        mark.setText(icon);
        mark.setTextSize(18);
        mark.setTextColor(color(Color.WHITE, Color.rgb(30, 49, 72)));
        mark.setGravity(Gravity.CENTER);
        mark.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);
        var line = new LinearLayout(activity);
        line.setGravity(Gravity.CENTER_VERTICAL);
        line.addView(mark, new LinearLayout.LayoutParams(dp(36), -2));
        line.addView(button, new LinearLayout.LayoutParams(0, -2, 1));
        rows.addView(line, new LinearLayout.LayoutParams(-1, -2));
    }

    void quick(String label, boolean enabled, Runnable route) {
        footer.addView(button(label, enabled, route), new LinearLayout.LayoutParams(-1, -2));
    }

    void show() {
        var frame = new android.graphics.Rect();
        activity.getWindow().getDecorView().getWindowVisibleDisplayFrame(frame);
        dev.aivexus.adskill.ScreenshotProtection.apply(dialog.getWindow(),
                dev.aivexus.adskill.ScreenshotProtection.suspended()
                        && (activity.getWindow().getAttributes().flags & android.view.WindowManager.LayoutParams.FLAG_SECURE) != 0);
        dialog.show();
        var window = dialog.getWindow();
        if (window == null) return;
        window.setBackgroundDrawable(new ColorDrawable(Color.TRANSPARENT));
        window.setGravity(Gravity.BOTTOM | Gravity.CENTER_HORIZONTAL);
        int width = Math.max(dp(1), Math.min(dp(460), frame.width() - dp(12)));
        int limit = Math.max(dp(1), Math.min(dp(480), frame.height() * 2 / 3));
        int contentWidth = Math.max(1, width - panel.getPaddingLeft() - panel.getPaddingRight());
        int exactWidth = View.MeasureSpec.makeMeasureSpec(contentWidth, View.MeasureSpec.EXACTLY);
        int unconstrained = View.MeasureSpec.makeMeasureSpec(0, View.MeasureSpec.UNSPECIFIED);
        rows.measure(exactWidth, unconstrained);
        footer.measure(exactWidth, unconstrained);
        int natural = rows.getMeasuredHeight() + footer.getMeasuredHeight()
                + panel.getPaddingTop() + panel.getPaddingBottom();
        window.setLayout(width, Math.max(dp(1), Math.min(limit, natural)));
    }

    private Button button(String label, boolean enabled, Runnable route) {
        var button = new Button(activity, null, android.R.attr.borderlessButtonStyle);
        button.setText(label);
        button.setTextColor(enabled ? color(Color.WHITE, Color.rgb(30, 49, 72))
                : color(Color.rgb(155, 155, 155), Color.rgb(92, 102, 117)));
        button.setTextSize(16);
        button.setAllCaps(false);
        button.setGravity(Gravity.START | Gravity.CENTER_VERTICAL);
        button.setSingleLine(false);
        button.setMinHeight(dp(48));
        button.setPadding(dp(12), dp(6), dp(12), dp(6));
        button.setEnabled(enabled);
        button.setOnClickListener(v -> { dialog.dismiss(); route.run(); });
        return button;
    }

    private LinearLayout column() {
        var column = new LinearLayout(activity);
        column.setOrientation(LinearLayout.VERTICAL);
        return column;
    }

    private int color(int dark, int light) {
        return dev.aivexus.adskill.BrowserStart.dark(activity) ? dark : light;
    }

    private int dp(int value) {
        return Math.round(value * activity.getResources().getDisplayMetrics().density);
    }
}
