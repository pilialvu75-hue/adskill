"use strict";

const KINDS = new Set(["script", "image", "stylesheet"]);
const TAB_LIMIT = 128;
const REDIRECT_LIMIT = 2048;

function publicHttps(raw) {
    if (typeof raw !== "string" || raw.length > 4096 ||
        !raw.startsWith("https://") || /[\s\u0000-\u001f]/u.test(raw)) return null;
    try {
        const url = new URL(raw);
        // Initial route supports path-based rules only. No login query, tokens,
        // credential URLs, non-default ports or anchors cross to a matcher.
        return url.protocol === "https:" && !url.username && !url.password &&
            !url.port && !url.search && !url.hash ? url : null;
    } catch { return null; }
}

function createGate() {
    const documents = new Map(), redirected = new Set();
    let redirectOverflow = false;
    return {
        // The embedder must explicitly grant this for the actual committed
        // main document, never a request header or page-provided identifier.
        commit(tabId, documentUrl, { enabled, privateSession } = {}) {
            if (!Number.isSafeInteger(tabId) || tabId < 0) return;
            documents.delete(tabId);
            const url = publicHttps(documentUrl);
            if (url && enabled === true && privateSession === false && documents.size < TAB_LIMIT) {
                documents.set(tabId, url.href);
            }
        },
        invalidate(tabId) { documents.delete(tabId); },
        redirect(requestId) {
            if (redirected.size >= REDIRECT_LIMIT) redirectOverflow = true;
            if (typeof requestId === "string" && !redirectOverflow) redirected.add(requestId);
        },
        end(requestId) { redirected.delete(requestId); },
        extract(details) {
            if (!details || redirectOverflow || details.incognito !== false ||
                details.method !== "GET" || details.frameId !== 0 || details.parentFrameId !== -1 ||
                typeof details.requestId !== "string" || redirected.has(details.requestId) ||
                !KINDS.has(details.type)) return null;
            const source = publicHttps(details.documentUrl);
            const initiator = publicHttps(details.originUrl);
            const target = publicHttps(details.url);
            if (!source || !initiator || !target || source.href !== initiator.href ||
                documents.get(details.tabId) !== source.href || target.origin === source.origin) return null;
            return { target: target.href, source: source.href, kind: details.type };
        }
    };
}

if (typeof module !== "undefined") module.exports = { createGate, publicHttps };
