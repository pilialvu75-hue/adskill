package dev.aivexus.adskill;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.Context;
import android.content.ContextWrapper;
import android.view.WindowManager;

/** Native app-owned dialogs follow the currently visible capture policy, not WebView content. */
public final class CaptureDialogBuilder extends AlertDialog.Builder {
    private final Context host;
    public CaptureDialogBuilder(Context context) {
        super(context);
        host = context;
    }
    private Activity activity() {
        Context c = host;
        while (c instanceof ContextWrapper) {
            if (c instanceof Activity) return (Activity)c;
            Context next = ((ContextWrapper)c).getBaseContext();
            if (next == c) break;
            c = next;
        }
        return null;
    }
    @Override public AlertDialog create() {
        AlertDialog dialog = super.create();
        Activity owner = activity();
        boolean mandatory = owner == null || (ScreenshotProtection.suspended()
                && (owner.getWindow().getAttributes().flags & WindowManager.LayoutParams.FLAG_SECURE) != 0);
        ScreenshotProtection.apply(dialog.getWindow(), mandatory);
        return dialog;
    }
    @Override public AlertDialog show() {
        AlertDialog dialog = create();
        dialog.show();
        return dialog;
    }
}
