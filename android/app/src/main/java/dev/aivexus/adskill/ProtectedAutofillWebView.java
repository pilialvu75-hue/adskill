package dev.aivexus.adskill;

import android.content.Context;
import android.util.SparseArray;
import android.view.View;
import android.view.ViewStructure;
import android.view.autofill.AutofillValue;
import android.webkit.WebView;
import java.util.function.BooleanSupplier;

/** The OS service owns credentials. Never reads the structure or the values passed to WebView. */
final class ProtectedAutofillWebView extends WebView {
    private BooleanSupplier pageIsEligible = () -> false;

    ProtectedAutofillWebView(Context context) {
        super(context);
        updateAutofillImportance();
    }

    void setAutofillEligibility(BooleanSupplier eligibility) {
        pageIsEligible = eligibility;
        updateAutofillImportance();
    }

    private boolean allowsPlatformAutofill() {
        return pageIsEligible != null && isShown() && pageIsEligible.getAsBoolean();
    }

    void updateAutofillImportance() {
        int importance = allowsPlatformAutofill() ? View.IMPORTANT_FOR_AUTOFILL_YES
            : View.IMPORTANT_FOR_AUTOFILL_NO_EXCLUDE_DESCENDANTS;
        if (getImportantForAutofill() != importance) setImportantForAutofill(importance);
    }

    // The framework can explicitly request even non-important views. Keep the same
    // eligibility check at the WebView boundary, rather than relying on importance alone.
    @Override public void onProvideAutofillVirtualStructure(ViewStructure structure, int flags) {
        if (allowsPlatformAutofill()) super.onProvideAutofillVirtualStructure(structure, flags);
    }

    @Override public void autofill(SparseArray<AutofillValue> values) {
        if (allowsPlatformAutofill()) super.autofill(values);
    }

    @Override public boolean isVisibleToUserForAutofill(int virtualId) {
        return allowsPlatformAutofill() && super.isVisibleToUserForAutofill(virtualId);
    }
}
