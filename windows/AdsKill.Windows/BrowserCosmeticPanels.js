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
  const sameSlot = (node,key) => {const raw=rawSlot(node);return raw[0]===(['adskeeper-wrapper','adskeeper-manual','adskeeper-shadow'].includes(key.kind)?'adskeeper':key.kind) && raw[1]===key.slot;};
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
  const manualKind=key=>['adskeeper-manual','adskeeper-shadow'].includes(key?.kind);
  const modeFor=key=>key?.kind==='adskeeper-shadow'?'shadow':key?.kind==='adskeeper-manual'?'manual':'strict';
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
  // Separate manual-only shape from the observed public Edge installation:
  // two direct loader/init siblings; close's exact direct-only handler
  // identifies its fixed grandparent, but is NEVER invoked. The creative
  // lies in a single open author shadow root, not in the light DOM.
  const shadowProof = (node,diagnostic=false) => {
    const key=keyOf(node),inner=node.parentElement,outer=inner?.parentElement;
    if(!key||key.kind!=='adskeeper'||!loader()||!node.isConnected||
       node.tagName!=='DIV'||inner?.tagName!=='DIV'||outer?.tagName!=='DIV'||
       !neutral(node)||!neutral(inner)||!neutral(outer)||outer.children.length!==1||
       getComputedStyle(node).position!=='static'||getComputedStyle(inner).position!=='relative'||
       getComputedStyle(outer).position!=='fixed'||inner.children.length!==4)return {reason:'shadow_topology'};
    let p=outer.parentElement,depth=0;
    for(;p&&p!==document.body&&depth<12;p=p.parentElement,depth++)if(!neutral(p))return {reason:'protected'};
    if(p!==document.body)return {reason:'shadow_topology'};
    const [close,load,mark,init]=[...inner.children];
    const onlyAttrs=(n,names)=>[...n.attributes].every(a=>names.includes(a.name.toLowerCase()));
    const onlyWhitespace=n=>n.childNodes.length<=32&&[...n.childNodes].every(c=>c.nodeType!==3||c.textContent.length<=256&&!c.textContent.trim());
    const notRendered=n=>n.getClientRects().length===0&&getComputedStyle(n).display==='none';
    if(mark!==node||!onlyWhitespace(inner)||node.children.length!==0||!onlyWhitespace(node))return {reason:'shadow_topology'};
    // Recognize exact direct-only handler grammar; it is evidence of the box
    // selected by the publisher's close, not permission to run page code.
    const handler=/^\s*this\.parentNode\.parentNode\.style\.display\s*=\s*(['"])none\1\s*;?\s*$/;
    if(close.tagName!=='BUTTON'||close.children.length!==0||close.getAttribute('type')!=='button'||
       !/^(?:close|chiudi|fermer|cerrar)$/i.test((close.getAttribute('aria-label')||'').trim())||
       !/^[×✕✖xX]$/.test((close.textContent||'').trim())||
       !onlyAttrs(close,['type','class','id','aria-label','title','onclick'])||
       protectedWords.test(marker(close))||!handler.test(close.getAttribute('onclick')||''))return {reason:'shadow_close'};
    const boot=/^\s*\(function\s*\(w\s*,\s*q\)\s*\{\s*w\[q\]\s*=\s*w\[q\]\s*\|\|\s*\[\]\s*;\s*w\[q\]\.push\s*\(\s*\[\s*(['"])_mgc\.load\1\s*\]\s*\)\s*;?\s*\}\s*\)\s*\(\s*window\s*,\s*(['"])_mgq\2\s*\)\s*;?\s*$/;
    if(load.tagName!=='SCRIPT'||!onlyAttrs(load,['src','async'])||!load.hasAttribute('async')||
       !/^https:\/\/jsc\.adskeeper\.com\/site\/\d{1,12}\.js$/.test(load.getAttribute('src')||'')||
       !onlyWhitespace(load)||!notRendered(load)||init.tagName!=='SCRIPT'||init.attributes.length!==0||
       (init.textContent||'').length>256||!boot.test(init.textContent||'')||!notRendered(init))return {reason:'shadow_bootstrap'};
    const root=node.shadowRoot,uid=node.getAttribute('data-uid')||'';
    if(!root||root.mode!=='open'||root.host!==node||root.children.length!==1||!onlyWhitespace(root)||
       !/^[a-f0-9]{4,16}$/.test(uid))return {reason:'shadow_root'};
    const container=root.children[0];
    if(container.tagName!=='DIV'||container.id!=='mgw'+key.slot+'_'+uid||!neutral(container)||
       container.children.length!==5||!onlyWhitespace(container))return {reason:'shadow_topology'};
    const [styleA,styleB,styleC,contents,vendorScript]=[...container.children];
    const expectedStyles=['main_','ssp_doubleclick_','new-mcvideo-styles_'];
    if([styleA,styleB,styleC].some((n,i)=>n.tagName!=='STYLE'||!onlyAttrs(n,['id','class','type'])||
        n.id!==expectedStyles[i]+uid||n.getAttribute('class')!=='AdskeeperC'+key.slot||
        n.getAttribute('type')!=='text/css'||!notRendered(n))){
      // This second evaluation is available only in the explicit local
      // diagnostic. It cannot change the matching refusal above.
      if(diagnostic)for(const [i,n] of [styleA,styleB,styleC].entries()){
        const issue=n.tagName!=='STYLE'?'tag':!onlyAttrs(n,['id','class','type'])?'attrs':
          n.id!==expectedStyles[i]+uid?'id':n.getAttribute('class')!=='AdskeeperC'+key.slot?'class':
          n.getAttribute('type')!=='text/css'?'type':n.getClientRects().length!==0?'rect':
          getComputedStyle(n).display!=='none'?'display':null;
        if(issue)return {reason:'shadow_metadata',metadataDetail:'style'+i+'_'+issue};
      }
      return {reason:'shadow_metadata',...(diagnostic?{metadataDetail:'changed'}:{})};
    }
    // Only the observed vendor metadata, with exact host/path and bounded
    // single numeric cache-buster. No resource fetch or script execution.
    if(vendorScript.tagName!=='SCRIPT'||!onlyAttrs(vendorScript,['src','type','charset','async'])||
       vendorScript.getAttribute('type')!=='text/javascript'||vendorScript.getAttribute('charset')!=='utf-8'||
       !vendorScript.hasAttribute('async')||!/^https:\/\/cm\.adskeeper\.com\/i\.js\?cbuster=[0-9]{1,22}$/.test(vendorScript.getAttribute('src')||'')||
       !onlyWhitespace(vendorScript)||!notRendered(vendorScript)){
      if(diagnostic){
        const n=vendorScript,src=n.getAttribute('src')||'',prefix='https://cm.adskeeper.com/',route=prefix+'i.js?';
        const sourceIssue=()=>{
          if(!src.startsWith('https://'))return 'script_source_scheme';
          if(!src.startsWith(prefix))return 'script_source_host';
          if(!src.startsWith(route))return 'script_source_path';
          // Only a finite label crosses to the native diagnostic. Bound
          // this diagnostic inspection, never disclose a token or exact length.
          if(src.length>route.length+128)return 'script_source_length';
          const query=src.slice(route.length);
          if(!/^cbuster=[0-9]+$/.test(query))return 'script_source_query';
          if(query.length>8+22)return 'script_source_digits_over';
          return null;
        };
        const issue=n.tagName!=='SCRIPT'?'script_tag':!onlyAttrs(n,['src','type','charset','async'])?'script_attrs':
          n.getAttribute('type')!=='text/javascript'?'script_type':n.getAttribute('charset')!=='utf-8'?'script_charset':
          !n.hasAttribute('async')?'script_async':sourceIssue()||
          (!onlyWhitespace(n)?'script_text':n.getClientRects().length!==0?'script_rect':getComputedStyle(n).display!=='none'?'script_display':null);
        return {reason:'shadow_metadata',metadataDetail:issue||'changed'};
      }
      return {reason:'shadow_metadata'};
    }
    if(contents.tagName!=='DIV'||!neutral(contents)||contents.children.length!==1)return {reason:'shadow_topology'};
    const group=contents.children[0];
    if(group.tagName!=='DIV'||!group.classList.contains('mgbox')||group.getAttribute('data-template-type')!=='container'||group.children.length!==2)return {reason:'shadow_topology'};
    const [header,teaser]=[...group.children];
    if(header.tagName!=='DIV'||!header.classList.contains('mgheader')||header.getAttribute('data-template-type')!=='header'||
       teaser.tagName!=='DIV'||!teaser.classList.contains('mgline')||!teaser.classList.contains('teaser')||
       teaser.getAttribute('data-widget')!==key.slot||teaser.children.length!==1)return {reason:'shadow_topology'};
    const card=teaser.children[0];
    if(card.tagName!=='DIV'||!card.classList.contains('image-with-text')||card.children.length!==2)return {reason:'shadow_topology'};
    const [image,text]=[...card.children];
    if(image.tagName!=='DIV'||!image.classList.contains('mcimg')||text.tagName!=='DIV'||!text.classList.contains('text-elements'))return {reason:'shadow_topology'};
    const nodes=[container],anchors=[];
    let scanned=0;
    for(let i=0;i<nodes.length;i++){
      const n=nodes[i];
      if(n.shadowRoot||n.matches(protectedElements)||protectedWords.test(marker(n)))return {reason:'protected'};
      if(n.children.length>128-nodes.length)return {reason:'limit'};
      scanned+=n.childNodes.length;if(scanned>256)return {reason:'limit'};
      for(const child of n.children)nodes.push(child);
      if([styleA,styleB,styleC,vendorScript].includes(n))continue;
      if(n.namespaceURI!=='http://www.w3.org/1999/xhtml'||!['DIV','SPAN','A','IMG','P','H1','H2','H3','H4','H5','H6','STRONG','EM','B','I','SMALL','BR'].includes(n.tagName))return {reason:'shadow_tag'};
      if([...n.attributes].some(a=>/^on/i.test(a.name)))return {reason:'shadow_interactive'};
      if(n.tagName==='A'){
        if(!teaser.contains(n)||header.contains(n))return {reason:'shadow_branch'};
        try{
          const u=new URL(n.getAttribute('href')||'');
          if(u.protocol!=='https:'||u.hostname!=='clck.adskeeper.com'||u.port||u.username||u.password)return {reason:'creative'};
          anchors.push(n);if(anchors.length>6)return {reason:'creative'};
        }catch{return {reason:'creative'};}
      }
      if(!neutral(n)&&n.tagName!=='A')return {reason:'protected'};
      if(n.tagName==='A'&&['role','aria-labelledby','aria-modal','aria-hidden','tabindex','contenteditable','hidden','inert'].some(name=>n.hasAttribute(name)))return {reason:'protected'};
    }
    if(!anchors.length||!anchors.some(a=>image.contains(a))||!anchors.some(a=>text.contains(a))||
       anchors.some(a=>anchors.some(other=>other!==a&&a.contains(other))))return {reason:'creative'};
    // All visual branches must lead to the verified link group. The known
    // empty header is allowed only as an empty/pure neutral branch, not content.
    for(const n of nodes){
      if([styleA,styleB,styleC,vendorScript].includes(n))continue;
      const inAnchor=anchors.some(a=>a.contains(n)),towardsAnchor=anchors.some(a=>n.contains(a));
      const inHeader=header.contains(n);
      const emptyBranch=!n.children.length&&[...n.childNodes].every(c=>c.nodeType!==3||c.textContent.length<=256&&!c.textContent.trim());
      if(!inAnchor&&!towardsAnchor&&!inHeader&&!emptyBranch)return {reason:'shadow_branch'};
      if(inHeader&&!['DIV','SPAN'].includes(n.tagName))return {reason:'shadow_branch'};
      if(n.tagName==='IMG'&&!inAnchor)return {reason:'foreign_image'};
      for(const c of n.childNodes){
        if(c.nodeType!==3)continue;
        if(c.textContent.length>256)return {reason:'text_limit'};
        if(protectedWords.test(c.textContent))return {reason:'protected'};
        if(!inAnchor&&c.textContent.trim())return {reason:'outside_text'};
      }
    }
    return {reason:'candidate',key:{...key,kind:'adskeeper-shadow'},target:outer,creative:anchors,close,root,marker:node,
      visualNodes:nodes.filter(n=>![styleA,styleB,styleC,vendorScript].includes(n)),header};
  };
  const resolve = (node,mode='strict') => {
    if(mode==='shadow'){const shadow=shadowProof(node);return shadow.key?shadow:null;}
    if(mode==='strict'){const direct=structural(node);if(direct)return {key:direct,target:node};}
    const wrapped=wrapperProof(node,mode!=='strict');
    if(wrapped.key)return wrapped;
    if(mode==='pick'){const shadow=shadowProof(node);if(shadow.key)return shadow;}
    return null;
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
  const shadowGeometry = proof => {
    if(!proof.key)return proof.reason;
    const rect=boundedRect(proof.target,100,35),close=boundedRect(proof.close,8,8);
    const inside=(a,b)=>a&&b&&b.left>=a.left&&b.top>=a.top&&b.right<=a.right&&b.bottom<=a.bottom;
    if(!rect||rect.width*rect.height>innerWidth*innerHeight*0.4)return 'outer_geometry';
    if(!inside(rect,close)||close.width>100||close.height>100)return 'close_geometry';
    const visibleAnchors=[];
    for(const a of proof.creative){
      const r=a.getBoundingClientRect(),css=getComputedStyle(a);
      if(css.display==='none'||css.visibility!=='visible'||!(Number(css.opacity)>0)||!r.width||!r.height)continue;
      if(!inside(rect,boundedRect(a,1,1)))return 'creative_geometry';
      const hit=proof.root.elementFromPoint(r.left+r.width/2,r.top+r.height/2);
      if(!hit||!a.contains(hit))return 'shadow_visual';
      visibleAnchors.push(a);
    }
    if(!visibleAnchors.length||visibleAnchors.length>4||!visibleAnchors.some(a=>{const r=a.getBoundingClientRect();return r.width>=70&&r.height>=25;}))return 'creative_geometry';
    // Unaccounted visible leaves (including visible opaque closed-root hosts)
    // cannot be hidden on the strength of the known ad alone. A hidden closed
    // root on a known ordinary element remains unobservable by the DOM API.
    for(const n of proof.visualNodes){
      const r=n.getBoundingClientRect(),c=getComputedStyle(n);
      const visible=c.display!=='none'&&c.visibility==='visible'&&Number(c.opacity)>0&&r.width>0&&r.height>0;
      if(!visible)continue;
      const inAnchor=proof.creative.some(a=>a!==n&&a.contains(n));
      const opaqueLeaf=inAnchor&&['DIV','SPAN','P','H1','H2','H3','H4','H5','H6','STRONG','EM','B','I','SMALL'].includes(n.tagName)&&
        n.children.length===0&&[...n.childNodes].every(c=>c.nodeType!==3||!c.textContent.trim());
      if(opaqueLeaf||!proof.creative.some(a=>a.contains(n)||n.contains(a)))return 'shadow_visual';
    }
    return 'shape_ok';
  };
  const inspect = (node,mode='strict') => {
    const proof=resolve(node,mode);
    if(!proof)return null;
    const {key,target}=proof;
    if(['adskeeper-wrapper','adskeeper-manual'].includes(key.kind)&&wrapperGeometry(node,proof)!=='shape_ok')return null;
    if(key.kind==='adskeeper-shadow'&&shadowGeometry(proof)!=='shape_ok')return null;
    const css = getComputedStyle(target), rect = target.getBoundingClientRect();
    if (css.display === 'none' || !(Number(css.opacity) > 0) || rect.width < 100 || rect.height < 35 ||
        rect.left < 0 || rect.top < 0 || rect.right > innerWidth || rect.bottom > innerHeight ||
        rect.width * rect.height > innerWidth * innerHeight * 0.4) return null;
    return {...proof,key,rect,target};
  };
  const select = (wanted,pick=null) => {
    const manual=manualKind(wanted)||pick!==null,mode=pick!==null?'pick':modeFor(wanted);
    if(manual&&!/^\/manga\/[A-Za-z0-9._~-]{1,128}\/chapter[-_][0-9][0-9A-Za-z._-]{0,23}\/?$/.test(location.pathname))return {status:'none'};
    const all = document.querySelectorAll(selector);
    if (all.length > 96) return {status:'ambiguous'};
    const candidates=manual?[...all].filter(n=>rawSlot(n)[0]==='adskeeper'):[...all];
    if(manual&&candidates.length>1)return {status:'ambiguous'};
    const eligible = candidates.map(node=>({node,proof:inspect(node,mode)}))
      .filter(x=>x.proof && (!wanted || equal(wanted,x.proof.key)));
    // A duplicated marker is ambiguous even if one of its boxes is invisible or malformed.
    if (eligible.length !== 1) return {status:eligible.length ? 'ambiguous' : 'none'};
    if ([...all].filter(node=>sameSlot(node,eligible[0].proof.key)).length !== 1) return {status:'ambiguous'};
    const chosen=eligible[0];
    let pickedAnchor=null;
    if(pick!==null){
      if(!Number.isFinite(pick.x)||!Number.isFinite(pick.y)||pick.x<0||pick.x>=1||pick.y<0||pick.y>=1)return {status:'none'};
      const x=pick.x*innerWidth,y=pick.y*innerHeight,topHit=document.elementFromPoint(x,y);
      let hit=topHit;
      if(chosen.proof.root){
        // document.elementFromPoint retargets a real shadow hit to its host.
        if(!topHit||(topHit!==chosen.proof.marker&&!chosen.proof.root.contains(topHit)))return {status:'none'};
        hit=chosen.proof.root.elementFromPoint(x,y);
      }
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
      const shadow=kind==='widget'?shadowProof(n,true):null;
      return {marker:kind,tag:tag(n),position:position(n),geometry:geometry(n),reject:reason(n),
        protection:protection(n,true),numeric,duplicate,ancestors,wrapper:kind==='widget'?wrapperGeometry(n,wrapperProof(n)):'not_applicable',manualWrapper:kind==='widget'?wrapperGeometry(n,wrapperProof(n,true)):'not_applicable',
        shadowWrapper:shadow?shadowGeometry(shadow):'not_applicable',shadowMetadata:shadow?.metadataDetail||'not_applicable'};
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
      pickedAnchor:selected.pickedAnchor,previewRect:selected.proof.rect,root:selected.proof.root||null,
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
          (state.node.isConnected && (!state.marker.isConnected || resolve(state.marker,modeFor(state.key))?.target!==state.node || !equal(resolve(state.marker,modeFor(state.key))?.key,state.key) || (state.root&&state.marker.shadowRoot!==state.root) || !owns(state.node)))) {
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
      state.root=choice.proof.root||null;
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
      if(state.root)state.observer.observe(state.root,{subtree:true,childList:true,attributes:true,characterData:true});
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
    if (fresh.status !== 'selected' || fresh.node !== previous.node || fresh.marker !== previous.marker || (previous.root&&fresh.proof.root!==previous.root) || (manualKind(previous.key)&&(!previous.pickedAnchor?.isConnected||!fresh.proof.creative?.includes(previous.pickedAnchor)||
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
