package dev.aivexus.adskill;

import org.junit.Test;

import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.OutputStream;
import java.util.concurrent.CountDownLatch;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.atomic.AtomicReference;

/** Deterministic output ownership regression: no Android or network required. */
public final class DnsSessionOutputTest {
    @Test public void sessionOwnedOutputSurvivesGuardRace() throws Exception {
        main(new String[0]);
    }
    private static int checks;
    private static void verify(boolean condition, String label) {
        checks++;
        if (!condition) throw new AssertionError(label);
    }

    private static final class ClosingOutput extends OutputStream {
        final ByteArrayOutputStream received = new ByteArrayOutputStream();
        volatile boolean closed;
        @Override public void write(int value) throws IOException {
            if (closed) throw new IOException("closed former session");
            received.write(value);
        }
        @Override public void close() { closed = true; }
    }

    public static void main(String[] args) throws Exception {
        checks = 0;
        Object lock = new Object();
        ClosingOutput a = new ClosingOutput();
        ClosingOutput b = new ClosingOutput();
        DnsSessionOutput writerA = new DnsSessionOutput(a);
        DnsSessionOutput writerB = new DnsSessionOutput(b);
        AtomicReference<DnsSessionOutput> current = new AtomicReference<>(writerA);

        writerA.writeIfCurrent(lock, () -> current.get() == writerA, new byte[]{1});
        verify(a.received.size() == 1, "current session writes");
        verify(b.received.size() == 0, "other stream untouched");

        // Worker A has already evaluated its guard true, then stop/start
        // changes session while start/shutdown do not take the write lock.
        // The guard's stale true result must not redirect to B.
        CountDownLatch checked = new CountDownLatch(1);
        CountDownLatch switched = new CountDownLatch(1);
        AtomicReference<Throwable> failure = new AtomicReference<>();
        Thread stale = new Thread(() -> {
            try {
                writerA.writeIfCurrent(lock, () -> {
                    boolean snapshot = current.get() == writerA;
                    checked.countDown();
                    try {
                        if (!switched.await(2, TimeUnit.SECONDS))
                            throw new AssertionError("switch timeout");
                    } catch (InterruptedException e) {
                        Thread.currentThread().interrupt();
                        throw new AssertionError(e);
                    }
                    return snapshot;
                }, new byte[]{2});
            } catch (Throwable ex) { failure.set(ex); }
        });
        stale.start();
        verify(checked.await(2, TimeUnit.SECONDS), "old guard has evaluated");
        a.close();
        current.set(writerB);
        switched.countDown();
        stale.join(2000);
        verify(!stale.isAlive(), "worker terminates");
        verify(failure.get() instanceof IOException, "stale write fails on old closed stream");
        verify(a.received.size() == 1, "old stream remains unchanged after close");
        verify(b.received.size() == 0, "stale worker never writes new output");

        writerA.writeIfCurrent(lock, () -> current.get() == writerA, new byte[]{3});
        verify(b.received.size() == 0, "already stale worker ignored");
        writerB.writeIfCurrent(lock, () -> current.get() == writerB, new byte[]{4});
        verify(b.received.size() == 1 && b.received.toByteArray()[0] == 4,
                "new session writes normally");
        System.out.println("PASS: session-pinned TUN writer (" + checks + " checks)");
    }
}
