package dev.aivexus.adskill;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.ClipData;
import android.content.ClipboardManager;
import android.content.Intent;
import android.content.Context;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.text.Editable;
import android.text.InputFilter;
import android.text.TextUtils;
import android.text.TextWatcher;
import android.view.View;
import android.view.ViewGroup;
import android.widget.ArrayAdapter;
import android.widget.Button;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.ListView;
import android.widget.TextView;
import java.util.ArrayList;
import java.util.List;
import java.util.function.Consumer;

public final class SavedLinksActivity extends Activity {
    static final String MANAGE_ONLY = "dev.aivexus.adskill.MANAGE_LINKS_ONLY";
    public static final String GECKO_HOME_ONLY = "dev.aivexus.adskill.GECKO_HOME_ONLY";
    public static final String RESUME_FAVORITE = "dev.aivexus.adskill.RESUME_FAVORITE";
    public static final String RESUME_ORIGINAL = "dev.aivexus.adskill.RESUME_ORIGINAL";
    public static final String LINK = "dev.aivexus.adskill.SAVED_LINK";
    private final Handler main = new Handler(Looper.getMainLooper());
    private final ArrayList<Long> earlier = new ArrayList<>();
    private final Runnable searchPage = this::refresh;
    private SavedLinkDatabase store;
    private ListView list;
    private EditText search;
    private TextView status;
    private Button previous;
    private LinearLayout pagination;
    private Button next;
    private long before;
    private long generation;
    private String feedback = "";

    private String t(String key) { return UiPrefs.text(this, key); }

    @Override protected void onResume() {
        super.onResume();
        ScreenshotProtection.apply(getWindow(), false);
    }

    @Override public void onCreate(Bundle state) {
        BrowserStart.theme(this);
        super.onCreate(state);
        ScreenshotProtection.apply(getWindow(), false);
        store = SavedLinkDatabase.get(this);
        LinearLayout shell = new LinearLayout(this);
        shell.setOrientation(LinearLayout.VERTICAL);
        shell.setFitsSystemWindows(true);
        int padding = Math.round(12 * getResources().getDisplayMetrics().density);
        shell.setPadding(padding, padding, padding, padding);
        shell.setBackgroundColor(UiPrefs.background(this));
        var heading = new LinearLayout(this);
        heading.setGravity(android.view.Gravity.CENTER_VERTICAL);
        var back = button("‹", this::finish);
        back.setContentDescription(t("browser_back"));
        heading.addView(back, new LinearLayout.LayoutParams(Math.round(padding * 4f), -2));
        TextView title = new TextView(this);
        title.setText(t("favorites_title"));
        title.setTextSize(24);
        title.setAccessibilityHeading(true);
        title.setTextColor(UiPrefs.textColor(this));
        heading.addView(title, new LinearLayout.LayoutParams(0, -2, 1));
        shell.addView(heading);
        Button save = button(t("favorites_add"), () -> saveCopied(this, message -> {
            feedback = message;
            before = 0;
            earlier.clear();
            refresh();
        }));
        if (!getIntent().getBooleanExtra(GECKO_HOME_ONLY, false)) shell.addView(save);
        search = new EditText(this);
        search.setSingleLine(true);
        search.setHint(t("favorites_search"));
        search.setContentDescription(t("favorites_search"));
        search.setTextColor(UiPrefs.textColor(this));
        search.setHintTextColor(UiPrefs.secondary(this));
        search.setPadding(padding, padding / 2, padding, padding / 2);
        var searchBackground = new android.graphics.drawable.GradientDrawable();
        searchBackground.setColor(UiPrefs.card(this));
        searchBackground.setCornerRadius(padding * 1.5f);
        search.setBackground(searchBackground);
        search.setFilters(new InputFilter[] { new InputFilter.LengthFilter(256) });
        if (state != null) search.setText(state.getString("search", ""));
        shell.addView(search);
        status = new TextView(this);
        status.setTextColor(UiPrefs.secondary(this));
        status.setPadding(padding, padding / 2, padding, padding / 2);
        status.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        shell.addView(status);
        list = new ListView(this);
        shell.addView(list, new LinearLayout.LayoutParams(-1, 0, 1));
        pagination = new LinearLayout(this);
        pagination.setVisibility(View.GONE);
        previous = button(t("favorites_previous"), () -> {
            if (earlier.isEmpty()) return;
            before = earlier.remove(earlier.size() - 1);
            refresh();
        });
        next = button(t("favorites_next"), () -> {});
        pagination.addView(previous, new LinearLayout.LayoutParams(0, -2, 1));
        pagination.addView(next, new LinearLayout.LayoutParams(0, -2, 1));
        shell.addView(pagination);
        shell.setFocusableInTouchMode(true);
        setContentView(shell);
        BrowserStart.fit(this, shell);
        shell.requestFocus();
        search.addTextChangedListener(new TextWatcher() {
            @Override public void beforeTextChanged(CharSequence s, int start, int count, int after) {}
            @Override public void onTextChanged(CharSequence s, int start, int beforeText, int count) {
                generation++;
                before = 0;
                earlier.clear();
                feedback = "";
                setLoading();
                main.removeCallbacks(searchPage);
                main.postDelayed(searchPage, 200);
            }
            @Override public void afterTextChanged(Editable s) {}
        });
        refresh();
    }

