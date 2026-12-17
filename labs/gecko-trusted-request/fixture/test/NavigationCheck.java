package dev.aivexus.geckoprobe;
import static dev.aivexus.geckoprobe.HttpsNavigation.Decision.*;

public final class NavigationCheck {
    static final String A = "https://localhost:18443/page";
    static final String B = "https://127.0.0.1:18444/cross";
    static void require(Object actual, Object expected) {
        if (!java.util.Objects.equals(actual, expected)) throw new AssertionError(actual + " != " + expected);
    }
    public static void main(String[] args) {
        var p = new HttpsNavigation(true);
        require(p.parse("http://localhost:18443/page"), null);
        require(p.parse("https://localhost:18443@evil.test/page"), null);
        require(p.parse("https://localhost:18443\\@evil.test/page"), null);
        require(p.parse("https://localhost:1/page"), null);
        require(p.parse("https://example.com/"), null);
        require(p.decide(A,"",null,true,false,false,false), DENY);
        p.direct(A);
        require(p.decide(A,"",null,true,false,false,false), ALLOW);
        p.committed(A);
        require(p.decide(B,A,A,false,false,false,false), DENY);
        require(p.decide(B,A,A,false,true,true,false), DENY);
        require(p.decide(B,A,A,false,false,true,true), DENY);
        require(p.decide(B,A,A,false,false,true,false), PROMPT);
        require(p.decide(B+"?code=fixture",A,A,false,false,true,false), DENY);
        p.direct(B);
        require(p.decide(B,A,A,true,false,false,false), ALLOW);
        p.committed(B);
        require(p.historyGesture(A), true);
        require(p.decide(A,B,null,false,false,false,false), ALLOW);
        require(p.decide(A,B,null,false,false,false,false), DENY);
        var otherTab = new HttpsNavigation(true);
        require(otherTab.historyGesture(A), false);
        require(otherTab.decide(A,B,null,true,false,true,false), DENY);
        System.out.println("HTTPS navigation policy passed (synthetic parser/intent/state checks)");
    }
}
