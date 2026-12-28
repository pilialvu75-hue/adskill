package dev.aivexus.adskill;

import java.util.Arrays;
import org.junit.Test;

import static org.junit.Assert.*;

/** Small CI gate for the Android build; the exhaustive pure suite lives in android/tests. */
public class DnsAddressCacheGateTest {
    private static final long NOW = 123_000L;

    private static void put16(byte[] b, int offset, int v) {
        b[offset] = (byte) (v >>> 8); b[offset + 1] = (byte) v;
    }

    private static void put32(byte[] b, int offset, long v) {
        b[offset] = (byte) (v >>> 24); b[offset + 1] = (byte) (v >>> 16);
        b[offset + 2] = (byte) (v >>> 8); b[offset + 3] = (byte) v;
    }

    private static byte[] query(int type, char firstLabel) {
        byte[] b = new byte[19];
        put16(b, 0, 0x1234); put16(b, 2, 0x0100); put16(b, 4, 1);
        b[12] = 1; b[13] = (byte) firstLabel; b[14] = 0;
        put16(b, 15, type); put16(b, 17, 1);
        return b;
    }

    private static byte[] answer(int qtype, int rrtype, int addressLength, long ttl) {
        byte[] b = Arrays.copyOf(query(qtype, 'x'), 31 + addressLength);
        put16(b, 2, 0x8180); put16(b, 6, 1);
        b[19] = (byte) 0xc0; b[20] = 12;
        put16(b, 21, rrtype); put16(b, 23, 1);
        put32(b, 25, ttl); put16(b, 29, addressLength);
        b[31] = 1;
        return b;
    }

    @Test public void cacheHitFloorsRemainingTtlAndPreservesWireQuestion() {
        DnsResponseCache cache = new DnsResponseCache();
        assertTrue(cache.put("x", 1, 1, answer(1, 1, 4, 1), NOW));
        byte[] q = query(1, 'X');
        put16(q, 0, 0xcafe);
        byte[] hit = cache.get("X", 1, 1, q, NOW + 999);
        assertNotNull(hit);
        assertEquals(0xcafe, DnsPackets.u16(hit, 0));
        assertEquals('X', hit[13]);
        assertArrayEquals(new byte[4], Arrays.copyOfRange(hit, 25, 29));
        assertNull(cache.get("X", 1, 1, q, NOW + 1000));
    }

    @Test public void onlyDirectAddressRecordsAreCached() {
        DnsResponseCache cache = new DnsResponseCache();
        assertTrue(cache.put("x", 28, 1, answer(28, 28, 16, 60), NOW));
        assertNotNull(cache.get("x", 28, 1, query(28, 'x'), NOW));
        assertFalse(cache.put("x", 1, 1, answer(1, 1, 3, 60), NOW));
        assertFalse(cache.put("x", 28, 1, answer(28, 28, 15, 60), NOW));
        assertFalse(cache.put("x", 1, 1, answer(1, 41, 4, 0x8000), NOW));
        assertFalse(cache.put("x", 1, 1, answer(1, 1, 4, 0x80000000L), NOW));
        byte[] badOwner = answer(1, 1, 4, 60);
        badOwner[20] = 31; // forward pointer into RDATA
        assertFalse(cache.put("x", 1, 1, badOwner, NOW));
    }

    @Test public void staleWorkerCannotReadOrPopulateNewCacheGeneration() {
        DnsResponseCache cache = new DnsResponseCache();
        byte[] r = answer(1, 1, 4, 60);
        long old = cache.beginSession();
        assertTrue(cache.put("x", 1, 1, r, NOW, old));
        long current = cache.beginSession();
        assertFalse(cache.put("x", 1, 1, r, NOW, old));
        assertTrue(cache.put("x", 1, 1, r, NOW, current));
        assertNull(cache.get("x", 1, 1, query(1, 'x'), NOW, old));
        assertNotNull(cache.get("x", 1, 1, query(1, 'x'), NOW, current));
        cache.clear();
        assertFalse(cache.put("x", 1, 1, r, NOW, current));
    }

    @Test public void anomalousQueryFlagsCannotUseWarmedCache() {
        DnsResponseCache cache = new DnsResponseCache();
        byte[] plain = query(1, 'x');
        byte[] r = answer(1, 1, 4, 60);
        assertTrue(cache.put("x", 1, 1, r, NOW));
        int[] anomalousFlags = {0x0300, 0x0500, 0x0180, 0x0101, 0x010f};
        for (int flags : anomalousFlags) {
            byte[] odd = plain.clone();
            put16(odd, 2, flags); // TC, AA, RA, or nonzero RCODE
            assertFalse(DnsPackets.isCacheableQuery(odd, DnsPackets.questionEnd(odd)));
            assertNull(cache.get("x", 1, 1, odd, NOW));
            assertTrue(DnsPackets.isResponseToQuery(odd, r));
        }
        assertNotNull(cache.get("x", 1, 1, plain, NOW));
    }

    @Test public void upstreamIdentityAndServFailAreIndependentOfCacheEligibility() {
        byte[] q = query(1, 'x');
        byte[] r = answer(1, 1, 4, 60);
        assertTrue(DnsPackets.isResponseToQuery(q, r));
        r[2] ^= 0x08; // response opcode mismatch
        assertFalse(DnsPackets.isResponseToQuery(q, r));
        byte[] fail = DnsPackets.servFailResponse(q, DnsPackets.questionEnd(q));
        assertTrue(DnsPackets.isResponseToQuery(q, fail));
        assertEquals(2, fail[3] & 15);
        assertFalse(new DnsResponseCache().put("x", 1, 1, fail, NOW));
        byte[] qr = q.clone(); qr[2] |= (byte) 0x80;
        assertFalse(DnsPackets.isCacheableQuery(qr, DnsPackets.questionEnd(qr)));
        byte[] cname = query(5, 'x');
        assertFalse(DnsPackets.isCacheableQuery(cname, DnsPackets.questionEnd(cname)));
    }
}