    @Override protected void onSaveInstanceState(Bundle out) {
        out.putString("search", search.getText().toString());
        super.onSaveInstanceState(out);
    }

    @Override protected void onDestroy() {
        main.removeCallbacks(searchPage);
        super.onDestroy();
    }

    private Button button(String text, Runnable click) {
        Button result = new Button(this, null, android.R.attr.borderlessButtonStyle);
        result.setAllCaps(false);
        result.setMinHeight(Math.round(48 * getResources().getDisplayMetrics().density));
        result.setTextColor(UiPrefs.textColor(this));
        result.setText(text);
        result.setOnClickListener(v -> click.run());
        return result;
    }

    private void setLoading() {
        list.setEnabled(false);
        previous.setEnabled(false);
        next.setEnabled(false);
        status.setVisibility(View.VISIBLE);
        status.setText(t("favorites_loading"));
    }

    private void refresh() {
        main.removeCallbacks(searchPage);
        long token = ++generation;
        long cursor = before;
        String query = search.getText().toString().trim();
        setLoading();
        SavedLinkDatabase.IO.execute(() -> {
            try {
                SavedLinkDatabase.Page result = store.page(query, cursor);
                runOnUiThread(() -> {
                    if (isFinishing() || isDestroyed() || token != generation) return;
                    if (result.links.isEmpty() && !earlier.isEmpty()) {
                        before = earlier.remove(earlier.size() - 1);
                        refresh();
                    } else {
                        show(result, query);
                    }
                });
            } catch (RuntimeException error) {
                runOnUiThread(() -> {
                    if (!isFinishing() && !isDestroyed() && token == generation) {
                        status.setText(t("favorites_failed"));
                        pagination.setVisibility(View.VISIBLE);
                        next.setText(t("favorites_retry"));
                        next.setOnClickListener(v -> refresh());
                        next.setEnabled(true);
                    }
                });
            }
        });
    }

    private void show(SavedLinkDatabase.Page page, String query) {
        List<SavedLinkDatabase.Entry> links = page.links;
        String info = links.isEmpty()
                ? (query.isEmpty() ? t("favorites_empty") : t("favorites_no_result"))
                : (page.hasNext || !earlier.isEmpty()
                    ? UiPrefs.format(this, "favorites_page", earlier.size() + 1) : "");
        status.setText(feedback.isEmpty() ? info : info.isEmpty() ? feedback : feedback + " · " + info);
        status.setVisibility(status.length() == 0 ? View.GONE : View.VISIBLE);
        feedback = "";
        list.setAdapter(new ArrayAdapter<SavedLinkDatabase.Entry>(this,
                android.R.layout.simple_list_item_2, android.R.id.text1, links) {
            @Override public View getView(int position, View recycled, ViewGroup parent) {
                View row = super.getView(position, recycled, parent);
                SavedLinkDatabase.Entry entry = getItem(position);
                TextView primary = row.findViewById(android.R.id.text1);
                TextView secondary = row.findViewById(android.R.id.text2);
                primary.setText(entry.label());
                primary.setMaxLines(2);
                primary.setEllipsize(TextUtils.TruncateAt.END);
                var site = BrowserGuard.https(entry.url);
                boolean checked = new FavoriteResume(SavedLinksActivity.this).enabled(entry.id, entry.url);
                String siteName = entry.title.isEmpty() || site == null ? "" : site.getHost() + " · ";
                secondary.setText(siteName + (checked ? "✓ Ripresa attiva" : "☐ Ripresa non attiva"));
                secondary.setVisibility(View.VISIBLE);
                secondary.setMaxLines(2);
                secondary.setEllipsize(TextUtils.TruncateAt.END);
                return row;
            }
        });
        list.setOnItemClickListener((parent, row, index, id) -> actions(links.get(index)));
        list.setEnabled(true);
        pagination.setVisibility(page.hasNext || !earlier.isEmpty() ? View.VISIBLE : View.GONE);
        previous.setEnabled(!earlier.isEmpty());
        next.setText(t("favorites_next"));
        next.setEnabled(page.hasNext);
        next.setOnClickListener(v -> {
            if (!page.hasNext || links.isEmpty()) return;
            earlier.add(before);
            before = links.get(links.size() - 1).id;
            refresh();
        });
    }

