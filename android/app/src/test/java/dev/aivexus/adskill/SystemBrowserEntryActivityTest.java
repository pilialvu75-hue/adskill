package dev.aivexus.adskill;

import static org.junit.Assert.*;
import android.content.ClipData;
import android.content.Intent;
import android.net.Uri;
import org.junit.Test;
import org.junit.runner.RunWith;
import org.robolectric.Robolectric;
import org.robolectric.RobolectricTestRunner;
import org.robolectric.Shadows;
import org.robolectric.annotation.Config;

@RunWith(RobolectricTestRunner.class)
@Config(sdk = 34)
public final class SystemBrowserEntryActivityTest {
    @Test public void visibleHttpsLinkForwardsOnlyItsUri() {
        String url = "https://example.test/a%2Fb?q=a%26b#visible";
        var incoming = new Intent(Intent.ACTION_VIEW, Uri.parse(url))
            .putExtra("arbitrary", "ignored")
            .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
        incoming.setClipData(ClipData.newPlainText("untrusted", "ignored"));
        try (var controller = Robolectric.buildActivity(SystemBrowserEntryActivity.class, incoming).setup()) {
            var activity = controller.get();
            assertTrue(activity.isFinishing());
            Intent outgoing = Shadows.shadowOf(activity).getNextStartedActivity();
            assertNotNull(outgoing);
            assertEquals(ProtectedBrowserActivity.class.getName(), outgoing.getComponent().getClassName());
            assertEquals(SystemBrowserEntryActivity.SYSTEM_HTTPS, outgoing.getAction());
            assertEquals(url, outgoing.getDataString());
            assertNull(outgoing.getExtras());
            assertNull(outgoing.getClipData());
            assertEquals(0, outgoing.getFlags() & Intent.FLAG_GRANT_READ_URI_PERMISSION);
        }
    }

    @Test public void otherSchemesAndTorNamesDoNotReachWebView() {
        for (String url : new String[] {
            "http://example.test/", "content://example.test/a", "https://secret.ONION/",
            "https://good.test@evil.test/", "https://example.test:0/",
        }) {
            var incoming = new Intent(Intent.ACTION_VIEW, Uri.parse(url));
            try (var controller = Robolectric.buildActivity(SystemBrowserEntryActivity.class, incoming).setup()) {
                assertNull(Shadows.shadowOf(controller.get()).getNextStartedActivity());
            }
        }
        assertNull(InboundBrowserUrl.accepts("https://example.test/" + "a".repeat(9000)));
        assertNotNull(InboundBrowserUrl.accepts("https://not-onion.test/"));
    }
}
