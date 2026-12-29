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
    private final Supplier<String> page, legacyOrigin, settledSite, lease;
    private record Target(String address, String lookup, String legacyOrigin, boolean siteOnly, String lease) {}
    private final Runnable changed;
    private final Button star;
    private long epoch;
    private boolean editing, keyboardVisible;
    private Target requested;
    private SavedLinksActivity.FavoritePageState state;

    public FavoriteToolbarControl(Activity activity, LinearLayout field, EditText address,
            Supplier<String> page, Supplier<String> legacyOrigin, Supplier<String> settledSite,
            Supplier<String> lease, Runnable changed) {
        this.activity = activity; this.address = address;
        this.page = page; this.legacyOrigin = legacyOrigin; this.settledSite = settledSite;
        this.lease = lease; this.changed = changed;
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
        // Gecko can give the EditText focus automatically after Go, even with no
        // keyboard. Actual address editing is a user touch/change, not that focus.
        address.setOnTouchListener((v, event) -> {
            if (event.getActionMasked() == android.view.MotionEvent.ACTION_DOWN) {
                editing = true; refresh(); changed.run();
            }
            return false;
        });
        address.addTextChangedListener(new TextWatcher() {
            @Override public void beforeTextChanged(CharSequence value, int start, int count, int after) {}
            @Override public void onTextChanged(CharSequence value, int start, int before, int count) {
                if (address.hasFocus() && requested != null && !requested.address().contentEquals(value)) editing = true;
                refresh();
            }
            @Override public void afterTextChanged(Editable value) {}
        });
        var previous = address.getOnFocusChangeListener();
        address.setOnFocusChangeListener((view, focus) -> {
            if (previous != null) previous.onFocusChange(view, focus);
            if (!focus) editing = false;
            refresh(); changed.run();
        });
        // IME Back is commonly consumed by the keyboard rather than the Activity.
        address.getViewTreeObserver().addOnGlobalLayoutListener(this::observeKeyboard);
    }

    private void observeKeyboard() {
        boolean shown;
        if (android.os.Build.VERSION.SDK_INT >= 30) {
            var insets = address.getRootWindowInsets();
            shown = insets != null && insets.isVisible(android.view.WindowInsets.Type.ime());
        } else {
            var frame = new android.graphics.Rect();
            address.getWindowVisibleDisplayFrame(frame);
            shown = address.getRootView().getHeight() - frame.bottom
                    > 100 * activity.getResources().getDisplayMetrics().density;
        }
        boolean closed = keyboardVisible && !shown;
        keyboardVisible = shown;
        if (closed && editing) {
            String current = page.get();
            if (current != null && current.contentEquals(address.getText())) endEditing();
        }
    }

    private Target eligible() {
        if (activity.isFinishing() || activity.isDestroyed() || editing || !address.isEnabled()) return null;
        String text = address.getText().toString();
        String current = page.get();
        if (current != null) return current.equals(text)
                ? new Target(current, current, legacyOrigin.get(), false, lease.get()) : null;
        // The supplier checks the actual native foreground URL and settled same-origin
        // document; this is only an explicit site bookmark, never document proof.
        String origin = settledSite.get();
        return origin == null || !origin.equals(SavedHomeShortcut.siteForExplicitSave(text))
                ? null : new Target(text, origin, null, true, lease.get());
    }

    /** Call on explicit submit/open or tab selection, not on arbitrary web events. */
    public void endEditing() { editing = false; refresh(); changed.run(); }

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
        Target current = eligible();
        if (current == null) {
            epoch++; requested = null; state = null; hide(); return;
        }
        if (current.equals(requested)) return;
        requested = current;
        state = null;
        long request = ++epoch;
        hide();
        SavedLinksActivity.favoriteState(activity, current.lookup(), current.legacyOrigin(), result -> {
            if (request != epoch || !current.equals(eligible())) return;
            if (result == null) { requested = null; return; }
            state = result;
            star.setText(result.saved() ? "★" : "☆");
            String label = current.siteOnly()
                    ? (result.saved() ? word("Modifica sito preferito", "Modifier le site favori", "Edit site favorite", "Editar sitio favorito")
                        : word("Aggiungi sito ai preferiti", "Ajouter le site aux favoris", "Add site to favorites", "Añadir sitio a favoritos"))
                    : (result.saved() ? word("Modifica preferito", "Modifier le favori", "Edit favorite", "Editar favorito")
                        : word("Aggiungi ai preferiti", "Ajouter aux favoris", "Add to favorites", "Añadir a favoritos"));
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
        Target current = eligible();
        var result = state;
        long request = epoch;
        if (current == null || !current.equals(requested) || result == null || !visible()) return;
        if (result.saved()) {
            SavedLinksActivity.editFavorite(activity, result.savedUrl(),
                    () -> request == epoch && current.equals(eligible()));
            return;
        }
        if (current.siteOnly()) {
            SavedLinksActivity.confirmPublicOriginFavorite(activity, current.lookup(),
                    () -> request == epoch && current.equals(eligible()), this::invalidate);
            return;
        }
        String origin = current.legacyOrigin();
        // Preserve the existing generic Gecko origin action, but save recognized
        // reader routes as exact chapters. Classic has always saved the page.
        if (origin != null && !FavoriteResume.supported(current.lookup()))
            SavedLinksActivity.savePublicOrigin(activity, origin, this::invalidate);
        else SavedLinksActivity.savePublicPage(activity, current.lookup(), this::invalidate);
    }
}
