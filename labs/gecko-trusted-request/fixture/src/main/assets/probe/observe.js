"use strict";
const filter = { urls: ["https://localhost/*"] };
const paths = new Set(["/page", "/script.js", "/image", "/frame", "/frame.js", "/hop", "/final.js", "/denied.js", "/denied-exception.js"]);
const hops = new Set();
const page = "https://localhost:18443/page";
const frame = "https://localhost:18444/frame";
const fixtureTabs = new Set();
browser.runtime.onMessage.addListener((message, sender) => {
    if (message !== "bind-controlled-top") return undefined;
    if (sender.frameId !== 0 ||
        sender.url !== page || sender.tab?.incognito !== false || !fixtureTabs.has(sender.tab.id))
        return Promise.resolve(null);
    return Promise.resolve({tabId: sender.tab.id, document: page});
});
browser.tabs.onRemoved.addListener(id => fixtureTabs.delete(id));
const identify = url => ({ [page]: "top", [frame]: "child" })[url] || (url ? "other" : "missing");
browser.webRequest.onBeforeRedirect.addListener(d => {
    if (new URL(d.url).pathname === "/hop") hops.add(d.requestId);
}, filter);
browser.webRequest.onBeforeRequest.addListener(d => {
    const path = new URL(d.url).pathname;
    if (!paths.has(path)) return {};
    if (path === "/page" && d.type === "main_frame" && d.url === page && d.incognito === false) fixtureTabs.add(d.tabId);
    const observation = browser.runtime.sendNativeMessage("probe", {
        case: path, type: d.type, method: d.method, rawTarget: d.url,
        rawDocument: d.documentUrl, rawOrigin: d.originUrl, tabId: d.tabId,
        frameId: d.frameId, parentFrameId: d.parentFrameId, frame: d.frameId === 0 ? "top" : "child",
        parent: d.parentFrameId === -1 ? "none" : "parent",
        origin: identify(d.originUrl), document: identify(d.documentUrl),
        tab: d.tabId >= 0 ? (fixtureTabs.has(d.tabId) ? "stable" : "different") : "missing",
        redirected: hops.delete(d.requestId), privateFlag: d.incognito === false ? "false"
            : d.incognito === true ? "true" : "missing"
    }).catch(() => {});
    if (!["script", "image", "stylesheet"].includes(d.type)) return {};
    return Promise.race([
        observation,
        new Promise(resolve => setTimeout(() => resolve(false), 80)),
    ]).then(block => block === true ? {cancel:true} : {});
}, filter, ["blocking"]);

const documentCommits = new Map();
const controlledDocs = new Set([page, "https://127.0.0.1:18444/cross"]);
const docDiag = stage => browser.runtime.sendNativeMessage("probe", {docDiag: stage}).catch(() => {});
const validDocId = id => typeof id === "string" && /^[0-9a-f-]{36}$/i.test(id);
browser.webNavigation.onCommitted.addListener(d => {
    if (d.frameId !== 0 || !controlledDocs.has(d.url)) return;
    docDiag(validDocId(d.documentId) ? "COMMIT_HAS_ID" : "COMMIT_ID_MISSING");
    const previous = documentCommits.get(d.tabId);
    documentCommits.set(d.tabId, {
        id: d.documentId, url: d.url, previous: previous?.id, transition: d.transitionType
    });
});
browser.tabs.onRemoved.addListener(id => documentCommits.delete(id));
browser.runtime.onMessage.addListener((message, sender) => {
    if (message !== "controlled-document-proof") return undefined;
    return (async () => {
        docDiag(validDocId(sender.documentId) ? "SENDER_HAS_ID" : "SENDER_ID_MISSING");
        if (!sender.tab || sender.tab.incognito !== false || sender.frameId !== 0 ||
            !controlledDocs.has(sender.url) || !validDocId(sender.documentId)) return null;
        const tabId = sender.tab.id;
        const commit = documentCommits.get(tabId);
        if (!commit || commit.id !== sender.documentId || commit.url !== sender.url) return null;
        let current;
        try { current = await browser.webNavigation.getFrame({tabId, frameId: 0, documentId: sender.documentId}); }
        catch (_) { docDiag("CURRENT_FRAME_REJECTED"); return null; }
        if (current?.documentId === sender.documentId) docDiag("CURRENT_FRAME_MATCH");
        if (!current || current.url !== sender.url || current.documentId !== sender.documentId ||
            commit !== documentCommits.get(tabId)) return null;
        let staleRejected = false;
        if (validDocId(commit.previous) && commit.previous !== commit.id) {
            let old = null;
            try {
                old = await browser.webNavigation.getFrame({tabId, frameId: 0, documentId: commit.previous});
            } catch (_) { /* underlying API rejected the stale tuple */ }
            staleRejected = !old;
        }
        if (commit !== documentCommits.get(tabId)) return null;
        return {documentId: commit.id, url: commit.url, staleRejected, different: commit.previous !== commit.id};
    })();
});
