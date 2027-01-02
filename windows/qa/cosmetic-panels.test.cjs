// Test the exact bundled script, with a closed synthetic DOM. No network.
const assert=require('node:assert/strict');
const fs=require('node:fs'),path=require('node:path'),vm=require('node:vm');
const source=fs.readFileSync(path.join(__dirname,'../AdsKill.Windows/BrowserCosmeticPanels.js'),'utf8');
class Style {
  constructor(values={}){this.values={...values};this.prior={};}
  getPropertyValue(k){return this.values[k]||'';}
  getPropertyPriority(k){return this.prior[k]||'';}
  setProperty(k,v,p=''){this.values[k]=v;this.prior[k]=p;}
  removeProperty(k){delete this.values[k];delete this.prior[k];}
}
class Node {
  constructor(tag,attrs={},css={},rect={left:0,top:500,right:300,bottom:580,width:300,height:80}){
    this.tagName=tag.toUpperCase();this.localName=tag.toLowerCase();this.namespaceURI=['svg','path','line'].includes(this.localName)?'http://www.w3.org/2000/svg':'http://www.w3.org/1999/xhtml';this.attrs=attrs;this.id=attrs.id||'';this.className=attrs.class||'';
    this.style=new Style();this.css={position:'fixed',display:'block',visibility:'visible',opacity:'1',...css};
    this.rect=rect;this.children=[];this.parentElement=null;this.textContent='';
  }
  get classList(){return {contains:k=>(this.attrs.class||'').split(/\s+/).includes(k)};}
  get attributes(){return Object.entries(this.attrs).map(([name,value])=>({name,value}));}
  get childNodes(){return [...this.children,...(this.textContent?[{nodeType:3,textContent:this.textContent}]:[])];}
  contains(n){return n===this||this.children.some(c=>c.contains(n));}
  get isConnected(){return this.tagName==='BODY'||this.tagName==='HEAD'||!!this.parentElement?.isConnected||!!this._shadowHost?.isConnected;}
  append(n){n.parentElement=this;this.children.push(n);}
  remove(){if(!this.parentElement)return;this.parentElement.children=this.parentElement.children.filter(n=>n!==this);this.parentElement=null;}
  getAttribute(k){return this.attrs[k]??null;}
  hasAttribute(k){return Object.hasOwn(this.attrs,k);}
  matches(selector){
    return selector.split(',').some(s=>{
      if(s.startsWith('.'))return this.classList.contains(s.slice(1));
      const substring=s.match(/^\[([a-z-]+)\*="([^"]*)" i\]$/);
      if(substring)return (this.getAttribute(substring[1])||'').toLowerCase().includes(substring[2].toLowerCase());
      const tag=s.match(/^[a-z]+/i)?.[0];if(tag&&tag.toUpperCase()!==this.tagName)return false;
      for(const [,name,op,value] of s.matchAll(/\[([a-z-]+)(?:(\^?=)"?([^"\]]*)"?)*\]/gi)){
        if(!this.hasAttribute(name))return false;
        if(op==='='&&this.attrs[name]!==value)return false;
        if(op==='^='&&!this.attrs[name].startsWith(value))return false;
      }
      return true;
    });
  }
  querySelector(s){return this.children.find(n=>n.matches(s)||n.querySelector(s))||null;}
  getBoundingClientRect(){return this.style.getPropertyValue('display')==='none'?{left:0,top:0,right:0,bottom:0,width:0,height:0}:this.rect;}
  getClientRects(){return this.style.getPropertyValue('display')==='none'?[]:[this.rect];}
}
function fixture(url='https://manhuaplus.com/read/954'){
  const body=new Node('BODY'),head=new Node('HEAD');
  const context={URL,window:null,location:{href:url,hostname:new URL(url).hostname,pathname:new URL(url).pathname,protocol:'https:'},innerWidth:1000,innerHeight:700,
    getComputedStyle:n=>({...n.css,display:n.style.getPropertyValue('display')||n.css.display}),
    document:{body,head,visibilityState:'visible',elementFromPoint:()=>context.pickHit||null,createElement:t=>new Node(t),querySelectorAll:s=>{
      const all=[];const walk=n=>{for(const child of n.children){if(child.matches(s))all.push(child);walk(child);}};
      walk(head);walk(body);return all;
    }},MutationObserver:class{constructor(fn){context.mutation=fn;}observe(){}disconnect(){}},
    setInterval:fn=>{context.tick=fn;return 1;},clearInterval(){},
    setTimeout:fn=>{context.debounce=fn;return 2;},clearTimeout(){},
    addEventListener(){},removeEventListener(){}};
  context.window=context;context.top=context;
  const fn=vm.runInNewContext('('+source+')',context);
  const stateKey='0123456789abcdef0123456789abcdef';
  const act=(cmd,key=null,expected=context.location.href)=>JSON.parse(JSON.stringify(fn(expected,stateKey,cmd,key)));
  const loader=()=>head.append(new Node('SCRIPT',{src:'https://jsc.adskeeper.com/site/123456.js'}));
  const ad=(id='868490',attrs={},css={},parent=body)=>{
    const node=new Node('DIV',{'data-type':'_mgwidget','data-widget-id':id,...attrs},css);parent.append(node);return node;
  };
  return {context,body,head,act,loader,ad,stateKey};
}
const rule={kind:'adskeeper',tag:'DIV',slot:'868490'};
{
  const f=fixture();f.loader();const ad=f.ad();
  ad.style.setProperty('display','flex','');
  assert.deepEqual(f.act('preview'),{status:'preview',rule});
  assert.equal(ad.style.getPropertyValue('display'),'flex');
  assert.equal(f.act('cancel').status,'restored');
  assert.equal(ad.style.getPropertyValue('display'),'flex');
  assert.equal(f.act('preview').status,'preview');
  assert.deepEqual(f.act('hide',rule),{status:'hidden',rule});
  assert.equal(ad.getClientRects().length,0);
  assert.equal(f.act('undo').status,'restored');
  assert.equal(ad.style.getPropertyValue('display'),'flex');
}
{
  const f=fixture();f.loader();const ad=f.ad();
  assert.equal(f.act('recall',rule).status,'hidden');
  ad.remove();const replacement=f.ad();f.context.tick();
  assert.equal(replacement.getClientRects().length,0);
  f.context.location.href='https://manhuaplus.com/read/955';f.context.tick();
  assert.equal(replacement.getClientRects().length,1);
  assert.equal(f.act('hide',rule).status,'changed'); // no prior native preview on new route
}
{
  const f=fixture('https://manhuaplus.com/read/955');f.loader();const wrong=f.ad('999');
  assert.equal(f.act('recall',rule).status,'none');
  assert.equal(wrong.getClientRects().length,1);
  const correct=f.ad();
  assert.equal(f.act('recall',rule).status,'hidden');
  assert.equal(correct.getClientRects().length,0);
  assert.equal(wrong.getClientRects().length,1);
  f.act('undo');
}
{
  const f=fixture();f.loader();const ad=f.ad();
  assert.equal(f.act('recall',rule).status,'hidden');
  ad.remove();const replacement=f.ad();
  f.context.mutation();
  const late=f.context.debounce; // callbacks may already be queued when Undo runs
  assert.equal(f.act('undo').status,'restored');
  late();
  assert.equal(replacement.getClientRects().length,1,'revoked callback must not re-hide a replacement');
}
for (const setup of [
  f=>f.ad(), // no vendor loader
  f=>{f.loader();f.ad('bad');},
  f=>{f.loader();f.ad('868490',{}, {position:'static'});},
  f=>{f.loader();f.ad('868490',{role:'alert'});},
  f=>{f.loader();f.ad('868490',{class:'cookie-consent'});},
  f=>{f.loader();f.ad().append(new Node('IFRAME'));},
  f=>{f.loader();f.ad().append(new Node('FORM'));},
  f=>{f.loader();f.ad().append(new Node('VIDEO'));},
  f=>{f.loader();const p=new Node('DIV',{role:'dialog'});f.body.append(p);f.ad('868490',{}, {},p);},
  f=>{f.loader();f.ad();f.ad();}
]){
  const f=fixture();setup(f);
  assert.ok(['none','ambiguous'].includes(f.act('preview').status));
  for (const n of f.context.document.querySelectorAll('div[data-widget-id]'))assert.equal(n.getClientRects().length,1);
}
{
  const f=fixture();f.loader();const ad=f.ad();
  assert.equal(f.act('preview').status,'preview');
  ad.attrs.role='alert';
  assert.equal(f.act('hide',rule).status,'changed');
  assert.equal(ad.getClientRects().length,1);
}
{
  const f=fixture();f.loader();const ad=f.ad();
  assert.equal(f.act('recall',rule).status,'hidden');
  ad.attrs.role='alert';f.context.tick();
  assert.equal(ad.getClientRects().length,1);
}
{
  const f=fixture();f.loader();const ad=f.ad();
  assert.equal(f.act('recall',rule).status,'hidden');
  ad.style.setProperty('display','grid','important');f.context.tick();
  assert.equal(ad.style.getPropertyValue('display'),'grid'); // don't clobber page-owned display
}
{
  const f=fixture('https://other.example/read/954');f.loader();f.ad();
  assert.equal(f.act('preview').status,'unavailable');
}
{
  const f=fixture();const p=new Node('DIV');f.body.append(p);
  const ad=new Node('ASIDE',{'aria-label':'Advertisement','data-ad-slot':'42'},{position:'sticky'});
  const sibling=new Node('DIV');p.append(ad);p.append(sibling);
  assert.equal(f.act('preview').status,'preview');
  assert.equal(f.act('hide',{kind:'labeled',tag:'ASIDE',slot:'42'}).status,'hidden');
  assert.equal(sibling.getClientRects().length,1);f.act('undo');
}
// Read-only diagnosis of the real failure shapes: nested vendor marker,
// strict loader query shape, protected iframe/error, no raw values returned.
{
  const f=fixture();
  f.head.append(new Node('SCRIPT',{src:'https://jsc.adskeeper.com/site/123456.js?PRIVATE_QUERY'}));
  const outer=new Node('DIV',{id:'PRIVATE_WRAPPER'},{position:'fixed'});f.body.append(outer);
  const a=f.ad('868490',{class:'PRIVATE_CLASS'},{position:'static'},outer);
  a.append(new Node('IFRAME',{src:'https://jsc.adskeeper.com/frame?PRIVATE_FRAME'}));
  const notice=new Node('DIV',{'data-ad-slot':'42','aria-label':'Advertisement',role:'alert',id:'PRIVATE_NOTICE'});
  f.body.append(notice);
  assert.equal(f.act('preview').status,'none');
  const before=f.body.children.length;
  const d=f.act('diagnose');
  assert.equal(d.status,'diagnostic');assert.equal(d.loader,'query');
  const row=d.rows.find(x=>x.marker==='widget');
  assert.equal(row.position,'static');assert.equal(row.reject,'loader');assert.equal(row.protection,'frame');
  assert.equal(row.ancestors[0].position,'fixed');assert.equal(row.ancestors[0].tag,'DIV');
  assert.equal(d.rows.find(x=>x.marker==='labeled').reject,'protected_self');
  assert.equal(d.rows.find(x=>x.marker==='vendor_frame').protection,'frame');
  const serialized=JSON.stringify(d);
  for(const secret of ['PRIVATE_','868490','123456','https://','/read/954'])assert.ok(!serialized.includes(secret));
  assert.equal(f.body.children.length,before);
  assert.equal(f.context[f.stateKey],undefined);
  assert.equal(a.getClientRects().length,1);assert.equal(notice.getClientRects().length,1);
  assert.equal(f.act('preview').status,'none','diagnosis never broadens eligibility');
}
{
  const f=fixture();f.loader();const wrapper=new Node('DIV',{},{position:'fixed'});f.body.append(wrapper);
  const inner=new Node('DIV',{},{position:'relative'});wrapper.append(inner);
  f.ad('868490',{}, {position:'static'},inner);
  const d=f.act('diagnose');assert.equal(d.loader,'exact');
  assert.equal(d.rows[0].reject,'parent_topology');
  assert.equal(d.rows[0].ancestors[1].position,'fixed');
  assert.equal(f.act('preview').status,'none');
}
{
  const f=fixture();f.loader();const a=f.ad('868490',{}, {position:'static'});
  for(let i=0;i<129;i++)a.append(new Node('SPAN'));
  const d=f.act('diagnose');assert.equal(d.rows[0].protection,'uninspected');
  assert.equal(d.rows[0].reject,'scan_limit');assert.equal(a.getClientRects().length,1);
}
{
  const f=fixture();f.loader();for(let i=0;i<97;i++)f.ad(String(i+1));
  assert.deepEqual(f.act('diagnose'),{status:'diagnostic',loader:'exact',count:96,truncated:true,rows:[]});
}
{
  const f=fixture();f.body.append(new Node('DIV',{class:'aliexpress-banner'}));
  assert.deepEqual(f.act('diagnose'),{status:'diagnostic',loader:'none',count:0,truncated:false,rows:[]});
  assert.equal(f.act('preview').status,'none');
  f.context.document.visibilityState='hidden';assert.equal(f.act('diagnose').status,'unavailable');
  const x=fixture('https://other.example/read/954');x.loader();x.ad();assert.equal(x.act('diagnose').status,'unavailable');
}
console.log('PASS: local bounded vendor diagnostic, nested fixed ancestor, loader query shape, protected content, caps, no raw values and no mutation.');
console.log('PASS: packaged cosmetic script preview/cancel/hide/undo, exact remembered slot and replacement, changed route, no iframe/consent/error/form/media, duplicate/unknown marker/geometry denial; no request or click.');

