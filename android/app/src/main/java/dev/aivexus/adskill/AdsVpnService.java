package dev.aivexus.adskill;

import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.content.Intent;
import android.content.SharedPreferences;
import android.net.VpnService;
import android.system.OsConstants;
import android.os.ParcelFileDescriptor;
import android.util.Log;

import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.io.IOException;
import java.net.DatagramPacket;
import java.net.DatagramSocket;
import java.net.InetAddress;
import java.net.SocketTimeoutException;
import java.util.Arrays;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.atomic.AtomicBoolean;
import java.util.concurrent.atomic.AtomicLong;

/**
 * DNS-only VPN. Android's resolver targets 10.88.0.2 via the TUN;
 * ordinary app traffic is NOT routed into the VPN.
 * Non-DNS and IPv6 traffic never enters this route.
 */
public final class AdsVpnService extends VpnService {
    public static final String ACTION_START = "dev.aivexus.adskill.START";
    public static final String ACTION_STOP = "dev.aivexus.adskill.STOP";
    public static final String ACTION_ALLOW_60 = "dev.aivexus.adskill.ALLOW_60";
    public static final String ACTION_BLOCK_NOW = "dev.aivexus.adskill.BLOCK_NOW";
    public static final String ACTION_BLOCK_NEXT = "dev.aivexus.adskill.BLOCK_NEXT";
    public static final String STATUS = "dev.aivexus.adskill.STATUS";
    public static volatile boolean active = false;

    private static final String CHANNEL_ID = "ads_kill_filter";
    private static final String PREFS = "ads_kill";
    static final String PREF_VPN_REQUESTED = "vpn_user_requested_on";
    private final AtomicBoolean running = new AtomicBoolean(false);
    private static final int DNS_WORKERS = 6;
    private static final int DNS_PENDING_LIMIT = 48;
    // Per-upstream deadline; two upstreams => worst case ~2.4s per query
    // (was 2s + 2s), after which an explicit SERVFAIL is returned.
    private static final int UPSTREAM_TIMEOUT_MS = 1200;
    private static final long STATS_PERSIST_INTERVAL_MS = 10_000L;
    private static final long STATUS_BROADCAST_INTERVAL_MS = 1_000L;
    private final Object statsLock = new Object();
    // Hot-path state kept in memory: counters are persisted at most every
    // STATS_PERSIST_INTERVAL_MS and at shutdown (a process kill can lose
    // up to that interval of counts), status broadcasts from the query
    // path are throttled to 1/s. Start/stop/allow/block broadcasts stay
    // immediate. allowUntilMillis mirrors the "allow_until" preference:
    // every writer of that key lives in this class (allowAdsFor60Seconds,
    // blockAdsNow, shutdownVpn; RewardAdvisor goes through
    // allowAdsFor60Seconds), so the volatile copy cannot go stale.
    private final AtomicLong queryCount = new AtomicLong(0L);
    private final AtomicLong blockedCount = new AtomicLong(0L);
    private final AtomicLong lastStatusBroadcastMillis = new AtomicLong(0L);
    private volatile long allowUntilMillis = 0L;
    private volatile long lastStatsPersistMillis = 0L;
    private volatile boolean statsInitialized = false;
    private final DnsResponseCache dnsCache = new DnsResponseCache();
    private volatile ExecutorService workers;
    private ParcelFileDescriptor tun;
    private FileOutputStream out;
    private RewardAdvisor rewardAdvisor;
    private SessionAudio sessionAudio;

    @Override public void onCreate() {
        super.onCreate();
        rewardAdvisor = new RewardAdvisor(this);
        sessionAudio = new SessionAudio(this);
        sessionAudio.recoverStale();
    }

    boolean isFilteringActive() { return running.get() && tun != null; }
    long remainingAllowanceSeconds() {
        long ms = getSharedPreferences(PREFS, MODE_PRIVATE)
            .getLong("allow_until", 0L) - System.currentTimeMillis();
        return Math.max(0L, (ms + 999L) / 1000L);
    }

