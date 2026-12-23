package dev.aivexus.adskill;

import android.app.Activity;
import android.app.Dialog;
import android.content.res.ColorStateList;
import android.graphics.Color;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.graphics.drawable.RippleDrawable;
import android.text.TextUtils;
import android.view.Gravity;
import android.view.View;
import android.view.Window;
import android.view.WindowManager;
import android.widget.Button;
import android.widget.FrameLayout;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;
import java.net.URI;
import java.util.List;

/** Shared, display-only browser chrome. No renderer, pixels, storage or network. */
public final class BrowserTabOverview {
    public record Card(int number, String title, String host, boolean selected, boolean protectedTab,
                       Runnable open, Runnable close) {}

    private static final int PANEL = 0xff16131e, INK = 0xfff8f4ff, MUTED = 0xffd0c6dc;
    private static final int PURPLE = 0xffc7a8ff, TILE = 0xff30293c, NEUTRAL = 0xff272233;

    public static String host(String url) {
        try {
            var uri = URI.create(url);
            if (!"https".equals(uri.getScheme()) || uri.getHost() == null) return "";
            int port = uri.getPort();
            return uri.getHost() + (port == -1 || port == 443 ? "" : ":" + port);
        } catch (IllegalArgumentException ex) { return ""; }
    }

    public static void show(Activity owner, List<Card> cards, Runnable addTab,
                            Runnable reopen, String reopenLabel) {
        var dialog = new Dialog(owner);
        dialog.requestWindowFeature(Window.FEATURE_NO_TITLE);
        var shell = new LinearLayout(owner);
        shell.setOrientation(LinearLayout.VERTICAL);
        shell.setBackgroundColor(PANEL);
        var header = new LinearLayout(owner);
        header.setGravity(Gravity.CENTER_VERTICAL);
        header.setPadding(dp(owner, 12), dp(owner, 8), dp(owner, 16), dp(owner, 6));
        var back = action(owner, "‹", "Torna al browser", NEUTRAL, INK);
        back.setOnClickListener(v -> dialog.dismiss());
        header.addView(back, new LinearLayout.LayoutParams(dp(owner, 48), dp(owner, 48)));
        var heading = text(owner, "Schede · " + cards.size(), 24, INK);
        heading.setContentDescription("Scegli scheda");
        heading.setPadding(dp(owner, 14), 0, 0, 0);
        heading.setTypeface(null, Typeface.BOLD);
        header.addView(heading, new LinearLayout.LayoutParams(0, -2, 1));
        shell.addView(header, new LinearLayout.LayoutParams(-1, -2));

        if (reopen != null) {
            var undo = action(owner, reopenLabel, reopenLabel, NEUTRAL, INK);
            undo.setOnClickListener(v -> { dialog.dismiss(); reopen.run(); });
            var size = new LinearLayout.LayoutParams(-1, dp(owner, 48));
            size.setMargins(dp(owner, 16), 0, dp(owner, 16), dp(owner, 4));
            shell.addView(undo, size);
        }

        var scroll = new ScrollView(owner);
        scroll.setFillViewport(false);
        var list = new LinearLayout(owner);
        list.setOrientation(LinearLayout.VERTICAL);
        list.setPadding(dp(owner, 10), dp(owner, 3), dp(owner, 10), dp(owner, 6));
        scroll.addView(list);
        shell.addView(scroll, new LinearLayout.LayoutParams(-1, 0, 1));
        for (int i = 0; i < cards.size(); i += 2) {
            var row = new LinearLayout(owner);
            list.addView(row, new LinearLayout.LayoutParams(-1, -2));
            for (int j = i; j < Math.min(i + 2, cards.size()); j++) {
                Card data = cards.get(j);
                var card = new FrameLayout(owner);
                var size = new LinearLayout.LayoutParams(0, dp(owner, 216), 1);
                size.setMargins(dp(owner, 5), dp(owner, 5), dp(owner, 5), dp(owner, 5));
                row.addView(card, size);

                var open = new LinearLayout(owner);
                open.setOrientation(LinearLayout.VERTICAL);
                open.setBackground(ripple(owner, TILE, data.selected() ? PURPLE : 0xff5a5068, 20, data.selected() ? 3 : 1));
                open.setPadding(dp(owner, 5), dp(owner, 5), dp(owner, 5), dp(owner, 7));
                String title = label(data);
                open.setContentDescription("Apri scheda " + data.number() + ": " + title
                        + (data.selected() ? ", scheda attiva" : ""));
                open.setSelected(data.selected());
                open.setFocusable(true);
                open.setOnClickListener(v -> { dialog.dismiss(); data.open().run(); });
                card.addView(open, new FrameLayout.LayoutParams(-1, -1));

                var picture = text(owner, data.protectedTab() ? "▣" : "▤", 43, data.selected() ? PURPLE : MUTED);
                picture.setGravity(Gravity.CENTER);
                picture.setBackground(shape(owner, NEUTRAL, NEUTRAL, 15, 0));
                picture.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);
                open.addView(picture, new LinearLayout.LayoutParams(-1, 0, 1));

                var caption = text(owner, title, 15, INK);
                caption.setPadding(dp(owner, 8), dp(owner, 5), dp(owner, 7), 0);
                caption.setMaxLines(2);
                caption.setEllipsize(TextUtils.TruncateAt.END);
                open.addView(caption, new LinearLayout.LayoutParams(-1, -2));
                String subtitle = data.protectedTab() ? "Anteprima nascosta"
                        : data.selected() ? "Scheda attiva"
                        : !data.host().isBlank() && !title.equalsIgnoreCase(data.host()) ? data.host() : "Scheda " + data.number();
                var meta = text(owner, subtitle, 12, MUTED);
                meta.setPadding(dp(owner, 8), dp(owner, 2), dp(owner, 7), 0);
                meta.setSingleLine(true);
                meta.setEllipsize(TextUtils.TruncateAt.END);
                open.addView(meta, new LinearLayout.LayoutParams(-1, -2));

                var close = action(owner, "×", "Chiudi scheda " + data.number(), PANEL, INK);
                var closeSize = new FrameLayout.LayoutParams(dp(owner, 48), dp(owner, 48), Gravity.TOP | Gravity.END);
                closeSize.setMargins(dp(owner, 6), dp(owner, 6), dp(owner, 6), dp(owner, 6));
                card.addView(close, closeSize);
                close.setOnClickListener(v -> { dialog.dismiss(); data.close().run(); });
            }
            if (i + 1 == cards.size()) {
                var spacer = new LinearLayout.LayoutParams(0, 1, 1);
                spacer.setMargins(dp(owner, 5), 0, dp(owner, 5), 0);
                row.addView(new View(owner), spacer);
            }
        }
        var footer = new FrameLayout(owner);
        shell.addView(footer, new LinearLayout.LayoutParams(-1, dp(owner, 76)));
        var plus = action(owner, "+", "Aggiungi una scheda", PURPLE, PANEL);
        plus.setEnabled(addTab != null);
        plus.setAlpha(addTab != null ? 1f : .45f);
        var plusSize = new FrameLayout.LayoutParams(dp(owner, 56), dp(owner, 56), Gravity.END | Gravity.CENTER_VERTICAL);
        plusSize.setMarginEnd(dp(owner, 17));
        footer.addView(plus, plusSize);
        plus.setOnClickListener(v -> { if (addTab != null) { dialog.dismiss(); addTab.run(); } });

