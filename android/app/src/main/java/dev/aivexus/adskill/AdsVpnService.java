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
import android.os.SystemClock;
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
    // Two protected, connected upstreams; explicit SERVFAIL after the
    // bounded receive deadline (not the client's full resolver timeout).
    private static final int UPSTREAM_TIMEOUT_MS = 1200;
    private final DnsResponseCache dnsCache = new DnsResponseCache();
    private final Object statsLock = new Object();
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
        getSharedPreferences(PREFS, MODE_PRIVATE).edit()
            .putLong("allow_until", until).apply();
        if (sessionAudio != null) sessionAudio.begin(until);
        notifyStatus();
        if (rewardAdvisor != null) rewardAdvisor.showStopControl();
    }

    void blockAdsNow() {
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
        long sessionCacheGeneration = dnsCache.beginSession();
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
            FileOutputStream sessionOut = new FileOutputStream(tun.getFileDescriptor());
            out = sessionOut;
            DnsSessionOutput sessionOutput = new DnsSessionOutput(sessionOut);
            ParcelFileDescriptor sessionTun = tun;
            ExecutorService sessionWorkers = DnsWorkQueue.create(DNS_WORKERS, DNS_PENDING_LIMIT);
            workers = sessionWorkers;
            new Thread(() -> serve(sessionTun, sessionWorkers, sessionCacheGeneration,
                    sessionOutput),
                    "ads-kill-dns").start();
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

    private void serve(ParcelFileDescriptor sessionTun, ExecutorService sessionWorkers,
                       long sessionCacheGeneration, DnsSessionOutput sessionOutput) {
        try {
            FileInputStream in = new FileInputStream(sessionTun.getFileDescriptor());
            byte[] buf = new byte[8192];
            while (running.get() && workers == sessionWorkers) {
                int n = in.read(buf);
                if (n <= 0) continue;
                DnsPackets request = DnsPackets.decode(buf, n);
                if (request == null) continue;
                // Drop under saturation; do not block Android's TUN reader.
                sessionWorkers.execute(() -> respond(request, sessionWorkers,
                        sessionCacheGeneration, sessionOutput));
            }
        } catch (Exception e) {
            if (running.get() && workers == sessionWorkers)
                Log.e("AdsKill", "DNS tunnel reader terminated", e);
        } finally {
            if (running.get() && workers == sessionWorkers) stopSelf();
        }
    }

    private void respond(DnsPackets p, ExecutorService sessionWorkers,
                         long sessionCacheGeneration, DnsSessionOutput sessionOutput) {
        if (!running.get() || workers != sessionWorkers) return;
        SharedPreferences prefs = getSharedPreferences(PREFS, MODE_PRIVATE);
        boolean adDomain = BlockRules.shouldBlock(p.domain);
        boolean allow = System.currentTimeMillis() < prefs.getLong("allow_until", 0L);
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
            // Monotonic clock for cache TTLs: wall-clock changes must
            // never extend a cached answer. The generation token ties
            // get/put to this VPN session (see DnsResponseCache).
            response = cacheable
                    ? dnsCache.get(p.domain, p.qtype, p.qclass, p.query,
                            SystemClock.elapsedRealtime(), sessionCacheGeneration)
                    : null;
            if (response == null) {
                response = forwardDns(p);
                if (cacheable && response != null) {
                    // put() itself rejects SERVFAIL/error/truncated/empty
                    // answers, so only valid upstream answers are stored;
                    // a late put from a previous session is rejected by
                    // the generation check.
                    dnsCache.put(p.domain, p.qtype, p.qclass, response,
                            SystemClock.elapsedRealtime(), sessionCacheGeneration);
                }
            }
        }
        if (response != null && response.length >= 12) {
            byte[] reply = p.packetForResponse(response);
            if (reply != null) {
                try {
                    sessionOutput.writeIfCurrent(this,
                            () -> running.get() && workers == sessionWorkers, reply);
                } catch (IOException e) {
                    Log.w("AdsKill", "VPN response write failed", e);
                }
            }
        }
        synchronized (statsLock) {
            if (!running.get() || workers != sessionWorkers) return;
            prefs.edit()
                .putLong("queries", prefs.getLong("queries", 0) + 1)
                .putLong("blocked", prefs.getLong("blocked", 0) + (block ? 1 : 0))
                .apply();
        }
        notifyStatus();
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

    private void notifyStatus() {
        sendBroadcast(new Intent(STATUS).setPackage(getPackageName()));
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
        dnsCache.clear(); // invalidate session token; no cross-session cache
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
