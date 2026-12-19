package dev.aivexus.adskill;

import android.content.ComponentName;
import android.content.Context;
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
import java.nio.charset.StandardCharsets;

/** Reader-process lifecycle gate. Never retries or keeps a request after its owner leaves. */
final class TorReaderTransport {
    interface Observer {
        void available(boolean ready, boolean blocked);
        void received(TorReaderClient.Target target, TorReaderClient.Page page);
    }

    private enum Phase { IDLE, CONNECTING, READING, DRAINING, BLOCKED }
    private static TorReaderTransport instance;
    static TorReaderTransport get(Context context) {
        if (Looper.myLooper() != Looper.getMainLooper()) throw new IllegalStateException("reader thread");
        if (instance == null) instance = new TorReaderTransport(context.getApplicationContext());
        return instance;
    }

    private final Context app;
    private final Handler main = new Handler(Looper.getMainLooper());
    private final Messenger inbound = new Messenger(new Handler(Looper.getMainLooper(), this::receive));
    private Phase phase = Phase.IDLE;
    private Observer observer;
    private TorReaderClient.Target destination;
    private ServiceConnection connection;
    private IBinder remote;
    private IBinder.DeathRecipient death;
    private Runnable deadline;
    private int operation;
    private boolean accepted, cancel, acknowledged;

    private TorReaderTransport(Context app) { this.app = app; }
    private Intent worker() { return new Intent(app, TorReaderWorkerService.class); }
    private void state() {
        if (observer != null) observer.available(phase == Phase.IDLE, phase == Phase.BLOCKED);
    }

    void attach(Observer owner) {
        if (observer != null && observer != owner) detach(observer);
        observer = owner;
        state();
    }

    void detach(Observer owner) {
        if (observer != owner) return;
        observer = null;
        stop(owner, true);
    }

    void cancel(Observer owner) { stop(owner, false); }

    private void stop(Observer owner, boolean alreadyDetached) {
        if ((!alreadyDetached && observer != owner) || phase == Phase.IDLE || phase == Phase.BLOCKED) return;
        cancel = true;
        destination = null;
        if (phase == Phase.READING) {
            phase = Phase.DRAINING;
            bounded(8_000);
            send(TorReaderWorkerService.STOP);
        }
        // CONNECTING will send STOP, never OPEN, as soon as the worker exists.
        state();
    }

    boolean open(Observer owner, TorReaderClient.Target target) {
        if (observer != owner || phase != Phase.IDLE || target == null) return false;
        String checked = TorReaderNavigation.address(target);
        if (!target.equals(TorReaderClient.target(checked))) return false;
        operation = operation == Integer.MAX_VALUE ? 1 : operation + 1;
        accepted = cancel = acknowledged = false;
        destination = target;
        phase = Phase.CONNECTING;
        state();
        int request = operation;
        try {
            app.startService(worker());
            ServiceConnection bind = new ServiceConnection() {
                @Override public void onServiceConnected(ComponentName n, IBinder binder) {
                    if (connection != this || request != operation || phase != Phase.CONNECTING) return;
                    remote = binder;
                    death = () -> main.post(() -> workerDied(request, binder));
                    try { binder.linkToDeath(death, 0); }
                    catch (RemoteException dead) { blocked(); return; }
                    phase = cancel ? Phase.DRAINING : Phase.READING;
                    bounded(cancel ? 8_000 : 102_000);
                    send(cancel ? TorReaderWorkerService.STOP : TorReaderWorkerService.OPEN);
                }
                @Override public void onServiceDisconnected(ComponentName n) { /* rely on the Binder recipient */ }
                @Override public void onBindingDied(ComponentName n) { /* rely on the Binder recipient */ }
                @Override public void onNullBinding(ComponentName n) {
                    if (connection == this) blocked();
                }
            };
            connection = bind;
            // Do not request BIND_AUTO_CREATE: a dead worker must not be revived.
            if (!app.bindService(worker(), bind, 0)) { blocked(); return false; }
            bounded(9_000);
            return true;
        } catch (RuntimeException unavailable) {
            blocked();
            return false;
        }
    }

    private void send(int what) {
        if (remote == null) { blocked(); return; }
        Message call = Message.obtain(null, what, operation, 0);
        call.replyTo = inbound;
        if (what == TorReaderWorkerService.OPEN) {
            Bundle args = new Bundle();
            args.putString(TorReaderWorkerService.ADDRESS, TorReaderNavigation.address(destination));
            call.setData(args);
        }
        try { new Messenger(remote).send(call); }
        catch (RemoteException gone) { blocked(); }
    }

    private boolean receive(Message message) {
        if (message.sendingUid != Process.myUid() || message.arg1 != operation || remote == null
                || phase == Phase.IDLE || phase == Phase.BLOCKED) return true;
        if (message.what == TorReaderWorkerService.STOP_REQUESTED) {
            if (phase == Phase.DRAINING || phase == Phase.READING) {
                acknowledged = true;
                phase = Phase.DRAINING;
                bounded(8_000);
            }
            return true;
        }
        if (phase != Phase.READING || accepted || cancel
                || (message.what != TorReaderWorkerService.PAGE && message.what != TorReaderWorkerService.FAILED))
            return true;
        accepted = true;
        phase = Phase.DRAINING;
        bounded(8_000);
        // From here no state change can initiate a network request.
        TorReaderClient.Target resultTarget = destination;
        destination = null;
        TorReaderClient.Page page = null;
        if (message.what == TorReaderWorkerService.PAGE) {
            Bundle data = message.getData();
            byte[] body = data.getByteArray(TorReaderWorkerService.BODY);
            if (body != null && body.length <= TorReaderClient.LIMIT)
                page = new TorReaderClient.Page(new String(body, StandardCharsets.UTF_8),
                        data.getBoolean(TorReaderWorkerService.HTML));
        }
        if (observer != null) observer.received(resultTarget, page);
        return true;
    }

    private void bounded(long millis) {
        cancelDeadline();
        deadline = () -> {
            if (phase == Phase.READING) {
                if (observer != null) observer.received(destination, null);
                destination = null;
                cancel = true;
                phase = Phase.DRAINING;
                bounded(8_000);
                send(TorReaderWorkerService.STOP);
            } else blocked();
        };
        main.postDelayed(deadline, millis);
    }

    private void cancelDeadline() {
        if (deadline != null) { main.removeCallbacks(deadline); deadline = null; }
    }

    private void workerDied(int request, IBinder binder) {
        if (request != operation || remote != binder) return;
        boolean controlled = acknowledged;
        releaseBinding();
        cancelDeadline();
        destination = null;
        phase = controlled ? Phase.IDLE : Phase.BLOCKED;
        state();
    }

    private void releaseBinding() {
        if (remote != null && death != null) {
            try { remote.unlinkToDeath(death, 0); } catch (java.util.NoSuchElementException gone) { /* closed */ }
        }
        remote = null;
        death = null;
        if (connection != null) {
            try { app.unbindService(connection); } catch (IllegalArgumentException notBound) { /* closed */ }
            connection = null;
        }
    }

    private void blocked() {
        phase = Phase.BLOCKED;
        destination = null;
        cancelDeadline();
        try { app.stopService(worker()); } catch (RuntimeException unavailable) { /* still blocked */ }
        releaseBinding();
        state();
    }
}
