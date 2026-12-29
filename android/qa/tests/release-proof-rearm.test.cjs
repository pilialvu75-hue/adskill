'use strict';
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const code = fs.readFileSync(path.resolve(__dirname, '../../app/src/directArm64Assets/release-proof/prove.js'), 'utf8');
async function flush() { for (let i=0;i<8;i++) await Promise.resolve(); }
async function harness({visible=true, foreground=false, valid=true, deferredLookup=false, deferredNative=false}={}) {
    let now=0,id=0,native=0,lookup=0,accepted=0,concurrent=0,maxConcurrent=0;
    const timers=new Map(), docL={}, winL={}, resolves=[];
    const document={visibilityState:visible?'visible':'hidden',addEventListener:(k,fn)=>docL[k]=fn};
    const window={addEventListener:(k,fn)=>winL[k]=fn};
    const proof=Object.freeze({tab:1,id:'12345678-1234-1234-1234-123456789012',url:'https://www.iana.org/',ordinary:true});
    const deferred=fn=>{concurrent++;maxConcurrent=Math.max(maxConcurrent,concurrent);
        return new Promise(r=>resolves.push(()=>{concurrent--;r(fn())}));};
    const browser={runtime:{
        sendMessage:async t=>{assert.equal(t,'current-pixel-document');lookup++;
            return deferredLookup?deferred(()=>valid?proof:null):valid?proof:null;},
        sendNativeMessage:async(k,p)=>{assert.equal(k,'pixelproof');assert.equal(p,proof);native++;
            const receipt=()=>{if(foreground)accepted++;return foreground;};
            return deferredNative?deferred(receipt):receipt();},
        onMessage:{addListener:()=>{}}
    }};
    vm.runInNewContext(code,{browser,window,document,performance:{now:()=>now},
        setTimeout:(fn,delay)=>{timers.set(++id,{fn,at:now+delay});return id;},
        clearTimeout:k=>timers.delete(k)});
    await flush();
    return {
        stats:()=>({lookup,native,accepted,concurrent,maxConcurrent,timers:timers.size}),
        foreground:v=>foreground=v,
        visibility:async(v,trusted=true)=>{document.visibilityState=v?'visible':'hidden';docL.visibilitychange?.({isTrusted:trusted});await flush();},
        focus:async(trusted=true)=>{winL.focus?.({isTrusted:trusted});await flush();},
        advance:async(ms)=>{const end=now+ms;while(true){
            const entry=[...timers].filter(([,t])=>t.at<=end).sort((a,b)=>a[1].at-b[1].at)[0];
            if(!entry)break;timers.delete(entry[0]);now=entry[1].at;entry[1].fn();await flush();
        }now=end;await flush();},
        resolve:async()=>{resolves.shift()?.();await flush();}
    };
}
(async()=>{
    const h=await harness();
    await h.advance(2000);
    assert.deepEqual(h.stats(),{lookup:8,native:8,accepted:0,concurrent:0,maxConcurrent:0,timers:0});
    h.foreground(true);await h.focus(false);
    assert.equal(h.stats().accepted,0);
    await h.visibility(false);await h.visibility(true);await h.focus();
    assert.equal(h.stats().accepted,1);assert.equal(h.stats().lookup,9);
    for(let i=0;i<10;i++){await h.advance(200);await h.focus();}
    assert.equal(h.stats().lookup,9,'no redundant proof after success');

    const stale=await harness({valid:false});
    await stale.advance(2000);stale.foreground(true);await stale.focus();await stale.advance(2000);
    assert.equal(stale.stats().native,0);assert.equal(stale.stats().lookup,16);

    const pending=await harness({deferredLookup:true});
    await pending.advance(200);await pending.visibility(false);pending.foreground(true);await pending.visibility(true);
    assert.equal(pending.stats().concurrent,1);await pending.resolve();
    assert.equal(pending.stats().native,0);assert.equal(pending.stats().concurrent,1);
    await pending.resolve();
    assert.equal(pending.stats().accepted,1);assert.equal(pending.stats().maxConcurrent,1);

    const receipt=await harness({deferredNative:true,foreground:true});
    assert.equal(receipt.stats().native,1);
    await receipt.visibility(false);receipt.foreground(false);await receipt.resolve();
    assert.equal(receipt.stats().accepted,0);assert.equal(receipt.stats().timers,0);
    receipt.foreground(true);await receipt.visibility(true);await receipt.focus();
    assert.equal(receipt.stats().lookup,1);assert.equal(receipt.stats().timers,1);
    await receipt.advance(180);assert.equal(receipt.stats().native,2);await receipt.resolve();
    assert.equal(receipt.stats().accepted,1);assert.equal(receipt.stats().maxConcurrent,1);

    const hidden=await harness({visible:false});
    await hidden.advance(2000);assert.equal(hidden.stats().lookup,0);
    hidden.foreground(true);await hidden.visibility(true,false);await hidden.focus(false);
    assert.equal(hidden.stats().lookup,0);await hidden.focus(true);assert.equal(hidden.stats().accepted,1);
    console.log('PASS: bounded proof re-arm, trusted events, stale receipt, one in-flight and cooldown');
})().catch(error=>{console.error(error);process.exitCode=1;});