    void allowAdsFor60Seconds() {
        if (!isFilteringActive()) return;
        long until = System.currentTimeMillis() + 60000L;
        allowUntilMillis = until;
        getSharedPreferences(PREFS, MODE_PRIVATE).edit()
            .putLong("allow_until", until).apply();
        if (sessionAudio != null) sessionAudio.begin(until);
        notifyStatus();
        if (rewardAdvisor != null) rewardAdvisor.showStopControl();
    }

    void blockAdsNow() {
        allowUntilMillis = 0L;
        SharedPreferences prefs = getSharedPreferences(PREFS, MODE_PRIVATE);
        SharedPreferences.Editor edit = prefs.edit()
            .putLong("allow_until", 0L)
            // Prevent immediate re-allow without changing the user's remembered rule.
            .putLong("manual_block_until", System.currentTimeMillis() + 60_000L);
        edit.apply();
        if (sessionAudio != null) sessionAudio.restore();
        if (rewardAdvisor != null) rewardAdvisor.hideStopControl();
        notifyStatus();
    }

    @Override public int onStartCommand(Intent intent, int flags, int startId) {
        // A killed VPN must never resurrect without a new explicit user action.
        String action = intent == null ? ACTION_STOP : intent.getAction();
        if (ACTION_STOP.equals(action)) {
            getSharedPreferences(PREFS, MODE_PRIVATE).edit()
                .putBoolean(PREF_VPN_REQUESTED, false).commit();
            shutdownVpn();
            stopSelf();
            return START_NOT_STICKY;
        }
        if (ACTION_ALLOW_60.equals(action)
            || ACTION_BLOCK_NOW.equals(action) || ACTION_BLOCK_NEXT.equals(action)) {
            if (!isFilteringActive()) {
                stopSelf();
                return START_NOT_STICKY;
            }
            if (ACTION_ALLOW_60.equals(action)) allowAdsFor60Seconds();
            else if (ACTION_BLOCK_NOW.equals(action)) blockAdsNow();
            else if (rewardAdvisor != null) rewardAdvisor.blockNextTime();
            return START_NOT_STICKY;
        }
        // An ACTION_START is only valid if explicitly requested from Ads Kill UI.
        // A process restart or stale queued start may never re-enable the VPN.
        if (!ACTION_START.equals(action)
            || !getSharedPreferences(PREFS, MODE_PRIVATE)
                .getBoolean(PREF_VPN_REQUESTED, false)) {
            shutdownVpn();
            stopSelf();
            return START_NOT_STICKY;
        }
        if (!running.compareAndSet(false, true)) return START_NOT_STICKY;
        active = true;
        SharedPreferences sessionPrefs = getSharedPreferences(PREFS, MODE_PRIVATE);
        synchronized (statsLock) {
            queryCount.set(sessionPrefs.getLong("queries", 0L));
            blockedCount.set(sessionPrefs.getLong("blocked", 0L));
            statsInitialized = true;
        }
        allowUntilMillis = sessionPrefs.getLong("allow_until", 0L);
        lastStatsPersistMillis = System.currentTimeMillis();
        dnsCache.clear();
        try {
            createChannel();
            startForeground(17, makeNotification());
            Builder builder = new Builder()
                .setSession("Ads Kill DNS")
                .setMtu(4096)
                .addAddress("10.88.0.1", 32)
                .addRoute("10.88.0.2", 32)
                .addDnsServer("10.88.0.2")
                .allowFamily(OsConstants.AF_INET6);
            builder.setBlocking(true);
            tun = builder.establish();
            if (tun == null) throw new IOException("VPN authorization not granted");
            out = new FileOutputStream(tun.getFileDescriptor());
            ParcelFileDescriptor sessionTun = tun;
            ExecutorService sessionWorkers = DnsWorkQueue.create(DNS_WORKERS, DNS_PENDING_LIMIT);
            workers = sessionWorkers;
            new Thread(() -> serve(sessionTun, sessionWorkers), "ads-kill-dns").start();
            notifyStatus();
        } catch (Exception e) {
            Log.e("AdsKill", "Could not start DNS VPN", e);
            getSharedPreferences(PREFS, MODE_PRIVATE).edit()
                .putBoolean(PREF_VPN_REQUESTED, false).apply();
            shutdownVpn();
            stopSelf();
        }
        return START_NOT_STICKY;
    }