const wrapRule={...rule,kind:'adskeeper-wrapper'};
function wrapped(f,options={}){
  f.loader();
  const box=new Node('DIV',{}, {position:'fixed'},{left:200,top:200,right:540,bottom:390,width:340,height:190});
  const mid=new Node('DIV',{}, {position:'relative'}),above=new Node('DIV',{}, {position:'relative'});
  const outside=new Node('DIV'); f.body.append(outside);f.body.append(above);above.append(box);box.append(mid);
  const marker=f.ad('868490',{}, {position:'static'},mid);
  marker.rect={left:-1000,top:200,right:-900,bottom:300,width:100,height:100};
  const link=new Node('A',{href:options.href||'https://clck.adskeeper.com/private-test?q=secret'}, {position:'relative'},{left:210,top:240,right:530,bottom:380,width:320,height:140});
  const close=new Node('BUTTON',{'aria-label':'Close'}, {position:'absolute'},{left:510,top:204,right:535,bottom:229,width:25,height:25});
  mid.append(link);mid.append(close);
  return {box,mid,marker,link,close,outside};
}
{
 const f=fixture(),w=wrapped(f);
 assert.equal(f.act('diagnose').rows[0].wrapper,'shape_ok');
 assert.equal(f.act('recall',rule).status,'none','old direct rule must not acquire parent target');
 assert.deepEqual(f.act('preview'),{status:'preview',rule:wrapRule});
 assert.equal(w.box.getClientRects().length,1);
 assert.equal(f.act('hide',wrapRule).status,'hidden'); assert.equal(w.box.getClientRects().length,0);
 assert.equal(w.outside.getClientRects().length,1);
 f.act('undo');assert.equal(w.box.getClientRects().length,1);
 assert.equal(f.act('recall',wrapRule).status,'hidden');
 w.mid.append(new Node('FORM'));
 f.context.tick();assert.equal(w.box.getClientRects().length,1,'restore upon newly protected descendant');
}
{
 const f=fixture('https://manhuaplus.com/read/955'),w=wrapped(f);
 assert.equal(f.act('recall',wrapRule).status,'hidden');
 f.act('undo');assert.equal(w.box.getClientRects().length,1);
}
for(const alter of [
 w=>w.link.attrs.href='https://clck.adskeeper.com.evil.example/a',
 w=>w.link.attrs.href='https://user@clck.adskeeper.com/a',
 w=>w.close.attrs['aria-label']='Login',
 w=>w.mid.append(new Node('DIV',{class:'cookie-consent'})),
 w=>w.mid.append(new Node('DIV')),
 w=>w.mid.append(new Node('IFRAME')),
 w=>w.mid.append(new Node('DIV',{role:'alert'})),
 w=>w.box.rect={left:-10,top:200,right:330,bottom:390,width:340,height:190},
 w=>w.close.rect={left:700,top:200,right:725,bottom:225,width:25,height:25},
 w=>{w.mid.append(new Node('BUTTON',{'aria-label':'Close'}));},
 w=>{w.marker.rect={left:250,top:250,right:350,bottom:350,width:100,height:100};}
]){
 const f=fixture(),w=wrapped(f);alter(w);
 assert.equal(f.act('preview').status,'none');
 assert.equal(w.box.getClientRects().length,1);
}
{
 const f=fixture(),w=wrapped(f);
 assert.equal(f.act('preview').status,'preview');
 w.link.attrs.href='https://not-ads.example/';
 assert.equal(f.act('hide',wrapRule).status,'changed');assert.equal(w.box.getClientRects().length,1);
}
console.log('PASS: separate fixed wrapper proof, exact vendor-host creative + close geometry, safe memory/undo, protected and unknown sibling denial, no old-rule migration.');

