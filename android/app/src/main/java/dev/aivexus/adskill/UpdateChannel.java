package dev.aivexus.adskill;

/** A package identity is bound to exactly one update namespace. */
final class UpdateChannel {
    static final String STANDARD = "dev.aivexus.adskill";
    static final String BETA = "dev.aivexus.adskill.beta";
    final String tagPrefix;
    private final String assetPrefix;

    private UpdateChannel(String tagPrefix, String assetPrefix) {
        this.tagPrefix = tagPrefix;
        this.assetPrefix = assetPrefix;
    }

    static UpdateChannel forPackage(String identity) {
        return switch (identity) {
            case BETA -> new UpdateChannel("adskill-android-beta-v", "AdsKill-Android-Beta-v");
            case STANDARD -> new UpdateChannel("adskill-android-v", "AdsKill-Android-v");
            default -> throw new IllegalArgumentException("Unrecognized APK identity");
        };
    }

    static String authority(String identity) {
        forPackage(identity);
        return identity + ".updates";
    }

    String assetName(String version) {
        return assetPrefix + version + "-signed.apk";
    }
}
