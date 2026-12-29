package dev.aivexus.adskill;

public final class FavoriteAutomaticPointTest {
    private static void check(boolean value, String label) {
        if (!value) throw new AssertionError(label);
    }
    public static void main(String[] args) {
        String h="https://reader.example.org";
        for (String path : new String[]{"/","/catalogo/collezione-estate","/docs/Guide_Install/",
                "/news/2026/12/29/public-story/","/wiki/Example_Title","/books/chapter-123"})
            check(FavoriteAutomaticPoint.sameOrigin(h+"/",h+path), "ordinary readable path: "+path);
        for (String path : new String[]{"/app/1234567890","/account/overview","/checkout/order","/chat/thread",
                "/conversation/thread","/profile/overview","/private-reading-page","/api/data","/login",
                "/news/2026/12/29","/article/1234","/article/abcdef1234567890","/article/%61bc",
                "/article/550e8400-e29b-41d4-a716-446655440000","/article/longwordabcdefghijk",
                "/article?token=test","/article#section","/docs//guide","/docs/../guide"})
            check(!FavoriteAutomaticPoint.sameOrigin(h+"/",h+path), "denied opaque/sensitive path");
        for (String bad : new String[]{"https://www.reader.example.org/article","https://reader.example.org:443/article",
                "https://reader.example.org:444/article","http://reader.example.org/article",
                "https://user@reader.example.org/article","https://reader.example.org/article/"+"a".repeat(351),
                "https://reader.onion/article","https://gemini.google.com/app","https://chatgpt.com/articles",
                "https://docs.google.com/guide","https://mail.example.org/articles"})
            check(!FavoriteAutomaticPoint.sameOrigin(h+"/",bad), "denied origin/URL");
        check(FavoriteAutomaticPoint.origin("https://chatgpt.com/")==null,"AI origin denied");
        check(FavoriteAutomaticPoint.origin("https://reader.example.org:443/")==null,"noncanonical origin denied");
        check(FavoriteAutomaticPoint.origin("https://reader.example.org//")==null,"malformed path denied");
        System.out.println("PASS: fixed readable route grammar, exact origin, sensitive/AI/opaque/query/fragment deny; no network or document access");
    }
}