function multi(f){
 const w=wrapped(f);w.link.remove();
 const group=new Node('DIV',{}, {position:'relative'});
 w.mid.append(group);group.append(w.link);
 const headline=new Node('A',{href:'https://clck.adskeeper.com/headline?q=PRIVATE'}, {position:'relative'},
   {left:220,top:243,right:400,bottom:260,width:180,height:17});
 const credit=new Node('A',{href:'https://clck.adskeeper.com/credit'}, {position:'relative'},
   {left:220,top:265,right:260,bottom:277,width:40,height:12});
 group.append(headline);group.append(credit);
 return {...w,group,headline,credit};
}
{
 const f=fixture(),w=multi(f);
 const receipt=f.act('diagnose');assert.equal(receipt.rows[0].wrapper,'shape_ok');
 assert.ok(!JSON.stringify(receipt).includes('PRIVATE')&&!JSON.stringify(receipt).includes('clck.adskeeper.com'));
 assert.equal(f.act('preview').status,'preview');assert.equal(f.act('hide',wrapRule).status,'hidden');
 f.act('undo');assert.equal(w.box.getClientRects().length,1);
}
for (const alter of [
 w=>{w.credit.remove();w.mid.append(w.credit);}, // disjoint creative branch
 w=>w.credit.attrs.href='https://ordinary.example/content',
 w=>{w.group.append(new Node('A',{href:'https://clck.adskeeper.com/four'}));w.group.append(new Node('A',{href:'https://clck.adskeeper.com/five'}));},
 w=>{w.credit.rect={left:700,top:265,right:740,bottom:277,width:40,height:12};},
 w=>{w.close.textContent='X'+' '.repeat(40)+'ordinary content';},
 w=>{const unknown=new Node('SPAN');unknown.textContent='ordinary content';w.group.append(unknown);}
]){
 const f=fixture(),w=multi(f);alter(w);
 assert.equal(f.act('preview').status,'none');assert.equal(w.box.getClientRects().length,1);
}
console.log('PASS: grouped triplet vendor links; reject disjoint group, unknown link/branch, overflow, geometry and non-close text.');

const manualRule={...rule,kind:'adskeeper-manual'};
const manualFixture=()=>fixture('https://manhuaplus.com/manga/synthetic/chapter-954/');
function manualShape(f){
 const w=multi(f);
 const heading=new Node('H3');heading.textContent='Synthetic headline';w.headline.append(heading);
 const svg=new Node('svg',{'aria-hidden':'true','viewBox':'0 0 16 16'}),line=new Node('line',{x1:'1',y1:'1',x2:'15',y2:'15',stroke:'black'});
 w.close.append(svg);svg.append(line);
 f.context.pickHit=heading;
 return {...w,heading,svg,line};
}
const pick={x:.25,y:.35};
{
 const f=manualFixture(),w=manualShape(f);
 assert.equal(f.act('preview').status,'none','strict path cannot inherit manual presentation');
 const d=f.act('diagnose');assert.equal(d.rows[0].wrapper,'tag');assert.equal(d.rows[0].manualWrapper,'shape_ok');
 assert.equal(f.act('recall',wrapRule).status,'none','old strict memory not promoted');
 assert.deepEqual(f.act('pick',pick),{status:'preview',rule:manualRule});assert.equal(w.box.getClientRects().length,1);
 f.act('cancel');assert.equal(w.box.getClientRects().length,1);
 assert.equal(f.act('pick',pick).status,'preview');assert.equal(f.act('hide',manualRule).status,'hidden');
 assert.equal(w.box.getClientRects().length,0);f.act('undo');assert.equal(w.box.getClientRects().length,1);
 assert.equal(f.act('recall',manualRule).status,'hidden');w.svg.attrs.href='https://ordinary.example';f.context.tick();
 assert.equal(w.box.getClientRects().length,1,'restore on new unsafe SVG attribute');
}
for(const alter of [
 (f,w)=>{f.context.pickHit=w.outside;},
 (f,w)=>{f.context.pickHit=w.close;},
 (f,w)=>{w.svg.append(new Node('foreignObject'));},
 (f,w)=>{w.svg.attrs.href='https://ordinary.example';},
 (f,w)=>{w.heading.attrs.onclick='bad';},
 (f,w)=>{const sibling=new Node('P');sibling.textContent='not an advertisement';w.mid.append(sibling);},
 (f,w)=>{w.mid.append(new Node('IFRAME'));},
 (f,w)=>{w.mid.append(new Node('DIV',{role:'alert'}));},
 (f,w)=>{f.ad('868490');},
 (f,w)=>{w.credit.attrs.href='https://ordinary.example';},
 (f,w)=>{f.context.location.pathname='/login';}
]){
 const f=manualFixture(),w=manualShape(f);alter(f,w);
 assert.ok(['none','ambiguous'].includes(f.act('pick',pick).status));
 assert.equal(w.box.getClientRects().length,1);
}
{
 const f=manualFixture(),w=manualShape(f);
 assert.equal(f.act('pick',{x:-1,y:0}).status,'none');
 assert.equal(f.act('pick',pick).status,'preview');
 w.headline.remove();f.context.tick();
 assert.equal(f.act('hide',manualRule).status,'changed');assert.equal(w.box.getClientRects().length,1);
}
{
 const f=manualFixture(),w=manualShape(f);assert.equal(f.act('pick',pick).status,'preview');
 w.box.rect={left:300,top:200,right:640,bottom:390,width:340,height:190};
 assert.equal(f.act('hide',manualRule).status,'changed');assert.equal(w.box.getClientRects().length,1);
}
console.log('PASS: explicit pick hit on verified vendor anchor, inert typography/close SVG only, legacy nonmigration, cancel/undo/recall, wrong point and protected/unknown/mutation/geometry refusal.');