    private void actions(SavedLinkDatabase.Entry entry) {
        boolean manage = getIntent().getBooleanExtra(MANAGE_ONLY, false);
        var labels = new java.util.ArrayList<String>();
        var callbacks = new java.util.ArrayList<Runnable>();
        var resume = new FavoriteResume(this);
        boolean enabled = resume.enabled(entry.id, entry.url);
        boolean automatic = FavoriteResume.readingAnchor(entry.url, resume.destination(entry.id, entry.url)) != null;
        boolean manual = FavoriteResume.safeManualOrigin(entry.url);
        boolean genericAvailable=FavoriteResume.canEnableAutomatic(entry.url);
        boolean generic=resume.automaticEnabled(entry.id,entry.url);
        boolean canResume=enabled&&(automatic||manual||generic);
        // Normal opening respects the explicit per-favorite switch. The original remains available.
        if (!manage) { labels.add(t("favorites_open")); callbacks.add(() -> openEntry(entry, true)); }
        labels.add(t("favorites_rename")); callbacks.add(() -> rename(entry));
        labels.add(t("favorites_delete")); callbacks.add(() -> confirmDelete(entry));
        labels.add(t("favorites_address")); callbacks.add(() -> showAddress(entry));
        if (enabled) {
            if (!manage && canResume) {
                labels.add("Riprendi da dove ero");
                callbacks.add(() -> openEntry(entry, true));
                labels.add(favoriteText(this, true, "Apri indirizzo originale", "Ouvrir l’adresse d’origine",
                        "Open original address", "Abrir dirección original"));
                callbacks.add(() -> openEntry(entry, false));
            }
            labels.add("Azzera avanzamento");
            callbacks.add(() -> { resume.enableOrReset(entry.id, entry.url); refresh(); });
        }
        var header = new LinearLayout(this);
        header.setOrientation(LinearLayout.VERTICAL);
        int inset = Math.round(20 * getResources().getDisplayMetrics().density);
        header.setPadding(inset, inset, inset, 0);
        var title = new TextView(this);
        title.setText(entry.title.isEmpty() ? "Link salvato" : entry.title);
        title.setTextSize(20);
        header.addView(title);
        var check = new android.widget.CheckBox(this);
        check.setText(enabled ? "Ripresa attiva per questo preferito" : "Attiva ripresa per questo preferito");
        check.setChecked(enabled);
        header.addView(check);
        var detail = new TextView(this);
        if(genericAvailable) {
            String scope=FavoriteAutomaticPoint.origin(entry.url);
            String host=java.net.URI.create(scope).getHost();
            detail.setText(host+"\n"+favoriteText(this,true,
                    "Attivando la ripresa consenti a questo preferito di salvare localmente indirizzi leggibili dello stesso sito. Il permesso temporaneo del browser in Gecko verifica solo il metodo delle navigazioni mentre il preferito è attivo. Nessun contenuto, password o invio; le pagine non verificabili non vengono salvate.",
                    "Activer la reprise autorise ce favori à enregistrer localement les adresses lisibles du même site. L’autorisation temporaire de Gecko vérifie seulement la méthode des navigations lorsque le favori est actif. Aucun contenu, mot de passe ou envoi ; les pages non vérifiables ne sont pas enregistrées.",
                    "Enabling resume allows this favorite to save readable addresses from the same site locally. Gecko's temporary permission verifies only navigation methods while the favorite is active. No content, passwords or sending; unverifiable pages are not saved.",
                    "Activar la reanudación permite guardar localmente direcciones legibles del mismo sitio. El permiso temporal de Gecko verifica solo el método de navegación mientras el favorito está activo. Sin contenido, contraseñas ni envíos; las páginas no verificables no se guardan.")
                +(enabled&&!generic?"\n"+favoriteText(this,true,
                    "Ripresa precedente attiva: tocca la spunta per scegliere se autorizzare la nuova ripresa senza perdere il punto o disattivarla.",
                    "Ancienne reprise active : touchez la case pour autoriser la nouvelle reprise sans perdre le point ou la désactiver.",
                    "Previous resume active: tap the checkbox to authorize the new resume without losing the point, or disable it.",
                    "Reanudación anterior activa: toca la casilla para autorizar la nueva reanudación sin perder el punto o desactivarla."):""));
        } else detail.setText(automatic ? "Automatico sui passaggi riconosciuti tra capitoli. Altrimenti, usa «Salva questo punto»."
                : manual ? "Manuale: usa «Salva questo punto» dal menu della pagina"
                : "Questo indirizzo non può conservare un punto sicuro; puoi sempre aprire l’originale.");
        header.addView(detail);
        var dialog = new CaptureDialogBuilder(this).setCustomTitle(header)
            .setItems(labels.toArray(String[]::new), (d, which) -> callbacks.get(which).run())
            .setNegativeButton("Annulla", null).create();
        check.setOnCheckedChangeListener((button, checked) -> {
            if(!checked&&enabled&&genericAvailable&&!generic){
                dialog.dismiss();
                new CaptureDialogBuilder(this)
                    .setTitle(favoriteText(this,true,"Ripresa per questo sito","Reprise pour ce site","Resume for this site","Reanudación para este sitio"))
                    .setMessage(detail.getText())
                    .setPositiveButton(favoriteText(this,true,"Autorizza nuova ripresa","Autoriser la nouvelle reprise","Authorize new resume","Autorizar nueva reanudación"),(d,which)->{
                        resume.upgradeAutomatic(entry.id,entry.url);refresh();actions(entry);
                    })
                    .setNegativeButton(favoriteText(this,true,"Disattiva","Désactiver","Disable","Desactivar"),(d,which)->{
                        resume.disable(entry.id);refresh();actions(entry);
                    })
                    .setNeutralButton(favoriteText(this,true,"Annulla","Annuler","Cancel","Cancelar"),(d,which)->actions(entry))
                    .show();
                return;
            }
            if(checked&&genericAvailable)resume.enableAutomatic(entry.id,entry.url);
            else if(checked)resume.enableOrReset(entry.id,entry.url);
            else resume.disable(entry.id);
            dialog.dismiss();
            refresh();
            actions(entry);
        });
        dialog.show();
    }

