package dev.aivexus.qa;

import android.os.Bundle;
import android.os.SystemClock;
import android.text.Spanned;
import android.text.style.ClickableSpan;
import java.util.Locale;
import android.view.InputDevice;
import android.view.MotionEvent;
import android.view.accessibility.AccessibilityNodeInfo;
import android.graphics.RectF;
import androidx.test.platform.app.InstrumentationRegistry;
import org.junit.Test;
import static org.junit.Assert.*;

public final class ReaderTouch {
    @Test public void submitFocusedAddressWithImeGo() {
        var ui = InstrumentationRegistry.getInstrumentation().getUiAutomation();
        var root = readerWindow(ui);
        assertNotNull("Reader accessibility window unavailable", root);
        var field = root.findFocus(AccessibilityNodeInfo.FOCUS_INPUT);
        assertNotNull("Address field is not focused", field);
        assertEquals("dev.aivexus.adskill.beta", field.getPackageName().toString());
        assertTrue("Focus must be an editable address", field.isEditable());
        assertTrue("IME action unavailable",
                field.getActionList().contains(AccessibilityNodeInfo.AccessibilityAction.ACTION_IME_ENTER));
        assertTrue("IME action rejected",
                field.performAction(AccessibilityNodeInfo.AccessibilityAction.ACTION_IME_ENTER.getId()));
        System.out.println("QA_TOR_IME_GO_DISPATCH");
    }

    @Test public void tapVisibleRenderedLink() {
        var inst = InstrumentationRegistry.getInstrumentation();
        var ui = inst.getUiAutomation();
        String label = InstrumentationRegistry.getArguments().getString("label");
        assertNotNull(label);
        AccessibilityNodeInfo root=null;
        for (int n=0; n<9; n++) {
            root=readerWindow(ui);
            assertNotNull("Reader accessibility window unavailable after startup",root);
            var loc=character(root,label);
            if (loc != null) {
                long t=SystemClock.uptimeMillis();
                for(int action:new int[]{MotionEvent.ACTION_DOWN, MotionEvent.ACTION_UP}) {
                    var e=MotionEvent.obtain(t,SystemClock.uptimeMillis(),action,loc.centerX(),loc.centerY(),0);
                    e.setSource(InputDevice.SOURCE_TOUCHSCREEN);
                    assertTrue(ui.injectInputEvent(e,true));
                    e.recycle();
                }
                System.out.println("QA_LINK_ACTIVATION touch");
                return;
            }
            if (!scroll(root)) break;
            SystemClock.sleep(300);
        }
        root=readerWindow(ui);
        assertNotNull("Reader accessibility window unavailable after scrolling",root);
        // Android exposes ClickableSpan actions via the service connection when
        // text character rectangles are unavailable on a disposable emulator.
        // Match only the named fixture link; do not dump page text or addresses.
        var span=span(root,label);
        assertNotNull("Known fixture link unavailable by touch and accessibility",span);
        span.onClick(null);
        System.out.println("QA_LINK_ACTIVATION accessibility");
    }
    private static AccessibilityNodeInfo readerWindow(android.app.UiAutomation ui) {
        for(int i=0;i<20;i++) {
            var root=ui.getRootInActiveWindow();
            if(root != null && "dev.aivexus.adskill.beta".contentEquals(root.getPackageName())) return root;
            SystemClock.sleep(350);
        }
        return null;
    }
    private static ClickableSpan span(AccessibilityNodeInfo node, String label) {
        if(node==null) return null;
        if(node.getText() instanceof Spanned t) {
            for(var link:t.getSpans(0,t.length(),ClickableSpan.class)) {
                int start=t.getSpanStart(link), end=t.getSpanEnd(link);
                if(start>=0 && end>start &&
                    t.subSequence(start,end).toString().toLowerCase(Locale.ROOT).contains(label.toLowerCase(Locale.ROOT)))
                    return link;
            }
        }
        for(int i=0;i<node.getChildCount();i++){var found=span(node.getChild(i),label);if(found!=null)return found;}
        return null;
    }
    private static RectF character(AccessibilityNodeInfo node, String label) {
        if(node==null) return null;
        var text=node.getText();
        int at=text==null?-1:text.toString().indexOf(label);
        String key=AccessibilityNodeInfo.EXTRA_DATA_TEXT_CHARACTER_LOCATION_KEY;
        if(at>=0 && node.getAvailableExtraData().contains(key)) {
            var args=new Bundle();
            args.putInt(AccessibilityNodeInfo.EXTRA_DATA_TEXT_CHARACTER_LOCATION_ARG_START_INDEX,at+1);
            args.putInt(AccessibilityNodeInfo.EXTRA_DATA_TEXT_CHARACTER_LOCATION_ARG_LENGTH,1);
            if(node.refreshWithExtraData(key,args)) {
                var rectangles=node.getExtras().getParcelableArray(key);
                if(rectangles!=null && rectangles.length==1 && rectangles[0] instanceof RectF r && !r.isEmpty()) {
                    var bounds=new android.graphics.Rect();
                    node.getBoundsInScreen(bounds);
                    if(bounds.contains((int)r.centerX(),(int)r.centerY())) return r;
                }
            }
        }
        for(int i=0;i<node.getChildCount();i++){var found=character(node.getChild(i),label);if(found!=null)return found;}
        return null;
    }
    private static boolean scroll(AccessibilityNodeInfo node) {
        if(node==null)return false;
        if(node.isScrollable() && node.performAction(AccessibilityNodeInfo.ACTION_SCROLL_FORWARD))return true;
        for(int i=0;i<node.getChildCount();i++)if(scroll(node.getChild(i)))return true;
        return false;
    }
}