const shadowRule={...rule,kind:'adskeeper-shadow'};
const mockRect=(left,top,width,height)=>({left,top,width,height,right:left+width,bottom:top+height});
function shadowShape(f){
 const above=new Node('DIV',{}, {position:'relative'}),outer=new Node('DIV',{}, {position:'fixed'},mockRect(200,200,340,270));
 const inner=new Node('DIV',{}, {position:'relative'});f.body.append(above);above.append(outer);outer.append(inner);
 const close=new Node('BUTTON',{type:'button','aria-label':'Close',onclick:"this.parentNode.parentNode.style.display='none'"},{position:'absolute'},mockRect(510,204,25,25));
 close.textContent='×';inner.append(close);
 const meta=(tag,attrs,text='')=>{const n=new Node(tag,attrs,{display:'none'});n.textContent=text;n.style.setProperty('display','none','');return n;};
 const loader=meta('SCRIPT',{src:'https://jsc.adskeeper.com/site/123456.js',async:''});
 inner.append(loader);
 const markerNode=f.ad('868490',{'data-uid':'ab123'}, {position:'static'},inner);
 const init=meta('SCRIPT',{},'(function(w,q){w[q]=w[q]||[];w[q].push(["_mgc.load"])})(window,"_mgq");');
 inner.append(init);
 const root={mode:'open',host:markerNode,children:[],get childNodes(){return this.children;},contains(n){return this.children.some(c=>c.contains(n));},
   elementFromPoint(x,y){return anchors.find(a=>x>=a.rect.left&&x<=a.rect.right&&y>=a.rect.top&&y<=a.rect.bottom)||null;}};
 markerNode.shadowRoot=root;
 const container=new Node('DIV',{id:'mgw868490_ab123'}, {},mockRect(210,230,320,230));container._shadowHost=markerNode;root.children.push(container);
 const styles=['main_','ssp_doubleclick_','new-mcvideo-styles_'].map(prefix=>meta('STYLE',{id:prefix+'ab123',class:'AdskeeperC868490',type:'text/css'}));
 for(const st of styles)container.append(st);
 const contents=new Node('DIV'),group=new Node('DIV',{class:'mgbox','data-template-type':'container'}),header=new Node('DIV',{class:'mgheader','data-template-type':'header'}, {},mockRect(210,230,320,0)),teaser=new Node('DIV',{class:'mgline teaser','data-widget':'868490'}),card=new Node('DIV',{class:'image-with-text'}),image=new Node('DIV',{class:'mcimg'}),text=new Node('DIV',{class:'text-elements'});
 container.append(contents);contents.append(group);group.append(header);group.append(teaser);teaser.append(card);card.append(image);card.append(text);
 const anchors=[new Node('A',{href:'https://clck.adskeeper.com/ad?PRIVATE'}, {},mockRect(210,230,320,150)),new Node('A',{href:'https://clck.adskeeper.com/title'}, {},mockRect(210,380,320,30)),new Node('A',{href:'https://clck.adskeeper.com/credit'}, {},mockRect(210,410,80,20))];
 image.append(anchors[0]);text.append(anchors[1]);text.append(anchors[2]);anchors[1].textContent='Synthetic title';anchors[2].textContent='Synthetic credit';
 const remote=meta('SCRIPT',{src:'https://cm.adskeeper.com/i.js?cbuster=1234567890123456789012',type:'text/javascript',charset:'utf-8',async:''});container.append(remote);
 f.context.pickHit=markerNode;
 return {above,outer,inner,close,loader,markerNode,init,root,container,styles,contents,group,header,teaser,card,image,text,anchors,remote};
}
const shadowPoint={x:.25,y:.42};
{
 const f=manualFixture(),w=shadowShape(f);
 assert.equal(f.act('preview').status,'none');
 const d=f.act('diagnose');assert.equal(d.rows[0].wrapper,'tag');assert.equal(d.rows[0].manualWrapper,'tag');assert.equal(d.rows[0].shadowWrapper,'shape_ok');
 assert.ok(!JSON.stringify(d).includes('ab123')&&!JSON.stringify(d).includes('PRIVATE')&&!JSON.stringify(d).includes('clck.'));
 assert.equal(f.act('recall',manualRule).status,'none');
 assert.equal(f.act('recall',wrapRule).status,'none');
 assert.deepEqual(f.act('pick',shadowPoint),{status:'preview',rule:shadowRule});
 f.act('cancel');assert.equal(w.outer.getClientRects().length,1);
 assert.equal(f.act('pick',shadowPoint).status,'preview');
 assert.equal(f.act('hide',shadowRule).status,'hidden');f.act('undo');assert.equal(w.outer.getClientRects().length,1);
 assert.equal(f.act('recall',shadowRule).status,'hidden');w.header.append(new Node('FORM'));f.context.tick();
 assert.equal(w.outer.getClientRects().length,1,'restore on new protected shadow mutation');
}
for(const alter of [
 (f,w)=>{w.markerNode.shadowRoot=null;}, // closed/no root
 (f,w)=>{w.anchors[0].append(new Node('IFRAME'));},
 (f,w)=>{w.anchors[0].append(new Node('DIV',{}, {},mockRect(220,240,40,40)));}, // visible opaque nested closed-host-shaped leaf
 (f,w)=>{const nested=new Node('DIV');nested.shadowRoot={mode:'open'};w.anchors[0].append(nested);},
 (f,w)=>{w.close.attrs.onclick="this.parentNode.parentNode.style.display='none';location.href='x'";},
 (f,w)=>{w.close.attrs.onclick="this.parentNode.style.display='none'";},
 (f,w)=>{w.init.textContent='bad()';},
 (f,w)=>{w.remote.attrs.src='https://cm.adskeeper.com/other.js?cbuster=123';},
 (f,w)=>{w.remote.attrs.src='https://cm.adskeeper.com/1.js?cbuster=123';},
 (f,w)=>{w.remote.attrs.src='https://cm.adskeeper.com/i.js?cbuster='+('1'.repeat(23));},
 (f,w)=>{w.remote.attrs.src='https://cm.adskeeper.com/i.js?cbuster='+('1'.repeat(33));},
 (f,w)=>{w.remote.attrs.src='https://cm.adskeeper.com/i.js?cbuster=123&extra=1';},
 (f,w)=>{w.remote.attrs.src='https://cm.adskeeper.com/i.js?cbuster=12a';},
 (f,w)=>{w.remote.attrs.src='http://cm.adskeeper.com/i.js?cbuster=123';},
 (f,w)=>{w.remote.attrs.src='https://cm.adskeeper.com.example/i.js?cbuster=123';},
 (f,w)=>{w.remote.attrs.onerror='bad';},
 (f,w)=>{w.styles[0].attrs.class='Adskeeper868490';},
 (f,w)=>{w.styles[1].attrs.class='AdskeeperC868490 extra';},
 (f,w)=>{w.styles[2].attrs.class='AdskeeperC999999';},
 (f,w)=>{w.styles[0].attrs.style='display:none';},
 (f,w)=>{w.styles[0].attrs.type='application/javascript';},
 (f,w)=>{w.styles[2].id='new-mvideo-styles_ab123';},
 (f,w)=>{w.styles[2].id='new-mcvideo-styles_other';},
 (f,w)=>{w.styles[0].id='new-mcvideo-styles_ab123';},
 (f,w)=>{w.styles[2].id='unexpected-styles_ab123';},
 (f,w)=>{w.inner.append(new Node('SCRIPT'));},
 (f,w)=>{w.text.append(new Node('A',{href:'https://ordinary.example/'}));},
 (f,w)=>{for(let i=0;i<4;i++)w.text.append(new Node('A',{href:'https://clck.adskeeper.com/extra'}));},
 (f,w)=>{w.outer.rect=mockRect(-10,200,340,270);},
 (f,w)=>{f.context.pickHit=w.close;},
 (f,w)=>{const hidden=new Node('DIV',{role:'alert'});w.header.append(hidden);},
 (f,w)=>{w.markerNode.attrs['data-uid']='unknown-uid';},
 (f,w)=>{w.anchors[0].attrs.onclick='bad';}
]){
 const f=manualFixture(),w=shadowShape(f);alter(f,w);
 assert.ok(['none','ambiguous'].includes(f.act('pick',shadowPoint).status));
 assert.equal(w.outer.getClientRects().length,1);
}
{
 const f=manualFixture(),w=shadowShape(f);assert.equal(f.act('pick',shadowPoint).status,'preview');
 w.anchors[0].attrs.href='https://ordinary.example/';
 assert.equal(f.act('hide',shadowRule).status,'changed');assert.equal(w.outer.getClientRects().length,1);
}
console.log('PASS: observed open author shadow vendor bootstrap/metadata and direct-only Close proof; exact manual hit/cancel/recall/Undo; reject closed/nested/frame/opaque/active mismatch, protected change and geometry drift.');

