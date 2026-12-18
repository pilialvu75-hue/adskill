from pathlib import Path
p=Path("../../../android/app/src/everydayCandidate")
def one(path,a,b):
 s=path.read_text()
 assert s.count(a)==1,a
 path.write_text(s.replace(a,b))
js=p/"assets/public-tracker/filter.js"
one(js,"browser.runtime.onMessage.addListener((type, sender) => {",'''const observedSenders = new Map();
let shadow = null, qaEvaluate = null, shadowEpoch = 0, raceRelease = null;
async function sendShadow(values) {
    try { await browser.runtime.sendNativeMessage("docgate",values); } catch (_) {}
}
browser.webNavigation.onBeforeNavigate.addListener(e => {
    if (e.frameId === 0) shadowEpoch++;
    if (e.frameId === 0 && shadow?.tab === e.tabId) {
        shadow=null;
        sendShadow({shadowNav:true});
    }
});
browser.runtime.onMessage.addListener((message,sender) => {
    if (message?.qaBfcache === true && sender.frameId === 0 && !sender.tab?.incognito && validId(sender.documentId))
        sendShadow({shadowBfcache:true});
});
let firstDocument;
async function observe(e, commit) {
    const armed = shadow;
    const docOK = !!commit && e.documentId === commit.id && e.frameId === 0 && e.parentFrameId === -1
            && e.incognito === false && e.documentUrl === commit.url && e.originUrl === commit.url;
    // Local synchronous shadow evaluation; all debug reporting follows the observation.
    let would = false;
    if (qaEvaluate && docOK && armed && armed.tab === e.tabId && armed.commit === commit
        && !overflow && !redirects.has(e.requestId) && e.method === "GET" && e.type === "image") {
        const target=new URL(e.url);
        try { would=qaEvaluate(target.origin+target.pathname,commit.url)===1; } catch (_) {}
    }
    const phase = new URL(e.url).searchParams.get("shadowphase");
    await sendShadow({shadowProbe:true,would,phase:phase === "in_transit" ? 1 : phase === "after_ack" ? 2 : 0});
    if (phase === "in_transit" && raceRelease) raceRelease();
    const same = !!commit && validId(e.documentId) && e.documentId === commit.id
        && e.frameId === 0 && e.parentFrameId === -1 && e.incognito === false
        && e.documentUrl === commit.url && e.originUrl === commit.url
        && observedSenders.get(e.tabId) === commit && await isCurrent(e.tabId,commit);
    const first = firstDocument === undefined;
    const different = !first && firstDocument !== e.documentId;
    if (first) firstDocument = e.documentId || null;
    await browser.runtime.sendNativeMessage("docgate", {first,same,different,
        lifecycleActive:e.documentLifecycle === "active", lifecyclePresent:typeof e.documentLifecycle === "string"});
}
browser.runtime.onMessage.addListener((type, sender) => {''')
one(js,"        return commit && sender.frameId === 0",'''        if (commit && sender.frameId === 0 && sender.documentId === commit.id
            && sender.url === commit.url && await isCurrent(tab,commit)) observedSenders.set(tab,commit);
        return commit && sender.frameId === 0''')
one(js,"    if (!commit || overflow",'''    if (e.url.startsWith("https://www.google-analytics.com/collect?fixture=")) observe(e,commit).catch(()=>{});
    if (!commit || overflow''')
one(p/"java/dev/aivexus/geckoprobe/EverydayBrowser.java",'                }, "pixelfilter");','''                }, "pixelfilter");
                installed.setMessageDelegate(new WebExtension.MessageDelegate() {
                    @Override public GeckoResult<Object> onMessage(String app, Object message, WebExtension.MessageSender sender) {
                        if (!"docgate".equals(app) || sender.session != null || !(message instanceof org.json.JSONObject row))
                            return GeckoResult.fromValue(false);
                        if (row.has("wasmSelftest")) {
                            android.util.Log.i("ADSKILL_DOC", "wasm_selftest=" + row.optBoolean("wasmSelftest"));
                            return GeckoResult.fromValue(true);
                        }
                        boolean first = row.optBoolean("first");
                        android.util.Log.i("ADSKILL_DOC", (first ? "first" : "reload") + " same=" + row.optBoolean("same")
                            + (first ? "" : " different=" + row.optBoolean("different"))
                            + " lifecycleActive=" + row.optBoolean("lifecycleActive") + " lifecyclePresent=" + row.optBoolean("lifecyclePresent"));
                        return GeckoResult.fromValue(true);
                    }
                }, "docgate");''')

