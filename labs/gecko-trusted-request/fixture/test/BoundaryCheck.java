package dev.aivexus.geckoprobe;
public final class BoundaryCheck {
    private static final String TOP = "https://news.example/front";
    private static final String AD = "https://collector.test/pixel.js";
    private static RequestBoundary.Request request(String target, String source, int tab, int frame, boolean priv, boolean redir) {
        return new RequestBoundary.Request(target, TOP, source, RequestBoundary.Kind.SCRIPT, "GET", tab, frame, -1, priv, redir);
    }
    private static void must(boolean v) { if (!v) throw new AssertionError(); }
    public static void main(String[] args) {
        var gate = new RequestBoundary(false);
        var req = request(AD, TOP, 1, 0, false, false);
        gate.authorize(new RequestBoundary.Approved(TOP, 1, false, true));
        must(gate.forMatcher(req) == null);
        gate.ready(true);
        gate.authorize(new RequestBoundary.Approved(TOP, 1, false, true));
        must(gate.forMatcher(req) != null);
        must(gate.forMatcher(request(AD, TOP, 2, 0, false, false)) == null);
        must(gate.forMatcher(request(AD, TOP, 1, 1, false, false)) == null);
        must(gate.forMatcher(request(AD, TOP, 1, 0, true, false)) == null);
        must(gate.forMatcher(request(AD, TOP, 1, 0, false, true)) == null);
        must(gate.forMatcher(request(AD, "https://news.example/other", 1, 0, false, false)) == null);
        must(gate.forMatcher(request(AD + "?token=1", TOP, 1, 0, false, false)) == null);
        must(gate.forMatcher(request("https://news.example/file.js", TOP, 1, 0, false, false)) == null);
        must(gate.forMatcher(request("https://localhost:18444/file.js", TOP, 1, 0, false, false)) == null);
        var accepted = gate.forMatcher(req);
        must(gate.current(accepted));
        gate.invalidate();
        must(!gate.current(accepted));
        must(gate.forMatcher(req) == null);
        System.out.println("PASS typed provenance guard, scoped authorization, privacy, redirect and readiness");
    }
}
