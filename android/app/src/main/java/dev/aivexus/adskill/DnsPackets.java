package dev.aivexus.adskill;

import java.nio.charset.StandardCharsets;
import java.util.Arrays;
import java.util.Locale;

/** IPv4 UDP/53 only. No redirects, TLS interception, or packet inspection beyond DNS. */
public final class DnsPackets {
    public final byte[] ipPacket;
    public final byte[] query;
    public final String domain;
    public final int endOfQuestion;
    public final int qtype;
    public final int qclass;
    private final int ihl;

    private DnsPackets(byte[] ipPacket, byte[] query, String domain, int endOfQuestion,
                       int qtype, int qclass, int ihl) {
        this.ipPacket = ipPacket;
        this.query = query;
        this.domain = domain;
        this.endOfQuestion = endOfQuestion;
        this.qtype = qtype;
        this.qclass = qclass;
        this.ihl = ihl;
    }

    public static DnsPackets decode(byte[] data, int available) {
        if (available < 28 || (data[0] & 0xf0) != 0x40) return null;
        int ihl = (data[0] & 15) * 4;
        if (ihl < 20 || available < ihl + 8 || (data[9] & 0xff) != 17) return null;
        // Ignore fragmented IPv4: this prototype does not reassemble fragments.
        if ((u16(data, 6) & 0x3fff) != 0) return null;
        int ipLength = u16(data, 2);
        if (ipLength > available || ipLength < ihl + 8) return null;
        if (u16(data, ihl + 2) != 53) return null;
        int udpLength = u16(data, ihl + 4);
        if (udpLength < 20 || udpLength > ipLength - ihl) return null;
        byte[] dns = Arrays.copyOfRange(data, ihl + 8, ihl + udpLength);
        if (dns.length < 17 || (dns[2] & 0x80) != 0 || u16(dns, 4) != 1) return null;
        int offset = 12;
        StringBuilder host = new StringBuilder();
        int totalLen = 0;
        while (true) {
            if (offset >= dns.length) return null;
            int count = dns[offset++] & 0xff;
            if (count == 0) break;
            if ((count & 0xc0) != 0 || count > 63 || offset + count > dns.length) return null;
            totalLen += count + 1;
            if (totalLen > 253) return null;
            if (host.length() > 0) host.append('.');
            for (int j = 0; j < count; j++) {
                int b = dns[offset + j] & 0xff;
                if (b < 33 || b > 126) return null;
            }
            host.append(new String(dns, offset, count, StandardCharsets.US_ASCII));
            offset += count;
        }
        if (offset + 4 > dns.length || host.length() == 0) return null;
        return new DnsPackets(Arrays.copyOf(data, ipLength), dns,
                host.toString().toLowerCase(Locale.ROOT), offset + 4,
                u16(dns, offset), u16(dns, offset + 2), ihl);
    }

    public byte[] blockedResponse() {
        byte[] answer = Arrays.copyOf(query, endOfQuestion);
        answer[2] = (byte) 0x81;
        answer[3] = (byte) 0x83; // NXDOMAIN, recursion available
        // No answer, authority, or additional records; remove query's optional EDNS OPT.
        Arrays.fill(answer, 6, 12, (byte) 0);
        return answer;
    }

    /** SERVFAIL for this query (both upstreams failed): never leave the resolver hanging. */
    public byte[] servFailResponse() {
        return servFailResponse(query, endOfQuestion);
    }

    /**
     * Pure SERVFAIL builder: QR=1, opcode and RD copied from the query, RA=1,
     * CD copied, rcode=2, question section copied verbatim, all record
     * counts zeroed (which also drops any EDNS OPT from the query).
     * Returns null for a malformed query/endOfQuestion pair.
     */
    public static byte[] servFailResponse(byte[] query, int endOfQuestion) {
        if (query == null || endOfQuestion < 17 || endOfQuestion > query.length
                || questionEnd(query) != endOfQuestion) return null;
        byte[] answer = Arrays.copyOf(query, endOfQuestion);
        answer[2] = (byte) (0x80 | (query[2] & 0x79)); // QR + opcode + RD
        answer[3] = (byte) (0x82 | (query[3] & 0x10)); // RA + CD + rcode SERVFAIL (2)
        Arrays.fill(answer, 6, 12, (byte) 0);
        return answer;
    }

    /**
     * Offset just past the single question section (name + qtype + qclass),
     * or -1 if the message has no well-formed single question. Compression
     * pointers are rejected in the question: a genuine upstream echoes the
     * question uncompressed, so a pointer there is malformed/spoofed.
     */
    public static int questionEnd(byte[] msg) {
        if (msg == null || msg.length < 12 || u16(msg, 4) != 1) return -1;
        int offset = 12;
        while (true) {
            if (offset >= msg.length) return -1;
            int count = msg[offset++] & 0xff;
            if (count == 0) break;
            if ((count & 0xc0) != 0 || count > 63 || offset + count > msg.length) return -1;
            offset += count;
        }
        if (offset + 4 > msg.length) return -1;
        return offset + 4;
    }

