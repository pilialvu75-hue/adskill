package dev.aivexus.adskill;

import java.io.File;
import java.io.IOException;
import java.util.zip.ZipFile;

final class EngineUpdatePackage {
    static final String TAG_PREFIX = "adskill-android-engine-v";
    static final int MAX_BYTES = 192 * 1024 * 1024;
    private static final String ASSET_PREFIX = "AdsKill-Android-Beta-v";

    private EngineUpdatePackage() {}

    static boolean supported(String abi) {
        return "arm64-v8a".equals(abi) || "armeabi-v7a".equals(abi) || "x86_64".equals(abi);
    }

    static String preferredAbi(String[] supportedAbis) {
        if (supportedAbis == null) return null;
        for (String abi : supportedAbis) if (supported(abi)) return abi;
        return null;
    }

    static String assetName(String version, String abi) {
        if (!supported(abi) || !version.matches("[0-9]{1,3}\\.[0-9]{1,3}\\.[0-9]{1,3}-beta[0-9]{1,3}"))
            throw new IllegalArgumentException("Invalid engine asset identity");
        return ASSET_PREFIX + version + "-" + abi + "-signed.apk";
    }

    static boolean hasRendererFor(File apk, String abi) throws IOException {
        if (!supported(abi)) return false;
        String prefix = "lib/" + abi + "/";
        try (ZipFile zip = new ZipFile(apk)) {
            var engine = zip.getEntry(prefix + "libxul.so");
            var tor = zip.getEntry(prefix + "libtor.so");
            return engine != null && engine.getSize() > 0 && tor != null && tor.getSize() > 0;
        }
    }
}
