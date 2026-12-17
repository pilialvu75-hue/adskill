"use strict";
// Isolated extension world: only browser-derived tab identity goes to Java's session delegate.
if (window.top === window && location.href === "https://localhost:18443/page") {
    browser.runtime.sendMessage("bind-controlled-top")
        .then(binding => binding && browser.runtime.sendNativeMessage("bind", binding))
        .catch(() => {});
}
