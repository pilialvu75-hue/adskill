package dev.aivexus.adskill;

import android.app.Activity;
import android.os.Bundle;
import android.text.Html;
import android.view.View;
import android.view.WindowManager;
import android.widget.Button;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;

/** Deliberately separate text-only reader, not a proxied WebView or Tor Browser. */
public final class TorReaderActivity extends Activity {
    private TorReaderTransport transport;
    private boolean foreground;
    private boolean ready;
    private final TorReaderTransport.Observer owner = new TorReaderTransport.Observer() {
        @Override public void available(boolean canOpen, boolean blocked) {
            ready = canOpen;
            submit.setEnabled(canOpen && foreground);
            back.setEnabled(navigation.canBack() && foreground);
            if (blocked) {
                setOutcome(Outcome.FAILURE);
                status.setText("Lettore Tor non disponibile. Nessun tentativo fuori da Tor.");
            } else if (canOpen && outcome == Outcome.NONE) {
                status.setText(IDLE);
            } else if (!canOpen && outcome == Outcome.NONE) {
                status.setText("Attendi la chiusura del collegamento Tor.");
            }
        }

        @Override public void received(TorReaderClient.Target target, TorReaderClient.Page page) {
            if (!foreground || isFinishing()) return;
            if (target == null || page == null) {
                setOutcome(Outcome.FAILURE);
                status.setText("Connessione Tor non pronta. Nessun tentativo fuori da Tor.");
                return;
            }
            ReaderPage rendered = new ReaderPage(target, safeText(target, page));
            navigation.visit(rendered);
            showPage(rendered);
            setOutcome(Outcome.SUCCESS);
        }
    };
    private EditText address;
    private TextView status;
    private TextView result;
    private Button submit;
    private static final String TITLE = "Lettore Tor integrato (solo testo)";
    private static final String IDLE = "Tor fermo. Inserisci un indirizzo e premi Apri tramite Tor.";
    private final TorReaderNavigation<ReaderPage> navigation = new TorReaderNavigation<>();
    private record ReaderPage(TorReaderClient.Target target, CharSequence content) {}
    private Button back, copyStatus;
    private ScrollView scroll;
    private android.app.AlertDialog originChoice;
    private enum Outcome { NONE, SUCCESS, FAILURE }
    private Outcome outcome = Outcome.NONE;

    @Override public void onCreate(Bundle state) {
        super.onCreate(state);
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        var shell = new LinearLayout(this);
        shell.setOrientation(LinearLayout.VERTICAL);
        shell.setFitsSystemWindows(true);
        shell.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO_EXCLUDE_DESCENDANTS);
        shell.setImportantForContentCapture(View.IMPORTANT_FOR_CONTENT_CAPTURE_NO_EXCLUDE_DESCENDANTS);
        shell.setSaveFromParentEnabled(false);
        var heading = new TextView(this);
        heading.setText(TITLE);
        heading.setTextSize(20);
        shell.addView(heading);
        var explanation = new TextView(this);
        explanation.setText("Nessuna app esterna. Non è Tor Browser: niente account, video, script o cronologia salvata."
            + " Apri pagine HTTPS o servizi .onion v3. Non usare link privati.");
        shell.addView(explanation);
        address = new EditText(this);
        address.setHint("https://… oppure http://…onion");
        address.setInputType(android.text.InputType.TYPE_CLASS_TEXT
            | android.text.InputType.TYPE_TEXT_VARIATION_URI
            | android.text.InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
        address.setImeOptions(android.view.inputmethod.EditorInfo.IME_FLAG_NO_PERSONALIZED_LEARNING
            | android.view.inputmethod.EditorInfo.IME_ACTION_GO);
        address.setSingleLine(true);
        address.setSaveEnabled(false);
        shell.addView(address);
        submit = new Button(this);
        submit.setText("Apri tramite Tor");
        submit.setOnClickListener(v -> requestPage());
        address.setOnEditorActionListener((view, action, key) -> {
            if (key == null) {
                if (action != android.view.inputmethod.EditorInfo.IME_ACTION_GO) return false;
                requestPage();
                return true;
            }
            if (key.getKeyCode() != android.view.KeyEvent.KEYCODE_ENTER
                    && key.getKeyCode() != android.view.KeyEvent.KEYCODE_NUMPAD_ENTER) return false;
            // Consume both phases, send on release only. The button and keyboard
            // share the same foreground, availability and destination checks.
            if (key.getAction() == android.view.KeyEvent.ACTION_UP && !key.isCanceled()) requestPage();
            return true;
        });
        var actions = new LinearLayout(this);
        back = new Button(this);
        back.setText("Indietro");
        back.setEnabled(false);
        back.setOnClickListener(v -> showPrevious());
        actions.addView(back);
        actions.addView(submit);
        shell.addView(actions);
        Button close = new Button(this);
        close.setText("Chiudi sessione Tor");
        close.setOnClickListener(v -> finish());
        shell.addView(close);
        status = new TextView(this);
        status.setText(IDLE);
        shell.addView(status);
        copyStatus = new Button(this);
        copyStatus.setText("Copia stato Tor");
        copyStatus.setEnabled(false);
        copyStatus.setOnClickListener(v -> copyOutcome());
        shell.addView(copyStatus);
        scroll = new ScrollView(this);
        result = new TextView(this);
        result.setSaveEnabled(false);
        result.setAutoLinkMask(0);
        result.setLinksClickable(true);
        result.setMovementMethod(android.text.method.LinkMovementMethod.getInstance());
        scroll.addView(result);
        shell.addView(scroll, new LinearLayout.LayoutParams(-1, 0, 1));
        setContentView(shell);
        transport = TorReaderTransport.get(this);
    }

