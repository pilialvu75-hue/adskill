package dev.aivexus.adskill;

public final class UpdateChannelTest {
    private static void check(boolean yes) {
        if (!yes) throw new AssertionError("Channel identity mismatch");
    }
    public static void main(String[] args) {
        var standard = UpdateChannel.forPackage(UpdateChannel.STANDARD);
        var beta = UpdateChannel.forPackage(UpdateChannel.BETA);
        check(standard.tagPrefix.equals("adskill-android-v"));
        check(beta.tagPrefix.equals("adskill-android-beta-v"));
        check(beta.assetName("0.1.14-beta1").equals("AdsKill-Android-Beta-v0.1.14-beta1-signed.apk"));
        check(!beta.assetName("0.1.14-beta1").equals(standard.assetName("0.1.14-beta1")));
        check(beta.assetName("0.1.26-beta23").equals("AdsKill-Android-Beta-v0.1.26-beta23-signed.apk"));
        check(standard.assetName("0.1.26-beta23").equals("AdsKill-Android-v0.1.26-beta23-signed.apk"));
        check(!beta.assetName("0.1.26-beta23").equals(beta.assetName("0.1.26-beta22")));
        check(UpdateChannel.authority(UpdateChannel.BETA).equals("dev.aivexus.adskill.beta.updates"));
        check(!UpdateChannel.authority(UpdateChannel.BETA).equals(UpdateChannel.authority(UpdateChannel.STANDARD)));
        try { UpdateChannel.forPackage("example.app"); throw new AssertionError("Foreign package accepted"); }
        catch (IllegalArgumentException expected) { }
        System.out.println("PASS: distinct APK identities, providers and update channels");
    }
}
