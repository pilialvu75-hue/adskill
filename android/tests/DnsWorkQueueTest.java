package dev.aivexus.adskill;

import java.util.concurrent.CountDownLatch;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.atomic.AtomicInteger;

public final class DnsWorkQueueTest {
    public static void main(String[] args) throws Exception {
        var pool = DnsWorkQueue.create(1, 2);
        var started = new CountDownLatch(1);
        var release = new CountDownLatch(1);
        var calls = new AtomicInteger();
        try {
            pool.execute(() -> {
                started.countDown();
                try { release.await(); }
                catch (InterruptedException e) { Thread.currentThread().interrupt(); }
            });
            if (!started.await(2, TimeUnit.SECONDS)) throw new AssertionError("worker did not start");
            for (int i = 0; i < 1_000; i++) pool.execute(calls::incrementAndGet);
            if (pool.getQueue().size() != 2 || calls.get() != 0)
                throw new AssertionError("queue escaped its bound or ran work in the caller");
            release.countDown();
            pool.shutdown();
            if (!pool.awaitTermination(2, TimeUnit.SECONDS) || calls.get() != 2)
                throw new AssertionError("excess DNS work was not discarded");
            pool.execute(calls::incrementAndGet);
            if (calls.get() != 2) throw new AssertionError("closed session accepted work");
        } finally { pool.shutdownNow(); }
        System.out.println("PASS: DNS queue bound, no caller work, normal drain, shutdown");
    }
}
