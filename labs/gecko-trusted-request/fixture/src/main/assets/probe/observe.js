"use strict";
const filter = { urls: ["https://localhost/*"] };
const paths = new Set(["/page", "/script.js", "/image", "/frame", "/frame.js", "/hop", "/final.js", "/denied.js", "/denied-exception.js"]);
const hops = new Set();
const page = "https://localhost:18443/page";
const frame = "https://localhost:18444/frame";
let mainTab = -1;
const identify = url => ({ [page]: "top", [frame]: "child" })[url] || (url ? "other" : "missing");
browser.webRequest.onBeforeRedirect.addListener(d => {
    if (new URL(d.url).pathname === "/hop") hops.add(d.requestId);
}, filter);
browser.webRequest.onBeforeRequest.addListener(d => {
    const path = new URL(d.url).pathname;
    if (!paths.has(path)) return {};
    if (path === "/page") mainTab = d.tabId;
    const observation = browser.runtime.sendNativeMessage("probe", {
        case: path, type: d.type, method: d.method, rawTarget: d.url,
        rawDocument: d.documentUrl, rawOrigin: d.originUrl, tabId: d.tabId,
        frameId: d.frameId, parentFrameId: d.parentFrameId, frame: d.frameId === 0 ? "top" : "child",
        parent: d.parentFrameId === -1 ? "none" : "parent",
        origin: identify(d.originUrl), document: identify(d.documentUrl),
        tab: d.tabId >= 0 ? (mainTab === d.tabId ? "stable" : "different") : "missing",
        redirected: hops.delete(d.requestId), privateFlag: d.incognito === false ? "false"
            : d.incognito === true ? "true" : "missing"
    }).catch(() => {});
    if (!["script", "image", "stylesheet"].includes(d.type)) return {};
    return Promise.race([
        observation,
        new Promise(resolve => setTimeout(() => resolve(false), 80)),
    ]).then(block => block === true ? {cancel:true} : {});
}, filter, ["blocking"]);
