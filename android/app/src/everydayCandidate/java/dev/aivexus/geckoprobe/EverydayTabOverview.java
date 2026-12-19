package dev.aivexus.geckoprobe;

import android.app.Activity;
import android.app.AlertDialog;
import android.graphics.Color;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.view.Gravity;
import android.widget.Button;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;
import java.net.URI;
import java.util.List;

/** Display-only tab chooser. No engine/screenshot/network access. */
final class EverydayTabOverview {
    record Card(int number, String title, String host, boolean selected, boolean managed,
                Runnable open, Runnable close) {}

    static String host(String url) {
        try {
            var uri = URI.create(url);
            if (!"https".equals(uri.getScheme()) || uri.getHost() == null) return "";
            int port = uri.getPort();
            return uri.getHost() + (port == -1 || port == 443 ? "" : ":" + port);
        } catch (IllegalArgumentException ex) { return ""; }
    }

    static void show(Activity owner, List<Card> cards, Runnable addTab,
                     Runnable reopen, String reopenLabel) {
        var list = new LinearLayout(owner);
        list.setOrientation(LinearLayout.VERTICAL);
        list.setPadding(dp(owner, 12), dp(owner, 8), dp(owner, 12), dp(owner, 8));
        var scroll = new ScrollView(owner);
        scroll.addView(list);
        var dialog = new AlertDialog.Builder(owner).setTitle("Scegli scheda").setView(scroll)
                .setNegativeButton("Chiudi", null)
                .setPositiveButton("+ Nuova scheda", (d, i) -> { if (addTab != null) addTab.run(); })
                .create();
        if (reopen != null) {
            var undo = new Button(owner);
            undo.setAllCaps(false);
            undo.setText(reopenLabel);
            undo.setOnClickListener(v -> { dialog.dismiss(); reopen.run(); });
            list.addView(undo, new LinearLayout.LayoutParams(-1, dp(owner, 48)));
        }
        for (int i = 0; i < cards.size(); i += 2) {
            var row = new LinearLayout(owner);
            list.addView(row);
            for (int j = i; j < Math.min(i + 2, cards.size()); j++) {
                Card data = cards.get(j);
                var card = new LinearLayout(owner);
                int p = dp(owner, 8);
                card.setPadding(p, p, p, p);
                card.setOrientation(LinearLayout.VERTICAL);
                var border = new GradientDrawable();
                border.setCornerRadius(dp(owner, 10));
                border.setColor(data.selected() ? 0x203484e4 : Color.TRANSPARENT);
                border.setStroke(dp(owner, data.selected() ? 3 : 1), data.selected() ? 0xff3484e4 : 0xff888888);
                card.setBackground(border);
                var size = new LinearLayout.LayoutParams(0, -2, 1);
                size.setMargins(dp(owner, 4), dp(owner, 4), dp(owner, 4), dp(owner, 4));
                row.addView(card, size);

                var open = new Button(owner);
                String label = data.managed() ? "AIVEXUS · accesso protetto"
                        : !data.title().isBlank() ? data.title()
                        : !data.host().isBlank() ? data.host() : "Nuova scheda";
                open.setAllCaps(false);
                open.setText(label);
                open.setContentDescription("Apri scheda " + data.number() + ": " + label);
                open.setMaxLines(2);
                open.setEllipsize(android.text.TextUtils.TruncateAt.END);
                open.setSelected(data.selected());
                open.setOnClickListener(v -> { dialog.dismiss(); data.open().run(); });
                card.addView(open, new LinearLayout.LayoutParams(-1, dp(owner, 62)));

                var summary = new TextView(owner);
                summary.setText(data.selected() ? "Scheda attiva" : "Scheda " + data.number());
                summary.setGravity(Gravity.CENTER_HORIZONTAL);
                if (data.selected()) summary.setTypeface(null, Typeface.BOLD);
                card.addView(summary, new LinearLayout.LayoutParams(-1, -2));

                var placeholder = new TextView(owner);
                placeholder.setText(data.managed() ? "Anteprima nascosta" : "Anteprima non disponibile");
                placeholder.setGravity(Gravity.CENTER);
                card.addView(placeholder, new LinearLayout.LayoutParams(-1, dp(owner, 48)));

                var close = new Button(owner);
                close.setText("×");
                close.setContentDescription("Chiudi scheda " + data.number());
                close.setOnClickListener(v -> { dialog.dismiss(); data.close().run(); });
                card.addView(close, new LinearLayout.LayoutParams(-1, dp(owner, 48)));
            }
            if (i + 1 == cards.size()) row.addView(new android.view.View(owner), new LinearLayout.LayoutParams(0, 1, 1));
        }
        dialog.show();
        dialog.getButton(AlertDialog.BUTTON_POSITIVE).setEnabled(addTab != null);
    }

    private static int dp(Activity owner, int value) {
        return Math.round(owner.getResources().getDisplayMetrics().density * value);
    }
}
