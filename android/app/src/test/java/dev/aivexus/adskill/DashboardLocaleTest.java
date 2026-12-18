package dev.aivexus.adskill;

import static org.junit.Assert.assertEquals;
import org.junit.Test;
import org.junit.runner.RunWith;
import org.robolectric.RobolectricTestRunner;
import org.robolectric.RuntimeEnvironment;
import org.robolectric.annotation.Config;

@RunWith(RobolectricTestRunner.class)
@Config(sdk = 34)
public final class DashboardLocaleTest {
    @Test public void dashboardLabelsHaveAllFourSupportedLocales() {
        var app = RuntimeEnvironment.getApplication();
        String[][] rows = {
            {"it", "Richieste DNS bloccate", "Apri browser", "Browser classico (WebView)", "Link salvati"},
            {"fr", "Requêtes DNS bloquées", "Ouvrir le navigateur", "Navigateur classique (WebView)", "Liens enregistrés"},
            {"en", "Blocked DNS requests", "Open browser", "Classic browser (WebView)", "Saved links"},
            {"es", "Solicitudes DNS bloqueadas", "Abrir navegador", "Navegador clásico (WebView)", "Enlaces guardados"},
        };
        String[] keys = {"dns_blocked", "dashboard_open_browser", "dashboard_classic_browser", "dashboard_saved_links"};
        var prefs = UiPrefs.preferences(app);
        try {
            for (var row : rows) {
                prefs.edit().putString(UiPrefs.LANG, row[0]).commit();
                for (int i = 0; i < keys.length; i++) assertEquals(row[i+1], UiPrefs.text(app, keys[i]));
            }
        } finally {
            prefs.edit().remove(UiPrefs.LANG).commit();
        }
    }
}
