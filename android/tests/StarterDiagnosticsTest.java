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
        System.out.println("PASS: hidden entry, typed history, minute precision and retention");
    }
}
