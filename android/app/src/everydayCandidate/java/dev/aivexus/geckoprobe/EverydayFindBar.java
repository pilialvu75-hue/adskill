package dev.aivexus.geckoprobe;

import android.app.Activity;
import android.content.Context;
import android.text.InputFilter;
import android.text.InputType;
import android.view.View;
import android.view.inputmethod.EditorInfo;
import android.view.inputmethod.InputMethodManager;
import android.widget.Button;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.TextView;

import org.mozilla.geckoview.GeckoSession;
import org.mozilla.geckoview.SessionFinder;

import java.util.function.BooleanSupplier;

/** One transient search using the engine's own finder, with no scripting, storage or telemetry. */
final class EverydayFindBar {
    private final Activity activity;
    private final String language;
    private final LinearLayout panel;
    private final EditText term;
    private final TextView announcement;
    private SessionFinder finder;
    private BooleanSupplier current = () -> false;
    private String previousTerm = "";
    private long request;

    EverydayFindBar(Activity activity, String language) {
        this.activity = activity;
        this.language = language;
        panel = new LinearLayout(activity);
        panel.setOrientation(LinearLayout.VERTICAL);
        panel.setVisibility(View.GONE);
        panel.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO_EXCLUDE_DESCENDANTS);
        boolean dark = dev.aivexus.adskill.BrowserStart.dark(activity);
        panel.setBackgroundColor(dark ? 0xff29374a : 0xfff1f3f5);
        var row = new LinearLayout(activity);
        panel.addView(row);
        term = new EditText(activity);
        String field = text("Testo da trovare", "Texte à rechercher", "Find text on page", "Texto que buscar");
        term.setHint(field);
        term.setContentDescription(field);
        term.setSaveEnabled(false);
        term.setSingleLine(true);
        term.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
        term.setImeOptions(EditorInfo.IME_ACTION_SEARCH | EditorInfo.IME_FLAG_NO_PERSONALIZED_LEARNING);
        term.setFilters(new InputFilter[] { new InputFilter.LengthFilter(160) });
        row.addView(term, new LinearLayout.LayoutParams(0, dp(48), 1));
        row.addView(button("↑", text("Risultato precedente", "Résultat précédent", "Previous match", "Resultado anterior"),
                () -> find(GeckoSession.FINDER_FIND_BACKWARDS)));
        row.addView(button("↓", text("Risultato successivo", "Résultat suivant", "Next match", "Resultado siguiente"),
                () -> find(GeckoSession.FINDER_FIND_FORWARD)));
        row.addView(button("×", text("Chiudi ricerca nella pagina", "Fermer la recherche", "Close find in page", "Cerrar búsqueda en la página"),
                this::close));
        announcement = new TextView(activity);
        announcement.setPadding(dp(8), 0, dp(8), dp(4));
        announcement.setTextColor(dark ? 0xfff5f7fa : 0xff1a2532);
        announcement.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        panel.addView(announcement);
        term.setOnEditorActionListener((view, action, event) -> {
            boolean enter = event != null
                    && (event.getKeyCode() == android.view.KeyEvent.KEYCODE_ENTER
                    || event.getKeyCode() == android.view.KeyEvent.KEYCODE_NUMPAD_ENTER);
            if (enter && event.getAction() != android.view.KeyEvent.ACTION_UP) return true;
            if (action != EditorInfo.IME_ACTION_SEARCH && !enter) return false;
            find(GeckoSession.FINDER_FIND_FORWARD);
            return true;
        });
    }

    View view() { return panel; }

    void open(SessionFinder finder, BooleanSupplier current) {
        close();
        if (!current.getAsBoolean()) return;
        this.finder = finder;
        this.current = current;
        panel.setVisibility(View.VISIBLE);
        term.requestFocus();
        term.post(() -> {
            if (this.finder == finder && current.getAsBoolean() && term.hasFocus())
                activity.getSystemService(InputMethodManager.class).showSoftInput(term, InputMethodManager.SHOW_IMPLICIT);
        });
    }

    void close() {
        request++;
        if (finder != null) finder.clear();
        finder = null;
        current = () -> false;
        previousTerm = "";
        if (term.hasFocus()) {
            activity.getSystemService(InputMethodManager.class).hideSoftInputFromWindow(term.getWindowToken(), 0);
            term.clearFocus();
        }
        term.setText("");
        announcement.setText("");
        panel.setVisibility(View.GONE);
    }

    private void find(int flags) {
        SessionFinder selected = finder;
        if (selected == null || !current.getAsBoolean()) { close(); return; }
        String query = term.getText().toString().strip();
        long token = ++request;
        if (query.isEmpty()) {
            previousTerm = "";
            selected.clear();
            announcement.setText("");
            return;
        }
        String search = query.equals(previousTerm) ? null : query;
        previousTerm = query;
        selected.find(search, flags).accept(result -> activity.runOnUiThread(() -> {
            if (!valid(selected, query, token)) return;
            if (result == null || !result.found) {
                announcement.setText(text("Nessuna corrispondenza", "Aucun résultat", "No matches", "Sin resultados"));
            } else if (result.current > 0 && result.total >= result.current) {
                announcement.setText(result.current + " / " + result.total);
            } else {
                announcement.setText(text("Corrispondenza trovata", "Résultat trouvé", "Match found", "Resultado encontrado"));
            }
        }), error -> activity.runOnUiThread(() -> {
            if (valid(selected, query, token))
                announcement.setText(text("Ricerca non disponibile", "Recherche indisponible", "Search unavailable", "Búsqueda no disponible"));
        }));
    }

    private boolean valid(SessionFinder selected, String query, long token) {
        return selected == finder && token == request && current.getAsBoolean()
                && query.equals(term.getText().toString().strip());
    }

    private Button button(String glyph, String label, Runnable action) {
        var b = new Button(activity, null, android.R.attr.borderlessButtonStyle);
        b.setText(glyph);
        b.setContentDescription(label);
        b.setTooltipText(label);
        b.setMinWidth(0);
        b.setMinimumWidth(0);
        b.setPadding(0, 0, 0, 0);
        b.setLayoutParams(new LinearLayout.LayoutParams(dp(48), dp(48)));
        b.setOnClickListener(v -> action.run());
        return b;
    }

    private String text(String it, String fr, String en, String es) {
        return switch (language) {
            case "it" -> it;
            case "fr" -> fr;
            case "es" -> es;
            default -> en;
        };
    }

    private int dp(int value) {
        return Math.round(value * activity.getResources().getDisplayMetrics().density);
    }
}
