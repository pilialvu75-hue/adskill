package dev.aivexus.geckoprobe;

/** A single explicit, redacted screenshot session; never a browser-wide permission. */
final class NexusCapturePolicy {
    enum Surface { REDACTED_GROUP, WORKSPACE, GROUP_SETUP, CONTENT_ENTRY, CONTENT_PREVIEW, LOCAL_REPOSITORY_INTENT, PROTECTED }
    private NexusCapturePolicy() {}
    static boolean allow(boolean explicitOptIn, boolean ordinaryBrowser, Surface surface) {
        return explicitOptIn && ordinaryBrowser && (surface == Surface.REDACTED_GROUP
                || surface == Surface.GROUP_SETUP || surface == Surface.WORKSPACE);
    }
}
