package dev.aivexus.adskill;

import static org.junit.Assert.*;
import static org.robolectric.Shadows.shadowOf;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.ClipData;
import android.content.ClipboardManager;
import android.content.Context;
import android.content.Intent;
import android.os.Looper;
import android.view.View;
import android.view.ViewGroup;
import android.widget.Button;
import android.widget.EditText;
import android.widget.ListView;
import java.util.ArrayList;
import java.util.List;
import java.util.Locale;
import java.util.concurrent.TimeUnit;
import org.junit.Test;
import org.junit.runner.RunWith;
import org.robolectric.Robolectric;
import org.robolectric.RobolectricTestRunner;
import org.robolectric.RuntimeEnvironment;
import org.robolectric.annotation.Config;
import org.robolectric.annotation.SQLiteMode;
import org.robolectric.shadows.ShadowAlertDialog;

@RunWith(RobolectricTestRunner.class)
@Config(sdk = 34)
@SQLiteMode(SQLiteMode.Mode.NATIVE)
public class SavedLinksTest {
    @Test public void migratesAllLegacyLinksAndKeepsPagingSearchingAfterRestart() {
        Context app = RuntimeEnvironment.getApplication();
        app.deleteDatabase("saved_links.db");
        var prefs = app.getSharedPreferences("protected_browser", Context.MODE_PRIVATE);
        List<String> legacy = new ArrayList<>();
        for (int i = 0; i < 83; i++) {
            legacy.add(String.format(Locale.ROOT, "https://example.org/chapter/%02d?q=a%%2Bb#part", i));
        }
        String payload = String.join("\n", legacy) + "\nfile:///bad\n" + legacy.get(0);
        prefs.edit().putString("saved_links", payload).commit();
        SavedLinkDatabase db = new SavedLinkDatabase(app);
        try {
            var first = db.page("", 0);
            assertEquals(50, first.links.size());
            assertEquals(legacy.get(0), first.links.get(0).url);
            assertTrue(first.hasNext);
            var second = db.page("", first.links.get(49).id);
            assertEquals(33, second.links.size());
            assertEquals(legacy.get(82), second.links.get(32).url);
            assertFalse(second.hasNext);
            assertEquals(SavedLinkDatabase.SaveResult.DUPLICATE, db.save(legacy.get(82)));
            assertEquals(SavedLinkDatabase.SaveResult.SAVED, db.save("https://books.example/new?tag=100%25#end"));
            assertEquals(1, db.page("100%", 0).links.size());
            assertEquals(0, db.page("chapter/_", 0).links.size());
            assertTrue(db.delete(first.links.get(0).id));
            assertFalse(prefs.contains("saved_links"));
        } finally {
            db.close();
        }
        // Model a crash before preference cleanup persisted: the marker prevents reimport and resurrection.
        prefs.edit().putString("saved_links", payload).commit();
        db = new SavedLinkDatabase(app);
        try {
            assertEquals("https://books.example/new?tag=100%25#end",
                    db.page("BOOKS.EXAMPLE", 0).links.get(0).url);
            assertTrue(db.page("/chapter/00?", 0).links.isEmpty());
            assertEquals(legacy.get(82), db.page("/chapter/82?", 0).links.get(0).url);
        } finally {
            db.close();
        }
    }

    @Test public void readerCopyMenuSearchExplicitOpenAndDelete() throws Exception {
        Context app = RuntimeEnvironment.getApplication();
        app.deleteDatabase("saved_links.db");
        String url = "https://books.example/reader/ch%201?x=1#end";
        try (var browser = Robolectric.buildActivity(ProtectedBrowserActivity.class).setup()) {
            ProtectedBrowserActivity reader = browser.get();
            app.getSystemService(ClipboardManager.class).setPrimaryClip(ClipData.newPlainText("copied", url));
            button(reader, "Salva link copiato").performClick();
            drainIo();
            assertNull(shadowOf(reader).getNextStartedActivity());
            button(reader, "Link salvati").performClick();
            Intent menuIntent = shadowOf(reader).getNextStartedActivityForResult().intent;
            assertEquals(SavedLinksActivity.class.getName(), menuIntent.getComponent().getClassName());
            // Robolectric also enqueues startActivityForResult in its shared launch queue.
            shadowOf(reader).getNextStartedActivity();
        }
        try (var controller = Robolectric.buildActivity(SavedLinksActivity.class).setup()) {
            SavedLinksActivity menu = controller.get();
            drainIo();
            ListView list = find(menu.getWindow().getDecorView(), ListView.class, null);
            assertEquals(1, list.getCount());
            assertEquals(url, list.getItemAtPosition(0).toString());
            EditText search = find(menu.getWindow().getDecorView(), EditText.class, null);
            search.setText("unrelated");
            shadowOf(Looper.getMainLooper()).idleFor(250, TimeUnit.MILLISECONDS);
            drainIo();
            assertEquals(0, list.getCount());
            search.setText("BOOKS.EXAMPLE");
            shadowOf(Looper.getMainLooper()).idleFor(250, TimeUnit.MILLISECONDS);
            drainIo();
            assertEquals(1, list.getCount());
            list.performItemClick(null, 0, 0);
            AlertDialog actions = ShadowAlertDialog.getLatestAlertDialog();
            assertNull(shadowOf(menu).getNextStartedActivity());
            press(actions, AlertDialog.BUTTON_POSITIVE);
            Intent reopened = shadowOf(menu).getNextStartedActivity();
            assertEquals(ProtectedBrowserActivity.class.getName(), reopened.getComponent().getClassName());
            assertEquals(url, reopened.getStringExtra(SavedLinksActivity.LINK));

            list.performItemClick(null, 0, 0);
            press(ShadowAlertDialog.getLatestAlertDialog(), AlertDialog.BUTTON_NEUTRAL);
            press(ShadowAlertDialog.getLatestAlertDialog(), AlertDialog.BUTTON_POSITIVE);
            drainIo();
            drainIo();
            assertEquals(0, list.getCount());
        }
    }

    private static void press(AlertDialog dialog, int action) {
        dialog.getButton(action).performClick();
        shadowOf(Looper.getMainLooper()).idle();
    }

    private static Button button(Activity activity, String text) {
        return find(activity.getWindow().getDecorView(), Button.class, text);
    }

    private static <T extends View> T find(View view, Class<T> type, String buttonText) {
        if (type.isInstance(view) && (buttonText == null
                || ((Button)view).getText().toString().equals(buttonText))) return type.cast(view);
        if (view instanceof ViewGroup group) {
            for (int i = 0; i < group.getChildCount(); i++) {
                T match = find(group.getChildAt(i), type, buttonText);
                if (match != null) return match;
            }
        }
        return null;
    }

    private static void drainIo() throws Exception {
        SavedLinkDatabase.IO.submit(() -> {}).get(15, TimeUnit.SECONDS);
        shadowOf(Looper.getMainLooper()).idle();
    }
}
