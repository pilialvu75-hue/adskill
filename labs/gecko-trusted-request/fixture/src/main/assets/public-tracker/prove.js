"use strict";
(() => {
    const prove = () => browser.runtime.sendMessage("current-pixel-document")
        .then(proof => proof && browser.runtime.sendNativeMessage("pixelproof", proof))
        .catch(() => {});
    prove();
    window.addEventListener("pageshow", e => { if (e.persisted) prove(); });
})();
