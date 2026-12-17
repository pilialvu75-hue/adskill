package dev.aivexus.adskill;

import static org.junit.Assert.*;
import java.net.URI;
import org.junit.Test;

public final class AccessSignInTest {
    private static final String APP = "aivexus.pages.dev:443";
    private static final URI PAGE = URI.create("https://aivexus.pages.dev/project%2Fone?private=1#note");
    private static final String LOGIN = "https://aivexus-pages.cloudflareaccess.com/cdn-cgi/access/login/aivexus.pages.dev";

    @Test public void acceptsOnlyAivexusAndItsExactAccessLogin() {
        assertTrue(AccessSignIn.matches(PAGE, URI.create(LOGIN + "?token=not-forwarded"), APP));
        assertEquals("https://aivexus.pages.dev/project%2Fone", AccessSignIn.browserUrl(PAGE));
        assertFalse(AccessSignIn.matches(PAGE, URI.create(LOGIN), "other.example:443"));
        assertFalse(AccessSignIn.matches(URI.create("https://else.example"), URI.create(LOGIN), APP));
        assertFalse(AccessSignIn.matches(PAGE, URI.create(LOGIN + "/fake"), APP));
        assertFalse(AccessSignIn.matches(PAGE, URI.create(LOGIN.replace(".com/", ".com.example/")), APP));
        assertFalse(AccessSignIn.matches(PAGE, URI.create(LOGIN.replace("https:", "http:")), APP));
        assertFalse(AccessSignIn.matches(PAGE, URI.create(LOGIN.replace(".com/", ".com:8443/")), APP));
        assertFalse(AccessSignIn.matches(PAGE, URI.create(LOGIN.replace("https://", "https://u@")), APP));
        assertFalse(AccessSignIn.matches(URI.create("http://aivexus.pages.dev/"), URI.create(LOGIN), APP));
    }
}
