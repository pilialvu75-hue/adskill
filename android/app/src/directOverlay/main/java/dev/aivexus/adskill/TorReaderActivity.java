package dev.aivexus.adskill;

import android.app.Activity;
import android.content.ComponentName;
import android.content.Intent;
import android.content.ServiceConnection;
import android.os.Bundle;
import android.os.Handler;
import android.os.IBinder;
import android.os.Looper;
import android.os.SystemClock;
import android.text.Html;
import android.view.View;
import android.view.WindowManager;
import android.widget.Button;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import org.torproject.jni.TorService;

/** Deliberately separate text-only reader, not a proxied WebView or Tor Browser. */
public final class TorReaderActivity extends Activity {
    private static final long CIRCUIT_TIMEOUT = 45_000;
    private static final long VIEW_TIMEOUT = 102_000;
    private final Handler ui = new Handler(Looper.getMainLooper());
    private ExecutorService worker;
    private ServiceConnection connection;
    private TorReaderClient.Session running;
    private TorService foregroundTor;
    private boolean foreground;
    private static final long IDLE_TOR_MS = 30_000L;
    private EditText address;
    private TextView status;
    private TextView result;
    private Button submit;
    private int generation;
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
    }

    private void requestPage() {
        var target = TorReaderClient.target(address.getText().toString());
        if (target == null) {
            address.setError("Serve un indirizzo HTTPS o .onion v3, senza credenziali o parametri.");
            return;
        }
        requestPage(target);
    }

    private void requestPage(TorReaderClient.Target target) {
        if (!foreground || isFinishing()) return;
        cancelPage();
        back.setEnabled(false);
        address.setText(TorReaderNavigation.address(target));
        submit.setEnabled(false);
        back.setEnabled(false);
        setOutcome(Outcome.NONE);
        final int request = generation;
        status.setText("Connessione alla rete Tor…");
        ui.postDelayed(() -> {
            if (request == generation) fail(request);
        }, VIEW_TIMEOUT);
        var reuse = foregroundTor;
        if (reuse != null && connection != null) {
            startPage(request, reuse, target);
            return;
        }
        try {
            // Fixed private configuration, never derived from a submitted destination.
            Files.write(TorService.getTorrc(this).toPath(), ("SOCKSPort auto IsolateDestAddr IsolateDestPort\n"
                + "HTTPTunnelPort 0\nSafeSocks 1\nSafeLogging 1\n").getBytes(StandardCharsets.US_ASCII));
            connection = new ServiceConnection() {
                @Override public void onServiceConnected(ComponentName name, IBinder binder) {
                    if (!foreground || connection != this || request != generation) return;
                    if (!(binder instanceof TorService.LocalBinder local)) { fail(request); return; }
                    foregroundTor = local.getService();
                    startPage(request, foregroundTor, target);
                }
                private void lost() {
                    if (connection == this) fail(generation);
                }
                @Override public void onServiceDisconnected(ComponentName name) { lost(); }
                @Override public void onBindingDied(ComponentName name) { lost(); }
                @Override public void onNullBinding(ComponentName name) { lost(); }
            };
            if (!bindService(new Intent(this, TorService.class), connection, BIND_AUTO_CREATE)) {
                connection = null;
                fail(request);
            }
        } catch (IOException | RuntimeException | LinkageError unavailable) {
            fail(request);
        }
    }

    private void startPage(int request, TorService tor, TorReaderClient.Target target) {
        if (!foreground || request != generation || tor == null) { fail(request); return; }
        var session = new TorReaderClient.Session();
        running = session;
        worker = Executors.newSingleThreadExecutor();
        worker.execute(() -> load(request, tor, target, session));
    }

    private void load(int request, TorService tor, TorReaderClient.Target target, TorReaderClient.Session session) {
        long end = SystemClock.elapsedRealtime() + CIRCUIT_TIMEOUT;
        try {
            while (SystemClock.elapsedRealtime() < end && !Thread.currentThread().isInterrupted()) {
                if (tor.getTorControlConnection() != null && "1".equals(tor.getInfo("status/circuit-established"))) {
                    int port = TorReaderClient.loopbackPort(tor.getInfo("net/listeners/socks"));
                    if (port < 0) break;
                    TorReaderClient.Page page = session.fetch(target, port);

                    ui.post(() -> {
                        if (!foreground || request != generation || foregroundTor != tor) return;
                        cancelPage();
                        ReaderPage rendered = new ReaderPage(target, safeText(target, page));
                        navigation.visit(rendered);
                        showPage(rendered);
                        setOutcome(Outcome.SUCCESS);
                        int idleGeneration = generation;
                        ui.postDelayed(() -> {
                            if (idleGeneration == generation && foregroundTor == tor) stopSession();
                        }, IDLE_TOR_MS);
                    });
                    return;
                }
                Thread.sleep(500);
            }
        } catch (TorReaderClient.ReaderFailure unavailable) {
            ui.post(() -> fail(request, unavailable.safeMessage));
            return;
        } catch (IOException | RuntimeException unavailable) {
            // Never report address, upstream response, or request details to logs.
        } catch (InterruptedException stopped) {
            Thread.currentThread().interrupt();
        }
        ui.post(() -> fail(request));
    }

    private void fail(int request) {
        fail(request, "Connessione Tor non pronta.");
    }

    private void fail(int request, String reason) {
        if (request != generation) return;
        stopSession();
        setOutcome(Outcome.FAILURE);
        status.setText(reason + " Nessun tentativo fuori da Tor.");
    }

    private void cancelPage() {
        generation++;
        ui.removeCallbacksAndMessages(null);
        if (running != null) { running.cancel(); running = null; }
        if (worker != null) { worker.shutdownNow(); worker = null; }
        submit.setEnabled(true);
        back.setEnabled(navigation.canBack());
    }

    private void stopSession() {
        cancelPage();
        foregroundTor = null;
        var binding = connection;
        connection = null;
        if (binding != null)
            try { unbindService(binding); } catch (IllegalArgumentException alreadyUnbound) { /* closed */ }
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
                    if (visible == null || visible.content() != text || !submit.isEnabled() || isFinishing()) return;
                    if (TorReaderNavigation.sameOrigin(current, target)) {
                        requestPage(target);
                    } else if (originChoice == null) {
                        originChoice = new android.app.AlertDialog.Builder(TorReaderActivity.this)
                            .setTitle("Altro sito tramite Tor")
                            .setMessage("Aprire " + target.host() + " nel lettore Tor?")
                            .setNegativeButton("Annulla", null)
                            .setPositiveButton("Apri tramite Tor", (d, w) -> {
                                if (navigation.current() == visible && submit.isEnabled()) requestPage(target);
                            }).create();
                        originChoice.setOnDismissListener(d -> originChoice = null);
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
            stopSession();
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
        // Resuming alone does not bind or restart Tor.
    }

    @Override protected void onPause() {
        foreground = false;
        if (originChoice != null) originChoice.dismiss();
        stopSession();
        super.onPause();
    }

    @Override protected void onStop() {
        navigation.clear();
        setOutcome(Outcome.NONE);
        stopSession();
        result.setText("");
        address.setText("");
        status.setText("Tor fermo.");
        super.onStop();
    }
}
