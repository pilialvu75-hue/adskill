package dev.aivexus.adskill;

import android.text.Html;
import android.text.SpannableString;
import android.text.Spanned;
import android.text.style.ClickableSpan;
import android.text.style.URLSpan;
import android.view.View;
import java.util.function.BiConsumer;

/** Renders text and only internal link callbacks; never hands a URL to an Android intent. */
final class TorReaderLinks {
    private TorReaderLinks() {}
    static CharSequence render(TorReaderClient.Target base, TorReaderClient.Page page,
            BiConsumer<SpannableString,TorReaderClient.Target> navigate) {
        if (!page.html()) return page.text();
        Spanned parsed = Html.fromHtml(page.text(), Html.FROM_HTML_MODE_COMPACT);
        var text = new SpannableString(parsed.toString());
        int count = 0;
        for (URLSpan link : parsed.getSpans(0, parsed.length(), URLSpan.class)) {
            if (++count > 160) break;
            var target = TorReaderNavigation.link(base, link.getURL());
            int start = parsed.getSpanStart(link), end = parsed.getSpanEnd(link);
            if (target == null || start < 0 || end <= start) continue;
            text.setSpan(new ClickableSpan() {
                @Override public void onClick(View view) { navigate.accept(text, target); }
            }, start, end, Spanned.SPAN_EXCLUSIVE_EXCLUSIVE);
        }
        return text;
    }
}
