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

const { viewportContent, frameAdBox, restore, pointForZoom, install } =
  require('../app/src/main/assets/reader-overlay.js');
const viewport = viewportContent('width=device-width, initial-scale=1; maximum-scale=1, user-scalable=no');
assert.equal(viewport, 'width=device-width, initial-scale=1, maximum-scale=5, user-scalable=yes');
assert.equal(viewportContent(viewport), viewport);
assert.deepEqual(pointForZoom({innerWidth:400, visualViewport:{width:200,offsetLeft:40,offsetTop:20}},
  300, 240, 600), [140,100]);
assert.deepEqual(pointForZoom({innerWidth:400}, 300, 240, 600), [200,160]);

function withAttrs(node, fields = {}) {
  node.getAttribute = key => Object.hasOwn(fields,key) ? fields[key] : null;
  node.hasAttribute = key => Object.hasOwn(fields,key);
  return node;
}
win.location = {hostname:'manhuaplus.com', href:'https://manhuaplus.com/chapter/'};
const markedFrame = withAttrs(elem('IFRAME','static',overlay),
  {src:'https://unknown.example/show', title:'Advertisement'});
assert.equal(frameAdBox(markedFrame, win), overlay);
assert.equal(frameAdBox(withAttrs(elem('IFRAME','static',overlay),
  {src:'https://ad.doubleclick.net/banner'}), win), overlay);
assert.equal(frameAdBox(withAttrs(elem('IFRAME','static',overlay),
  {src:'https://doubleclick.net.example/player', title:'Video player'}), win), null);
assert.equal(frameAdBox(withAttrs(elem('IFRAME','static',article),
  {src:'https://ad.doubleclick.net/banner'}), win), null);
restore(overlay,'block','');
assert.equal(overlay.hidden,false);
assert.deepEqual(overlay.style.args,['display','block','']);

let callback, scanCount = 0, pending, list = [];
const meta = withAttrs({setAttribute(k, v) { this[k] = v; }},
  {content:'width=device-width, user-scalable=no'});
overlay.isConnected = true;
overlay.style.getPropertyValue = () => 'grid';
overlay.style.getPropertyPriority = () => '';
overlay.style.removeProperty = () => {};
win.document = {
  body,
  head: {},
  querySelector() { return meta; },
  querySelectorAll() { scanCount++; return list; },
  createTreeWalker() { return {nextNode() { return null; }} }
};
win.NodeFilter = {SHOW_TEXT:4};
win.MutationObserver = class { constructor(cb) { callback = cb; } observe() {} };
win.setTimeout = cb => { pending = cb; };
install(win);
assert.match(meta.content, /user-scalable=yes/);
win.__adsKillReader.setAuto(true);
assert.equal(scanCount, 1);
assert.equal(overlay.hidden, false);
list = [markedFrame];
callback();
callback();
pending();
assert.equal(scanCount, 2);
assert.equal(overlay.hidden, true);
win.__adsKillReader.setAuto(false);
assert.equal(overlay.hidden,false);
assert.deepEqual(overlay.style.args,['display','grid','']);
console.log('PASS: pinch viewport, zoom coordinates, ad classification, dynamic overlay and restoration');