import json
manifest=p/"assets/public-tracker/manifest.json"
m=json.loads(manifest.read_text())
m["content_security_policy"]="script-src 'self' 'wasm-unsafe-eval'; object-src 'self'"
manifest.write_text(json.dumps(m))
with js.open("a") as out:
 out.write("""
(async () => {
    let ok = false;
    try {
        const res = await fetch(browser.runtime.getURL("diagnostic-brave.wasm"));
        const {instance} = await WebAssembly.instantiate(await res.arrayBuffer(), {});
        const {start,buffer,decide,memory} = instance.exports;
        const enc = new TextEncoder();
        function evaluate(target,source) {
            const t=enc.encode(target), s=enc.encode(source), ptr=buffer();
            const b=new Uint8Array(memory.buffer,ptr,8192);
            b.set(t); b.set(s,4096);
            return decide(t.length,s.length);
        }
        const target="https://www.google-analytics.com/collect", source="https://www.mozilla.org/qa";
        qaEvaluate=evaluate;
        ok=start()===1 && evaluate(target,source)===1 && evaluate(target+"/extra",source)===0
           && evaluate(target,"https://analytics.google-analytics.com/home")===0
           && evaluate(target+"?forbidden=1",source)===-1;
    } catch (_) {}
    if (!ok) qaEvaluate=null;
    for (let i=0;i<8;i++) {
        try { if (await browser.runtime.sendNativeMessage("docgate",{wasmSelftest:ok}) === true) break; }
        catch (_) {}
        await new Promise(resolve=>setTimeout(resolve,250));
    }
})();
""")

one(js,"        (async () => {\n            const tab = request?.tab;",'''        (async () => {
            if (request?.shadowOp) {
                if (request.shadowOp === "retire") {
                    const old = shadow;
                    if (request.reason === "pause" && old) {
                        const released = new Promise(resolve => { raceRelease=resolve; });
                        try {
                            await browser.tabs.sendMessage(old.tab,{qaShadowRace:"in_transit"},{documentId:old.commit.id});
                            await Promise.race([released,new Promise(resolve=>setTimeout(resolve,1600))]);
                        } finally { raceRelease=null; }
                    }
                    shadow = null; shadowEpoch++;
                    await sendShadow({shadowRetire:request.reason});
                    if (request.reason === "pause" && old)
                        await browser.tabs.sendMessage(old.tab,{qaShadowRace:"after_ack"},{documentId:old.commit.id});
                } else if (request.shadowOp === "grant") {
                    shadow = null;
                    const started = ++shadowEpoch;
                    const current = commits.get(request.tab);
                    if (qaEvaluate && current && current.id === request.id && current.url === request.url
                        && observedSenders.get(request.tab) === current && await isCurrent(request.tab,current)
                        && observedSenders.get(request.tab) === current && started === shadowEpoch)
                        shadow = {tab:request.tab,commit:current};
                    await sendShadow({shadowGrant:!!shadow});
                } else if (request.shadowOp === "generation") {
                    const captured = commits.get(request.tab);
                    if (!captured || captured.id !== request.id || shadow) return;
                    let nextCommit;
                    const committed = new Promise(resolve => { nextCommit=resolve; });
                    const listener = event => {
                        if (event.tabId === request.tab && event.frameId === 0
                            && event.url === captured.url && validId(event.documentId)
                            && event.documentId !== captured.id) nextCommit(event.documentId);
                    };
                    browser.webNavigation.onCommitted.addListener(listener);
                    let advanced;
                    const before = shadowEpoch;
                    try {
                        await browser.tabs.reload(request.tab, {bypassCache:true});
                        advanced = await Promise.race([committed,new Promise(resolve=>setTimeout(()=>resolve(null),10000))]);
                    } finally { browser.webNavigation.onCommitted.removeListener(listener); }
                    const rejected = !!advanced && shadowEpoch > before && !shadow && !await isCurrent(request.tab,captured);
                    await sendShadow({shadowGeneration:rejected});
                }
                return;
            }
            const tab = request?.tab;''')
