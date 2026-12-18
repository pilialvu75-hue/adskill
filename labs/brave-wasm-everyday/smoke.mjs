import assert from "node:assert/strict";
import fs from "node:fs";
const {instance}=await WebAssembly.instantiate(fs.readFileSync(process.argv[2]),{});
const {start,buffer,decide,memory}=instance.exports;
assert.equal(decide(1,1),-1);
assert.equal(start(),1);
const encoder=new TextEncoder();
function match(target,source) {
  const t=encoder.encode(target), s=encoder.encode(source);
  if(t.length>4096||s.length>4096)return -1;
  const ptr=buffer();
  const bytes=new Uint8Array(memory.buffer,ptr,8192);
  bytes.set(t); bytes.set(s,4096);
  const verdict=decide(t.length,s.length);
  assert(new Uint8Array(memory.buffer,ptr,8192).every(v=>v===0));
  return verdict;
}
const source="https://www.mozilla.org/qa", collector="https://www.google-analytics.com/collect";
assert.equal(match(collector,source),1);
assert.equal(match(collector+"/extra",source),0);
assert.equal(match(collector,"https://analytics.google-analytics.com/home"),0);
assert.equal(match(collector+"?unexpected=1",source),-1);
assert.equal(match(collector,source+"#sensitive"),-1);
const begin=performance.now();
for(let i=0;i<40;i++)assert.equal(match(collector,source),1);
console.log("Pinned Brave WASM, no host imports; 40 host calls ms", (performance.now()-begin).toFixed(2));
