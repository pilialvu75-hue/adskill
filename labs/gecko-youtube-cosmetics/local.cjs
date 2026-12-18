
const assert=require('node:assert/strict');
const {firefox}=require('playwright');
const fs=require('node:fs');
const base='labs/gecko-trusted-request/fixture/src/main/assets/public-tracker/';
const script=fs.readFileSync(base+'youtube-cards.js','utf8');
const manifest=JSON.parse(fs.readFileSync(base+'manifest.json','utf8'));
const slot=manifest.content_scripts.find(s=>s.js.includes('youtube-cards.js'));
assert.equal(slot.all_frames,false);
assert.deepEqual(slot.matches,['https://youtube.com/*','https://www.youtube.com/*','https://m.youtube.com/*']);
const doc=()=>'<html><head></head><body>'+['ytd','ytm'].map(p=>
  ['browse','search'].map(s=>'<'+p+'-'+s+'><'+p+'-promoted-sparkles-web-renderer class="sponsored">sponsor</'+p+'-promoted-sparkles-web-renderer><div class="ordinary">ordinary</div></'+p+'-'+s+'>').join('')).join('')
  +'<div id="movie_player"><video controls muted></video><ytd-promoted-sparkles-web-renderer id="player-child">kept</ytd-promoted-sparkles-web-renderer></div></body></html>';
(async()=>{
 const browser=await firefox.launch();
 try {
  const context=await browser.newContext();
  // Fulfill locally before the network. No DNS, external connection, login, or YouTube traffic.
  await context.route('**/*',r=>r.fulfill({status:200,contentType:'text/html',body:doc()}));
  const page=await context.newPage();
  for(const [url,hide] of [['https://www.youtube.com/results',true],['https://m.youtube.com/',true],['https://youtube.com/',true],['https://www.youtube.com:444/',false],['http://youtube.com/',false],['https://youtube.com.example.test/',false]]){
   await page.goto(url);
   await page.addScriptTag({content:script});
   await page.addScriptTag({content:script});
   const observed=await page.evaluate(()=>({
    hidden:[...document.querySelectorAll('.sponsored')].filter(e=>getComputedStyle(e).display==='none').length,
    ordinary:[...document.querySelectorAll('.ordinary')].filter(e=>getComputedStyle(e).display!=='none').length,
    player:getComputedStyle(document.querySelector('video')).display!=='none' &&
      getComputedStyle(document.querySelector('#player-child')).display!=='none' &&
      document.querySelector('video').controls && !document.querySelector('video').src,
    styles:document.querySelectorAll('#ads-kill-youtube-sponsored-cards').length
   }));
   assert.deepEqual(observed,{hidden:hide?4:0,ordinary:4,player:true,styles:hide?1:0},url);
  }
  await page.goto('https://www.youtube.com/');
  const navigation=page.waitForEvent('framenavigated',{predicate:f=>f.url().endsWith('/frame')});
  await page.evaluate(()=>{const iframe=document.createElement('iframe');iframe.src='/frame';document.body.append(iframe);});
  const frame=await navigation;
  await frame.addScriptTag({content:script});
  assert.equal(await frame.locator('#ads-kill-youtube-sponsored-cards').count(),0);
  console.log('PASS local-only Firefox DOM: YouTube Browse/Search desktop/mobile, preserve ordinary cards/player, strict scheme/host/port/top frame, idempotent.');
 }finally{await browser.close();}
})().catch(e=>{console.error(e);process.exitCode=1;});
