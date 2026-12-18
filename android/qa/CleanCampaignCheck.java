package dev.aivexus.geckoprobe;
public final class CleanCampaignCheck {
    public static void main(String[] args) {
        String result=CleanCampaignOpen.target("https://www.mozilla.org/article?utm_medium=email&utm_source=sample");
        if (!"https://www.mozilla.org/article".equals(result)) throw new AssertionError("clean positive");
        for(String s:new String[]{
          "https://www.mozilla.org/article?utm_source=x&token=secret",
          "https://www.mozilla.org/article?utm_source=x&sort=normal",
          "https://www.mozilla.org/article?%75tm_source=x",
          "https://www.mozilla.org/article?utm_source=x%26token=y#keep",
          "https://aivexus.pages.dev/?utm_source=x",
          "https://aivexus-pages.cloudflareaccess.com/?utm_source=x",
          "https://www.mozilla.org/login?utm_source=x",
          "https://user:pass@www.mozilla.org/?utm_source=x",
          "https://www.mozilla.org/article", "http://www.mozilla.org/?utm_source=x",
          "https://www.mozilla.org/article?utm_source=x;id=secret"}) {
          if(CleanCampaignOpen.target(s)!=null) throw new AssertionError("unsafe input accepted");
        }
        System.out.println("PASS: explicit clean candidate and conservative ordinary-link guards");
    }
}
