package dev.aivexus.adskill;

import java.io.ByteArrayOutputStream;
import java.nio.charset.StandardCharsets;
import java.util.Arrays;

/**
 * Standalone tests for the pure DNS classes (no Android dependencies).
 * Compile and run with only the pure sources, e.g.:
 *   javac -d /tmp/dns-test \
 *     android/app/src/main/java/dev/aivexus/adskill/DnsPackets.java \
 *     android/app/src/main/java/dev/aivexus/adskill/DnsResponseCache.java \
 *     android/app/src/main/java/dev/aivexus/adskill/BlockRules.java \
 *     android/tests/DnsHardeningTest.java
 *   java -cp /tmp/dns-test dev.aivexus.adskill.DnsHardeningTest
 */
public final class DnsHardeningTest {
    private static int checks = 0;

    public static void main(String[] args) {
        testResponseVerification();
        testServFail();
        testCacheableQuery();
        testCache();
        testBlockRules();
        System.out.println("PASS: DNS verification, SERVFAIL, cache, block rules ("
                + checks + " checks)");
    }

    // ---- anti-spoofing verification (P0-1) ----

    private static void testResponseVerification() {
        byte[] query = query(0x1234, "example.com", 1);
        byte[] good = response(0x1234, "example.com", 1, 0x8180, 60L);
        verify(DnsPackets.isResponseToQuery(query, good), "matching response accepted");
        verify(DnsPackets.isResponseToQuery(query,
                response(0x1234, "EXAMPLE.COM", 1, 0x8180, 60L)),
                "question name match is case-insensitive");
        verify(!DnsPackets.isResponseToQuery(query,
                response(0x1234, "other.com", 1, 0x8180, 60L)),
                "mismatched name rejected");
        verify(!DnsPackets.isResponseToQuery(query,
                response(0x1234, "sub.example.com", 1, 0x8180, 60L)),
                "subdomain question rejected");
        verify(!DnsPackets.isResponseToQuery(query,
                response(0x1234, "example.com", 28, 0x8180, 60L)),
                "mismatched qtype rejected");
        byte[] wrongClass = good.clone();
        wrongClass[DnsPackets.questionEnd(good) - 1] = 3; // qclass CH instead of IN
        verify(!DnsPackets.isResponseToQuery(query, wrongClass),
                "mismatched qclass rejected");
        verify(!DnsPackets.isResponseToQuery(query,
                response(0x9999, "example.com", 1, 0x8180, 60L)),
                "wrong ID rejected");
        verify(!DnsPackets.isResponseToQuery(query, query),
                "QR=0 (a query, not a response) rejected");
        byte[] qd0 = good.clone();
        put16(qd0, 4, 0);
        verify(!DnsPackets.isResponseToQuery(query, qd0), "QDCOUNT=0 rejected");
        byte[] qd2 = good.clone();
        put16(qd2, 4, 2);
        verify(!DnsPackets.isResponseToQuery(query, qd2), "QDCOUNT=2 rejected");
        verify(!DnsPackets.isResponseToQuery(query, Arrays.copyOf(good, 10)),
                "truncated response rejected");
        verify(!DnsPackets.isResponseToQuery(query, null), "null response rejected");
        verify(!DnsPackets.isResponseToQuery(null, good), "null query rejected");
        // An error response that still echoes the question is a genuine
        // answer to this query (NXDOMAIN): verification passes, caching
        // is what must refuse it (checked in testCache).
        verify(DnsPackets.isResponseToQuery(query,
                response(0x1234, "example.com", 1, 0x8183)),
                "NXDOMAIN echoing the question accepted as genuine");
    }

    // ---- SERVFAIL ----

