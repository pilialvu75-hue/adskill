// Called only by native browser chrome, in the current top-level document.
// No bridge, storage, network, frame access, click simulation or arbitrary selector.
function cosmeticPanel(expected, stateKey, command, requested) {
  'use strict';
  const unavailable = reason => ({status:reason});
  const visible = () => window === window.top && location.href === expected
    && location.protocol === 'https:' && document.visibilityState === 'visible';
  if (!visible() || !/^[a-f0-9]{32}$/.test(stateKey) || !/^(?:www\.)?manhuaplus\.com$/.test(location.hostname)) return unavailable('unavailable');
  const selector = 'div[data-type="_mgwidget"][data-widget-id],div[data-ad-slot][aria-label],section[data-ad-slot][aria-label],aside[data-ad-slot][aria-label]';
  const protectedElements = 'main,article,nav,header,footer,dialog,[role=dialog],[role=alertdialog],[role=alert],[role=status],[aria-live],[role=main],[role=navigation],[aria-modal=true],form,input,textarea,select,iframe,frame,object,embed,video,audio,canvas,[contenteditable],[data-nosnippet]';
  const protectedWords = /consent|cookie|captcha|paywall|payment|checkout|subscribe|account|sign.?in|log.?in|auth|error|warning|security|privacy|privac|avviso|erreur|errore|abonn|abbon/i;
  const labels = /^(?:advertisement|advertising|annuncio pubblicitario|pubblicit[aà]|publicit[eé]|annonce publicitaire|publicidad)$/i;
  const slot = token => typeof token === 'string' && /^\d{1,12}$/.test(token);
  const marker = node => [node.id, typeof node.className === 'string' ? node.className : '',
    node.getAttribute('aria-label'),node.getAttribute('title')].join(' ');
  const neutral = node => node && !node.matches(protectedElements)
    && !protectedWords.test(marker(node))
    && !['role','aria-label','aria-labelledby','aria-modal','aria-hidden','tabindex','contenteditable','hidden','inert'].some(name=>node.hasAttribute(name));
  const loader = () => {
    const scripts = document.querySelectorAll('script[src^="https://jsc.adskeeper.com/site/"]');
    return scripts.length === 1 && /^https:\/\/jsc\.adskeeper\.com\/site\/\d{1,12}\.js$/.test(scripts[0].getAttribute('src') || '');
  };
  const rawSlot = node => node.getAttribute('data-type') === '_mgwidget' ?
    ['adskeeper',node.getAttribute('data-widget-id')] : ['labeled',node.getAttribute('data-ad-slot')];
  const sameSlot = (node,key) => {const raw=rawSlot(node);return raw[0]===(['adskeeper-wrapper','adskeeper-manual'].includes(key.kind)?'adskeeper':key.kind) && raw[1]===key.slot;};
  const keyOf = node => {
    if (node.tagName === 'DIV' && node.getAttribute('data-type') === '_mgwidget' && slot(node.getAttribute('data-widget-id')))
      return {kind:'adskeeper',tag:'DIV',slot:node.getAttribute('data-widget-id')};
    if (['DIV','SECTION','ASIDE'].includes(node.tagName) && slot(node.getAttribute('data-ad-slot'))
        && labels.test((node.getAttribute('aria-label') || '').trim()))
      return {kind:'labeled',tag:node.tagName,slot:node.getAttribute('data-ad-slot')};
    return null;
  };
  const equal = (a,b) => !!a && !!b && a.kind === b.kind && a.tag === b.tag && a.slot === b.slot;
  const structural = node => {
    if (!node?.isConnected || !node.matches(selector)) return null;
    const key = keyOf(node);
    if (!key || (key.kind === 'adskeeper' && !loader()) || node.matches(protectedElements)
        || node.querySelector(protectedElements) || protectedWords.test(marker(node))
        || ['role','aria-labelledby','aria-modal','aria-hidden','tabindex','contenteditable','hidden','inert'].some(name=>node.hasAttribute(name))) return null;
    const parent = node.parentElement;
    if (parent !== document.body && !(parent?.tagName === 'DIV' && parent.parentElement === document.body && neutral(parent)))
      return null;
    const css = getComputedStyle(node);
    return ['fixed','sticky'].includes(css.position) && css.visibility === 'visible' ? key : null;
  };
  // A separate shape identity: never migrate an old direct-widget memory
  // to a parent. The vendor marker is offscreen on the reported reader.
  // A fixed grandparent is eligible only with corroborated creative and
  // close control inside that exact subtree, never by position alone.
  const manualKind=key=>key?.kind==='adskeeper-manual';
  // This fallback does not accept unknown tags. Only inert HTML typography
  // inside the actual vendor anchor and static SVG geometry inside the
  // independent labelled close control can be considered by explicit pick.
  const textTags=new Set(['P','H1','H2','H3','H4','H5','H6','STRONG','EM','B','I','SMALL','BR']);
  const svgTags=new Set(['svg','path','line']);
  const isTypography=n=>n.namespaceURI==='http://www.w3.org/1999/xhtml'&&textTags.has(n.tagName);
  const isSvg=n=>n.namespaceURI==='http://www.w3.org/2000/svg'&&svgTags.has(n.localName);
  const inertSvg=n=>{
    const names=new Set(['viewbox','width','height','fill','stroke','stroke-width','stroke-linecap','stroke-linejoin',
      'd','x1','y1','x2','y2','aria-hidden','focusable','role','xmlns']);
    for(const a of n.attributes){
      const k=a.name.toLowerCase(),v=a.value;
      if(!names.has(k)||v.length>512)return false;
      if(k==='xmlns'){if(v!=='http://www.w3.org/2000/svg')return false;continue;}
      if(/url\s*\(|javascript:|https?:|[<>]/i.test(v))return false;
      if(k==='role'&&!['none','presentation'].includes(v))return false;
      if(k==='aria-hidden'&&v!=='true')return false;
      if(k==='focusable'&&v!=='false')return false;
    }
    return true;
  };
  const wrapperProof = (node,manual=false) => {
    const key=keyOf(node);
    const inner=node.parentElement, outer=inner?.parentElement;
    if(!key||key.kind!=='adskeeper'||!loader()||!node.isConnected||
       node.tagName!=='DIV'||getComputedStyle(node).position!=='static'||
       inner?.tagName!=='DIV'||outer?.tagName!=='DIV'||!neutral(inner)||!neutral(outer)||
       getComputedStyle(inner).position!=='relative'||getComputedStyle(outer).position!=='fixed'||
       outer.children.length!==1||inner.children.length<2||!neutral(node))return {reason:'topology'};
    // Do not select a box inside protected or ambiguous surrounding chrome.
    let p=outer.parentElement,depth=0;
    for(;p&&p!==document.body&&depth<12;p=p.parentElement,depth++)
      if(!neutral(p))return {reason:'protected'};
    if(p!==document.body)return {reason:'topology'};
    const nodes=[outer], creative=[], close=[];
    let scannedChildNodes=0;
    const isClose=n=>{
      if(!['BUTTON','DIV','SPAN'].includes(n.tagName))return false;
      if(n.tagName!=='BUTTON'&&n.children.length!==0)return false;
      const label=(n.getAttribute('aria-label')||n.getAttribute('title')||'').trim();
      if(label.length>32||n.childNodes.length>8)return false;
      let raw='';
      for(const c of n.childNodes){if(c.nodeType!==3)continue;
        if(c.textContent.length>32-raw.length)return false;
        raw+=c.textContent;
      }
      const text=raw.trim(),glyph=/^[×✕✖xX]$/;
      return /^(?:close|chiudi|fermer|cerrar)$/i.test(label) ? (!text||glyph.test(text)||/^(?:close|chiudi|fermer|cerrar)$/i.test(text)) :
        !label&&glyph.test(text);
    };
    for(let i=0;i<nodes.length;i++){
      const n=nodes[i];
      scannedChildNodes+=n.childNodes.length;
      if(scannedChildNodes>256)return {reason:'limit'};
      if(n.matches(protectedElements)||protectedWords.test(marker(n)))return {reason:'protected'};
      if(n.children.length>128-nodes.length)return {reason:'limit'};
      for(const child of n.children)nodes.push(child);
      if(!['DIV','SPAN','A','IMG','BUTTON'].includes(n.tagName)&&!(manual&&(isTypography(n)||isSvg(n))))return {reason:'tag'};
      if(n===node||n===inner||n===outer)continue;
      if(n.tagName==='A'){
        try{
          const u=new URL(n.getAttribute('href')||'');
          if(u.protocol!=='https:'||u.hostname!=='clck.adskeeper.com'||u.port||u.username||u.password)
            return {reason:'creative'};
          creative.push(n);
          if(creative.length>4)return {reason:'creative'};
        }catch{return {reason:'creative'};}
      }else if(!close.some(x=>x.contains(n))&&isClose(n))close.push(n);
      else if(n.tagName==='BUTTON')return {reason:'extra_button'};
    }
    if(!creative.length)return {reason:'creative'};
    if(close.length!==1)return {reason:'close'};
    const x=close[0];
    const branch=n=>{while(n.parentElement&&n.parentElement!==inner)n=n.parentElement;return n.parentElement===inner?n:null;};
    const creativeBranch=branch(creative[0]);
    if(!creativeBranch||creative.some(a=>branch(a)!==creativeBranch||a.contains(x)||x.contains(a)||node.contains(a))||
       creative.some(a=>creative.some(other=>other!==a&&a.contains(other)))||node.contains(x)||branch(x)===creativeBranch)return {reason:'creative'};
    // Multiple links are permitted only within one vendor creative group, as
    // observed for the image, headline and attribution of the same banner.
    // No unrelated branch, arbitrary interactive control, or meaningful
    // sibling text can be hidden along with the positive ad evidence.
    for(const n of nodes){
      const inCreative=creative.some(a=>a.contains(n)),inClose=x.contains(n),isCreative=creative.includes(n);
      if(!(n.contains(node)||creative.some(a=>n.contains(a))||n.contains(x)||inCreative||inClose))return {reason:'branch'};
      const presentation=manual&&isTypography(n),svg=manual&&isSvg(n);
      if(presentation&&(!inCreative||[...n.attributes].some(a=>(!['class','id','style','title'].includes(a.name)||a.value.length>256||/url\s*\(|javascript:|https?:/i.test(a.value)))))return {reason:'presentation'};
      if(svg&&(!inClose||!inertSvg(n)))return {reason:'presentation'};
      if(!isCreative&&n!==x&&!svg&&!neutral(n))return {reason:'protected'};
      if(isCreative||n===x){
        if(['role','aria-labelledby','aria-modal','aria-hidden','tabindex','contenteditable','hidden','inert'].some(name=>n.hasAttribute(name)))return {reason:'protected'};
      }
      if(n.tagName==='IMG'&&!inCreative)return {reason:'foreign_image'};
      for(const c of n.childNodes){
        if(c.nodeType!==3)continue;
        if(c.textContent.length>256)return {reason:'text_limit'};
        if(protectedWords.test(c.textContent))return {reason:'protected'};
        if(inClose&&c.textContent.trim()&&!/^(?:[×✕✖xX]|close|chiudi|fermer|cerrar)$/i.test(c.textContent.trim()))return {reason:'close_text'};
        if(!inCreative&&!inClose&&c.textContent.trim())return {reason:'outside_text'};
      }
    }
    return {reason:'candidate',key:{...key,kind:manual?'adskeeper-manual':'adskeeper-wrapper'},target:outer,creative,close:x};
  };
  const resolve = (node,manual=false) => {
    if(!manual){const direct=structural(node);if(direct)return {key:direct,target:node};}
    const wrapped=wrapperProof(node,manual);
    return wrapped.key?wrapped:null;
  };
  const boundedRect = (node,minWidth,minHeight) => {
    const css=getComputedStyle(node), rect=node.getBoundingClientRect();
    if(css.display==='none'||css.visibility!=='visible'||!(Number(css.opacity)>0)||
       rect.width<minWidth||rect.height<minHeight||rect.left<0||rect.top<0||
       rect.right>innerWidth||rect.bottom>innerHeight)return null;
    return rect;
  };
  const wrapperGeometry = (node,proof) => {
    if(!proof.key)return proof.reason;
    const rect=boundedRect(proof.target,100,35);
    const ads=proof.creative.map(a=>boundedRect(a,1,1)),close=boundedRect(proof.close,8,8);
    const inside=(a,b)=>a&&b&&b.left>=a.left&&b.top>=a.top&&b.right<=a.right&&b.bottom<=a.bottom;
    const markerRect=node.getBoundingClientRect();
    if(markerRect.width<100||markerRect.height<35||!(markerRect.left<0||markerRect.top<0||markerRect.right>innerWidth||markerRect.bottom>innerHeight))return 'marker_geometry';
    if(!rect||rect.width*rect.height>innerWidth*innerHeight*0.4)return 'outer_geometry';
    if(!ads.every(ad=>inside(rect,ad))||!ads.some(ad=>ad.width>=70&&ad.height>=25))return 'creative_geometry';
    if(!inside(rect,close)||close.width>100||close.height>100)return 'close_geometry';
    return 'shape_ok';
  };
  const inspect = (node,manual=false) => {
    const proof=resolve(node,manual);
    if(!proof)return null;
    const {key,target}=proof;
    if(['adskeeper-wrapper','adskeeper-manual'].includes(key.kind)&&wrapperGeometry(node,proof)!=='shape_ok')return null;
    const css = getComputedStyle(target), rect = target.getBoundingClientRect();
    if (css.display === 'none' || !(Number(css.opacity) > 0) || rect.width < 100 || rect.height < 35 ||
        rect.left < 0 || rect.top < 0 || rect.right > innerWidth || rect.bottom > innerHeight ||
        rect.width * rect.height > innerWidth * innerHeight * 0.4) return null;
    return {...proof,key,rect,target};
  };
  const select = (wanted,pick=null) => {
    const manual=manualKind(wanted)||pick!==null;
    if(manual&&!/^\/manga\/[A-Za-z0-9._~-]{1,128}\/chapter[-_][0-9][0-9A-Za-z._-]{0,23}\/?$/.test(location.pathname))return {status:'none'};
    const all = document.querySelectorAll(selector);
    if (all.length > 96) return {status:'ambiguous'};
    const candidates=manual?[...all].filter(n=>rawSlot(n)[0]==='adskeeper'):[...all];
    if(manual&&candidates.length>1)return {status:'ambiguous'};
    const eligible = candidates.map(node=>({node,proof:inspect(node,manual)}))
      .filter(x=>x.proof && (!wanted || equal(wanted,x.proof.key)));
    // A duplicated marker is ambiguous even if one of its boxes is invisible or malformed.
    if (eligible.length !== 1) return {status:eligible.length ? 'ambiguous' : 'none'};
    if ([...all].filter(node=>sameSlot(node,eligible[0].proof.key)).length !== 1) return {status:'ambiguous'};
    const chosen=eligible[0];
    let pickedAnchor=null;
    if(pick!==null){
      if(!Number.isFinite(pick.x)||!Number.isFinite(pick.y)||pick.x<0||pick.x>=1||pick.y<0||pick.y>=1)return {status:'none'};
      const hit=document.elementFromPoint(pick.x*innerWidth,pick.y*innerHeight);
      pickedAnchor=hit&&chosen.proof.creative?.find(a=>a.contains(hit));
      if(!pickedAnchor)return {status:'none'};
    }
    return {status:'selected',marker:chosen.node,node:chosen.proof.target,proof:chosen.proof,pickedAnchor};
  };
  // Explicit native opt-in only after a failed preview. This is observation,
  // not an expanded hide selector. Every returned value is a bounded enum or
  // count/boolean. No raw marker, slot, URL, text, frame document or coordinates.
  if (command === 'diagnose') {
    const scripts = document.querySelectorAll('script[src^="https://jsc.adskeeper.com/site/"]');
    const related = document.querySelectorAll('script[src^="https://jsc.adskeeper.com/"],script[src^="https://adskeeper.com/"],script[src^="https://www.adskeeper.com/"]');
    const rawLoader = scripts.length===1 ? (scripts[0].getAttribute('src')||'') : '';
    const loaderState = loader() ? 'exact' : scripts.length > 1 ? 'multiple' :
      /^https:\/\/jsc\.adskeeper\.com\/site\/\d{1,12}\.js\?/.test(rawLoader) ? 'query' :
      /^https:\/\/jsc\.adskeeper\.com\/site\/\d{1,12}\.js#/.test(rawLoader) ? 'fragment' :
      scripts.length === 1 ? 'shape' : related.length ? 'other' : 'none';
    const diagnosticSelector = '[data-type="_mgwidget"],div[data-ad-slot][aria-label],section[data-ad-slot][aria-label],aside[data-ad-slot][aria-label],iframe[src^="https://jsc.adskeeper.com/"],iframe[src^="https://adskeeper.com/"],iframe[src^="https://www.adskeeper.com/"]' +
      (loaderState === 'none' ? '' : ',div[data-widget-id]');
    const all = document.querySelectorAll(diagnosticSelector);
    if (all.length > 96) return {status:'diagnostic',loader:loaderState,count:96,truncated:true,rows:[]};
    const normal = document.querySelectorAll(selector);
    const tag = n => ['DIV','SPAN','SECTION','ASIDE','IFRAME','BODY','MAIN','ARTICLE','HEADER','FOOTER','NAV','DIALOG'].includes(n?.tagName) ? n.tagName : 'OTHER';
    const position = n => {
      const p=getComputedStyle(n).position;
      return ['fixed','sticky','static','relative','absolute'].includes(p) ? p : 'other';
    };
    const findProtected = (n,desc) => {
      if(n.matches(protectedElements))return {node:n};
      if(!desc)return {};
      // Inspect a bounded number of element references only. If the subtree
      // exceeds the cap, don't infer absence of protected content.
      const queue=[]; let limited=false, sampled=0;
      const add=parent=>{
        const remaining=128-sampled-queue.length;
        if(parent.children.length>remaining)limited=true;
        for(let i=0;i<Math.min(parent.children.length,remaining);i++)queue.push(parent.children[i]);
      };
      add(n);
      while(queue.length&&sampled<128){
        const current=queue.shift();sampled++;
        if(current.matches(protectedElements))return {node:current};
        add(current);
      }
      return limited?{limited:true}:{};
    };
    const protection = (n,desc) => {
      const result=findProtected(n,desc), found=result.node;
      if(result.limited)return 'uninspected';
      if (!found) return protectedWords.test(marker(n)) ? 'marker' : 'none';
      if (['IFRAME','FRAME','OBJECT','EMBED'].includes(found.tagName)) return 'frame';
      if (['VIDEO','AUDIO','CANVAS'].includes(found.tagName)) return 'media';
      if (['FORM','INPUT','TEXTAREA','SELECT'].includes(found.tagName)) return 'form';
      return 'semantic';
    };
    const geometry = n => {
      const css=getComputedStyle(n), r=n.getBoundingClientRect();
      if(css.display==='none'||css.visibility!=='visible'||!(Number(css.opacity)>0))return 'hidden';
      if(r.width<100||r.height<35)return 'small';
      if(r.left<0||r.top<0||r.right>innerWidth||r.bottom>innerHeight)return 'offscreen';
      if(r.width*r.height>innerWidth*innerHeight*0.4)return 'large';
      return 'bounded';
    };
    const reason = n => {
      if(!n.isConnected||!n.matches(selector)||!keyOf(n))return 'marker';
      const key=keyOf(n);
      if(key.kind==='adskeeper'&&!loader())return 'loader';
      if(n.matches(protectedElements))return 'protected_self';
      const protectedScan=findProtected(n,true);
      if(protectedScan.node)return 'protected_descendant';
      if(protectedScan.limited)return 'scan_limit';
      if(protectedWords.test(marker(n)))return 'protected_marker';
      if(['role','aria-labelledby','aria-modal','aria-hidden','tabindex','contenteditable','hidden','inert'].some(name=>n.hasAttribute(name)))return 'protected_attr';
      const p=n.parentElement;
      if(p!==document.body&&!(p?.tagName==='DIV'&&p.parentElement===document.body&&neutral(p)))return 'parent_topology';
      if(!['fixed','sticky'].includes(position(n)))return 'position';
      if(getComputedStyle(n).visibility!=='visible')return 'visibility';
      const g=geometry(n);
      return g==='bounded'?'shape_ok':g;
    };
    const rows=[...all].slice(0,4).map(n=>{
      const kind=n.tagName==='IFRAME'?'vendor_frame':n.getAttribute('data-type')==='_mgwidget'?'widget':
        n.hasAttribute('data-ad-slot')?'labeled':'widget_id';
      const key=keyOf(n);
      const numeric=slot(n.getAttribute(kind==='labeled'?'data-ad-slot':'data-widget-id'));
      const duplicate=!!key&&(normal.length>96||[...normal].filter(x=>sameSlot(x,key)).length>1);
      const ancestors=[];
      for(let p=n.parentElement;p&&ancestors.length<4;p=p.parentElement){
        const pos=position(p);
        ancestors.push({tag:tag(p),position:pos,neutral:neutral(p),
          children:p.children.length===0?'zero':p.children.length===1?'one':'many',
          protection:protection(p,p!==document.body&&['fixed','sticky'].includes(pos))});
        if(p===document.body)break;
      }
      return {marker:kind,tag:tag(n),position:position(n),geometry:geometry(n),reject:reason(n),
        protection:protection(n,true),numeric,duplicate,ancestors,wrapper:kind==='widget'?wrapperGeometry(n,wrapperProof(n)):'not_applicable',manualWrapper:kind==='widget'?wrapperGeometry(n,wrapperProof(n,true)):'not_applicable'};
    });
    return {status:'diagnostic',loader:loaderState,count:all.length,truncated:all.length>rows.length,rows};
  }
  const previous = window[stateKey];
  if (command === 'undo' || command === 'cancel') {
    if (previous?.page === expected && typeof previous.cleanup === 'function') previous.cleanup();
    return unavailable('restored');
  }
  if (['preview','pick'].includes(command) && previous?.page === expected) previous.cleanup?.();
  const owns = node => node.style.getPropertyValue('display') === 'none'
    && node.style.getPropertyPriority('display') === 'important';
  const makeState = selected => {
    const state = {page:expected,node:selected.node,marker:selected.marker,key:selected.proof.key,phase:'preview',
      pickedAnchor:selected.pickedAnchor,previewRect:selected.proof.rect,
      prior:null,outline:null,timer:null,observer:null,debounce:null,replaced:false,active:true};
    const restore = () => {
      if (state.prior && owns(state.node)) {
        const [value,priority] = state.prior;
        if (value) state.node.style.setProperty('display',value,priority);
        else state.node.style.removeProperty('display');
      }
      state.prior = null;
    };
    state.cleanup = () => {
      if (!state.active) return;
      state.active = false;
      restore();
      state.outline?.remove(); state.outline = null;
      state.observer?.disconnect();
      if (state.timer !== null) clearInterval(state.timer);
      if (state.debounce !== null) clearTimeout(state.debounce);
      window.removeEventListener('pagehide',state.cleanup);
      window.removeEventListener('resize',state.cleanup);
      if (window[stateKey] === state) delete window[stateKey];
    };
    state.hide = () => {
      if (!state.active || window[stateKey] !== state) return false;
      state.outline?.remove(); state.outline = null;
      state.prior = [state.node.style.getPropertyValue('display'),state.node.style.getPropertyPriority('display')];
      state.node.style.setProperty('display','none','important');
      if (!owns(state.node) || state.node.getClientRects().length !== 0) {
        state.cleanup(); return false;
      }
      state.phase = 'hidden';
      return true;
    };
    const check = () => {
      if (!state.active || window[stateKey] !== state) return;
      if (state.debounce !== null) clearTimeout(state.debounce);
      state.debounce = null;
      if (location.href !== expected) { state.cleanup(); return; }
      if (!visible() || state.phase !== 'hidden') return;
      const all = document.querySelectorAll(selector);
      const same = all.length <= 96 ? [...all].filter(node=>sameSlot(node,state.key)) : [];
      if (all.length > 96 || same.length > 1 || (manualKind(state.key)&&[...all].filter(n=>rawSlot(n)[0]==='adskeeper').length>1) ||
          (state.node.isConnected && (!state.marker.isConnected || resolve(state.marker,manualKind(state.key))?.target!==state.node || !equal(resolve(state.marker,manualKind(state.key))?.key,state.key) || !owns(state.node)))) {
        state.cleanup(); return;
      }
      if (state.node.isConnected) return;
      // Only a unique newly visible replacement in the same slot can be hidden.
      // Don't override a page-owned change on the original node; disarm after one replacement.
      if (state.replaced || same.length !== 1) return;
      const choice = select(state.key);
      if (choice.status !== 'selected') return;
      restore();
      state.node = choice.node;
      state.marker = choice.marker;
      state.replaced = true;
      if (!state.hide()) return;
      observe();
    };
    const observe = () => {
      state.observer?.disconnect();
      state.observer = new MutationObserver(()=>{
        if (state.active && window[stateKey] === state && state.debounce === null) state.debounce = setTimeout(check,180);
      });
      state.observer.observe(document.body,{childList:true});
      const parent = state.node.parentElement;
      if (parent && parent !== document.body) state.observer.observe(parent,{childList:true,attributes:true});
      state.observer.observe(state.node,{subtree:true,childList:true,attributes:true,
        characterData:true,...(manualKind(state.key)?{}:{attributeFilter:['href','id','class','style','role','aria-label','aria-labelledby','aria-modal','aria-hidden','tabindex','hidden','inert','contenteditable','title','data-type','data-widget-id','data-ad-slot','src']})});
    };
    state.start = () => {
      observe();
      // Same-document pushState need not dispatch popstate. Never carry the
      // previous document's style across a route change; no DOM reads when hidden.
      let ticks = 0;
      state.timer = setInterval(()=>{
        if (location.href !== expected || (state.phase === 'preview' && ++ticks >= 60)) state.cleanup();
        else if (state.phase === 'hidden' && visible()) check();
      },1000);
      window.addEventListener('pagehide',state.cleanup,{once:true});
      window.addEventListener('resize',state.cleanup,{once:true});
    };
    window[stateKey] = state;
    return state;
  };
  if (command === 'preview' || command === 'pick') {
    if(command==='pick'&&(!requested||typeof requested!=='object'))return unavailable('none');
    const choice = select(null,command==='pick'?requested:null);
    if (choice.status !== 'selected') return unavailable(choice.status);
    const state = makeState(choice), r = choice.proof.rect;
    const outline = document.createElement('div');
    for (const [name,value] of Object.entries({all:'initial',display:'block',position:'fixed',
      left:r.left+'px',top:r.top+'px',width:r.width+'px',height:r.height+'px',
      'box-sizing':'border-box',border:'3px solid #785aff','z-index':'2147483647','pointer-events':'none'}))
      outline.style.setProperty(name,value,'important');
    document.body.append(outline); state.outline = outline;
    state.start();
    return {status:'preview',rule:state.key};
  }
  if (command === 'hide') {
    if (!previous || previous.page !== expected || previous.phase !== 'preview' || !equal(previous.key,requested)) return unavailable('changed');
    const fresh = select(requested);
    if (fresh.status !== 'selected' || fresh.node !== previous.node || fresh.marker !== previous.marker || (manualKind(previous.key)&&(!previous.pickedAnchor?.isConnected||!fresh.proof.creative?.includes(previous.pickedAnchor)||
        ['left','top','width','height'].some(k=>Math.abs(fresh.proof.rect[k]-previous.previewRect[k])>2)))) {
      previous.cleanup(); return unavailable('changed');
    }
    return previous.hide() ? {status:'hidden',rule:previous.key} : unavailable('changed');
  }
  if (command === 'recall') {
    if (previous?.page === expected && previous.phase === 'hidden') return {status:'hidden',rule:previous.key};
    if (previous) return unavailable('changed');
    const choice = select(requested);
    if (!requested || choice.status !== 'selected') return unavailable(choice.status);
    const state = makeState(choice);
    if (!state.hide()) return unavailable('changed');
    state.start();
    return {status:'hidden',rule:state.key};
  }
  return unavailable('unavailable');
}
