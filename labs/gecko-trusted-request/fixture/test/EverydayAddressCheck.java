package dev.aivexus.geckoprobe;
final class EverydayAddressCheck {
    public static void main(String[] args) {
        check("mozilla.org", "https://mozilla.org");
        check("HTTPS://mozilla.org/path", "https://mozilla.org/path");
        check("notizie del giorno", "https://duckduckgo.com/?q=notizie+del+giorno");
        for (String denied : new String[]{"javascript:alert(1)", "http://mozilla.org", "https://localhost",
            "https://127.0.0.1", "https://x.onion", "https://named:secret@mozilla.org"})
            if (EverydayAddress.resolve(denied) != null) throw new AssertionError(denied);
    }
    private static void check(String input, String expected) {
        if (!expected.equals(EverydayAddress.resolve(input).url())) throw new AssertionError(input);
    }
}
