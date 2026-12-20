package dev.aivexus.geckoprobe;

import android.app.Activity;
import dev.aivexus.adskill.BrowserTabOverview;
import java.util.ArrayList;
import java.util.List;

/** Maps Gecko's existing tab chrome into the shared chrome-only overview. */
final class EverydayTabOverview {
    record Card(int number, String title, String host, boolean selected, boolean managed,
                Runnable open, Runnable close) {}

    static String host(String url) { return BrowserTabOverview.host(url); }

    static void show(Activity owner, List<Card> cards, Runnable addTab,
                     Runnable reopen, String reopenLabel) {
        var mapped = new ArrayList<BrowserTabOverview.Card>();
        for (Card card : cards) mapped.add(new BrowserTabOverview.Card(card.number(), card.title(),
                card.host(), card.selected(), card.managed(), card.open(), card.close()));
        BrowserTabOverview.show(owner, mapped, addTab, reopen, reopenLabel);
    }
}
