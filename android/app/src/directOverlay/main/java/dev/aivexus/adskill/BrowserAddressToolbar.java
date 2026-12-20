package dev.aivexus.adskill;

import android.content.Context;
import android.text.InputType;
import android.view.View;
import android.widget.EditText;
import android.widget.LinearLayout;

/** Shared address entry and open action; rendering engines remain separate. */
public final class BrowserAddressToolbar {
    private BrowserAddressToolbar() {}
    public static EditText attach(Context context, LinearLayout tools, Runnable submit) {
        var field = new LinearLayout(context);
        field.setGravity(android.view.Gravity.CENTER_VERTICAL);
        field.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO_EXCLUDE_DESCENDANTS);
        var address = new EditText(context);
        address.setSaveEnabled(false);
        address.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO);
        address.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_VARIATION_URI);
        address.setSingleLine(true);
        String hint = UiPrefs.text(context, "address_hint");
        address.setHint(hint);
        address.setTextSize(16);
        address.setPadding(dp(context, 12), 0, dp(context, 12), 0);
        android.graphics.drawable.GradientDrawable addressBackground =
            new android.graphics.drawable.GradientDrawable();
        boolean dark = UiPrefs.dark(context);
        addressBackground.setColor(dark ? 0xff29374a : 0xfff1f3f5);
        address.setTextColor(dark ? 0xfff5f7fa : 0xff1a2532);
        address.setHintTextColor(dark ? 0xffbac7d5 : 0xff46576b);
        addressBackground.setCornerRadius(dp(context, 24));
        field.setBackground(addressBackground);
        address.setBackground(null);
        address.setContentDescription(hint);
        address.setImeOptions(android.view.inputmethod.EditorInfo.IME_ACTION_GO);
        tools.setPadding(dp(context, 8), dp(context, 4), dp(context, 8), dp(context, 4));
        tools.addView(field, new LinearLayout.LayoutParams(0, dp(context, 48), 1));
        field.addView(address, new LinearLayout.LayoutParams(0, -1, 1));
        address.setOnEditorActionListener((view, action, event) -> {
            if (event != null && (event.getKeyCode() == android.view.KeyEvent.KEYCODE_ENTER
                    || event.getKeyCode() == android.view.KeyEvent.KEYCODE_NUMPAD_ENTER)) {
                if (event.getAction() == android.view.KeyEvent.ACTION_UP && !event.isCanceled())
                    submit.run();
                return true;
            }
            if (action == android.view.inputmethod.EditorInfo.IME_ACTION_GO) {
                submit.run();
                return true;
            }
            return false;
        });
        // Keep the action reachable for accessibility services without a second visible button.
        address.setAccessibilityDelegate(new View.AccessibilityDelegate() {
            @Override
            public void onInitializeAccessibilityNodeInfo(View view, android.view.accessibility.AccessibilityNodeInfo info) {
                super.onInitializeAccessibilityNodeInfo(view, info);
                info.addAction(new android.view.accessibility.AccessibilityNodeInfo.AccessibilityAction(
                        R.id.browser_submit_address, UiPrefs.text(context, "address_go")));
            }

            @Override
            public boolean performAccessibilityAction(View view, int action, android.os.Bundle arguments) {
                if (action == R.id.browser_submit_address && view.isEnabled()) {
                    submit.run();
                    return true;
                }
                return super.performAccessibilityAction(view, action, arguments);
            }
        });
        return address;
    }
    /** Add a full-size, localized toolbar action without stealing URL weight. */
    public static android.widget.ImageButton icon(Context context, LinearLayout row, int drawable,
                                                  String label, Runnable action) {
        var button = new android.widget.ImageButton(context);
        button.setImageResource(drawable);
        button.setImageTintList(android.content.res.ColorStateList.valueOf(UiPrefs.textColor(context)));
        addAction(context, row, button, label, action);
        return button;
    }

    public static android.widget.Button menu(Context context, LinearLayout row, String label, Runnable action) {
        var button = new android.widget.Button(context, null, android.R.attr.borderlessButtonStyle);
        button.setText("⋮");
        button.setTextSize(22);
        button.setTextColor(UiPrefs.textColor(context));
        button.setMinWidth(0);
        button.setMinimumWidth(0);
        button.setPadding(0, 0, 0, 0);
        addAction(context, row, button, label, action);
        return button;
    }

    private static void addAction(Context context, LinearLayout row, View button, String label, Runnable action) {
        var ripple = new android.util.TypedValue();
        if (context.getTheme().resolveAttribute(android.R.attr.selectableItemBackground, ripple, true))
            button.setBackgroundResource(ripple.resourceId);
        button.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO);
        button.setContentDescription(label);
        button.setTooltipText(label);
        button.setOnClickListener(v -> action.run());
        row.addView(button, new LinearLayout.LayoutParams(dp(context, 48), dp(context, 48)));
    }

    private static int dp(Context context, int value) {
        return Math.round(value * context.getResources().getDisplayMetrics().density);
    }
}
