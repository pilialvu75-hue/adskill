package dev.aivexus.adskill;

import java.io.IOException;
import java.io.OutputStream;

/** Pins every worker to the TUN output owned by its own VPN session. */
final class DnsSessionOutput {
    interface CurrentSession {
        boolean isCurrent();
    }

    private final OutputStream sessionOut;

    DnsSessionOutput(OutputStream sessionOut) {
        if (sessionOut == null) throw new IllegalArgumentException("session output required");
        this.sessionOut = sessionOut;
    }

    void writeIfCurrent(Object serializationLock, CurrentSession session, byte[] reply)
            throws IOException {
        synchronized (serializationLock) {
            if (session.isCurrent()) sessionOut.write(reply);
        }
    }
}
