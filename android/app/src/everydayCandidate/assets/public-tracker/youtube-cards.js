"use strict";
// Exact .24 cosmetic-only Browse/Search selectors. Never targets the video player.
(() => {
  const sponsoredCardStyleId = 'ads-kill-youtube-sponsored-cards';
  const youtubeHosts = new Set(['youtube.com', 'www.youtube.com', 'm.youtube.com']);
  const sponsoredCardCss =
    'ytd-browse ytd-promoted-sparkles-web-renderer,' +
    'ytd-search ytd-promoted-sparkles-web-renderer,' +
    'ytm-browse ytm-promoted-sparkles-web-renderer,' +
    'ytm-search ytm-promoted-sparkles-web-renderer { display: none !important; }';

  function installYoutubeSponsoredCards(win) {
    if (win.location.protocol !== 'https:' ||
        !youtubeHosts.has(win.location.hostname) ||
        (win.location.port && win.location.port !== '443') || win.top !== win) return;
    const doc = win.document;
    if (!doc.head || doc.getElementById(sponsoredCardStyleId)) return;
    const style = doc.createElement('style');
    style.id = sponsoredCardStyleId;
    style.textContent = sponsoredCardCss;
    doc.head.appendChild(style);
  }

  installYoutubeSponsoredCards(window);
})();
