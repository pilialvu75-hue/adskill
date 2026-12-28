package dev.aivexus.adskill;

import java.util.Arrays;
import java.util.LinkedHashMap;
import java.util.Locale;
import java.util.Map;

/**
 * Pure, thread-safe LRU cache for upstream DNS responses. No Android
 * dependencies, so it is unit-testable standalone; the clock is supplied by
 * the caller ({@code nowMillis}) for deterministic tests.
 *
 * <p>Key: canonical wire-format question name (length-prefixed labels,
 * ASCII case-folded) + qtype + qclass. The dotted name alone is NOT the
 * identity: a label may itself contain a dot, so two different wire names
 * can share one dotted rendering and must never share an entry. Callers
 * must only use the cache for queries accepted by
 * {@link DnsPackets#isCacheableQuery} (opcode 0, RD set, AD/CD/Z clear,
 * no EDNS/additional), so flag-dependent answers are never replayed
 * across different query flags.
 *
 * <p>Only successful, complete, plain answers are stored: QR set,
 * opcode 0, RD set, TC/AD/CD/Z clear, rcode 0, at least one answer
 * record, NO authority/additional records, and only direct A/AAAA IN
 * answer records with the matching owner, type and exact address size.
 * Compression is accepted only as a pointer to the complete question name;
 * other compressed forms and record types (including aliases and OPT)
 * are forwarded uncached. This intentionally conservative cache is not a
 * general DNS record validator. Error responses, truncated responses, empty
 * answers and locally generated blocked/NXDOMAIN replies are therefore
 * never cached. Lifetime is the minimum TTL of the answer records with
 * NO artificial minimum (TTL 0 is never stored; a TTL 1 answer expires
 * after 1s) and a 3600s maximum cap; on a hit the transaction ID and
 * question section are rewritten from the new query and answer TTLs are
 * set to the whole seconds remaining until the earliest answer expiry
 * (including the local cap). In the final fractional second a hit carries
 * TTL 0, so a downstream resolver cannot extend the lifetime.
 * {@code nowMillis} must come from a
 * monotonic clock (e.g. Android {@code SystemClock.elapsedRealtime()}),
 * never wall-clock time, so clock changes cannot extend an entry.
 *
 * <p>Sessions: {@link #beginSession()} empties the cache and returns a
 * generation token; the generation-checked get/put overloads reject
 * work belonging to an older session, so a worker from a previous VPN
 * session finishing late cannot insert into (or read from) the new
 * session's cache. {@link #clear()} also invalidates the token.
 */
public final class DnsResponseCache {
    public static final int DEFAULT_MAX_ENTRIES = 512;
    static final long MAX_TTL_SECONDS = 3600L;

    private final int maxEntries;
    private final LinkedHashMap<Key, Entry> entries;
    private long generation = 0L;

    public DnsResponseCache() {
        this(DEFAULT_MAX_ENTRIES);
    }

    public DnsResponseCache(final int capacity) {
        if (capacity <= 0) throw new IllegalArgumentException("capacity must be > 0");
        this.maxEntries = capacity;
        // Access-order map: get() refreshes recency, eldest entry is the LRU one.
        this.entries = new LinkedHashMap<Key, Entry>(16, 0.75f, true) {
            @Override protected boolean removeEldestEntry(Map.Entry<Key, DnsResponseCache.Entry> eldest) {
                return size() > capacity;
            }
        };
    }

    /**
     * Cached response for the key, adapted to {@code query}: transaction ID
     * rewritten and the question section copied verbatim from the query, so
     * the reply echoes exactly what this client asked (including name
     * case). Null on miss/expiry; expired entries are evicted on access.
     */
    public synchronized byte[] get(String name, int qtype, int qclass,
                                   byte[] query, long nowMillis) {
        return get(name, qtype, qclass, query, nowMillis, generation);
    }

