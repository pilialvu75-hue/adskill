package dev.aivexus.geckoprobe;

import android.app.Activity;
import android.content.Intent;
import android.graphics.Color;
import android.os.Bundle;
import android.view.WindowManager;
import android.widget.Button;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;
import dev.aivexus.adskill.BrowserStart;
import java.util.HashSet;

/** Non-exported, one-shot redacted view. No browser/session access and no capture API. */
public final class NexusScreenshotActivity extends Activity {
    private static final int BG = 0xff162134;
    private static final int LIMIT = 4;
    private static final String IDS = "summaryIds", PRESETS = "summaryPresets", MEMBERS = "summaryMembers",
            CUSTOM = "summaryCustom", COUNT = "summaryCount";

    static Intent intent(Activity owner, NexusGroupDialog.Summary data) {
        return new Intent(owner, NexusScreenshotActivity.class)
                .putExtra(IDS, data.ids()).putExtra(PRESETS, data.presets())
                .putExtra(MEMBERS, data.members()).putExtra(CUSTOM, data.custom())
                .putExtra(COUNT, data.count());
    }
    private String tr(String it, String fr, String en, String es) {
        return switch (BrowserStart.language(this)) {
            case "it" -> it;
            case "fr" -> fr;
            case "es" -> es;
            default -> en;
        };
    }
    @Override public void onCreate(Bundle restored) {
        super.onCreate(restored);
        // No persistence or recovery: only a fresh explicit owner preview is allowed.
        if (restored != null) { finish(); return; }
        Intent request = getIntent();
        if (request == null) { finish(); return; }
        int[] ids = request.getIntArrayExtra(IDS);
        int[] presets = request.getIntArrayExtra(PRESETS);
        boolean[] members = request.getBooleanArrayExtra(MEMBERS);
        boolean[] custom = request.getBooleanArrayExtra(CUSTOM);
        int count = request.getIntExtra(COUNT, -1);
        if (!valid(ids, presets, members, custom, count)) { finish(); return; }
        setIntent(new Intent()); // Do not retain extras beyond this one view.
        var window = getWindow();
        window.setBackgroundDrawable(new android.graphics.drawable.ColorDrawable(BG));
        window.setStatusBarColor(BG);
        window.setNavigationBarColor(BG);
        window.addFlags(WindowManager.LayoutParams.FLAG_DRAWS_SYSTEM_BAR_BACKGROUNDS);
        // Never clear inherited security or change Android/device policy.
        var shell = new LinearLayout(this);
        shell.setOrientation(LinearLayout.VERTICAL);
        shell.setBackgroundColor(BG);
        shell.setPadding(24, 24, 24, 24);
        shell.setSaveEnabled(false);
        var scroll = new ScrollView(this);
        scroll.setSaveEnabled(false);
        scroll.setFillViewport(true);
        var panel = new LinearLayout(this);
        panel.setOrientation(LinearLayout.VERTICAL);
        panel.setSaveEnabled(false);
        scroll.addView(panel);
        shell.addView(scroll, new LinearLayout.LayoutParams(-1, 0, 1));
        line(panel, "AIVEXUS Nexus · " + tr("Anteprima screenshot", "Aperçu capture", "Screenshot preview", "Vista previa de captura"), true);
        line(panel, tr("Anteprima condivisibile · solo etichette e conteggi",
                "Aperçu partageable · étiquettes et décomptes uniquement",
                "Shareable preview · labels and counts only",
                "Vista previa compartible · solo etiquetas y recuentos"), false);
        for (int i = 0; i < ids.length; i++) {
            String label = tr("Scheda ", "Onglet ", "Tab ", "Pestaña ") + ids[i];
            if (custom[i]) label += tr(" · Etichetta personalizzata", " · Étiquette personnalisée",
                    " · Custom label", " · Etiqueta personalizada");
            else if (presets[i] != NexusGroup.Alias.NONE.ordinal()) label += " · " + preset(NexusGroup.Alias.values()[presets[i]]);
            label += members[i] ? tr(" · Nel gruppo", " · Dans le groupe", " · In group", " · En el grupo")
                    : tr(" · Non selezionata", " · Non sélectionné", " · Not selected", " · No seleccionada");
            line(panel, label, false);
        }
        line(panel, tr("Messaggi locali: ", "Messages locaux : ", "Local messages: ", "Mensajes locales: ") + count, false);
        line(panel, tr("Testo, cronologia, URL, titoli dei siti, repository e credenziali non mostrati.",
                "Texte, historique, URL, titres des sites, dépôts et identifiants non affichés.",
                "Text, history, URLs, site titles, repositories and credentials are not shown.",
                "No se muestran textos, historial, URL, títulos de sitios, repositorios ni credenciales."), false);
        line(panel, tr("Account non collegati. Nulla viene inviato automaticamente.",
                "Comptes non liés. Aucun envoi automatique.",
                "Accounts not connected. Nothing is sent automatically.",
                "Cuentas no conectadas. No se envía nada automáticamente."), false);
        var close = new Button(this);
        close.setText(tr("Torna al gruppo protetto", "Retour au groupe protégé", "Return to protected group", "Volver al grupo protegido"));
        close.setAllCaps(false);
        close.setOnClickListener(v -> finish());
        shell.addView(close, new LinearLayout.LayoutParams(-1, -2));
        setContentView(shell);
    }
    private static boolean valid(int[] ids, int[] presets, boolean[] members, boolean[] custom, int count) {
        if (ids == null || presets == null || members == null || custom == null || count < 0 || count > 20
                || ids.length == 0 || ids.length > LIMIT || ids.length != presets.length
                || ids.length != members.length || ids.length != custom.length) return false;
        var seen = new HashSet<Integer>();
        for (int i = 0; i < ids.length; i++)
            if (ids[i] <= 0 || !seen.add(ids[i]) || presets[i] < 0 || presets[i] >= NexusGroup.Alias.values().length
                    || (custom[i] && presets[i] != NexusGroup.Alias.NONE.ordinal())) return false;
        return true;
    }
    private String preset(NexusGroup.Alias alias) {
        return switch (alias) {
            case DUDU -> "Dudù";
            case CHATGPT -> "ChatGPT";
            case GEMINI -> "Gemini";
            case CLAUDE -> "Claude";
            case GROK -> "Grok";
            case GITHUB -> "GitHub";
            case AI_CODER -> "AI Coder";
            case WHATSAPP -> "WhatsApp";
            case YOUTUBE -> "YouTube";
            case NONE -> "";
        };
    }
    private void line(LinearLayout panel, String text, boolean heading) {
        var row = new TextView(this);
        row.setSaveEnabled(false);
        row.setText(text);
        row.setTextSize(heading ? 22 : 16);
        row.setTextColor(Color.WHITE);
        row.setPadding(12, 12, 12, 8);
        panel.addView(row);
    }
    @Override protected void onStop() {
        // If the user leaves this preview, do not resurrect it from recents.
        super.onStop();
        if (!isFinishing()) finish();
    }
}
