"use strict";
const commits = new Map();
const redirects = new Set();
let overflow = false;
const filter = {urls: ["<all_urls>"]};
const known = /^https:\/\/(?:www\.google-analytics\.com\/collect|region1\.google-analytics\.com\/collect|google-analytics\.com\/collect|ssl\.google-analytics\.com\/collect|bat\.bing\.com\/action\/0)(?:\?|$)/;
const validId = id => typeof id === "string" && /^[0-9a-f-]{36}$/i.test(id);
browser.webNavigation.onBeforeNavigate.addListener(e => { if (e.frameId === 0) commits.delete(e.tabId); });
browser.webNavigation.onCommitted.addListener(e => {
    if (e.frameId === 0 && validId(e.documentId) && e.url.startsWith("https://") && e.tabId >= 0)
        commits.set(e.tabId, {id: e.documentId, url: e.url});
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
        return commit && sender.frameId === 0 && sender.tab.incognito === false
            && sender.url === commit.url && sender.documentId === commit.id && await isCurrent(tab,commit)
            ? {tab,id:commit.id,url:commit.url,ordinary:true} : null;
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

// Background-only channel for one-shot Java leases; page scripts cannot drive the chooser.
let attachmentAttempts = 0;
function connectAttachment() {
    if (++attachmentAttempts > 8) return;
    let port;
    try { port = browser.runtime.connectNative("attachmentproof"); }
    catch (_) { setTimeout(connectAttachment,500); return; }
    port.onDisconnect.addListener(() => setTimeout(connectAttachment,500));
    port.onMessage.addListener(request => {
        (async () => {
            const tab = request?.tab;
            const commit = commits.get(tab);
            let ok = !!commit && commit.id === request.id && commit.url === request.url && await isCurrent(tab,commit);
            if (ok && Object.hasOwn(request,"zoom")) {
                ok = false;
                if ([80,90,100,110,125,150,175].includes(request.zoom)) {
                    const applied = await browser.tabs.sendMessage(tab,{kind:"adskill-document-zoom",level:request.zoom,
                        url:commit.url},{documentId:commit.id});
                    ok = applied === true && await isCurrent(tab,commit);
                }
            }
            port.postMessage({nonce:request?.nonce,current:ok});
        })().catch(() => {});
    });
}
connectAttachment();
