/* Independent baseline only. No account, consent workaround, ad skipping, or changes to the site. */
const main = async () => {
    const sleep = n => new Promise(resolve => setTimeout(resolve, n));
    const valid = value => {
        try {
            const u = new URL(value);
            return ['www.youtube.com', 'm.youtube.com'].includes(u.hostname) &&
                u.pathname === '/watch' && u.searchParams.get('v') === 'DIkqs9_FK28';
        } catch { return false; }
    };
    let target;
    for (let i=0; i<30; i++) {
        try {
            const out = await fetch('http://127.0.0.1:9222/json/list', {signal:AbortSignal.timeout(2000)});
            target = (await out.json()).find(t => valid(t.url));
        } catch {}
        if (target) break;
        await sleep(1000);
    }
    if (!target) throw Error('Inconclusive: exact public watch page not reached or debug inspection unavailable. No authentication or consent attempted.');
    const ws = new WebSocket(target.webSocketDebuggerUrl);
    await new Promise((ok, no) => {
        ws.addEventListener('open',ok,{once:true});
        ws.addEventListener('error',no,{once:true});
    });
    let count = 0;
    async function call(method, params) {
        const id=++count;
        return new Promise((resolve,reject) => {
            const timer=setTimeout(() => { ws.removeEventListener('message', onmessage); reject(Error('Debug command timeout')); },4000);
            function onmessage(event) {
                const message=JSON.parse(event.data);
                if (message.id !== id) return;
                clearTimeout(timer);
                ws.removeEventListener('message',onmessage);
                if (message.error) return reject(Error('Debug command failed'));
                resolve(message.result);
            }
            ws.addEventListener('message',onmessage);
            ws.send(JSON.stringify({id,method,params}));
        });
    }
    const read=async ()=>(await call('Runtime.evaluate',{returnByValue:true,expression:
        '(() => { const player=document.querySelector("#movie_player"); const video=player?.querySelector("video"); const rect=video?.getBoundingClientRect();'
        + 'return { url:location.href, visible:!!rect&&rect.width>40&&rect.height>40, x:rect?Math.round(rect.left+rect.width/2):0, y:rect?Math.round(rect.top+rect.height/2):0,'
        + 'authWall:[...document.querySelectorAll("iframe[src*=\\"recaptcha\\"],[id*=\\"captcha\\"],ytd-consent-bump-v2-lightbox")].some(n=>{const r=n.getBoundingClientRect();const style=getComputedStyle(n);return r.width>5&&r.height>5&&style.visibility!=="hidden"&&style.display!=="none";}), ad:player?.classList.contains("ad-showing")??false,'
        + 'paused:video?.paused??true, width:video?.videoWidth??0, height:video?.videoHeight??0, time:video?.currentTime??0};})()'})).result.value;
    try {
        let start = null, clicked = false;
        for(let i=0;i<35;i++) {
            const state=await read();
            if (!valid(state.url))
                throw Error('Inconclusive: watch page redirected or browser returned a different document. No navigation workaround.');
            if (state.authWall)
                throw Error('Inconclusive: visible consent or verification on the watch page. Stopped without workaround.');
            if (state.visible && state.paused && !clicked && !state.ad) {
                for(const type of ['mousePressed','mouseReleased'])
                    await call('Input.dispatchMouseEvent',{type,x:state.x,y:state.y,button:'left',clickCount:1});
                clicked=true;
            }
            if (!state.ad && !state.paused && state.width>0 && state.height>0) {
                start ??= state.time;
                if(state.time >= start+1) {
                    console.log('PASS signed-out public NASA playback in exact .25 WebView: decoded dimensions and currentTime advanced, no ad filtering claim.');
                    return;
                }
            } else start=null;
            await sleep(1500);
        }
        throw Error('Inconclusive: no qualifying public-program playback observed. No filtering claim.');
    } finally { ws.close(); }
};
main().catch(e=>{ console.error(e.message); process.exitCode=1; });
