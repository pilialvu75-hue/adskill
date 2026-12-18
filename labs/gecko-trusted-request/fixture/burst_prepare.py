"""Instrument the real candidate only in the CI checkout, not in app sources on the branch."""
from pathlib import Path
import sys, os

def replace(path, old, new):
    source=path.read_text()
    assert source.count(old)==1, (path, old)
    path.write_text(source.replace(old, new))

if len(sys.argv)==2 and sys.argv[1].endswith("live.rs"):
    p=Path(sys.argv[1])
    replace(p, "use std::sync::mpsc", """unsafe extern "C" {
    fn adskill_burst_trace(code: i32, wall: u64, cpu: u64);
    fn adskill_burst_cpu() -> u64;
}
fn trace(code: i32, start: Instant, cpu: u64) {
    unsafe { adskill_burst_trace(code, start.elapsed().as_micros() as u64, adskill_burst_cpu().saturating_sub(cpu)); }
}

use std::sync::mpsc""")
    replace(p, "if Instant::now() >= job.deadline { continue; }", """if Instant::now() >= job.deadline {
                    unsafe { adskill_burst_trace(1, 0, 0); }
                    continue;
                }
                let started = Instant::now();
                let cpu = unsafe { adskill_burst_cpu() };""")
    replace(p, "if Instant::now() < job.deadline { let _ = job.reply.try_send(decision); }", """let timely = Instant::now() < job.deadline;
                if timely { let _ = job.reply.try_send(decision); }
                trace(if timely { 2 } else { 3 }, started, cpu);""")
    sys.exit()

p=Path("../../../android/app/src/everydayCandidate").resolve()
n=p/"native"
fixture=Path.cwd()
replace(n/"build.sh", """printf 'pub mod live;\\nmod everyday;\\n' > "$source/src/lib.rs" """.rstrip(), """printf 'pub mod live;\\nmod everyday;\\n' > "$source/src/lib.rs"
python3 "${ADSKILL_BURST_INSTRUMENT:?}" "$source/src/live.rs" """.rstrip())
with (n/"jni.c").open("a") as out:
    out.write("""
#include <stdint.h>
#include <time.h>
#include <android/log.h>
uint64_t adskill_burst_cpu(void) {
    struct timespec val = {0};
    if (clock_gettime(CLOCK_THREAD_CPUTIME_ID, &val) != 0) return 0;
    return (uint64_t)val.tv_sec * 1000000 + (uint64_t)val.tv_nsec / 1000;
}
void adskill_burst_trace(int code, uint64_t wall, uint64_t cpu) {
    __android_log_print(ANDROID_LOG_INFO, "ADSKILL_BURST_RUST", "code=%d wall=%llu cpu=%llu",
                        code, (unsigned long long)wall, (unsigned long long)cpu);
}
""")
java=p/"java/dev/aivexus/geckoprobe/EverydayBrowser.java"
replace(java,"""                        try {
                            worker.execute(() -> {
                                int verdict = matchEveryday(input.target(), input.source());
                                runOnUiThread(() -> reply.complete(verdict == 1 && visible && on
                                        && selectionEpoch == selectedVersion && policy == evaluator
                                        && evaluator.current(engine.getSession(), input)));
                            });
                        } catch (java.util.concurrent.RejectedExecutionException busy) { return GeckoResult.fromValue(false); }""","""                        long enqueue = System.nanoTime();
                        try {
                            worker.execute(() -> {
                                long start = System.nanoTime();
                                long cpu = android.os.Debug.threadCpuTimeNanos();
                                int verdict = matchEveryday(input.target(), input.source());
                                long elapsedCpu = android.os.Debug.threadCpuTimeNanos() - cpu;
                                long end = System.nanoTime();
                                runOnUiThread(() -> {
                                    boolean allowBlock = visible && on && selectionEpoch == selectedVersion
                                            && policy == evaluator && evaluator.current(engine.getSession(), input);
                                    reply.complete(verdict == 1 && allowBlock);
                                    android.util.Log.i("ADSKILL_BURST_JAVA",
                                            "q=" + ((start-enqueue)/1000) + " jni=" + ((end-start)/1000)
                                            + " cpu=" + (elapsedCpu/1000) + " ui=" + ((System.nanoTime()-end)/1000)
                                            + " verdict=" + verdict + " valid=" + allowBlock);
                                });
                            });
                        } catch (java.util.concurrent.RejectedExecutionException busy) {
                            android.util.Log.i("ADSKILL_BURST_JAVA", "queue_full");
                            return GeckoResult.fromValue(false);
                        }""")
replace(java,"if (!isDestroyed()) { ready = true; renderShield(); }",
        'if (!isDestroyed()) { ready = true; renderShield(); android.util.Log.i("ADSKILL_BURST_JAVA", "ready"); }')
print("Ephemeral timing instrumentation; no timeout or provenance changes")