    private void requestPage() {
        if (!foreground || !ready || isFinishing()) return;
        var target = TorReaderClient.target(address.getText().toString());
        if (target == null) {
            address.setError("Serve un indirizzo HTTPS o .onion v3, senza credenziali o parametri.");
            return;
        }
        requestPage(target);
    }

    private void requestPage(TorReaderClient.Target target) {
        if (!foreground || !ready || isFinishing()) return;
        address.setText(TorReaderNavigation.address(target));
        setOutcome(Outcome.NONE);
        if (transport.open(owner, target)) {
            var keyboard = getSystemService(android.view.inputmethod.InputMethodManager.class);
            if (keyboard != null) keyboard.hideSoftInputFromWindow(address.getWindowToken(), 0);
            address.clearFocus();
            status.setText("Connessione alla rete Tor…");
        }
    }

    private CharSequence safeText(TorReaderClient.Target current, TorReaderClient.Page page) {
        if (!page.html()) return page.text();
        android.text.Spanned parsed = Html.fromHtml(page.text(), Html.FROM_HTML_MODE_COMPACT);
        // Keep only text and our own spans. Never copy URLSpan or any other upstream span.
        var text = new android.text.SpannableString(parsed.toString());
        int count = 0;
        for (var link : parsed.getSpans(0, parsed.length(), android.text.style.URLSpan.class)) {
            if (++count > 160) break;
            var target = TorReaderNavigation.link(current, link.getURL());
            int start = parsed.getSpanStart(link), end = parsed.getSpanEnd(link);
            if (target == null || start < 0 || end <= start) continue;
            text.setSpan(new android.text.style.ClickableSpan() {
                @Override public void onClick(View view) {
                    var visible = navigation.current();
                    if (!foreground || visible == null || visible.content() != text || !ready || isFinishing()) return;
                    if (TorReaderNavigation.sameOrigin(current, target)) {
                        requestPage(target);
                    } else if (originChoice == null) {
                        originChoice = new android.app.AlertDialog.Builder(TorReaderActivity.this)
                            .setTitle("Altro sito tramite Tor")
                            .setMessage("Aprire " + target.host() + " nel lettore Tor?")
                            .setNegativeButton("Annulla", null)
                            .setPositiveButton("Apri tramite Tor", (d, w) -> {
                                if (foreground && navigation.current() == visible && ready) requestPage(target);
                            }).create();
                        originChoice.setOnDismissListener(d -> originChoice = null);
                        if (originChoice.getWindow() != null) originChoice.getWindow().addFlags(android.view.WindowManager.LayoutParams.FLAG_SECURE);
                        originChoice.show();
                    }
                }
            }, start, end, android.text.Spanned.SPAN_EXCLUSIVE_EXCLUSIVE);
        }
        return text;
    }

    private void showPage(ReaderPage page) {
        result.setText(page.content());
        address.setText(TorReaderNavigation.address(page.target()));
        status.setText("Ricevuta tramite Tor. Solo testo.");
        back.setEnabled(navigation.canBack());
        scroll.scrollTo(0, 0);
    }

    private void showPrevious() {
        var previous = navigation.back();
        if (previous != null) {
            transport.cancel(owner);
            showPage(previous);
            setOutcome(Outcome.SUCCESS);
        }
    }

    @Override public void onBackPressed() {
        if (navigation.canBack()) showPrevious();
        else super.onBackPressed();
    }

    private void setOutcome(Outcome value) {
        outcome = value;
        copyStatus.setEnabled(value != Outcome.NONE);
    }

    private void copyOutcome() {
        if (outcome == Outcome.NONE) return;
        var clipboard = getSystemService(android.content.ClipboardManager.class);
        if (clipboard == null) return;
        var clip = android.content.ClipData.newPlainText("Stato Tor", outcome == Outcome.SUCCESS
            ? "Connessione Tor riuscita · solo testo"
            : "Esito Tor non riuscito · nessun tentativo fuori da Tor");
        var extras = new android.os.PersistableBundle();
        extras.putBoolean(android.content.ClipDescription.EXTRA_IS_SENSITIVE, true);
        clip.getDescription().setExtras(extras);
        clipboard.setPrimaryClip(clip);
    }

    @Override protected void onResume() {
        super.onResume();
        foreground = true;
        transport.attach(owner);
    }

    @Override protected void onPause() {
        foreground = false;
        transport.detach(owner);
        if (originChoice != null) originChoice.dismiss();
        navigation.clear();
        setOutcome(Outcome.NONE);
        result.setText("");
        address.setText("");
        status.setText("Tor fermo.");
        submit.setEnabled(false);
        back.setEnabled(false);
        super.onPause();
    }
}
