package dev.aivexus.adskill;

import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Objects;
import java.util.function.Supplier;

/** Bounded, UI-thread-owned tabs. A creator is only called for an explicit new tab. */
final class BrowserTabs<T> {
    static final int LIMIT = 8;
    private final ArrayList<T> entries = new ArrayList<>();
    private int selected = -1;

    int size() { return entries.size(); }
    boolean canAdd() { return size() < LIMIT; }
    T active() { return selected < 0 ? null : entries.get(selected); }

    T add(Supplier<T> create) {
        if (!canAdd()) return null;
        T tab = Objects.requireNonNull(create.get());
        if (contains(tab)) throw new IllegalArgumentException("Tab already present");
        entries.add(tab);
        selected = size() - 1;
        return tab;
    }

    private int indexOf(T tab) {
        for (int i = 0; i < size(); i++) if (entries.get(i) == tab) return i;
        return -1;
    }

    boolean contains(T tab) { return indexOf(tab) >= 0; }

    boolean select(T tab) {
        int position = indexOf(tab);
        if (position < 0) return false;
        selected = position;
        return true;
    }

    T replaceActive(Supplier<T> create) {
        if (selected < 0) return null;
        T replacement = Objects.requireNonNull(create.get());
        if (contains(replacement)) throw new IllegalArgumentException("Tab already present");
        return entries.set(selected, replacement);
    }

    T removeActive() { return remove(active()); }

    T remove(T tab) {
        int position = indexOf(tab);
        if (position < 0) return null;
        T removed = entries.remove(position);
        if (position < selected) selected--;
        else if (position == selected) selected = Math.min(position, size() - 1);
        return removed;
    }

    List<T> snapshot() { return Collections.unmodifiableList(new ArrayList<>(entries)); }
}
