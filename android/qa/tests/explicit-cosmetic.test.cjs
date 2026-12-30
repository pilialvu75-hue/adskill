'use strict';
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const root = path.join(__dirname,'../../app/src/directArm64Assets/explicit-cosmetic');
const get = (name,i) => process.argv[i] || fs.readFileSync(path.join(root,name),'utf8');
const manifest = JSON.parse(get('manifest.json',2));
const source = get('action.js',3);
const picker = get('picker.js',4);
assert.deepEqual(manifest.permissions,['activeTab','scripting']);
for (const key of ['host_permissions','optional_host_permissions','content_scripts','externally_connectable','web_accessible_resources'])
  assert.ok(!(key in manifest),key);

const defaults = {active:true,id:3,url:'https://publisher.example.test/article'};
let action;
const injections = [];
vm.runInNewContext(source,{URL,browser:{
  action:{onClicked:{addListener:fn=>action=fn}},
  scripting:{executeScript:async data=>injections.push(JSON.stringify(data))}
}});

function fake(vendorHost = 'publisher.example.test', language = 'en') {
  const events = {}, docEvents = {};
  const mk = (tag) => {
    const styles = {}, handlers = {};
    return {tag,styles,children:[],textContent:'',id:'',className:'',isConnected:true,
      style:{setProperty:(name,value,priority)=>styles[name]=[value,priority],
             getPropertyValue:name=>styles[name]?.[0]||'',getPropertyPriority:name=>styles[name]?.[1]||'',
             removeProperty:name=>delete styles[name]},
      append(...items){this.children.push(...items);},
      replaceChildren(...items){this.children=items;},
      attachShadow(){return this.shadow=mk('shadow');},
      setAttribute(){}, focus(){this.focused=true;}, addEventListener(name,fn){handlers[name]=fn;},
      click(trusted=true){handlers.click({isTrusted:trusted,stopImmediatePropagation(){}});},
      remove(){this.isConnected=false;}
    };
  };
  const doc = {body:mk('body'),documentElement:mk('html'),visibilityState:'visible',
    createElement:mk,addEventListener:(name,fn)=>docEvents[name]=fn,removeEventListener:name=>delete docEvents[name]};
  const ad=mk('aside'), consent=mk('aside'), player=mk('aside'), vendor=mk('div'), slot=mk('ins'), generic=mk('div');
  for(const node of [ad,consent,player,vendor,slot]){
    node.parentElement=doc.body;node.getAttribute=name=>name==='aria-label'?'Advertisement':null;
    node.hasAttribute=()=>false;node.matches=selector=>node.tag === 'aside' ? selector.startsWith('aside') :
      node.tag === 'ins' ? selector.includes('ins.pubadx-slot[data-zoneid]') :
      node.className === 'pubadx-adcash-sticky' ? selector.includes('div.pubadx-adcash-sticky') :
      selector.includes('pax3wrap-');
    node.getBoundingClientRect=()=>({x:10,y:440,top:440,left:10,bottom:540,right:260,width:250,height:100});
  }
  generic.parentElement=doc.body;
  generic.adLabel='Advertisement'; generic.isMarked=true;
  generic.getAttribute=name=>name==='aria-label'?generic.adLabel:null;
  generic.hasAttribute=name=>name==='data-ad-slot' && generic.isMarked;
  generic.matches=selector=>generic.isMarked && selector.includes(generic.tag+'[data-ad-slot][aria-label]');
  generic.querySelector=()=>null;
  generic.getBoundingClientRect=ad.getBoundingClientRect;
  ad.querySelector=()=>null;
  vendor.className='pubadx-adcash-sticky';vendor.querySelector=()=>null;
  slot.querySelector=()=>null; slot.zone=''; slot.getAttribute=name=>name==='data-zoneid'?slot.zone:null;
  consent.textContent='Cookie choices'; consent.querySelector=()=>null;
  player.querySelector=()=>mk('video');
  doc.querySelectorAll=()=>[ad,consent,player,vendor,slot];
  const w={}; w.top=w;
  const site={href:'https://'+vendorHost+'/article',hostname:vendorHost};
  const context=vm.createContext({window:w,document:doc,navigator:{language},location:site,
    innerWidth:360,innerHeight:640, getComputedStyle:node=>({display:node.style.getPropertyValue('display')||'block',position:'fixed',
      visibility:node.style.getPropertyValue('visibility')||'visible'}),
    console
  });
  w.addEventListener=(name,fn)=>events[name]=fn;
  w.removeEventListener=name=>delete events[name];
  const run=()=>vm.runInContext(picker,context);
  const buttons=()=>doc.body.children.at(-1).shadow.children[1].children.filter(x=>x.tag==='button');
  return {ad,vendor,slot,consent,player,generic,run,site,buttons,events,docEvents,doc};
}

