package dev.aivexus.adskill;

import android.content.Context;
import android.graphics.Color;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.view.Gravity;
import android.widget.Button;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;

/** Local new-tab surface: no page content, external artwork or network fetches. */
public final class EverydayHomeView extends ScrollView {
    private final LinearLayout shortcuts;
    private final Button all;
    private record Shortcut(String url, String title) {}
    private final java.util.function.Function<String, String> validate;
    private final java.util.function.Consumer<String> open;
    private long loadGeneration;
    private java.util.List<Shortcut> rendered = java.util.List.of();

    public EverydayHomeView(Context context, Runnable openSaved,
                            java.util.function.Function<String, String> validate,
                            java.util.function.Consumer<String> open) {
        super(context);
        this.validate = validate;
        this.open = open;
        setFillViewport(true);
        var backdrop = new GradientDrawable(GradientDrawable.Orientation.TL_BR,
                UiPrefs.dark(context) ? new int[]{0xff111c2c, 0xff233a54, 0xff174245}
                        : new int[]{0xfff8fbff, 0xffe6f0f9, 0xffe4f4f0});
        setBackground(backdrop);
        var content = new LinearLayout(context);
        content.setOrientation(LinearLayout.VERTICAL);
        content.setGravity(Gravity.CENTER_HORIZONTAL);
        content.setPadding(dp(20), dp(28), dp(20), dp(20));
        addView(content, new LayoutParams(-1, -2));
        var title = label("ADS Kill", 28);
        title.setTypeface(Typeface.DEFAULT, Typeface.BOLD);
        title.setAccessibilityHeading(true);
        content.addView(title);
        shortcuts = new LinearLayout(context);
        shortcuts.setOrientation(LinearLayout.VERTICAL);
        shortcuts.setPadding(0, dp(18), 0, 0);
        content.addView(shortcuts, new LinearLayout.LayoutParams(-1, -2));
        all = button(word("Preferiti", "Favoris", "Bookmarks", "Favoritos"), openSaved);
        content.addView(all, centered());
    }

    public void refreshShortcuts() {
        long request = ++loadGeneration;
        SavedLinkDatabase.IO.execute(() -> {
            var links = new java.util.LinkedHashMap<String, Shortcut>();
            try {
                for (var entry : SavedLinkDatabase.get(getContext()).page("", 0).links) {
                    String link = validate.apply(entry.url);
                    if (link != null) {
                        String host = java.net.URI.create(link).getHost();
                        String name = entry.title.isBlank() ? host : entry.title;
                        links.putIfAbsent(link, new Shortcut(link, name));
                    }
                    if (links.size() == 8) break;
                }
            } catch (RuntimeException unavailable) {
                links.clear();
            }
            var result = java.util.List.copyOf(links.values());
            post(() -> {
                if (request != loadGeneration || result.equals(rendered)) return;
                rendered = result;
                shortcuts.removeAllViews();
                all.setText(result.isEmpty() ? word("Preferiti", "Favoris", "Bookmarks", "Favoritos")
                        : word("Tutti i preferiti", "Tous les favoris", "All bookmarks", "Todos los favoritos"));
                int width = getResources().getConfiguration().screenWidthDp;
                int columns = width < 360 || getResources().getConfiguration().fontScale >= 1.5f ? 3 : 4;
                for (int i = 0; i < result.size(); i += columns) {
                    var row = new LinearLayout(getContext());
                    row.setGravity(Gravity.CENTER_HORIZONTAL);
                    shortcuts.addView(row, new LinearLayout.LayoutParams(-1, -2));
                    for (int j = 0; j < columns; j++) {
                        int index = i + j;
                        android.view.View cell = index < result.size()
                                ? tile(result.get(index)) : new android.widget.Space(getContext());
                        var size = new LinearLayout.LayoutParams(0, index < result.size() ? -2 : 0, 1);
                        size.setMargins(dp(2), dp(4), dp(2), dp(4));
                        row.addView(cell, size);
                    }
                }
            });
        });
    }

    private android.view.View tile(Shortcut shortcut) {
        var item = new LinearLayout(getContext());
        item.setOrientation(LinearLayout.VERTICAL);
        item.setGravity(Gravity.CENTER_HORIZONTAL);
        item.setPadding(dp(2), dp(6), dp(2), dp(6));
        item.setMinimumHeight(dp(72));
        item.setFocusable(true);
        var ripple = new android.util.TypedValue();
        if (getContext().getTheme().resolveAttribute(android.R.attr.selectableItemBackground, ripple, true))
            item.setBackgroundResource(ripple.resourceId);
        item.setContentDescription(shortcut.title());
        item.setOnClickListener(v -> open.accept(shortcut.url()));
        String host = java.net.URI.create(shortcut.url()).getHost();
        String letter = host.replaceFirst("^www[.]", "").substring(0, 1).toUpperCase(java.util.Locale.ROOT);
        TextView icon = label(letter, 20);
        icon.setTypeface(Typeface.DEFAULT, Typeface.BOLD);
        icon.setImportantForAccessibility(IMPORTANT_FOR_ACCESSIBILITY_NO);
        var circle = new GradientDrawable();
        circle.setShape(GradientDrawable.OVAL);
        circle.setColor(UiPrefs.card(getContext()));
        icon.setBackground(circle);
        item.addView(icon, new LinearLayout.LayoutParams(dp(48), dp(48)));
        var text = label(shortcut.title(), 13);
        text.setPadding(0, dp(4), 0, 0);
        text.setMaxLines(2);
        text.setEllipsize(android.text.TextUtils.TruncateAt.END);
        text.setImportantForAccessibility(IMPORTANT_FOR_ACCESSIBILITY_NO);
        item.addView(text, new LinearLayout.LayoutParams(-1, -2));
        return item;
    }
    private Button button(String text, Runnable click) {
        var b = new Button(getContext(), null, android.R.attr.borderlessButtonStyle);
        b.setTextColor(UiPrefs.textColor(getContext()));
        var pill = new GradientDrawable();
        pill.setColor(UiPrefs.card(getContext()));
        pill.setCornerRadius(dp(18));
        int accent = UiPrefs.dark(getContext()) ? 0x3355dcb3 : 0x22007860;
        b.setBackground(new android.graphics.drawable.RippleDrawable(
                android.content.res.ColorStateList.valueOf(accent), pill, null));
        b.setPadding(dp(16), dp(4), dp(16), dp(4));
        b.setMinimumWidth(dp(48));
        b.setText(text);
        b.setAllCaps(false);
        b.setMinHeight(dp(48));
        b.setOnClickListener(v -> click.run());
        return b;
    }
    private LinearLayout.LayoutParams centered() {
        var params = new LinearLayout.LayoutParams(-2, -2);
        params.gravity = Gravity.CENTER_HORIZONTAL;
        params.topMargin = dp(8);
        return params;
    }
    private TextView label(String text, int sp) {
        var t = new TextView(getContext());
        t.setText(text);
        t.setTextSize(sp);
        t.setTextColor(UiPrefs.dark(getContext()) ? Color.WHITE : Color.rgb(25, 45, 59));
        t.setGravity(Gravity.CENTER);
        return t;
    }
    private int dp(int value) {
        return Math.round(value * getResources().getDisplayMetrics().density);
    }
    private String word(String it, String fr, String en, String es) {
        return switch (UiPrefs.language(getContext())) {
            case "it" -> it;
            case "fr" -> fr;
            case "es" -> es;
            default -> en;
        };
    }
}