    private void showAddress(SavedLinkDatabase.Entry entry) {
        new CaptureDialogBuilder(this).setTitle(t("favorites_address")).setMessage(entry.url)
                .setPositiveButton(android.R.string.ok, null).show();
    }

    private void rename(SavedLinkDatabase.Entry entry) {
        renameSavedLink(this, entry, message -> {
            feedback = message;
            refresh();
        }, () -> true, false);
    }

    /** The actual saved row, rather than a guessed site origin. Null result is a read error. */
    public record FavoritePageState(String savedUrl) {
        public boolean saved() { return savedUrl != null; }
    }

    /** Resolve menu state locally, off the UI thread, without writing or merging favorites. */
    public static void favoriteState(Activity activity, String page, String legacyOrigin,
            Consumer<FavoritePageState> result) {
        SavedLinkDatabase.IO.execute(() -> {
            try {
                var entry = SavedLinkDatabase.get(activity).forPage(page, legacyOrigin, new FavoriteResume(activity));
                activity.runOnUiThread(() -> {
                    if (!activity.isFinishing() && !activity.isDestroyed())
                        result.accept(new FavoritePageState(entry == null ? null : entry.url));
                });
            } catch (RuntimeException error) {
                activity.runOnUiThread(() -> {
                    if (!activity.isFinishing() && !activity.isDestroyed()) result.accept(null);
                });
            }
        });
    }

