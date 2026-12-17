"use strict";
(() => {
    // Isolated extension world. No window messages, DOM values, or page-provided nonce.
    const observe = () => browser.runtime.sendMessage("controlled-document-proof")
        .then(result => result && browser.runtime.sendNativeMessage("document-proof", result))
        .catch(() => {});
    observe();
    window.addEventListener("pageshow", event => { if (event.persisted) observe(); });
})();
