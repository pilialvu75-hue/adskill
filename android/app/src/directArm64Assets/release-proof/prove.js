"use strict";
(() => {
    let attempt = 0;
    async function prove() {
        if (++attempt > 8) return;
        // Commit and Android's location callback can arrive on different queues.
        // Repeat only within this browser-owned top document; the background
        // checks current frame/documentId again on every attempt.
        let accepted = false;
        try {
            const proof = await browser.runtime.sendMessage("current-pixel-document");
            if (proof) accepted = await browser.runtime.sendNativeMessage("pixelproof", proof);
        } catch (_) {}
        if (accepted !== true) setTimeout(prove, 180);
    }
    prove();
    window.addEventListener("pageshow", e => {
        if (e.persisted) { attempt = 0; prove(); }
    });
})();

(() => {
    let sheet;
    browser.runtime.onMessage.addListener((m,sender) => {
        if (sender.id !== browser.runtime.id || window !== window.top
                || m?.kind !== "adskill-document-zoom" || m.url !== location.href
                || ![80,90,100,110,125,150,175].includes(m.level)) return undefined;
        try {
            if (m.level === 100) {
                if (sheet) document.adoptedStyleSheets = document.adoptedStyleSheets.filter(s => s !== sheet);
                sheet = undefined;
                return Promise.resolve(true);
            }
            if (!sheet) {
                sheet = new CSSStyleSheet();
                document.adoptedStyleSheets = [...document.adoptedStyleSheets,sheet];
            }
            sheet.replaceSync(":root { zoom:" + m.level/100 + " !important; }");
            return Promise.resolve(Number(getComputedStyle(document.documentElement).zoom) === m.level/100);
        } catch (_) { return Promise.resolve(false); }
    });
})();