    public record FavoriteOpen(long id, String original, String destination) {
        public FavoriteResume.ReadingSession reading(Context context) {
            var store = new FavoriteResume(context);
            if (id <= 0 || original == null || destination == null || !store.enabled(id, original)
                    || !java.util.Objects.equals(store.destination(id, original), destination)
                    || !(FavoriteResume.supported(original)||FavoriteResume.safeManualOrigin(original)
                        ||store.automaticEnabled(id,original)))return null;
            return new FavoriteResume.ReadingSession(id,original,destination,store.automaticEnabled(id,original),store.revision(id));
        }
        public static FavoriteOpen from(Intent intent) {
            return new FavoriteOpen(intent.getLongExtra(RESUME_FAVORITE, -1),
                    intent.getStringExtra(RESUME_ORIGINAL), intent.getStringExtra(LINK));
        }
    }

    private static FavoriteOpen selection(Context context, SavedLinkDatabase.Entry entry, boolean resumeRequested) {
        var resume = new FavoriteResume(context);
        boolean eligible = resumeRequested && resume.enabled(entry.id, entry.url)
                && (FavoriteResume.supported(entry.url)||FavoriteResume.safeManualOrigin(entry.url)||resume.automaticEnabled(entry.id,entry.url));
        return eligible ? new FavoriteOpen(entry.id, entry.url, resume.destination(entry.id, entry.url))
                : new FavoriteOpen(-1, null, entry.url);
    }

    /** A home shortcut is an explicit opening of a specific saved row, never a site scan. */
    public static void resolveShortcut(Activity activity, String link, Consumer<FavoriteOpen> result) {
        readFavorite(activity, link, entry -> result.accept(entry == null
                ? new FavoriteOpen(-1, null, link) : selection(activity, entry, true)), () -> {});
    }

    /** Edit an existing saved link; a missing row is never added or replaced here. */
    public static void editFavorite(Activity activity, String url,
            java.util.function.BooleanSupplier stillSelected) {
        readFavorite(activity, url, entry -> {
            if (entry == null || !stillSelected.getAsBoolean()) return;
            renameSavedLink(activity, entry, message -> android.widget.Toast.makeText(activity,
                    message, android.widget.Toast.LENGTH_SHORT).show(), stillSelected, true);
        }, () -> {});
    }

    private static void readFavorite(Activity activity, String url,
            Consumer<SavedLinkDatabase.Entry> success, Runnable failure) {
        SavedLinkDatabase.IO.execute(() -> {
            try {
                var entry = SavedLinkDatabase.get(activity).exact(url);
                activity.runOnUiThread(() -> {
                    if (!activity.isFinishing() && !activity.isDestroyed()) success.accept(entry);
                });
            } catch (RuntimeException error) {
                activity.runOnUiThread(() -> {
                    if (!activity.isFinishing() && !activity.isDestroyed()) failure.run();
                });
            }
        });
    }

    private static String favoriteText(Activity activity, boolean translated,
            String it, String fr, String en, String es) {
        if (!translated) return it; // Keep existing Favorites-list wording unchanged.
        return switch (BrowserStart.language(activity)) {
            case "it" -> it;
            case "fr" -> fr;
            case "es" -> es;
            default -> en;
        };
    }

    private static void renameSavedLink(Activity activity, SavedLinkDatabase.Entry entry,
            Consumer<String> result, java.util.function.BooleanSupplier stillSelected, boolean translated) {
        LinearLayout form = new LinearLayout(activity);
        form.setOrientation(LinearLayout.VERTICAL);
        int padding = Math.round(24 * activity.getResources().getDisplayMetrics().density);
        form.setPadding(padding, 0, padding, 0);
        EditText name = new EditText(activity);
        name.setSingleLine(true);
        name.setHint(favoriteText(activity, translated, "Nome del link", "Nom du lien", "Link name", "Nombre del enlace"));
        name.setContentDescription(favoriteText(activity, translated, "Nome del link", "Nom du lien", "Link name", "Nombre del enlace"));
        name.setFilters(new InputFilter[] { new InputFilter.LengthFilter(SavedLinkDatabase.TITLE_LIMIT) });
        name.setText(entry.title);
        name.setSelection(name.length());
        form.addView(name);
        TextView note = new TextView(activity);
        note.setText(favoriteText(activity, translated, "Lascia vuoto per mostrare di nuovo l’indirizzo.", "Laissez vide pour afficher de nouveau l’adresse.", "Leave blank to show the address again.", "Déjalo vacío para volver a mostrar la dirección."));
        form.addView(note);
        new CaptureDialogBuilder(activity).setTitle(favoriteText(activity, translated, "Rinomina link salvato", "Renommer le lien enregistré", "Rename saved link", "Cambiar nombre del enlace guardado")).setView(form)
            .setNegativeButton(favoriteText(activity, translated, "Annulla", "Annuler", "Cancel", "Cancelar"), null)
            .setPositiveButton(favoriteText(activity, translated, "Salva", "Enregistrer", "Save", "Guardar"), (dialog, which) -> {
                if (!stillSelected.getAsBoolean()) return;
                String title = name.getText().toString();
                SavedLinkDatabase.IO.execute(() -> {
                    String outcome;
                    try {
                        outcome = SavedLinkDatabase.get(activity).rename(entry.id, title) ? favoriteText(activity, translated, "Nome aggiornato", "Nom modifié", "Name updated", "Nombre actualizado") : favoriteText(activity, translated, "Link già rimosso", "Lien déjà supprimé", "Link already removed", "Enlace ya eliminado");
                    } catch (RuntimeException error) {
                        outcome = favoriteText(activity, translated, "Modifica del nome non riuscita", "Impossible de modifier le nom", "Could not update the name", "No se pudo cambiar el nombre");
                    }
                    String message = outcome;
                    activity.runOnUiThread(() -> {
                        if (activity.isFinishing() || activity.isDestroyed()) return;
                        result.accept(message);
                    });
                });
            }).show();
    }

