(function () {
  'use strict';
  function floatingBox(node, win) {
    for (let n = node, depth = 0; n && depth < 8; n = n.parentElement, depth++) {
      if (/^(HTML|BODY|MAIN|ARTICLE)$/.test(n.tagName)) break;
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

  function userBox(node, win) {
    return floatingBox(node, win) || (node && node.tagName === 'IFRAME' ? node : null);
  }

  function hide(box) {
    if (!box || box.hidden) return false;
    box.hidden = true;
    box.style.setProperty('display', 'none', 'important');
    return true;
  }

  function install(win) {
    if (win.__adsKillReader || !win.document.body) return;
    const doc = win.document;
    win.__adsKillReader = {
      pick(x, y, physicalWidth) {
        const scale = win.innerWidth / physicalWidth;
        return hide(userBox(doc.elementFromPoint(x * scale, y * scale), win));
      }
    };
    if (win.location.hostname !== 'manhuaplus.com' &&
        win.location.hostname !== 'www.manhuaplus.com') return;
    function inspect(root) {
      if (root.nodeType !== 1) root = root.parentElement;
      if (!root) return;
      const walker = doc.createTreeWalker(root, win.NodeFilter.SHOW_TEXT);
      let node = walker.nextNode();
      for (let n = 0; node && n < 1800; n++, node = walker.nextNode()) {
        if (node.nodeValue.trim().toLowerCase() !== 'dadanews') continue;
        const label = node.parentElement;
        if (label && label.tagName !== 'SCRIPT' && label.tagName !== 'STYLE') {
          hide(brandedBox(label, win));
        }
      }
    }
    inspect(doc.body);
    new win.MutationObserver(records => {
      for (const record of records.slice(0, 40)) {
        if (record.type === 'characterData') {
          inspect(record.target.parentElement);
        } else {
          for (let i = 0; i < Math.min(record.addedNodes.length, 20); i++)
            inspect(record.addedNodes[i]);
        }
      }
    }).observe(doc.body, {subtree: true, childList: true, characterData: true});
  }

  if (typeof module !== 'undefined' && module.exports)
    module.exports = {floatingBox, brandedBox, userBox, hide};
  else install(window);
})();
