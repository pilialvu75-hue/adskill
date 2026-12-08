const assert = require('node:assert/strict');
const { brandedBox, userBox, hide } = require('../app/src/main/assets/reader-overlay.js');
const win = {innerWidth: 400, innerHeight: 800, getComputedStyle: n => ({position:n.pos})};
function elem(tagName, pos, parentElement, textContent = '', width = 300, height = 180) {
  return {tagName, pos, parentElement, textContent, hidden:false,
    getBoundingClientRect: () => ({width, height}),
    style: {setProperty(...args) { this.args = args; }}};
}
const body = elem('BODY', 'static', null);
const article = elem('ARTICLE', 'static', body);
const manga = elem('IMG', 'static', article);
const overlay = elem('DIV', 'fixed', body);
const label = elem('SPAN', 'static', overlay, 'Dadanews');
assert.equal(brandedBox(label, win), overlay);
assert.equal(brandedBox(elem('SPAN','static',article,'Dadanews'), win), null);
assert.equal(brandedBox(elem('SPAN','static',overlay,'Read more'), win), null);
assert.equal(userBox(manga, win), null);
assert.equal(userBox(elem('IMG','static',overlay), win), overlay);
const iframe = elem('IFRAME', 'static', body);
assert.equal(userBox(iframe, win), iframe);
const fullScreen = elem('DIV', 'fixed', body, '', 400, 800);
assert.equal(userBox(elem('SPAN','static',fullScreen), win), null);
assert.equal(hide(overlay), true);
assert.deepEqual(overlay.style.args,['display','none','important']);
assert.equal(hide(overlay), false);
assert.equal(manga.hidden, false);
console.log('PASS: overlay branding, manual selection, full-screen guard and manga preservation');