    /** Generation-checked {@link #get}: null for a stale session token. */
    public synchronized byte[] get(String name, int qtype, int qclass,
                                   byte[] query, long nowMillis, long session) {
        if (session != generation) return null;
        if (name == null || query == null || query.length < 12) return null;
        int queryEnd = DnsPackets.questionEnd(query);
        if (queryEnd < 0 || !DnsPackets.isCacheableQuery(query, queryEnd)) return null;
        byte[] wireName = canonicalWireName(query, queryEnd);
        if (wireName == null) return null;
        Key key = new Key(wireName, qtype, qclass);
        Entry entry = entries.get(key);
        if (entry == null) return null;
        if (nowMillis < entry.storedAtMillis || nowMillis >= entry.expiresAtMillis) {
            entries.remove(key);
            return null;
        }
        int queryQuestionEnd = DnsPackets.questionEnd(query);
        String queryName = DnsPackets.questionNameLowercase(query);
        if (queryQuestionEnd < 0 || queryName == null
                || !queryName.equals(normalize(name))
                || DnsPackets.u16(query, queryQuestionEnd - 4) != qtype
                || DnsPackets.u16(query, queryQuestionEnd - 2) != qclass
                || queryQuestionEnd != DnsPackets.questionEnd(entry.response)) return null;
        byte[] copy = Arrays.copyOf(entry.response, entry.response.length);
        copy[0] = query[0];
        copy[1] = query[1];
        System.arraycopy(query, 12, copy, 12, queryQuestionEnd - 12);
        // All answer RRs are one direct address RRset. Floor the remaining
        // time (not the elapsed time), including the shortest authoritative
        // TTL and our cap. A final fractional-second hit must carry TTL 0.
        long remainingSeconds = (entry.expiresAtMillis - nowMillis) / 1000L;
        for (int offset : entry.ttlOffsets) {
            put32(copy, offset, remainingSeconds);
        }
        return copy;
    }

    /**
     * Stores {@code response} under the key if it is cacheable (see class
     * doc); returns whether it was stored. The response's question must
     * match the key, so a mismatched reply can never be served later.
     */
    public synchronized boolean put(String name, int qtype, int qclass,
                                    byte[] response, long nowMillis) {
        return put(name, qtype, qclass, response, nowMillis, generation);
    }

    /** Generation-checked {@link #put}: false for a stale session token. */
    public synchronized boolean put(String name, int qtype, int qclass,
                                    byte[] response, long nowMillis, long session) {
        if (session != generation) return false;
        if (name == null || response == null || response.length < 12
                || response.length > 4000) return false; // TUN response limit
        if (qclass != 1 || (qtype != 1 && qtype != 28)) return false;
        if ((response[2] & 0x80) == 0) return false;        // QR must be 1
        if ((response[2] & 0x78) != 0) return false;        // opcode must be 0
        if ((response[2] & 0x02) != 0) return false;        // TC: truncated, never cache
        if ((response[2] & 0x01) == 0) return false;        // RD must be set (plain query)
        if ((response[3] & 0x70) != 0) return false;        // Z/AD/CD must be clear
        if ((response[3] & 0x0f) != 0) return false;        // rcode must be 0 (no SERVFAIL)
        int answers = DnsPackets.u16(response, 6);
        if (answers == 0) return false;                     // no answer records
        // First version: never cache authority/additional (incl. OPT).
        // Those sections would otherwise be replayed without aging.
        if (DnsPackets.u16(response, 8) != 0
                || DnsPackets.u16(response, 10) != 0) return false;
        int questionEnd = DnsPackets.questionEnd(response);
        if (questionEnd < 0) return false;
        // Bound the header count by the packet size BEFORE allocating:
        // every record needs at least 1 (name) + 10 (fixed) bytes.
        if (answers > (response.length - questionEnd) / 11) return false;
        String questionName = DnsPackets.questionNameLowercase(response);
        if (questionName == null || !questionName.equals(normalize(name))) return false;
        byte[] wireName = canonicalWireName(response, questionEnd);
        if (wireName == null) return false;
        if (DnsPackets.u16(response, questionEnd - 4) != qtype
                || DnsPackets.u16(response, questionEnd - 2) != qclass) return false;

        int offset = questionEnd;
        long minTtl = Long.MAX_VALUE;
        int[] ttlOffsets = new int[answers];
        for (int i = 0; i < answers; i++) {
            offset = skipDirectAnswerOwner(response, offset, wireName);
            if (offset < 0 || offset + 10 > response.length) return false;
            // Direct address RRset only: OPT and all name-bearing/unknown
            // RDATA types are excluded rather than partially decoded.
            if (DnsPackets.u16(response, offset) != qtype
                    || DnsPackets.u16(response, offset + 2) != 1) return false;
            int rdLength = DnsPackets.u16(response, offset + 8);
            if (rdLength != (qtype == 1 ? 4 : 16)) return false;
            long ttl = u32(response, offset + 4);
            // RFC 2181 section 8: the most significant TTL bit must be 0;
            // treat it as zero (never cache it), not a very long lifetime.
            if (ttl == 0L || ttl > 0x7fff_ffffL) return false;
            ttlOffsets[i] = offset + 4;
            minTtl = Math.min(minTtl, ttl);
            offset += 10 + rdLength;
            if (offset > response.length) return false;
        }
        if (offset != response.length) return false;        // trailing garbage
        if (minTtl == 0L) return false;                     // TTL 0: never cache

        // No artificial minimum: only the maximum cap applies, so an
        // answer is never served past its authoritative TTL.
        long ttlSeconds = Math.min(MAX_TTL_SECONDS, minTtl);
        entries.put(new Key(wireName, qtype, qclass),
                new Entry(Arrays.copyOf(response, response.length),
                        nowMillis, nowMillis + ttlSeconds * 1000L, ttlOffsets));
        return true;
    }

