package dev.aivexus.geckoprobe;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.ClipData;
import android.content.ClipboardManager;
import android.os.PersistableBundle;
import android.text.InputFilter;
import android.text.InputType;
import android.view.View;
import android.view.WindowManager;
import android.view.inputmethod.EditorInfo;
import android.widget.EditText;
import android.widget.ScrollView;
import android.widget.TextView;
import android.widget.Toast;
import dev.aivexus.adskill.BrowserStart;
import java.util.ArrayList;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.function.IntConsumer;
import java.util.function.Supplier;

/** Native workspace prototype. Does not read browser documents, URLs, titles, DOM, cookies, or accounts. */
final class NexusGroupDialog {
    private final Activity host;
    private final NexusGroup group;
    private final Supplier<List<Integer>> live;
    private final IntConsumer openTab;
    NexusGroupDialog(Activity host, NexusGroup group, Supplier<List<Integer>> live, IntConsumer openTab) {
        this.host = host; this.group = group; this.live = live; this.openTab = openTab;
    }
    private String tr(String it, String fr, String en, String es) {
        return switch (BrowserStart.language(host)) {
            case "it" -> it;
            case "fr" -> fr;
            case "es" -> es;
            default -> en;
        };
    }
    private String label(int id) {
        return tr("Scheda ", "Onglet ", "Tab ", "Pestaña ") + id;
    }
    private String cancel() { return tr("Annulla", "Annuler", "Cancel", "Cancelar"); }
    private boolean active() { return !host.isFinishing() && !host.isDestroyed(); }
    private void notice(String message) { Toast.makeText(host, message, Toast.LENGTH_SHORT).show(); }
    private String manualWarning() {
        return tr("Solo contenuto scelto da te. Non inserire credenziali o dati privati. Il copia usa gli appunti di sistema: nessun invio o incollaggio automatico.",
                "Contenu choisi par vous uniquement. N’insérez ni identifiants ni données privées. La copie utilise le presse-papiers système : aucun envoi ni collage automatique.",
                "Only content you choose. Do not enter credentials or private data. Copy uses the system clipboard: nothing is sent or pasted automatically.",
                "Solo contenido elegido por ti. No introduzcas credenciales ni datos privados. La copia usa el portapapeles: no se envía ni pega automáticamente.");
    }
    private void secure(AlertDialog dialog) {
        if (dialog.getWindow() != null) dialog.getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
    }
    void show() {
        if (!active()) return;
        var ids = new ArrayList<>(live.get());
        var chosen = new LinkedHashSet<>(group.participants(ids));
        var names = ids.stream().map(this::label).toArray(String[]::new);
        boolean[] checked = new boolean[ids.size()];
        for (int i = 0; i < ids.size(); i++) checked[i] = chosen.contains(ids.get(i));
        var d = new AlertDialog.Builder(host)
                .setTitle("AIVEXUS Nexus")
                .setMultiChoiceItems(names, checked, (dlg, which, selected) -> {
                    if (selected) chosen.add(ids.get(which)); else chosen.remove(ids.get(which));
                })
                .setNegativeButton(cancel(), null)
                .setNeutralButton(tr("Svuota gruppo", "Vider le groupe", "Clear group", "Vaciar grupo"),
                        (dlg, w) -> group.clear())
                .setPositiveButton(tr("Apri gruppo", "Ouvrir le groupe", "Open group", "Abrir grupo"),
                        (dlg, w) -> {
                            if (group.select(chosen, live.get())) workspace();
                            else notice(tr("Schede cambiate. Riprova.", "Onglets modifiés. Réessayez.",
                                    "Tabs changed. Try again.", "Pestañas cambiadas. Reintenta."));
                        }).show();
        secure(d);
    }
    private void workspace() {
        var ids = group.participants(live.get());
        if (!active()) return;
        if (ids.isEmpty()) { notice(tr("Nessuna scheda scelta", "Aucun onglet choisi",
                "No selected tabs", "Ninguna pestaña elegida")); return; }
        var rows = new ArrayList<String>();
        for (int id : ids) rows.add(tr("Apri ", "Ouvrir ", "Open ", "Abrir ") + label(id));
        rows.add(tr("Prepara testo o link per una scheda", "Préparer du texte ou un lien pour un onglet",
                "Prepare text or link for a tab", "Preparar texto o enlace para una pestaña"));
        rows.add(tr("AI Coder · canale non collegato", "AI Coder · canal non connecté",
                "AI Coder · channel not connected", "AI Coder · canal sin conexión"));
        var d = new AlertDialog.Builder(host)
                .setTitle(tr("Nexus · gruppo locale (nessun account collegato)",
                        "Nexus · groupe local (aucun compte lié)", "Nexus · local group (no connected accounts)",
                        "Nexus · grupo local (sin cuentas conectadas)"))
                .setItems(rows.toArray(String[]::new), (dlg, which) -> {
                    if (which < ids.size()) {
                        int id = ids.get(which);
                        if (group.participants(live.get()).contains(id)) openTab.accept(id);
                    } else if (which == ids.size()) chooseRecipient();
                    else notice(tr("Canale nativo futuro; nessuna connessione attiva.",
                            "Canal natif futur ; aucune connexion active.",
                            "Future native channel; no active connection.",
                            "Canal nativo futuro; sin conexión activa."));
                })
                .setNeutralButton(tr("Modifica gruppo", "Modifier le groupe", "Edit group", "Editar grupo"),
                        (dlg, w) -> show())
                .setNegativeButton(tr("Chiudi", "Fermer", "Close", "Cerrar"), null).show();
        secure(d);
    }
    private void chooseRecipient() {
        var ids = group.participants(live.get());
        if (ids.isEmpty() || !active()) return;
        var d = new AlertDialog.Builder(host).setTitle(tr("Destinatario manuale", "Destinataire manuel",
                "Manual recipient", "Destinatario manual"))
                .setItems(ids.stream().map(this::label).toArray(String[]::new), (dlg, which) ->
                        chooseKind(ids.get(which))).setNegativeButton(cancel(), null).show();
        secure(d);
    }
    private void chooseKind(int recipient) {
        if (!active() || !group.participants(live.get()).contains(recipient)) return;
        String[] kinds = {tr("Testo inserito da te", "Texte saisi par vous", "Text entered by you", "Texto introducido por ti"),
                tr("Link HTTPS pubblico inserito da te", "Lien HTTPS public saisi par vous", "Public HTTPS link entered by you",
                        "Enlace HTTPS público introducido por ti")};
        var d = new AlertDialog.Builder(host).setTitle(label(recipient))
                .setItems(kinds, (dlg, which) -> edit(recipient, NexusGroup.Kind.values()[which]))
                .setNegativeButton(cancel(), null).show();
        secure(d);
    }
    private void edit(int recipient, NexusGroup.Kind kind) {
        if (!active() || !group.participants(live.get()).contains(recipient)) return;
        var input = new EditText(host);
        input.setSaveEnabled(false);
        input.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO);
        input.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_MULTI_LINE
                | InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
        input.setImeOptions(EditorInfo.IME_FLAG_NO_PERSONALIZED_LEARNING);
        input.setFilters(new InputFilter[] { new InputFilter.LengthFilter(2000) });
        input.setMaxLines(5);
        var d = new AlertDialog.Builder(host)
                .setTitle(label(recipient))
                .setMessage(manualWarning()).setView(input)
                .setNegativeButton(cancel(), (dlg, w) -> input.setText(""))
                .setPositiveButton(tr("Anteprima", "Aperçu", "Preview", "Vista previa"), (dlg, w) -> {
                    var preview = group.preview(recipient, kind, input.getText().toString(), live.get());
                    input.setText("");
                    if (preview == null) {
                        notice(tr("Contenuto non idoneo o scheda non più presente.", "Contenu non admissible ou onglet indisponible.",
                                "Ineligible content or tab no longer available.", "Contenido no apto o pestaña no disponible."));
                    } else confirm(preview);
                }).create();
        d.setOnDismissListener(ignored -> input.setText(""));
        d.show();
        secure(d);
    }
    private void confirm(NexusGroup.Preview preview) {
        if (!active() || !group.stillCurrent(preview, live.get())) return;
        var message = new TextView(host);
        message.setSaveEnabled(false);
        message.setPadding(24, 16, 24, 16);
        message.setText(manualWarning() + "\n\n" + preview.payload());
        var scroll = new ScrollView(host);
        scroll.addView(message);
        var d = new AlertDialog.Builder(host)
                .setTitle(tr("Anteprima → ", "Aperçu → ", "Preview → ", "Vista previa → ") + label(preview.recipient()))
                .setView(scroll).setNegativeButton(cancel(), null)
                .setPositiveButton(tr("Copia e apri scheda", "Copier et ouvrir l’onglet", "Copy and open tab",
                        "Copiar y abrir pestaña"), (dlg, w) -> {
                    if (!active() || !group.stillCurrent(preview, live.get())) return;
                    var clipboard = host.getSystemService(ClipboardManager.class);
                    if (clipboard == null) return;
                    var clip = ClipData.newPlainText("Nexus", preview.payload());
                    var extras = new PersistableBundle();
                    extras.putBoolean("android.content.extra.IS_SENSITIVE", true);
                    clip.getDescription().setExtras(extras);
                    clipboard.setPrimaryClip(clip);
                    openTab.accept(preview.recipient());
                    notice(tr("Copiato. Incolla tu, se vuoi.", "Copié. Collez vous-même si vous le souhaitez.",
                            "Copied. Paste yourself if you want.", "Copiado. Pega tú si quieres."));
                }).create();
        d.setOnDismissListener(ignored -> message.setText(""));
        d.show();
        secure(d);
    }
}