    private void serve(ParcelFileDescriptor sessionTun, ExecutorService sessionWorkers) {
        try {
            FileInputStream in = new FileInputStream(sessionTun.getFileDescriptor());
            byte[] buf = new byte[8192];
            while (running.get() && workers == sessionWorkers) {
                int n = in.read(buf);
                if (n <= 0) continue;
                DnsPackets request = DnsPackets.decode(buf, n);
                if (request == null) continue;
                // Drop under saturation; do not block Android's TUN reader.
                sessionWorkers.execute(() -> respond(request, sessionWorkers));
            }
        } catch (Exception e) {
            if (running.get() && workers == sessionWorkers)
                Log.e("AdsKill", "DNS tunnel reader terminated", e);
        } finally {
            if (running.get() && workers == sessionWorkers) stopSelf();
        }
    }

    private void respond(DnsPackets p, ExecutorService sessionWorkers) {
        if (!running.get() || workers != sessionWorkers) return;
        boolean adDomain = BlockRules.shouldBlock(p.domain);
        boolean allow = System.currentTimeMillis() < allowUntilMillis;
        if (!allow && adDomain && rewardAdvisor != null) {
            allow = rewardAdvisor.autoAllowIfRemembered();
        }
        boolean block = !allow && adDomain;
        byte[] response;
        if (block) {
            // Locally blocked replies are never cached and the cache is
            // never consulted for a blocked domain, even if an earlier
            // allowed window cached an upstream answer for it.
            response = p.blockedResponse();
        } else {
            // Cache only for plain recursive queries: EDNS/DO or CD
            // queries bypass it entirely (see DnsPackets.isCacheableQuery).
            boolean cacheable = DnsPackets.isCacheableQuery(p.query, p.endOfQuestion);
            response = cacheable
                    ? dnsCache.get(p.domain, p.qtype, p.qclass,
                            p.query, System.currentTimeMillis())
                    : null;
            if (response == null) {
                response = forwardDns(p);
                if (cacheable && response != null) {
                    // put() itself rejects SERVFAIL/error/truncated/empty
                    // answers, so only valid upstream answers are stored.
                    dnsCache.put(p.domain, p.qtype, p.qclass, response,
                            System.currentTimeMillis());
                }
            }
        }
        if (response != null && response.length >= 12) {
            byte[] reply = p.packetForResponse(response);
            if (reply != null) {
                try {
                    synchronized (this) {
                        if (running.get() && workers == sessionWorkers && out != null)
                            out.write(reply);
                    }
                } catch (IOException e) {
                    Log.w("AdsKill", "VPN response write failed", e);
                }
            }
        }
        synchronized (statsLock) {
            // Session check + increment are atomic w.r.t. the shutdown
            // persist, so a count is never lost between the two.
            if (!running.get() || workers != sessionWorkers) return;
            queryCount.incrementAndGet();
            if (block) blockedCount.incrementAndGet();
        }
        persistStatsThrottled();
        notifyStatusThrottled();
        if (block && rewardAdvisor != null) rewardAdvisor.onBlockedAdvertisingDomain(p.domain);
    }

