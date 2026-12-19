package dev.aivexus.adskill;

import android.app.Application;
import android.app.Service;
import android.content.ComponentName;
import android.content.Intent;
import android.content.ServiceConnection;
import android.os.Bundle;
import android.os.Handler;
import android.os.IBinder;
import android.os.Looper;
import android.os.Message;
import android.os.Messenger;
import android.os.Process;
import android.os.RemoteException;
import android.os.SystemClock;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import org.torproject.jni.TorService;

/** Non-exported one-read wrapper. The Guardian LocalBinder never crosses a process boundary. */
public final class TorReaderWorkerService extends Service {
    static final int OPEN = 1, STOP = 2, PAGE = 3, FAILED = 4, STOP_REQUESTED = 5;
    static final String ADDRESS = "address", BODY = "body", HTML = "html";
    private static final long BOOT_TIMEOUT = 45_000, EXIT_GRACE = 3_000, IDLE_TIMEOUT = 10_000;
    private static final byte[] CONFIG = ("SOCKSPort auto IsolateDestAddr IsolateDestPort\n"
            + "HTTPTunnelPort 0\nSafeSocks 1\nSafeLogging 1\n").getBytes(StandardCharsets.US_ASCII);
    private final Handler main = new Handler(Looper.getMainLooper());
    private final ExecutorService io = Executors.newSingleThreadExecutor();
    private final TorReaderClient.Session read = new TorReaderClient.Session();
    private final IBinder.DeathRecipient ownerDied = () -> main.post(this::shutdown);
    private final Messenger inbound = new Messenger(new Handler(Looper.getMainLooper(), this::receive));
    private Messenger owner;
    private int operation;
    private boolean started, stopping, bound, replied, ownProcess;
    private TorReaderClient.Target target;
    private final ServiceConnection local = new ServiceConnection() {
        @Override public void onServiceConnected(ComponentName n, IBinder binder) {
            if (stopping || replied) return;
            if (!(binder instanceof TorService.LocalBinder b)) { complete(null); return; }
            TorReaderClient.Target current = target;
            io.execute(() -> fetch(b.getService(), current));
        }
        @Override public void onServiceDisconnected(ComponentName n) { complete(null); }
        @Override public void onBindingDied(ComponentName n) { complete(null); }
        @Override public void onNullBinding(ComponentName n) { complete(null); }
    };

    @Override public void onCreate() {
        super.onCreate();
        ownProcess = (getPackageName() + ":torworker").equals(Application.getProcessName());
        if (!ownProcess) { stopSelf(); return; }
        main.postDelayed(() -> { if (!started) shutdown(); }, IDLE_TIMEOUT);
    }

    private boolean receive(Message message) {
        if (stopping || message.sendingUid != Process.myUid() || message.replyTo == null
                || message.arg1 <= 0 || (message.what != OPEN && message.what != STOP)) return true;
        if (owner == null) {
            owner = message.replyTo;
            operation = message.arg1;
            try { owner.getBinder().linkToDeath(ownerDied, 0); }
            catch (RemoteException dead) { shutdown(); return true; }
        }
        if (operation != message.arg1 || !owner.getBinder().equals(message.replyTo.getBinder())) return true;
        if (message.what == STOP) { shutdown(); return true; }
        if (started) return true;
        started = true;
        try {
            // Validate again in the process that owns the only network client.
            target = TorReaderClient.target(message.getData().getString(ADDRESS));
            if (target == null) { complete(null); return true; }
            Files.write(TorService.getTorrc(this).toPath(), CONFIG);
            bound = bindService(new Intent(this, TorService.class), local, BIND_AUTO_CREATE);
            if (!bound) complete(null);
        } catch (IOException | RuntimeException | LinkageError unavailable) { complete(null); }
        return true;
    }

    private void fetch(TorService guardian, TorReaderClient.Target current) {
        long end = SystemClock.elapsedRealtime() + BOOT_TIMEOUT;
        TorReaderClient.Page page = null;
        try {
            while (SystemClock.elapsedRealtime() < end && !Thread.currentThread().isInterrupted()) {
                if (guardian.getTorControlConnection() != null
                        && "1".equals(guardian.getInfo("status/circuit-established"))) {
                    int port = TorReaderClient.loopbackPort(guardian.getInfo("net/listeners/socks"));
                    if (port >= 0) page = read.fetch(current, port);
                    break;
                }
                Thread.sleep(500);
            }
        } catch (InterruptedException stopped) { Thread.currentThread().interrupt(); }
        catch (IOException | RuntimeException | LinkageError unavailable) { /* no request data logged */ }
        TorReaderClient.Page received = page;
        main.post(() -> complete(received));
    }

    private void complete(TorReaderClient.Page page) {
        if (replied || stopping) return;
        replied = true;
        Bundle details = null;
        if (page != null) {
            byte[] data = page.text().getBytes(StandardCharsets.UTF_8);
            if (data.length <= TorReaderClient.LIMIT) {
                details = new Bundle();
                details.putByteArray(BODY, data);
                details.putBoolean(HTML, page.html());
            }
        }
        reply(details == null ? FAILED : PAGE, details);
        shutdown();
    }

    private void reply(int category, Bundle result) {
        if (owner == null) return;
        Message response = Message.obtain(null, category, operation, 0);
        if (result != null) response.setData(result);
        try { owner.send(response); }
        catch (RemoteException gone) { /* shutdown remains bounded below */ }
    }

    private void shutdown() {
        if (!ownProcess || stopping) return;
        stopping = true;
        main.removeCallbacksAndMessages(null);
        target = null;
        read.cancel();
        io.shutdownNow();
        if (bound) { bound = false; unbindService(local); }
        // Not a native-cleanup barrier; the UI still waits for remote Binder death.
        reply(STOP_REQUESTED, null);
        main.postDelayed(() -> {
            stopSelf();
            Process.killProcess(Process.myPid());
        }, EXIT_GRACE);
    }

    @Override public int onStartCommand(Intent intent, int flags, int id) { return START_NOT_STICKY; }
    @Override public IBinder onBind(Intent intent) { return ownProcess ? inbound.getBinder() : null; }
    @Override public void onDestroy() { shutdown(); super.onDestroy(); }
}
