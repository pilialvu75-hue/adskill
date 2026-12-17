package dev.aivexus.adskill;

import java.util.Collection;
import java.util.Set;

/** Packaging lab only: not connected to the installed app's updater. */
final class AbiUpdateSelector {
    private static final Set<String> ABIS = Set.of("arm64-v8a", "armeabi-v7a", "x86_64");
    private static final String RELEASE = "https://github.com/pilialvu75-hue/adskill/releases/download/";
    private static final long MAX = 120L * 1024 * 1024;
    record Asset(String name, String url, String digest, long bytes) {}
    record Choice(Asset asset, String abi) {
        /** Given ABI directories from validated APK ZIP contents, never from remote metadata. */
        boolean matchesNativeCode(Set<String> packaged, Set<String> device) {
            return abi != null ? packaged.equals(Set.of(abi)) && device.contains(abi)
                : !packaged.isEmpty() && packaged.stream().anyMatch(device::contains);
        }
    }

    static Choice choose(UpdateChannel channel, String version, String tag,
            String[] preferred, Collection<Asset> assets) {
        if (version == null || !version.matches("[0-9]{1,5}\\.[0-9]{1,5}\\.[0-9]{1,5}-beta[0-9]{1,5}")
                || !(channel.tagPrefix + version).equals(tag)) throw new SecurityException("Invalid release tag");
        String generic = channel.assetName(version);
        String abi = preferred.length == 0 ? null : preferred[0];
        if (abi != null && ABIS.contains(abi)) {
            String specific = generic.replace("-signed.apk", "-" + abi + "-signed.apk");
            Asset match = exact(specific, tag, assets);
            if (match != null) return new Choice(match, abi);
        }
        Asset match = exact(generic, tag, assets);
        return match == null ? null : new Choice(match, null);
    }

    private static Asset exact(String expected, String tag, Collection<Asset> assets) {
        Asset selected = null;
        for (Asset asset : assets) {
            if (!expected.equals(asset.name())) continue;
            if (selected != null || !(RELEASE + tag + "/" + expected).equals(asset.url())
                    || asset.digest() == null || !asset.digest().matches("sha256:[a-fA-F0-9]{64}")
                    || asset.bytes() < 1024 || asset.bytes() > MAX)
                throw new SecurityException("Invalid or duplicate APK asset");
            selected = asset;
        }
        return selected;
    }
}
