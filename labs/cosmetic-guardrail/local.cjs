'use strict';
const assert = require('node:assert/strict');
const {firefox} = require('playwright');
const html = `<!doctype html><meta charset="utf-8"><title>Not a live website</title>
<main id="reading"><article id="editorial" class="sponsored">Publisher-supported editorial</article>
<article id="docs" class="adsbygoogle">Documentation about ad products</article>
<div id="widget" class="yandex-rtb">Names are not proof</div>
<aside id="protected" data-pub-placement="visual-sponsor"><ins class="adsbygoogle" data-ad-client="test-only"></ins>
<video controls></video><form><input type="text"></form></aside></main>
<section id="sponsor-rail"><aside id="fixture-slot" data-pub-placement="visual-sponsor"><ins class="adsbygoogle" data-ad-client="test-only">Synthetic display slot</ins></aside>
<aside id="ambiguous" data-pub-placement="visual-sponsor"><p>Site announcement without corroborating marker</p></aside>
<aside id="slot-with-player" data-pub-placement="visual-sponsor"><video controls></video><ins class="adsbygoogle" data-ad-client="test-only"></ins></aside></section>`;
function candidate(optIn) {
  if (!optIn || window !== window.top || location.origin !== 'https://publisher.example.test') return;
  if (document.getElementById('qa-cosmetic-rule')) return;
  const style = document.createElement('style');
  style.id = 'qa-cosmetic-rule';
  style.textContent = '#sponsor-rail > aside[data-pub-placement="visual-sponsor"]:has(> ins.adsbygoogle[data-ad-client]):not(:has(article, nav, [role="navigation"], form, video, audio, dialog, [role="dialog"])) {display:none!important}';
  document.head.append(style);
}
(async()=>{
  const browser=await firefox.launch();
  try {
    const context=await browser.newContext({serviceWorkers:'block'});
    // Never connect to even the fictional hosts; every request is handled in memory.
    await context.route('**/*', route=>route.request().isNavigationRequest()
      ? route.fulfill({contentType:'text/html',body:html}) : route.abort());
    const page=await context.newPage();
    const flags=[
      ['https://publisher.example.test/', true, true],
      ['https://publisher.example.test/', false, false],
      ['https://publisher.example.test:444/', true, false],
      ['http://publisher.example.test/', true, false],
      ['https://publisher.example.test.lookalike.test/', true, false],
    ];
    for (const [url, allowed, expected] of flags) {
      await page.goto(url);
      await page.evaluate(candidate, allowed);
      await page.evaluate(candidate, allowed);
      await page.evaluate(()=>{const node=document.getElementById('fixture-slot').cloneNode(true); node.id='late-fixture'; document.getElementById('sponsor-rail').append(node);});
      const result=await page.evaluate(()=>{
        const hidden=id=>getComputedStyle(document.getElementById(id)).display==='none';
        return {target:hidden('fixture-slot'), late:hidden('late-fixture'),
          styles:document.querySelectorAll('#qa-cosmetic-rule').length,
          ordinary:['editorial','docs','widget','protected','ambiguous','slot-with-player'].map(hidden)};
      });
      assert.deepEqual(result,{target:expected,late:expected,styles:Number(expected),ordinary:Array(6).fill(false)});
    }
    await page.goto('https://publisher.example.test/');
    await page.evaluate(()=>{const f=document.createElement('iframe'); f.src='/child'; document.body.append(f);});
    await page.frameLocator('iframe').locator('#fixture-slot').waitFor({state:'visible',timeout:5000});
    const frame=page.frames().find(f=>f.url()==='https://publisher.example.test/child');
    assert.ok(frame);
    await frame.evaluate(candidate,true);
    assert.equal(await frame.locator('#fixture-slot').isVisible(),true);
    assert.equal(await frame.locator('#qa-cosmetic-rule').count(),0);
    console.log('PASS fictional publisher exact opt-in + late DOM; normal matching editorial, developer content, widgets, player, child frame and wrong origins remain');
  } finally {await browser.close();}
})().catch(err=>{console.error(err);process.exitCode=1;});
