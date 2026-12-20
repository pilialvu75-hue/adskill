'use strict';
// A single immutable bundled script, only after this extension's own browser action.
browser.action.onClicked.addListener(async tab => {
  if (!tab.active || tab.url !== 'https://publisher.example.test/page' || !Number.isInteger(tab.id)) return;
  try {
    await browser.scripting.executeScript({target:{tabId:tab.id,frameIds:[0]},files:['preview.js']});
  } catch {
    // No host permission, no native callback, and no retry if access was revoked.
  }
});
