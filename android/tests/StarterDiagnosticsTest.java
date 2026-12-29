package dev.aivexus.adskill;

public final class StarterDiagnosticsTest {
    private static void verify(boolean ok, String label) {
        if (!ok) throw new AssertionError(label);
    }

    public static void main(String[] args) {
        var entry = new StarterDiagnostics.HiddenEntry();
        for (int i = 0; i < 6; i++) verify(!entry.tap(1000 + i * 100), "must wait seven taps");
        verify(entry.tap(6000), "seventh tap at five seconds opens");
        verify(!entry.tap(6100), "opening resets counter");
        for (int i = 0; i < 5; i++) verify(!entry.tap(6200 + i * 100), "new tap sequence");
        verify(!entry.tap(11200), "expired window resets counter");
        String history = "1:https://private.example\n2:UPDATE_CHECK\n-1:APP_STARTED\n";
        verify(StarterDiagnostics.read(history).size() == 1, "reject free text and invalid times");
        history = StarterDiagnostics.append(history, StarterDiagnostics.Event.UPDATE_STAGED, 119999);
        verify(!history.contains("private") && history.contains("1:UPDATE_STAGED"),
            "write only named typed events with minute precision");
        for (int i = 0; i < 60; i++) history = StarterDiagnostics.append(
            history, StarterDiagnostics.Event.APP_STARTED, i * 60000L);
        var read = StarterDiagnostics.read(history);
        verify(read.size() == StarterDiagnostics.CAPACITY && read.get(0).minute() == 12,
            "history persists in bounded serialization");
        verify(StarterDiagnostics.read("9223372036854775807:APP_STARTED").isEmpty(),
            "cannot overflow when displaying a stored minute");
        String session = "12345678-1234-4abc-8def-123456789abc";
        String exported = StarterDiagnostics.exportReport(
            "1234567:APP_STARTED\n1234568:UPDATE_CHECK\n1234569:https://private.example\n",
            "0.1.26-beta23", session);
        verify(exported.equals("{\"schema\":\"aivexus.adskill.diagnostics.report.v1\",\"producer\":\"adskill\","
            + "\"platform\":\"android\",\"version\":\"0.1.26-beta23\",\"session\":\"" + session + "\","
            + "\"events\":[{\"sequence\":1,\"event\":\"APP_STARTED\"},{\"sequence\":2,\"event\":\"UPDATE_CHECK\"}]}\n"),
            "deterministic report omits absolute times and private event");
        for (String invalid : new String[] {"https://private.example", "0.1.26-beta23+private", "0.1.26-beta23\n"}) {
            try {
                StarterDiagnostics.exportReport("1:APP_STARTED\n", invalid, session);
                throw new AssertionError("invalid version exported");
            } catch (IllegalArgumentException expected) { }
        }
        try {
            StarterDiagnostics.exportReport("1:APP_STARTED\n", "0.1.26-beta23", "device-id");
            throw new AssertionError("invalid session exported");
        } catch (IllegalArgumentException expected) { }
        try {
            StarterDiagnostics.exportReport("1:private-chat\n", "0.1.26-beta23", session);
            throw new AssertionError("empty filtered report exported");
        } catch (IllegalArgumentException expected) { }
        verify(StarterDiagnostics.exportReport(history, "0.1.26-beta23", session)
            .contains("{\"sequence\":48,\"event\":\"APP_STARTED\"}"), "export retains 48 events");
        System.out.println("PASS: hidden entry, typed history, minute precision and retention");
    }
}
