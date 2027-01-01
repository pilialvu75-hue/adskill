'use strict';
(() => {
  const page = location.href;
  const stateKey = '__adskillExplicitCosmetic';
  const visible = () => window === window.top && location.href === page
      && document.visibilityState === 'visible';
  if (!visible()) return;
  if (typeof globalThis[stateKey] === 'function') { globalThis[stateKey](); return; }
  const legacyVendorHost = /^(?:www\.)?manhuaplus\.com$/.test(location.hostname);
  const vendorPanel = 'div.pubadx-adcash-sticky,ins.pubadx-slot[data-zoneid],div[class^="pax3wrap-"],div[class*=" pax3wrap-"]';
  const verifiedVendorMarker = node => legacyVendorHost && (
    node.matches('div.pubadx-adcash-sticky') ||
    (node.matches('ins.pubadx-slot[data-zoneid]') && /^\d{1,12}$/.test(node.getAttribute('data-zoneid') || '')) ||
    (node.matches('div[class^="pax3wrap-"],div[class*=" pax3wrap-"]') &&
      [...node.classList].some(token => /^pax3wrap-[a-z0-9]{2,30}$/.test(token)))
  );
  const standardPanel = 'aside[aria-label],aside[data-ad-slot],aside[data-app-promotion]';
  // Publishing templates also use DIV/SECTION; require both an ad slot and an exact ad label.
  const explicitAdContainer = 'div[data-ad-slot][aria-label],section[data-ad-slot][aria-label]';
  const siteIndependentPanels = standardPanel + ',' + explicitAdContainer;
  const marked = legacyVendorHost ? siteIndependentPanels + ',' + vendorPanel : siteIndependentPanels;
  const sensitive = 'dialog,[role=dialog],[role=alertdialog],[aria-modal=true],form,video,audio,iframe,embed,object,input,textarea,select,article,main,[data-nosnippet]';
  const blocked = /paywall|subscribe|abonne|abbona|consent|cookie|captcha|privac|payment|checkout|sign.?in|log.?in/i;
  const label = /^(?:ad(?:vertisement)?|pub(?:licit[eé])?|annonce publicitaire|annuncio pubblicitario|pubblicit[aà]|publicidad|app promotion|promotion de l.application|promozione app)$/i;
  // A single, neutral portal wrapper is common on publisher templates. Permit
  // only the doubly marked fixed DIV/SECTION itself, never the wrapper or its siblings.
  const allowedPlacement = node => {
    const parent = node.parentElement;
    if (parent === document.body) return true;
    return parent?.tagName === 'DIV' && parent.parentElement === document.body
      && node.matches(explicitAdContainer)
      && label.test((node.getAttribute('aria-label') || '').trim())
      && !parent.matches(sensitive)
      && !['role','aria-label','aria-labelledby','aria-modal','aria-hidden','tabindex','contenteditable',
        'hidden','inert'].some(name => parent.hasAttribute(name))
      && !blocked.test(parent.id + ' ' + parent.className)
      && !node.matches('[role],[contenteditable],[tabindex]')
      && !node.querySelector('nav,header,footer,[role=main],[role=navigation],[contenteditable]');
  };
  // PubADX's published SafeFrame sticky renderer has one exact envelope.
  // Never inspect the frame document or execute the page's close handler.
  const stickySelector = 'div.pubadx-adcash-sticky';
  const strictAttributes = ['role','aria-label','aria-labelledby','aria-modal','aria-hidden',
    'tabindex','contenteditable','hidden','inert'];
  const neutral = node => node && !strictAttributes.some(name => node.hasAttribute(name))
    && !blocked.test(node.id + ' ' + node.className);
  const knownFrame = frame => {
    if (frame.tagName !== 'IFRAME' || frame.hasAttribute('srcdoc') || !neutral(frame)
        || frame.getAttribute('src') !== 'https://sf.diveinthebluesky.biz/sf.html') return false;
    const tokens = (frame.getAttribute('sandbox') || '').trim().split(/\s+/).sort().join(' ');
    return tokens === 'allow-same-origin allow-scripts' ||
      tokens === 'allow-popups allow-popups-to-escape-sandbox allow-same-origin allow-scripts allow-top-navigation-by-user-activation';
  };
  const fullRect = r => r.width > 0 && r.height > 0 && r.left >= 0 && r.top >= 0
    && r.right <= innerWidth && r.bottom <= innerHeight;
  // A full-width publisher shell may surround a smaller visible card. Only the
  // verified child card determines preview geometry; the shell must be fixed.
  const stickyIdentity = node => {
    if (!legacyVendorHost || !node.isConnected || !node.matches(stickySelector) || !node.classList) return null;
    const variant = [...node.classList].filter(token => /^stky-a-[1-6]$/.test(token));
    if (variant.length !== 1 || node.classList.length !== 2) return null;
    const offer = node.parentElement, slot = offer?.parentElement;
    if (!offer || offer.tagName !== 'DIV' || offer.className !== 'pubadx-offer'
        || !slot || slot.tagName !== 'INS' || slot.parentElement !== document.body
        || !slot.classList?.contains('pubadx-slot')) return null;
    const zone = slot.getAttribute('data-zoneid') || '';
    return /^\d{1,12}$/.test(zone) ? zone + ':' + variant[0] : null;
  };
  const onlyElementOrWhitespace = node => node.childNodes && node.childNodes.length <= 8
    && [...node.childNodes].every(child => child.nodeType === 1 ||
      child.nodeType === 3 && !/\S/.test(child.nodeValue || ''));
  const matchingSlots = key => {
    const list = document.querySelectorAll('ins.pubadx-slot[data-zoneid]');
    if (list.length > 16) return null;
    const zone = key.split(':')[0];
    return [...list].filter(slot => slot.parentElement === document.body &&
      slot.getAttribute('data-zoneid') === zone);
  };
  const matchingSticky = key => {
    const list = document.querySelectorAll(stickySelector);
    if (list.length > 16) return null;
    return [...list].filter(node => stickyIdentity(node) === key);
  };
  const vendorEnvelope = (node, mode = 'visible') => {
    const key = stickyIdentity(node);
    if (!key || !neutral(node) || !neutral(node.parentElement)
        || !neutral(node.parentElement.parentElement) || node.parentElement.children.length !== 1
        || !onlyElementOrWhitespace(node.parentElement)
        || !onlyElementOrWhitespace(node) || node.children.length !== 1) return null;
    const wrap = node.children[0];
    if (wrap.tagName !== 'DIV' || !neutral(wrap) || !onlyElementOrWhitespace(wrap) || wrap.children.length !== 2) return null;
    const [frame] = [...wrap.children].filter(child => child.tagName === 'IFRAME');
    const [closeButton] = [...wrap.children].filter(child => child.tagName === 'BUTTON');
    if (!frame || !closeButton || !knownFrame(frame)
        || closeButton.className !== 'pubadx-adcash-sticky-close'
        || closeButton.getAttribute('type') !== 'button'
        || closeButton.getAttribute('aria-label') !== 'Close'
        || closeButton.children.length !== 0 || closeButton.textContent.trim() !== '×'
        || strictAttributes.filter(name => name !== 'aria-label').some(name => closeButton.hasAttribute(name))
        || blocked.test(closeButton.id + ' ' + closeButton.className)) return null;
    const css = getComputedStyle(node);
    if (css.position !== 'fixed' || css.visibility !== 'visible' || css.pointerEvents !== 'none') return null;
    if (mode === 'structure') return {key, rect:null};
    if (mode === 'owned-hidden') return css.display === 'none' ? {key, rect:null} : null;
    if (css.display === 'none') return null;
    const card = wrap.getBoundingClientRect(), buttonRect = closeButton.getBoundingClientRect();
    const frameRect = frame.getBoundingClientRect();
    const cardCss = getComputedStyle(wrap), buttonCss = getComputedStyle(closeButton), frameCss = getComputedStyle(frame);
    const top = Number(key.slice(-1)) >= 4;
    const adjacent = Math.abs(buttonRect.right-card.right) <= 4 &&
      (top ? Math.abs(buttonRect.top-card.bottom) <= 4 : Math.abs(buttonRect.bottom-card.top) <= 4);
    if (!fullRect(card) || card.width < 100 || card.height < 35
        || card.width*card.height > innerWidth*innerHeight*0.4
        || !fullRect(frameRect) || frameRect.width < 100 || frameRect.height < 35
        || frameRect.left < card.left-2 || frameRect.right > card.right+2
        || frameRect.top < card.top-2 || frameRect.bottom > card.bottom+2
        || frameCss.display === 'none' || frameCss.visibility !== 'visible'
        || cardCss.position !== 'relative' || cardCss.pointerEvents !== 'auto'
        || cardCss.display === 'none' || cardCss.visibility !== 'visible'
        || !adjacent || buttonCss.position !== 'absolute' || !fullRect(buttonRect) || buttonRect.width < 18 || buttonRect.width > 32
        || buttonRect.height < 18 || buttonRect.height > 32
        || buttonCss.display === 'none' || buttonCss.visibility !== 'visible') return null;
    return {key, rect:card};
  };
  // General classification stays unchanged. Only the exact vendor envelope
  // above has a separate, bounded eligibility path.
  const inspect = node => {
    if (!node.isConnected) return {rect:null,reason:'changed'};
    if (!node.matches(marked)) return {rect:null,reason:'evidence'};
    const known = vendorEnvelope(node);
    if (known) {
      const same = matchingSticky(known.key), slots = matchingSlots(known.key);
      if (slots?.length === 1 && same?.length === 1 && same[0] === node) return {rect:known.rect,reason:null,vendorKey:known.key};
    }
    if (!allowedPlacement(node)) return {rect:null,reason:'placement'};
    if (node.matches(sensitive) || node.querySelector(sensitive)
        || blocked.test(node.id + ' ' + node.className + ' ' + node.textContent.slice(0,2000)))
      return {rect:null,reason:'protected'};
    const vendor = verifiedVendorMarker(node);
    const adLabel = label.test((node.getAttribute('aria-label') || '').trim());
    if (!vendor && !(node.matches(standardPanel)
        && (adLabel || node.hasAttribute('data-ad-slot') || node.getAttribute('data-app-promotion') === 'true'))
        && !(node.matches(explicitAdContainer) && adLabel)) return {rect:null,reason:'evidence'};
    const css = getComputedStyle(node), r = node.getBoundingClientRect();
    const eligible = css.position === 'fixed' && css.display !== 'none' && css.visibility === 'visible'
      && r.width >= 100 && r.height >= 35 && r.left >= 0 && r.top >= 0
      && r.right <= innerWidth && r.bottom <= innerHeight && r.width*r.height <= innerWidth*innerHeight*0.4;
    return eligible ? {rect:r,reason:null} : {rect:null,reason:'geometry'};
  };
  const host = document.createElement('div'), pane = host.attachShadow({mode:'closed'});
  const box = document.createElement('section'), info = document.createElement('p');
  const outline = document.createElement('div');
  host.style.setProperty('all','initial','important');
  // Match priority of the reset: normal declarations cannot override "all:initial !important".
  for (const [property,value] of Object.entries({display:'block',position:'fixed',inset:'0',
    'pointer-events':'none','z-index':'2147483647'})) host.style.setProperty(property,value,'important');
  Object.assign(box.style,{position:'absolute',top:'8px',left:'8px',right:'8px',background:'#fff',
    color:'#171717',padding:'8px',border:'2px solid #264b92',borderRadius:'8px',
    font:'14px sans-serif',pointerEvents:'auto',maxHeight:'45vh',overflow:'auto'});
  Object.assign(outline.style,{position:'absolute',boxSizing:'border-box',border:'3px solid #785aff',
    pointerEvents:'none',display:'none'});
  box.setAttribute('role','dialog');
  box.setAttribute('aria-modal','false');
  box.setAttribute('aria-label','ADS Kill');
  const lang = (navigator.language || 'en').slice(0,2);
  const words = ({
    it:['Riquadri pubblicitari riconosciuti','Nessun riquadro pubblicitario idoneo','Riquadro','Nascondi questo riquadro','Annulla','Riquadro nascosto in questa pagina','Ripristina'],
    fr:['Encarts publicitaires détectés','Aucun encart publicitaire admissible','Encart','Masquer cet encart','Annuler','Encart masqué sur cette page','Restaurer'],
    es:['Recuadros publicitarios detectados','No hay recuadros publicitarios aptos','Recuadro','Ocultar este recuadro','Cancelar','Recuadro oculto en esta página','Restaurar']
  })[lang] || ['Recognized advertising panels','No eligible advertising panels','Panel','Hide this panel','Cancel','Panel hidden on this page','Restore'];
  const unavailable = ({
    it:'Il riquadro è cambiato o non è più disponibile. Nessun riquadro è stato nascosto.',
    fr:'L’encart a changé ou n’est plus disponible. Aucun encart n’a été masqué.',
    es:'El recuadro cambió o ya no está disponible. No se ocultó ningún recuadro.'
  })[lang] || 'The panel changed or is no longer available. No panel was hidden.';
  // The user explicitly opened the in-page picker. Explain an empty result in
  // the same local pane, using only bounded counts (no node data, URL or logging).
  const reasonWords = ({
    it:['Nessun marcatore pubblicitario riconoscibile.','Candidati controllati','posizione non idonea','contenuto protetto','marker insufficienti','dimensioni o visibilità','candidati cambiati','Limite di 96 raggiunto.'],
    fr:['Aucun marqueur publicitaire reconnaissable.','Candidats vérifiés','position inadmissible','contenu protégé','marqueurs insuffisants','dimensions ou visibilité','candidats modifiés','Limite de 96 atteinte.'],
    es:['Ningún marcador publicitario reconocible.','Candidatos revisados','posición no apta','contenido protegido','marcadores insuficientes','tamaño o visibilidad','candidatos cambiados','Límite de 96 alcanzado.']
  })[lang] || ['No recognizable advertising markers.','Candidates checked','ineligible placement','protected content','insufficient markers','size or visibility','changed candidates','96-candidate limit reached.'];
  const emptyDetail = (counts, scanned, limited) => {
    if (!scanned) return reasonWords[0];
    const keys = ['placement','protected','evidence','geometry','changed'];
    const reasons = keys.map((key,i) => counts[key] ? reasonWords[i+2]+': '+counts[key] : null)
      .filter(Boolean).join('; ');
    return reasonWords[1]+': '+scanned+'. '+reasons+'.'+(limited ? ' '+reasonWords[7] : '');
  };
  let changed = null, firstControl = null;
  let rememberedKey = null, rememberedClaim = null, unmatched = null, interactionEpoch = 0;
  // This script runs in the isolated extension world only after the native action.
  // Never write page storage, read the frame, or ask for another host permission.
  const mayRemember = legacyVendorHost && typeof browser !== 'undefined'
    && typeof browser.runtime?.sendMessage === 'function';
  const memoryMessage = async (type,key,claim) => {
    if (!mayRemember) return null;
    try { return await browser.runtime.sendMessage({type,...(key ? {key,claim} : {})}); }
    catch (_) { return null; }
  };
  const rememberWords = ({
    it:['Nascondi e ricorda (prossimo tocco ADS Kill)','Riquadro ricordato: tocca ADS Kill nel prossimo capitolo','Ripristina e dimentica','Dimentica pubblicità ricordata'],
    fr:['Masquer et mémoriser (prochain appui ADS Kill)','Encart mémorisé : appuyez sur ADS Kill au prochain chapitre','Restaurer et oublier','Oublier l’encart mémorisé'],
    es:['Ocultar y recordar (próximo toque ADS Kill)','Recuadro recordado: toca ADS Kill en el próximo capítulo','Restaurar y olvidar','Olvidar el recuadro recordado']
  })[lang] || ['Hide and remember (next ADS Kill tap)','Panel remembered: tap ADS Kill in the next chapter','Restore and forget','Forget remembered panel'];
  let retained = null, observer = null, observedSlot = null, scanTimer = null, routeTimer = null;
  const ownsDisplay = node => node.style.getPropertyValue('display') === 'none'
    && node.style.getPropertyPriority('display') === 'important';
  const restoreNode = saved => {
    if (!saved || !ownsDisplay(saved.node)) return;
    if (saved.value) saved.node.style.setProperty('display',saved.value,saved.priority);
    else saved.node.style.removeProperty('display');
  };
  // A hidden box cannot supply fresh geometry. Keep only the exact, bounded
  // structural and style proof captured at the moment of hiding; invalidate it
  // on any relevant mutation instead of trusting an old rectangle.
  const hiddenProof = node => {
    const offer=node.parentElement, slot=offer.parentElement, wrap=node.children[0];
    const members=[document.documentElement,document.body,slot,offer,node,wrap,...wrap.children];
    return {members, viewport:[innerWidth,innerHeight], signature:members.map(member => {
      const css=getComputedStyle(member);
      return [member.className,member.style.cssText,member.getAttribute?.('width'),member.getAttribute?.('height'),
        css.position,css.display,css.visibility,css.pointerEvents,css.width,css.height,css.transform,css.overflow];
    })};
  };
  const sameHiddenProof = (a,b) => !!a && a.members.length===b.members.length
    && a.members.every((member,i)=>member===b.members[i])
    && JSON.stringify(a.viewport)===JSON.stringify(b.viewport)
    && JSON.stringify(a.signature)===JSON.stringify(b.signature);
  const hideNode = (node,key) => {
    changed = {node,value:node.style.getPropertyValue('display'),
      priority:node.style.getPropertyPriority('display')};
    node.style.setProperty('display','none','important');
    if (key) changed.proof = hiddenProof(node);
  };
  const stopRetention = () => {
    retained = null;
    observer?.disconnect(); observer = null; observedSlot = null;
    if (scanTimer !== null) clearTimeout(scanTimer);
    if (routeTimer !== null) clearInterval(routeTimer);
    scanTimer = routeTimer = null;
    document.removeEventListener('visibilitychange',wakeRetention);
    window.removeEventListener('popstate',watchRoute);
    window.removeEventListener('hashchange',watchRoute);
    window.removeEventListener('resize',restore);
  };
  // No new navigation access: only the current explicitly confirmed document.
  const watchRoute = () => { if (retained && location.href !== page) restore(); };
  const scanRetention = () => {
    scanTimer = null;
    if (!retained) return;
    if (location.href !== page) { restore(); return; }
    if (!visible()) return;
    const matches = matchingSticky(retained), slots = matchingSlots(retained);
    // Duplicate even if malformed means ambiguous; never select a replacement.
    if (!slots || slots.length > 1 || !matches || matches.length > 1
        || (changed?.node.isConnected && !matches.includes(changed.node))) {
      restore(); return;
    }
    const slot = slots[0] || null, candidate = matches[0];
    if (slot !== observedSlot) observeSlot(slot);
    const owned = !!candidate && changed?.node === candidate && ownsDisplay(candidate);
    if (candidate && !vendorEnvelope(candidate,'structure')) { restore(); return; }
    if (changed && changed.node !== candidate) { restoreNode(changed); changed = null; }
    if (!candidate) return;
    const proof = vendorEnvelope(candidate,owned ? 'owned-hidden' : 'visible');
    if (!proof) {
      // A replacement may start at one pixel while the vendor fits its frame.
      // No hiding yet; only observe scoped future changes, never weaken geometry.
      if (owned || changed?.node === candidate) restore();
      return;
    }
    if (owned && !sameHiddenProof(changed.proof,hiddenProof(candidate))) { restore(); return; }
    if (!owned) hideNode(candidate,retained);
  };
  const wakeRetention = () => {
    if (retained && location.href !== page) { restore(); return; }
    if (!retained || !visible() || scanTimer !== null) return;
    scanTimer = setTimeout(scanRetention,180);
  };
  const observeSlot = slot => {
    observer.disconnect();
    // The verified slot is a direct body child. Observe only its subtree and
    // direct replacements of that slot; don't observe the whole page subtree.
    observer.observe(document.body,{childList:true,attributes:true,attributeFilter:['style','class','hidden']});
    observer.observe(document.documentElement,{attributes:true,attributeFilter:['style','class','hidden']});
    observedSlot = slot;
    if (slot) observer.observe(slot,{subtree:true,childList:true,attributes:true,characterData:true,
      attributeFilter:['class','id','style','role','aria-label','aria-labelledby','aria-modal','aria-hidden',
        'tabindex','contenteditable','hidden','inert','src','srcdoc','sandbox','type','data-zoneid','width','height']});
  };
  const startRetention = key => {
    if (!key || typeof MutationObserver !== 'function') return;
    try {
      retained = key;
      observer = new MutationObserver(wakeRetention);
      observeSlot(changed.node.parentElement.parentElement);
      document.addEventListener('visibilitychange',wakeRetention);
      window.addEventListener('popstate',watchRoute);
      window.addEventListener('hashchange',watchRoute);
      window.addEventListener('resize',restore);
      // pushState does not dispatch popstate. URL-only check, no DOM polling.
      routeTimer = setInterval(watchRoute,1000);
    } catch (_) { stopRetention(); }
  };
  const focusControl = () => firstControl?.focus({preventScroll:true});
  const close = () => {
    host.remove();
    document.removeEventListener('visibilitychange', checkVisible);
    // A confirmed hide remains scoped to this document even if the tab becomes hidden.
    // Keep its one pagehide restoration until the user undoes it or the page leaves.
    if (!changed && !retained) {
      window.removeEventListener('pagehide', restore);
      delete globalThis[stateKey];
    }
  };
  const checkVisible = () => { if (!visible()) close(); };
  const restore = () => {
    stopRetention();
    const saved = changed;
    changed = null;
    restoreNode(saved);
    close();
  };
  // Pagehide and automatic proof invalidation restore display without deleting
  // the remembered identifier; explicit undo is the one operation that forgets it.
  const undo = () => {
    interactionEpoch++;
    const key = rememberedKey, claim = rememberedClaim;
    rememberedKey = rememberedClaim = null;
    if (key && claim) void memoryMessage('adskill-forget-explicit',key,claim);
    restore();
  };
  const button = (text, fn) => {
    const b = document.createElement('button');
    b.type = 'button'; b.textContent = text;
    Object.assign(b.style,{appearance:'auto',margin:'3px',minHeight:'40px',font:'inherit',color:'#171717',background:'#f3f5fa'});
    b.addEventListener('click', e => {
      e.stopImmediatePropagation();
      if (!e.isTrusted) return;
      if (!visible()) { close(); return; }
      interactionEpoch++;
      fn();
    });
    box.append(b);
    if (!firstControl) firstControl = b;
    return b;
  };
  const render = (text) => { box.replaceChildren(info); firstControl = null; info.textContent = text; };
  const showHidden = remembered => {
    render(remembered ? rememberWords[1] : words[5]);
    button(remembered ? rememberWords[2] : words[6],undo); focusControl();
  };
  const commitHide = (node,key) => {
    hideNode(node,key);
    globalThis[stateKey] = undo;
    startRetention(key);
    outline.style.display = 'none';
    showHidden(!!rememberedKey);
  };
  const confirm = node => {
    const first = inspect(node), r = first.rect;
    if (!r) { showCandidates(unavailable); return; }
    Object.assign(outline.style,{display:'block',top:r.top+'px',left:r.left+'px',width:r.width+'px',height:r.height+'px'});
    render(words[0]);
    const select = remember => {
      const offered = inspect(node), now = offered.rect;
      if (!now || offered.vendorKey !== first.vendorKey || Math.abs(now.x-r.x)+Math.abs(now.y-r.y)+Math.abs(now.width-r.width)+Math.abs(now.height-r.height)>4) {
        showCandidates(unavailable); return;
      }
      // CSS visibility can be overridden by a visible descendant. The already
      // selected fixed panel is out of normal flow; remove only its boxes and
      // keep the exact prior inline display for reversible restoration.
      const key = offered.vendorKey;
      commitHide(node,key);
      if (remember && key && mayRemember && typeof globalThis.crypto?.randomUUID === 'function') {
        const saved = changed, before = interactionEpoch, claim = globalThis.crypto.randomUUID();
        // The confirmation is explicitly trusted, and the exact envelope was
        // just revalidated. An undo while this message is pending must win.
        rememberedKey = key; rememberedClaim = claim;
        void memoryMessage('adskill-remember-explicit',key,claim).then(ok => {
          if (interactionEpoch !== before || changed !== saved || rememberedClaim !== claim) {
            if (ok === true && interactionEpoch !== before)
              void memoryMessage('adskill-forget-explicit',key,claim);
            return;
          }
          if (ok !== true) { rememberedKey = rememberedClaim = null; return; }
          if (visible()) showHidden(true);
        });
      }
    };
    button(words[3],() => select(false));
    button(words[4],close);
    if (first.vendorKey && mayRemember && typeof globalThis.crypto?.randomUUID === 'function') {
      const rememberButton = button(rememberWords[0],() => select(true));
      rememberButton.style.display = 'block';
    }
    focusControl();
  };
  const showCandidates = (status) => {
    outline.style.display = 'none';
    // Bound the expensive eligibility tests separately from the visible choices.
    const candidates = [];
    const counts = {placement:0,protected:0,evidence:0,geometry:0,changed:0};
    const possible = document.querySelectorAll(marked);
    let scanned = 0;
    for (let i = 0; i < Math.min(possible.length, 96) && candidates.length < 4; i++) {
      const result = inspect(possible[i]);
      scanned++;
      if (result.rect) candidates.push(possible[i]);
      else counts[result.reason]++;
    }
    const message = status || (candidates.length ? words[0] : words[1]);
    render(candidates.length ? message : message+' '+emptyDetail(counts,scanned,possible.length > 96));
    candidates.forEach((node,i) => button(words[2]+' '+(i+1),() => confirm(node)));
    button(words[4],close);
    if (unmatched) button(rememberWords[3],() => {
      const {key,claim}=unmatched; unmatched=null;
      void memoryMessage('adskill-forget-explicit',key,claim);
      showCandidates();
    });
    focusControl();
  };
  globalThis[stateKey] = close;
  window.addEventListener('pagehide',restore);
  document.addEventListener('visibilitychange',checkVisible);
  pane.append(outline,box);
  document.body.append(host);
  showCandidates();
  // This same-site memory is a convenience for a fresh explicit toolbar tap,
  // not automatic access across navigation. Re-run the exact visible envelope
  // proof, including ambiguity and geometry, rather than replaying a selector.
  if (mayRemember) {
    const epoch = interactionEpoch;
    void memoryMessage('adskill-read-remembered').then(rule => {
      if (!rule || typeof rule.key !== 'string' || typeof rule.claim !== 'string'
          || !/^\d{1,12}:stky-a-[1-6]$/.test(rule.key)
          || !/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/.test(rule.claim)
          || !visible() || interactionEpoch !== epoch || globalThis[stateKey] !== close) return;
      const {key,claim} = rule, matches = matchingSticky(key), slots = matchingSlots(key);
      const candidate = matches?.length === 1 && slots?.length === 1 ? matches[0] : null;
      const proof = candidate && inspect(candidate);
      if (!proof?.rect || proof.vendorKey !== key) {
        unmatched={key,claim}; showCandidates(); return;
      }
      rememberedKey = key; rememberedClaim=claim;
      commitHide(candidate,key);
    });
  }
})();
