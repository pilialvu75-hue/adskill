package dev.aivexus.adskill;

/** Tests the new explicit-origin seam, not a document authorization. */
public final class FavoriteSiteFallbackTest {
    private static void accepted(String input, String expected) {
        String actual = SavedHomeShortcut.siteForExplicitSave(input);
        if (!expected.equals(actual)) throw new AssertionError("Wrong origin for synthetic input: " + input);
    }
    private static void denied(String input) {
        if (SavedHomeShortcut.siteForExplicitSave(input) != null)
            throw new AssertionError("Unsafe synthetic input accepted: " + input);
    }
    public static void main(String[] args) {
        String gemini = "https://gemini.google.com/";
        accepted(gemini + "app", gemini);
        accepted(gemini + "app/synthetic-conversation?hl=it", gemini);
        accepted(gemini + "app#section", gemini);
        accepted("https://GEMINI.google.com:443/app?qa=synthetic", gemini);
        if (SavedHomeShortcut.page(gemini + "app?qa=synthetic") != null)
            throw new AssertionError("Ordinary page star query policy changed");
        for (String input : new String[] {
                null, "", "http://gemini.google.com/app", "https://user:pass@gemini.google.com/app",
                "https://gemini.google.com:8443/app", "https://127.0.0.1/app", "https://x.internal/app",
                "https://abc.onion/app", "https://localhost/app", "https://example.com/app", "https://home.arpa/app",
                "https://accounts.google.com/app", gemini + "login", gemini + "oauth/callback",
                gemini + "account/?qa=synthetic", gemini + "app%2Fcallback",
                gemini + "app?access_token=synthetic", gemini + "app?authCode=synthetic",
                gemini + "app?%63ode=synthetic", gemini + "app?code=synthetic",
                gemini + "app?code_verifier=synthetic", gemini + "app?qa=one;token=synthetic",
                gemini + "app#access_token=synthetic", gemini + "app#login",
                "https://gemini.google.com./app", gemini + "app?qa=1&&hl=it"
        }) denied(input);
        String other = "https://www.iana.org/";
        if (!gemini.equals(SavedHomeShortcut.settledSite(gemini, gemini + "app",
                gemini + "app/synthetic-conversation?hl=it")))
            throw new AssertionError("Settled query/SPA route must offer only the site origin");
        for (String[] row : new String[][] {
                {null, gemini, gemini}, {gemini, null, gemini}, {gemini, gemini, null},
                {gemini, other, gemini}, {gemini, gemini, other},
                {gemini, gemini + "auth/callback", gemini},
                {gemini, gemini, gemini + "app?token=synthetic"},
                {gemini + "app", gemini, gemini}
        }) if (SavedHomeShortcut.settledSite(row[0], row[1], row[2]) != null)
            throw new AssertionError("Unsettled/unsafe site shortcut qualified");
        System.out.println("PASS: explicit clean site origin and ordinary page-query policy; unsafe inputs refused.");
    }
}
