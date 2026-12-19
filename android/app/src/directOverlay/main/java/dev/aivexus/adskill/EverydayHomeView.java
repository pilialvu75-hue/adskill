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
    private final java.util.function.Function<String, String> validate;
    private final java.util.function.Consumer<String> open;
    private long loadGeneration;
    private java.util.List<String> rendered = java.util.List.of();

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
        content.addView(button(word("Preferiti", "Favoris", "Bookmarks", "Favoritos"),
                openSaved), centered());
    }

    public void refreshShortcuts() {
        long request = ++loadGeneration;
        SavedLinkDatabase.IO.execute(() -> {
            var links = new java.util.LinkedHashSet<String>();
            try {
                for (var entry : SavedLinkDatabase.get(getContext()).page("", 0).links) {
                    String link = validate.apply(entry.url);
                    if (link != null) links.add(link);
                    if (links.size() == 4) break;
                }
            } catch (RuntimeException unavailable) {
                links.clear();
            }
            var result = java.util.List.copyOf(links);
            post(() -> {
                if (request != loadGeneration || result.equals(rendered)) return;
                rendered = result;
                shortcuts.removeAllViews();
                for (int i = 0; i < result.size(); i += 2) {
                    var pair = new LinearLayout(getContext());
                    pair.setGravity(Gravity.CENTER_HORIZONTAL);
                    shortcuts.addView(pair, new LinearLayout.LayoutParams(-1, -2));
                    for (int j = i; j < Math.min(i + 2, result.size()); j++) {
                        String link = result.get(j);
                        // Show only the verified origin, never the saved path, query or private title.
                        var uri = java.net.URI.create(link);
                        String name = uri.getHost() + (uri.getPort() < 0 ? "" : ":" + uri.getPort());
                        var item = button(name, () -> open.accept(link));
                        item.setSingleLine(true);
                        item.setEllipsize(android.text.TextUtils.TruncateAt.END);
                        var cell = new LinearLayout.LayoutParams(0, -2, 1);
                        cell.setMargins(dp(4), dp(3), dp(4), dp(3));
                        pair.addView(item, cell);
                    }
                }
            });
        });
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
