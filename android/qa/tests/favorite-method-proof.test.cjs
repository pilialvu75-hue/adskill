'use strict';
const assert=require('node:assert/strict'), vm=require('node:vm'), crypto=require('node:crypto');
const fs=require('node:fs'),path=require('node:path');
const root=path.join(__dirname,'../../app/src/directArm64Assets/favorite-method');
const source=process.argv[2]||fs.readFileSync(path.join(root,'method-proof.js'),'utf8'),
    manifest=JSON.parse(process.argv[3]||fs.readFileSync(path.join(root,'manifest.json'),'utf8'));
assert.deepEqual(manifest.permissions,['nativeMessaging','geckoViewAddons']);
assert.deepEqual(manifest.optional_permissions,['webRequest','https://*/*']);
assert.ok(!manifest.content_scripts&&!manifest.host_permissions);
const nonce='a'.repeat(32), origin='https://reader.example.org/', url=origin+'catalogo/collezione-estate';
const delay=()=>new Promise(resolve=>setImmediate(resolve));
async function settle(){for(let i=0;i<12;i++)await delay();}
function fixture(failCleanup=false){
    const posts=[],removals=[],timers=new Map();
    let permissions=['nativeMessaging','geckoViewAddons','webRequest'],origins=['https://old.example.org/*'],counter=0;
    let message,disconnect;
    const port={postMessage:m=>posts.push(JSON.parse(JSON.stringify(m))),
        onMessage:{addListener:fn=>message=fn},onDisconnect:{addListener:fn=>disconnect=fn}};
    const event=()=>({listener:null,filter:null,
        addListener(fn,filter,...extras){assert.equal(extras.length,0);assert.equal(this.listener,null);this.listener=fn;this.filter=JSON.parse(JSON.stringify(filter));},
        removeListener(fn){if(this.listener===fn){this.listener=null;this.filter=null;}},
        async fire(e){if(this.listener&&this.filter.tabId===e.tabId&&this.filter.types.includes(e.type)&&e.url.startsWith(this.filter.urls[0].slice(0,-1)))await this.listener(e);}
    });
    const webRequest={onBeforeRequest:event(),onCompleted:event(),onBeforeRedirect:event(),onErrorOccurred:event()};
    const browser={webRequest,permissions:{
        getAll:async()=>{if(failCleanup)throw Error('synthetic denial');return {permissions:[...permissions],origins:[...origins]};},
        remove:async detail=>{removals.push(JSON.parse(JSON.stringify(detail)));
            permissions=permissions.filter(p=>!detail.permissions.includes(p));
            origins=origins.filter(o=>!detail.origins.includes(o));return true;}
    },runtime:{connectNative:name=>{assert.equal(name,'favorite_method_proof');assert.match(name,/^[A-Za-z0-9_]+(?:\.[A-Za-z0-9_]+)*$/);return port;}}};
    vm.runInNewContext(source,{browser,URL,TextEncoder,Uint8Array,crypto:crypto.webcrypto,
        setTimeout:(fn,ms)=>{timers.set(++counter,fn);return counter;},clearTimeout:id=>timers.delete(id)});
    const grant=(...hosts)=>{permissions.push('webRequest');origins=hosts;};
    const arm=async()=>{message({kind:'arm',nonce,tab:9,origin});await settle();};
    const send=async(k)=>{message(k);await settle();};
    const active=()=>Object.values(webRequest).filter(e=>e.listener);
    const fire=async(name,over={})=>webRequest[name].fire({tabId:9,frameId:0,type:'main_frame',requestId:'1',method:'GET',url,statusCode:200,...over});
    return {posts,removals,grant,arm,send,fire,active,disconnect:()=>disconnect(),
        timeout:async()=>{for(const fn of [...timers.values()])fn();await settle();}};
}
(async()=>{
  let unavailable=fixture(true);await settle();
  assert.deepEqual(unavailable.posts,[{kind:'unavailable'}]);
  assert.equal(unavailable.active().length,0);
  await unavailable.arm();assert.equal(unavailable.active().length,0);
  let t=fixture();await settle();
  assert.deepEqual(t.posts,[{kind:'ready'}]);assert.equal(t.active().length,0);
  assert.deepEqual(t.removals,[{permissions:['webRequest'],origins:['https://old.example.org/*']}]);
  await t.arm();assert.deepEqual(t.posts.at(-1),{kind:'arm-unavailable',nonce});assert.equal(t.active().length,0);
  t.grant(origin+'*');await t.arm();assert.deepEqual(t.posts.at(-1),{kind:'armed',nonce,tab:9});
  assert.equal(t.active().length,4);for(let e of t.active())assert.deepEqual(e.filter,{urls:[origin+'*'],types:['main_frame'],tabId:9});
  await t.fire('onBeforeRequest',{tabId:10});await t.fire('onBeforeRequest',{type:'sub_frame'});await t.fire('onBeforeRequest',{url:'https://other.example.org/page'});
  await t.fire('onBeforeRequest');await t.fire('onCompleted');
  assert.deepEqual(t.posts.at(-1),{kind:'verified-get',nonce,tab:9,digest:crypto.createHash('sha256').update(nonce+'\0'+url).digest('hex')});
  assert.equal(t.active().length,0);assert.ok(!JSON.stringify(t.posts).includes(url));
  await t.send({kind:'clear'});assert.deepEqual(t.posts.at(-1),{kind:'cleared',ok:true});assert.equal(t.active().length,0);
  for(const reason of ['post','redirect','duplicate','error','query','timeout','bad-status','no-first','disarm']){
    t=fixture();await settle();t.grant(origin+'*');await t.arm();
    if(reason==='post')await t.fire('onBeforeRequest',{method:'POST'});
    else if(reason==='query')await t.fire('onBeforeRequest',{url:url+'?token=synthetic'});
    else if(reason==='no-first')await t.fire('onCompleted');
    else {await t.fire('onBeforeRequest');if(reason==='redirect')await t.fire('onBeforeRedirect');
      if(reason==='duplicate')await t.fire('onBeforeRequest',{requestId:'2'});
      if(reason==='error')await t.fire('onErrorOccurred');
      if(reason==='timeout')await t.timeout();
      if(reason==='bad-status')await t.fire('onCompleted',{statusCode:302});
      if(reason==='disarm')await t.send({kind:'disarm'});}
    await t.fire('onCompleted');
    assert.ok(!t.posts.some(x=>x.kind==='verified-get'),reason);assert.equal(t.active().length,0,reason);
    assert.ok(!JSON.stringify(t.posts).includes('synthetic'),reason);
  }
  t=fixture();await settle();t.grant(origin+'*','https://other.example.org/*');await t.arm();
  assert.equal(t.active().length,0,'unexpected second origin fails closed');
  t=fixture();await settle();t.grant(origin+'*');await t.arm();await t.fire('onBeforeRequest');
  t.disconnect();assert.equal(t.active().length,0);await t.timeout();
  assert.ok(!t.posts.some(x=>x.kind==='verified-get'));
  console.log('PASS: startup cleanup, permission denial/exact origin, main-frame active tab filter, salted exact GET proof, redirect/POST/duplicate/error/timeout/stale rejection, revoke/disconnect; no URL in receipts.');
})().catch(err=>{console.error(err);process.exitCode=1;});
