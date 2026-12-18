package dev.aivexus.geckoprobe;

import java.net.IDN;
import java.net.URI;
import java.net.URLEncoder;
import java.nio.charset.StandardCharsets;
import java.util.Locale;

final class EverydayAddress {
    record Destination(String url, boolean search) {}
    static Destination resolve(String input) {
        if (input == null || input.length() > 2048) return null;
        String text = input.strip();
        if (text.isEmpty() || text.chars().anyMatch(Character::isISOControl)) return null;
        if (text.regionMatches(true,0,"https://",0,8)) return typed(text.substring(8));
        int cut=delimiter(text);
        String authority=text.substring(0,cut);
        if (!text.contains(" ") && authority.matches("[\\p{L}\\p{N}.-]+(?:\\.[\\p{L}\\p{N}.-]+)+(?::[^:]*)?"))
            return typed(text);
        if (text.matches("(?i)^[a-z][a-z0-9+.-]*:.*") || text.startsWith("//")) return null;
        return new Destination("https://duckduckgo.com/?q=" + URLEncoder.encode(text, StandardCharsets.UTF_8), true);
    }
    private static int delimiter(String v) {
        for(int i=0;i<v.length();i++) if ("/?#".indexOf(v.charAt(i)) >= 0) return i;
        return v.length();
    }
    private static Destination typed(String rest) {
        if (rest.indexOf('\\') >= 0) return null;
        int cut=delimiter(rest);
        String authority=rest.substring(0,cut);
        String tail=rest.substring(cut);
        if (!authority.matches("[\\p{L}\\p{N}.-]+(?::[0-9]{1,5})?")) return null;
        try {
            int split=authority.indexOf(':');
            String host=IDN.toASCII(split<0?authority:authority.substring(0,split),IDN.USE_STD3_ASCII_RULES)
                    .toLowerCase(Locale.ROOT);
            int port=split<0?443:Integer.parseInt(authority.substring(split+1));
            if(port<1||port>65535)return null;
            String url=URI.create("https://"+host+(port==443?"":":"+port)+(tail.startsWith("/")?"":"/")+tail).toASCIIString();
            return allowed(url) ? new Destination(url,false) : null;
        } catch (IllegalArgumentException invalid) { return null; }
    }
    static String invalidHint(String input) {
        return input != null && input.strip().regionMatches(true,0,"http://",0,7)
                ? "Questo browser apre solo indirizzi HTTPS. Nessun passaggio automatico a HTTP."
                : "Indirizzo non valido. Usa un indirizzo HTTPS pubblico o digita una ricerca.";
    }
    static boolean allowed(String url) {
        var parsed = new HttpsNavigation().parse(url);
        if (parsed == null) return false;
        var host = URI.create(parsed.raw()).getHost().toLowerCase(Locale.ROOT);
        return host.contains(".") && !host.matches("[0-9.]+") && !host.endsWith(".onion")
                && !host.endsWith(".local") && !host.endsWith(".localhost") && !host.endsWith(".internal");
    }
}
