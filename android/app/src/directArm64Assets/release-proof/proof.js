"use strict";
const commits = new Map();
const validId = id => typeof id === "string" && /^[0-9a-f-]{36}$/i.test(id);
browser.webNavigation.onBeforeNavigate.addListener(e => { if (e.frameId === 0) commits.delete(e.tabId); });
browser.webNavigation.onCommitted.addListener(e => {
    if (e.frameId === 0 && validId(e.documentId) && e.url.startsWith("https://") && e.tabId >= 0)
        commits.set(e.tabId, {id: e.documentId, url: e.url});
});
browser.tabs.onRemoved.addListener(id => commits.delete(id));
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
// Site-only readiness: same committed top-level document, possibly a history URL.
// Never mutate commits or answer the full-document proof channel with this result.
function sameSite(a,b) {
    try { return new URL(a).protocol === "https:" && new URL(a).origin === new URL(b).origin; }
    catch (_) { return false; }
}
browser.runtime.onMessage.addListener((type,sender) => {
    if (type?.kind !== "current-site-document") return undefined;
    return (async () => {
        const tab=sender.tab?.id, commit=commits.get(tab), target=type.url;
        // Gecko's content-script conduit can retain its original sender URL
        // through a same-document history change. The isolated request's current
        // URI is only accepted after browser-owned exact frame/document checks.
        if (!commit || sender.frameId!==0 || sender.tab.incognito!==false
                || sender.documentId!==commit.id || typeof target!=="string"
                || !sameSite(commit.url,target)
                || (sender.url!==commit.url && sender.url!==target)) return null;
        try {
            const f=await browser.webNavigation.getFrame({tabId:tab,frameId:0,documentId:commit.id});
            return f && f.documentId===commit.id && f.url===target && commits.get(tab)===commit
                ? {tab,id:commit.id,url:f.url,sourceUrl:sender.url,ordinary:true} : null;
        } catch (_) { return null; }
    })();
});
const siteRoutePending = new Map();
function notifySiteRoute(e) {
    const commit=commits.get(e.tabId);
    if (!commit || e.frameId!==0 || e.documentId!==commit.id || !sameSite(commit.url,e.url)) return;
    const previous=siteRoutePending.get(e.tabId);
    if (previous?.commit===commit) return;
    if (previous) clearTimeout(previous.timer);
    const item={commit,timer:null};
    siteRoutePending.set(e.tabId,item);
    item.timer=setTimeout(()=>{
        if (siteRoutePending.get(e.tabId)!==item) return;
        siteRoutePending.delete(e.tabId);
        if (commits.get(e.tabId)!==commit) return;
        try {
            browser.tabs.sendMessage(e.tabId,{kind:"site-favorite-location-changed"},{documentId:commit.id}).catch(()=>{});
        } catch (_) {}
    },180);
}
browser.webNavigation.onHistoryStateUpdated?.addListener(notifySiteRoute);
browser.webNavigation.onReferenceFragmentUpdated?.addListener(notifySiteRoute);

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
