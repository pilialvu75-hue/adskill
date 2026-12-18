package dev.aivexus.geckoprobe;
final class CleanPublicCopyCheck {
    public static void main(String[] args) {
        eq("https://www.mozilla.org/qa", CleanPublicCopy.sanitize("https://www.mozilla.org/qa?utm_source=1#private"));
        eq("https://www.mozilla.org/", CleanPublicCopy.sanitize("https://www.mozilla.org/?xyz=1"));
        for (String s : new String[]{"https://user:secret@www.mozilla.org/qa",
                "https://www.mozilla.org/oauth2/callback?code=fixture",
                "http://www.mozilla.org/qa","https://www.mozilla.org/%61uth?token=1",
                "https://localhost/qa","https://192.168.0.1/","javascript:alert(1)"})
            eq(null,CleanPublicCopy.sanitize(s));
    }
    static void eq(Object a,Object b) { if (!java.util.Objects.equals(a,b)) throw new AssertionError(); }
}
