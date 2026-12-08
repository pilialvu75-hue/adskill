package dev.aivexus.adskill;

import java.util.ArrayList;
import java.util.List;

/** Bounded, local-only diagnostic history. The caller cannot supply free text. */
final class StarterDiagnostics {
    static final int CAPACITY = 48;
    enum Event {
        APP_STARTED, UPDATE_CHECK, UPDATE_CURRENT, UPDATE_OFFERED,
        UPDATE_CHECK_UNAVAILABLE, UPDATE_DOWNLOAD, UPDATE_STAGED, UPDATE_DOWNLOAD_FAILED
    }
    record Entry(long minute, Event event) {}

    static List<Entry> read(String serialized) {
        List<Entry> entries = new ArrayList<>();
        if (serialized == null || serialized.length() > 4096) return entries;
        for (String line : serialized.split("\\n")) {
            int split = line.indexOf(':');
            if (split <= 0) continue;
            try {
                long time = Long.parseLong(line.substring(0, split));
                if (time >= 0 && time <= Long.MAX_VALUE / 60000L)
                    entries.add(new Entry(time, Event.valueOf(line.substring(split + 1))));
            } catch (IllegalArgumentException ignored) { }
        }
        return new ArrayList<>(entries.subList(Math.max(entries.size() - CAPACITY, 0), entries.size()));
    }

    static String append(String previous, Event event, long timestampMillis) {
        if (timestampMillis < 0 || event == null) throw new IllegalArgumentException("Invalid event");
        List<Entry> entries = read(previous);
        entries.add(new Entry(timestampMillis / 60000L, event));
        StringBuilder next = new StringBuilder();
        for (int i = Math.max(0, entries.size() - CAPACITY); i < entries.size(); i++) {
            Entry item = entries.get(i);
            next.append(item.minute()).append(':').append(item.event().name()).append('\n');
        }
        return next.toString();
    }

    static final class HiddenEntry {
        private int taps;
        private long started;

        boolean tap(long monotonicMillis) {
            if (taps == 0 || monotonicMillis < started || monotonicMillis - started > 5000) {
                started = monotonicMillis;
                taps = 0;
            }
            if (++taps < 7) return false;
            taps = 0;
            return true;
        }
    }
}