    private static void testServFail() {
        byte[] query = query(0x4242, "example.com", 1);
        query[3] |= 0x10; // CD set: must be copied
        int end = DnsPackets.questionEnd(query);
        byte[] fail = DnsPackets.servFailResponse(query, end);
        verify(fail != null && fail.length == end, "SERVFAIL is header+question only");
        verify(DnsPackets.u16(fail, 0) == 0x4242, "SERVFAIL keeps query ID");
        verify((fail[2] & 0x80) != 0, "SERVFAIL QR=1");
        verify((fail[2] & 0x01) != 0, "SERVFAIL copies RD");
        verify((fail[3] & 0x80) != 0, "SERVFAIL RA=1");
        verify((fail[3] & 0x10) != 0, "SERVFAIL copies CD");
        verify((fail[3] & 0x0f) == 2, "SERVFAIL rcode=2");
        verify(DnsPackets.u16(fail, 4) == 1, "SERVFAIL QDCOUNT=1");
        verify(DnsPackets.u16(fail, 6) == 0 && DnsPackets.u16(fail, 8) == 0
                && DnsPackets.u16(fail, 10) == 0, "SERVFAIL record counts zeroed");
        verify(Arrays.equals(Arrays.copyOfRange(fail, 12, end),
                Arrays.copyOfRange(query, 12, end)), "SERVFAIL question copied verbatim");

        // EDNS OPT in the query is dropped, not echoed.
        byte[] ednsQuery = concat(header(0x4242, 0x0100, 1, 0, 0, 1),
                question("example.com", 1, 1), optRecord());
        int ednsEnd = DnsPackets.questionEnd(ednsQuery);
        byte[] ednsFail = DnsPackets.servFailResponse(ednsQuery, ednsEnd);
        verify(ednsFail != null && ednsFail.length == ednsEnd
                && DnsPackets.u16(ednsFail, 10) == 0, "SERVFAIL drops EDNS OPT");

        verify(DnsPackets.servFailResponse(null, end) == null, "SERVFAIL null query");
        verify(DnsPackets.servFailResponse(query, end + 1) == null,
                "SERVFAIL wrong endOfQuestion");

        // Instance path through a decoded TUN packet, incl. qtype/qclass.
        DnsPackets packet = DnsPackets.decode(ipUdpPacket(query(0x7777, "Example.COM", 28)),
                28 + query(0x7777, "Example.COM", 28).length);
        verify(packet != null, "decode of synthetic TUN packet");
        verify("example.com".equals(packet.domain), "decode lowercases domain");
        verify(packet.qtype == 28 && packet.qclass == 1, "decode exposes qtype/qclass");
        byte[] instanceFail = packet.servFailResponse();
        verify(instanceFail != null && (instanceFail[3] & 0x0f) == 2
                && DnsPackets.u16(instanceFail, 0) == 0x7777,
                "instance SERVFAIL");
        byte[] blocked = packet.blockedResponse();
        verify((blocked[3] & 0x0f) == 3, "blocked response stays NXDOMAIN");
    }

    // ---- cache eligibility of queries ----

    private static void testCacheableQuery() {
        byte[] plain = query(1, "example.com", 1);
        int end = DnsPackets.questionEnd(plain);
        verify(DnsPackets.isCacheableQuery(plain, end), "plain RD query is cacheable");
        byte[] cd = plain.clone();
        cd[3] |= 0x10;
        verify(!DnsPackets.isCacheableQuery(cd, end), "CD=1 bypasses cache");
        byte[] noRd = concat(header(1, 0x0000, 1, 0, 0, 0), question("example.com", 1, 1));
        verify(!DnsPackets.isCacheableQuery(noRd, DnsPackets.questionEnd(noRd)),
                "RD=0 bypasses cache");
        byte[] edns = concat(header(1, 0x0100, 1, 0, 0, 1),
                question("example.com", 1, 1), optRecord());
        verify(!DnsPackets.isCacheableQuery(edns, DnsPackets.questionEnd(edns)),
                "EDNS/additional (hence DO) bypasses cache");
        byte[] trailing = concat(plain, new byte[]{0});
        verify(!DnsPackets.isCacheableQuery(trailing, end),
                "trailing bytes bypass cache");
    }

