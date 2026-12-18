package dev.aivexus.adskill;

import android.app.Activity;
import android.content.Intent;
import android.net.Uri;
import android.os.Bundle;
import android.widget.Toast;
import java.net.URI;

/** Android's browser-picker entry is separate from the non-exported WebView activity. */
public final class SystemBrowserEntryActivity extends Activity {
    static final String SYSTEM_HTTPS = "dev.aivexus.adskill.action.OPEN_SYSTEM_HTTPS";

    @Override public void onCreate(Bundle state) {
        super.onCreate(state);
        if (state == null) {
            Intent source = getIntent();
            URI target = source != null && Intent.ACTION_VIEW.equals(source.getAction())
                ? InboundBrowserUrl.accepts(source.getDataString()) : null;
            if (target != null) {
                // URI only: never copy flags, headers, referrer, ClipData, grants or extras.
                Intent browser = BrowserRoute.everyday(this);
                if (browser == null) browser = new Intent(this, ProtectedBrowserActivity.class);
                startActivity(browser.setAction(SYSTEM_HTTPS).setData(Uri.parse(target.toASCIIString())));
            } else {
                Toast.makeText(this, "Link non aperto: ADS Kill accetta solo normali indirizzi HTTPS.",
                    Toast.LENGTH_LONG).show();
            }
        }
        finish();
    }
}
