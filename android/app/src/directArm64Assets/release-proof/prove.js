"use strict";
(() => {
    let epoch = 0, attempt = 0, timer = null, lastArm = -Infinity;
    let inFlight = false, queued = null, active = false, proved = false;
    function cancel() {
        ++epoch;
        if (timer !== null) clearTimeout(timer);
        timer = null;
        queued = null;
        active = false;
        proved = false;
    }
    function arm() {
        // Only a browser visibility/focus transition may re-arm an exhausted
        // document; coalesce simultaneous events and never overlap retry chains.
        if (document.visibilityState !== "visible" || active || proved || timer !== null) return;
        const remaining = 180 - (performance.now() - lastArm);
        if (remaining > 0) {
            timer = setTimeout(() => { timer = null; arm(); }, remaining);
            return;
        }
        active = true;
        lastArm = performance.now();
        attempt = 0;
        void prove(++epoch);
    }
    async function prove(request) {
        if (request !== epoch || attempt >= 8) return;
        if (inFlight) { queued = request; return; }
        inFlight = true;
        ++attempt;
        let accepted = false;
        try {
            const proof = await browser.runtime.sendMessage("current-pixel-document");
            if (request !== epoch) return;
            if (proof) accepted = await browser.runtime.sendNativeMessage("pixelproof", proof);
        } catch (_) {} finally {
            inFlight = false;
            if (queued !== null) {
                const next = queued;
                queued = null;
                void prove(next);
            }
        }
        if (request !== epoch) return;
        if (accepted === true || attempt >= 8) {
            active = false;
            proved = accepted === true;
            return;
        }
        timer = setTimeout(() => { timer = null; void prove(request); }, 180);
    }
    arm();
    document.addEventListener("visibilitychange", e => {
        if (!e.isTrusted) return;
        if (document.visibilityState === "visible") arm();
        else cancel();
    });
    window.addEventListener("focus", e => {
        if (e.isTrusted) arm();
    });
    window.addEventListener("pageshow", e => {
        if (e.isTrusted && e.persisted) { cancel(); arm(); }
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
