'use strict';
browser.action.onClicked.addListener(async tab => {
  if (!tab.active || tab.incognito || !Number.isInteger(tab.id)) return;
  let url;
  try { url = new URL(tab.url); } catch { return; }
  if (url.protocol !== 'https:' || url.username || url.password || url.port
      || /(^|\.)(?:onion|local|localhost|internal|pages\.dev|workers\.dev)$/.test(url.hostname)
      || !url.hostname.includes('.') || /^\d/.test(url.hostname)
      || /(?:^|\/)(?:login|log-in|sign-in|signin|sign-up|signup|auth|oauth|payment|checkout|subscribe|account|settings)(?:\/|$)/i.test(url.pathname)
      || /(?:token|secret|password|code|credential|session|signature|auth)=/i.test(url.search)) return;
  try {
    await browser.scripting.executeScript({target:{tabId:tab.id,frameIds:[0]},files:['picker.js']});
  } catch {
    // No retry, global host access, or native execution fallback.
  }
});