// Explicit diagnostic only: every metadata failure is a finite first-failing
// label. The same malformed candidates still refuse pick/recall. No DOM
// mutation, observer, preview state, raw source value or page content.
for(const [expected,alter] of [
 ['style0_tag',w=>w.styles[0].tagName='DIV'],
 ['style1_attrs',w=>w.styles[1].attrs.secret='PRIVATE_TOKEN'],
 ['style2_id',w=>w.styles[2].id='PRIVATE_ID'],
 ['style2_id',w=>w.styles[2].id='new-mvideo-styles_ab123'],
 ['style0_class',w=>w.styles[0].attrs.class='PRIVATE_CLASS'],
 ['style1_type',w=>w.styles[1].attrs.type='PRIVATE_TYPE'],
 ['style2_rect',w=>w.styles[2].style.removeProperty('display')],
 ['style2_display',w=>{w.styles[2].style.removeProperty('display');w.styles[2].css.display='block';w.styles[2].getClientRects=()=>[];}],
 ['script_tag',w=>w.remote.tagName='DIV'],
 ['script_attrs',w=>w.remote.attrs.onerror='PRIVATE_TEXT'],
 ['script_type',w=>w.remote.attrs.type='PRIVATE_TYPE'],
 ['script_charset',w=>w.remote.attrs.charset='PRIVATE_CHARSET'],
 ['script_async',w=>delete w.remote.attrs.async],
 ['script_source_scheme',w=>w.remote.attrs.src='http://cm.adskeeper.com/i.js?cbuster=123'],
 ['script_source_host',w=>w.remote.attrs.src='https://private.example/i.js?cbuster=123'],
 ['script_source_path',w=>w.remote.attrs.src='https://cm.adskeeper.com/PRIVATE_PATH?cbuster=123'],
 ['script_source_length',w=>w.remote.attrs.src='https://cm.adskeeper.com/i.js?cbuster='+('7'.repeat(200))],
 ['script_source_query',w=>w.remote.attrs.src='https://cm.adskeeper.com/i.js?cbuster=PRIVATE_PARAM'],
 ['script_source_digits_over',w=>w.remote.attrs.src='https://cm.adskeeper.com/i.js?cbuster='+('9'.repeat(23))],
 ['script_text',w=>w.remote.textContent='PRIVATE_TEXT'],
 ['script_rect',w=>w.remote.style.removeProperty('display')],
 ['script_display',w=>{w.remote.style.removeProperty('display');w.remote.css.display='block';w.remote.getClientRects=()=>[];}],
 ['style0_class',w=>{w.styles[0].attrs.class='PRIVATE_CLASS';w.styles[1].attrs.type='PRIVATE_TYPE';w.remote.attrs.src='PRIVATE_SOURCE';}]
]){
 const f=manualFixture(),w=shadowShape(f);alter(w);
 const nodes=[w.outer,w.inner,w.markerNode,w.close,w.container,...w.styles,w.remote,...w.anchors];
 const snapshot=()=>JSON.stringify(nodes.map(n=>[n.tagName,n.id,n.attrs,n.style.values,n.style.prior,n.children.length,n.textContent]));
 const before=snapshot(),d=f.act('diagnose');
 assert.equal(d.rows[0].shadowWrapper,'shadow_metadata');assert.equal(d.rows[0].shadowMetadata,expected);
 assert.ok(!/PRIVATE|https:\/\/|ab123|868490|99999999999999999999999/.test(JSON.stringify(d)));
 assert.equal(snapshot(),before);assert.equal(f.context[f.stateKey],undefined);assert.equal(f.context.mutation,undefined);
 assert.ok(['none','ambiguous'].includes(f.act('pick',shadowPoint).status));
 assert.ok(['none','ambiguous'].includes(f.act('recall',shadowRule).status));
 assert.equal(w.outer.getClientRects().length,1);assert.equal(snapshot(),before);
}
{
 const f=manualFixture(),w=shadowShape(f);
 assert.equal(f.act('diagnose').rows[0].shadowMetadata,'not_applicable');
 assert.equal(f.context[f.stateKey],undefined);assert.equal(w.outer.getClientRects().length,1);
 w.markerNode.shadowRoot=null;assert.equal(f.act('diagnose').rows[0].shadowMetadata,'not_applicable');
}
console.log('PASS: finite first-failing shadow metadata diagnostics; private values omitted, no mutation or learning, original refusals preserved.');

