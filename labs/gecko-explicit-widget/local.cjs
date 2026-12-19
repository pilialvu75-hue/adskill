'use strict';
const assert=require('node:assert/strict');
const fs=require('node:fs');
const vm=require('node:vm');
const {firefox}=require('playwright');
const source='https://publisher.example.test/page';
const read=f=>fs.readFileSync(require('node:path').join(__dirname,'extension',f),'utf8');
const manifest=JSON.parse(read('manifest.json'));
assert.deepEqual(manifest.permissions,['activeTab','scripting']);
for (const key of ['host_permissions','optional_host_permissions','content_scripts','externally_connectable','web_accessible_resources'])
  assert.ok(!(key in manifest),key);
const calls=[];
let act;
vm.runInNewContext(read('action.js'),{browser:{action:{onClicked:{addListener:f=>act=f}},scripting:{executeScript:o=>calls.push(o)}}});
const good='<span data-fixture-ad-label="synthetic-only">Synthetic floating ad</span>';
const special={
  consent:'<div role="dialog">Cookie privacy choices <button>Keep my choice</button></div>',
  login:'<form><input type="password"><button>Sign in</button></form>',
  payment:'<form><input autocomplete="cc-number"><button>Pay</button></form>',
  player:'<video controls></video>'
};
const html=(bad='')=>'<!doctype html><meta charset=utf-8><title>Synthetic lab</title>'
  +'<main style="height:2400px"><p>Reading document</p><audio id="neutral" src="/neutral.wav"></audio>'
  +'<button id="start" onclick="document.getElementById(&quot;neutral&quot;).play()">Play sample</button>'
  +Object.entries(special).map(([id,node])=>'<div id="'+id+'">'+node+'</div>').join('')
  +'</main><aside id="fixture-marked-ad" data-fixture-kind="fixed-display-ad" style="position:fixed;bottom:40px;left:2px;width:250px;height:120px">'
  +(bad?special[bad]:good)+'</aside>';