    /**
     * Forwards to Cloudflare and returns the first response that provably
     * answers this query, or an explicit SERVFAIL if both upstreams fail
     * (never null/silence: the resolver would otherwise wait out its own
     * much longer timeout).
     *
     * <p>Anti-spoofing: the socket is connect()ed to the upstream before
     * sending, so the kernel only delivers datagrams from that exact
     * address/port; each candidate must additionally pass
     * {@link DnsPackets#isResponseToQuery} (ID, QR, QDCOUNT, identical
     * question). Non-matching datagrams are discarded and receiving
     * continues until the per-upstream deadline, so one injected packet
     * cannot win the race or kill the query.
     */
    private byte[] forwardDns(DnsPackets p) {
        byte[] query = p.query;
        String[] upstream = {"1.1.1.1", "1.0.0.1"};
        for (String address : upstream) {
            try (DatagramSocket socket = new DatagramSocket()) {
                if (!protect(socket)) return p.servFailResponse();
                InetAddress upstreamAddress = InetAddress.getByName(address);
                socket.connect(upstreamAddress, 53);
                // Connected socket: no destination needed on the packet.
                socket.send(new DatagramPacket(query, query.length));
                long deadlineNanos = System.nanoTime()
                        + UPSTREAM_TIMEOUT_MS * 1_000_000L;
                byte[] data = new byte[4096];
                while (true) {
                    long remainingMs = (deadlineNanos - System.nanoTime()
                            + 999_999L) / 1_000_000L;
                    if (remainingMs <= 0) {
                        Log.w("AdsKill", "DNS upstream timeout: " + address);
                        break;
                    }
                    socket.setSoTimeout((int) remainingMs);
                    DatagramPacket answer = new DatagramPacket(data, data.length);
                    try {
                        socket.receive(answer);
                    } catch (SocketTimeoutException e) {
                        Log.w("AdsKill", "DNS upstream timeout: " + address);
                        break;
                    }
                    byte[] response = Arrays.copyOf(data, answer.getLength());
                    if (DnsPackets.isResponseToQuery(query, response)) return response;
                    // Spoofed or stale datagram: discard, keep waiting
                    // for the genuine answer within the same deadline.
                }
            } catch (Exception e) {
                // Includes PortUnreachableException from the connected
                // socket (ICMP refusal): fail over to the next upstream
                // immediately instead of waiting out the deadline.
                Log.w("AdsKill", "DNS upstream unavailable: " + address, e);
            }
        }
        return p.servFailResponse();
    }

    private void createChannel() {
        NotificationManager nm = getSystemService(NotificationManager.class);
        NotificationChannel channel = new NotificationChannel(CHANNEL_ID, "Ads Kill VPN",
            NotificationManager.IMPORTANCE_LOW);
        nm.createNotificationChannel(channel);
    }

    private Notification makeNotification() {
        Intent open = new Intent(this, MainActivity.class);
        PendingIntent pending = PendingIntent.getActivity(this, 0, open,
            PendingIntent.FLAG_UPDATE_CURRENT | PendingIntent.FLAG_IMMUTABLE);
        Intent stop = new Intent(this, AdsVpnService.class).setAction(ACTION_STOP);
        PendingIntent stopPending = PendingIntent.getService(this, 17, stop,
            PendingIntent.FLAG_UPDATE_CURRENT | PendingIntent.FLAG_IMMUTABLE);
        return new Notification.Builder(this, CHANNEL_ID)
            .setSmallIcon(android.R.drawable.ic_lock_lock)
            .setContentTitle("Ads Kill")
            .setContentText(UiPrefs.text(this, "status_on") + " · DNS Cloudflare")
            .setOngoing(true)
            .setContentIntent(pending)
            .addAction(android.R.drawable.ic_menu_close_clear_cancel,
                UiPrefs.text(this, "stop"), stopPending)
            .build();
    }

    /** Immediate status broadcast (start/stop/allow/block transitions). */
    private void notifyStatus() {
        lastStatusBroadcastMillis.set(System.currentTimeMillis());
        sendBroadcast(new Intent(STATUS).setPackage(getPackageName()));
    }

