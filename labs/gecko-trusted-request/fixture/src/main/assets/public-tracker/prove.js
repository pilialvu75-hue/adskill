"use strict";
(() => {
    if (globalThis.__adsKillPixelProofInstalled) return;
    globalThis.__adsKillPixelProofInstalled = true;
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
