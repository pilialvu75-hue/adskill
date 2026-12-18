from pathlib import Path
p=Path("../../../android/app/src/everydayCandidate")
def one(path,a,b):
 s=path.read_text()
 assert s.count(a)==1,a
 path.write_text(s.replace(a,b))
js=p/"assets/public-tracker/filter.js"
one(js,"browser.runtime.onMessage.addListener((type, sender) => {",'''const observedSenders = new Map();
let shadow = null, qaEvaluate = null, shadowEpoch = 0, raceRelease = null, postAckProbe = null, qaPort = null;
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

import json, os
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
                        } catch (_) {} finally { raceRelease=null; }
                    }
                    shadow = null; shadowEpoch++;
                    await sendShadow({shadowRetire:request.reason});
                    if (request.reason === "pause" && old && request.transition)
                        postAckProbe={ticket:request.transition,tab:old.tab,id:old.commit.id};
                    if (request.transition) {
                        if (request.reason === "testlost") {
                            await sendShadow({shadowAckLost:true});
                        } else {
                            port.postMessage({shadowAck:request.transition});
                        }
                    }
                } else if (request.shadowOp === "afterAck") {
                    const pending = postAckProbe;
                    postAckProbe = null;
                    if (pending && pending.ticket === request.transition)
                        await browser.tabs.sendMessage(pending.tab,{qaShadowRace:"after_ack"},{documentId:pending.id});
                } else if (request.shadowOp === "grant") {
                    shadow = null;
                    const started = ++shadowEpoch;
                    const current = commits.get(request.tab);
                    if (qaEvaluate && current && current.id === request.id && current.url === request.url
                        && observedSenders.get(request.tab) === current && await isCurrent(request.tab,current)
                        && observedSenders.get(request.tab) === current && started === shadowEpoch)
                        shadow = {tab:request.tab,commit:current,epoch:shadowEpoch,port,at:performance.now()};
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
    const button = document.getElementById("shadow-"+message.qaShadowRace);
    if (!button) return Promise.resolve(false);
    button.click();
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

one(js,"    port.onDisconnect.addListener(() => setTimeout(connectAttachment,500));",
       "    qaPort=port; port.onDisconnect.addListener(() => { if(qaPort===port) qaPort=null; shadow=null; shadowEpoch++; setTimeout(connectAttachment,500); });")
one(activity,'        action(shadowRow,"Pausa shadow QA", () -> retireShadow("pause"));','''        action(shadowRow,"Pausa shadow QA", () -> preAck("pause", () -> {}));
        var moves = new LinearLayout(this);
        action(moves,"Scheda pre ACK", () -> preAck("tab", () -> { if (tabs.size() < MAX_TABS) openTab(); }));
        action(moves,"Reload pre ACK", () -> preAck("reload", () -> { if (session != null) session.reload(); }));
        action(moves,"ACK perso QA", () -> preAck("testlost", () -> { throw new IllegalStateException("Lost ack advanced"); }));
        root.addView(moves);''')
one(activity,'    private void retireShadow(String reason) {','''    private long shadowSequence;
    private long pendingShadow;
    private Runnable shadowAction;
    private String shadowReason;
    private WebExtension.Port shadowPort;
    private GeckoSession shadowSession;
    private long shadowSelection, shadowNavigation;
    private boolean shadowPortFailed;
    private final android.os.Handler shadowUi = new android.os.Handler(android.os.Looper.getMainLooper());

    private void preAck(String reason, Runnable action) {
        if (pendingShadow != 0 || shadowPortFailed || !visible || isDestroyed()) return;
        WebExtension.Port channel = downloadProofPort;
        if (channel == null) { status.setText("Revoca non confermata QA"); return; }
        final long ticket = ++shadowSequence;
        pendingShadow = ticket;
        shadowReason = reason;
        shadowAction = action;
        shadowPort = channel;
        shadowSession = session;
        shadowSelection = selectionEpoch;
        shadowNavigation = generation;
        status.setText("Revoca in corso QA");
        android.util.Log.i("ADSKILL_DOC", "pre_ack_pending=" + reason);
        try {
            var m = new org.json.JSONObject();
            m.put("shadowOp","retire"); m.put("reason",reason); m.put("transition",ticket);
            channel.postMessage(m);
            shadowUi.postDelayed(() -> {
                if (pendingShadow == ticket) preAckFail(channel);
            },3000);
        } catch (org.json.JSONException | RuntimeException error) {
            preAckFail(channel);
        }
    }

    private void preAckFail(WebExtension.Port channel) {
        pendingShadow = 0;
        shadowReason = null;
        shadowAction = null;
        shadowPort = null;
        shadowSession = null;
        shadowPortFailed = true;
        status.setText("Revoca non confermata QA");
        android.util.Log.i("ADSKILL_DOC","pre_ack_failed");
        try { channel.disconnect(); } catch (RuntimeException ignored) {}
    }

    private void completeShadow(WebExtension.Port channel, long ticket) {
        if (ticket <= 0 || ticket != pendingShadow || shadowPort != channel) return;
        if (!visible || isDestroyed() || shadowSession != session || selectionEpoch != shadowSelection
                || generation != shadowNavigation) { preAckFail(channel); return; }
        var action = shadowAction;
        var reason = shadowReason;
        pendingShadow = 0;
        shadowAction = null;
        shadowReason = null;
        shadowPort = null;
        shadowSession = null;
        status.setText("Revoca confermata QA");
        android.util.Log.i("ADSKILL_DOC","pre_ack_confirmed=" + reason);
        if ("pause".equals(reason)) {
            var proof = new org.json.JSONObject();
            try { proof.put("shadowOp","afterAck"); proof.put("transition",ticket); channel.postMessage(proof); }
            catch (org.json.JSONException | RuntimeException ignored) {}
        }
        if (action != null) action.run();
    }

    private void retireShadow(String reason) {''')
one(activity,'''                                var accepted = pendingDownloadProof.remove(row.optString("nonce"));''',
'''                                if (row.has("shadowAck")) {
                                    completeShadow(source, row.optLong("shadowAck",-1));
                                    return;
                                }
                                var accepted = pendingDownloadProof.remove(row.optString("nonce"));''')
one(activity,'''                                    downloadProofPort = null;
                                    pendingDownloadProof.clear();''',
'''                                    downloadProofPort = null;
                                    pendingDownloadProof.clear();
                                    if (shadowPort == source) preAckFail(source);''')
one(activity,'''            if (visible && c != null && downloadProofPort != null) {
                var m = new org.json.JSONObject();
                try {
                    m.put("shadowOp","grant");''',
'''            if (visible && !shadowPortFailed && pendingShadow == 0 && c != null && downloadProofPort != null) {
                var m = new org.json.JSONObject();
                try {
                    m.put("shadowOp","grant");''')
one(activity,'''    @Override protected void onPause() {
        visible = false;''',
'''    @Override protected void onPause() {
        visible = false;
        if (shadowPort != null) preAckFail(shadowPort);''')

one(js,'let observedSenders', 'let observedSenders') if False else None
with js.open("a") as out:
 out.write("""
let qaSequence=0, originalDoc;
const section = url => url === "https://www.mozilla.org/qa" ? "A"
                   : url === "https://www.mozilla.org/history-next" ? "B" : "";
browser.webNavigation.onBeforeNavigate.addListener(e=>{
    const tag=section(e.url);
    if (tag && e.frameId===0) sendShadow({qaNav:"start",tag,seq:++qaSequence});
});
browser.webNavigation.onCommitted.addListener(e=>{
    const tag=section(e.url);
    if (!tag || e.frameId!==0 || !validId(e.documentId)) return;
    const reused=tag==="A" && originalDoc===e.documentId;
    if (tag==="A" && !originalDoc) originalDoc=e.documentId;
    sendShadow({qaNav:"commit",tag,seq:++qaSequence,reused});
});
browser.runtime.onMessage.addListener((m,sender)=>{
    if (m?.qaBfcache!==true || sender.frameId!==0 || section(sender.url)!=="A"
            || sender.tab?.incognito!==false || !validId(sender.documentId)) return;
    const proof=commits.get(sender.tab.id);
    const cached=sender.documentId===originalDoc;
    const seq=++qaSequence;
    (async()=>{
        const exact=!!proof && proof.id===sender.documentId && proof.url===sender.url
                     && await isCurrent(sender.tab.id,proof);
        await sendShadow({qaNav:"persisted",tag:"A",seq,reused:cached,exact});
    })().catch(()=>{});
});
""")
one(activity,'''                        if (row.has("shadowGeneration")) {''','''                        if (row.has("qaNav")) {
                            var event=row.optString("qaNav"); var tag=row.optString("tag");
                            if (!(event.equals("start") || event.equals("commit") || event.equals("persisted"))
                                    || !(tag.equals("A") || tag.equals("B"))) return GeckoResult.fromValue(false);
                            android.util.Log.i("ADSKILL_DOC","history_stage=" + event + " tag=" + tag
                                + " seq=" + row.optInt("seq") + " reused=" + row.optBoolean("reused")
                                + " exact=" + row.optBoolean("exact"));
                            return GeckoResult.fromValue(true);
                        }
                        if (row.has("shadowGeneration")) {''')

one(js,'    if (!commit || overflow', '''    // Closed QA only: caller pages/paths and resource query shape are part of the lab, not production.
    if (e.url.startsWith("https://www.google-analytics.com/") && e.url.includes("?closedWasm=")) {
        const t0=performance.now();
        const grant=shadow;
        let cancel=false;
        if (qaEvaluate && qaPort && grant && grant.port===qaPort && grant.epoch===shadowEpoch
            && performance.now()-grant.at < 25000 && commit===grant.commit && grant.tab===e.tabId
            && validId(e.documentId) && e.documentId===commit.id && observedSenders.get(e.tabId)===commit
            && e.documentUrl===commit.url && e.originUrl===commit.url
            && e.incognito===false && e.frameId===0 && e.parentFrameId===-1
            && e.type==="image" && e.method==="GET" && !overflow && !redirects.has(e.requestId)
            && (commit.url==="https://www.mozilla.org/qa" || commit.url==="https://www.iana.org/qa")) {
            const target=new URL(e.url);
            try { cancel=qaEvaluate(target.origin+target.pathname,commit.url)===1; } catch (_) {}
        }
        // Diagnostic does not participate in the blocking result.
        const us=Math.round((performance.now()-t0)*1000);
        const moment = new URL(e.url).searchParams.get("closedWasm");
        sendShadow({qaClosedCancel:cancel,us,moment,lifecyclePresent:typeof e.documentLifecycle === "string"});
        // Compare the synchronous browser-owned request payload to a later browser snapshot.
        if (moment==="single" || moment==="hidden") {
            const has = k => Object.hasOwn(e,k);
            const fields = {lifecycle:has("documentLifecycle"),visibility:has("visibilityState")
                         ||has("documentVisibilityState")||has("visible")||has("active"),
                         documentId:has("documentId") && validId(e.documentId)};
            browser.tabs.get(e.tabId).then(tab=>sendShadow({visibilityAudit:true,moment,
                lifecycle:fields.lifecycle,visibility:fields.visibility,documentId:fields.documentId,
                tabActive:typeof tab.active==="boolean" ? String(tab.active) : "absent",
                tabHidden:typeof tab.hidden==="boolean" ? String(tab.hidden) : "absent"}))
                .catch(()=>sendShadow({visibilityAudit:true,moment,lifecycle:fields.lifecycle,
                    visibility:fields.visibility,documentId:fields.documentId,tabActive:"error",tabHidden:"error"}));
        }
        if (moment==="hidden" && globalThis.qaBackgroundRelease) globalThis.qaBackgroundRelease();
        return {};
    }
    if (!commit || overflow''')
one(activity,'''                        if (row.has("shadowGeneration")) {''','''                        if (row.optBoolean("visibilityAudit")) {
                            var mode=row.optString("moment");
                            if (!mode.equals("single") && !mode.equals("hidden")) return GeckoResult.fromValue(false);
                            android.util.Log.i("ADSKILL_DOC","visibility_snapshot=" + mode
                                + " lifecycle=" + row.optBoolean("lifecycle")
                                + " request_visibility=" + row.optBoolean("visibility")
                                + " document_id=" + row.optBoolean("documentId")
                                + " tab_active=" + row.optString("tabActive")
                                + " tab_hidden=" + row.optString("tabHidden"));
                            return GeckoResult.fromValue(true);
                        }
                        if (row.has("qaClosedCancel")) {
                            var mode = row.optString("moment");
                            if (mode.equals("hidden") || mode.equals("single"))
                                android.util.Log.i("ADSKILL_DOC","background_probe=" + mode + " would="
                                        + row.optBoolean("qaClosedCancel") + " lifecycle=" + row.optBoolean("lifecyclePresent"));
                            return GeckoResult.fromValue(true);
                        }
                        if (row.has("shadowGeneration")) {''')

one(activity,'''    @Override protected void onPause() {
        visible = false;''','''    @Override protected void onPause() {
        visible = false;
        android.util.Log.i("ADSKILL_DOC","android_background");
        retireShadow("background");''')
with (p/"assets/public-tracker/prove.js").open("a") as out:
 out.write("""
document.addEventListener("visibilitychange",event=>{
 if(event.isTrusted && document.visibilityState==="hidden") {
   const button=document.getElementById("qa-on-hidden");
   if(button) button.click();
 }
});
""")

if os.environ.get("ADSKILL_BG_VARIANT") == "delay":
 one(js,'''                    const old = shadow;
                    if (request.reason === "pause" && old) {''','''                    const old = shadow;
                    if (request.reason === "background" && old) {
                        // Adversarial fixture only: retain the old cached grant until the true
                        // hidden document has tried the real request, with bounded wait.
                        const hidden = new Promise(resolve => { globalThis.qaBackgroundRelease=resolve; });
                        try { await Promise.race([hidden,new Promise(resolve=>setTimeout(resolve,2200))]); }
                        finally { globalThis.qaBackgroundRelease=null; }
                    }
                    if (request.reason === "pause" && old) {''')
