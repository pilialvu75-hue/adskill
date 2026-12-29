"use strict";
// Isolated extension: no content scripts, no headers/bodies, no remote messages, no persistent data.
// The embedder supplies a single visible ordinary-tab scope after explicit favorite consent.
let port=null, armed=null, epoch=0, attempts=0, clearing=false;
const channel="favorite_method_proof";
const nonceOk=s=>typeof s==="string"&&/^[a-f0-9]{32}$/.test(s);
const ownOrigin=s=>{
    try {
        const u=new URL(s);
        return u.protocol==="https:"&&u.port===""&&u.username===""&&u.password===""&&
            u.search===""&&u.hash===""&&u.pathname==="/"&&s===u.origin+"/"&&
            /^[a-z][a-z0-9.-]*\.[a-z]{2,}$/.test(u.hostname)&&
            !/\.(?:onion|i2p|local|localhost|internal|test|invalid|lan|arpa)$/.test(u.hostname) ? u.origin : null;
    } catch (_) { return null; }
};
function exactAddress(raw,origin) {
    try {
        if(typeof raw!=="string"||raw.length>350)return false;
        const u=new URL(raw);
        return u.origin===origin&&u.protocol==="https:"&&u.username===""&&u.password===""&&
            u.port===""&&u.search===""&&u.hash===""&&raw===u.href&&!raw.includes("?")&&!raw.includes("#");
    } catch (_) { return false; }
}
const events=()=>[
    [browser.webRequest.onBeforeRequest,before],
    [browser.webRequest.onCompleted,completed],
    [browser.webRequest.onBeforeRedirect,invalidNetwork],
    [browser.webRequest.onErrorOccurred,invalidNetwork]
];
function detach(state) {
    if(!state)return;
    if(state.timer!==null)clearTimeout(state.timer);
    for(const [event,callback] of events()) {
        try{event.removeListener(callback);}catch(_){}
    }
}
function disarm() {
    epoch++;
    if(armed)detach(armed);
    armed=null;
}
function reject(state) {
    if(armed!==state)return;
    const p=port, nonce=state.nonce;
    disarm();
    if(p===port&&p) p.postMessage({kind:"rejected",nonce});
}
function matching(e,s) {
    return armed===s&&e.tabId===s.tab&&e.frameId===0&&e.type==="main_frame";
}
function before(e) {
    const s=armed;
    if(!s||!matching(e,s))return;
    if(s.request!==null||e.method!=="GET"||!exactAddress(e.url,s.origin)||
       typeof e.requestId!=="string"||e.requestId.length<1||e.requestId.length>128) {
        reject(s);return;
    }
    // Held in memory only until the single request finishes. Never exported as a URL.
    s.request={id:e.requestId,url:e.url};
    s.timer=setTimeout(()=>reject(s),20000);
}
function invalidNetwork(e) {
    const s=armed;
    if(s&&matching(e,s))reject(s);
}
async function completed(e) {
    const s=armed;
    if(!s||!matching(e,s))return;
    if(!s.request||s.request.id!==e.requestId||s.request.url!==e.url||
       e.method!=="GET"||!Number.isInteger(e.statusCode)||e.statusCode<200||e.statusCode>=300) {
        reject(s);return;
    }
    // Freeze first completion while computing a per-lease salted digest. Nothing reusable or raw leaves this extension.
    if(s.completed){reject(s);return;}
    s.completed=true;
    try {
        const digest=await crypto.subtle.digest("SHA-256",new TextEncoder().encode(s.nonce+"\0"+e.url));
        if(armed!==s||port!==s.port)return;
        const hash=Array.from(new Uint8Array(digest),n=>n.toString(16).padStart(2,"0")).join("");
        detach(s);
        armed=null;
        epoch++;
        s.port.postMessage({kind:"verified-get",nonce:s.nonce,tab:s.tab,digest:hash});
    } catch (_) { reject(s); }
}
async function arm(message,p) {
    disarm();
    const id=epoch,origin=ownOrigin(message?.origin),tab=message?.tab,nonce=message?.nonce;
    if(clearing||!origin||!Number.isSafeInteger(tab)||tab<0||!nonceOk(nonce))return;
    let permissions;
    try{permissions=await browser.permissions.getAll();}catch(_){return;}
    if(clearing||id!==epoch||p!==port)return;
    // The extension has no mandatory host permissions. Never arm if another site is granted.
    if(!permissions.permissions.includes("webRequest")||permissions.origins.length!==1||
       permissions.origins[0]!==origin+"/*") {p.postMessage({kind:"arm-unavailable",nonce});return;}
    const state={origin,tab,nonce,request:null,timer:null,completed:false,port:p};
    armed=state;
    try {
        const filter={urls:[origin+"/*"],types:["main_frame"],tabId:tab};
        for(const [event,callback] of events())event.addListener(callback,filter);
        p.postMessage({kind:"armed",nonce,tab});
    }catch(_){disarm();p.postMessage({kind:"arm-unavailable",nonce});}
}
async function clearPermissions() {
    disarm();
    if(clearing)return false;
    clearing=true;
    try {
        const all=await browser.permissions.getAll();
        const permissions=all.permissions.includes("webRequest")?["webRequest"]:[];
        if(permissions.length||all.origins.length)
            await browser.permissions.remove({permissions,origins:all.origins});
        const check=await browser.permissions.getAll();
        return !check.permissions.includes("webRequest")&&check.origins.length===0;
    }catch(_){return false;}
    finally{clearing=false;}
}
async function connect() {
    // Removed on startup/disconnect as well as native explicit deactivation.
    // No listener is registered unless the old optional grants are truly gone.
    if(++attempts>8)return;
    const clean=await clearPermissions();
    let p;
    try{p=browser.runtime.connectNative(channel);}catch(_){setTimeout(connect,500);return;}
    port=p;
    p.onMessage.addListener(m=>{
        if(port!==p||!m)return;
        if(m.kind==="arm"&&clean)arm(m,p);
        else if(m.kind==="clear")clearPermissions().then(ok=>{
            if(port===p)p.postMessage({kind:"cleared",ok});
        });
        else if(m.kind==="disarm")disarm();
    });
    p.onDisconnect.addListener(()=>{
        if(port!==p)return;
        port=null;
        disarm();
        setTimeout(connect,500);
    });
    p.postMessage({kind:clean?"ready":"unavailable"});
}
connect();
