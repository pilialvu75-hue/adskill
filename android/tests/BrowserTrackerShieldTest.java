package dev.aivexus.adskill;

import java.net.URI;

public final class BrowserTrackerShieldTest {
    private static void is(boolean expect, BrowserTrackerShield shield, String url, boolean document) {
        if (shield.intercept(URI.create(url), document) != expect)
            throw new AssertionError("Unexpected shield decision: " + url);
    }
    public static void main(String[] args) {
        var site = new BrowserTrackerShield("reader.example:443", true);
        is(true, site, "https://www.google-analytics.com/g/collect?id=test", false);
        is(true, site, "https://region1.google-analytics.com/mp/collect", false);
        is(true, site, "https://bat.bing.com/action/0?ti=test", false);
        is(true, site, "https://bat.bing.com/p/action/1234", false);
        is(false, site, "https://analytics.google.com/", false);
        is(false, site, "https://www.google-analytics.com/not-a-collector", false);
        is(false, site, "https://www.google-analytics.com/g/collection", false);
        is(false, site, "https://www.google-analytics.com.attacker.example/g/collect", false);
        is(false, site, "https://cdn.reader.example/g/collect", false);
        is(false, site, "https://www.youtube.com/g/collect", false);
        is(false, site, "https://www.google-analytics.com/g/collect", true);
        is(false, site, "http://www.google-analytics.com/g/collect", false);
        is(false, site, "https://u@www.google-analytics.com/g/collect", false);
        is(false, new BrowserTrackerShield("www.google-analytics.com:443", true),
            "https://www.google-analytics.com/g/collect", false);
        is(false, new BrowserTrackerShield("reader.example:443", false),
            "https://www.google-analytics.com/g/collect", false);
        if (site.count() != 4) throw new AssertionError("Count must only include blocked resources.");
        System.out.println("PASS: analytics endpoints, first-party HTTPS, no lookalikes, off and local counts");
    }
}
