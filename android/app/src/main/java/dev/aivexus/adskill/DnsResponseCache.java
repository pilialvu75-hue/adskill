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
 * <p>Key: lowercase name + qtype + qclass. Callers must only use the cache
 * for queries accepted by {@link DnsPackets#isCacheableQuery} (RD set, CD
 * clear, no EDNS/additional), so flag-dependent answers are never replayed
 * across different query flags.
 *
 * <p>Only successful, complete answers are stored: rcode 0, TC clear, at
 * least one answer record, and a fully well-formed message (all sections
 * parse, no trailing bytes, question matching the key). Error responses,
 * truncated responses, empty answers and locally generated blocked/NXDOMAIN
 * replies are therefore never cached. Lifetime is the minimum TTL of the
 * answer records, clamped to [5s, 3600s]; on a hit the transaction ID
 * and question section are rewritten from the new query and answer TTLs
 * are decremented by the
 * elapsed time so downstream resolvers cannot extend them.
 */
public final class DnsResponseCache {
    public static final int DEFAULT_MAX_ENTRIES = 512;
    static final long MIN_TTL_SECONDS = 5L;
    static final long MAX_TTL_SECONDS = 3600L;

    private final int maxEntries;
    private final LinkedHashMap<Key, Entry> entries;

    public DnsResponseCache() {
        this(DEFAULT_MAX_ENTRIES);
    }

    public DnsResponseCache(final int capacity) {
        if (capacity <= 0) throw new IllegalArgumentException("capacity must be > 0");
        this.maxEntries = capacity;
        // Access-order map: get() refreshes recency, eldest entry is the LRU one.
        this.entries = new LinkedHashMap<Key, Entry>(16, 0.75f, true) {
            @Override protected boolean removeEldestEntry(Map.Entry<Key, Entry> eldest) {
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
        if (name == null || query == null || query.length < 12) return null;
        Key key = new Key(normalize(name), qtype, qclass);
        Entry entry = entries.get(key);
        if (entry == null) return null;
        if (nowMillis >= entry.expiresAtMillis) {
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
        long elapsedSeconds = (nowMillis - entry.storedAtMillis) / 1000L;
        if (elapsedSeconds > 0) {
            for (int offset : entry.ttlOffsets) {
                long original = u32(entry.response, offset);
                put32(copy, offset, original > elapsedSeconds ? original - elapsedSeconds : 0L);
            }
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
        if (name == null || response == null || response.length < 12) return false;
        if ((response[2] & 0x80) == 0) return false;        // QR must be 1
        if ((response[2] & 0x02) != 0) return false;        // TC: truncated, never cache
        if ((response[3] & 0x0f) != 0) return false;        // rcode must be 0
        int answers = DnsPackets.u16(response, 6);
        if (answers == 0) return false;                     // no answer records
        int questionEnd = DnsPackets.questionEnd(response);
        if (questionEnd < 0) return false;
        String questionName = DnsPackets.questionNameLowercase(response);
        if (questionName == null || !questionName.equals(normalize(name))) return false;
        if (DnsPackets.u16(response, questionEnd - 4) != qtype
                || DnsPackets.u16(response, questionEnd - 2) != qclass) return false;

        int offset = questionEnd;
        long minTtl = Long.MAX_VALUE;
        int[] ttlOffsets = new int[answers];
        for (int i = 0; i < answers; i++) {
            offset = skipName(response, offset);
            if (offset < 0 || offset + 10 > response.length) return false;
            ttlOffsets[i] = offset + 4;
            minTtl = Math.min(minTtl, u32(response, offset + 4));
            offset += 10 + DnsPackets.u16(response, offset + 8);
            if (offset > response.length) return false;
        }
        // Authority/additional must also be well-formed (their TTL fields,
        // e.g. an OPT record's, do not count toward the lifetime).
        int others = DnsPackets.u16(response, 8) + DnsPackets.u16(response, 10);
        for (int i = 0; i < others; i++) {
            offset = skipName(response, offset);
            if (offset < 0 || offset + 10 > response.length) return false;
            offset += 10 + DnsPackets.u16(response, offset + 8);
            if (offset > response.length) return false;
        }
        if (offset != response.length) return false;        // trailing garbage

        long ttlSeconds = Math.max(MIN_TTL_SECONDS, Math.min(MAX_TTL_SECONDS, minTtl));
        entries.put(new Key(normalize(name), qtype, qclass),
                new Entry(Arrays.copyOf(response, response.length),
                        nowMillis, nowMillis + ttlSeconds * 1000L, ttlOffsets));
        return true;
    }

    public synchronized int size() {
        return entries.size();
    }

    public synchronized void clear() {
        entries.clear();
    }

    public int maxEntries() {
        return maxEntries;
    }

    private static String normalize(String name) {
        String normalized = name.toLowerCase(Locale.ROOT);
        if (normalized.endsWith(".")) {
            normalized = normalized.substring(0, normalized.length() - 1);
        }
        return normalized;
    }

    /**
     * Offset just past a possibly compressed domain name, or -1 if
     * malformed. Compression pointers are followed with a jump limit so
     * pointer loops terminate as malformed instead of hanging.
     */
    private static int skipName(byte[] msg, int offset) {
        int next = -1; // offset after the name in the original stream
        int jumps = 0;
        while (true) {
            if (offset < 0 || offset >= msg.length) return -1;
            int count = msg[offset] & 0xff;
            if (count == 0) return next >= 0 ? next : offset + 1;
            if ((count & 0xc0) == 0xc0) {
                if (offset + 1 >= msg.length) return -1;
                if (next < 0) next = offset + 2;
                if (++jumps > 16) return -1;
                offset = ((count & 0x3f) << 8) | (msg[offset + 1] & 0xff);
                continue;
            }
            if ((count & 0xc0) != 0 || count > 63) return -1;
            offset += 1 + count;
            if (offset > msg.length) return -1;
        }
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
        private final String name;
        private final int qtype;
        private final int qclass;

        Key(String name, int qtype, int qclass) {
            this.name = name;
            this.qtype = qtype;
            this.qclass = qclass;
        }

        @Override public boolean equals(Object other) {
            if (!(other instanceof Key)) return false;
            Key that = (Key) other;
            return qtype == that.qtype && qclass == that.qclass && name.equals(that.name);
        }

        @Override public int hashCode() {
            return (name.hashCode() * 31 + qtype) * 31 + qclass;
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
