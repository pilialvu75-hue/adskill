package dev.aivexus.adskill;

import java.util.List;
import java.util.Set;

public final class AbiUpdateSelectorTest {
    private static final UpdateChannel BETA = UpdateChannel.forPackage(UpdateChannel.BETA);
    private static final String VERSION = "0.1.25-beta1";
    private static final String TAG = BETA.tagPrefix + VERSION;
    private static final String PREFIX = "https://github.com/pilialvu75-hue/adskill/releases/download/" + TAG + "/";
    private static final String SHA = "sha256:" + "a".repeat(64);
    static AbiUpdateSelector.Asset asset(String abi) {
        String name = BETA.assetName(VERSION).replace("-signed.apk", abi.isEmpty() ? "-signed.apk" : "-" + abi + "-signed.apk");
        return new AbiUpdateSelector.Asset(name, PREFIX + name, SHA, 1024);
    }
    static AbiUpdateSelector.Choice pick(String abi, AbiUpdateSelector.Asset... assets) {
        return AbiUpdateSelector.choose(BETA, VERSION, TAG, new String[]{abi, "armeabi-v7a"}, List.of(assets));
    }
    static void yes(boolean result) { if (!result) throw new AssertionError(); }
    static void rejects(Runnable action) {
        try { action.run(); } catch (SecurityException expected) { return; }
        throw new AssertionError("Missing rejection");
    }
    public static void main(String[] ignored) {
        var generic = asset("");
        var arm = asset("arm64-v8a");
        var v7 = asset("armeabi-v7a");
        var x64 = asset("x86_64");
        yes(pick("arm64-v8a", generic, arm, x64).asset() == arm);
        yes(pick("armeabi-v7a", generic, arm, v7).asset() == v7);
        yes(pick("x86_64", arm, x64).asset() == x64);
        yes(pick("arm64-v8a", v7, generic).asset() == generic);
        yes(pick("arm64-v8a", v7) == null);
        yes(pick("unknown", arm, generic).asset() == generic);
        yes(pick("arm64-v8a", arm).matchesNativeCode(Set.of("arm64-v8a"), Set.of("arm64-v8a")));
        yes(!pick("arm64-v8a", arm).matchesNativeCode(Set.of("armeabi-v7a"), Set.of("arm64-v8a")));
        yes(!pick("arm64-v8a", arm).matchesNativeCode(Set.of("arm64-v8a", "x86_64"), Set.of("arm64-v8a")));
        yes(pick("arm64-v8a", generic).matchesNativeCode(Set.of("arm64-v8a", "x86_64"), Set.of("arm64-v8a")));
        rejects(() -> pick("arm64-v8a", arm, arm));
        rejects(() -> pick("arm64-v8a", new AbiUpdateSelector.Asset(arm.name(), "https://example.test/" + arm.name(), SHA, 1024), generic));
        rejects(() -> pick("arm64-v8a", new AbiUpdateSelector.Asset(arm.name(), arm.url() + "?foo=1", SHA, 1024)));
        rejects(() -> pick("arm64-v8a", new AbiUpdateSelector.Asset(arm.name(), arm.url().replace(TAG, "old-tag"), SHA, 1024)));
        rejects(() -> pick("arm64-v8a", new AbiUpdateSelector.Asset(arm.name(), arm.url(), "", 1024), generic));
        rejects(() -> AbiUpdateSelector.choose(BETA, VERSION, "unrelated", new String[]{"arm64-v8a"}, List.of(arm)));
        rejects(() -> pick("arm64-v8a", new AbiUpdateSelector.Asset(arm.name(), arm.url(), SHA, 120L * 1024 * 1024 + 1)));
        migrationModel();
        System.out.println("PASS: one same-tag exact ABI match, legacy fallback, and fail-closed checks");
    }

