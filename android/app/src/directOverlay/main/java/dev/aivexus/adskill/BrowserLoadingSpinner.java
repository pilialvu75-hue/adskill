package dev.aivexus.adskill;

import android.content.Context;
import android.content.res.ColorStateList;
import android.view.Gravity;
import android.view.View;
import android.widget.Button;
import android.widget.FrameLayout;
import android.widget.ImageButton;
import android.widget.LinearLayout;
import android.widget.ProgressBar;

/** Indeterminate load indicator in the existing reload slot, without changing its action. */
public final class BrowserLoadingSpinner {
    private final View reload;
    private final ProgressBar spinner;
    private final CharSequence glyph;
    private final int imageAlpha;
    private boolean showing;

    public BrowserLoadingSpinner(Context context, LinearLayout row, View reload, String label) {
        this.reload = reload;
        glyph = reload instanceof Button button ? button.getText() : null;
        imageAlpha = reload instanceof ImageButton button ? button.getImageAlpha() : 255;
        int index = row.indexOfChild(reload);
        var slot = reload.getLayoutParams();
        row.removeView(reload);
        var frame = new FrameLayout(context);
        row.addView(frame, index, slot);
        frame.addView(reload, new FrameLayout.LayoutParams(-1, slot.height > 0 ? -1 : -2, Gravity.CENTER));
        spinner = new ProgressBar(context, null, android.R.attr.progressBarStyleSmall);
        spinner.setIndeterminate(true);
        spinner.setIndeterminateTintList(ColorStateList.valueOf(UiPrefs.textColor(context)));
        spinner.setContentDescription(label);
        spinner.setClickable(false);
        spinner.setFocusable(false);
        spinner.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_YES);
        spinner.setVisibility(View.GONE);
        int size = Math.round(24 * context.getResources().getDisplayMetrics().density);
        frame.addView(spinner, new FrameLayout.LayoutParams(size, size, Gravity.CENTER));
    }

    public void show(boolean loading) {
        if (showing == loading) return;
        showing = loading;
        if (reload instanceof Button button) button.setText(loading ? "" : glyph);
        else if (reload instanceof ImageButton button) button.setImageAlpha(loading ? 0 : imageAlpha);
        spinner.setVisibility(loading ? View.VISIBLE : View.GONE);
    }
}
