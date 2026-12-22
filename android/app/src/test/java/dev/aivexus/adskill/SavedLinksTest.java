package dev.aivexus.adskill;

import static org.junit.Assert.*;
import static org.robolectric.Shadows.shadowOf;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.ClipData;
import android.content.ClipboardManager;
import android.content.Context;
import android.content.Intent;
import android.database.sqlite.SQLiteDatabase;
import android.os.Looper;
import android.view.View;
import android.view.ViewGroup;
import android.widget.Button;
import android.widget.EditText;
import android.widget.ListView;
import android.widget.TextView;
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
import org.robolectric.shadows.ShadowPopupMenu;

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

    @Test public void upgradesV1WithoutChangingUrlAndPersistsRenamesAcrossRestart() {
        Context app = RuntimeEnvironment.getApplication();
        app.deleteDatabase("saved_links.db");
        String url = "https://books.example/old%20chapter?q=1#last";
        try (SQLiteDatabase v1 = app.openOrCreateDatabase("saved_links.db", Context.MODE_PRIVATE, null)) {
            v1.execSQL("CREATE TABLE bookmarks(id INTEGER PRIMARY KEY AUTOINCREMENT, url TEXT NOT NULL UNIQUE)");
            v1.execSQL("CREATE TABLE migrations(name TEXT PRIMARY KEY NOT NULL)");
            v1.execSQL("INSERT INTO bookmarks(id, url) VALUES(7, ?)", new String[] {url});
            v1.execSQL("INSERT INTO migrations(name) VALUES('legacy_preferences')");
            v1.setVersion(1);
        }
        try (SavedLinkDatabase db = new SavedLinkDatabase(app)) {
            var old = db.page("", 0).links.get(0);
            assertEquals(7, old.id);
            assertEquals(url, old.label());
            assertEquals("", old.title);
            assertTrue(db.rename(old.id, "  Épisode – Città  "));
            assertEquals(SavedLinkDatabase.SaveResult.DUPLICATE, db.save(url));
            assertEquals(1, db.page("BOOKS.EXAMPLE", 0).links.size());
        }
        try (SavedLinkDatabase db = new SavedLinkDatabase(app)) {
            var renamed = db.page("EPISODE – CITTA", 0).links.get(0);
            assertEquals("Épisode – Città", renamed.title);
            assertEquals(url, renamed.url);
            assertTrue(db.rename(renamed.id, "  "));
            assertTrue(db.page("episode", 0).links.isEmpty());
            assertEquals(url, db.page("old%20chapter", 0).links.get(0).label());
            assertFalse(db.rename(1000, "Inesistente"));
        }
    }


    @Test public void oldChapterFavoriteIsExactAndUniqueOptInSeriesWithoutOriginAlias() {
        Context app = RuntimeEnvironment.getApplication();
        app.deleteDatabase("saved_links.db");
        var prefs = app.getSharedPreferences("protected_browser", Context.MODE_PRIVATE);
        String root = "https://manhuaplus.com/";
        String base = root + "manga/legacy-reading-series/chapter-";
        String original = base + "540.6/", current = base + "541.6/";
        prefs.edit().putString("saved_links", original + "\n" + root).commit();
        try (SavedLinkDatabase db = new SavedLinkDatabase(app)) {
            var resume = new FavoriteResume(app);
            var migrated = db.exact(original);
            assertNotNull(migrated);
            assertEquals(original, db.forPage(original, root, resume).url);
            assertNull(db.forPage(current, root, resume)); // root is not the selected series
            resume.enableOrReset(migrated.id, original);
            assertEquals(migrated.id, db.forPage(current, root, resume).id);
            assertEquals(original, db.exact(original).url);
            assertNull(db.forPage(current + "?token=synthetic", root, resume));
            assertNull(db.forPage(current.replace("legacy-reading-series", "other-reading-series"), root, resume));
            assertNull(db.forPage(current.replace("manhuaplus.com", "unrelated.example.org"), root, resume));
            assertEquals(SavedLinkDatabase.SaveResult.SAVED, db.save(base + "539/"));
            var second = db.exact(base + "539/");
            resume.enableOrReset(second.id, second.url);
            assertNull(db.forPage(current, root, resume)); // never choose between two enabled favorites
            assertEquals(migrated.id, db.forPage(original, root, resume).id); // exact still wins
            resume.disable(second.id);
            assertEquals(migrated.id, db.forPage(current, root, resume).id);
            resume.disable(migrated.id);
            assertNull(db.forPage(current, root, resume));
            assertEquals(root, db.forPage(root + "public-news/", root, resume).url);
            assertFalse(prefs.contains("saved_links"));
        }
    }

    @Test public void readerCopyMenuSearchExplicitOpenAndDelete() throws Exception {
        Context app = RuntimeEnvironment.getApplication();
        app.deleteDatabase("saved_links.db");
        String url = "https://books.example/reader/ch%201?x=1#end";
        try (var browser = Robolectric.buildActivity(ProtectedBrowserActivity.class).setup()) {
            ProtectedBrowserActivity reader = browser.get();
            app.getSystemService(ClipboardManager.class).setPrimaryClip(ClipData.newPlainText("copied", url));
            tapReaderMenu(reader, "Salva link copiato");
            drainIo();
            assertNull(shadowOf(reader).getNextStartedActivity());
            tapReaderMenu(reader, "Link salvati");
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
            chooseAction(list, 1);
            AlertDialog rename = ShadowAlertDialog.getLatestAlertDialog();
            EditText name = find(rename.getWindow().getDecorView(), EditText.class, null);
            name.setText("Épisode dei fumetti");
            press(rename, AlertDialog.BUTTON_POSITIVE);
            drainIo();
            drainIo();
            search.setText("EPISODE");
            shadowOf(Looper.getMainLooper()).idleFor(250, TimeUnit.MILLISECONDS);
            drainIo();
            assertEquals(1, list.getCount());
            View row = list.getAdapter().getView(0, null, list);
            assertEquals("Épisode dei fumetti", ((TextView)row.findViewById(android.R.id.text1)).getText().toString());
            assertEquals(url, ((TextView)row.findViewById(android.R.id.text2)).getText().toString());
            assertNull(shadowOf(menu).getNextStartedActivity());
            chooseAction(list, 0);
            Intent reopened = shadowOf(menu).getNextStartedActivity();
            assertEquals(ProtectedBrowserActivity.class.getName(), reopened.getComponent().getClassName());
            assertEquals(url, reopened.getStringExtra(SavedLinksActivity.LINK));

            chooseAction(list, 2);
            press(ShadowAlertDialog.getLatestAlertDialog(), AlertDialog.BUTTON_POSITIVE);
            drainIo();
            drainIo();
            assertEquals(0, list.getCount());
        }
    }

    private static void chooseAction(ListView list, int action) {
        list.performItemClick(null, 0, 0);
        ShadowAlertDialog.getLatestAlertDialog().getListView().performItemClick(null, action, 0);
        shadowOf(Looper.getMainLooper()).idle();
    }

    private static void press(AlertDialog dialog, int action) {
        dialog.getButton(action).performClick();
        shadowOf(Looper.getMainLooper()).idle();
    }

    private static void tapReaderMenu(Activity activity, String label) {
        button(activity, "Menu del browser").performClick();
        var popup = ShadowPopupMenu.getLatestPopupMenu();
        assertNotNull(popup);
        assertTrue("Missing browser menu action: " + label,
            ProtectedBrowserTabsTest.invokeMenuAction(popup.getMenu(), label));
        popup.dismiss();
    }

    private static Button button(Activity activity, String text) {
        return find(activity.getWindow().getDecorView(), Button.class, text);
    }

    private static <T extends View> T find(View view, Class<T> type, String buttonText) {
        if (type.isInstance(view) && (buttonText == null
                || ((Button)view).getText().toString().equals(buttonText)
                || (view.getContentDescription() != null && buttonText.contentEquals(view.getContentDescription())))) return type.cast(view);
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