    // ---- response cache ----

    private static void testCache() {
        long t0 = 1_000_000L;
        DnsResponseCache cache = new DnsResponseCache();
        byte[] answer = response(0x1111, "example.com", 1, 0x8180, 60L);
        verify(cache.put("example.com", 1, 1, answer, t0), "valid answer stored");
        byte[] hit = cache.get("EXAMPLE.COM", 1, 1, query(0xBEEF, "EXAMPLE.COM", 1), t0 + 10_000L);
        verify(hit != null, "cache hit (name case-insensitive)");
        verify(DnsPackets.u16(hit, 0) == 0xBEEF, "hit ID rewritten to new query");
        verify(hit[13] == 'E', "hit question section echoed verbatim (name case)");
        int ttlOffset = DnsPackets.questionEnd(answer) + 6; // ptr+type+class
        verify(read32(hit, ttlOffset) == 50L, "hit TTL decremented by elapsed time");
        byte[] laterHit = cache.get("example.com", 1, 1, query(0x2222, "example.com", 1), t0 + 20_000L);
        verify(laterHit != null && read32(laterHit, ttlOffset) == 40L,
                "stored entry not mutated by earlier hit");
        verify(cache.get("example.com", 28, 1, query(0x3333, "example.com", 28), t0) == null,
                "different qtype is a different key");
        verify(cache.get("other.com", 1, 1, query(0x3333, "other.com", 1), t0) == null, "unknown name misses");

        // Expiry at min answer TTL.
        DnsResponseCache expiring = new DnsResponseCache();
        expiring.put("example.com", 1, 1, response(1, "example.com", 1, 0x8180, 300L, 60L), t0);
        verify(expiring.get("example.com", 1, 1, query(2, "example.com", 1), t0 + 59_999L) != null,
                "hit before min-TTL expiry");
        verify(expiring.get("example.com", 1, 1, query(2, "example.com", 1), t0 + 60_000L) == null,
                "miss at min-TTL expiry");
        verify(expiring.size() == 0, "expired entry evicted on access");

        // TTL clamping to [5s, 3600s].
        DnsResponseCache clamped = new DnsResponseCache();
        clamped.put("low.example", 1, 1, response(1, "low.example", 1, 0x8180, 1L), t0);
        verify(clamped.get("low.example", 1, 1, query(2, "low.example", 1), t0 + 4_999L) != null,
                "TTL clamped up to 5s");
        verify(clamped.get("low.example", 1, 1, query(2, "low.example", 1), t0 + 5_000L) == null,
                "clamped-low entry expires at 5s");
        clamped.put("high.example", 1, 1, response(1, "high.example", 1, 0x8180, 100_000L), t0);
        verify(clamped.get("high.example", 1, 1, query(2, "high.example", 1), t0 + 3_599_999L) != null,
                "TTL clamped down to 3600s (still hit)");
        verify(clamped.get("high.example", 1, 1, query(2, "high.example", 1), t0 + 3_600_000L) == null,
                "clamped-high entry expires at 3600s");

        // Never cached: errors, truncation, empty answers, malformed.
        DnsResponseCache rejecting = new DnsResponseCache();
        verify(!rejecting.put("example.com", 1, 1,
                response(1, "example.com", 1, 0x8183), t0), "NXDOMAIN not cached");
        verify(!rejecting.put("example.com", 1, 1,
                response(1, "example.com", 1, 0x8182), t0), "SERVFAIL not cached");
        byte[] truncatedFlag = response(1, "example.com", 1, 0x8180, 60L);
        truncatedFlag[2] |= 0x02; // TC
        verify(!rejecting.put("example.com", 1, 1, truncatedFlag, t0), "TC=1 not cached");
        verify(!rejecting.put("example.com", 1, 1,
                response(1, "example.com", 1, 0x8180), t0), "no-answer not cached");
        byte[] good = response(1, "example.com", 1, 0x8180, 60L);
        verify(!rejecting.put("example.com", 1, 1,
                Arrays.copyOf(good, good.length - 2), t0), "truncated record not cached");
        verify(!rejecting.put("example.com", 1, 1,
                concat(good, new byte[]{0}), t0), "trailing garbage not cached");
        verify(!rejecting.put("other.com", 1, 1, good, t0),
                "question/key name mismatch not cached");
        verify(!rejecting.put("example.com", 28, 1, good, t0),
                "question/key qtype mismatch not cached");
        byte[] pointerLoop = good.clone();
        int answerAt = DnsPackets.questionEnd(good);
        pointerLoop[answerAt] = (byte) (0xc0 | (answerAt >>> 8));
        pointerLoop[answerAt + 1] = (byte) answerAt; // name points at itself
        verify(!rejecting.put("example.com", 1, 1, pointerLoop, t0),
                "compression pointer loop rejected, no hang");
        verify(rejecting.size() == 0, "nothing rejected was stored");

        // A well-formed additional OPT record does not block caching.
        byte[] withOpt = response(1, "example.com", 1, 0x8180, 60L);
        put16(withOpt, 10, 1);
        verify(rejecting.put("example.com", 1, 1, concat(withOpt, optRecord()), t0),
                "answer with additional OPT cached");

        // LRU eviction: touching an entry protects it.
        DnsResponseCache lru = new DnsResponseCache(3);
        lru.put("a.example", 1, 1, response(1, "a.example", 1, 0x8180, 600L), t0);
        lru.put("b.example", 1, 1, response(1, "b.example", 1, 0x8180, 600L), t0);
        lru.put("c.example", 1, 1, response(1, "c.example", 1, 0x8180, 600L), t0);
        verify(lru.get("a.example", 1, 1, query(2, "a.example", 1), t0) != null, "LRU touch a");
        lru.put("d.example", 1, 1, response(1, "d.example", 1, 0x8180, 600L), t0);
        verify(lru.size() == 3, "LRU capacity respected");
        verify(lru.get("b.example", 1, 1, query(2, "b.example", 1), t0) == null, "least recently used evicted");
        verify(lru.get("a.example", 1, 1, query(2, "a.example", 1), t0) != null, "recently used kept");
        verify(lru.get("c.example", 1, 1, query(2, "c.example", 1), t0) != null, "c kept");
        verify(lru.get("d.example", 1, 1, query(2, "d.example", 1), t0) != null, "newest kept");
    }

