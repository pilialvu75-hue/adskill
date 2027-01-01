'use strict';
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const crypto = require('node:crypto');
const root = path.join(__dirname,'../../app/src/directArm64Assets/explicit-cosmetic');
const get = (name,i) => process.argv[i] || fs.readFileSync(path.join(root,name),'utf8');
const manifest = JSON.parse(get('manifest.json',2));
const source = get('action.js',3);
const picker = get('picker.js',4);
assert.deepEqual(manifest.permissions,['activeTab','scripting']);
for (const key of ['host_permissions','optional_host_permissions','content_scripts','externally_connectable','web_accessible_resources'])
  assert.ok(!(key in manifest),key);

const defaults = {active:true,id:3,url:'https://publisher.example.test/article'};
let action, messageHandler, tabRemoved;
const injections = [];
vm.runInNewContext(source,{URL,browser:{
  action:{onClicked:{addListener:fn=>action=fn}},
  runtime:{onMessage:{addListener:fn=>messageHandler=fn}},
  tabs:{onRemoved:{addListener:fn=>tabRemoved=fn}},
  scripting:{executeScript:async data=>injections.push(JSON.stringify(data))}
}});

function fake(vendorHost = 'publisher.example.test', language = 'en', tabId = null, memorySend = null) {
  const events = {}, docEvents = {}, eventLists = {}, docEventLists = {};
  const register = (target, lists, name, fn) => {
    (lists[name] ||= new Set()).add(fn);
    target[name]=()=>[...(lists[name]||[])].forEach(handler=>handler());
  };
  const unregister = (target, lists, name, fn) => {
    lists[name]?.delete(fn);
    if (!lists[name]?.size) { delete target[name]; delete lists[name]; }
  };
  let mutation=null, timer=null, interval=null, disconnected=0;
  const mk = (tag) => {
    const styles = {}, handlers = {};
    return {tag,styles,children:[],textContent:'',id:'',className:'',isConnected:true,
      style:{setProperty:(name,value,priority)=>styles[name]=[value,priority],
             getPropertyValue:name=>styles[name]?.[0]||'',getPropertyPriority:name=>styles[name]?.[1]||'',
             removeProperty:name=>delete styles[name],get cssText(){return JSON.stringify(styles);}},
      append(...items){this.children.push(...items);},
      replaceChildren(...items){this.children=items;},
      attachShadow(){return this.shadow=mk('shadow');},
      setAttribute(){}, focus(){this.focused=true;}, addEventListener(name,fn){handlers[name]=fn;},
      click(trusted=true){handlers.click({isTrusted:trusted,stopImmediatePropagation(){}});},
      remove(){this.isConnected=false;}
    };
  };
  const doc = {body:mk('body'),documentElement:mk('html'),visibilityState:'visible',
    createElement:mk,addEventListener:(name,fn)=>register(docEvents,docEventLists,name,fn),removeEventListener:(name,fn)=>unregister(docEvents,docEventLists,name,fn)};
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
    innerWidth:360,innerHeight:640, getComputedStyle:node=>({display:node.style.getPropertyValue('display')||'block',position:node.pos||'fixed',
      visibility:node.style.getPropertyValue('visibility')||'visible',pointerEvents:node.pointer||'auto'}),
    MutationObserver: class { constructor(cb){ mutation=cb; } observe(){} disconnect(){ disconnected++; } },
    setTimeout:cb=>(timer=cb,1), clearTimeout:()=>timer=null,
    setInterval:cb=>(interval=cb,1), clearInterval:()=>interval=null,
    console
  });
  if (tabId !== null) context.crypto={randomUUID:()=>crypto.randomUUID()};
  if (tabId !== null) context.browser={runtime:{sendMessage:message=>{
    const sender={frameId:0,url:site.href,tab:{id:tabId,url:site.href,active:true,incognito:false}};
    return memorySend ? memorySend(message,sender) : messageHandler(message,sender);
  }}};
  w.addEventListener=(name,fn)=>register(events,eventLists,name,fn);
  w.removeEventListener=(name,fn)=>unregister(events,eventLists,name,fn);
  const run=()=>vm.runInContext(picker,context);
  const buttons=()=>doc.body.children.at(-1).shadow.children[1].children.filter(x=>x.tag==='button');
  return {ad,vendor,slot,consent,player,generic,run,site,buttons,events,docEvents,doc,
    mutate(){mutation?.();if(timer){const fn=timer;timer=null;fn();}},
    routeTick(){interval?.();}, get disconnected(){return disconnected;},
    get scheduled(){return !!interval||!!timer;}};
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

  // Inert fixture of the independently observed vendor SafeFrame shell.
  // No external renderer, frame navigation, page click or script execution.
  function exactSticky(t, zone='123456') {
    function elem(tagName, className='', attrs={}, pos='static', pointer='auto') {
      const styles={};
      const n={tagName,className,id:'',attrs,pos,pointer,isConnected:true,nodeType:1,textContent:'',
        children:[],childNodes:[],parentElement:null,
        style:{setProperty:(name,value,priority)=>styles[name]=[value,priority],
          getPropertyValue:name=>styles[name]?.[0]||'',getPropertyPriority:name=>styles[name]?.[1]||'',
          removeProperty:name=>delete styles[name],get cssText(){return JSON.stringify(styles);}},
        getAttribute:name=>Object.hasOwn(attrs,name)?attrs[name]:null,
        hasAttribute:name=>Object.hasOwn(attrs,name),
        classList:Object.assign(className.split(' ').filter(Boolean),{contains(k){return this.includes(k);}}),
        append(...children){this.children.push(...children); this.childNodes.push(...children); children.forEach(c=>c.parentElement=this);},
        matches(selector){
          return (tagName==='DIV'&&className.includes('pubadx-adcash-sticky')&&selector.includes('div.pubadx-adcash-sticky'))||
            (tagName==='INS'&&className==='pubadx-slot'&&selector.includes('ins.pubadx-slot[data-zoneid]'));
        },
        querySelector(selector){
          if (selector.includes('iframe') && (this.children.some(c=>c.tagName==='IFRAME') ||
              this.children.some(c=>c.querySelector?.(selector)))) return frame;
          return null;
        }
      };
      return n;
    }
    const slot=elem('INS','pubadx-slot',{'data-zoneid':zone});
    slot.parentElement=t.doc.body;
    const offer=elem('DIV','pubadx-offer');
    const shell=elem('DIV','pubadx-adcash-sticky stky-a-2',{},'fixed','none');
    const wrap=elem('DIV','',{},'relative','auto');
    const frame=elem('IFRAME','',{src:'https://sf.diveinthebluesky.biz/sf.html',
      sandbox:'allow-scripts allow-same-origin allow-popups allow-popups-to-escape-sandbox allow-top-navigation-by-user-activation'});
    const close=elem('BUTTON','pubadx-adcash-sticky-close',{type:'button','aria-label':'Close'},'absolute','auto');
    close.textContent='×';
    const rect=(x,y,width,height)=>({x,y,left:x,top:y,width,height,right:x+width,bottom:y+height});
    shell.getBoundingClientRect=()=>rect(0,320,360,320); // disallowed broad envelope area
    wrap.getBoundingClientRect=()=>rect(30,420,300,200);
    frame.getBoundingClientRect=wrap.getBoundingClientRect;
    close.getBoundingClientRect=()=>rect(308,398,22,22);
    slot.append(offer);offer.append(shell);shell.append(wrap);wrap.append(frame,close);
    return {slot,offer,shell,wrap,frame,close,rect};
  }
  function stickyPage(host='manhuaplus.com',tabId=null,memorySend=null) {
    const t=fake(host,'en',tabId,memorySend); let items=[];
    t.doc.querySelectorAll=s=>s==='div.pubadx-adcash-sticky'?
      items.filter(x=>x.shell.isConnected).map(x=>x.shell):
      s==='ins.pubadx-slot[data-zoneid]'?items.filter(x=>x.slot.isConnected).map(x=>x.slot):
      items.flatMap(x=>[x.slot,x.shell]).filter(x=>x.isConnected);
    const add=(zone)=>{const x=exactSticky(t,zone);items.push(x);return x;};
    const remove=x=>{x.slot.isConnected=x.shell.isConnected=false;};
    function hide(x) {
      t.run();assert.deepEqual(t.buttons().map(b=>b.textContent),['Panel 1','Cancel']);
      const original=x.shell.style.getPropertyValue('display');
      t.buttons()[0].click(); assert.equal(x.shell.style.getPropertyValue('display'),original,'preview only');
      t.buttons()[0].click(false); assert.equal(x.shell.style.getPropertyValue('display'),original,'synthetic confirm denied');
      t.buttons()[0].click();assert.equal(x.shell.style.getPropertyValue('display'),'none');
      assert.equal(x.frame.style.getPropertyValue('display'),'','frame not edited');
      assert.equal(x.close.style.getPropertyValue('display'),'','close control not invoked/edited');
    }
    return {t,add,remove,hide};
  }
  let page=stickyPage(), old=page.add(); old.shell.style.setProperty('display','flex','');
  page.hide(old);
  old.shell.style.setProperty('display','grid','important');page.t.mutate();
  assert.equal(old.shell.style.getPropertyValue('display'),'none','same proven node reappears');
  page.remove(old);page.t.mutate();
  assert.equal(old.shell.style.getPropertyValue('display'),'grid','old page-owned display restored when detached');
  let fresh=page.add();page.t.mutate();
  assert.equal(fresh.shell.style.getPropertyValue('display'),'none','one exact replacement hidden after revalidation');
  page.t.run(); assert.equal(fresh.shell.style.getPropertyValue('display'),'','toolbar undo');
  assert.equal(page.t.scheduled,false);page.t.mutate();
  assert.equal(fresh.shell.style.getPropertyValue('display'),'','revocation stops further mutation action');

  page=stickyPage();old=page.add();page.hide(old);page.remove(old);
  fresh=page.add();fresh.frame.getBoundingClientRect=()=>fresh.rect(30,420,1,1);
  page.t.mutate();assert.equal(fresh.shell.style.getPropertyValue('display'),'','geometry initially unfit');
  fresh.frame.getBoundingClientRect=fresh.wrap.getBoundingClientRect;page.t.mutate();
  assert.equal(fresh.shell.style.getPropertyValue('display'),'none','replacement fit qualifies only after mutation');
  page.t.site.href+='/next';page.t.routeTick();
  assert.equal(fresh.shell.style.getPropertyValue('display'),'','same-document URL changed: restore');
  assert.equal(page.t.scheduled,false);

  page=stickyPage();old=page.add();page.hide(old);
  const duplicate=page.add();page.t.mutate();
  assert.equal(old.shell.style.getPropertyValue('display'),'','ambiguous same zone restores prior hide');
  assert.equal(duplicate.shell.style.getPropertyValue('display'),'','ambiguous duplicate never hidden');
  assert.equal(page.t.scheduled,false);

  for(const conflict of [
    x=>{x.frame.attrs.src='https://evil.example/frame';},
    x=>{x.frame.attrs.sandbox='allow-scripts';},
    x=>{x.frame.attrs.srcdoc='<div>Anything</div>';},
    x=>{x.offer.attrs.role='dialog';},
    x=>{x.wrap.children.push({tagName:'FORM'});},
    x=>{x.slot.parentElement={tagName:'MAIN'};},
    x=>{x.close.attrs['aria-label']='Open';},
  ]) {
    page=stickyPage();old=page.add();conflict(old);page.t.run();
    assert.deepEqual(page.t.buttons().map(b=>b.textContent),['Cancel'],'exact shape or protected content denied');
    assert.equal(old.shell.style.getPropertyValue('display'),'');
  }

  page=stickyPage();old=page.add();old.shell.style.setProperty('display','flex','');
  page.t.run();page.t.buttons()[0].click();old.frame.attrs.sandbox='allow-scripts';
  page.t.buttons()[0].click();assert.equal(old.shell.style.getPropertyValue('display'),'flex','stale frame changed after preview; no hide');
  assert.match(feedback(page.t),/No panel was hidden/);
  page=stickyPage();old=page.add();let wrongDuplicate=page.add();wrongDuplicate.frame.attrs.src='https://invalid.example/';
  page.t.run();assert.deepEqual(page.t.buttons().map(b=>b.textContent),['Cancel'],'initial malformed duplicate still ambiguous');

  page=stickyPage('notmanhuaplus.example'); old=page.add();page.t.run();
  assert.deepEqual(page.t.buttons().map(b=>b.textContent),['Cancel'],'other host not eligible');
  page=stickyPage();old=page.add();page.hide(old);
  old.frame.attrs.src='https://example.test/other';page.t.mutate();
  assert.equal(old.shell.style.getPropertyValue('display'),'','changed frame source restores old hidden shell');
  assert.equal(page.t.scheduled,false);

  for(const geometryChange of [
    x=>x.wrap.style.setProperty('width','95vw',''),
    x=>x.frame.attrs.width='9999',
    x=>x.slot.style.setProperty('height','1px',''),
    x=>x.offer.style.setProperty('transform','scale(5)',''),
  ]) {
    page=stickyPage();old=page.add();page.hide(old);geometryChange(old);page.t.mutate();
    assert.equal(old.shell.style.getPropertyValue('display'),'','changed hidden geometry proof restores');
    assert.equal(page.t.scheduled,false);
  }
  page=stickyPage();old=page.add();page.hide(old);page.t.events.resize();
  assert.equal(old.shell.style.getPropertyValue('display'),'','viewport resize revokes stale geometry');
  assert.equal(page.t.scheduled,false);

  page=stickyPage();old=page.add();page.hide(old);page.remove(old);
  fresh=page.add('987654');page.t.mutate();
  assert.equal(fresh.shell.style.getPropertyValue('display'),'','different zone not authorized');
  page.t.events.pagehide();assert.equal(page.t.scheduled,false);

  page=stickyPage();old=page.add();old.shell.style.setProperty('display','grid','important');page.hide(old);
  page.t.doc.visibilityState='hidden'; page.t.docEvents.visibilitychange();
  assert.equal(old.shell.style.getPropertyValue('display'),'none');
  page.t.events.pagehide();assert.equal(old.shell.style.getPropertyValue('display'),'grid');
  assert.equal(old.shell.style.getPropertyPriority('display'),'important');
  assert.equal(page.t.scheduled,false,'pagehide removes retention timers');
  console.log('PASS: exact known SafeFrame shell only, trusted confirm, same-page reappearance, replacement geometry, ambiguity, changed identity, undo, pagehide and URL revoke.');


  // Two distinct Gecko document worlds, same tab/origin. No reuse of an old
  // content script grant, only a new toolbar injection and a verified envelope.
  const settle=()=>new Promise(resolve=>setImmediate(resolve));
  const memoryTab=41, memoryUrl='https://manhuaplus.com/article';
  const senderFor=(id=memoryTab,url=memoryUrl,extra={})=>({
    frameId:0,url,tab:{id,url,active:true,incognito:false},...extra
  });
  const read=async (id=memoryTab,url=memoryUrl)=>(await messageHandler({type:'adskill-read-remembered'},senderFor(id,url)))?.key || null;
  let rememberedPage=stickyPage('manhuaplus.com',memoryTab), selected=rememberedPage.add();
  await action({...defaults,id:memoryTab,url:rememberedPage.t.site.href});
  rememberedPage.t.run();await settle();
  rememberedPage.t.buttons()[0].click();
  assert.deepEqual(rememberedPage.t.buttons().map(b=>b.textContent),
    ['Hide this panel','Cancel','Hide and remember (next ADS Kill tap)']);
  rememberedPage.t.buttons()[2].click(false);
  assert.equal(await read(),null,'synthetic remember cannot authorize memory');
  rememberedPage.t.buttons()[2].click();await settle();
  assert.equal(selected.shell.style.getPropertyValue('display'),'none');
  assert.equal(await read(),'123456:stky-a-2');
  assert.match(feedback(rememberedPage.t),/Panel remembered/);
  rememberedPage.t.events.pagehide();
  assert.equal(selected.shell.style.getPropertyValue('display'),'','leaving page restores original DOM');
  let next=stickyPage('manhuaplus.com',memoryTab), nextAd=next.add();
  next.t.site.href='https://manhuaplus.com/chapter-2';
  assert.equal(nextAd.shell.style.getPropertyValue('display'),'','no injection or automatic access on new document');
  await action({...defaults,id:memoryTab,url:next.t.site.href});
  next.t.run();await settle();
  assert.equal(nextAd.shell.style.getPropertyValue('display'),'none','fresh toolbar tap recalls exact eligible ad');
  assert.equal(nextAd.frame.style.getPropertyValue('display'),'','frame untouched');
  assert.equal(nextAd.close.style.getPropertyValue('display'),'','close handler not touched');
  next.t.run();await settle(); // fresh toolbar click triggers in-document Undo
  assert.equal(nextAd.shell.style.getPropertyValue('display'),'','undo restores');
  assert.equal(await read(),null,'undo also forgets the slot');
  next=stickyPage('manhuaplus.com',memoryTab);nextAd=next.add();
  next.t.site.href='https://manhuaplus.com/chapter-3';
  next.t.run();await settle();
  assert.equal(nextAd.shell.style.getPropertyValue('display'),'','forgotten record no longer acts');

  // Memory is strict, per-tab, exact origin, and does not broaden URL eligibility.
  const put=(key='123456:stky-a-2',sender=senderFor(),claim=crypto.randomUUID())=>messageHandler({type:'adskill-remember-explicit',key,claim},sender);
  assert.equal(await put('div.ad'),null);
  assert.equal(await put('123456:stky-a-2',senderFor(),'<invalid>'),null);
  assert.equal(await put('123456:stky-a-2',senderFor(memoryTab,memoryUrl,{tab:{id:memoryTab,url:'https://manhuaplus.com/other',active:true,incognito:false}})),null);
  assert.equal(await put('123456:stky-a-2',senderFor(memoryTab,memoryUrl,{tab:{id:memoryTab,url:memoryUrl,active:true,incognito:true}})),null);
  assert.equal(await put('123456:stky-a-2',senderFor(memoryTab,memoryUrl,{frameId:3})),null);
  assert.equal(await put('123456:stky-a-2',senderFor(memoryTab,'https://manhuaplus.com/login')),null);
  assert.equal(await put('123456:stky-a-2',senderFor(memoryTab,memoryUrl,{tab:{id:memoryTab,url:memoryUrl,active:false}})),null);
  assert.equal(await put(),true);
  assert.equal(await read(memoryTab+1),null);
  assert.equal(await read(memoryTab,'https://manhuaplus.com/checkout'),null);
  let bad=stickyPage('manhuaplus.com',memoryTab), badAd=bad.add('987654');
  bad.t.run();await settle();
  assert.equal(badAd.shell.style.getPropertyValue('display'),'','different zone remains visible');
  bad=stickyPage('manhuaplus.com',memoryTab);badAd=bad.add();
  badAd.frame.attrs.src='https://evil.example/frame';bad.t.run();await settle();
  assert.equal(badAd.shell.style.getPropertyValue('display'),'','changed source refuses remembered hide');
  bad=stickyPage('manhuaplus.com',memoryTab);badAd=bad.add();let badDup=bad.add();
  bad.t.run();await settle();
  assert.equal(badAd.shell.style.getPropertyValue('display'),'','ambiguous remembered slot refuses hide');
  assert.equal(badDup.shell.style.getPropertyValue('display'),'');
  bad=stickyPage('manhuaplus.com',memoryTab);badAd=bad.add();
  badAd.frame.getBoundingClientRect=()=>badAd.rect(30,420,1,1);
  bad.t.run();await settle();
  assert.equal(badAd.shell.style.getPropertyValue('display'),'','unfit geometry refuses remembered hide');
  const forget=bad.t.buttons().find(b=>b.textContent==='Forget remembered panel');
  assert.ok(forget,'unmatched memory offers an explicit forget control');
  forget.click();await settle();assert.equal(await read(),null);
  assert.equal(await put(),true);
  bad=stickyPage('www.manhuaplus.com',memoryTab);badAd=bad.add();
  await action({...defaults,id:memoryTab,url:bad.t.site.href});
  bad.t.run();await settle();
  assert.equal(badAd.shell.style.getPropertyValue('display'),'','host alias is a different origin');
  assert.equal(await read(),null);
  await action({...defaults,id:memoryTab,url:memoryUrl});assert.equal(await put(),true);tabRemoved(memoryTab);
  assert.equal(await read(),null,'closing tab clears process-local memory');
  assert.equal(await put(),null,'stale message without a fresh toolbar grant cannot create state');

  // A slow background write completing after the native Undo must not
  // re-authorize a forgotten slot.
  let finishWrite;
  const slow=(message,sender)=>message.type==='adskill-remember-explicit'?
    new Promise(resolve=>{finishWrite=async ()=>resolve(await messageHandler(message,sender));}):
    messageHandler(message,sender);
  rememberedPage=stickyPage('manhuaplus.com',memoryTab,slow);selected=rememberedPage.add();
  await action({...defaults,id:memoryTab,url:memoryUrl});rememberedPage.t.run();await settle();
  rememberedPage.t.buttons()[0].click();rememberedPage.t.buttons()[2].click();
  rememberedPage.t.run(); // Undo before write resolves
  await finishWrite();await settle();
  assert.equal(selected.shell.style.getPropertyValue('display'),'');
  assert.equal(await read(),null,'late remember completion cannot resurrect a rule');
  // A canceled old request must not overwrite a newer remembered rule, even
  // if it arrives after the new one. Its cleanup must not erase a newer claim.
  const retired=crypto.randomUUID(), newer=crypto.randomUUID();
  await messageHandler({type:'adskill-forget-explicit',key:'123456:stky-a-2',claim:retired},senderFor());
  assert.equal(await put('654321:stky-a-2',senderFor(),newer),true);
  assert.equal(await put('123456:stky-a-2',senderFor(),retired),null);
  await messageHandler({type:'adskill-forget-explicit',key:'123456:stky-a-2',claim:retired},senderFor());
  assert.equal(await read(),'654321:stky-a-2');
  tabRemoved(memoryTab);
  console.log('PASS: trusted opt-in, new document and explicit toolbar grant, exact origin/tab/slot, unsafe or ambiguous proof denied, undo and late write revocation.');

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