// Separate creative-only variant: retain the known AdChoices sibling and X.
// These synthetic layouts model both auto-shrink and fixed residual obstruction.
const creativeRule={...rule,kind:'adskeeper-shadow-creative'};
function creativeShape(f,residual=false){
 const w=shadowShape(f);
 w.teaser.attrs.class='mgline type-w';
 w.header.attrs['data-template-placed']='before';
 const brand=new Node('DIV',{class:'mg_addad868490 mglogo','data-template-macros':'logo,adchoices',style:'display:none!important;'}, {display:'none'});
 const logo=new Node('A',{class:'mglogo-link',href:'https://widgets.adskeeper.com/?utm_source=synthetic&utm_medium=synthetic&utm_campaign=synthetic&utm_content=synthetic',target:'_blank',rel:'sponsored nofollow noopener'});
 const svg=new Node('svg',{class:'mglogo-icon',style:'display:block;max-width:71px;max-height:16px;',xmlns:'http://www.w3.org/2000/svg',width:'71',height:'16',viewBox:'0 0 660.69 147.62'});
 const g1=new Node('g'),g2=new Node('g');g1.namespaceURI=g2.namespaceURI='http://www.w3.org/2000/svg';
 const path=new Node('path',{fill:'#7f7e7c',d:'M0 0 L1 1 Z'});
 w.header.append(brand);brand.append(logo);logo.append(svg);svg.append(g1);g1.append(g2);g2.append(path);
 const retained=[brand,logo,svg,g1,g2,path];
 for(const n of retained)n.getClientRects=()=>[];
 w.card.rect=mockRect(210,230,320,200);w.close.rect=mockRect(510,178,25,25);
 const hidden=()=>w.card.style.getPropertyValue('display')==='none';
 for(const n of [w.outer,w.inner,w.markerNode,w.container,w.contents,w.group,w.teaser]){
   const old=n.getClientRects.bind(n);n.getClientRects=()=>hidden()&&!residual?[]:old();
 }
 for(const a of w.anchors){const old=a.getClientRects.bind(a);a.getClientRects=()=>hidden()?[]:old();}
 const normalHit=f.context.document.elementFromPoint;
 f.context.document.elementFromPoint=(x,y)=>{
   if(x>=510&&x<=535&&y>=178&&y<=203)return w.close;
   if(hidden())return residual?w.markerNode:f.body;
   return normalHit();
 };
 return {...w,brand,logo,svg,g1,g2,path,retained,hidden};
}
{
 const f=manualFixture(),w=creativeShape(f);
 const diagnostic=f.act('diagnose');assert.equal(diagnostic.rows[0].creativeWrapper,'shape_ok');assert.ok(!/https:\/\/|868490|ab123|logo,adchoices|synthetic/.test(JSON.stringify(diagnostic)));assert.equal(f.context[f.stateKey],undefined);
 assert.equal(f.act('preview').status,'none');
 assert.equal(f.act('recall',shadowRule).status,'none');
 assert.deepEqual(f.act('pick',shadowPoint),{status:'preview',rule:creativeRule});
 f.act('cancel');assert.equal(w.hidden(),false);
 assert.equal(f.act('pick',shadowPoint).status,'preview');
 assert.deepEqual(f.act('hide',creativeRule),{status:'hidden',rule:creativeRule});
 assert.equal(w.hidden(),true);assert.equal(w.outer.style.getPropertyValue('display'),'');
 assert.equal(w.brand.attrs.style,'display:none!important;');assert.equal(w.logo.attrs.class,'mglogo-link');
 assert.equal(w.close.getClientRects().length,1);assert.equal(w.header.style.getPropertyValue('display'),'');
 f.act('undo');assert.equal(w.hidden(),false);
 assert.equal(f.act('recall',creativeRule).status,'hidden');
 // A vendor can expose AdChoices later. Disarm and restore the card,
 // never override the vendor control's new visibility.
 w.brand.attrs.style='display:block';w.brand.css.display='block';w.brand.getClientRects=()=>[mockRect(210,200,71,16)];
 f.context.tick();assert.equal(w.hidden(),false);assert.equal(w.brand.attrs.style,'display:block');
 assert.equal(w.brand.getClientRects().length,1);
}
{
 const f=manualFixture(),w=creativeShape(f,true);
 assert.equal(f.act('pick',shadowPoint).status,'preview');
 assert.equal(f.act('hide',creativeRule).status,'obstructed');
 assert.equal(w.hidden(),false);assert.equal(f.context[f.stateKey],undefined);
 assert.equal(f.act('recall',creativeRule).status,'obstructed');assert.equal(w.hidden(),false);
}
for(const alter of [
 (f,w)=>{w.logo.attrs.href='https://ordinary.example/?utm_source=x&utm_medium=x&utm_campaign=x&utm_content=x';},
 (f,w)=>{w.logo.attrs.href+='&utm_source=duplicate';},
 (f,w)=>{w.svg.attrs.onmouseover='bad';},
 (f,w)=>{w.path.attrs.fill='url(https://ordinary.example/a)';},
 (f,w)=>{w.g2.append(new Node('foreignObject'));},
 (f,w)=>{w.teaser.attrs.class='mgline unrelated';},
 (f,w)=>{w.card.append(new Node('DIV',{role:'alert'}));},
 (f,w)=>{const a=new Node('DIV',{'data-template-macros':'logo,adchoices'},{display:'none'});w.anchors[0].append(a);},
 (f,w)=>{w.anchors[0].append(new Node('DIV',{}, {},mockRect(220,240,40,40)));},
 (f,w)=>{w.anchors[0].attrs.href='https://ordinary.example/';},
 (f,w)=>{w.close.rect=mockRect(510,145,25,25);},
 (f,w)=>{f.body.append(new Node('DIV',{role:'dialog'}, {},mockRect(210,230,120,100)));},
 (f,w)=>{f.context.pickHit=w.close;},
 (f,w)=>{w.root.elementFromPoint=null;}
]){
 const f=manualFixture(),w=creativeShape(f);alter(f,w);
 assert.ok(['none','ambiguous'].includes(f.act('pick',shadowPoint).status));
 assert.ok(['none','ambiguous'].includes(f.act('recall',creativeRule).status));
 assert.equal(w.hidden(),false);
}
{
 const f=manualFixture(),w=creativeShape(f);assert.equal(f.act('pick',shadowPoint).status,'preview');
 w.card.rect=mockRect(211,240,320,200);assert.equal(f.act('hide',creativeRule).status,'changed');assert.equal(w.hidden(),false);
}
{
 const f=manualFixture(),w=creativeShape(f);assert.equal(f.act('pick',shadowPoint).status,'preview');
 const prev=f.context.document.elementFromPoint;f.context.document.elementFromPoint=(x,y)=>w.hidden()?w.markerNode:prev(x,y);
 assert.equal(f.act('hide',creativeRule).status,'obstructed');assert.equal(w.hidden(),false);
}
{
 const f=manualFixture(),w=creativeShape(f);assert.equal(f.act('recall',creativeRule).status,'hidden');
 f.body.append(new Node('DIV',{role:'dialog'}, {},mockRect(210,230,120,100)));f.context.tick();assert.equal(w.hidden(),false);
}
for(const fail of [
 (f,w)=>{f.context.document.querySelectorAll=()=>{throw Error('query failed');};},
 (f,w)=>{w.markerNode.getAttribute=()=>{throw Error('proof failed');};},
 (f,w)=>{f.context.document.elementFromPoint=()=>{throw Error('post failed');};}
]){
 const f=manualFixture(),w=creativeShape(f);assert.equal(f.act('recall',creativeRule).status,'hidden');
 fail(f,w);f.context.tick();assert.equal(w.hidden(),false);assert.equal(f.context[f.stateKey],undefined);
}
console.log('PASS: creative-only type-w positive/Undo/recall, AdChoices remains and visibility change restores, residual interception rolls back, exact retained/geometry/protected/foreign/unsafe SVG refusals.');

 // Opaque query context never grants authority by itself, and the original
 // whole-wrapper path still refuses anything beyond the known numeric field.
 const longSource='https://cm.adskeeper.com/i.js?cbuster=123&gdpr_consent='+('SYNTHETIC_'.repeat(24))+'&uid=TEST_ONLY&unknown=not_authority%2Fvalue';
 for(const context of [longSource,'https://cm.adskeeper.com/i.js?unknown=opaque','https://cm.adskeeper.com/i.js?privacy=synthetic&identity=synthetic']){
   const f=manualFixture(),w=creativeShape(f);w.remote.attrs.src=context;
   const d=f.act('diagnose');assert.equal(d.rows[0].creativeWrapper,'shape_ok');
   assert.ok(!JSON.stringify(d).includes('SYNTHETIC_'));assert.ok(!JSON.stringify(d).includes('TEST_ONLY'));assert.ok(!JSON.stringify(d).includes('gdpr_consent'));
   assert.equal(f.act('preview').status,'none');
   assert.equal(f.act('pick',shadowPoint).status,'preview');
   assert.deepEqual(f.act('hide',creativeRule),{status:'hidden',rule:creativeRule});
   assert.equal(w.remote.attrs.src,context);assert.equal(w.remote.isConnected,true);assert.equal(w.brand.attrs.style,'display:none!important;');
   f.act('undo');assert.equal(w.hidden(),false);assert.equal(w.remote.attrs.src,context);
   const whole=manualFixture(),sw=shadowShape(whole);sw.remote.attrs.src=context;
   assert.equal(whole.act('pick',shadowPoint).status,'none');assert.equal(whole.act('recall',shadowRule).status,'none');
 }
 for(const source of [
   'https://cm.adskeeper.com.evil.example/i.js?unknown=opaque',
   'https://cm.adskeeper.com@evil.example/i.js?unknown=opaque',
   'https://cm.adskeeper.com:443/i.js?unknown=opaque',
   'http://cm.adskeeper.com/i.js?unknown=opaque',
   'https://cm.adskeeper.com/other.js?unknown=opaque',
   'https://cm.adskeeper.com/i.js?unknown=opaque#fragment',
   'https://cm.adskeeper.com/i.js?unknown=opaque%2',
   'https://cm.adskeeper.com/i.js?unknown=opaque\\bad',
   'https://cm.adskeeper.com/i.js?unknown=opaque\n',
   'https://cm.adskeeper.com/i.js?unknown=',
   'https://cm.adskeeper.com/i.js?unknown',
   'https://cm.adskeeper.com/i.js?unknown=a&unknown=b',
   'https://cm.adskeeper.com/i.js?unknown='+('x'.repeat(2049)),
   'https://cm.adskeeper.com/i.js?'+Array.from({length:33},(_,i)=>'k'+i+'=v').join('&'),
   'https://cm.adskeeper.com/i.js?a='+('x'.repeat(2048))+'&b='+('x'.repeat(2048))
 ]){
   const f=manualFixture(),w=creativeShape(f);w.remote.attrs.src=source;
   assert.equal(f.act('pick',shadowPoint).status,'none');assert.equal(f.act('recall',creativeRule).status,'none');assert.equal(w.hidden(),false);
 }
 {
   const f=manualFixture(),w=creativeShape(f);w.remote.attrs.src=longSource;
   f.body.append(new Node('DIV',{role:'dialog'}, {},mockRect(210,230,120,100)));
   assert.equal(f.act('pick',shadowPoint).status,'none');assert.equal(w.hidden(),false);
 }
 {
   const f=manualFixture(),w=creativeShape(f);w.remote.attrs.src=longSource;
   w.anchors[0].attrs.href='https://ordinary.example/';
   assert.equal(f.act('pick',shadowPoint).status,'none');
 }
 console.log('PASS: creative-only opaque bounded script context, no query authority or retained script mutation, whole wrapper unchanged and malformed/deceptive/protected cases refused.');