if os.environ.get("ADSKILL_BURST_VARIANT") == "coalesce":
    replace(java, "    private boolean visible, ready, on;", """    private boolean visible, ready, on;
    // UI thread. Never cache a completed verdict or share it across a revoked grant.
    private long filterGrantEpoch;
    private record Flight(PublicTrackerGrant owner, PublicTrackerGrant.Input input, long epoch, long selection) {}
    private final java.util.Map<Flight, GeckoResult<Object>> inFlight = new java.util.HashMap<>();
    private void retireFilterFlights() {
        filterGrantEpoch++;
        inFlight.clear();
    }""")
    replace(java, "            if (on) {", "            if (on) {\n                retireFilterFlights();")
    replace(java, "    private void resetCommit() {", "    private void resetCommit() {\n        retireFilterFlights();")
    replace(java, """    @Override protected void onPause() {
        visible = false;""", """    @Override protected void onPause() {
        retireFilterFlights();
        visible = false;""")
    replace(java, """                        GeckoResult<Object> reply = new GeckoResult<>();
                        long enqueue""", """                        var flight = new Flight(evaluator, input, filterGrantEpoch, selectedVersion);
                        var equivalent = inFlight.get(flight);
                        if (equivalent != null) {
                            android.util.Log.i("ADSKILL_BURST_JAVA", "joined");
                            return equivalent;
                        }
                        GeckoResult<Object> reply = new GeckoResult<>();
                        inFlight.put(flight, reply);
                        long enqueue""")
    replace(java, """                                    boolean allowBlock = visible && on && selectionEpoch == selectedVersion""",
            """                                    inFlight.remove(flight, reply);
                                    boolean allowBlock = filterGrantEpoch == flight.epoch()
                                            && visible && on && selectionEpoch == selectedVersion""")
    replace(java,'                            android.util.Log.i("ADSKILL_BURST_JAVA", "queue_full");',
            '                            inFlight.remove(flight, reply);\n                            android.util.Log.i("ADSKILL_BURST_JAVA", "queue_full");')
    print("Experiment: share only matching in-flight decisions under the same verified grant; budgets unchanged")

if os.environ.get("ADSKILL_BURST_VARIANT") == "stages":
    js=p/"assets/public-tracker/filter.js"
    replace(js, 'const commits = new Map();', """const commits = new Map();
    // Fixture instrumentation, not compiled into any deliverable.
    const stageRows = new Map();
    function measured(event) {
        if (!new URL(event.url).searchParams.get("burst")?.startsWith("grant")) return null;
        let row = stageRows.get(event.requestId);
        if (!row) {
            row = {start:performance.now(), pre:-1, native:-1, post:-1, timer:-1,
                   returned:0, winner:0, terminal:0, nativeBlock:0};
            stageRows.set(event.requestId,row);
            if (stageRows.size === 40) setTimeout(flushStages,1500);
        }
        return row;
    }
    function flushStages() {
        const rows = Array.from(stageRows.values()).map(({start, ...r}) =>
            Object.fromEntries(Object.entries(r).map(([k,v]) => [k, Math.round(v*1000)])));
        browser.runtime.sendNativeMessage("burstdebug",{rows}).catch(()=>{});
    }
    browser.webRequest.onCompleted.addListener(e => {
        const row = stageRows.get(e.requestId); if (row) row.terminal=1;
    },{urls:["https://www.google-analytics.com/*"],types:["image"]});
    browser.webRequest.onErrorOccurred.addListener(e => {
        const row = stageRows.get(e.requestId); if (row) row.terminal=2;
    },{urls:["https://www.google-analytics.com/*"],types:["image"]});""")
    replace(js, """    const decide = (async () => {
        if (!await isCurrent(e.tabId,commit)) return {};""","""    const row = measured(e);
    const decide = (async () => {
        const pre = performance.now();
        const preOk = await isCurrent(e.tabId,commit);
        if (row) row.pre = performance.now()-pre;
        if (!preOk) return {};""")
    replace(js, """        const cancel = await browser.runtime.sendNativeMessage""",
            """        const native = performance.now();
        const cancel = await browser.runtime.sendNativeMessage""")
    replace(js, """        return cancel === true && !overflow && !redirects.has(e.requestId)
            && await isCurrent(e.tabId,commit) ? {cancel:true} : {};
    })().catch(() => ({}));
    return Promise.race([decide,new Promise(resolve => setTimeout(() => resolve({}),80))]);""","""        if (row) { row.native = performance.now()-native; row.nativeBlock = cancel === true ? 1 : 0; }
        if (cancel !== true || overflow || redirects.has(e.requestId)) return {};
        const post = performance.now();
        const postOk = await isCurrent(e.tabId,commit);
        if (row) row.post = performance.now()-post;
        return postOk ? {cancel:true} : {};
    })().catch(() => ({}));
    return Promise.race([decide.then(value => {
        if (row && !row.winner) { row.winner=1; row.returned=value.cancel ? 1 : 0; }
        return value;
    }),new Promise(resolve => setTimeout(() => {
        if (row) {
            row.timer=performance.now()-row.start;
            if (!row.winner) row.winner=2;
        }
        resolve({});
    },80))]);""")
    replace(java, '                }, "pixelfilter");', """                }, "pixelfilter");
                installed.setMessageDelegate(new WebExtension.MessageDelegate() {
                    @Override public GeckoResult<Object> onMessage(String app, Object message, WebExtension.MessageSender sender) {
                        if (!"burstdebug".equals(app) || sender.session != null || !(message instanceof org.json.JSONObject obj))
                            return GeckoResult.fromValue(false);
                        var rows = obj.optJSONArray("rows");
                        if (rows == null || rows.length() != 40) return GeckoResult.fromValue(false);
                        for (int i=0; i<rows.length(); i++) {
                            var row = rows.optJSONObject(i);
                            if (row == null) continue;
                            android.util.Log.i("ADSKILL_BURST_GECKO", "pre=" + row.optInt("pre")
                                    + " native=" + row.optInt("native") + " post=" + row.optInt("post")
                                    + " timer=" + row.optInt("timer") + " winner=" + row.optInt("winner")
                                    + " returned=" + row.optInt("returned") + " terminal=" + row.optInt("terminal")
                                    + " nativeBlock=" + row.optInt("nativeBlock"));
                        }
                        return GeckoResult.fromValue(true);
                    }
                }, "burstdebug");""")
