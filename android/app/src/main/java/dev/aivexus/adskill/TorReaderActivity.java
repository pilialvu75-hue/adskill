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
    private EditText address;
    private TextView status;
    private TextView result;
    private Button submit;
    private int generation;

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
        heading.setText("Lettore Tor integrato • solo testo");
        heading.setTextSize(20);
        shell.addView(heading);
        var explanation = new TextView(this);
        explanation.setText("Nessuna app esterna. Non è Tor Browser: niente account, video, script o cronologia."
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
        shell.addView(submit);
        Button close = new Button(this);
        close.setText("Chiudi sessione Tor");
        close.setOnClickListener(v -> finish());
        shell.addView(close);
        status = new TextView(this);
        status.setText("Tor fermo.");
        shell.addView(status);
        ScrollView scroll = new ScrollView(this);
        result = new TextView(this);
        result.setSaveEnabled(false);
        result.setAutoLinkMask(0);
        result.setLinksClickable(false);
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
        stopSession();
        result.setText("");
        submit.setEnabled(false);
        final int request = generation;
        status.setText("Connessione alla rete Tor…");
        ui.postDelayed(() -> {
            if (request == generation) fail(request);
        }, VIEW_TIMEOUT);
        try {
            // Fixed private configuration, never derived from a submitted destination.
            Files.write(TorService.getTorrc(this).toPath(), ("SOCKSPort auto IsolateDestAddr IsolateDestPort\n"
                + "HTTPTunnelPort 0\nSafeSocks 1\nSafeLogging 1\n").getBytes(StandardCharsets.US_ASCII));
            connection = new ServiceConnection() {
                @Override public void onServiceConnected(ComponentName name, IBinder binder) {
                    if (request != generation) return;
                    if (!(binder instanceof TorService.LocalBinder local)) { fail(request); return; }
                    var service = local.getService();
                    var session = new TorReaderClient.Session();
                    running = session;
                    worker = Executors.newSingleThreadExecutor();
                    worker.execute(() -> load(request, service, target, session));
                }
                @Override public void onServiceDisconnected(ComponentName name) { fail(request); }
                @Override public void onBindingDied(ComponentName name) { fail(request); }
                @Override public void onNullBinding(ComponentName name) { fail(request); }
            };
            if (!bindService(new Intent(this, TorService.class), connection, BIND_AUTO_CREATE)) {
                connection = null;
                fail(request);
            }
        } catch (IOException | RuntimeException | LinkageError unavailable) {
            fail(request);
        }
    }

    private void load(int request, TorService tor, TorReaderClient.Target target, TorReaderClient.Session session) {
        long end = SystemClock.elapsedRealtime() + CIRCUIT_TIMEOUT;
        try {
            while (SystemClock.elapsedRealtime() < end && !Thread.currentThread().isInterrupted()) {
                if (tor.getTorControlConnection() != null && "1".equals(tor.getInfo("status/circuit-established"))) {
                    int port = TorReaderClient.loopbackPort(tor.getInfo("net/listeners/socks"));
                    if (port < 0) break;
                    TorReaderClient.Page page = session.fetch(target, port);
                    String text = page.html() ? Html.fromHtml(page.text(), Html.FROM_HTML_MODE_COMPACT).toString()
                        : page.text();
                    ui.post(() -> {
                        if (request != generation) return;
                        stopSession();
                        result.setText(text);
                        status.setText("Ricevuta tramite Tor. Solo testo.");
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
        status.setText(reason + " Nessun tentativo fuori da Tor.");
    }

    private void stopSession() {
        generation++;
        ui.removeCallbacksAndMessages(null);
        if (running != null) { running.cancel(); running = null; }
        if (worker != null) { worker.shutdownNow(); worker = null; }
        if (connection != null) {
            try { unbindService(connection); } catch (IllegalArgumentException alreadyUnbound) { /* closed */ }
            connection = null;
        }
        submit.setEnabled(true);
    }

    @Override protected void onStop() {
        stopSession();
        result.setText("");
        address.setText("");
        status.setText("Tor fermo.");
        super.onStop();
    }
}
