package dev.aivexus.adskill;

import static org.junit.Assert.*;
import java.util.zip.ZipEntry;
import java.util.zip.ZipOutputStream;
import org.junit.Test;

public final class EngineUpdatePackageTest {
    @Test public void engineTagsDoNotMatchTheLegacyDiscoveryPrefix() {
        assertFalse(EngineUpdatePackage.TAG_PREFIX.startsWith(
            UpdateChannel.forPackage(UpdateChannel.BETA).tagPrefix));
        assertEquals("arm64-v8a", EngineUpdatePackage.preferredAbi(
            new String[] {"arm64-v8a", "armeabi-v7a"}));
        assertEquals("x86_64", EngineUpdatePackage.preferredAbi(
            new String[] {"x86_64", "arm64-v8a"}));
        assertNull(EngineUpdatePackage.preferredAbi(new String[] {"x86", "mips"}));
        assertEquals("AdsKill-Android-Beta-v0.1.25-beta1-arm64-v8a-signed.apk",
            EngineUpdatePackage.assetName("0.1.25-beta1", "arm64-v8a"));
        assertThrows(IllegalArgumentException.class,
            () -> EngineUpdatePackage.assetName("0.1.25-beta1/../test", "arm64-v8a"));
        assertThrows(IllegalArgumentException.class,
            () -> EngineUpdatePackage.assetName("0.1.25-beta1", "../x86_64"));
        assertTrue(EngineUpdatePackage.MAX_BYTES > 127686839);
    }

    @Test public void oneWholePackageMustContainBothLibrariesForChosenAbi() throws Exception {
        var file = java.io.File.createTempFile("update-abi-", ".apk");
        try {
            try (var zip = new ZipOutputStream(new java.io.FileOutputStream(file))) {
                for (String item : new String[] {"arm64-v8a/libtor.so", "arm64-v8a/libxul.so",
                        "x86_64/libtor.so", "armeabi-v7a/libxul.so"}) {
                    zip.putNextEntry(new ZipEntry("lib/" + item));
                    zip.write(1);
                    zip.closeEntry();
                }
            }
            assertTrue(EngineUpdatePackage.hasRendererFor(file, "arm64-v8a"));
            assertFalse(EngineUpdatePackage.hasRendererFor(file, "x86_64"));
            assertFalse(EngineUpdatePackage.hasRendererFor(file, "armeabi-v7a"));
            assertFalse(EngineUpdatePackage.hasRendererFor(file, "mips"));
        } finally {
            java.nio.file.Files.deleteIfExists(file.toPath());
        }
    }
}
