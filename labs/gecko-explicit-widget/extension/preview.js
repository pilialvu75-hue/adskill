'use strict';
(() => {
  const page = 'https://publisher.example.test/page';
  const selector = 'aside#fixture-marked-ad[data-fixture-kind="fixed-display-ad"]';
  const undoKey = '__qaWidgetUndo';
  const marker = 'adskill-widget-lab-preview';
  const current = () => window === window.top && location.href === page
      && document.visibilityState === 'visible';
  const target = () => {
    const matches = document.querySelectorAll(selector);
    if (!current() || matches.length !== 1) return null;
    const slot = matches[0], label = slot.firstElementChild;
    if (slot.parentElement !== document.body || slot.children.length !== 1
        || label.tagName !== 'SPAN' || label.children.length !== 0
        || label.getAttribute('data-fixture-ad-label') !== 'synthetic-only'
        || label.textContent !== 'Synthetic floating ad'
        || slot.matches('[role],[contenteditable],[tabindex]') || label.matches('[role],[contenteditable],[tabindex]')
        || getComputedStyle(slot).position !== 'fixed') return null;
    return slot;
  };
  if (!current()) return;
  // A second trusted browser action undoes the same local mutation.
  if (typeof globalThis[undoKey] === 'function') { globalThis[undoKey](); return; }
  if (document.getElementById(marker)) return;
  const slot = target();
  if (!slot || getComputedStyle(slot).visibility !== 'visible') return;
  const rect = slot.getBoundingClientRect();
  if (rect.width < 230 || rect.height < 100 || rect.top < 0 || rect.left < 0
      || rect.right > innerWidth || rect.bottom > innerHeight) return;
  const host = document.createElement('div');
  host.id = marker;
  Object.assign(host.style,{position:'fixed',top:rect.top+'px',left:rect.left+'px',
    width:rect.width+'px',height:rect.height+'px',zIndex:'2147483647'});
  const pane = host.attachShadow({mode:'open'});
  const box = document.createElement('section');
  Object.assign(box.style,{background:'white',color:'black',padding:'5px',border:'2px solid black',
    width:'100%',height:'100%',boxSizing:'border-box',overflow:'auto'});
  box.setAttribute('aria-label','Preview marked advertisement');
  const label = document.createElement('p');
  label.textContent = 'Preview: Synthetic floating ad. No changes yet.';
  box.append(label);
  const control = (label, action) => {
    const button = document.createElement('button');
    button.type = 'button'; button.textContent = label;
    button.addEventListener('click', event => {
      if (!event.isTrusted) return;
      event.stopImmediatePropagation();
      if (!current()) { host.remove(); return; }
      action();
    });
    box.append(button);
    return button;
  };
  control('Cancel preview', () => host.remove());
  control('Hide this marked ad', () => {
    if (target() !== slot) { host.remove(); return; }
    const original = slot.style.getPropertyValue('visibility');
    const priority = slot.style.getPropertyPriority('visibility');
    slot.style.setProperty('visibility','hidden','important');
    host.remove();
    globalThis[undoKey] = () => {
      delete globalThis[undoKey];
      if (target() === slot && slot.style.getPropertyValue('visibility') === 'hidden'
          && slot.style.getPropertyPriority('visibility') === 'important') {
        if (original) slot.style.setProperty('visibility',original,priority);
        else slot.style.removeProperty('visibility');
      }
    };
  });
  pane.append(box); document.documentElement.append(host);
})();
