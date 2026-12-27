package dev.aivexus.geckoprobe;

import android.app.Activity;
import dev.aivexus.adskill.ScreenshotProtection;
import android.app.AlertDialog;
import android.app.Dialog;
import android.graphics.drawable.ColorDrawable;
import java.util.Collection;
import java.util.function.BooleanSupplier;
import android.content.ClipData;
import android.content.ClipboardManager;
import android.os.PersistableBundle;
import android.text.InputFilter;
import android.text.InputType;
import android.view.View;
import android.view.WindowManager;
import android.view.inputmethod.EditorInfo;
import android.widget.EditText;
import android.widget.Button;
import android.widget.LinearLayout;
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
    private final BooleanSupplier ordinaryCaptureContext;
    private final BooleanSupplier auditForeground;
    private final SummaryLauncher summaryLauncher;
    record Summary(int[] ids, int[] presets, boolean[] members, boolean[] custom, int count) {}
    interface SummaryLauncher { void open(Summary summary, Runnable back); }
    private Dialog captureWindow;
    NexusGroupDialog(Activity host, NexusGroup group, Supplier<List<Integer>> live, IntConsumer openTab,
                     BooleanSupplier ordinaryCaptureContext, BooleanSupplier auditForeground,
                     SummaryLauncher summaryLauncher) {
        this.host = host; this.group = group; this.live = live; this.openTab = openTab;
        this.ordinaryCaptureContext = ordinaryCaptureContext; this.auditForeground = auditForeground;
        this.summaryLauncher = summaryLauncher;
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
        var alias = group.alias(id);
        String custom = group.customLabel(id);
        return tr("Scheda ", "Onglet ", "Tab ", "Pestaña ") + id + (!custom.isEmpty() ? " · " + custom
                : alias == NexusGroup.Alias.NONE ? "" : " · " + aliasName(alias));
    }
    private String aliasName(NexusGroup.Alias alias) {
        return switch (alias) {
            case NONE -> tr("Nessuna etichetta", "Aucune étiquette", "No label", "Sin etiqueta");
            case DUDU -> "Dudù";
            case CHATGPT -> "ChatGPT";
            case GEMINI -> "Gemini";
            case CLAUDE -> "Claude";
            case GROK -> "Grok";
            case GITHUB -> "GitHub";
            case AI_CODER -> "AI Coder";
            case WHATSAPP -> "WhatsApp";
            case YOUTUBE -> "YouTube";
        };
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
    private void secure(Dialog dialog) {
        if (dialog.getWindow() != null) dialog.getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
    }
    void protectIfContextChanged() {
        if (!ordinaryCaptureContext.getAsBoolean()) {
            if (captureWindow != null) secure(captureWindow);
        }
    }
    private boolean ordinaryCaptureEnabled(NexusCapturePolicy.Surface surface) {
        boolean ordinary = ordinaryCaptureContext.getAsBoolean();
        return NexusCapturePolicy.allow(ScreenshotProtection.suspended(), ordinary, surface);
    }
    private void showManagement(AlertDialog dialog, NexusCapturePolicy.Surface surface) {
        boolean allowed = ordinaryCaptureEnabled(surface);
        var window = dialog.getWindow();
        if (!allowed || window == null || (window.getAttributes().flags & WindowManager.LayoutParams.FLAG_SECURE) != 0) {
            secure(dialog);
        } else {
            // The opted-in management window covers the browser rather than exposing the page behind it.
            int bg = dev.aivexus.adskill.BrowserStart.dark(host) ? 0xff202124 : 0xfff6f8fc;
            window.setBackgroundDrawable(new ColorDrawable(bg));
            window.setWindowAnimations(0);
        }
        captureWindow = dialog;
        dialog.show();
        if (!ordinaryCaptureEnabled(surface)) secure(dialog);
        else if (window != null && (window.getAttributes().flags & WindowManager.LayoutParams.FLAG_SECURE) == 0)
            window.setLayout(WindowManager.LayoutParams.MATCH_PARENT, WindowManager.LayoutParams.MATCH_PARENT);
        protectIfContextChanged();
    }
    void show() {
        if (!active()) return;
        if (group.participants(live.get()).isEmpty()) chooseGroup(); else workspace();
    }
    private void chooseGroup() { chooseGroup(group.participants(live.get())); }
    private void chooseGroup(Collection<Integer> selection) {
        if (!active()) return;
        var ids = new ArrayList<>(live.get());
        var chosen = new LinkedHashSet<>(selection);
        chosen.retainAll(ids);
        var names = ids.stream().map(this::label).toArray(String[]::new);
        boolean[] checked = new boolean[ids.size()];
        for (int i = 0; i < ids.size(); i++) checked[i] = chosen.contains(ids.get(i));
        var d = new AlertDialog.Builder(host)
                .setTitle("AIVEXUS Nexus")
                .setMultiChoiceItems(names, checked, (dlg, which, selected) -> {
                    if (selected) chosen.add(ids.get(which)); else chosen.remove(ids.get(which));
                })
                .setNegativeButton(cancel(), null)
                .setNeutralButton(tr("Screenshot", "Capture", "Screenshot", "Captura"),
                        (dlg, w) -> captureControls(chosen, () -> chooseGroup(chosen)))
                .setPositiveButton(tr("Apri gruppo", "Ouvrir le groupe", "Open group", "Abrir grupo"),
                        (dlg, w) -> {
                            if (group.select(chosen, live.get())) workspace();
                            else notice(tr("Schede cambiate. Riprova.", "Onglets modifiés. Réessayez.",
                                    "Tabs changed. Try again.", "Pestañas cambiadas. Reintenta."));
                        }).create();
        d.setOnDismissListener(ignored -> { if (captureWindow == d) captureWindow = null; });
        showManagement(d, NexusCapturePolicy.Surface.GROUP_SETUP);
        d.getButton(AlertDialog.BUTTON_NEUTRAL).setEnabled(ordinaryCaptureContext.getAsBoolean());
    }
    private Button action(LinearLayout panel, AlertDialog dialog, String label, Runnable next) {
        var button = new Button(host);
        button.setText(label);
        button.setAllCaps(false);
        button.setOnClickListener(v -> { dialog.dismiss(); next.run(); });
        panel.addView(button);
        return button;
    }
    private void line(LinearLayout panel, String text) {
        var row = new TextView(host);
        row.setSaveEnabled(false);
        row.setText(text);
        row.setPadding(12, 12, 12, 8);
        panel.addView(row);
    }
    private void workspace() {
        var ids = group.participants(live.get());
        if (!active()) return;
        if (ids.isEmpty()) { chooseGroup(); return; }
        var panel = new LinearLayout(host);
        panel.setOrientation(LinearLayout.VERTICAL);
        panel.setPadding(12, 8, 12, 12);
        var scroll = new ScrollView(host);
        scroll.addView(panel);
        var dialog = new AlertDialog.Builder(host).setTitle("AIVEXUS Nexus")
                .setView(scroll)
                .setNeutralButton(tr("Modifica gruppo", "Modifier le groupe", "Edit group", "Editar grupo"),
                        (d, w) -> chooseGroup())
                .setNegativeButton(tr("Chiudi", "Fermer", "Close", "Cerrar"), null)
                .setPositiveButton(tr("Svuota chat", "Vider la discussion", "Clear chat", "Vaciar chat"),
                        (d, w) -> confirmClear()).create();
        line(panel, tr("Chat locale · account non collegati. Le etichette sono scelte da te, non identità verificate.",
                "Discussion locale · comptes non liés. Étiquettes choisies, identités non vérifiées.",
                "Local chat · accounts not connected. Labels are user-chosen, not verified identities.",
                "Chat local · cuentas no conectadas. Etiquetas elegidas por ti, no identidades verificadas."));
        boolean sharing = ordinaryCaptureEnabled(NexusCapturePolicy.Surface.WORKSPACE);
        line(panel, sharing
                ? tr("Protezione screenshot sospesa in questa sessione ordinaria. I messaggi visibili possono essere catturati.",
                        "Protection captures suspendue pour cette session ordinaire. Les messages visibles peuvent être capturés.",
                        "Screenshot protection paused for this ordinary session. Visible messages can be captured.",
                        "Protección de capturas pausada en esta sesión ordinaria. Se pueden capturar los mensajes visibles.")
                : tr("Chat protetta dagli screenshot.", "Discussion protégée des captures.",
                        "Chat protected from screenshots.", "Chat protegido frente a capturas."));
        var protection = action(panel, dialog, toggleLabel(sharing),
                () -> toggleCapture(this::workspace));
        protection.setEnabled(ordinaryCaptureContext.getAsBoolean());
        var capture = action(panel, dialog, captureLabel(),
                () -> requestScreenshot(group.participants(live.get()), this::workspace));
        capture.setEnabled(ordinaryCaptureContext.getAsBoolean());
        for (int id : ids) {
            action(panel, dialog, tr("Apri ", "Ouvrir ", "Open ", "Abrir ") + label(id), () -> {
                if (group.participants(live.get()).contains(id)) openTab.accept(id);
            });
        }
        action(panel, dialog, tr("Etichette partecipanti", "Étiquettes des participants", "Participant labels", "Etiquetas de participantes"),
                this::chooseAlias);
        action(panel, dialog, tr("Svuota gruppo", "Vider le groupe", "Clear group", "Vaciar grupo"),
                this::confirmClearGroup);
        action(panel, dialog, tr("Permessi repository · promemoria locali", "Droits dépôt · notes locales",
                "Repository permissions · local intentions", "Permisos repositorio · intenciones locales"), this::choosePermission);
        action(panel, dialog, tr("Audit a due revisori · manuale", "Audit à deux relecteurs · manuel",
                "Two-reviewer audit · manual", "Auditoría de dos revisores · manual"), this::auditHome);
        line(panel, tr("Conversazione (max 20 messaggi · solo memoria)", "Discussion (20 messages max · mémoire seule)",
                "Conversation (max 20 messages · memory only)", "Conversación (máx. 20 mensajes · solo memoria)"));
        action(panel, dialog, tr("Scrivi il mio messaggio", "Écrire mon message", "Write my message", "Escribir mi mensaje"),
                () -> chooseMessageKind(NexusGroup.Role.OWNER, 0));
        action(panel, dialog, tr("Incolla risposta esterna", "Coller une réponse externe", "Paste external response", "Pegar respuesta externa"),
                () -> chooseSource(NexusGroup.Role.EXTERNAL));
        action(panel, dialog, tr("Aggiungi evidenza scelta", "Ajouter un extrait choisi", "Add selected evidence", "Añadir evidencia elegida"),
                () -> chooseSource(NexusGroup.Role.EVIDENCE));
        for (var message : group.messages()) {
            String source = tr("Tu", "Vous", "You", "Tú");
            if (message.role() != NexusGroup.Role.OWNER) {
                source = tr("Scheda ", "Onglet ", "Tab ", "Pestaña ") + message.source()
                        + (!message.customLabel().isEmpty() ? " · " + message.customLabel()
                            : message.alias() == NexusGroup.Alias.NONE ? "" : " · " + aliasName(message.alias()));
                source += message.role() == NexusGroup.Role.EXTERNAL
                        ? tr(" · risposta copiata da te (non verificata)", " · réponse copiée par vous (non vérifiée)",
                            " · response pasted by you (unverified)", " · respuesta pegada por ti (no verificada)")
                        : tr(" · evidenza scelta da te", " · extrait choisi par vous", " · evidence selected by you", " · evidencia elegida por ti");
            }
            line(panel, source + "\n" + message.payload());
            var forwardButton = action(panel, dialog, tr("Inoltra con anteprima →", "Transférer avec aperçu →",
                    "Forward with preview →", "Reenviar con vista previa →"), () -> forward(message.id()));
            forwardButton.setContentDescription(tr("Inoltra messaggio ", "Transférer message ",
                    "Forward message ", "Reenviar mensaje ") + message.id());
        }
        line(panel, tr("AI Coder · canale non collegato. Nessun invio, lettura o scrittura automatica.",
                "AI Coder · canal non connecté. Aucun envoi, lecture ou écriture automatique.",
                "AI Coder · channel not connected. No automatic sending, reading or writing.",
                "AI Coder · canal sin conexión. Sin envío, lectura ni escritura automática."));
        dialog.setOnDismissListener(ignored -> {
            panel.removeAllViews();
            if (captureWindow == dialog) captureWindow = null;
        });
        showManagement(dialog, NexusCapturePolicy.Surface.WORKSPACE);
    }
    private String toggleLabel(boolean enabled) {
        return enabled ? tr("Riattiva protezione screenshot", "Rétablir protection captures",
                "Restore screenshot protection", "Restaurar protección de capturas")
                : tr("Sospendi protezione screenshot", "Suspendre protection captures",
                        "Pause screenshot protection", "Pausar protección de capturas");
    }
    private void captureControls(Collection<Integer> selected, Runnable back) {
        if (!active()) return;
        String[] actions = {toggleLabel(ScreenshotProtection.suspended()), captureLabel()};
        var d = new AlertDialog.Builder(host).setTitle(tr("Protezione screenshot", "Protection captures",
                "Screenshot protection", "Protección de capturas"))
                .setItems(actions, (dlg, which) -> {
                    if (which == 0) toggleCapture(back); else requestScreenshot(selected, back);
                }).setNegativeButton(cancel(), (dlg,w) -> back.run()).create();
        secure(d); d.show(); secure(d);
    }
    private void toggleCapture(Runnable back) {
        if (!active()) return;
        if (ScreenshotProtection.suspended()) {
            ScreenshotProtection.choose(host, false, () -> !ordinaryCaptureContext.getAsBoolean());
            back.run();
            return;
        }
        if (!ordinaryCaptureContext.getAsBoolean()) { back.run(); return; }
        var warning = new AlertDialog.Builder(host)
                .setTitle(toggleLabel(false))
                .setMessage(tr("La schermata ordinaria del gruppo potrà mostrare in uno screenshot etichette e messaggi visibili. Non condividere dati privati. Vale in tutte le schermate ordinarie ADS Kill per questa sessione, puoi riattivare la protezione; input, anteprime, repository e schede protette restano sicuri.",
                        "La vue ordinaire du groupe pourra être capturée avec étiquettes et messages visibles. Ne partagez pas de données privées. Écrans ordinaires ADS Kill pour cette session; saisies, aperçus, dépôts et onglets protégés restent sécurisés.",
                        "Screenshots of the ordinary group can include visible labels and messages. Do not share private data. Ordinary ADS Kill screens for this session; you can restore protection. Inputs, previews, repository controls and protected tabs stay secure.",
                        "Las capturas del grupo ordinario pueden incluir etiquetas y mensajes visibles. No compartas datos privados. Pantallas ordinarias ADS Kill durante esta sesión; entradas, vistas previas, repositorios y pestañas protegidas siguen seguras."))
                .setNegativeButton(cancel(), (dlg,w) -> back.run())
                .setPositiveButton(tr("Consenti in questa sessione", "Autoriser pour cette session",
                        "Allow for this session", "Permitir en esta sesión"), (dlg,w) -> {
                    ScreenshotProtection.choose(host, true, () -> !ordinaryCaptureContext.getAsBoolean());
                    back.run();
                }).create();
        secure(warning); warning.show(); secure(warning);
    }
    private String captureLabel() {
        return tr("Anteprima screenshot", "Aperçu capture", "Screenshot preview", "Vista previa de captura");
    }
    private String captureWarning() {
        return tr("Solo questo riepilogo, senza chat, link o account, può essere catturato dal telefono. Controlla le etichette prima di condividerlo. Le schermate reali e protette restano sicure.",
                "Ce seul résumé, sans discussion, lien ni compte, peut être capturé. Vérifiez les étiquettes avant partage. Les vues réelles et protégées restent sécurisées.",
                "Only this summary, with no chat, links or accounts, can be captured by your phone. Review labels before sharing. Real and protected screens stay secure.",
                "Solo este resumen, sin chat, enlaces ni cuentas, se puede capturar. Revisa las etiquetas. Las pantallas reales y protegidas siguen seguras.");
    }
    private void requestScreenshot(Collection<Integer> selected, Runnable back) {
        if (!active()) return;
        if (!ordinaryCaptureContext.getAsBoolean()) { back.run(); return; }
        var snapshot = new LinkedHashSet<>(selected);
        var warning = new AlertDialog.Builder(host).setTitle(captureLabel())
                .setMessage(captureWarning())
                .setNegativeButton(cancel(), (dlg,w) -> back.run())
                .setPositiveButton(tr("Consenti solo questa anteprima", "Autoriser cet aperçu uniquement",
                        "Allow this preview only", "Permitir solo esta vista previa"),
                        (dlg,w) -> {
                            dlg.dismiss();
                            host.getWindow().getDecorView().post(() -> showRedactedScreenshot(true, snapshot, back));
                        }).create();
        if (warning.getWindow() != null) warning.getWindow().setWindowAnimations(0);
        secure(warning);
        warning.show();
        secure(warning);
    }
    /** Only bounded tab IDs, fixed preset ordinals, booleans and count leave this dialog. */
    private void showRedactedScreenshot(boolean explicitOptIn, Collection<Integer> selected, Runnable back) {
        if (!active()) return;
        if (!NexusCapturePolicy.allow(explicitOptIn, ordinaryCaptureContext.getAsBoolean(),
                NexusCapturePolicy.Surface.REDACTED_GROUP)) { back.run(); return; }
        var ids = live.get();
        if (ids.isEmpty() || ids.size() > 4) { back.run(); return; }
        int[] serials = new int[ids.size()], presets = new int[ids.size()];
        boolean[] members = new boolean[ids.size()], custom = new boolean[ids.size()];
        for (int i = 0; i < ids.size(); i++) {
            int id = ids.get(i);
            serials[i] = id;
            custom[i] = !group.customLabel(id).isEmpty();
            presets[i] = custom[i] ? NexusGroup.Alias.NONE.ordinal() : group.alias(id).ordinal();
            members[i] = selected.contains(id);
        }
        summaryLauncher.open(new Summary(serials, presets, members, custom, group.messageCount()), back);
    }
    private void confirmClearGroup() {
        var d = new AlertDialog.Builder(host).setTitle(tr("Svuotare gruppo e messaggi locali?", "Vider le groupe et les messages locaux ?",
                "Clear the group and local messages?", "¿Vaciar grupo y mensajes locales?"))
                .setNegativeButton(cancel(), (dlg,w) -> chooseGroup())
                .setPositiveButton(tr("Svuota", "Vider", "Clear", "Vaciar"), (dlg,w) -> group.clear()).create();
        secure(d); d.show(); secure(d);
    }
    private void confirmClear() {
        var d = new AlertDialog.Builder(host).setTitle(tr("Svuotare i messaggi locali?", "Vider les messages locaux ?",
                "Clear local messages?", "¿Vaciar mensajes locales?"))
                .setNegativeButton(cancel(), (dlg, w) -> workspace())
                .setPositiveButton(tr("Svuota", "Vider", "Clear", "Vaciar"), (dlg, w) -> {
                    group.clearMessages(); workspace();
                }).create();
        secure(d); d.show(); secure(d);
    }
    private void chooseAlias() {
        var ids = group.participants(live.get());
        if (ids.isEmpty() || !active()) return;
        var d = new AlertDialog.Builder(host)
                .setTitle(tr("Etichetta locale, non identità", "Étiquette locale, pas une identité",
                        "Local label, not identity", "Etiqueta local, no identidad"))
                .setItems(ids.stream().map(this::label).toArray(String[]::new), (dlg, which) -> {
                    int id = ids.get(which);
                    var aliases = NexusGroup.Alias.values();
                    var names = new String[aliases.length + 1];
                    names[0] = tr("Personalizza etichetta…", "Personnaliser l’étiquette…", "Customize label…", "Personalizar etiqueta…");
                    for (int i = 0; i < aliases.length; i++) names[i + 1] = aliasName(aliases[i]);
                    var picker = new AlertDialog.Builder(host).setTitle(label(id))
                            .setItems(names, (p, pick) -> {
                                if (pick == 0) editAlias(id); else { group.label(id, aliases[pick - 1], live.get()); workspace(); }
                            })
                            .setNegativeButton(cancel(), (p,w) -> workspace()).create();
                    secure(picker); picker.show(); secure(picker);
                }).setNegativeButton(cancel(), (dlg,w) -> workspace()).create();
        secure(d); d.show(); secure(d);
    }
    private void editAlias(int id) {
        if (!active()) return;
        var input = manualInput(32);
        input.setSingleLine(true);
        input.setText(group.customLabel(id));
        if (input.length() == 0 && group.alias(id) != NexusGroup.Alias.NONE) input.setText(aliasName(group.alias(id)));
        input.setSelectAllOnFocus(true);
        input.setHint(tr("Nome locale (max 32)", "Nom local (32 max)", "Local name (max 32)", "Nombre local (máx. 32)"));
        var editor = new AlertDialog.Builder(host).setTitle(tr("Modifica etichetta locale", "Modifier l’étiquette locale", "Edit local label", "Editar etiqueta local"))
                .setView(input).setNegativeButton(cancel(), (dlg,w) -> workspace())
                .setPositiveButton(tr("Salva", "Enregistrer", "Save", "Guardar"), null).create();
        secure(editor); editor.show(); secure(editor);
        editor.getButton(AlertDialog.BUTTON_POSITIVE).setOnClickListener(v -> {
            if (group.labelCustom(id, input.getText().toString(), live.get())) { editor.dismiss(); workspace(); }
            else input.setError(tr("Nome non valido", "Nom non valide", "Invalid name", "Nombre no válido"));
        });
    }
    private void chooseSource(NexusGroup.Role role) {
        var ids = group.participants(live.get());
        if (ids.isEmpty() || !active()) return;
        var d = new AlertDialog.Builder(host).setTitle(tr("Fonte indicata da te (non verificata)",
                "Source indiquée par vous (non vérifiée)", "Source indicated by you (unverified)", "Fuente indicada por ti (no verificada)"))
                .setItems(ids.stream().map(this::label).toArray(String[]::new), (dlg, which) ->
                        chooseMessageKind(role, ids.get(which)))
                .setNegativeButton(cancel(), (dlg, w) -> workspace()).create();
        secure(d); d.show(); secure(d);
    }
    private void chooseMessageKind(NexusGroup.Role role, int source) {
        if (!active() || (role != NexusGroup.Role.OWNER && !group.participants(live.get()).contains(source))) return;
        String[] kinds = {tr("Testo inserito da te", "Texte saisi par vous", "Text entered by you", "Texto introducido por ti"),
                tr("Link HTTPS pubblico inserito da te", "Lien HTTPS public saisi par vous", "Public HTTPS link entered by you",
                        "Enlace HTTPS público introducido por ti")};
        var d = new AlertDialog.Builder(host).setTitle(role == NexusGroup.Role.OWNER ? tr("Tu", "Vous", "You", "Tú") : label(source))
                .setItems(kinds, (dlg, which) -> editMessage(role, source, NexusGroup.Kind.values()[which]))
                .setNegativeButton(cancel(), (dlg,w) -> workspace()).create();
        secure(d); d.show(); secure(d);
    }
    private EditText manualInput(int limit) {
        var input = new EditText(host);
        input.setSaveEnabled(false);
        input.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO);
        input.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_MULTI_LINE
                | InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
        input.setImeOptions(EditorInfo.IME_FLAG_NO_PERSONALIZED_LEARNING);
        input.setFilters(new InputFilter[] { new InputFilter.LengthFilter(limit) });
        input.setMaxLines(5);
        return input;
    }
    private void editMessage(NexusGroup.Role role, int source, NexusGroup.Kind kind) {
        if (!active()) return;
        var input = manualInput(2000);
        var d = new AlertDialog.Builder(host)
                .setTitle(tr("Nuovo messaggio locale", "Nouveau message local", "New local message", "Nuevo mensaje local"))
                .setMessage(manualWarning()).setView(input)
                .setNegativeButton(cancel(), (dlg, w) -> workspace())
                .setPositiveButton(tr("Aggiungi alla chat", "Ajouter à la discussion", "Add to conversation", "Añadir al chat"),
                        (dlg, w) -> {
                            var message = group.add(role, source, kind, input.getText().toString(), live.get());
                            input.setText("");
                            if (message == null) notice(tr("Contenuto non idoneo, limite raggiunto o scheda assente.",
                                    "Contenu non admissible, limite atteinte ou onglet absent.",
                                    "Ineligible content, limit reached or tab absent.",
                                    "Contenido no apto, límite alcanzado o pestaña ausente."));
                            workspace();
                        }).create();
        d.setOnDismissListener(ignored -> input.setText(""));
        secure(d); d.show();
        secure(d);
    }
    private void forward(long messageId) {
        var ids = group.participants(live.get());
        if (ids.isEmpty() || !active()) return;
        var d = new AlertDialog.Builder(host).setTitle(tr("Destinatario manuale", "Destinataire manuel",
                "Manual recipient", "Destinatario manual"))
                .setItems(ids.stream().map(this::label).toArray(String[]::new), (dlg, which) -> {
                    var preview = group.forward(messageId, ids.get(which), live.get());
                    if (preview != null) confirm(preview); else workspace();
                }).setNegativeButton(cancel(), (dlg,w) -> workspace()).create();
        secure(d); d.show(); secure(d);
    }
    // Audit dialogs are always secure, even when ordinary group screenshots
    // are enabled. All source/recipient identity is the owner-selected local
    // tab serial; no browser document, title, account or clipboard is read.
    private boolean auditActive() { return active() && auditForeground.getAsBoolean(); }
    private String auditChanged() {
        return tr("Audit assente o autorizzazioni/schede cambiate. Riprova.",
                "Audit absent ou autorisations/onglets modifiés. Réessayez.",
                "Audit missing or permissions/tabs changed. Try again.",
                "Auditoría ausente o permisos/pestañas cambiados. Reintenta.");
    }
    private void auditNotice() { if (auditActive()) { notice(auditChanged()); workspace(); } }
    private String auditWarning() {
        return manualWarning() + "\n" + tr(
                "Due schede distinte, identità non verificate. Nessun accesso al repository. Le risposte sono incollate da te; nessun verdetto automatico.",
                "Deux onglets distincts, identités non vérifiées. Aucun accès au dépôt. Vous collez les réponses ; aucun verdict automatique.",
                "Two distinct tabs, identities unverified. No repository access. You paste the responses; no automatic verdict.",
                "Dos pestañas distintas, identidades no verificadas. Sin acceso al repositorio. Pegas las respuestas; sin veredicto automático.");
    }
    private LinearLayout auditPanel() {
        var panel = new LinearLayout(host);
        panel.setOrientation(LinearLayout.VERTICAL);
        panel.setPadding(16, 8, 16, 12);
        return panel;
    }
    private ScrollView auditScroll(LinearLayout panel) {
        var scroll = new ScrollView(host);
        scroll.setSaveEnabled(false);
        scroll.addView(panel);
        return scroll;
    }
    private void showAudit(AlertDialog dialog) {
        if (!auditActive()) return;
        secure(dialog); dialog.show(); secure(dialog);
    }
    private String auditMemberLabel(NexusGroup.AuditMember member) {
        return tr("Scheda ", "Onglet ", "Tab ", "Pestaña ") + member.serial()
                + (!member.customLabel().isEmpty() ? " · " + member.customLabel()
                    : member.alias() == NexusGroup.Alias.NONE ? "" : " · " + aliasName(member.alias()));
    }
    private String auditPacket(NexusGroup.AuditBrief packet) {
        // Exactly the same canonical brief to both reviewer slots. The local
        // recipient label is deliberately outside the copied packet.
        return "Nexus manual audit v1\nRepository: " + packet.repository()
                + "\nCommit: " + packet.commit() + "\nSHA-256: " + packet.sha256()
                + "\n\n" + packet.brief();
    }
    private void auditHome() {
        if (!auditActive()) return;
        var progress = group.auditProgress(live.get());
        if (progress == null) { auditStart(); return; }
        var packet = progress.brief();
        var panel = auditPanel();
        var d = new AlertDialog.Builder(host)
                .setTitle(tr("Audit manuale", "Audit manuel", "Manual audit", "Auditoría manual"))
                .setView(auditScroll(panel))
                .setNegativeButton(tr("Indietro", "Retour", "Back", "Atrás"), (dlg,w) -> workspace())
                .setPositiveButton(tr("Annulla audit", "Annuler l’audit", "Cancel audit", "Cancelar auditoría"),
                        (dlg,w) -> auditCancel(packet)).create();
        line(panel, auditWarning());
        line(panel, auditPacket(packet));
        auditSlot(panel, d, packet, progress.a(), progress.copiedA(), progress.reviewedA());
        auditSlot(panel, d, packet, progress.b(), progress.copiedB(), progress.reviewedB());
        if (progress.reviewedA() && progress.reviewedB()) {
            action(panel, d, tr("Confronta le due risposte", "Comparer les deux réponses",
                    "Compare both responses", "Comparar las dos respuestas"), () -> auditCompare(packet));
        } else {
            line(panel, tr("Il confronto è disponibile solo dopo entrambe le risposte.",
                    "La comparaison est disponible après les deux réponses.",
                    "Comparison is available only after both responses.",
                    "La comparación está disponible tras ambas respuestas."));
        }
        d.setOnDismissListener(ignored -> panel.removeAllViews());
        showAudit(d);
    }
    private void auditSlot(LinearLayout panel, AlertDialog dialog, NexusGroup.AuditBrief packet,
                           NexusGroup.AuditMember member, boolean copied, boolean reviewed) {
        line(panel, auditMemberLabel(member) + " · " + (reviewed
                ? tr("risposta acquisita (da te)", "réponse ajoutée (par vous)", "response added (by you)", "respuesta añadida (por ti)")
                : copied
                ? tr("brief copiato, invio non verificato", "brief copié, envoi non vérifié", "brief copied, send unverified", "brief copiado, envío no verificado")
                : tr("brief da copiare", "brief à copier", "brief to copy", "brief por copiar")));
        if (reviewed) return;
        action(panel, dialog, tr("Prepara copia → ", "Préparer copie → ", "Prepare copy → ", "Preparar copia → ")
                + auditMemberLabel(member), () -> auditPrepare(packet, member));
        var input = action(panel, dialog, tr("Importa risposta ← ", "Importer réponse ← ",
                "Import response ← ", "Importar respuesta ← ") + auditMemberLabel(member),
                () -> auditImport(packet, member));
        input.setEnabled(copied);
    }
    private void auditStart() {
        if (!auditActive()) return;
        var panel = auditPanel();
        var repo = manualInput(141);
        repo.setSingleLine(true); repo.setHint("owner/repository");
        var commit = manualInput(41);
        commit.setSingleLine(true); commit.setHint("SHA-1 (40 hex)");
        var brief = manualInput(2001);
        brief.setHint(tr("Brief / evidenze scelte", "Brief / éléments choisis", "Brief / chosen evidence", "Brief / evidencia elegida"));
        line(panel, auditWarning());
        line(panel, tr("Repository e commit esatti; massimo 2000 caratteri di brief. Entrambi i revisori devono già avere l’intento locale Lettura / audit.",
                "Dépôt et commit exacts ; 2000 caractères maximum. Les deux relecteurs doivent déjà avoir l’intention locale Lecture / audit.",
                "Exact repository and commit; maximum 2000 brief characters. Both reviewers must already have the local Read / audit intention.",
                "Repositorio y commit exactos; máximo 2000 caracteres. Ambos revisores deben tener la intención local Lectura / auditoría."));
        panel.addView(repo); panel.addView(commit); panel.addView(brief);
        var d = new AlertDialog.Builder(host)
                .setTitle(tr("Nuovo audit manuale", "Nouvel audit manuel", "New manual audit", "Nueva auditoría manual"))
                .setView(auditScroll(panel))
                .setNegativeButton(cancel(), (dlg,w) -> workspace())
                .setPositiveButton(tr("Scegli revisori", "Choisir les relecteurs", "Choose reviewers", "Elegir revisores"),
                        (dlg,w) -> {
                            if (!auditActive()) return;
                            String r = repo.getText().toString().trim();
                            String c = commit.getText().toString().trim();
                            String b = brief.getText().toString();
                            if (!NexusGroup.repositoryValid(r) || !c.matches("[0-9a-fA-F]{40}") || b.length() > 2000) {
                                auditNotice(); return;
                            }
                            auditChooseReviewers(r, c, b);
                        }).create();
        d.setOnDismissListener(ignored -> { repo.setText(""); commit.setText(""); brief.setText(""); panel.removeAllViews(); });
        showAudit(d);
    }
    private void auditChooseReviewers(String repository, String commit, String brief) {
        if (!auditActive()) return;
        var now = live.get();
        var ids = new ArrayList<Integer>();
        for (int id : group.participants(now)) {
            if (group.hasIntent(id, repository, NexusGroup.Scope.AUDIT_READ, now)) ids.add(id);
        }
        if (ids.size() < 2) {
            notice(tr("Servono due schede con Lettura / audit già indicato per il repository.",
                    "Deux onglets avec Lecture / audit sont requis pour ce dépôt.",
                    "Two tabs with existing Read / audit intention are required for this repository.",
                    "Se requieren dos pestañas con Lectura / auditoría para este repositorio."));
            workspace(); return;
        }
        var selected = new LinkedHashSet<Integer>();
        var d = new AlertDialog.Builder(host)
                .setTitle(tr("Scegli esattamente due schede distinte", "Choisir exactement deux onglets distincts",
                        "Choose exactly two distinct tabs", "Elegir exactamente dos pestañas distintas"))
                .setMultiChoiceItems(ids.stream().map(this::label).toArray(String[]::new),
                        new boolean[ids.size()], (dlg, which, checked) -> {
                            if (checked) selected.add(ids.get(which)); else selected.remove(ids.get(which));
                        })
                .setNegativeButton(cancel(), (dlg,w) -> workspace())
                .setPositiveButton(tr("Blocca il brief", "Figer le brief", "Freeze brief", "Fijar brief"), (dlg,w) -> {
                    if (!auditActive()) return;
                    if (selected.size() != 2) { auditNotice(); return; }
                    var ordered = new ArrayList<>(selected);
                    var packet = group.startAudit(repository, commit, brief, ordered.get(0), ordered.get(1), live.get());
                    if (packet == null) auditNotice(); else auditHome();
                }).create();
        showAudit(d);
    }
    private void auditPrepare(NexusGroup.AuditBrief original, NexusGroup.AuditMember member) {
        if (!auditActive()) return;
        var packet = group.prepareAuditBrief(original.id(), original.sha256(), member.serial(), live.get());
        if (packet == null) { auditNotice(); return; }
        var panel = auditPanel();
        line(panel, auditWarning());
        line(panel, auditPacket(packet));
        var d = new AlertDialog.Builder(host)
                .setTitle(tr("Anteprima → ", "Aperçu → ", "Preview → ", "Vista previa → ") + auditMemberLabel(member))
                .setView(auditScroll(panel)).setNegativeButton(cancel(), (dlg,w) -> auditHome())
                .setPositiveButton(tr("Copia e apri scheda", "Copier et ouvrir l’onglet", "Copy and open tab",
                        "Copiar y abrir pestaña"), (dlg,w) -> {
                    if (!auditActive()) return;
                    var clipboard = host.getSystemService(ClipboardManager.class);
                    if (clipboard == null) { auditNotice(); return; }
                    var clip = ClipData.newPlainText("Nexus audit", auditPacket(packet));
                    var extras = new PersistableBundle();
                    extras.putBoolean("android.content.extra.IS_SENSITIVE", true);
                    clip.getDescription().setExtras(extras);
                    // Recheck immediately before the single explicit clipboard operation.
                    if (!auditActive() || !group.auditBriefCurrent(packet.id(), packet.sha256(), member.serial(), live.get())) {
                        auditNotice(); return;
                    }
                    try { clipboard.setPrimaryClip(clip); }
                    catch (RuntimeException error) { auditNotice(); return; }
                    if (!auditActive() || !group.recordAuditCopy(packet.id(), packet.sha256(), member.serial(), live.get())) {
                        auditNotice(); return;
                    }
                    openTab.accept(member.serial());
                    notice(tr("Copiato. Incolla tu, se vuoi.", "Copié. Collez vous-même si vous le souhaitez.",
                            "Copied. Paste yourself if you want.", "Copiado. Pega tú si quieres."));
                }).create();
        d.setOnDismissListener(ignored -> panel.removeAllViews());
        showAudit(d);
    }
    private void auditImport(NexusGroup.AuditBrief packet, NexusGroup.AuditMember member) {
        if (!auditActive()) return;
        var current = group.auditProgress(live.get());
        if (current == null || current.brief().id() != packet.id()
                || !current.brief().sha256().equals(packet.sha256())
                || !(current.a().equals(member) && current.copiedA() && !current.reviewedA()
                    || current.b().equals(member) && current.copiedB() && !current.reviewedB())) {
            auditNotice(); return;
        }
        var input = manualInput(2001);
        var d = new AlertDialog.Builder(host)
                .setTitle(tr("Risposta indicata da te ← ", "Réponse indiquée par vous ← ",
                        "Response indicated by you ← ", "Respuesta indicada por ti ← ") + auditMemberLabel(member))
                .setMessage(auditWarning()).setView(input)
                .setNegativeButton(cancel(), (dlg,w) -> auditHome())
                .setPositiveButton(tr("Accetta risposta", "Accepter réponse", "Accept response", "Aceptar respuesta"), (dlg,w) -> {
                    if (!auditActive()) return;
                    // The owner pastes text manually. No clipboard read and no
                    // acceptance if current scope/member/brief/copy is invalid.
                    boolean accepted = group.importCopiedAuditReview(packet.id(), packet.sha256(), member.serial(),
                            input.getText().toString(), live.get());
                    input.setText("");
                    if (!accepted) auditNotice(); else auditHome();
                }).create();
        d.setOnDismissListener(ignored -> input.setText(""));
        showAudit(d);
    }
    private void auditCompare(NexusGroup.AuditBrief packet) {
        if (!auditActive()) return;
        var pair = group.auditPair(packet.id(), packet.sha256(), live.get());
        if (pair == null) { auditNotice(); return; }
        var panel = auditPanel();
        line(panel, auditWarning());
        line(panel, auditPacket(pair.brief()));
        line(panel, auditMemberLabel(pair.reviewerA().member()) + "\n" + pair.reviewerA().ownerImportedText());
        line(panel, auditMemberLabel(pair.reviewerB().member()) + "\n" + pair.reviewerB().ownerImportedText());
        var d = new AlertDialog.Builder(host)
                .setTitle(tr("Confronto manuale · due risposte", "Comparaison manuelle · deux réponses",
                        "Manual comparison · two responses", "Comparación manual · dos respuestas"))
                .setView(auditScroll(panel))
                .setPositiveButton(tr("Indietro", "Retour", "Back", "Atrás"), (dlg,w) -> auditHome()).create();
        d.setOnDismissListener(ignored -> panel.removeAllViews());
        showAudit(d);
    }
    private void auditCancel(NexusGroup.AuditBrief packet) {
        if (!auditActive()) return;
        var current = group.auditProgress(live.get());
        if (current != null && current.brief().id() == packet.id()
                && current.brief().sha256().equals(packet.sha256())) group.cancelAudit();
        workspace();
    }

    private String scopeLabel(NexusGroup.Scope scope) {
        return switch (scope) {
            case AUDIT_READ -> tr("Lettura / audit", "Lecture / audit", "Read / audit", "Lectura / auditoría");
            case PROPOSE -> tr("Proporre modifiche", "Proposer des modifications", "Propose changes", "Proponer cambios");
            case BRANCH_PR -> tr("Branch / PR", "Branche / PR", "Branch / PR", "Rama / PR");
            case MERGE -> "Merge";
        };
    }
    private void choosePermission() {
        var ids = group.participants(live.get());
        if (ids.isEmpty() || !active()) return;
        var d = new AlertDialog.Builder(host).setTitle(tr("Scegli partecipante · solo intenzione locale",
                "Choisir participant · intention locale", "Choose participant · local intention only",
                "Elegir participante · solo intención local"))
                .setItems(ids.stream().map(this::label).toArray(String[]::new), (dlg, which) -> repository(ids.get(which)))
                .setNegativeButton(cancel(), (dlg,w) -> workspace()).create();
        secure(d); d.show(); secure(d);
    }
    private void repository(int member) {
        var input = manualInput(140);
        input.setSingleLine(true);
        input.setHint("owner/repository");
        var d = new AlertDialog.Builder(host).setTitle(label(member))
                .setMessage(tr("Nessun accesso GitHub conferito. Indica il repository esatto come promemoria di intenti revocabili.",
                        "Aucun accès GitHub accordé. Dépôt exact comme intention locale révocable.",
                        "No GitHub access granted. Enter the exact repo as a revocable local intention.",
                        "No se concede acceso GitHub. Indica el repositorio exacto como intención local revocable."))
                .setView(input).setNegativeButton(cancel(), (dlg,w) -> workspace())
                .setPositiveButton(tr("Avanti", "Suivant", "Next", "Siguiente"), (dlg,w) -> {
                    String repo = input.getText().toString().trim();
                    input.setText("");
                    if (NexusGroup.repositoryValid(repo)) permissions(member, repo);
                    else { notice("owner/repository"); workspace(); }
                }).create();
        d.setOnDismissListener(ignored -> input.setText(""));
        secure(d); d.show();
        secure(d);
    }
    private void permissions(int member, String repository) {
        var scopes = NexusGroup.Scope.values();
        boolean[] checked = new boolean[scopes.length];
        for (int i = 0; i < scopes.length; i++) checked[i] = group.hasIntent(member, repository, scopes[i], live.get());
        var names = java.util.Arrays.stream(scopes).map(this::scopeLabel).toArray(String[]::new);
        var d = new AlertDialog.Builder(host).setTitle(tr("Intenzioni locali (nessun grant) · ",
                "Intentions locales (aucun droit) · ", "Local intentions (no grant) · ",
                "Intenciones locales (sin acceso) · ") + repository)
                .setMultiChoiceItems(names, checked, (dlg, which, value) -> checked[which] = value)
                .setNegativeButton(cancel(), (dlg,w) -> workspace())
                .setNeutralButton(tr("Revoca tutto", "Tout révoquer", "Revoke all", "Revocar todo"), (dlg,w) -> {
                    group.revokeIntent(member, repository, live.get()); workspace();
                })
                .setPositiveButton(tr("Salva in memoria", "Enregistrer en mémoire", "Save in memory", "Guardar en memoria"),
                        (dlg,w) -> {
                            var desired = new ArrayList<NexusGroup.Scope>();
                            for (int i = 0; i < scopes.length; i++) if (checked[i]) desired.add(scopes[i]);
                            if (!group.replaceIntents(member, repository, desired, live.get())) notice(tr("Limite locale o scheda assente.", "Limite locale ou onglet absent.",
                                    "Local limit or tab absent.", "Límite local o pestaña ausente."));
                            workspace();
                        }).create();
        secure(d); d.show(); secure(d);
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
                .setView(scroll).setNegativeButton(cancel(), (dlg,w) -> workspace())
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
        secure(d); d.show();
        secure(d);
    }
}
