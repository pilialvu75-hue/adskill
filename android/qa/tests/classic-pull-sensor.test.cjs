'use strict';
const fs=require('node:fs'),vm=require('node:vm'),assert=require('node:assert/strict');
const path=require('node:path');
const java=fs.readFileSync(path.resolve(__dirname,'../../app/src/directOverlay/main/java/dev/aivexus/adskill/ClassicPullRefresh.java'),'utf8');
const sensor=java.match(/private static final String SENSOR = """([\s\S]*?)""";/)[1];
function make(opts={}){
  const events={},timers=[];
  let now=10;
  const root={nodeType:1,localName:'html',isConnected:true,scrollTop:opts.offTop?10:0,scrollLeft:0,scrollWidth:360,clientWidth:360,matches:()=>false};
  const body={nodeType:1,localName:'body',isConnected:true,parentElement:root,matches:()=>false};
  const target={nodeType:1,localName:opts.input?'textarea':'p',isConnected:true,parentElement:body,
    matches:()=>!!opts.input,scrollHeight:opts.nested?900:50,clientHeight:50,scrollWidth:100,clientWidth:100};
  const window={devicePixelRatio:1.5,visualViewport:{scale:1,offsetTop:0,offsetLeft:0},
    getSelection:()=>({isCollapsed:!opts.selection})};
  const ctx={window,document:{scrollingElement:root,documentElement:root,body,activeElement:body},
    getComputedStyle:n=>({overscrollBehaviorY:opts.css&&n===root?'none':'auto',
      touchAction:opts.touchCss&&n===root?'none':'auto',overflowY:opts.nested&&n===target?'auto':'visible',overflowX:'visible'}),
    performance:{now:()=>now},setTimeout:(fn,delay)=>timers.push({fn,delay}),
    addEventListener:(name,fn)=>events[name]=fn};
  vm.runInNewContext('(function(){const key="probe";'+sensor+'})()',ctx);
  function flush(){for(let i=timers.length-1;i>=0;i--)if(timers[i].delay===0)timers.splice(i,1)[0].fn();}
  function fire(name,x,y,extra={}){
    const touch={identifier:7,clientX:x,clientY:y};
    const e={isTrusted:true,touches:name==='touchend'?[]:[touch],changedTouches:[touch],
      target,composedPath:()=>[target,body,root],defaultPrevented:false,...extra};
    events[name](e);return e;
  }
  function drag({prevent=false,cancel=false}={}){
    const start=fire('touchstart',100,200);if(prevent)start.defaultPrevented=true;flush();
    now+=100;fire('touchmove',100,250);flush();
    now+=100;if(cancel)fire('touchcancel',100,300);else fire('touchend',100,300);
    flush();
  }
  const read=(x=150,y=300,ex=150,ey=450)=>window.probe(x,y,ex,ey);
  return {drag,read,fire,flush,advance:ms=>now+=ms};
}
let good=make();good.drag();assert.equal(good.read(),1);assert.equal(good.read(),0);
for(const cfg of [{offTop:true},{nested:true},{input:true},{selection:true},{css:true},{touchCss:true}]){
  let x=make(cfg);x.drag();assert.equal(x.read(),0,JSON.stringify(cfg));
}
let prevented=make();prevented.drag({prevent:true});assert.equal(prevented.read(),0);
let cancelled=make();cancelled.drag({cancel:true});assert.equal(cancelled.read(),0);
let unmatched=make();unmatched.drag();assert.equal(unmatched.read(999),0);assert.equal(unmatched.read(),0);
let stale=make();stale.drag();stale.advance(400);assert.equal(stale.read(),0);
let noMove=make();noMove.fire('touchstart',100,200);noMove.flush();noMove.fire('touchend',100,300);noMove.flush();assert.equal(noMove.read(),0);
let untrusted=make();untrusted.fire('touchstart',100,200,{isTrusted:false});untrusted.flush();untrusted.fire('touchend',100,300);assert.equal(untrusted.read(),0);
console.log('PASS: passive DOM touch record only affirms matched ordinary gestures, once; veto, selection, nested, input, CSS, stale, untrusted and no-move denied.');
