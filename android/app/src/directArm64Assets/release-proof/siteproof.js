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
            const proof = await browser.runtime.sendMessage({kind:"current-site-document",url:location.href});
            if (request !== epoch) return;
            if (proof && proof.url === location.href)
                accepted = await browser.runtime.sendNativeMessage("sitefavoriteproof", proof);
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
    browser.runtime.onMessage.addListener((message,sender) => {
        if (sender.id !== browser.runtime.id || window !== window.top
                || message?.kind !== "site-favorite-location-changed") return undefined;
        cancel();
        arm();
        return Promise.resolve(true);
    });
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
