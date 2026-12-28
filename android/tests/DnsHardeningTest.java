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
        testConservativeAddressCache();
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
        // Opcode must correspond: an opcode-1 reply to an opcode-0 query
        // is not this query's answer; a matching opcode still passes.
        verify(!DnsPackets.isResponseToQuery(query,
                response(0x1234, "example.com", 1, 0x8980, 60L)),
                "mismatched opcode rejected");
        byte[] opcodeQuery = query(0x1234, "example.com", 1);
        opcodeQuery[2] |= 0x08; // opcode 1
        verify(DnsPackets.isResponseToQuery(opcodeQuery,
                response(0x1234, "example.com", 1, 0x8980, 60L)),
                "matching non-zero opcode accepted (forwarding unchanged)");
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
        byte[] ad = plain.clone();
        ad[3] |= 0x20; // AD
        verify(!DnsPackets.isCacheableQuery(ad, end), "AD=1 bypasses cache");
        byte[] opcode = plain.clone();
        opcode[2] |= 0x08; // opcode 1
        verify(!DnsPackets.isCacheableQuery(opcode, end),
                "opcode != 0 bypasses cache");
        byte[] qr = plain.clone();
        qr[2] |= (byte) 0x80;
        verify(!DnsPackets.isCacheableQuery(qr, end), "QR response bypasses cache");
        // A warmed cache must not mask anomalous query flags. The same
        // question is still valid for wire response matching/forwarding.
        DnsResponseCache warmed = new DnsResponseCache();
        long now = 123_000L;
        byte[] answer = response(1, "example.com", 1, 0x8180, 60L);
        verify(warmed.put("example.com", 1, 1, answer, now), "warm plain cache");
        int[] anomalousFlags = {0x0300, 0x0500, 0x0180, 0x0101, 0x010f};
        String[] anomaly = {"TC", "AA", "RA", "RCODE=1", "RCODE=15"};
        for (int i = 0; i < anomalousFlags.length; i++) {
            byte[] odd = plain.clone();
            put16(odd, 2, anomalousFlags[i]);
            verify(!DnsPackets.isCacheableQuery(odd, end), anomaly[i] + " bypasses cache");
            verify(warmed.get("example.com", 1, 1, odd, now) == null,
                    anomaly[i] + " cannot receive cached answer");
            verify(DnsPackets.isResponseToQuery(odd, answer),
                    anomaly[i] + " response identity stays forwarding-compatible");
        }
        verify(warmed.get("example.com", 1, 1, plain, now) != null,
                "plain query still hits after anomalous query misses");
        byte[] ipv6 = query(1, "example.com", 28);
        verify(DnsPackets.isCacheableQuery(ipv6, DnsPackets.questionEnd(ipv6)),
                "AAAA IN query cacheable");
        byte[] cname = query(1, "example.com", 5);
        verify(!DnsPackets.isCacheableQuery(cname, DnsPackets.questionEnd(cname)),
                "CNAME query forwarded uncached");
        byte[] chaos = plain.clone();
        put16(chaos, end - 2, 3);
        verify(!DnsPackets.isCacheableQuery(chaos, end), "non-IN query bypasses cache");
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
        byte[] almostExpired = expiring.get("example.com", 1, 1,
                query(2, "example.com", 1), t0 + 59_999L);
        verify(almostExpired != null, "hit before min-TTL expiry");
        verify(read32(almostExpired, ttlOffset) == 0L
                && read32(almostExpired, ttlOffset + 16) == 0L,
                "whole direct RRset expires at earliest TTL; final fractional hit carries zero");
        verify(expiring.get("example.com", 1, 1, query(2, "example.com", 1), t0 + 60_000L) == null,
                "miss at min-TTL expiry");
        verify(expiring.size() == 0, "expired entry evicted on access");

        // No artificial minimum TTL: TTL 0 is never stored, TTL 1/4
        // expire exactly at 1s/4s (never served past the authoritative
        // TTL); only the 3600s maximum cap remains.
        DnsResponseCache clamped = new DnsResponseCache();
        verify(!clamped.put("zero.example", 1, 1,
                response(1, "zero.example", 1, 0x8180, 0L), t0),
                "TTL 0 not cached");
        verify(!clamped.put("mixed.example", 1, 1,
                response(1, "mixed.example", 1, 0x8180, 60L, 0L), t0),
                "any TTL 0 answer record blocks caching");
        verify(clamped.put("low.example", 1, 1,
                response(1, "low.example", 1, 0x8180, 1L), t0), "TTL 1 stored");
        byte[] lowHit = clamped.get("low.example", 1, 1,
                query(2, "low.example", 1), t0 + 999L);
        verify(lowHit != null && read32(lowHit, DnsPackets.questionEnd(lowHit) + 6) == 0L,
                "TTL 1 hit before 1s cannot extend TTL downstream");
        verify(clamped.get("low.example", 1, 1, query(2, "low.example", 1), t0 + 1_000L) == null,
                "TTL 1 expires at 1s, not extended");
        verify(clamped.put("four.example", 1, 1,
                response(1, "four.example", 1, 0x8180, 4L), t0), "TTL 4 stored");
        byte[] fourHit = clamped.get("four.example", 1, 1,
                query(2, "four.example", 1), t0 + 3_999L);
        verify(fourHit != null && read32(fourHit, DnsPackets.questionEnd(fourHit) + 6) == 0L,
                "TTL 4 final fractional hit carries zero");
        verify(clamped.get("four.example", 1, 1, query(2, "four.example", 1), t0 + 4_000L) == null,
                "TTL 4 expires at 4s, not extended to 5s");
        clamped.put("high.example", 1, 1, response(1, "high.example", 1, 0x8180, 100_000L), t0);
        byte[] capHit = clamped.get("high.example", 1, 1,
                query(2, "high.example", 1), t0 + 3_599_999L);
        verify(capHit != null && read32(capHit, DnsPackets.questionEnd(capHit) + 6) == 0L,
                "TTL cap final fractional hit carries zero");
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

        // Authority/additional sections are never cached (first version):
        // replaying them un-aged would serve stale records, and an OPT
        // record's TTL field is not a TTL at all.
        byte[] withOpt = response(1, "example.com", 1, 0x8180, 60L);
        put16(withOpt, 10, 1);
        verify(!rejecting.put("example.com", 1, 1, concat(withOpt, optRecord()), t0),
                "answer with additional OPT not cached");
        byte[] withAdditional = response(1, "example.com", 1, 0x8180, 60L);
        put16(withAdditional, 10, 1);
        verify(!rejecting.put("example.com", 1, 1,
                concat(withAdditional, resourceRecord(1, 60L)), t0),
                "answer with additional record not cached");
        byte[] withAuthority = response(1, "example.com", 1, 0x8180, 60L);
        put16(withAuthority, 8, 1);
        verify(!rejecting.put("example.com", 1, 1,
                concat(withAuthority, resourceRecord(2, 60L)), t0),
                "answer with authority record not cached");
        // Non-plain flags are never cached.
        verify(!rejecting.put("example.com", 1, 1,
                response(1, "example.com", 1, 0x81a0, 60L), t0),
                "AD=1 answer not cached");
        verify(!rejecting.put("example.com", 1, 1,
                response(1, "example.com", 1, 0x8980, 60L), t0),
                "opcode != 0 answer not cached");
        // Absurd header counts are rejected by packet size, without a
        // count-sized allocation first.
        byte[] hugeAnswers = response(1, "example.com", 1, 0x8180, 60L);
        put16(hugeAnswers, 6, 65_535);
        verify(!rejecting.put("example.com", 1, 1, hugeAnswers, t0),
                "ANCOUNT 65535 on a short packet rejected");
        byte[] hugeAdditional = response(1, "example.com", 1, 0x8180, 60L);
        put16(hugeAdditional, 10, 65_535);
        verify(!rejecting.put("example.com", 1, 1, hugeAdditional, t0),
                "ARCOUNT 65535 rejected");
        verify(rejecting.size() == 0, "still nothing rejected was stored");

        // QNAME identity is the wire labels, not the dotted rendering:
        // ["a.b","com"] and ["a","b.com"] both render "a.b.com" (same
        // total length) but must not share a cache entry.
        DnsResponseCache wire = new DnsResponseCache();
        byte[] dottedLabel = {3, 'a', '.', 'b', 3, 'c', 'o', 'm', 0};
        byte[] splitLabels = {1, 'a', 5, 'b', '.', 'c', 'o', 'm', 0};
        byte[] dottedUpper = {3, 'A', '.', 'B', 3, 'C', 'O', 'M', 0};
        byte[] wireAnswer = concat(header(1, 0x8180, 1, 1, 0, 0),
                wireQuestion(dottedLabel, 1), resourceRecord(1, 60L));
        verify(wire.put("a.b.com", 1, 1, wireAnswer, t0),
                "label containing a dot stored under its wire name");
        verify(wire.get("a.b.com", 1, 1,
                concat(header(2, 0x0100, 1, 0, 0, 0), wireQuestion(splitLabels, 1)),
                t0) == null,
                "different label split with same dotted name misses");
        byte[] wireHit = wire.get("a.b.com", 1, 1,
                concat(header(3, 0x0100, 1, 0, 0, 0), wireQuestion(dottedUpper, 1)),
                t0);
        verify(wireHit != null && wireHit[13] == 'A',
                "same wire labels, different case, hit with verbatim question");

        // Session generation: a late put/get from session A must not
        // touch session B's cache; clear() invalidates the token too.
        DnsResponseCache sessions = new DnsResponseCache();
        long sessionA = sessions.beginSession();
        verify(sessions.put("example.com", 1, 1, answer, t0, sessionA),
                "put in its own session stored");
        long sessionB = sessions.beginSession();
        verify(sessions.size() == 0, "new session starts with an empty cache");
        verify(!sessions.put("example.com", 1, 1, answer, t0, sessionA),
                "late put from previous session rejected");
        verify(sessions.get("example.com", 1, 1,
                query(2, "example.com", 1), t0, sessionA) == null,
                "get with previous session token rejected");
        verify(sessions.put("example.com", 1, 1, answer, t0, sessionB),
                "put in current session stored");
        sessions.clear();
        verify(sessions.size() == 0, "clear empties the cache");
        verify(!sessions.put("example.com", 1, 1, answer, t0, sessionB),
                "put after clear (shutdown) rejected");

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

    private static void testConservativeAddressCache() {
        long t0 = 1_000_000L;
        DnsResponseCache cache = new DnsResponseCache();
        byte[] good = response(1, "example.com", 1, 0x8180, 60L);
        int start = DnsPackets.questionEnd(good);
        int ttl = start + 6;
        verify(cache.put("example.com", 1, 1, good, t0), "direct A accepted");
        byte[] atOneMs = cache.get("example.com", 1, 1,
                query(2, "example.com", 1), t0 + 1L);
        verify(atOneMs != null && read32(atOneMs, ttl) == 59L,
                "floor remaining, not elapsed time");
        verify(cache.get("example.com", 1, 1, query(2, "example.com", 1), t0 - 1L) == null,
                "backwards supplied clock cannot extend TTL");

        byte[] r6 = new byte[28]; r6[0] = (byte) 0xc0; r6[1] = 12;
        put16(r6, 2, 28); put16(r6, 4, 1); put32(r6, 6, 90L);
        put16(r6, 10, 16); r6[12] = 0x20; r6[13] = 1; r6[14] = 0x0d;
        r6[15] = (byte) 0xb8; r6[27] = 1;
        byte[] ipv6 = concat(header(1, 0x8180, 1, 1, 0, 0),
                question("example.com", 28, 1), r6);
        verify(cache.put("example.com", 28, 1, ipv6, t0), "direct AAAA accepted");
        byte[] ipv6Hit = cache.get("EXAMPLE.COM", 28, 1,
                query(3, "EXAMPLE.COM", 28), t0 + 1500L);
        verify(ipv6Hit != null && ipv6Hit[13] == 'E'
                && read32(ipv6Hit, start + 6) == 88L
                && Arrays.equals(Arrays.copyOfRange(ipv6Hit, start + 12, ipv6Hit.length),
                        Arrays.copyOfRange(ipv6, start + 12, ipv6.length)),
                "AAAA hit preserves address, casing and floors TTL");

        // Fully uncompressed exact owner with different casing is safe.
        byte[] upperOwner = Arrays.copyOf(question("EXAMPLE.COM", 1, 1),
                question("EXAMPLE.COM", 1, 1).length - 4);
        byte[] uncompressed = concat(Arrays.copyOf(good, start),
                upperOwner, Arrays.copyOfRange(good, start + 2, good.length));
        verify(cache.put("example.com", 1, 1, uncompressed, t0),
                "explicit exact owner accepted case-insensitively");

        DnsResponseCache reject = new DnsResponseCache();
        byte[] highBit = good.clone(); put32(highBit, ttl, 0x8000_0000L);
        verify(!reject.put("example.com", 1, 1, highBit, t0),
                "RFC 2181 high-bit TTL not cached");
        byte[] opt = good.clone(); put16(opt, start + 2, 41); put32(opt, ttl, 0x8000L);
        verify(!reject.put("example.com", 1, 1, opt, t0), "OPT in answer not cached");
        byte[] wrongType = good.clone(); put16(wrongType, start + 2, 28);
        verify(!reject.put("example.com", 1, 1, wrongType, t0), "mismatched RR type rejected");
        byte[] wrongClass = good.clone(); put16(wrongClass, start + 4, 3);
        verify(!reject.put("example.com", 1, 1, wrongClass, t0), "non-IN RR rejected");
        byte[] badA = Arrays.copyOf(good, good.length - 1); put16(badA, start + 10, 3);
        verify(!reject.put("example.com", 1, 1, badA, t0), "A RDLENGTH 3 rejected");
        byte[] badAAAA = Arrays.copyOf(ipv6, ipv6.length - 1); put16(badAAAA, start + 10, 15);
        verify(!reject.put("example.com", 28, 1, badAAAA, t0), "AAAA RDLENGTH 15 rejected");
        byte[] forward = good.clone();
        forward[start] = (byte) (0xc0 | ((start + 12) >>> 8));
        forward[start + 1] = (byte) (start + 12); forward[start + 12] = 0;
        verify(!reject.put("example.com", 1, 1, forward, t0),
                "forward pointer into RDATA rejected");
        byte[] interior = good.clone(); interior[start + 1] = 13;
        verify(!reject.put("example.com", 1, 1, interior, t0),
                "pointer into question label contents rejected");
        byte[] header = good.clone(); header[start + 1] = 0;
        verify(!reject.put("example.com", 1, 1, header, t0), "pointer into DNS header rejected");
        byte[] wrongOwner = uncompressed.clone(); wrongOwner[start + 1] = 'X';
        verify(!reject.put("example.com", 1, 1, wrongOwner, t0), "other owner rejected");

        // Structurally valid alias example.com -> alias.example.com;
        // it must still pass upstream question matching, but bypass cache.
        byte[] cnameRdata = {5, 'a', 'l', 'i', 'a', 's', (byte) 0xc0, 12};
        byte[] cnameFixed = Arrays.copyOfRange(good, start, start + 12);
        put16(cnameFixed, 2, 5);
        put16(cnameFixed, 10, cnameRdata.length);
        byte[] cname = concat(Arrays.copyOf(good, start), cnameFixed, cnameRdata);
        verify(DnsPackets.isResponseToQuery(query(1, "example.com", 1), cname),
                "valid CNAME still passes upstream question matching");
        verify(!reject.put("example.com", 1, 1, cname, t0),
                "valid CNAME answer is forwarded uncached");
        byte[] cap = response(1, "high.example", 1, 0x8180, 100_000L);
        verify(cache.put("high.example", 1, 1, cap, t0), "long TTL stored with local cap");
        byte[] capAtStart = cache.get("high.example", 1, 1,
                query(2, "high.example", 1), t0);
        verify(capAtStart != null
                && read32(capAtStart, DnsPackets.questionEnd(capAtStart) + 6) == 3600L,
                "wire TTL also honors local cap");
        verify(reject.size() == 0, "no malformed/non-address response stored");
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

    /** One answer-style record: compressed name, type, class IN, TTL, A rdata. */
    private static byte[] resourceRecord(int type, long ttl) {
        byte[] record = new byte[16];
        record[0] = (byte) 0xc0;
        record[1] = 0x0c; // pointer to question name
        put16(record, 2, type);
        put16(record, 4, 1);  // class IN
        put32(record, 6, ttl);
        put16(record, 10, 4); // rdlength
        record[12] = 93;
        record[13] = (byte) 184;
        record[14] = (byte) 216;
        record[15] = 34;
        return record;
    }

    /** Question section from raw length-prefixed wire labels. */
    private static byte[] wireQuestion(byte[] wireName, int qtype) {
        byte[] tail = new byte[4];
        put16(tail, 0, qtype);
        put16(tail, 2, 1);
        return concat(wireName, tail);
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
