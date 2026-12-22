package dev.aivexus.adskill;

import android.content.Context;
import android.os.Build;
import android.os.SystemClock;
import android.view.MotionEvent;
import android.view.ViewConfiguration;
import android.view.WindowInsets;
import android.view.accessibility.AccessibilityManager;
import android.webkit.WebView;
import org.json.JSONObject;
import java.util.UUID;
import java.util.function.Supplier;

/**
 * Classic WebView has no Gecko APZ result. Observe native touches without
 * consuming them, require a matching passive DOM touch record, and fail closed
 * for unknown, stale or content-handled gestures. No JavaScript/native bridge.
 */
final class ClassicPullRefresh {
    private static final long MAX_GESTURE_MS = 1_600, GRACE_MS = 220;
    private static final float VERTICAL_BIAS = 1.65f;
    record Proof(String url, long navigation, long selection) {}
    private final WebView web;
    private final Supplier<Proof> eligible;
    private final Runnable reload;
    private final AccessibilityManager accessibility;
    private final float threshold;
    private final int slop;
    private Proof installed;
    private String key;
    private boolean ready;
    private Pending pending;

    private static final class Pending {
        final Proof proof;
        final String key;
        final float left, top;
        float endX, endY;
        long released;
        Pending(Proof proof, String key, float left, float top) {
            this.proof = proof; this.key = key; this.left = left; this.top = top;
        }
    }

    ClassicPullRefresh(WebView web, Supplier<Proof> eligible, Runnable reload) {
        this.web = web; this.eligible = eligible; this.reload = reload;
        Context c = web.getContext();
        slop = ViewConfiguration.get(c).getScaledTouchSlop();
        threshold = Math.max(slop * 4f, 72 * web.getResources().getDisplayMetrics().density);
        accessibility = c.getSystemService(AccessibilityManager.class);
    }

    void cancel() { pending = null; }
    void documentChanged() { cancel(); installed = null; key = null; ready = false; }

    /** Called only once the app has an ordinary, committed document. */
    void prepare(Proof proof) {
        if (proof == null) { cancel(); return; }
        if (installed != null && installed.navigation() == proof.navigation()
                && installed.url().equals(proof.url())) return;
        documentChanged();
        installed = proof;
        String next = "__adskillPull_" + UUID.randomUUID().toString().replace("-", "");
        key = next;
        String script = "(function(){if(location.href!==new URL(" + JSONObject.quote(proof.url())
                + ").href)return false;const key=" + JSONObject.quote(next) + ";" + SENSOR + "})()";
        web.evaluateJavascript(script, result -> {
            if (next.equals(key) && "true".equals(result)) ready = true;
        });
    }

    boolean keyboardOrAccessibility() {
        if (!web.isShown() || !web.hasWindowFocus()
                || accessibility != null && accessibility.isTouchExplorationEnabled()) return true;
        if (Build.VERSION.SDK_INT >= 30) {
            var insets = web.getRootWindowInsets();
            return insets == null || insets.isVisible(WindowInsets.Type.ime());
        }
        var visible = new android.graphics.Rect();
        web.getWindowVisibleDisplayFrame(visible);
        return web.getRootView().getHeight() - visible.bottom
                > 100 * web.getResources().getDisplayMetrics().density;
    }

    private boolean atTop() {
        return !web.canScrollVertically(-1) && web.getScrollY() == 0 && web.getScrollX() == 0;
    }

    /** The caller must pass every event through to WebView normally. */
    void observe(MotionEvent event) {
        int action = event.getActionMasked();
        if (action == MotionEvent.ACTION_DOWN) {
            cancel();
            Proof proof = eligible.get();
            if (proof != null && ready && installed != null && key != null
                    && proof.navigation() == installed.navigation() && proof.url().equals(installed.url())
                    && event.getPointerCount() == 1 && event.getToolType(0) == MotionEvent.TOOL_TYPE_FINGER
                    && !keyboardOrAccessibility() && atTop())
                pending = new Pending(proof, key, event.getX(), event.getY());
            return;
        }
        Pending start = pending;
        if (start == null) return;
        float dx = Math.abs(event.getX() - start.left), dy = event.getY() - start.top;
        if (start.released != 0 || action == MotionEvent.ACTION_CANCEL || event.getPointerCount() != 1
                || action == MotionEvent.ACTION_POINTER_DOWN || action == MotionEvent.ACTION_POINTER_UP
                || event.getEventTime() - event.getDownTime() > MAX_GESTURE_MS
                || dy < -slop || (dx > slop && dy < VERTICAL_BIAS * dx)
                || keyboardOrAccessibility() || !atTop() || !start.proof.equals(eligible.get())) {
            cancel(); return;
        }
        if (action == MotionEvent.ACTION_UP) {
            if (dy < threshold || dy < VERTICAL_BIAS * dx) { cancel(); return; }
            start.endX = event.getX(); start.endY = event.getY();
            start.released = SystemClock.uptimeMillis();
            // The real ACTION_UP must reach WebView before its DOM result is read.
            web.postDelayed(() -> inspect(start), 35);
            web.postDelayed(() -> { if (pending == start) cancel(); }, GRACE_MS + 1);
        }
    }

