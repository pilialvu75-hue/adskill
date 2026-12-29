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
const siteReq=(target,s)=>req({kind:'current-site-document',url:target},s);
(async()=>{
 committed.fire({frameId:0,documentId:id,url:u,tabId:5});frame={documentId:id,url:u};
 assert.equal((await req('current-pixel-document',sender())).url,u);
 assert.equal((await siteReq(u,sender())).url,u);
 frame={documentId:id,url:spa};
 assert.equal(await req('current-pixel-document',sender(spa)),null);
 assert.equal((await siteReq(spa,sender(spa))).url,spa);
 const staleSender=await siteReq(spa,sender(u));
 assert.equal(staleSender.url,spa);assert.equal(staleSender.sourceUrl,u);
 assert.equal(await siteReq(u,sender(u)),null,'stale target does not match the live frame');
 assert.equal(await siteReq(spa,sender(u+'/unrelated')),null,'unrelated sender not original or current');
 assert.equal(await siteReq('https://other.example.com/',sender(u)),null);
 history.fire({frameId:0,documentId:id,url:spa,tabId:5});
 for(let i=0;i<20;i++)history.fire({frameId:0,documentId:id,url:spa,tabId:5});
 assert.equal(calls.length,0);assert.equal(timers.size,1);flushTimers();
 assert.equal(calls.length,1);assert.equal(calls[0][2].documentId,id);
 history.fire({frameId:1,documentId:id,url:spa,tabId:5});
 fragment.fire({frameId:0,documentId:other,url:spa,tabId:5});
 history.fire({frameId:0,documentId:id,url:'https://other.example.com/',tabId:5});
 assert.equal(calls.length,1);
 for(const s of [sender(spa,{frameId:1}),sender(spa,{tab:{id:5,incognito:true}}),sender(spa,{documentId:other}),sender('https://other.example.com/')])assert.equal(await siteReq(spa,s),null);
 history.fire({frameId:0,documentId:id,url:spa,tabId:5});
 hold=true;const deferred=siteReq(spa,sender(u));await Promise.resolve();before.fire({frameId:0,tabId:5});pending(frame);assert.equal(await deferred,null);hold=false;
 flushTimers();assert.equal(calls.length,1,'revoked document has no trailing notification');
 assert.equal(await siteReq(spa,sender(spa)),null);
 console.log('PASS: site-only exact frame/current URI, same-document SPA, stale navigation denial, no change to full proof.');
})().catch(e=>{console.error(e);process.exitCode=1;});
