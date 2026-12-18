package dev.aivexus.adskill;

import android.os.SystemClock;
import android.text.Spannable;
import android.text.method.LinkMovementMethod;
import android.text.style.ClickableSpan;
import android.text.style.URLSpan;
import android.view.MotionEvent;
import android.view.View;
import android.widget.TextView;
import androidx.test.platform.app.InstrumentationRegistry;
import java.util.ArrayList;
import org.junit.Test;
import static org.junit.Assert.*;

/** Offline Android framework touch fixture. No Intent, Tor or network is involved. */
public final class TorReaderLinkAndroidSmoke {
    @Test public void renderedLinkRespondsToTouchButOriginalUrlSpansNeverRemain() {
        var instrument = InstrumentationRegistry.getInstrumentation();
        instrument.runOnMainSync(() -> {
            var address = TorReaderClient.target("https://example.test/docs/");
            var calls = new ArrayList<TorReaderClient.Target>();
            var html = "<p><a href='child'>Allowed relative</a></p>"
                + "<p><a href='intent://example.test/'>Rejected intent</a></p>"
                + "<p><a href='https://other.test/path?token=fixture'>Rejected parameter</a></p>"
                + "<p><a href='https://other.test/path'>Allowed distinct origin</a></p>";
            var result = TorReaderLinks.render(address, new TorReaderClient.Page(html, true),
                (text, target) -> calls.add(target));
            TextView view = new TextView(instrument.getTargetContext());
            view.setLayoutParams(new android.view.ViewGroup.LayoutParams(680, 600));
            view.setText(result, TextView.BufferType.SPANNABLE);
            view.setMovementMethod(LinkMovementMethod.getInstance());
            view.measure(View.MeasureSpec.makeMeasureSpec(680, View.MeasureSpec.EXACTLY),
                View.MeasureSpec.makeMeasureSpec(600, View.MeasureSpec.EXACTLY));
            view.layout(0, 0, 680, 600);
            Spannable text = (Spannable)view.getText();
            assertEquals(0, text.getSpans(0, text.length(), URLSpan.class).length);
            assertEquals(2, text.getSpans(0, text.length(), ClickableSpan.class).length);
            pressText(view, text, "Rejected intent");
            pressText(view, text, "Rejected parameter");
            assertTrue(calls.isEmpty());
            pressText(view, text, "Allowed relative");
            assertEquals(1, calls.size());
            assertEquals("https://example.test/docs/child", TorReaderNavigation.address(calls.get(0)));
            assertTrue(TorReaderNavigation.sameOrigin(address,calls.get(0)));
            pressText(view, text, "Allowed distinct origin");
            assertEquals(2, calls.size());
            assertFalse(TorReaderNavigation.sameOrigin(address,calls.get(1)));
        });
    }
    private static void pressText(TextView view, Spannable text, String label) {
        int at=text.toString().indexOf(label)+2;
        assertTrue(at>=2);
        var layout=view.getLayout();
        var line=layout.getLineForOffset(at);
        float x=layout.getPrimaryHorizontal(at)+view.getTotalPaddingLeft();
        float y=(layout.getLineTop(line)+layout.getLineBottom(line))/2f+view.getTotalPaddingTop();
        long now=SystemClock.uptimeMillis();
        var down=MotionEvent.obtain(now,now,MotionEvent.ACTION_DOWN,x,y,0);
        var up=MotionEvent.obtain(now,now+20,MotionEvent.ACTION_UP,x,y,0);
        try {
            view.getMovementMethod().onTouchEvent(view,text,down);
            view.getMovementMethod().onTouchEvent(view,text,up);
        } finally { down.recycle(); up.recycle(); }
    }
}
