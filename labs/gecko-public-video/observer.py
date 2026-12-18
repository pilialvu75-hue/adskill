import pathlib,sys
base=pathlib.Path(sys.argv[1])/"labs/gecko-trusted-request/fixture/src/main"
java=base/"java/dev/aivexus/geckoprobe/EverydayBrowser.java"
s=java.read_text()
anchor='                var documentId = obj.optString("id");'
assert s.count(anchor)==1
s=s.replace(anchor,'''                if (obj.has("qaMedia")) {
                    var u = android.net.Uri.parse(sender.url);
                    var host = u.getHost();
                    String event = obj.optString("qaMedia");
                    if ("https".equals(u.getScheme()) && ("www.youtube.com".equals(host)
                            || "m.youtube.com".equals(host) || "consent.youtube.com".equals(host)
                            || "consent.google.com".equals(host) || "accounts.google.com".equals(host))
                            && java.util.Set.of("PUBLIC_VIDEO_READY", "PUBLIC_VIDEO_PLAYING",
                                    "PUBLIC_GATE_CONSENT", "PUBLIC_GATE_VERIFICATION",
                                    "PUBLIC_GATE_REDIRECT_OR_LOGIN", "PUBLIC_GATE_REGION_OR_UNAVAILABLE").contains(event))
                        android.util.Log.i("ADSKILL_YT", event);
                    return GeckoResult.fromValue(true);
                }
'''+anchor)
java.write_text(s)
js=base/"assets/public-tracker/prove.js"
with js.open("a") as f:
    f.write("""
(() => {
    const initial = new URL(location.href);
    if (!['www.youtube.com','m.youtube.com','consent.youtube.com','accounts.google.com',
          'consent.google.com'].includes(initial.hostname)) return;
    const sent = new Set();
    const report = async event => {
        if (sent.has(event)) return;
        try {
            if (await browser.runtime.sendNativeMessage('pixelproof', {url:location.href,qaMedia:event}))
                sent.add(event);
        } catch (_) {}
    };
    const visible = e => !!e && e.getBoundingClientRect().width>10 && e.getBoundingClientRect().height>10
        && getComputedStyle(e).visibility !== 'hidden';
    let start=null, ticks=0;
    const t=setInterval(() => {
        if (++ticks>110) { clearInterval(t); return; }
        const url=new URL(location.href);
        if (url.hostname.startsWith('consent.')) { report('PUBLIC_GATE_CONSENT'); return; }
        if (!['www.youtube.com','m.youtube.com'].includes(url.hostname) || url.pathname!=='/watch'
                || url.searchParams.get('v')!=='DIkqs9_FK28') { report('PUBLIC_GATE_REDIRECT_OR_LOGIN'); return; }
        if ([...document.querySelectorAll('iframe[src*="recaptcha"],[id*="captcha"]')].some(visible)) {
            report('PUBLIC_GATE_VERIFICATION'); return;
        }
        if ([...document.querySelectorAll('ytd-consent-bump-v2-lightbox,ytm-consent-bump-v2-lightbox')].some(visible)) {
            report('PUBLIC_GATE_CONSENT'); return;
        }
        const player=document.querySelector('#movie_player');
        if (visible(player?.querySelector('.ytp-error'))) { report('PUBLIC_GATE_REGION_OR_UNAVAILABLE'); return; }
        const video=player?.querySelector('video');
        if (!visible(video) || player.classList.contains('ad-showing')) { start=null; return; }
        report('PUBLIC_VIDEO_READY');
        if (video.paused || !video.videoWidth || !video.videoHeight) { start=null; return; }
        start ??= video.currentTime;
        if (video.currentTime >= start+1) report('PUBLIC_VIDEO_PLAYING');
    },350);
})();
""")
