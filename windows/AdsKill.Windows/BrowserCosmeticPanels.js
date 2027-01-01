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
  const sameSlot = (node,key) => {const raw=rawSlot(node);return raw[0]===key.kind && raw[1]===key.slot;};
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
  const inspect = node => {
    const key = structural(node);
    if (!key) return null;
    const css = getComputedStyle(node), rect = node.getBoundingClientRect();
    if (css.display === 'none' || !(Number(css.opacity) > 0) || rect.width < 100 || rect.height < 35 ||
        rect.left < 0 || rect.top < 0 || rect.right > innerWidth || rect.bottom > innerHeight ||
        rect.width * rect.height > innerWidth * innerHeight * 0.4) return null;
    return {key,rect};
  };
  const select = wanted => {
    const all = document.querySelectorAll(selector);
    if (all.length > 96) return {status:'ambiguous'};
    const eligible = [...all].map(node=>({node,proof:inspect(node)}))
      .filter(x=>x.proof && (!wanted || equal(wanted,x.proof.key)));
    // A duplicated marker is ambiguous even if one of its boxes is invisible or malformed.
    if (eligible.length !== 1) return {status:eligible.length ? 'ambiguous' : 'none'};
    if ([...all].filter(node=>sameSlot(node,eligible[0].proof.key)).length !== 1) return {status:'ambiguous'};
    return {status:'selected',...eligible[0]};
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
        protection:protection(n,true),numeric,duplicate,ancestors};
    });
    return {status:'diagnostic',loader:loaderState,count:all.length,truncated:all.length>rows.length,rows};
  }
  const previous = window[stateKey];
  if (command === 'undo' || command === 'cancel') {
    if (previous?.page === expected && typeof previous.cleanup === 'function') previous.cleanup();
    return unavailable('restored');
  }
  if (command === 'preview' && previous?.page === expected) previous.cleanup?.();
  const owns = node => node.style.getPropertyValue('display') === 'none'
    && node.style.getPropertyPriority('display') === 'important';
  const makeState = selected => {
    const state = {page:expected,node:selected.node,key:selected.proof.key,phase:'preview',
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
      if (all.length > 96 || same.length > 1 ||
          (state.node.isConnected && (!equal(structural(state.node),state.key) || !owns(state.node)))) {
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
        attributeFilter:['id','class','style','role','aria-label','aria-labelledby','aria-modal','aria-hidden','tabindex','hidden','inert','contenteditable','title','data-type','data-widget-id','data-ad-slot','src']});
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
  if (command === 'preview') {
    const choice = select(null);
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
    if (fresh.status !== 'selected' || fresh.node !== previous.node) {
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