    private void openEntry(SavedLinkDatabase.Entry entry, boolean resumeRequested) {
        if (getIntent().getBooleanExtra(MANAGE_ONLY, false)) return;
        var selected = selection(this, entry, resumeRequested);
        if (BrowserGuard.https(selected.destination()) == null) return;
        Intent launch = new Intent().putExtra(LINK, selected.destination());
        if (selected.id() > 0) launch.putExtra(RESUME_FAVORITE, selected.id())
                .putExtra(RESUME_ORIGINAL, selected.original());
        if (getCallingActivity() != null) {
            setResult(RESULT_OK, launch);
            finish();
        } else {
            launch.setClass(this, ProtectedBrowserActivity.class);
            startActivity(launch);
        }
    }

    private void confirmDelete(SavedLinkDatabase.Entry entry) {
        new CaptureDialogBuilder(this).setTitle("Eliminare questo link?")
            .setMessage(entry.url).setNegativeButton("Annulla", null)
            .setPositiveButton("Elimina", (dialog, which) -> SavedLinkDatabase.IO.execute(() -> {
                String result;
                try {
                    result = store.delete(entry.id) ? "Link eliminato" : "Link già rimosso";
                    new FavoriteResume(this).disable(entry.id);
                } catch (RuntimeException error) {
                    result = "Eliminazione non riuscita";
                }
                String message = result;
                runOnUiThread(() -> {
                    if (isFinishing() || isDestroyed()) return;
                    feedback = message;
                    refresh();
                });
            })).show();
    }

    /** Save the current explicitly chosen eligible reader chapter, not a guessed site origin. */
    public static void savePublicPage(Activity activity, String page) {
        savePublicPage(activity, page, () -> {});
    }
    public static void savePublicPage(Activity activity, String page, Runnable changed) {
        if (page == null || !page.equals(SavedHomeShortcut.page(page))) return;
        SavedLinkDatabase.IO.execute(() -> {
            String message;
            try {
                message = switch (SavedLinkDatabase.get(activity).save(page)) {
                    case SAVED -> "Pagina salvata nei preferiti";
                    case DUPLICATE -> "Pagina già salvata";
                    default -> "Pagina non salvata";
                };
            } catch (RuntimeException error) { message = "Salvataggio non riuscito"; }
            String result = message;
            activity.runOnUiThread(() -> {
                if (!activity.isFinishing() && !activity.isDestroyed()) {
                    android.widget.Toast.makeText(activity, result, android.widget.Toast.LENGTH_SHORT).show();
                    changed.run();
                }
            });
        });
    }

