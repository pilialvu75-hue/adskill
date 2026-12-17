"use strict";
const commits = new Map();
const redirects = new Set();
let overflow = false;
const filter = {urls: ["<all_urls>"]};
const known = /^https:\/\/(?:www\.google-analytics\.com\/collect|region1\.google-analytics\.com\/collect|google-analytics\.com\/collect|ssl\.google-analytics\.com\/collect|bat\.bing\.com\/action\/0)(?:\?|$)/;
const validId = id => typeof id === "string" && /^[0-9a-f-]{36}$/i.test(id);
const isFixtureB = url => url === "https://support.mozilla.org/qa";
const metric = (url, stage) => {
    if (isFixtureB(url)) browser.runtime.sendNativeMessage("pixelfilter",{instrumentation:stage}).catch(() => {});
};
async function restoreCompleted(e) {
    if (e.frameId !== 0 || !validId(e.documentId) || !e.url.startsWith("https://") || e.tabId < 0) return;
    const observed = commits.get(e.tabId);
    if (observed && observed.id === e.documentId && observed.url === e.url) return;
    try {
        // The recovery signal is browser native, never derived from page strings.
        // No admission unless the completed ID is still the exact active top frame,
        // and no different commit appeared while verifying it.
        const frame = await browser.webNavigation.getFrame({tabId:e.tabId,frameId:0,documentId:e.documentId});
        if (frame?.documentId !== e.documentId || frame.url !== e.url || observed !== commits.get(e.tabId)) return;
        commits.set(e.tabId,{id:e.documentId,url:e.url});
        metric(e.url,"COMPLETED_RECOVERED");
    } catch (_) {}
}
browser.webNavigation.onCompleted.addListener(e => {
    if (e.frameId !== 0 || !validId(e.documentId) || !e.url.startsWith("https://")) return;
    (async () => {
        await restoreCompleted(e);
        const commit = commits.get(e.tabId);
        if (!commit || commit.id !== e.documentId || commit.url !== e.url || !await isCurrent(e.tabId,commit))
            return;
        try {
            // Gecko can change content process between origins. Target the immutable
            // browser-owned document ID, never just the tab/frame or a page-provided URL.
            await browser.scripting.executeScript({target:{tabId:e.tabId,documentIds:[commit.id]},
                files:["prove.js"]});
            metric(e.url,"SCRIPT_INJECTED");
        } catch (_) { metric(e.url,"SCRIPT_INJECTION_FAILED"); }
    })().catch(() => {});
});
browser.webNavigation.onBeforeNavigate.addListener(e => { if (e.frameId === 0) commits.delete(e.tabId); });
browser.webNavigation.onCommitted.addListener(e => {
    if (e.frameId === 0 && validId(e.documentId) && e.url.startsWith("https://") && e.tabId >= 0)
        { commits.set(e.tabId, {id: e.documentId, url: e.url}); metric(e.url,"ON_COMMIT"); }
});
browser.tabs.onRemoved.addListener(id => commits.delete(id));
browser.webRequest.onBeforeRedirect.addListener(e => {
    if (redirects.size >= 4096) overflow = true; // Never guess away untracked redirect provenance.
    if (!overflow) redirects.add(e.requestId);
}, filter);
const done = e => redirects.delete(e.requestId);
browser.webRequest.onCompleted.addListener(done, filter);
browser.webRequest.onErrorOccurred.addListener(done, filter);
async function isCurrent(tab, commit) {
    try {
        const f = await browser.webNavigation.getFrame({tabId:tab, frameId:0, documentId:commit.id});
        return !!f && f.url === commit.url && f.documentId === commit.id && commits.get(tab) === commit;
    } catch (_) { return false; }
}
browser.runtime.onMessage.addListener((type, sender) => {
    if (type !== "current-pixel-document") return undefined;
    return (async () => {
        const tab = sender.tab?.id, commit = commits.get(tab);
        const eligible = commit && sender.frameId === 0 && sender.tab.incognito === false
            && sender.url === commit.url && sender.documentId === commit.id;
        if (!eligible) { metric(sender.url,commit ? "SENDER_MISMATCH" : "NO_COMMIT"); return null; }
        if (!await isCurrent(tab,commit)) { metric(sender.url,"FRAME_MISMATCH"); return null; }
        metric(sender.url,"PROOF_SENT");
        return {tab,id:commit.id,url:commit.url,ordinary:true};
    })();
});
browser.webRequest.onBeforeRequest.addListener(e => {
    const commit = commits.get(e.tabId);
    if (!commit || overflow || redirects.has(e.requestId) || e.incognito !== false
            || e.type !== "image" || e.method !== "GET" || e.frameId !== 0 || e.parentFrameId !== -1
            || e.documentId !== commit.id || e.documentUrl !== commit.url || e.originUrl !== commit.url
            || !known.test(e.url)) return {};
    const decide = (async () => {
        if (!await isCurrent(e.tabId,commit)) return {};
        // Only exact collector scheme/host/path goes to native. No query values.
        const url = new URL(e.url);
        const cancel = await browser.runtime.sendNativeMessage("pixelfilter", {
            tab:e.tabId,id:e.documentId,doc:e.documentUrl,origin:e.originUrl,url:url.origin+url.pathname,
            kind:e.type,method:e.method,frame:e.frameId,parent:e.parentFrameId,ordinary:true,firstLeg:true
        });
        return cancel === true && !overflow && !redirects.has(e.requestId)
            && await isCurrent(e.tabId,commit) ? {cancel:true} : {};
    })().catch(() => ({}));
    return Promise.race([decide,new Promise(resolve => setTimeout(() => resolve({}),80))]);
}, {urls:["https://www.google-analytics.com/*","https://region1.google-analytics.com/*",
    "https://google-analytics.com/*","https://ssl.google-analytics.com/*","https://bat.bing.com/*"],types:["image"]}, ["blocking"]);
