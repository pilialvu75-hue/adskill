package dev.aivexus.adskill;

import android.app.Activity;
import android.text.Editable;
import android.text.TextWatcher;
import android.view.View;
import android.widget.Button;
import android.widget.EditText;
import android.widget.LinearLayout;
import java.util.function.Supplier;

/** Native address-bar star. One 48dp slot is shared with the text-clear action. */
public final class FavoriteToolbarControl {
    private final Activity activity;
    private final EditText address;
    private final Supplier<String> page, legacyOrigin;
    private final Runnable changed;
    private final Button star;
    private long epoch;
    private String requested;
    private SavedLinksActivity.FavoritePageState state;

    public FavoriteToolbarControl(Activity activity, LinearLayout field, EditText address,
            Supplier<String> page, Supplier<String> legacyOrigin, Runnable changed) {
        this.activity = activity; this.address = address;
        this.page = page; this.legacyOrigin = legacyOrigin; this.changed = changed;
        star = new Button(activity, null, android.R.attr.borderlessButtonStyle);
        star.setTextSize(24);
        star.setTextColor(UiPrefs.textColor(activity));
        star.setAllCaps(false);
        star.setMinimumWidth(0);
        star.setMinWidth(0);
        star.setPadding(0, 0, 0, 0);
        star.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO);
        star.setVisibility(View.GONE);
        int touch = Math.round(48 * activity.getResources().getDisplayMetrics().density);
        field.addView(star, new LinearLayout.LayoutParams(touch, touch));
        star.setOnClickListener(v -> activate());
        address.addTextChangedListener(new TextWatcher() {
            @Override public void beforeTextChanged(CharSequence value, int start, int count, int after) {}
            @Override public void onTextChanged(CharSequence value, int start, int before, int count) { refresh(); }
            @Override public void afterTextChanged(Editable value) {}
        });
        var previous = address.getOnFocusChangeListener();
        address.setOnFocusChangeListener((view, focus) -> {
            if (previous != null) previous.onFocusChange(view, focus);
            refresh(); changed.run();
        });
    }

    private String eligible() {
        if (activity.isFinishing() || activity.isDestroyed() || address.hasFocus() || !address.isEnabled()) return null;
        String current = page.get();
        return current != null && current.contentEquals(address.getText()) ? current : null;
    }

    public boolean visible() { return star.getVisibility() == View.VISIBLE; }

    private void hide() {
        if (!visible()) return;
        star.setVisibility(View.GONE);
        star.setEnabled(false);
        changed.run();
    }

    public void invalidate() {
        epoch++; requested = null; state = null; hide();
        refresh();
    }

    public void refresh() {
        String current = eligible();
        if (current == null) {
            epoch++; requested = null; state = null; hide(); return;
        }
        if (current.equals(requested)) return;
        requested = current;
        state = null;
        long request = ++epoch;
        hide();
        SavedLinksActivity.favoriteState(activity, current, legacyOrigin.get(), result -> {
            if (request != epoch || !current.equals(eligible())) return;
            if (result == null) { requested = null; return; }
            state = result;
            star.setText(result.saved() ? "★" : "☆");
            String label = result.saved() ? word("Modifica preferito", "Modifier le favori", "Edit favorite", "Editar favorito")
                    : word("Aggiungi ai preferiti", "Ajouter aux favoris", "Add to favorites", "Añadir a favoritos");
            star.setContentDescription(label);
            star.setTooltipText(label);
            star.setEnabled(true);
            star.setVisibility(View.VISIBLE);
            changed.run();
        });
    }

    private String word(String it, String fr, String en, String es) {
        return switch (BrowserStart.language(activity)) {
            case "it" -> it;
            case "fr" -> fr;
            case "es" -> es;
            default -> en;
        };
    }

    private void activate() {
        String current = eligible();
        var result = state;
        long request = epoch;
        if (current == null || !current.equals(requested) || result == null || !visible()) return;
        if (result.saved()) {
            SavedLinksActivity.editFavorite(activity, result.savedUrl(),
                    () -> request == epoch && current.equals(eligible()));
            return;
        }
        String origin = legacyOrigin.get();
        // Preserve the existing generic Gecko origin action, but save recognized
        // reader routes as exact chapters. Classic has always saved the page.
        if (origin != null && !FavoriteResume.supported(current))
            SavedLinksActivity.savePublicOrigin(activity, origin, this::invalidate);
        else SavedLinksActivity.savePublicPage(activity, current, this::invalidate);
    }
}
