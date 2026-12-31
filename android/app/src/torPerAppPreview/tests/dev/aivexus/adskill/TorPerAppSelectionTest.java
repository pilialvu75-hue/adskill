package dev.aivexus.adskill;

import java.util.List;
import java.util.Set;
import org.junit.Test;
import static org.junit.Assert.*;

public final class TorPerAppSelectionTest {
    private final String self = "dev.aivexus.adskill.torperapplab";
    private final String pet = "test.aivexus.pet";
    private final Set<String> visible = Set.of(pet, self, "dev.aivexus.adskill.beta");

    @Test public void exactInstalledPackageOnly() {
        assertTrue(TorPerAppSelection.valid(List.of(pet), visible, self));
        assertFalse(TorPerAppSelection.valid(List.of(), visible, self));
        assertFalse(TorPerAppSelection.valid(List.of(pet, pet), visible, self));
        assertFalse(TorPerAppSelection.valid(List.of(pet), Set.of(), self));
        assertFalse(TorPerAppSelection.valid(List.of(pet, "test.aivexus.workprofile"), visible, self));
        assertFalse(TorPerAppSelection.valid(List.of(self), visible, self));
        assertFalse(TorPerAppSelection.valid(List.of("dev.aivexus.adskill.beta"), visible, self));
        assertFalse(TorPerAppSelection.valid(List.of(" " + pet), visible, self));
    }
}