    public synchronized int size() {
        return entries.size();
    }

    /** Empties the cache and invalidates any session token. */
    public synchronized void clear() {
        generation++;
        entries.clear();
    }

    /**
     * Starts a new session: empties the cache and returns the token the
     * generation-checked get/put overloads require for this session.
     */
    public synchronized long beginSession() {
        generation++;
        entries.clear();
        return generation;
    }

    public int maxEntries() {
        return maxEntries;
    }

    /**
     * Canonical identity of the question name: the length-prefixed wire
     * labels (terminating zero included), ASCII letters case-folded.
     * Unlike the dotted rendering this distinguishes e.g. the labels
     * ["a.b", "com"] from ["a", "b.com"]. Null if a label byte is outside
     * the printable range {@code DnsPackets.decode} accepts for queries.
     */
    private static byte[] canonicalWireName(byte[] msg, int questionEnd) {
        int nameEnd = questionEnd - 4;
        if (nameEnd <= 12 || nameEnd - 12 > 255) return null;
        byte[] wire = Arrays.copyOfRange(msg, 12, nameEnd);
        int offset = 0;
        while (true) {
            if (offset >= wire.length) return null;
            int count = wire[offset] & 0xff;
            if (count == 0) return offset == wire.length - 1 ? wire : null;
            if (count > 63 || offset + 1 + count > wire.length) return null;
            for (int i = offset + 1; i <= offset + count; i++) {
                int b = wire[i] & 0xff;
                if (b < 33 || b > 126) return null;
                if (b >= 'A' && b <= 'Z') wire[i] = (byte) (b + ('a' - 'A'));
            }
            offset += 1 + count;
        }
    }

    private static String normalize(String name) {
        String normalized = name.toLowerCase(Locale.ROOT);
        if (normalized.endsWith(".")) {
            normalized = normalized.substring(0, normalized.length() - 1);
        }
        return normalized;
    }

    /**
     * Accept only a direct owner identical to the question: either the
     * known pointer to offset 12 (the uncompressed question's first label)
     * or the entire uncompressed wire name. Other compression forms might
     * be valid, but they are not needed for this conservative cache and
     * cannot accidentally point into an RR header, RDATA or mutable TTL.
     */
    private static int skipDirectAnswerOwner(byte[] msg, int offset, byte[] wireName) {
        if (offset < 12 || offset >= msg.length) return -1;
        if ((msg[offset] & 0xc0) == 0xc0) {
            return offset + 1 < msg.length && msg[offset] == (byte) 0xc0
                    && msg[offset + 1] == 12 ? offset + 2 : -1;
        }
        if (wireName.length > msg.length - offset) return -1;
        for (int i = 0; i < wireName.length; i++) {
            int value = msg[offset + i] & 0xff;
            if (value >= 'A' && value <= 'Z') value += 'a' - 'A';
            if (value != (wireName[i] & 0xff)) return -1;
        }
        return offset + wireName.length;
    }

    private static long u32(byte[] b, int at) {
        return ((long) (b[at] & 0xff) << 24) | ((b[at + 1] & 0xff) << 16)
                | ((b[at + 2] & 0xff) << 8) | (b[at + 3] & 0xff);
    }

    private static void put32(byte[] b, int at, long v) {
        b[at] = (byte) (v >>> 24);
        b[at + 1] = (byte) (v >>> 16);
        b[at + 2] = (byte) (v >>> 8);
        b[at + 3] = (byte) v;
    }

    private static final class Key {
        private final byte[] wireName;
        private final int qtype;
        private final int qclass;

        Key(byte[] wireName, int qtype, int qclass) {
            this.wireName = wireName;
            this.qtype = qtype;
            this.qclass = qclass;
        }

        @Override public boolean equals(Object other) {
            if (!(other instanceof Key)) return false;
            Key that = (Key) other;
            return qtype == that.qtype && qclass == that.qclass
                    && Arrays.equals(wireName, that.wireName);
        }

        @Override public int hashCode() {
            return (Arrays.hashCode(wireName) * 31 + qtype) * 31 + qclass;
        }
    }

    private static final class Entry {
        final byte[] response;
        final long storedAtMillis;
        final long expiresAtMillis;
        final int[] ttlOffsets;

        Entry(byte[] response, long storedAtMillis, long expiresAtMillis, int[] ttlOffsets) {
            this.response = response;
            this.storedAtMillis = storedAtMillis;
            this.expiresAtMillis = expiresAtMillis;
            this.ttlOffsets = ttlOffsets;
        }
    }
}