    /**
     * Only an explicit site-only favorite action opens this confirmation. The caller owns
     * the live browser-tab/navigation lease. A site shortcut is not page proof.
     */
    public static void confirmPublicOriginFavorite(Activity activity, String origin,
            java.util.function.BooleanSupplier stillSelected, Runnable changed) {
        if (origin == null || !origin.equals(SavedHomeShortcut.siteForExplicitSave(origin))
                || ScreenshotProtection.sensitiveAddress(origin) || !stillSelected.getAsBoolean()) return;
        new CaptureDialogBuilder(activity)
                .setTitle(favoriteText(activity, true, "Aggiungi ai preferiti", "Ajouter aux favoris",
                        "Add to favorites", "Añadir a favoritos"))
                .setMessage(origin + "\n\n" + favoriteText(activity, true,
                        "Salva solo l’indirizzo iniziale del sito, senza la pagina attuale, i parametri o la conversazione.",
                        "Enregistrer uniquement l’adresse initiale du site, sans la page actuelle, les paramètres ni la conversation.",
                        "Save only the site's home address, not the current page, parameters or conversation.",
                        "Guarda solo la dirección inicial del sitio, sin la página actual, los parámetros ni la conversación."))
                .setNegativeButton(favoriteText(activity, true, "Annulla", "Annuler", "Cancel", "Cancelar"), null)
                .setPositiveButton(favoriteText(activity, true, "Salva sito", "Enregistrer le site", "Save site", "Guardar sitio"),
                        (dialog, which) -> {
                            if (!stillSelected.getAsBoolean() || activity.isFinishing() || activity.isDestroyed()) {
                                android.widget.Toast.makeText(activity, favoriteText(activity, true,
                                        "Pagina cambiata. Riapri il menu.", "La page a changé. Rouvrez le menu.",
                                        "Page changed. Reopen the menu.", "La página cambió. Vuelve a abrir el menú."),
                                        android.widget.Toast.LENGTH_SHORT).show();
                                return;
                            }
                            savePublicOrigin(activity, origin, changed);
                        }).show();
    }

    /** Submit an explicitly selected HTTPS origin without touching session or credential storage. */
    public static void savePublicOrigin(Activity activity, String origin) {
        savePublicOrigin(activity, origin, () -> {});
    }
    public static void savePublicOrigin(Activity activity, String origin, Runnable changed) {
        try {
            java.net.URI parsed = java.net.URI.create(origin);
            if (!"https".equals(parsed.getScheme()) || parsed.getHost() == null
                    || parsed.getRawUserInfo() != null || parsed.getRawQuery() != null
                    || parsed.getRawFragment() != null || !"/".equals(parsed.getRawPath())) return;
        } catch (IllegalArgumentException invalid) { return; }
        SavedLinkDatabase.IO.execute(() -> {
            String message;
            try {
                message = switch (SavedLinkDatabase.get(activity).save(origin)) {
                    case SAVED -> "Sito salvato";
                    case DUPLICATE -> "Sito già salvato";
                    default -> "Sito non salvato";
                };
            } catch (RuntimeException error) { message = "Salvataggio non riuscito"; }
            String result = message;
            activity.runOnUiThread(() -> {
                if (!activity.isFinishing() && !activity.isDestroyed()) {
                    android.widget.Toast.makeText(activity, result, android.widget.Toast.LENGTH_SHORT).show();
                    changed.run();
                }
            });
        });
    }

    /** This callback is invoked only by an explicit foreground button tap. */
    static void saveCopied(Activity activity, Consumer<String> result) {
        ClipboardManager clipboard = activity.getSystemService(ClipboardManager.class);
        ClipData clip = clipboard == null ? null : clipboard.getPrimaryClip();
        if (clip == null || clip.getItemCount() == 0) {
            result.accept("Nessun link copiato negli appunti");
            return;
        }
        if (clip.getItemCount() != 1) {
            result.accept("Copia un solo link HTTPS");
            return;
        }
        ClipData.Item item = clip.getItemAt(0);
        CharSequence plainText = item.getText();
        // Inspect text/the URI string only; never resolve content or open a link while saving.
        String input = plainText != null ? plainText.toString()
            : item.getUri() == null ? null : item.getUri().toString();
        SavedLinkDatabase.IO.execute(() -> {
            String outcome;
            try {
                switch (SavedLinkDatabase.get(activity).save(input)) {
                    case SAVED: outcome = "Link copiato salvato"; break;
                    case DUPLICATE: outcome = "Link già salvato"; break;
                    default: outcome = "Copia un indirizzo HTTPS valido, senza altro testo";
                }
            } catch (RuntimeException error) {
                outcome = "Salvataggio non riuscito";
            }
            String message = outcome;
            activity.runOnUiThread(() -> {
                if (!activity.isFinishing() && !activity.isDestroyed()) result.accept(message);
            });
        });
    }
}
