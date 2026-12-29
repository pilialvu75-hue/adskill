'use strict';
const assert=require('node:assert/strict'),vm=require('node:vm');
const source = require('node:fs').readFileSync(require('node:path').resolve(__dirname, '../../app/src/directArm64Assets/release-proof/proof.js'), 'utf8');
const evt=()=>{const handlers=[];return {handlers,addListener:fn=>handlers.push(fn),fire:x=>handlers.forEach(fn=>fn(x))}};
const onMessage=evt(),before=evt(),committed=evt(),history=evt(),fragment=evt(),removed=evt();
let frame=null, pending=null, hold=false, calls=[],timerId=0;
const timers=new Map();
const browser={webNavigation:{onBeforeNavigate:before,onCommitted:committed,onHistoryStateUpdated:history,onReferenceFragmentUpdated:fragment,
 getFrame:async()=>hold?new Promise(r=>pending=r):frame},
 tabs:{onRemoved:removed,sendMessage:async(...a)=>{calls.push(a);return true}},
 runtime:{onMessage,connectNative:()=>({onDisconnect:evt(),onMessage:evt(),postMessage:()=>{}})}};
vm.runInNewContext(source,{browser,URL,setTimeout:(fn)=>{timers.set(++timerId,fn);return timerId},clearTimeout:id=>timers.delete(id)});
function flushTimers(){for(const [id,fn] of [...timers]){timers.delete(id);fn()}}
const id='12345678-1234-1234-1234-123456789012',other='abcdefab-abcd-abcd-abcd-abcdefabcdef',u='https://gemini.google.com/app',spa=u+'/conversation?hl=it';
const sender=(url=u,fields={})=>({tab:{id:5,incognito:false},frameId:0,documentId:id,url,...fields});
async function req(type,s){for(const f of onMessage.handlers){const r=f(type,s);if(r!==undefined)return await r}return undefined}
(async()=>{
 committed.fire({frameId:0,documentId:id,url:u,tabId:5});frame={documentId:id,url:u};
 assert.equal((await req('current-pixel-document',sender())).url,u);
 assert.equal((await req('current-site-document',sender())).url,u);
 frame={documentId:id,url:spa};
 assert.equal(await req('current-pixel-document',sender(spa)),null);
 assert.equal((await req('current-site-document',sender(spa))).url,spa);
 history.fire({frameId:0,documentId:id,url:spa,tabId:5});
 for(let i=0;i<20;i++)history.fire({frameId:0,documentId:id,url:spa,tabId:5});
 assert.equal(calls.length,0);assert.equal(timers.size,1);flushTimers();
 assert.equal(calls.length,1);assert.equal(calls[0][2].documentId,id);
 history.fire({frameId:1,documentId:id,url:spa,tabId:5});
 fragment.fire({frameId:0,documentId:other,url:spa,tabId:5});
 history.fire({frameId:0,documentId:id,url:'https://other.example.com/',tabId:5});
 assert.equal(calls.length,1);
 for(const s of [sender(spa,{frameId:1}),sender(spa,{tab:{id:5,incognito:true}}),sender(spa,{documentId:other}),sender(u),sender('https://other.example.com/')])assert.equal(await req('current-site-document',s),null);
 history.fire({frameId:0,documentId:id,url:spa,tabId:5});
 hold=true;const deferred=req('current-site-document',sender(spa));await Promise.resolve();before.fire({frameId:0,tabId:5});pending(frame);assert.equal(await deferred,null);hold=false;
 flushTimers();assert.equal(calls.length,1,'revoked document has no trailing notification');
 assert.equal(await req('current-site-document',sender(spa)),null);
 console.log('PASS: site-only exact frame/current URI, same-document SPA, stale navigation denial, no change to full proof.');
})().catch(e=>{console.error(e);process.exitCode=1;});