    // Models package metadata Android would provide after digest/size validation; no real signing.
    record Archive(String id, long versionCode, Set<String> signers, Set<String> nativeCode) {}
    static boolean mayInstall(Archive incoming, long installedCode, AbiUpdateSelector.Choice c) {
        return UpdateChannel.BETA.equals(incoming.id()) && incoming.versionCode() > installedCode
            && Set.of("dedicated-beta").equals(incoming.signers())
            && c.matchesNativeCode(incoming.nativeCode(), Set.of("arm64-v8a"));
    }
    record Published(String version, String tag, int order, List<AbiUpdateSelector.Asset> assets) {}
    static Published newest(List<Published> feed, String prefix) {
        return feed.stream().filter(r -> r.tag().equals(prefix + r.version()))
            .max(java.util.Comparator.comparingInt(Published::order)).orElseThrow();
    }

    static void migrationModel() {
        var bridge = new Published(VERSION, TAG, 27, List.of(asset("")));
        var template = asset("arm64-v8a");
        String engineVersion = "0.1.26-beta1";
        String engineTag = AbiUpdateSelector.ENGINE_TAG_PREFIX + engineVersion;
        String base = PREFIX.replace(TAG, engineTag);
        String name = template.name().replace(VERSION, engineVersion);
        var large = new AbiUpdateSelector.Asset(name, base + name, SHA, 127_686_839);
        String genericName = BETA.assetName(engineVersion);
        var compatible = new AbiUpdateSelector.Asset(genericName, base + genericName, SHA, 1024);
        var engineRelease = new Published(engineVersion, engineTag, 28, List.of(large, compatible));
        var feed = List.of(engineRelease, bridge); // Both releases are already visible.
        var seenBy24 = newest(feed, BETA.tagPrefix);
        yes(seenBy24 == bridge);
        // .24 looks only for the one generic filename in the one newest legacy release.
        var bridgeChoice = AbiUpdateSelector.choose(BETA, seenBy24.version(), seenBy24.tag(), new String[0], seenBy24.assets());
        yes(bridgeChoice.abi() == null);
        yes(mayInstall(new Archive(UpdateChannel.BETA, bridge.order(), Set.of("dedicated-beta"),
            Set.of("arm64-v8a", "armeabi-v7a", "x86_64")), 26, bridgeChoice));
        rejects(() -> AbiUpdateSelector.choose(BETA, engineVersion, engineTag, new String[0], engineRelease.assets()));
        var seenByBridge = newest(feed, AbiUpdateSelector.ENGINE_TAG_PREFIX);
        yes(seenByBridge == engineRelease);
        var engine = AbiUpdateSelector.chooseEngine(seenByBridge.version(), seenByBridge.tag(),
            new String[]{"arm64-v8a"}, seenByBridge.assets());
        yes(AbiUpdateSelector.chooseEngine(engineVersion, engineTag,
            new String[]{"x86_64"}, engineRelease.assets()).asset() == compatible);
        rejects(() -> AbiUpdateSelector.chooseEngine(VERSION, TAG, new String[]{"arm64-v8a"}, bridge.assets()));
        yes(engine.asset() == large);
        yes(mayInstall(new Archive(UpdateChannel.BETA, 28, Set.of("dedicated-beta"), Set.of("arm64-v8a")), 27, engine));
        yes(!mayInstall(new Archive(UpdateChannel.BETA, 28, Set.of(), Set.of("arm64-v8a")), 27, engine));
        yes(!mayInstall(new Archive(UpdateChannel.BETA, 28, Set.of("other"), Set.of("arm64-v8a")), 27, engine));
        yes(!mayInstall(new Archive(UpdateChannel.BETA, 27, Set.of("dedicated-beta"), Set.of("arm64-v8a")), 27, engine));
        yes(!mayInstall(new Archive(UpdateChannel.STANDARD, 28, Set.of("dedicated-beta"), Set.of("arm64-v8a")), 27, engine));
        yes(!mayInstall(new Archive(UpdateChannel.BETA, 28, Set.of("dedicated-beta"), Set.of("armeabi-v7a")), 27, engine));
    }
}