{
 const f=manualFixture(),w=creativeShape(f);w.remote.attrs.src=longSource;
 assert.equal(f.act('recall',creativeRule).status,'hidden');
 const replacement=new Node('SCRIPT',{...w.remote.attrs},{display:'none'});
 replacement.style.setProperty('display','none','');
 const index=w.container.children.indexOf(w.remote);w.container.children[index]=replacement;
 replacement.parentElement=w.container;w.remote.parentElement=null;
 // Replacement has the same exact accepted metadata; identity alone disarms.
 f.context.tick();assert.equal(w.hidden(),false);assert.equal(f.context[f.stateKey],undefined);
 assert.equal(replacement.attrs.src,longSource);
}
{
 const f=manualFixture(),w=creativeShape(f);w.remote.attrs.src=longSource;
 assert.equal(f.act('recall',creativeRule).status,'hidden');
 w.remote.attrs.src='https://cm.adskeeper.com.evil.example/i.js?unknown=opaque';
 f.context.tick();assert.equal(w.hidden(),false);assert.equal(f.context[f.stateKey],undefined);
 assert.equal(w.remote.attrs.src,'https://cm.adskeeper.com.evil.example/i.js?unknown=opaque');
}
console.log('PASS: replaced retained script identity or invalid source disarms and restores the creative without changing script.');

 // Retained shell geometry is not the selected card. Keep full card, pointer,
 // exact close adjacency and postcondition proofs for this manual-only path.
 for(const rect of [mockRect(200,200,1,185),mockRect(-20,200,1040,270),mockRect(200,200,0,0)]){
   const f=manualFixture(),w=creativeShape(f);w.outer.rect=rect;
   assert.equal(f.act('diagnose').rows[0].creativeWrapper,'shape_ok');
   assert.equal(f.act('preview').status,'none');
   assert.equal(f.act('recall',shadowRule).status,'none');
   assert.equal(f.act('pick',shadowPoint).status,'preview');
   assert.deepEqual(f.act('hide',creativeRule),{status:'hidden',rule:creativeRule});
   assert.equal(w.hidden(),true);assert.equal(w.outer.style.getPropertyValue('display'),'');assert.equal(w.brand.attrs.style,'display:none!important;');
   f.act('undo');assert.equal(w.hidden(),false);
   assert.equal(f.act('recall',creativeRule).status,'hidden');f.act('undo');assert.equal(w.hidden(),false);
 }
 {
   const f=manualFixture(),w=creativeShape(f,true);w.outer.rect=mockRect(-20,200,1040,270);
   assert.equal(f.act('pick',shadowPoint).status,'preview');
   assert.equal(f.act('hide',creativeRule).status,'obstructed');assert.equal(w.hidden(),false);
   assert.equal(f.act('recall',creativeRule).status,'obstructed');assert.equal(w.hidden(),false);
 }
 for(const [reason,alter] of [
   ['card_geometry',(f,w)=>{w.card.rect=mockRect(-20,230,320,200);}],
   ['card_geometry',(f,w)=>{w.card.rect=mockRect(0,0,999,699);}],
   ['outer_geometry',(f,w)=>{w.outer.rect=mockRect(-20,200,999999,270);}],
   ['close_geometry',(f,w)=>{w.close.rect=mockRect(80,178,25,25);}],
   ['close_geometry',(f,w)=>{const hit=f.context.document.elementFromPoint;f.context.document.elementFromPoint=(x,y)=>x>=510&&x<=535&&y>=178&&y<=203?f.body:hit(x,y);}],
   ['protected',(f,w)=>{f.body.append(new Node('DIV',{role:'dialog'}, {},mockRect(210,230,120,100)));}]
 ]){
   const f=manualFixture(),w=creativeShape(f);w.outer.rect=mockRect(-20,200,1040,270);alter(f,w);
   const diagnostic=f.act('diagnose');assert.equal(diagnostic.rows[0].creativeWrapper,reason);
   assert.ok(!/https:\/\/|868490|ab123|logo,adchoices|synthetic/.test(JSON.stringify(diagnostic)));
   assert.equal(f.act('pick',shadowPoint).status,'none');assert.equal(f.act('recall',creativeRule).status,'none');assert.equal(w.hidden(),false);
 }
 console.log('PASS: bounded creative card independent of retained shell geometry, exact adjacent X hit, residual rollback and protected/partial/unbounded refusals.');

 // Missing top-document loader is one refusal, not evidence of deeper failure.
 // The local read-only receipt observes the light and shadow shapes independently.
 for(const [alter,expected] of [
   [(f,w)=>{}, {lightShape:'close_marker_init',closeShape:'exact',bootstrapShape:'exact',localLoaderShape:'absent',rootShape:'known_metadata',cardShape:'known_type_w',contextShape:'known_endpoint',anchorShape:'known_vendor',headerShape:'adchoices_marker',cardVisibility:'bounded'}],
   [(f,w)=>{for(const e of w.anchors)e.attrs.href='https://clck.idealmedia.io/ghits/PRIVATE_A/PRIVATE_B?opaque=PRIVATE';}, {anchorShape:'idealmedia_endpoint'}],
   [(f,w)=>{for(const e of w.anchors)e.attrs.href='https://clck.idealmedia.io.evil.example/ghits/PRIVATE';}, {anchorShape:'foreign'}],
   [(f,w)=>{for(const e of w.anchors)e.attrs.href='https://clck.idealmedia.io/other/PRIVATE';}, {anchorShape:'foreign'}],
   [(f,w)=>{for(const e of w.anchors)e.attrs.href='https://name:pw@clck.idealmedia.io/ghits/PRIVATE';}, {anchorShape:'foreign'}],
   [(f,w)=>{for(const e of w.anchors)e.attrs.href='https://clck.idealmedia.io:444/ghits/PRIVATE';}, {anchorShape:'foreign'}],
   [(f,w)=>{for(const e of w.anchors)e.attrs.href='https://clck.idealmedia.io:443/ghits/PRIVATE';}, {anchorShape:'foreign'}],
   [(f,w)=>{for(const e of w.anchors)e.attrs.href='http://clck.idealmedia.io/ghits/PRIVATE';}, {anchorShape:'foreign'}],
   [(f,w)=>{w.anchors[0].attrs.href='https://clck.idealmedia.io/ghits/PRIVATE';}, {anchorShape:'foreign'}],
   [(f,w)=>{const alternate=new Node('SCRIPT',{src:'https://other.example/PRIVATE'});w.inner.append(alternate);}, {localLoaderShape:'other_https'}],
   [(f,w)=>{const alternate=new Node('SCRIPT',{src:'https://cm.adskeeper.com/i.js?PRIVATE'});w.inner.append(alternate);}, {localLoaderShape:'context_endpoint'}],
   [(f,w)=>{w.init.remove();}, {lightShape:'close_marker',bootstrapShape:'missing'}],
   [(f,w)=>{w.close.attrs.onclick="PRIVATE_HANDLER";}, {closeShape:'other'}],
   [(f,w)=>{w.init.textContent='PRIVATE_BOOT';}, {bootstrapShape:'other'}],
   [(f,w)=>{w.markerNode.shadowRoot=null;}, {rootShape:'missing_or_closed',cardShape:'not_applicable'}],
   [(f,w)=>{w.container.id='PRIVATE_CONTAINER';}, {rootShape:'container_identity'}],
   [(f,w)=>{w.styles[0].id='PRIVATE_STYLE';}, {rootShape:'style_other',cardShape:'known_type_w'}],
   [(f,w)=>{w.remote.attrs.src='https://private.example/PRIVATE_CONTEXT';}, {contextShape:'other_endpoint'}],
   [(f,w)=>{w.anchors[0].attrs.href='https://private.example/PRIVATE_ANCHOR';}, {anchorShape:'foreign'}],
   [(f,w)=>{w.image.append(new Node('FORM'));}, {anchorShape:'protected_or_interactive'}],
   [(f,w)=>{for(let i=0;i<129;i++)w.image.append(new Node('DIV'));}, {anchorShape:'limit'}],
   [(f,w)=>{w.card.rect=mockRect(-1,230,320,200);}, {cardVisibility:'offscreen'}]
 ]){
   const f=manualFixture(),w=creativeShape(f);w.loader.remove();alter(f,w);
   const diag=f.act('diagnose'),row=diag.rows[0];
   assert.equal(diag.loader,'none');assert.equal(row.reject,'loader');
   assert.equal(row.wrapper,'topology');assert.equal(row.manualWrapper,'topology');assert.equal(row.shadowWrapper,'shadow_topology');assert.equal(row.creativeWrapper,'shadow_topology');
   for(const [key,value] of Object.entries(expected))assert.equal(row[key],value,key);
   assert.ok(!/https:\/\/|868490|ab123|logo,adchoices|synthetic|PRIVATE|clck\.idealmedia\.io|\/ghits\//.test(JSON.stringify(diag)));
   assert.ok(JSON.stringify(diag).length<=4096);
   assert.equal(f.context[f.stateKey],undefined);assert.equal(w.hidden(),false);
   assert.equal(f.act('preview').status,'none');assert.equal(f.act('pick',shadowPoint).status,'none');
   assert.equal(f.act('recall',creativeRule).status,'none');assert.equal(w.hidden(),false);
 }
 console.log('PASS: independent missing-loader light, exact close/init, author-root metadata, card variant, bounded anchors and visibility observations; all refusals/memory preserved.');