    /** Lowercase dotted question name ("" for the root), or null if malformed. */
    public static String questionNameLowercase(byte[] msg) {
        int end = questionEnd(msg);
        if (end < 0) return null;
        StringBuilder name = new StringBuilder();
        int offset = 12;
        while (true) {
            int count = msg[offset++] & 0xff;
            if (count == 0) break;
            if (name.length() > 0) name.append('.');
            name.append(new String(msg, offset, count, StandardCharsets.US_ASCII));
            offset += count;
        }
        return name.toString().toLowerCase(Locale.ROOT);
    }

    /**
     * Anti-spoofing check for an upstream reply: same ID, QR=1, exactly one
     * question, and the question section identical to the query's (name
     * compared ASCII case-insensitively, qtype/qclass byte-identical).
     * Combined with a connected DatagramSocket (kernel-side sender filter)
     * this rejects injected or stale datagrams; the caller keeps receiving
     * until its deadline instead of accepting the first packet seen.
     */
    public static boolean isResponseToQuery(byte[] query, byte[] response) {
        if (query == null || response == null || query.length < 12 || response.length < 12)
            return false;
        if (query[0] != response[0] || query[1] != response[1]) return false;
        if ((response[2] & 0x80) == 0) return false; // QR must be 1
        if ((query[2] & 0x78) != (response[2] & 0x78)) return false; // opcode must match
        if (u16(response, 4) != 1) return false;     // QDCOUNT must be 1
        int queryEnd = questionEnd(query);
        int responseEnd = questionEnd(response);
        if (queryEnd < 0 || queryEnd != responseEnd) return false;
        // Name part: label-length bytes are <= 63, so folding A-Z only
        // affects label letters. qtype/qclass (last 4 bytes) are exact.
        for (int i = 12; i < queryEnd - 4; i++) {
            if (foldCase(query[i]) != foldCase(response[i])) return false;
        }
        for (int i = queryEnd - 4; i < queryEnd; i++) {
            if (query[i] != response[i]) return false;
        }
        return true;
    }

    private static int foldCase(byte b) {
        int v = b & 0xff;
        return (v >= 'A' && v <= 'Z') ? v + ('a' - 'A') : v;
    }

    /**
     * Whether this query may use the response cache. Deliberately strict:
     * exactly RD must be set in the flags (0x0100): QR/opcode/AA/TC,
     * RA/Z/AD/CD/RCODE and other flags must all be clear. The question
     * must be A/AAAA IN, and there must
     * be no additional records --
     * that excludes EDNS/OPT, hence also the DO bit and EDNS buffer size,
     * which can change the response. Such queries simply bypass the cache
     * in both directions. Trailing bytes past the question also bypass it.
     */
    public static boolean isCacheableQuery(byte[] query, int endOfQuestion) {
        if (query == null || query.length < 12 || endOfQuestion < 17
                || endOfQuestion > query.length) return false;
        if (questionEnd(query) != endOfQuestion) return false;
        if ((query[2] & 0xff) != 0x01 || (query[3] & 0xff) != 0)
            return false; // exact plain recursive query; all other flags bypass
        int qtype = u16(query, endOfQuestion - 4);
        if ((qtype != 1 && qtype != 28) || u16(query, endOfQuestion - 2) != 1)
            return false; // direct address queries (IN) only
        if (u16(query, 6) != 0 || u16(query, 8) != 0 || u16(query, 10) != 0)
            return false; // AN/NS/AR present (AR includes EDNS OPT/DO): bypass
        return query.length == endOfQuestion;
    }

    public byte[] packetForResponse(byte[] dnsResponse) {
        if (dnsResponse == null || dnsResponse.length > 4000) return null;
        int n = 20 + 8 + dnsResponse.length;
        byte[] reply = new byte[n];
        reply[0] = 0x45;
        reply[1] = 0;
        put16(reply, 2, n);
        // No IPv4 fragmentation flags, TTL 64, UDP.
        reply[8] = 64;
        reply[9] = 17;
        System.arraycopy(ipPacket, 16, reply, 12, 4); // reply source = request destination
        System.arraycopy(ipPacket, 12, reply, 16, 4); // reply destination = request source
        put16(reply, 10, checksum(reply, 0, 20));
        int udp = 20;
        put16(reply, udp, 53);
        put16(reply, udp + 2, u16(ipPacket, ihl)); // request source UDP port
        put16(reply, udp + 4, 8 + dnsResponse.length);
        // UDP checksum 0 is permitted for IPv4 (not IPv6).
        System.arraycopy(dnsResponse, 0, reply, 28, dnsResponse.length);
        return reply;
    }

    public static int u16(byte[] b, int at) {
        return ((b[at] & 0xff) << 8) | (b[at + 1] & 0xff);
    }

    private static void put16(byte[] b, int at, int v) {
        b[at] = (byte) (v >>> 8);
        b[at + 1] = (byte) v;
    }

    private static int checksum(byte[] bytes, int from, int len) {
        long sum = 0;
        for (int i = from; i < from + len; i += 2) {
            sum += ((bytes[i] & 255) << 8) | (bytes[i + 1] & 255);
        }
        while ((sum >>> 16) != 0) sum = (sum & 0xffff) + (sum >>> 16);
        return (int) (~sum) & 0xffff;
    }
}
