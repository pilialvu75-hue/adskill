package dev.aivexus.adskill;

import android.content.Context;
import android.text.Editable;
import android.text.TextWatcher;
import android.view.View;
import android.view.inputmethod.InputMethodManager;
import android.widget.Button;
import android.widget.EditText;
import android.widget.LinearLayout;
import java.util.function.BooleanSupplier;

/** Edits only the address field. It never submits, loads, or changes the tab. */
public final class AddressClearControl {
    private final EditText address;
    private final Button clear;
    private final BooleanSupplier allowed;

    private AddressClearControl(LinearLayout row, EditText address, BooleanSupplier allowed) {
        this.address = address;
        this.allowed = allowed;
        var context = address.getContext();
        clear = new Button(context, null, android.R.attr.borderlessButtonStyle);
        clear.setText("×");
        clear.setTextSize(20);
        clear.setAllCaps(false);
        clear.setMinimumWidth(0);
        clear.setMinWidth(0);
        clear.setPadding(0, 0, 0, 0);
        clear.setContentDescription(UiPrefs.text(context, "address_clear"));
        int touch = Math.round(context.getResources().getDisplayMetrics().density * 48);
        row.addView(clear, row.indexOfChild(address) + 1, new LinearLayout.LayoutParams(touch, touch));
        clear.setOnClickListener(v -> {
            if (!allowed.getAsBoolean() || !address.isEnabled() || address.length() == 0) return;
            address.requestFocus();
            address.setText("");
            var input = context.getSystemService(InputMethodManager.class);
            if (input != null) input.showSoftInput(address, InputMethodManager.SHOW_IMPLICIT);
        });
        address.addTextChangedListener(new TextWatcher() {
            @Override public void beforeTextChanged(CharSequence value, int start, int count, int after) {}
            @Override public void onTextChanged(CharSequence value, int start, int before, int count) { refresh(); }
            @Override public void afterTextChanged(Editable value) {}
        });
        refresh();
    }

    public static AddressClearControl attach(LinearLayout row, EditText address, BooleanSupplier allowed) {
        var parent = address.getParent();
        // Direct browser engines share a nested address pill; legacy callers use the row itself.
        if (parent instanceof LinearLayout field && (field == row || field.getParent() == row))
            return new AddressClearControl(field, address, allowed);
        throw new IllegalArgumentException("Address is not attached to its toolbar");
    }

    public void refresh() {
        boolean enabled = allowed.getAsBoolean() && address.isEnabled() && address.length() != 0;
        clear.setVisibility(enabled ? View.VISIBLE : View.GONE);
        clear.setEnabled(enabled);
    }
}
