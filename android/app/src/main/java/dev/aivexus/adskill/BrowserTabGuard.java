package dev.aivexus.adskill;

import java.net.URI;

/** Independent policy for one WebView. Only interception reads origin/closed off the UI thread. */
final class BrowserTabGuard {
    private volatile String approvedOrigin;
    private volatile boolean closed;
    private URI pending;

    boolean closed() { return closed; }
    String origin() { return approvedOrigin; }
    URI pending() { return pending; }

    boolean allows(URI target) {
        return !closed && BrowserGuard.allowNavigation(approvedOrigin, target);
    }

    boolean blocks(URI target, boolean mainFrame) {
        return closed || BrowserGuard.blockResource(approvedOrigin, target, mainFrame);
    }

    boolean authorize(URI target) {
        clearPending();
        if (closed || target == null || BrowserGuard.https(target.toASCIIString()) == null)
            return false;
        approvedOrigin = BrowserGuard.origin(target);
        return true;
    }

    void blocked(URI target, boolean foregroundGesture) {
        pending = !closed && foregroundGesture && target != null && !allows(target)
            && BrowserGuard.https(target.toASCIIString()) != null ? target : null;
    }

    URI takePending() {
        URI target = pending;
        clearPending();
        return target;
    }

    void clearPending() { pending = null; }

    void close() {
        closed = true;
        approvedOrigin = null;
        clearPending();
    }
}
