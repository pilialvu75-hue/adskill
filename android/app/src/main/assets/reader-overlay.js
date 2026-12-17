(function () {
  'use strict';
  const siteHosts = new Set(['manhuaplus.com', 'www.manhuaplus.com']);
  const adHosts = ['doubleclick.net','googlesyndication.com','adservice.google.com','pubadx.one'];
  // Search concrete ad markers before frames so hundreds of reader tooltips cannot exhaust the scan.
  const explicitAds = [
    '[data-ad-slot]', '[data-ad-client]',
    ...['title','aria-label'].flatMap(attr =>
      ['advertisement','sponsored','anuncio','publicità','publicité','dadanews']
        .map(word => `[${attr}*="${word}" i]`)),
    '[id*="dadanews" i]', '[class*="dadanews" i]',
    'ins.pubadx-slot[data-zoneid]', '.pubadx-adcash-sticky', '[class*="pax3wrap-"]'
  ].join(',');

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
    return /^dadanews$/i.test(label.textContent.trim()) ? safeFloatingBox(label, win) : null;
  }

  function safeFloatingBox(node, win) {
    const box = floatingBox(node, win);
    return box && isSafeBox(box) ? box : null;
  }

  function frameAdBox(node, win) {
    const hint = [node.getAttribute('title'), node.getAttribute('aria-label')]
      .filter(Boolean).join(' ');
    const marked = node.hasAttribute('data-ad-slot') || node.hasAttribute('data-ad-client') ||
      /\b(?:dadanews|advertisements?|sponsored|anuncio)\b|publicit[àé]/i.test(hint);
    const branded = [node.getAttribute('id') || '', ...(node.classList || [])]
      .some(token => /(?:^|[-_])dadanews(?:[-_]|$)/i.test(token));
    // Provider-specific markers observed on ManhuaPlus and in its loaded PubADX
    // renderer. No generic "fixed box" selector: require an exact vendor marker.
    const pubadx = siteHosts.has(win.location.hostname) &&
      ((node.tagName === 'INS' && node.classList?.contains?.('pubadx-slot') &&
          /^\d{1,12}$/.test(node.getAttribute('data-zoneid') || '')) ||
       (node.tagName === 'DIV' && [...(node.classList || [])].some(token =>
         token === 'pubadx-adcash-sticky' || /^pax3wrap-[a-z0-9]{2,30}$/.test(token))));
    let knownSource = false;
    if (node.tagName === 'IFRAME') {
      try {
        const host = new URL(node.getAttribute('src') || '', win.location.href).hostname;
        knownSource = adHosts.some(suffix => host === suffix || host.endsWith('.' + suffix));
      } catch (_) { }
    }
    return marked || branded || pubadx || knownSource ? safeFloatingBox(node, win) : null;
  }

  function userBox(node, win) {
    return floatingBox(node, win) || (node && node.tagName === 'IFRAME' ? node : null);
  }

  // Persist only clearly ad/overlay-labelled fixed or sticky boxes, never page text,
  // frame URLs, dimensions, structural indices or page-supplied CSS selectors.
  const learnableTags = new Set(['DIV', 'ASIDE', 'IFRAME', 'INS', 'SECTION']);
  const stableToken = /^[a-zA-Z][a-zA-Z0-9_-]{7,63}$/;
  function adToken(token) {
    return stableToken.test(token) && /^(?:dadanews)$|(?:^|[-_])(?:ads?|banner|popup|overlay|sponsor)(?:[-_]|$)/i.test(token) &&
      !/^(?:advertisement|advertising|floating|sticky|banner|overlay|popup|ad[-_]banner|ad[-_]overlay|ad[-_]popup)$/i.test(token) &&
      !/(?:^|[-_])(?:login|cookie|consent|navigation|reader|header|footer|modal|paywall|accessibility|player|controls?|toolbar)(?:[-_]|$)/i.test(token);
  }

  function validRule(rule) {
    return Array.isArray(rule) && rule.length === 4 && learnableTags.has(rule[0]) &&
      (rule[1] === 'fixed' || rule[1] === 'sticky') && ['id', 'class'].includes(rule[2]) &&
      typeof rule[3] === 'string' && adToken(rule[3]);
  }

  function isSafeBox(box) {
    return !box.closest('main, article, nav, header, footer, dialog, form, [role="main"], [role="navigation"], [role="dialog"], [aria-modal="true"]') &&
      !box.querySelector('main, article, nav, header, footer, dialog, form, [role="main"], [role="navigation"], [role="dialog"], [aria-modal="true"]');
  }

  function matchRule(rule, win, previous) {
    if (!validRule(rule)) return null;
    const [tag, pos, kind, token] = rule;
    // The tag selector is from a hard-coded allowlist. Tokens are used only for equality.
    const options = kind === 'id' ? win.document.querySelectorAll(tag + '[id]') :
      win.document.getElementsByClassName(token);
    if (options.length > 200) return null;
    let match = null;
    for (const box of options) {
      if (box.tagName !== tag || (kind === 'id' ? box.id !== token : !box.classList.contains(token))) continue;
      if (match) return null;
      match = box;
    }
    return match && isSafeBox(match) && win.getComputedStyle(match).position === pos &&
      (match === previous || floatingBox(match, win) === match) ? match : null;
  }

  function learn(box, win) {
    if (!box || !learnableTags.has(box.tagName) || !isSafeBox(box)) return null;
    const position = win.getComputedStyle(box).position;
    for (const [kind, token] of [['id', box.id], ...Array.from(box.classList, token => ['class', token])].slice(0, 25)) {
      const rule = [box.tagName, position, kind, token];
      if (matchRule(rule, win) === box) return rule;
    }
    return null;
  }

  function hide(box) {
    if (!box) return false;
    if (box.hidden && box.style.getPropertyValue('display') === 'none' &&
        box.style.getPropertyPriority('display') === 'important') return false;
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

  // Only sponsored display cards on Browse/Search. No player, Shorts, generic
  // recommendation container, label matching, API or network interception.
  const sponsoredCardStyleId = 'ads-kill-youtube-sponsored-cards';
  const youtubeHosts = new Set(['youtube.com', 'www.youtube.com', 'm.youtube.com']);
  const sponsoredCardCss =
    'ytd-browse ytd-promoted-sparkles-web-renderer,' +
    'ytd-search ytd-promoted-sparkles-web-renderer,' +
    'ytm-browse ytm-promoted-sparkles-web-renderer,' +
    'ytm-search ytm-promoted-sparkles-web-renderer { display: none !important; }';

  function installYoutubeSponsoredCards(win) {
    if (win.location.protocol !== 'https:' ||
        !youtubeHosts.has(win.location.hostname) ||
        (win.location.port && win.location.port !== '443') || win.top !== win) return;
    const doc = win.document;
    if (!doc.head || doc.getElementById(sponsoredCardStyleId)) return;
    const style = doc.createElement('style');
    style.id = sponsoredCardStyleId;
    style.textContent = sponsoredCardCss;
    doc.head.appendChild(style);
  }

  function install(win) {
    installYoutubeSponsoredCards(win);
    if (win.__adsKillReader || !win.document.body) return;
    const doc = win.document;
    const eligible = siteHosts.has(win.location.hostname);
    const hidden = new Map();
    const remembered = new Map();
    const rememberedHidden = new Map();
    let rememberedPage = null;
    let pendingManual = null;
    let enabled = false;
    let queued = false;

    function hideAutomatic(box) {
      if (!box) return;
      if (hidden.has(box)) {
        // A widget can clear its DOM hidden attribute or reapply an inline display.
        hide(box);
        return;
      }
      if (hidden.size >= 32) return;
      const original = [box.style.getPropertyValue('display'), box.style.getPropertyPriority('display')];
      if (hide(box)) hidden.set(box, original);
    }

    function inspectRemembered() {
      const samePage = rememberedPage &&
        win.location.origin === rememberedPage.origin && win.location.pathname === rememberedPage.path;
      const matches = new Map();
      if (samePage) for (const [key, rule] of remembered) {
        const previous = rememberedHidden.get(key)?.box;
        const box = matchRule(rule, win, previous);
        if (box) matches.set(key, box);
      }
      for (const [key, entry] of rememberedHidden) {
        if (matches.get(key) === entry.box) continue;
        if (entry.box.isConnected) restore(entry.box, ...entry.original);
        rememberedHidden.delete(key);
      }
      for (const [key, box] of matches) {
        if (rememberedHidden.has(key)) {
          hide(box);
          continue;
        }
        const original = [box.style.getPropertyValue('display'), box.style.getPropertyPriority('display')];
        if (hide(box)) rememberedHidden.set(key, {box, original});
      }
    }

    function inspect() {
      if (!enabled) return;
      for (const box of hidden.keys()) if (!box.isConnected) hidden.delete(box);
      for (const selector of [explicitAds, 'iframe']) {
        const marked = doc.querySelectorAll(selector);
        for (let i = 0; i < Math.min(marked.length, 160); i++) hideAutomatic(frameAdBox(marked[i], win));
      }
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
        const box = userBox(doc.elementFromPoint(...pointForZoom(win, x, y, physicalWidth)), win);
        if (!box || box.hidden) return null;
        const rule = learn(box, win);
        const original = [box.style.getPropertyValue('display'), box.style.getPropertyPriority('display')];
        if (!hide(box)) return null;
        pendingManual = rule ? {key:JSON.stringify(rule), box, original} : null;
        return {origin: win.location.origin, path: win.location.pathname, rule};
      },
      setRemembered(origin, path, rules, acceptedRule = null) {
        if (win.location.origin !== origin || win.location.pathname !== path) return;
        if (pendingManual && validRule(acceptedRule) && pendingManual.key === JSON.stringify(acceptedRule))
          rememberedHidden.set(pendingManual.key, pendingManual);
        pendingManual = null;
        rememberedPage = {origin, path};
        remembered.clear();
        if (Array.isArray(rules)) for (const rule of rules.slice(0, 24)) {
          if (validRule(rule)) remembered.set(JSON.stringify(rule), rule);
        }
        inspectRemembered();
        inspect();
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
    function queueScan() {
      if (queued || (!enabled && !remembered.size && !rememberedHidden.size)) return;
      queued = true;
      win.setTimeout(() => { queued = false; inspectRemembered(); inspect(); }, 180);
    }
    // A delayed stylesheet can turn a loaded widget into a floating box without changing its markup.
    win.addEventListener?.('load', queueScan, true);
    win.addEventListener?.('resize', queueScan);
    new win.MutationObserver(queueScan).observe(doc.body, {subtree:true, childList:true, characterData:true, attributes:true,
      attributeFilter:['id','class','style','role','aria-modal','hidden','title','aria-label','src','data-ad-slot','data-ad-client','data-zoneid']});
  }

  if (typeof module !== 'undefined' && module.exports)
    module.exports = {installYoutubeSponsoredCards, floatingBox, brandedBox, userBox, hide, restore, frameAdBox, viewportContent, pointForZoom, install, learn, matchRule, validRule};
  else install(window);
})();
