package dev.aivexus.adskill;

import java.util.concurrent.ArrayBlockingQueue;
import java.util.concurrent.ThreadPoolExecutor;
import java.util.concurrent.TimeUnit;

/** Bounds outstanding DNS work without blocking the TUN reader. */
final class DnsWorkQueue {
    private DnsWorkQueue() {}

    static ThreadPoolExecutor create(int threads, int capacity) {
        return new ThreadPoolExecutor(threads, threads, 0, TimeUnit.MILLISECONDS,
            new ArrayBlockingQueue<>(capacity),
            // Drop excess requests instead of stalling the reader or growing memory.
            new ThreadPoolExecutor.DiscardPolicy());
    }
}