    /** Query-path status broadcast, throttled to at most one per second. */
    private void notifyStatusThrottled() {
        long now = System.currentTimeMillis();
        long last = lastStatusBroadcastMillis.get();
        if (now - last >= STATUS_BROADCAST_INTERVAL_MS
                && lastStatusBroadcastMillis.compareAndSet(last, now)) {
            sendBroadcast(new Intent(STATUS).setPackage(getPackageName()));
        }
    }

    /** Persists counters at most once per STATS_PERSIST_INTERVAL_MS. */
    private void persistStatsThrottled() {
        if (System.currentTimeMillis() - lastStatsPersistMillis
                < STATS_PERSIST_INTERVAL_MS) return;
        synchronized (statsLock) {
            if (!statsInitialized) return; // session already shut down
            long now = System.currentTimeMillis();
            if (now - lastStatsPersistMillis < STATS_PERSIST_INTERVAL_MS) return;
            lastStatsPersistMillis = now;
            writeStatsLocked();
        }
    }

    /**
     * Final counter persist at shutdown. Guarded by statsInitialized so a
     * shutdown that never started a session (stale stop, onDestroy after
     * stop) cannot overwrite the stored counters with zeroes, and repeated
     * shutdowns persist only once.
     */
    private void persistStatsAtShutdown() {
        synchronized (statsLock) {
            if (!statsInitialized) return;
            statsInitialized = false;
            lastStatsPersistMillis = System.currentTimeMillis();
            writeStatsLocked();
        }
    }

    private void writeStatsLocked() {
        getSharedPreferences(PREFS, MODE_PRIVATE).edit()
            .putLong("queries", queryCount.get())
            .putLong("blocked", blockedCount.get())
            .apply();
    }

    /**
     * Shut down the actual VPN interface immediately, not merely its command
     * queue. Safe to call repeatedly from UI, notification, revoke or destroy.
     */
    private void shutdownVpn() {
        running.set(false);
        active = false;
        // Close the TUN first so Android releases the VPN and the reader unblocks.
        ParcelFileDescriptor oldTun = tun;
        tun = null;
        try { if (oldTun != null) oldTun.close(); } catch (IOException ignored) {}
        FileOutputStream oldOut = out;
        out = null;
        try { if (oldOut != null) oldOut.close(); } catch (IOException ignored) {}
        ExecutorService oldWorkers = workers;
        workers = null;
        if (oldWorkers != null) oldWorkers.shutdownNow();
        allowUntilMillis = 0L;
        persistStatsAtShutdown();
        getSharedPreferences(PREFS, MODE_PRIVATE).edit()
            .putLong("allow_until", 0L).apply();
        if (sessionAudio != null) sessionAudio.restore();
        if (rewardAdvisor != null) rewardAdvisor.dismiss();
        stopForeground(STOP_FOREGROUND_REMOVE);
        notifyStatus();
    }

    /** Exposed only to the app's own in-process emergency overlay. */
    void stopFromOverlay() {
        getSharedPreferences(PREFS, MODE_PRIVATE).edit()
            .putBoolean(PREF_VPN_REQUESTED, false).commit();
        shutdownVpn();
        stopSelf();
    }

    @Override public void onRevoke() {
        getSharedPreferences(PREFS, MODE_PRIVATE).edit()
            .putBoolean(PREF_VPN_REQUESTED, false).apply();
        shutdownVpn();
        stopSelf();
        super.onRevoke();
    }

    @Override public void onDestroy() {
        getSharedPreferences(PREFS, MODE_PRIVATE).edit()
            .putBoolean(PREF_VPN_REQUESTED, false).apply();
        shutdownVpn();
        super.onDestroy();
    }

    @Override public android.os.IBinder onBind(Intent intent) {
        return super.onBind(intent);
    }
}