        dialog.setContentView(shell);
        Window window = dialog.getWindow();
        boolean mandatory = cards.stream().anyMatch(Card::protectedTab);
        if (mandatory) ScreenshotProtection.apply(owner.getWindow(), true);
        ScreenshotProtection.apply(window, mandatory);
        dialog.show();
        if (window != null) {
            window.setBackgroundDrawableResource(android.R.color.transparent);
            window.setLayout(WindowManager.LayoutParams.MATCH_PARENT, WindowManager.LayoutParams.MATCH_PARENT);
        }
    }

    private static String label(Card card) {
        if (card.protectedTab()) return "Scheda protetta";
        String title = card.title().replaceAll("[\\p{Cc}\\p{Cf}]", "").strip();
        if (!title.isEmpty()) return title.substring(0, Math.min(title.length(), 100));
        return card.host().isBlank() ? "Nuova scheda" : card.host();
    }

    private static TextView text(Activity owner, String value, int size, int color) {
        var view = new TextView(owner);
        view.setText(value);
        view.setTextSize(size);
        view.setTextColor(color);
        return view;
    }

    private static Button action(Activity owner, String label, String accessible, int background, int color) {
        var button = new Button(owner);
        button.setAllCaps(false);
        button.setText(label);
        button.setTextSize(label.length() == 1 ? 26 : 15);
        button.setTextColor(color);
        button.setPadding(0, 0, 0, 0);
        button.setContentDescription(accessible);
        button.setBackground(ripple(owner, background, background, label.length() == 1 ? 48 : 16, 0));
        return button;
    }

    private static GradientDrawable shape(Activity owner, int color, int border, int radius, int stroke) {
        var body = new GradientDrawable();
        body.setColor(color);
        body.setCornerRadius(dp(owner, radius));
        if (stroke != 0) body.setStroke(dp(owner, stroke), border);
        return body;
    }

    private static RippleDrawable ripple(Activity owner, int color, int border, int radius, int stroke) {
        return new RippleDrawable(ColorStateList.valueOf(0x33ffffff),
                shape(owner, color, border, radius, stroke), shape(owner, Color.WHITE, Color.WHITE, radius, 0));
    }

    private static int dp(Activity owner, int value) {
        return Math.round(owner.getResources().getDisplayMetrics().density * value);
    }
}