with (p/"assets/public-tracker/prove.js").open("a") as out:
 out.write("""
window.addEventListener("pageshow",event=>{if(event.isTrusted&&event.persisted) browser.runtime.sendMessage({qaBfcache:true}).catch(()=>{});});
browser.runtime.onMessage.addListener(message=>{
    if (!["in_transit","after_ack"].includes(message?.qaShadowRace)) return undefined;
    const img=new Image(); img.hidden=true; document.body.append(img);
    img.src="https://www.google-analytics.com/collect?fixture=shadow&shadowphase="+message.qaShadowRace;
    return Promise.resolve(true);
});
""")
activity=p/"java/dev/aivexus/geckoprobe/EverydayBrowser.java"
one(activity, '        root.addView(shield);','''        root.addView(shield);
        var shadowRow = new LinearLayout(this);
        action(shadowRow,"Consenso shadow QA", () -> {
            var c = browserCommit;
            android.util.Log.i("ADSKILL_DOC", "shadow_click visible=" + visible + " proof=" + (c != null)
                    + " port=" + (downloadProofPort != null));
            if (visible && c != null && downloadProofPort != null) {
                var m = new org.json.JSONObject();
                try {
                    m.put("shadowOp","grant"); m.put("tab",c.tab());
                    m.put("id",c.documentId()); m.put("url",c.document());
                    downloadProofPort.postMessage(m);
                } catch (org.json.JSONException ignored) {}
            }
        });
        action(shadowRow,"Pausa shadow QA", () -> retireShadow("pause"));
        action(shadowRow,"Generazione QA", () -> {
            var c = browserCommit;
            if (visible && c != null && downloadProofPort != null) {
                var m = new org.json.JSONObject();
                try {
                    m.put("shadowOp","generation"); m.put("tab",c.tab()); m.put("id",c.documentId());
                    downloadProofPort.postMessage(m);
                } catch (org.json.JSONException ignored) {}
            }
        });
        root.addView(shadowRow);''')
one(activity,"    private void chooseTab(GeckoSession next) {",'''    private void retireShadow(String reason) {
        if (downloadProofPort == null) return;
        var m = new org.json.JSONObject();
        try {
            m.put("shadowOp","retire"); m.put("reason",reason); downloadProofPort.postMessage(m);
        } catch (org.json.JSONException ignored) {}
    }
    private void chooseTab(GeckoSession next) {
        retireShadow("tab");''')
one(activity,"                        if (row.has(\"wasmSelftest\")) {",'''                        if (row.optBoolean("shadowProbe")) {
                            android.util.Log.i("ADSKILL_DOC", "shadow_would=" + row.optBoolean("would") + " phase=" + row.optInt("phase"));
                            return GeckoResult.fromValue(true);
                        }
                        if (row.has("shadowGeneration")) {
                            android.util.Log.i("ADSKILL_DOC", "shadow_stale_lookup_rejected=" + row.optBoolean("shadowGeneration"));
                            return GeckoResult.fromValue(true);
                        }
                        if (row.has("shadowGrant") || row.optBoolean("shadowNav") || row.optBoolean("shadowBfcache") || row.has("shadowRetire")) {
                            android.util.Log.i("ADSKILL_DOC", row.has("shadowGrant") ? "shadow_grant=" + row.optBoolean("shadowGrant")
                                : row.optBoolean("shadowNav") ? "shadow_nav_retired"
                                : row.optBoolean("shadowBfcache") ? "shadow_bfcache"
                                : ("tab".equals(row.optString("shadowRetire")) ? "shadow_tab_retired" : "shadow_pause_retired"));
                            return GeckoResult.fromValue(true);
                        }
                        if (row.has("wasmSelftest")) {''')