const wav=Buffer.alloc(44+16000);wav.write('RIFF');wav.writeUInt32LE(wav.length-8,4);
wav.write('WAVEfmt ',8);wav.writeUInt32LE(16,16);wav.writeUInt16LE(1,20);wav.writeUInt16LE(1,22);
wav.writeUInt32LE(8000,24);wav.writeUInt32LE(16000,28);wav.writeUInt16LE(2,32);wav.writeUInt16LE(16,34);
wav.write('data',36);wav.writeUInt32LE(wav.length-44,40);
(async()=>{
  for(const tab of [
    {id:2,active:false,url:source},
    {id:2,active:true,url:'http://publisher.example.test/page'},
    {id:2,active:true,url:'https://publisher.example.test:444/page'},
    {id:2,active:true,url:source+'?other=1'},
    {id:2,active:true,url:source+'/other'},
    {id:null,active:true,url:source}]) await act(tab);
  assert.equal(calls.length,0);
  await act({id:9,active:true,url:source});
  assert.equal(JSON.stringify(calls),JSON.stringify([{target:{tabId:9,frameIds:[0]},files:['preview.js']}]));
  const browser=await firefox.launch();
  try{
    const context=await browser.newContext({serviceWorkers:'block'});
    let variant='';
    const outsider='https://outsider.example.test/page';
    // Purposefully identical DOM signature; display semantics belong to the page
    // and may differ without a change to the markup seen by the lab selector.
    const semanticLookalike=html().replace('<main',`<style>
      #fixture-marked-ad span {font-size:0}
      #fixture-marked-ad span::after {content:"Cookie privacy choices";font-size:16px}
    </style><main`);
    await context.route('**/*',route=>{
      const url=new URL(route.request().url());
      if(route.request().isNavigationRequest() && route.request().url()===outsider)
        return route.fulfill({contentType:'text/html',body:semanticLookalike});
      if(url.origin!=='https://publisher.example.test')return route.abort();
      if(url.pathname==='/neutral.wav')return route.fulfill({contentType:'audio/wav',body:wav});
      return route.request().isNavigationRequest()
            ?route.fulfill({contentType:'text/html',body:html(variant)})
            :route.abort();
    });
    const page=await context.newPage();
    const marker=()=>page.locator('#adskill-widget-lab-preview');
    const ad=()=>page.locator('#fixture-marked-ad');
    const preview=()=>page.evaluate(read('preview.js'));
    for(const bad of Object.keys(special)){
      variant=bad;
      await page.goto(source); await preview();
      assert.equal(await marker().count(),0,bad);
      assert.equal(await ad().isVisible(),true,bad);
    }
    // Fixed fictional scope in the bundled source must reject an exact-shaped
    // lookalike from an unapproved origin; never confirm or hide this fixture.
    await page.goto(outsider); await preview();
    assert.equal(await marker().count(),0,'unapproved exact-shaped lookalike');
    assert.equal(await ad().isVisible(),true);
    assert.equal(await ad().locator('span').evaluate(span=>getComputedStyle(span,'::after').content),'"Cookie privacy choices"');
    // Simulate the mistaken generalization in a local test copy, not the bundle.
    // Even exact markup checks would offer a misleading *preview* on this page.
    await page.evaluate(read('preview.js').replace(source,outsider));
    assert.equal(await marker().count(),1,'visual semantics can differ under the same markup guards');
    assert.equal(await ad().isVisible(),true,'the counterexample is never hidden');
    await page.getByRole('button',{name:'Cancel preview'}).click();
    assert.equal(await ad().isVisible(),true);
    console.log('SCOPE EVIDENCE: generic promotion would preview a visual consent lookalike; the actual extension refuses the unapproved origin.');
    variant=''; await page.goto(source);
    // A child frame at the exact same synthetic URL is still forbidden.
    const childReady=page.waitForEvent('framenavigated',{predicate:f=>f.parentFrame()&&f.url()===source});
    await page.evaluate(()=>{let f=document.createElement('iframe');f.src=location.href;document.body.append(f);});
    const frame=await childReady;
    await frame.evaluate(read('preview.js'));
    assert.equal(await frame.locator('#adskill-widget-lab-preview').count(),0);
    await page.locator('iframe').evaluate(el=>el.remove());
    await preview();
    assert.equal(await ad().isVisible(),true,'preview must be inert');
    await page.getByRole('button',{name:'Hide this marked ad'}).evaluate(el=>el.click());
    assert.equal(await ad().isVisible(),true,'untrusted click must not hide');
    await page.getByRole('button',{name:'Cancel preview'}).click();
    assert.equal(await marker().count(),0); assert.equal(await ad().isVisible(),true);
    await preview(); await page.evaluate(()=>history.pushState(null,'','/other'));
    await page.getByRole('button',{name:'Hide this marked ad'}).click();
    assert.equal(await ad().isVisible(),true,'stale page must not hide');
    await preview(); assert.equal(await marker().count(),0);
    await page.goto(source);
    await page.evaluate(()=>window.scrollTo(0,200));
    await preview();
    const y=await page.evaluate(()=>scrollY);
    await page.getByRole('button',{name:'Hide this marked ad'}).click();
    assert.equal(await ad().isVisible(),false);
    assert.equal(await page.evaluate(()=>scrollY),y);
    for(const id of Object.keys(special)) assert.equal(await page.locator('#'+id).isVisible(),true,id);
    await preview(); // The second explicit browser action is routed to undo.
    assert.equal(await ad().isVisible(),true);
    assert.equal(await marker().count(),0);
    await preview();await page.getByRole('button',{name:'Hide this marked ad'}).click();
    await page.getByRole('button',{name:'Play sample'}).click();
    await page.waitForFunction(()=>document.querySelector('#neutral').ended,{},{timeout:8000});
    assert.equal(await ad().isVisible(),false);
    console.log('PASS: no automatic injection; top-frame exact synthetic target only, preview/cancel/confirm/undo, stale URL, consent/sensitive lookalikes, scroll and neutral media.');
  }finally{await browser.close();}
})().catch(err=>{console.error(err);process.exitCode=1;});
