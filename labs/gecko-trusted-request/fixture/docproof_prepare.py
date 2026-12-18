from pathlib import Path
p=Path("../../../android/app/src/everydayCandidate")
def one(path,a,b):
 s=path.read_text()
 assert s.count(a)==1,a
 path.write_text(s.replace(a,b))
js=p/"assets/public-tracker/filter.js"
one(js,"browser.runtime.onMessage.addListener((type, sender) => {",'''const observedSenders = new Map();
let firstDocument;
async function observe(e, commit) {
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
        ok=start()===1 && evaluate(target,source)===1 && evaluate(target+"/extra",source)===0
           && evaluate(target,"https://analytics.google-analytics.com/home")===0
           && evaluate(target+"?forbidden=1",source)===-1;
    } catch (_) {}
    for (let i=0;i<8;i++) {
        try { if (await browser.runtime.sendNativeMessage("docgate",{wasmSelftest:ok}) === true) break; }
        catch (_) {}
        await new Promise(resolve=>setTimeout(resolve,250));
    }
})();
""")
