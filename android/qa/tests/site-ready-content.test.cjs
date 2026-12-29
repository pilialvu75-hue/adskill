'use strict';
const assert=require('node:assert/strict'),vm=require('node:vm');
const src = require('node:fs').readFileSync(require('node:path').resolve(__dirname, '../../app/src/directArm64Assets/release-proof/siteproof.js'), 'utf8');
let now=0,timerId=0,timers=new Map(),listener=null,calls=[],foreground=true,url='https://gemini.google.com/app';
const doc={visibilityState:'visible',addEventListener:()=>{}};
const win={addEventListener:()=>{}};win.top=win;
const browser={runtime:{id:'adskill-release-proof@aivexus.test',
 onMessage:{addListener:fn=>listener=fn},
 sendMessage:async t=>{assert.equal(t,'current-site-document');return {tab:1,id:'12345678-1234-1234-1234-123456789012',url,ordinary:true}},
 sendNativeMessage:async(k,p)=>{assert.equal(k,'sitefavoriteproof');calls.push(p.url);return foreground}
}};
async function flush(){for(let i=0;i<8;i++)await Promise.resolve()}
async function advance(ms){const end=now+ms;while(1){const next=[...timers].filter(([,t])=>t.at<=end).sort((a,b)=>a[1].at-b[1].at)[0];if(!next)break;timers.delete(next[0]);now=next[1].at;next[1].fn();await flush()}now=end;await flush()}
(async()=>{
 vm.runInNewContext(src,{browser,window:win,document:doc,performance:{now:()=>now},setTimeout:(fn,delay)=>{timers.set(++timerId,{fn,at:now+delay});return timerId},clearTimeout:k=>timers.delete(k)});
 await flush();assert.equal(calls.length,1);
 url='https://gemini.google.com/app/conversation?hl=it';
 assert.equal(listener({kind:'site-favorite-location-changed'},{id:'malicious'}),undefined);
 await advance(200);assert.equal(calls.length,1);
 await listener({kind:'site-favorite-location-changed'},{id:browser.runtime.id});await flush();
 assert.deepEqual(calls,['https://gemini.google.com/app',url]);
 await listener({kind:'site-favorite-location-changed'},{id:browser.runtime.id});
 await listener({kind:'site-favorite-location-changed'},{id:browser.runtime.id});
 assert.equal(timers.size,1);await advance(180);assert.equal(calls.length,3);
 console.log('PASS: early content script uses only separate channel, extension-authenticated SPA rearm and bounded cooldown.');
})().catch(e=>{console.error(e);process.exitCode=1;});