(async()=>{
  for (const override of [{active:false},{id:null},{incognito:true},
      {url:'http://publisher.example.test/article'},{url:'https://publisher.example.test:444/article'},
      {url:'https://publisher.example.test/login'},{url:'https://publisher.example.test/?token=xyz'},
      {url:'https://aivexus.pages.dev/'},{url:'https://sample.onion/'},{url:'https://127.0.0.1/'}])
    await action({...defaults,...override});
  assert.equal(injections.length,0);
  await action(defaults);
  assert.deepEqual(injections.map(x=>JSON.parse(x)),[{target:{tabId:3,frameIds:[0]},files:['picker.js']}]);
  const feedback = t => t.doc.body.children.at(-1).shadow.children[1].children[0].textContent;
  let t=fake(); t.run();
  const host=t.doc.body.children.at(-1);
  assert.deepEqual(host.styles.position,['fixed','important']);
  assert.deepEqual(host.styles['pointer-events'],['none','important']);
  assert.equal(t.buttons()[0].focused,true,'initial choice obtains focus for accessibility');
  assert.equal(t.buttons().length,2,'only the benign marked panel and Cancel');
  t.buttons()[0].click(); assert.equal(t.ad.style.getPropertyValue('display'),'');
  t.buttons()[0].click(false); assert.equal(t.ad.style.getPropertyValue('display'),'');
  t.buttons()[0].click(); assert.equal(t.ad.style.getPropertyValue('display'),'none');
  for (const protectedNode of [t.consent,t.player]) {
    assert.equal(protectedNode.style.getPropertyValue('display'),'');
    assert.equal(protectedNode.style.getPropertyValue('visibility'),'');
  }
  t.run(); assert.equal(t.ad.style.getPropertyValue('display'),'','second browser action undoes');
  // CSS2.2 §11.2: explicitly visible descendants survive ancestor visibility:hidden.
  // Remove only the confirmed fixed panel's boxes; preserve unrelated inline styles.
  t=fake();t.ad.style.setProperty('display','grid','important');
  t.ad.style.setProperty('visibility','visible','important');
  t.run();t.buttons()[0].click();t.buttons()[0].click();
  assert.equal(t.ad.style.getPropertyValue('display'),'none');
  assert.equal(t.ad.style.getPropertyPriority('display'),'important');
  assert.equal(t.ad.style.getPropertyValue('visibility'),'visible');
  assert.equal(t.ad.style.getPropertyPriority('visibility'),'important');
  t.buttons()[0].click();
  assert.equal(t.ad.style.getPropertyValue('display'),'grid');
  assert.equal(t.ad.style.getPropertyPriority('display'),'important');
  t=fake();t.run();t.buttons()[0].click();t.buttons()[0].click();
  t.ad.style.setProperty('display','block','important');t.buttons()[0].click();
  assert.equal(t.ad.style.getPropertyValue('display'),'block','page-owned replacement display not overwritten');
  t=fake();t.run();t.ad.isConnected=false;t.buttons()[0].click();
  assert.match(feedback(t),/No panel was hidden/);
  assert.deepEqual(t.buttons().map(b=>b.textContent),['Cancel']);
  t=fake();t.run();t.buttons()[0].click();
  assert.equal(t.doc.body.children.at(-1).shadow.children[0].style.display,'block');
  t.ad.getBoundingClientRect=()=>({x:10,y:463,top:463,left:10,bottom:563,right:260,width:250,height:100});
  t.buttons()[0].click();
  assert.match(feedback(t),/The panel changed/);
  assert.equal(t.ad.style.getPropertyValue('display'),'','moving panel not hidden');
  assert.equal(t.doc.body.children.at(-1).shadow.children[0].style.display,'none');
  assert.deepEqual(t.buttons().map(b=>b.textContent),['Panel 1','Cancel']);
  t.buttons()[0].click();t.buttons()[0].click();
  assert.equal(t.ad.style.getPropertyValue('display'),'none','new preview explicitly confirmed');
  t.buttons()[0].click();
  assert.equal(t.ad.style.getPropertyValue('display'),'','undo remains available');
  t=fake(); t.run();t.buttons()[0].click();t.site.href+='?next=1';t.buttons()[0].click();
  assert.equal(t.ad.style.getPropertyValue('display'),'','stale URL');
  t=fake(); t.run();t.buttons()[0].click();t.buttons()[0].click();t.events.pagehide();
  assert.equal(t.ad.style.getPropertyValue('display'),'','pagehide restores before BFCache');
  // A tab may become hidden before a subsequent pagehide. Closing only the
  // picker UI must not remove the confirmed document's restoration hook.
  t=fake();t.ad.style.setProperty('display','grid','important');
  t.run();t.buttons()[0].click();t.buttons()[0].click();
  t.doc.visibilityState='hidden';t.docEvents.visibilitychange();
  assert.equal(t.ad.style.getPropertyValue('display'),'none','confirmed point remains in its document');
  assert.equal(typeof t.events.pagehide,'function','background UI close retains pagehide restore');
  t.events.pagehide();
  assert.equal(t.ad.style.getPropertyValue('display'),'grid');
  assert.equal(t.ad.style.getPropertyPriority('display'),'important');
  assert.equal(t.events.pagehide,undefined,'restoration removes the hook');
  assert.equal(t.docEvents.visibilitychange,undefined,'inactive UI listener cleaned up');
  t=fake();t.run();t.buttons()[0].click();t.buttons()[0].click();
  t.doc.visibilityState='hidden';t.docEvents.visibilitychange();
  t.doc.visibilityState='visible';t.run(); // native toolbar again, existing in-document undo
  assert.equal(t.ad.style.getPropertyValue('display'),'');
  assert.equal(t.events.pagehide,undefined);
  assert.equal(t.docEvents.visibilitychange,undefined);
  t=fake();t.run();t.buttons()[0].click();t.buttons()[0].click();
  t.ad.style.setProperty('display','grid','important'); // page-owned replacement
  t.doc.visibilityState='hidden';t.docEvents.visibilitychange();t.events.pagehide();
  assert.equal(t.ad.style.getPropertyValue('display'),'grid','page-owned replacement preserved');
  assert.equal(t.ad.style.getPropertyPriority('display'),'important');
  assert.equal(t.events.pagehide,undefined);
  t=fake();t.run();t.doc.visibilityState='hidden';t.docEvents.visibilitychange();
  assert.equal(t.events.pagehide,undefined,'unconfirmed picker does not retain permission/lifecycle hook');
  assert.equal(t.docEvents.visibilitychange,undefined);
  t=fake('www.manhuaplus.com'); t.run();
  assert.equal(t.buttons().length,3,'exact legacy vendor panel appears on known host only');
  t.buttons()[1].click(); t.buttons()[0].click();
  assert.equal(t.vendor.style.getPropertyValue('display'),'none');
  t.buttons()[0].click();
  assert.equal(t.vendor.style.getPropertyValue('display'),'');
  t=fake('manhuaplus.com'); t.vendor.querySelector=()=>({tag:'iframe'}); t.run();
  assert.equal(t.buttons().length,2,'iframe remains ineligible even on known host');
  t=fake('manhuaplus.com'); t.vendor.textContent='Cookie choices'; t.run();
  assert.equal(t.buttons().length,2,'consent remains ineligible even on known host');
  t=fake('manhuaplus.com'); t.slot.zone='123456'; t.run();
  assert.equal(t.buttons().length,4,'marked INS is selected only on this exact host');
  t=fake(); t.slot.zone='123456'; t.run();
  assert.equal(t.buttons().length,2,'marked INS is rejected on other hosts');
  t=fake('manhuaplus.com'); t.vendor.className='pax3wrap-ab31';
  t.vendor.classList=['pax3wrap-ab31']; t.run();
  assert.equal(t.buttons().length,3,'exact Classic wrapper class is selected');
  t.buttons()[1].click(); t.buttons()[0].click();
  assert.equal(t.vendor.style.getPropertyValue('display'),'none');
  t.buttons()[0].click(); assert.equal(t.vendor.style.getPropertyValue('display'),'');
  t=fake('manhuaplus.com'); t.vendor.className='pax3wrap-invalid!';
  t.vendor.classList=['pax3wrap-invalid!']; t.run();
  assert.equal(t.buttons().length,2,'wrapper name must match whole token');
  t=fake('manhuaplus.com'); t.vendor.className='pax3wrap-ab31';
  t.vendor.classList=['pax3wrap-ab31']; t.vendor.querySelector=()=>({tag:'iframe'}); t.run();
  assert.equal(t.buttons().length,2,'wrapper containing iframe is still rejected');
  for (const [tag, site] of [['div', 'one.example.test'], ['section', 'two.example.test']]) {
    t=fake(site); t.generic.tag=tag; t.doc.querySelectorAll=()=>[t.generic]; t.run();
    assert.deepEqual(t.buttons().map(b=>b.textContent),['Panel 1','Cancel'],tag+' with exact ad evidence');
    t.buttons()[0].click(); assert.equal(t.generic.style.getPropertyValue('display'),'');
    t.buttons()[0].click(); assert.equal(t.generic.style.getPropertyValue('display'),'none');
    t.buttons()[0].click(); assert.equal(t.generic.style.getPropertyValue('display'),'');
  }
  for (const conflict of [
      n=>{n.isMarked=false;},
      n=>{n.adLabel='Article tools';},
      n=>{n.textContent='Cookie choices';},
      n=>{n.querySelector=()=>({tag:'iframe'});},
      n=>{n.querySelector=()=>({tag:'form'});},
      n=>{n.parentElement={tag:'main'};}
  ]) {
    t=fake(); conflict(t.generic); t.doc.querySelectorAll=()=>[t.generic]; t.run();
    assert.deepEqual(t.buttons().map(b=>b.textContent),['Cancel'],'missing evidence or sensitive container');
  }
  t=fake(); t.doc.querySelectorAll=()=>Array(26).fill(t.consent).concat(t.ad); t.run();
  assert.deepEqual(t.buttons().map(b=>b.textContent),['Panel 1','Cancel'],'invalid early matches do not consume result budget');
  t=fake(); t.doc.querySelectorAll=()=>Array(96).fill(t.consent).concat(t.ad); t.run();
  assert.deepEqual(t.buttons().map(b=>b.textContent),['Cancel'],'scan budget is bounded');
  t=fake(); t.doc.querySelectorAll=()=>Array(12).fill(t.ad); t.run();
  assert.equal(t.buttons().length,5,'four visible choices and Cancel');
  // Reproduce the generic false negative without a live website: a marked fixed
  // banner mounted inside a single neutral body-child portal.
  function portal(t, attrs = {}) {
    return {tagName:'DIV', parentElement:t.doc.body, id:'advert-portal', className:'',
      matches:()=>false, hasAttribute:name=>Object.hasOwn(attrs,name)};
  }
  for (const [site,tag] of [['one.example.test','div'],['two.example.test','section']]) {
    t=fake(site); t.generic.tag=tag; const wrapper=portal(t);
    t.generic.parentElement=wrapper; t.doc.querySelectorAll=()=>[t.generic]; t.run();
    assert.deepEqual(t.buttons().map(b=>b.textContent),['Panel 1','Cancel'],
      'doubly marked fixed panel in a single neutral portal');
    t.buttons()[0].click(); assert.equal(t.generic.style.getPropertyValue('display'),'','preview only');
    t.buttons()[0].click(false); assert.equal(t.generic.style.getPropertyValue('display'),'','untrusted confirmation denied');
    t.buttons()[0].click(); assert.equal(t.generic.style.getPropertyValue('display'),'none');
    assert.equal(t.player.style.getPropertyValue('display'),'','other page element unchanged');
    t.buttons()[0].click(); assert.equal(t.generic.style.getPropertyValue('display'),'','restore');
  }
  // Deny deeper containers, semantic or editable wrappers, sensitive ancestors
  // and descendants, and missing evidence. These are not new hide rules.
  for (const conflict of [
    (node,p)=>{p.tagName='MAIN';},
    (node,p)=>{p.parentElement={tagName:'DIV'};},
    (node,p)=>{p.matches=()=>true;},
    (node,p)=>{p.hasAttribute=name=>name==='role';},
    (node,p)=>{p.hasAttribute=name=>name==='aria-label';},
    (node,p)=>{p.hasAttribute=name=>name==='contenteditable';},
    (node,p)=>{p.hasAttribute=name=>name==='aria-modal';},
    (node,p)=>{p.hasAttribute=name=>name==='hidden';},
    (node,p)=>{p.id='checkout-portal';},
    (node,p)=>{node.adLabel='Article tools';},
    (node,p)=>{node.isMarked=false;},
    (node,p)=>{node.querySelector=()=>({tag:'iframe'});},
    (node,p)=>{node.querySelector=selector=>selector.includes('nav,header')?({tag:'nav'}):null;},
    (node,p)=>{const match=node.matches;node.matches=selector=>selector==='[role],[contenteditable],[tabindex]'||match(selector);}
  ]) {
    t=fake(); const wrapper=portal(t); t.generic.parentElement=wrapper;
    conflict(t.generic,wrapper); t.doc.querySelectorAll=()=>[t.generic]; t.run();
    assert.deepEqual(t.buttons().map(b=>b.textContent),['Cancel'],'nested sensitive or weak evidence denied');
  }
  t=fake();const neutral=portal(t);t.ad.parentElement=neutral;t.doc.querySelectorAll=()=>[t.ad];t.run();
  assert.deepEqual(t.buttons().map(b=>b.textContent),['Cancel'],'nested aside with only one marker remains denied');
  t=fake();t.generic.parentElement=portal(t);t.doc.querySelectorAll=()=>[t.generic];t.run();
  t.buttons()[0].click();t.generic.parentElement.hasAttribute=name=>name==='role';t.buttons()[0].click();
  assert.equal(t.generic.style.getPropertyValue('display'),'','portal revalidated before hide');
  assert.match(feedback(t),/No panel was hidden/);
  // Explicit local no-candidate feedback: count only guard outcomes already
  // inspected, never raw page text, identifiers, URL or unbounded DOM.
  t=fake(); t.doc.querySelectorAll=()=>[]; t.run();
  assert.match(feedback(t),/No recognizable advertising markers/);
  assert.deepEqual(t.buttons().map(b=>b.textContent),['Cancel']);
  for (const [modify,reason] of [
    [n=>{n.parentElement={tagName:'MAIN'};},'ineligible placement'],
    [n=>{n.textContent='Cookie choices PRIVATE_FIXTURE_TOKEN';},'protected content'],
    [n=>{n.adLabel='Article tools';},'insufficient markers'],
    [n=>{n.getBoundingClientRect=()=>({x:0,y:0,top:0,left:0,width:20,height:10,right:20,bottom:10});},'size or visibility'],
    [n=>{n.isConnected=false;},'changed candidates']
  ]) {
    t=fake(); modify(t.generic); t.doc.querySelectorAll=()=>[t.generic]; t.run();
    assert.ok(feedback(t).includes('Candidates checked: 1.'));
    assert.ok(feedback(t).includes(reason+': 1'));
    assert.ok(!feedback(t).includes('PRIVATE_FIXTURE_TOKEN'));
    assert.ok(!feedback(t).includes(t.site.href));
    assert.deepEqual(t.buttons().map(b=>b.textContent),['Cancel']);
    assert.equal(t.generic.style.getPropertyValue('display'),'');
  }
  t=fake(); t.doc.querySelectorAll=()=>Array(96).fill(t.consent).concat(t.ad); t.run();
  assert.match(feedback(t),/Candidates checked: 96/);
  assert.match(feedback(t),/protected content: 96/);
  assert.match(feedback(t),/96-candidate limit reached/);
  assert.equal(t.ad.style.getPropertyValue('display'),'');
  t=fake(); t.doc.querySelectorAll=()=>[t.ad]; t.run();
  assert.equal(feedback(t),'Recognized advertising panels','no diagnostic text when a valid candidate exists');
  for (const [language,expected] of [
    ['it','Nessun marcatore pubblicitario riconoscibile.'],
    ['fr','Aucun marqueur publicitaire reconnaissable.'],
    ['es','Ningún marcador publicitario reconocible.']
  ]) {
    t=fake('publisher.example.test',language); t.doc.querySelectorAll=()=>[]; t.run();
    assert.ok(feedback(t).includes(expected));
    assert.equal(t.buttons().length,1);
  }
  console.log('PASS: bounded empty-picker reasons, local count-only feedback, protected content and hide gates unchanged, four languages.');
  console.log('PASS: neutral single portal on two unrelated hosts, 15 rejected nested weak/sensitive cases, stale portal, trusted confirmation and undo.');
  console.log('PASS: exact fixed subtree display suppression, prior inline style/priority restored, page-owned replacement preserved.');
  console.log('PASS: confirmed background picker UI close retains pagehide restoration; undo, stale page-owned style and inactive cleanup preserved.');
  console.log('PASS: document-only opt-in, private and sensitive navigation denial, preview, trusted confirmation, undo, stale page, and protected fixtures.');
})().catch(err=>{console.error(err);process.exitCode=1;});
