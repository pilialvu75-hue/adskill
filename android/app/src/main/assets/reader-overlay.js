(function () {
  'use strict';
  const siteHosts = new Set(['manhuaplus.com', 'www.manhuaplus.com']);
  const adHosts = ['doubleclick.net','googlesyndication.com','adservice.google.com'];
  const candidates = 'iframe,[data-ad-slot],[data-ad-client],[aria-label],[title]';

  function viewportContent(raw) {
    const kept = raw.split(/[;,]/).map(s => s.trim()).filter(s => s &&
      !/^(?:minimum-scale|maximum-scale|user-scalable)\s*=/i.test(s));
    if (!kept.some(s => /^width\s*=/i.test(s))) kept.unshift('width=device-width');
    return [...kept,'maximum-scale=5','user-scalable=yes'].join(', ');
  }

  function enableZoom(doc) {
    if (!doc.head) return;
    let viewport = doc.querySelector('meta[name="viewport" i]');
    if (!viewport) {
      viewport = doc.createElement('meta');
      viewport.setAttribute('name', 'viewport');
      doc.head.appendChild(viewport);
    }
    const before = viewport.getAttribute('content') || '';
    const after = viewportContent(before);
    if (after !== before) viewport.setAttribute('content', after);
  }

  function floatingBox(node, win) {
    for (let n = node, depth = 0; n && depth < 8; n = n.parentElement, depth++) {
      if (/^(HTML|BODY|MAIN)$/.test(n.tagName)) break;
      if (/^(ARTICLE|NAV|HEADER)$/.test(n.tagName)) continue;
      const pos = win.getComputedStyle(n).position;
      if (pos !== 'fixed' && pos !== 'sticky') continue;
      const rect = n.getBoundingClientRect();
      if (rect.width >= 80 && rect.height >= 48 &&
          rect.width <= win.innerWidth && rect.height < win.innerHeight * 0.9) return n;
    }
    return null;
  }

  function brandedBox(label, win) {
    return /^dadanews$/i.test(label.textContent.trim()) ? floatingBox(label, win) : null;
  }

  function frameAdBox(node, win) {
    const hint = [node.getAttribute('title'), node.getAttribute('aria-label')]
      .filter(Boolean).join(' ');
    const marked = node.hasAttribute('data-ad-slot') || node.hasAttribute('data-ad-client') ||
      /\b(?:dadanews|advertisements?|sponsored|anuncio)\b|publicit[àé]/i.test(hint);
    let knownSource = false;
    if (node.tagName === 'IFRAME') {
      try {
        const host = new URL(node.getAttribute('src') || '', win.location.href).hostname;
        knownSource = adHosts.some(suffix => host === suffix || host.endsWith('.' + suffix));
      } catch (_) { }
    }
    return marked || knownSource ? floatingBox(node, win) : null;
  }

  function userBox(node, win) {
    return floatingBox(node, win) || (node && node.tagName === 'IFRAME' ? node : null);
  }

  function hide(box) {
    if (!box || box.hidden) return false;
    box.hidden = true;
    box.style.setProperty('display', 'none', 'important');
    return true;
  }

  function restore(box, display, priority) {
    box.hidden = false;
    if (display) box.style.setProperty('display', display, priority);
    else box.style.removeProperty('display');
  }

  function pointForZoom(win, x, y, physicalWidth) {
    const visual = win.visualViewport;
    const scale = (visual?.width || win.innerWidth) / physicalWidth;
    // Chromium's elementFromPoint uses layout-viewport coordinates.
    return [(visual?.offsetLeft || 0) + x * scale, (visual?.offsetTop || 0) + y * scale];
  }

  function install(win) {
    if (win.__adsKillReader || !win.document.body) return;
    const doc = win.document;
    const eligible = siteHosts.has(win.location.hostname);
    const hidden = new Map();
    let enabled = false;
    let queued = false;

    function hideAutomatic(box) {
      if (!box || hidden.has(box) || hidden.size >= 32) return;
      const original = [box.style.getPropertyValue('display'), box.style.getPropertyPriority('display')];
      if (hide(box)) hidden.set(box, original);
    }

    function inspect() {
      if (!enabled) return;
      for (const box of hidden.keys()) if (!box.isConnected) hidden.delete(box);
      const marked = doc.querySelectorAll(candidates);
      for (let i = 0; i < Math.min(marked.length, 160); i++) hideAutomatic(frameAdBox(marked[i], win));
      const walker = doc.createTreeWalker(doc.body, win.NodeFilter.SHOW_TEXT);
      let node = walker.nextNode();
      for (let i = 0; node && i < 1800; i++, node = walker.nextNode()) {
        if (node.nodeValue.trim().toLowerCase() !== 'dadanews') continue;
        const label = node.parentElement;
        if (label && label.tagName !== 'SCRIPT' && label.tagName !== 'STYLE')
          hideAutomatic(brandedBox(label, win));
      }
    }

    win.__adsKillReader = {
      pick(x, y, physicalWidth) {
        return hide(userBox(doc.elementFromPoint(...pointForZoom(win, x, y, physicalWidth)), win));
      },
      setAuto(on) {
        enabled = eligible && Boolean(on);
        if (enabled) inspect();
        else {
          for (const [box, original] of hidden) restore(box, ...original);
          hidden.clear();
        }
      }
    };
    enableZoom(doc);
    if (!eligible) return;
    new win.MutationObserver(() => {
      if (queued || !enabled) return;
      queued = true;
      win.setTimeout(() => { queued = false; inspect(); }, 180);
    }).observe(doc.body, {subtree:true, childList:true, characterData:true, attributes:true,
      attributeFilter:['class','style','title','aria-label','src','data-ad-slot','data-ad-client']});
  }

  if (typeof module !== 'undefined' && module.exports)
    module.exports = {floatingBox, brandedBox, userBox, hide, restore, frameAdBox, viewportContent, pointForZoom, install};
  else install(window);
})();
