const assert = require('node:assert/strict');
const { brandedBox, userBox, hide } = require('../app/src/main/assets/reader-overlay.js');
const win = {innerWidth: 400, innerHeight: 800, getComputedStyle: n => ({position:n.pos})};
function elem(tagName, pos, parentElement, textContent = '', width = 300, height = 180) {
  return {tagName, pos, parentElement, textContent, hidden:false,
    closest: () => null, querySelector: () => null,
    getBoundingClientRect: () => ({width, height}),
    style: {setProperty(...args) { this.args = args; },
      getPropertyValue() { return this.args?.[1] || ''; },
      getPropertyPriority() { return this.args?.[2] || ''; }}};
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
const brandedTray = withAttrs(elem('DIV', 'fixed', body), {id:'dadanews-widget'});
assert.equal(frameAdBox(brandedTray, win), brandedTray);
const unrelatedTray = withAttrs(elem('DIV', 'fixed', body), {id:'notdadanews-widget'});
assert.equal(frameAdBox(unrelatedTray, win), null);
const protectedTray = withAttrs(elem('DIV', 'fixed', article), {id:'dadanews-widget'});
protectedTray.closest = () => article;
assert.equal(frameAdBox(protectedTray, win), null);
const withClasses = (box, ...classes) => Object.assign(box, {
  classList:Object.assign(classes, {contains: cls => classes.includes(cls)})
});
const stickyVendor = withClasses(withAttrs(elem('DIV', 'fixed', body)), 'pubadx-adcash-sticky');
assert.equal(frameAdBox(stickyVendor, win), stickyVendor);
const vendorSlot = withClasses(withAttrs(elem('INS', 'fixed', body), {'data-zoneid':'10516'}), 'pubadx-slot');
assert.equal(frameAdBox(vendorSlot, win), vendorSlot);
const vendorWrapper = withClasses(withAttrs(elem('DIV', 'fixed', body)), 'pax3wrap-k42');
assert.equal(frameAdBox(vendorWrapper, win), vendorWrapper);
const normalReader = withClasses(withAttrs(elem('DIV','fixed',body)), 'reader-sticky');
assert.equal(frameAdBox(normalReader, win), null);
assert.equal(frameAdBox(stickyVendor, {...win,location:{hostname:'example.org'}}), null);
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
assert.equal(scanCount, 2);
assert.equal(overlay.hidden, false);
list = [markedFrame];
callback();
callback();
pending();
assert.equal(scanCount, 4);
assert.equal(overlay.hidden, true);
// The widget can remove the app's hidden attribute and overwrite its style.
overlay.hidden = false;
overlay.style.setProperty('display', 'block', 'important');
callback();
pending();
assert.equal(overlay.hidden, true);
assert.equal(overlay.style.args[1], 'none');
win.__adsKillReader.setAuto(false);
assert.equal(overlay.hidden,false);
assert.deepEqual(overlay.style.args,['display','grid','']);
console.log('PASS: pinch viewport, zoom coordinates, ad classification, dynamic overlay and restoration');

const { validRule } = require('../app/src/main/assets/reader-overlay.js');
const originalRule = ['DIV', 'fixed', 'id', 'dadanews-ad-tray'];
assert.equal(validRule(originalRule), true);
for (const token of ['#ad-tray, main', 'ad-overlay', 'newsletter', 'reader-footer-overlay', 'login-popup-overlay']) {
  assert.equal(validRule(['DIV', 'fixed', 'id', token]), false);
}

function fixture() {
  const pageBody = elem('BODY','static',null);
  function node(id, parent = pageBody, tag = 'DIV', position = 'fixed', unsafe = false) {
    const box = elem(tag,position,parent);
    Object.assign(box, {id, isConnected:true, classList:Object.assign([], {contains:() => false}),
      closest:() => unsafe ? parent : null, querySelector:() => null});
    let display = 'flex';
    let priority = '';
    box.style = {
      getPropertyValue: () => display, getPropertyPriority: () => priority,
      setProperty: (_, value, level) => { display = value; priority = level; },
      removeProperty: () => { display = ''; priority = ''; }
    };
    return box;
  }
  const ad = node('dadanews-ad-tray');
  const other = node('site-controls-overlay');
  const main = node('chapter',pageBody,'MAIN','static');
  const unsafe = node('dadanews-article-ad',main,'DIV','fixed',true);
  const unidentified = node('unidentified');
  const nodes = [ad, other, main, unsafe, unidentified];
  let hit = ad, onMutation, timer;
  const local = {
    ...win,
    location:{ origin:'https://manhuaplus.com', hostname:'manhuaplus.com', pathname:'/series/chapter-1/' },
    document:{
      ...win.document, body:pageBody,
      querySelectorAll: selector => selector === 'DIV[id]' ?
        nodes.filter(n => n.isConnected && n.tagName === 'DIV' && n.id) : [],
      getElementsByClassName: () => [],
      elementFromPoint: () => hit
    },
    MutationObserver: class { constructor(cb) { onMutation = cb; } observe() {} },
    setTimeout: cb => { timer = cb; }
  };
  delete local.__adsKillReader;
  install(local);
  return { local, api:local.__adsKillReader, node, ad, other, main, unsafe, unidentified, nodes,
    pick(box) { hit = box; return this.api.pick(5, 5, 400); },
    mutate() { onMutation(); if (timer) { const callback = timer; timer = null; callback(); } },
    load(rules, accepted = null) {
      this.api.setRemembered(local.location.origin, local.location.pathname, rules, accepted);
    }
  };
}
const before = fixture();
before.load([]);
const result = before.pick(before.ad);
assert.deepEqual(result, {origin:'https://manhuaplus.com', path:'/series/chapter-1/', rule:originalRule});
before.load([result.rule], result.rule);
assert.equal(before.ad.hidden, true);
before.load([]);
assert.equal(before.ad.hidden, false);
assert.equal(before.ad.style.getPropertyValue(), 'flex');
assert.equal(before.unidentified.hidden, false);
assert.equal(before.pick(before.unidentified).rule, null);
before.load([]);
assert.equal(before.unidentified.hidden, true); // one-time hiding is not part of the rule reset
assert.equal(before.pick(before.unsafe).rule, null);
assert.equal(before.main.hidden, false);

const reopened = fixture();
reopened.local.location.pathname = '/series/chapter-2/';
reopened.api.setRemembered('https://different.example', '/series/chapter-2/', [originalRule]);
reopened.api.setRemembered('https://manhuaplus.com', '/another/chapter-2/', [originalRule]);
assert.equal(reopened.ad.hidden, false);
reopened.load([originalRule]);
assert.equal(reopened.ad.hidden, true);
assert.equal(reopened.other.hidden, false);
assert.equal(reopened.main.hidden, false);
reopened.ad.style.setProperty('display', 'flex', 'important');
reopened.ad.hidden = false;
reopened.mutate();
assert.equal(reopened.ad.hidden, true);
assert.equal(reopened.ad.style.getPropertyValue(), 'none');
const duplicate = reopened.node('dadanews-ad-tray');
reopened.nodes.push(duplicate);
reopened.mutate();
assert.equal(reopened.ad.hidden, false);
assert.equal(duplicate.hidden, false);
reopened.ad.isConnected = false;
reopened.mutate();
assert.equal(duplicate.hidden, true);
duplicate.id = 'not-an-identified-ad';
reopened.mutate();
assert.equal(duplicate.hidden, false);
duplicate.id = 'dadanews-ad-tray';
reopened.mutate();
assert.equal(duplicate.hidden, true);
reopened.local.location.pathname = '/another/chapter-3/';
reopened.mutate();
assert.equal(duplicate.hidden, false);
console.log('PASS: manual capture and confirmation, one-time fallback, page/origin isolation, reopen, duplicate protection, mutation, reset');

const { installYoutubeSponsoredCards } = require('../app/src/main/assets/reader-overlay.js');
function youtubeStyleFixture(url, embedded = false) {
  const elements = [];
  const page = {
    location: new URL(url),
    document: {
      head: {appendChild(element) { elements.push(element); }},
      getElementById: id => elements.find(element => element.id === id),
      createElement: tag => ({tag})
    }
  };
  page.top = embedded ? {} : page;
  return {page, elements};
}

for (const host of ['https://youtube.com', 'https://www.youtube.com', 'https://m.youtube.com:443']) {
  const {page, elements} = youtubeStyleFixture(host);
  installYoutubeSponsoredCards(page);
  installYoutubeSponsoredCards(page);
  assert.equal(elements.length, 1, 'style injection must be idempotent');
  assert.equal(elements[0].tag, 'style');
  const [list, declaration] = elements[0].textContent.split('{');
  assert.deepEqual(list.trim().split(','), [
    'ytd-browse ytd-promoted-sparkles-web-renderer',
    'ytd-search ytd-promoted-sparkles-web-renderer',
    'ytm-browse ytm-promoted-sparkles-web-renderer',
    'ytm-search ytm-promoted-sparkles-web-renderer'
  ], 'only explicit sponsored cards inside Browse/Search are targeted');
  assert.match(declaration, /^ display: none !important; }$/);
}

for (const [url, embedded] of [
  ['http://m.youtube.com', false], ['https://m.youtube.com:444', false],
  ['https://www.youtube.com.example.org', false], ['https://notyoutube.com', false],
  ['https://studio.youtube.com', false], ['https://music.youtube.com', false],
  ['https://youtube-nocookie.com', false], ['https://www.youtube.com', true]
]) {
  const {page, elements} = youtubeStyleFixture(url, embedded);
  installYoutubeSponsoredCards(page);
  assert.equal(elements.length, 0, url);
}
// The packaged lifecycle enters install() whether ManhuaPlus auto-hide is
// enabled or disabled; YouTube does not depend on that site's setAuto toggle.
const alreadyInstalled = youtubeStyleFixture('https://m.youtube.com/results');
alreadyInstalled.page.__adsKillReader = {setAuto() { throw new Error('unrelated preference'); }};
install(alreadyInstalled.page);
assert.equal(alreadyInstalled.elements.length, 1);
console.log('PASS: YouTube Web narrow style scope, HTTPS/host/frame guard and idempotence');
