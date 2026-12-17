const test = require("node:test");
const assert = require("node:assert/strict");
const { createGate } = require("./gate.js");
const source = "https://news.example/front";
const base = { url: "https://collector.test/pixel.js", originUrl: source,
    documentUrl: source, type: "script", method: "GET", frameId: 0,
    parentFrameId: -1, tabId: 1, requestId: "one", incognito: false };

test("only typed Gecko top-level page subresources are considered", () => {
    const gate = createGate();
    gate.commit(1, source, { enabled: true, privateSession: false });
    assert.deepEqual(gate.extract(base), {target: base.url, source, kind:"script"});
    for (const delta of [
        { type:"other" }, { type:"sub_frame" }, { type:"main_frame" }, { type:"xmlhttprequest" },
        { frameId:2 }, { parentFrameId:0 }, { tabId:-1 }, { tabId:2 },
        { documentUrl: undefined }, { originUrl: undefined }, { incognito:true }, { incognito:undefined },
        { method:"POST" }, { url:base.url + "?token=private" }, { url:base.url + "#anchor" },
        { url:"https://collector.test:8443/pixel.js" }, { url:"https://news.example/script.js" },
        { originUrl:"https://cross.example/front" }, { requestId:undefined },
    ]) assert.equal(gate.extract({ ...base, ...delta }), null, JSON.stringify(delta));
    gate.invalidate(1);
    assert.equal(gate.extract(base), null);
});

test("public grant is revoked before a private commit; redirects fail open", () => {
    const gate = createGate();
    gate.commit(1, source, { enabled: true, privateSession: false });
    gate.redirect("one");
    assert.equal(gate.extract(base), null);
    gate.end("one");
    assert.ok(gate.extract(base));
    gate.commit(1, source, { enabled: true, privateSession: true });
    assert.equal(gate.extract(base), null);
    gate.commit(1, source + "?code=private", { enabled: true, privateSession: false });
    assert.equal(gate.extract(base), null);
});

test("overload permanently disables candidate for this extension lifetime", () => {
    const gate = createGate();
    gate.commit(1, source, { enabled: true, privateSession: false });
    for (let i=0; i<2050; i++) gate.redirect(String(i));
    assert.equal(gate.extract(base), null);
});
