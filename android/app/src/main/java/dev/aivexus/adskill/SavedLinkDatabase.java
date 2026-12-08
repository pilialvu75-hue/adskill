package dev.aivexus.adskill;

import android.content.ContentValues;
import android.content.Context;
import android.content.SharedPreferences;
import android.database.Cursor;
import android.database.sqlite.SQLiteDatabase;
import android.database.sqlite.SQLiteOpenHelper;
import java.util.ArrayList;
import java.util.List;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;

/** Local, indexed bookmarks. Use the shared IO lane, never the main thread. */
final class SavedLinkDatabase extends SQLiteOpenHelper {
    static final ExecutorService IO = Executors.newSingleThreadExecutor();
    static final int PAGE_SIZE = 50;
    private static SavedLinkDatabase singleton;
    private final Context app;
    enum SaveResult { SAVED, DUPLICATE, INVALID }
    static final class Entry {
        final long id;
        final String url;
        Entry(long id, String url) { this.id = id; this.url = url; }
        @Override public String toString() { return url; }
    }
    static final class Page {
        final List<Entry> links;
        final boolean hasNext;
        Page(List<Entry> links, boolean hasNext) { this.links = links; this.hasNext = hasNext; }
    }

    static synchronized SavedLinkDatabase get(Context context) {
        if (singleton == null) singleton = new SavedLinkDatabase(context.getApplicationContext());
        return singleton;
    }

    SavedLinkDatabase(Context app) {
        super(app, "saved_links.db", null, 1);
        this.app = app;
    }

    @Override public void onCreate(SQLiteDatabase db) {
        db.execSQL("CREATE TABLE bookmarks(id INTEGER PRIMARY KEY AUTOINCREMENT, url TEXT NOT NULL UNIQUE)");
        db.execSQL("CREATE TABLE migrations(name TEXT PRIMARY KEY NOT NULL)");
    }

    @Override public void onUpgrade(SQLiteDatabase db, int oldVersion, int newVersion) {
        throw new IllegalStateException("Unsupported saved links database version");
    }

    private SQLiteDatabase migrated() {
        SQLiteDatabase db = getWritableDatabase();
        SharedPreferences prefs = app.getSharedPreferences("protected_browser", Context.MODE_PRIVATE);
        if (!prefs.contains("saved_links")) return db;
        db.beginTransaction();
        try {
            boolean alreadyImported;
            try (Cursor mark = db.rawQuery(
                    "SELECT 1 FROM migrations WHERE name = 'legacy_preferences'", null)) {
                alreadyImported = mark.moveToFirst();
            }
            if (!alreadyImported) {
                List<String> old = BrowserBookmarks.legacyNewestFirst(prefs.getString("saved_links", ""));
                for (int i = old.size() - 1; i >= 0; i--) {
                    // Ignore only a duplicate URL; any other database failure must roll back.
                    insert(db, old.get(i));
                }
                db.execSQL("INSERT INTO migrations(name) VALUES('legacy_preferences')");
            }
            db.setTransactionSuccessful();
        } finally {
            db.endTransaction();
        }
        // The transaction's durable marker prevents reimport even if this cleanup is interrupted.
        prefs.edit().remove("saved_links").apply();
        return db;
    }

    private static boolean insert(SQLiteDatabase db, String url) {
        try (Cursor duplicate = db.rawQuery("SELECT 1 FROM bookmarks WHERE url = ?",
                new String[] {url})) {
            if (duplicate.moveToFirst()) return false;
        }
        ContentValues row = new ContentValues();
        row.put("url", url);
        db.insertOrThrow("bookmarks", null, row);
        return true;
    }

    SaveResult save(String input) {
        String url = BrowserBookmarks.validated(input);
        if (url == null) return SaveResult.INVALID;
        return insert(migrated(), url) ? SaveResult.SAVED : SaveResult.DUPLICATE;
    }

    Page page(String query, long before) {
        SQLiteDatabase db = migrated();
        List<Entry> entries = new ArrayList<>(PAGE_SIZE);
        String where = before > 0 ? "id < ?" : "1";
        List<String> args = new ArrayList<>();
        if (before > 0) args.add(Long.toString(before));
        if (!query.isEmpty()) {
            where += " AND instr(lower(url), lower(?)) > 0";
            args.add(query);
        }
        try (Cursor rows = db.query("bookmarks", new String[] {"id", "url"},
                where, args.toArray(new String[0]), null, null, "id DESC",
                Integer.toString(PAGE_SIZE + 1))) {
            while (rows.moveToNext()) {
                if (entries.size() == PAGE_SIZE) return new Page(entries, true);
                entries.add(new Entry(rows.getLong(0), rows.getString(1)));
            }
        }
        return new Page(entries, false);
    }

    boolean delete(long id) {
        return migrated().delete("bookmarks", "id = ?", new String[] {Long.toString(id)}) != 0;
    }
}
