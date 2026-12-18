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
    private static final String HIDE_DNS = "everyday_home_hide_dns";
    private final TextView dns;
    private final Button toggle;
    public EverydayHomeView(Context context, Runnable focusSearch, Runnable openSaved) {
        super(context);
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
        var search = button(word("Cerca o scrivi un indirizzo", "Rechercher ou saisir une adresse",
                "Search or enter an address", "Buscar o escribir una dirección"), focusSearch);
        var searchParams = new LinearLayout.LayoutParams(-1, -2);
        searchParams.topMargin = dp(18);
        content.addView(search, searchParams);
        content.addView(button(word("Link salvati", "Liens enregistrés", "Saved links", "Enlaces guardados"),
                openSaved), new LinearLayout.LayoutParams(-1, -2));
        dns = label("", 17);
        dns.setPadding(0, dp(18), 0, dp(4));
        content.addView(dns);
        toggle = button("", () -> {
            boolean hidden = UiPrefs.preferences(context).getBoolean(HIDE_DNS, false);
            UiPrefs.preferences(context).edit().putBoolean(HIDE_DNS, !hidden).apply();
            refreshStats();
        });
        content.addView(toggle);
        refreshStats();
    }
    public void refreshStats() {
        var prefs = UiPrefs.preferences(getContext());
        boolean hidden = prefs.getBoolean(HIDE_DNS, false);
        dns.setVisibility(hidden ? GONE : VISIBLE);
        if (!hidden) {
            var locale = getResources().getConfiguration().getLocales().get(0);
            String count = java.text.NumberFormat.getIntegerInstance(locale).format(prefs.getLong("blocked", 0L));
            dns.setText(word("Richieste DNS bloccate: ", "Requêtes DNS bloquées : ",
                    "Blocked DNS requests: ", "Solicitudes DNS bloqueadas: ") + count);
        }
        toggle.setText(hidden ? word("Mostra statistiche DNS", "Afficher les statistiques DNS", "Show DNS statistics", "Mostrar estadísticas DNS")
                : word("Nascondi statistiche DNS", "Masquer les statistiques DNS", "Hide DNS statistics", "Ocultar estadísticas DNS"));
    }
    private Button button(String text, Runnable click) {
        var b = new Button(getContext());
        b.setText(text);
        b.setAllCaps(false);
        b.setMinHeight(dp(48));
        b.setOnClickListener(v -> click.run());
        return b;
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
        return switch (getResources().getConfiguration().getLocales().get(0).getLanguage()) {
            case "it" -> it;
            case "fr" -> fr;
            case "es" -> es;
            default -> en;
        };
    }
}
