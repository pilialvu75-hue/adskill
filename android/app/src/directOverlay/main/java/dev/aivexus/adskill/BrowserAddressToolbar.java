package dev.aivexus.adskill;

import android.content.Context;
import android.text.InputType;
import android.view.View;
import android.widget.Button;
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
        var go = new Button(context, null, android.R.attr.borderlessButtonStyle);
        go.setText("→");
        go.setTextSize(18);
        go.setMinWidth(0);
        go.setMinimumWidth(0);
        go.setPadding(0, 0, 0, 0);
        var ripple = new android.util.TypedValue();
        if (context.getTheme().resolveAttribute(android.R.attr.selectableItemBackground, ripple, true))
            go.setBackgroundResource(ripple.resourceId);
        String open = UiPrefs.text(context, "address_go");
        go.setContentDescription(open);
        go.setTooltipText(open);
        go.setOnClickListener(v -> submit.run());
        field.addView(go, new LinearLayout.LayoutParams(dp(context, 48), dp(context, 48)));
        return address;
    }
    private static int dp(Context context, int value) {
        return Math.round(value * context.getResources().getDisplayMetrics().density);
    }
}
