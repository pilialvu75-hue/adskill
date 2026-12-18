package dev.aivexus.geckoprobe;
public final class CompatAddressCheck {
 static void url(String in,String expected) {
   var got=EverydayAddress.resolve(in);
   if (got==null || got.search() || !expected.equals(got.url())) throw new AssertionError(in);
 }
 static void invalid(String in) {
   if (EverydayAddress.resolve(in)!=null) throw new AssertionError(in);
 }
 public static void main(String[] args) {
   url("www.mozilla.org","https://www.mozilla.org/");
   url("HTTPS://Mozilla.ORG:443?x=%2F#frag","https://mozilla.org/?x=%2F#frag");
   url("www.mozilla.org:443/part?x=a#b","https://www.mozilla.org/part?x=a#b");
   url("münchen.de/été#menu","https://xn--mnchen-3ya.de/%C3%A9t%C3%A9#menu");
   url("https://www.mozilla.org:8443/","https://www.mozilla.org:8443/");
   for(String in:new String[]{"http://example.org","https://user@site.org","localhost:443","https://way.onion","example.org:bad","https://example.org:65536","https://example.org/a%QQ","https://example.org\\evil.org"}) invalid(in);
   if(!EverydayAddress.resolve("ricerca con spazi").search())throw new AssertionError("search");
   System.out.println("Address unit matrix passed");
 }
}
