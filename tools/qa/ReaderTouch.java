package dev.aivexus.qa;

import android.os.Bundle;
import android.os.SystemClock;
import android.view.InputDevice;
import android.view.MotionEvent;
import android.view.accessibility.AccessibilityNodeInfo;
import android.graphics.RectF;
import androidx.test.platform.app.InstrumentationRegistry;
import org.junit.Test;
import static org.junit.Assert.*;

public final class ReaderTouch {
    @Test public void tapVisibleRenderedLink() {
        var inst = InstrumentationRegistry.getInstrumentation();
        var ui = inst.getUiAutomation();
        String label = InstrumentationRegistry.getArguments().getString("label");
        assertNotNull(label);
        for (int n=0; n<9; n++) {
            var root=ui.getRootInActiveWindow();
            assertNotNull(root);
            assertEquals("dev.aivexus.adskill.beta", root.getPackageName().toString());
            var loc=character(root,label);
            if (loc != null) {
                long t=SystemClock.uptimeMillis();
                for(int action:new int[]{MotionEvent.ACTION_DOWN, MotionEvent.ACTION_UP}) {
                    var e=MotionEvent.obtain(t,SystemClock.uptimeMillis(),action,loc.centerX(),loc.centerY(),0);
                    e.setSource(InputDevice.SOURCE_TOUCHSCREEN);
                    assertTrue(ui.injectInputEvent(e,true));
                    e.recycle();
                }
                return;
            }
            if (!scroll(root)) break;
            SystemClock.sleep(300);
        }
        fail("Known fixture link had no visible glyph coordinates");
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