    // ---- block rules ----

    private static void testBlockRules() {
        verify(BlockRules.shouldBlock("doubleclick.net"), "exact suffix blocked");
        verify(BlockRules.shouldBlock("ads.doubleclick.net"), "subdomain blocked");
        verify(BlockRules.shouldBlock("a.b.doubleclick.net"), "deep subdomain blocked");
        verify(BlockRules.shouldBlock("DOUBLECLICK.NET"), "case-insensitive block");
        verify(BlockRules.shouldBlock("Ads.DoubleClick.Net"), "mixed-case subdomain blocked");
        verify(!BlockRules.shouldBlock("notdoubleclick.net"),
                "similar domain without label boundary not blocked");
        verify(!BlockRules.shouldBlock("doubleclick.net.evil.com"),
                "suffix as subdomain of another domain not blocked");
        verify(!BlockRules.shouldBlock("example.com"), "unlisted domain not blocked");
        verify(!BlockRules.shouldBlock(null), "null host not blocked");
        verify(!BlockRules.shouldBlock(""), "empty host not blocked");
        // Unchanged from the former linear scan: trailing dot is not stripped.
        verify(!BlockRules.shouldBlock("doubleclick.net."), "trailing dot not blocked");
        verify(BlockRules.count() == 19, "rule count unchanged");
    }

    // ---- message builders ----

