'use strict';
// A new Gecko document needs a fresh action grant even on the same origin.
// Retain only a small, process-local exact vendor key, never a selector or URL path.
const eligibleUrl = value => {
  let url;
  try { url = new URL(value); } catch { return null; }
  if (url.protocol !== 'https:' || url.username || url.password || url.port
      || /(^|\.)(?:onion|local|localhost|internal|pages\.dev|workers\.dev)$/.test(url.hostname)
      || !url.hostname.includes('.') || /^\d/.test(url.hostname)
      || /(?:^|\/)(?:login|log-in|sign-in|signin|sign-up|signup|auth|oauth|payment|checkout|subscribe|account|settings)(?:\/|$)/i.test(url.pathname)
      || /(?:token|secret|password|code|credential|session|signature|auth)=/i.test(url.search)) return null;
  return url;
};
const vendorOrigin = url => url && /^(?:www\.)?manhuaplus\.com$/.test(url.hostname);
const validKey = key => typeof key === 'string' && /^\d{1,12}:stky-a-[1-6]$/.test(key);
const validClaim = claim => typeof claim === 'string' &&
  /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/.test(claim);
const remembered = new Map();
const stateFor = (id,origin,create=false) => {
  let state = remembered.get(id);
  if (state && state.origin !== origin) { remembered.delete(id); state = null; }
  if (!state && create) {
    if (remembered.size >= 16) remembered.delete(remembered.keys().next().value);
    state = {origin, rule:null, cancelled:new Set(), disabled:false};
    remembered.set(id,state);
  }
  return state;
};
browser.runtime.onMessage.addListener(async (message,sender) => {
  if (!message || typeof message !== 'object' || sender.frameId !== 0
      || !sender.tab?.active || sender.tab.incognito !== false || !Number.isInteger(sender.tab.id)
      || sender.url !== sender.tab.url) return null;
  const url = eligibleUrl(sender.url);
  if (!vendorOrigin(url)) return null;
  const id = sender.tab.id;
  if (message.type === 'adskill-read-remembered') {
    return stateFor(id,url.origin)?.rule || null;
  }
  if (!validKey(message.key) || !validClaim(message.claim)) return null;
  if (message.type === 'adskill-remember-explicit') {
    const state = stateFor(id,url.origin);
    if (!state || state.disabled || state.cancelled.has(message.claim)) return null;
    state.rule = {key:message.key,claim:message.claim};
    return true;
  }
  if (message.type === 'adskill-forget-explicit') {
    const state = stateFor(id,url.origin);
    if (!state) return null;
    // Retire this exact request even if its asynchronous write has not yet
    // arrived. A stale undo cannot erase a later, separately confirmed rule.
    if (state.cancelled.size >= 32 && !state.cancelled.has(message.claim)) {
      state.disabled = true; state.rule = null; state.cancelled.clear();
      return true;
    }
    state.cancelled.add(message.claim);
    if (state.rule?.claim === message.claim && state.rule.key === message.key) state.rule = null;
    return true;
  }
  return null;
});
browser.tabs.onRemoved.addListener(id => remembered.delete(id));
browser.action.onClicked.addListener(async tab => {
  if (!tab.active || tab.incognito || !Number.isInteger(tab.id)) return;
  const url = eligibleUrl(tab.url);
  const old = remembered.get(tab.id);
  if (old && (!url || old.origin !== url.origin)) remembered.delete(tab.id);
  if (!url) return;
  if (vendorOrigin(url)) stateFor(tab.id,url.origin,true);
  try {
    await browser.scripting.executeScript({target:{tabId:tab.id,frameIds:[0]},files:['picker.js']});
  } catch {
    // No retry, global host access, or native execution fallback.
  }
});
