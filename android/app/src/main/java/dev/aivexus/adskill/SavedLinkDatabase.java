package dev.aivexus.adskill;

import android.content.ContentValues;
import android.content.Context;
import android.content.SharedPreferences;
import android.database.Cursor;
import android.database.sqlite.SQLiteDatabase;
import android.database.sqlite.SQLiteOpenHelper;
import java.text.Normalizer;
import java.util.ArrayList;
import java.util.List;
import java.util.Locale;
import java.util.regex.Pattern;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;

/** Local, indexed bookmarks. Use the shared IO lane, never the main thread. */
final class SavedLinkDatabase extends SQLiteOpenHelper {
    static final ExecutorService IO = Executors.newSingleThreadExecutor();
    static final int PAGE_SIZE = 50;
    static final int TITLE_LIMIT = 120;
    private static final Pattern DIACRITICS = Pattern.compile("\\p{M}+");
    private static SavedLinkDatabase singleton;
    private final Context app;
    enum SaveResult { SAVED, DUPLICATE, INVALID }
    static final class Entry {
        final long id;
        final String url;
        final String title;
        Entry(long id, String url, String title) { this.id = id; this.url = url; this.title = title; }
        String label() { return title.isEmpty() ? url : title; }
        @Override public String toString() { return label(); }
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
        super(app, "saved_links.db", null, 2);
        this.app = app;
    }

    @Override public void onCreate(SQLiteDatabase db) {
        db.execSQL("CREATE TABLE bookmarks(id INTEGER PRIMARY KEY AUTOINCREMENT, url TEXT NOT NULL UNIQUE,"
                + " title TEXT NOT NULL DEFAULT '', title_search TEXT NOT NULL DEFAULT '')");
        db.execSQL("CREATE TABLE migrations(name TEXT PRIMARY KEY NOT NULL)");
    }

    @Override public void onUpgrade(SQLiteDatabase db, int oldVersion, int newVersion) {
        if (oldVersion == 1 && newVersion == 2) {
            db.execSQL("ALTER TABLE bookmarks ADD COLUMN title TEXT NOT NULL DEFAULT ''");
            db.execSQL("ALTER TABLE bookmarks ADD COLUMN title_search TEXT NOT NULL DEFAULT ''");
            return;
        }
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

    Entry exact(String input) {
        String url = BrowserBookmarks.validated(input);
        if (url == null) return null;
        try (Cursor rows = migrated().rawQuery("SELECT id, url, title FROM bookmarks WHERE url = ?",
                new String[] {url})) {
            return rows.moveToFirst() ? new Entry(rows.getLong(0), rows.getString(1), rows.getString(2)) : null;
        }
    }

    Page page(String query, long before) {
        SQLiteDatabase db = migrated();
        List<Entry> entries = new ArrayList<>(PAGE_SIZE);
        String where = before > 0 ? "id < ?" : "1";
        List<String> args = new ArrayList<>();
        if (before > 0) args.add(Long.toString(before));
        if (!query.isEmpty()) {
            String titleQuery = foldTitle(query);
            if (titleQuery.isEmpty()) {
                where += " AND instr(lower(url), lower(?)) > 0";
                args.add(query);
            } else {
                where += " AND (instr(lower(url), lower(?)) > 0 OR instr(title_search, ?) > 0)";
                args.add(query);
                args.add(titleQuery);
            }
        }
        try (Cursor rows = db.query("bookmarks", new String[] {"id", "url", "title"},
                where, args.toArray(new String[0]), null, null, "id DESC",
                Integer.toString(PAGE_SIZE + 1))) {
            while (rows.moveToNext()) {
                if (entries.size() == PAGE_SIZE) return new Page(entries, true);
                entries.add(new Entry(rows.getLong(0), rows.getString(1), rows.getString(2)));
            }
        }
        return new Page(entries, false);
    }

    boolean rename(long id, String input) {
        String title = input.trim();
        if (title.length() > TITLE_LIMIT) throw new IllegalArgumentException("Saved link title too long");
        ContentValues changes = new ContentValues();
        changes.put("title", title);
        changes.put("title_search", foldTitle(title));
        return migrated().update("bookmarks", changes, "id = ?", new String[] {Long.toString(id)}) != 0;
    }

    private static String foldTitle(String title) {
        return DIACRITICS.matcher(Normalizer.normalize(title.toLowerCase(Locale.ROOT),
                Normalizer.Form.NFD)).replaceAll("");
    }

    boolean delete(long id) {
        return migrated().delete("bookmarks", "id = ?", new String[] {Long.toString(id)}) != 0;
    }
}