    private static byte[] header(int id, int flags, int qd, int an, int ns, int ar) {
        byte[] h = new byte[12];
        put16(h, 0, id);
        put16(h, 2, flags);
        put16(h, 4, qd);
        put16(h, 6, an);
        put16(h, 8, ns);
        put16(h, 10, ar);
        return h;
    }

    private static byte[] question(String name, int qtype, int qclass) {
        ByteArrayOutputStream out = new ByteArrayOutputStream();
        for (String label : name.split("\\.")) {
            byte[] bytes = label.getBytes(StandardCharsets.US_ASCII);
            out.write(bytes.length);
            out.write(bytes, 0, bytes.length);
        }
        out.write(0);
        byte[] tail = new byte[4];
        put16(tail, 0, qtype);
        put16(tail, 2, qclass);
        out.write(tail, 0, tail.length);
        return out.toByteArray();
    }

    private static byte[] query(int id, String name, int qtype) {
        return concat(header(id, 0x0100, 1, 0, 0, 0), question(name, qtype, 1));
    }

    /** Response echoing the question, one A record per TTL (compressed name). */
    private static byte[] response(int id, String name, int qtype, int flags, long... ttls) {
        ByteArrayOutputStream out = new ByteArrayOutputStream();
        byte[] head = header(id, flags, 1, ttls.length, 0, 0);
        out.write(head, 0, head.length);
        byte[] q = question(name, qtype, 1);
        out.write(q, 0, q.length);
        for (long ttl : ttls) {
            byte[] record = new byte[16];
            record[0] = (byte) 0xc0;
            record[1] = 0x0c; // pointer to question name
            put16(record, 2, 1);  // type A
            put16(record, 4, 1);  // class IN
            put32(record, 6, ttl);
            put16(record, 10, 4); // rdlength
            record[12] = 93;
            record[13] = (byte) 184;
            record[14] = (byte) 216;
            record[15] = 34;
            out.write(record, 0, record.length);
        }
        return out.toByteArray();
    }

    private static byte[] optRecord() {
        byte[] opt = new byte[11];
        opt[0] = 0;            // root name
        put16(opt, 1, 41);     // type OPT
        put16(opt, 3, 1232);   // UDP payload size
        put32(opt, 5, 0L);     // extended rcode/flags (DO=0)
        put16(opt, 9, 0);      // rdlength
        return opt;
    }

    private static byte[] ipUdpPacket(byte[] dns) {
        int total = 28 + dns.length;
        byte[] packet = new byte[total];
        packet[0] = 0x45;
        put16(packet, 2, total);
        packet[8] = 64;
        packet[9] = 17; // UDP
        packet[12] = 10; packet[13] = 88; packet[14] = 0; packet[15] = 1;
        packet[16] = 10; packet[17] = 88; packet[18] = 0; packet[19] = 2;
        put16(packet, 20, 53000);
        put16(packet, 22, 53);
        put16(packet, 24, 8 + dns.length);
        System.arraycopy(dns, 0, packet, 28, dns.length);
        return packet;
    }

    private static byte[] concat(byte[]... parts) {
        ByteArrayOutputStream out = new ByteArrayOutputStream();
        for (byte[] part : parts) out.write(part, 0, part.length);
        return out.toByteArray();
    }

    private static void put16(byte[] b, int at, int v) {
        b[at] = (byte) (v >>> 8);
        b[at + 1] = (byte) v;
    }

    private static void put32(byte[] b, int at, long v) {
        b[at] = (byte) (v >>> 24);
        b[at + 1] = (byte) (v >>> 16);
        b[at + 2] = (byte) (v >>> 8);
        b[at + 3] = (byte) v;
    }

    private static long read32(byte[] b, int at) {
        return ((long) (b[at] & 0xff) << 24) | ((b[at + 1] & 0xff) << 16)
                | ((b[at + 2] & 0xff) << 8) | (b[at + 3] & 0xff);
    }

    private static void verify(boolean condition, String label) {
        checks++;
        if (!condition) throw new AssertionError("FAILED: " + label);
    }
}
