'use strict';
(() => {
  const page = 'https://publisher.example.test/page';
  const selector = 'aside#fixture-marked-ad[data-fixture-kind="fixed-display-ad"]';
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
  if (!current() || document.getElementById(marker)) return;
  const slot = target();
  if (!slot) return;
  const host = document.createElement('div');
  host.id = marker;
  Object.assign(host.style,{position:'fixed',top:'1px',left:'1px',zIndex:'2147483647'});
  const pane = host.attachShadow({mode:'open'});
  const box = document.createElement('section');
  Object.assign(box.style,{background:'white',color:'black',padding:'8px',border:'2px solid black'});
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
  const cancel = control('Cancel preview', () => host.remove());
  const confirm = control('Hide this marked ad', () => {
    if (target() !== slot) { host.remove(); return; }
    const original = slot.style.getPropertyValue('visibility');
    const priority = slot.style.getPropertyPriority('visibility');
    slot.style.setProperty('visibility','hidden','important');
    label.textContent = 'Only this fixture ad is hidden.';
    cancel.remove(); confirm.remove();
    control('Undo ad hide', () => {
      if (target() === slot && slot.style.getPropertyValue('visibility') === 'hidden'
          && slot.style.getPropertyPriority('visibility') === 'important') {
        if (original) slot.style.setProperty('visibility',original,priority);
        else slot.style.removeProperty('visibility');
      }
      host.remove();
    });
  });
  pane.append(box); document.documentElement.append(host);
})();