    private boolean stillEligible(Pending start) {
        return pending == start && start.key.equals(key) && start.proof.equals(eligible.get())
                && atTop() && !keyboardOrAccessibility()
                && SystemClock.uptimeMillis() - start.released <= GRACE_MS;
    }

    private void inspect(Pending start) {
        if (!stillEligible(start)) { if (pending == start) cancel(); return; }
        String script = "(function(){if(location.href!==new URL(" + JSONObject.quote(start.proof.url())
                + ").href)return 0;const f=window[" + JSONObject.quote(start.key)
                + "];return typeof f==='function'?f(" + start.left + "," + start.top + ","
                + start.endX + "," + start.endY + "):0;})()";
        web.evaluateJavascript(script, answer -> {
            if (!stillEligible(start)) { if (pending == start) cancel(); return; }
            if ("-1".equals(answer)) { web.postDelayed(() -> inspect(start), 25); return; }
            cancel();
            if ("1".equals(answer)) reload.run();
        });
    }

    // Only ephemeral touch geometry and veto flags in the ordinary page. No
    // credentials, content extraction, interception, network, or persisted state.
    private static final String SENSOR = """
        let current=null;
        const maxAge=1800;
        const input='input,textarea,select,button,a[href],iframe,frame,video,audio,canvas,object,embed,[contenteditable],[role=button],[role=link],[role=textbox],[role=slider],[role=menuitem]';
        function top(){
          const r=document.scrollingElement,v=window.visualViewport;
          return !!r&&r.scrollTop<=1&&Math.abs(r.scrollLeft)<=1&&
            r.scrollWidth<=r.clientWidth+2&&(!v||(Math.abs(v.scale-1)<.01&&Math.abs(v.offsetLeft)<1&&Math.abs(v.offsetTop)<1));
        }
        function noSelection(){
          const s=window.getSelection();
          const a=document.activeElement;
          return (!s||s.isCollapsed)&&(!a||(!a.isContentEditable&&!a.matches(input)));
        }
        function targetAllowed(e){
          if(!e||!e.isConnected||!top()||!noSelection())return false;
          let n=e;
          for(let depth=0;n&&depth<32;depth++,n=n.parentElement){
            if(n.nodeType!==1||n.matches(input)||n.isContentEditable||n.localName.includes('-'))return false;
            const c=getComputedStyle(n), root=n===document.documentElement||n===document.body;
            if(c.overscrollBehaviorY==='contain'||c.overscrollBehaviorY==='none'||
              c.touchAction==='none'||(c.touchAction!=='auto'&&c.touchAction!=='manipulation'&&
                !c.touchAction.split(/ +/).some(x=>x==='pan-y'||x==='pan-down')))return false;
            if(!root&&((/auto|scroll|overlay/.test(c.overflowY)&&n.scrollHeight>n.clientHeight+1)||
              (/auto|scroll|overlay/.test(c.overflowX)&&n.scrollWidth>n.clientWidth+1)))return false;
            if(n===document.documentElement)return true;
          }
          return false;
        }
        // Check the event after its complete dispatch; an ordinary content
        // handler's preventDefault must veto refresh, including touchstart.
        function settle(r,e){
          r.unsettled++; setTimeout(()=>{if(e.defaultPrevented)r.blocked=true;r.unsettled--;},0);
        }
        const opts={capture:true,passive:true};
        addEventListener('touchstart',e=>{
          current=null;
          if(!e.isTrusted||e.touches.length!==1||e.composedPath().some(n=>n&&n.nodeType===11))return;
          const t=e.touches[0], target=e.target;
          if(!targetAllowed(target))return;
          const r={id:t.identifier,x:t.clientX,y:t.clientY,target,started:performance.now(),
            moved:false,ended:0,blocked:false,unsettled:0};
          current=r; settle(r,e);
          setTimeout(()=>{if(current===r)current=null},maxAge);
        },opts);
        addEventListener('touchmove',e=>{
          const r=current;if(!r)return;
          if(!e.isTrusted||e.touches.length!==1||e.touches[0].identifier!==r.id||
            !targetAllowed(r.target)){r.blocked=true;return}
          r.moved=true;settle(r,e);
        },opts);
        addEventListener('touchcancel',()=>{if(current)current.blocked=true;},opts);
        addEventListener('touchend',e=>{
          const r=current;if(!r)return;
          const t=e.changedTouches[0];
          if(!e.isTrusted||e.touches.length||e.changedTouches.length!==1||
             !t||t.identifier!==r.id||!targetAllowed(r.target)){r.blocked=true;return}
          r.ex=t.clientX;r.ey=t.clientY;r.ended=performance.now();settle(r,e);
        },opts);
        Object.defineProperty(window,key,{configurable:false,enumerable:false,value:(x,y,ex,ey)=>{
          const r=current;if(!r||r.blocked)return 0;
          if(!r.ended||r.unsettled)return -1;
          current=null;
          const d=window.devicePixelRatio,now=performance.now();
          if(!Number.isFinite(d)||d<=0||!r.moved||now-r.started>maxAge||now-r.ended>300||
             !targetAllowed(r.target))return 0;
          const near=(a,b)=>Math.abs(a/d-b)<=12;
          return near(x,r.x)&&near(y,r.y)&&near(ex,r.ex)&&near(ey,r.ey)?1:0;
        }});
        return true;
        """;
}
