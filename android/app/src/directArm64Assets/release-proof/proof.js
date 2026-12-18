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
