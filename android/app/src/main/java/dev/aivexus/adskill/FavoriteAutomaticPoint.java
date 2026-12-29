package dev.aivexus.adskill;

import java.net.URI;
import java.util.Locale;
import java.util.Set;
import java.util.regex.Pattern;

/** Conservative address eligibility only; not a claim that the page is public or that a request is GET. */
public final class FavoriteAutomaticPoint {
    private static final Set<String> SENSITIVE = Set.of(
            "access","account","accounts","admin","api","auth","authenticate","authentication","authorize",
            "billing","callback","cart","chat","chats","checkout","code","confirm","conversation","conversations",
            "credential","credentials","dashboard","email","id","inbox","invite","key","login","logout","mail",
            "member","members","message","messages","my","oauth","order","orders","payment","payments",
            "password","passwd","personal","private","profile","recover","recovery","reset","secret","session",
            "sessions","settings","share","shared","signin","signout","sso","token","user","users","verification","verify");
    private static final Set<String> DENIED_DOMAINS = Set.of(
            "aivexus.pages.dev","cloudflareaccess.com","chatgpt.com","openai.com","claude.ai",
            "gemini.google.com","copilot.microsoft.com","grok.com","perplexity.ai","deepseek.com",
            "mistral.ai","character.ai","poe.com","docs.google.com","drive.google.com","mail.google.com",
            "calendar.google.com","outlook.live.com","slack.com","discord.com","notion.so");
    // Existing reader grammar (including dotted parts) is a closed exception to the descriptive slug shape.
    private static final Pattern EXACT_READER = Pattern.compile(
            "/manga/[a-z][a-z0-9]{0,30}(?:-[a-z0-9]{1,30}){1,8}(?:/chapter-[1-9][0-9]{0,4}(?:[-.]([1-9][0-9]{0,2}))?)?/?");
    private static final Pattern WORD = Pattern.compile("[A-Za-z]{2,18}[0-9]{0,4}");
    private static final Pattern NUMBER = Pattern.compile("[0-9]{1,4}");

    private FavoriteAutomaticPoint() {}

    private static boolean sensitiveWords(String text) {
        for (String token : text.toLowerCase(Locale.ROOT).split("[-_.]"))
            if (SENSITIVE.contains(token)) return true;
        return false;
    }

    /** Exact canonical address, fixed conservative shape, with no opaque or credential fields.
     * User opt-in and separate native foreground/method/commit proof are still mandatory. */
    public static String origin(String value) {
        if (value == null || value.length() > 350 || !value.equals(SavedHomeShortcut.page(value))) return null;
        final URI uri;
        try { uri = URI.create(value); } catch (IllegalArgumentException ex) { return null; }
        String host = uri.getHost(), path = uri.getRawPath();
        if (host == null || !host.matches("[a-z][a-z0-9.-]*\\.[a-z]{2,}")
                || uri.getPort() != -1 || uri.getRawUserInfo() != null
                || uri.getRawQuery() != null || uri.getRawFragment() != null
                || path == null || !path.startsWith("/") || sensitiveWords(host)) return null;
        for (String domain : DENIED_DOMAINS)
            if (host.equals(domain) || host.endsWith("." + domain)) return null;
        if (path.equals("/")) return "https://" + host + "/";
        if (EXACT_READER.matcher(path).matches()) {
            for(String part:path.split("/"))if(sensitiveWords(part))return null;
            return "https://" + host + "/";
        }
        String body = path.substring(1);
        if (body.endsWith("/")) body = body.substring(0, body.length()-1);
        String[] parts = body.split("/", -1);
        if (parts.length > 8) return null;
        for (int i=0; i<parts.length; i++) {
            String part=parts[i];
            if (part.length() > 64 || sensitiveWords(part)) return null;
            // Accept a complete dates-as-path tuple used by publications, not loose numeric IDs.
            if (part.matches("(?:19|20)[0-9]{2}") && i+3 < parts.length
                    && parts[i+1].matches("0[1-9]|1[0-2]") && parts[i+2].matches("0[1-9]|[12][0-9]|3[01]")) {
                i += 2; continue;
            }
            String[] words=part.split("[-_]", -1);
            if (words.length > 8 || !WORD.matcher(words[0]).matches()) return null;
            for (int j=1; j<words.length; j++)
                if (!WORD.matcher(words[j]).matches() && !NUMBER.matcher(words[j]).matches()) return null;
        }
        return "https://" + host + "/";
    }

    public static boolean sameOrigin(String original, String candidate) {
        String scope=origin(original);
        return scope != null && scope.equals(origin(candidate));
    }
}
