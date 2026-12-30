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
  // Classification is local UI feedback only. Keep the same guard order and
  // eligibility conditions; no more DOM inspection or broader hide permission.
  const inspect = node => {
    if (!node.isConnected) return {rect:null,reason:'changed'};
    if (!node.matches(marked)) return {rect:null,reason:'evidence'};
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
  const bounds = node => inspect(node).rect;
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
  const focusControl = () => firstControl?.focus({preventScroll:true});
  const close = () => {
    host.remove();
    document.removeEventListener('visibilitychange', checkVisible);
    // A confirmed hide remains scoped to this document even if the tab becomes hidden.
    // Keep its one pagehide restoration until the user undoes it or the page leaves.
    if (!changed) {
      window.removeEventListener('pagehide', restore);
      delete globalThis[stateKey];
    }
  };
  const checkVisible = () => { if (!visible()) close(); };
  const restore = () => {
    const saved = changed;
    changed = null;
    if (saved && saved.node.style.getPropertyValue('display') === 'none'
        && saved.node.style.getPropertyPriority('display') === 'important') {
      if (saved.value) saved.node.style.setProperty('display',saved.value,saved.priority);
      else saved.node.style.removeProperty('display');
    }
    close();
  };
  const button = (text, fn) => {
    const b = document.createElement('button');
    b.type = 'button'; b.textContent = text;
    Object.assign(b.style,{appearance:'auto',margin:'3px',minHeight:'40px',font:'inherit',color:'#171717',background:'#f3f5fa'});
    b.addEventListener('click', e => {
      e.stopImmediatePropagation();
      if (!e.isTrusted) return;
      if (!visible()) { close(); return; }
      fn();
    });
    box.append(b);
    if (!firstControl) firstControl = b;
  };
  const render = (text) => { box.replaceChildren(info); firstControl = null; info.textContent = text; };
  const confirm = node => {
    const r = bounds(node);
    if (!r) { showCandidates(unavailable); return; }
    Object.assign(outline.style,{display:'block',top:r.top+'px',left:r.left+'px',width:r.width+'px',height:r.height+'px'});
    render(words[0]);
    button(words[3], () => {
      const now = bounds(node);
      if (!now || Math.abs(now.x-r.x)+Math.abs(now.y-r.y)+Math.abs(now.width-r.width)+Math.abs(now.height-r.height)>4) {
        showCandidates(unavailable); return;
      }
      // CSS visibility can be overridden by a visible descendant. The already
      // selected fixed panel is out of normal flow; remove only its boxes and
      // keep the exact prior inline display for reversible restoration.
      changed = {node,value:node.style.getPropertyValue('display'),
        priority:node.style.getPropertyPriority('display')};
      globalThis[stateKey] = restore;
      node.style.setProperty('display','none','important');
      outline.style.display = 'none';
      render(words[5]); button(words[6],restore); focusControl();
    });
    button(words[4],close);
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
    focusControl();
  };
  globalThis[stateKey] = close;
  window.addEventListener('pagehide',restore);
  document.addEventListener('visibilitychange',checkVisible);
  pane.append(outline,box);
  document.body.append(host);
  showCandidates();
})();
