package dev.aivexus.adskill;

import android.app.Activity;
import android.content.Intent;
import android.content.SharedPreferences;
import android.content.pm.PackageManager;
import android.os.Bundle;
import android.os.Process;
import android.os.UserHandle;
import android.view.WindowManager;
import android.widget.Button;
import android.widget.ArrayAdapter;
import android.widget.Spinner;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;

import java.util.Arrays;
import java.util.Comparator;
import java.util.Locale;
import java.util.HashMap;
import java.util.Map;
import java.util.Set;

/** Opt-in debug UX only. No VPN, no requirement for internet, no launch of listed apps. */
public final class TorPerAppPreviewActivity extends Activity {
    private static final String LEGACY_KEY = "package_allowlist";
    private static final String KEY = "local_profiles";
    private final Map<String, Spinner> controls = new HashMap<>();
    private SharedPreferences preferences;
    private TextView status;

    @Override protected void onCreate(Bundle saved) {
        super.onCreate(saved);
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        preferences = getSharedPreferences("tor_per_app_preview", MODE_PRIVATE);
        showPicker();
    }

    private Map<String, String> currentProfileApps() {
        var apps = new HashMap<String, String>();
        PackageManager pm = getPackageManager();
        Intent launcher = new Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_LAUNCHER);
        for (var result : pm.queryIntentActivities(launcher, 0)) {
            if (result.activityInfo == null || !result.activityInfo.enabled) continue;
            String name = result.activityInfo.packageName;
            if (!TorPerAppSelection.eligible(name, getPackageName())) continue;
            try {
                var info = pm.getApplicationInfo(name, 0);
                if (!info.enabled || !UserHandle.getUserHandleForUid(info.uid).equals(Process.myUserHandle())) continue;
                var uidPackages = pm.getPackagesForUid(info.uid);
                if (uidPackages == null || uidPackages.length != 1 || !name.equals(uidPackages[0])) continue;
                apps.put(name, info.loadLabel(pm).toString());
            } catch (PackageManager.NameNotFoundException | SecurityException ignored) {
                // Unavailable or invisible in the current profile. Never widen visibility.
            }
        }
        return apps;
    }

    private void showPicker() {
        setTitle("Tor per app");
        var outer = new ScrollView(this);
        var list = new LinearLayout(this);
        list.setOrientation(LinearLayout.VERTICAL);
        int inset = Math.round(18 * getResources().getDisplayMetrics().density);
        list.setPadding(inset, inset, inset, inset);
        outer.addView(list);
        setContentView(outer);

        var header = new TextView(this);
        header.setText("Tor per app · Anteprima");
        header.setTextSize(25);
        list.addView(header);
        var explanation = new TextView(this);
        explanation.setText("Solo preferenze locali. Tor e VPN non sono attivi: "
            + "non cambiano connessioni, DNS o paese di uscita. "
            + "Il lettore Tor integrato è separato.");
        list.addView(explanation);
        status = new TextView(this);
        list.addView(status);
        var apps = currentProfileApps();
        Map<String, TorPerAppProfiles.Profile> loaded;
        try {
            if (preferences.contains(KEY)) {
                loaded = TorPerAppProfiles.decodePreview(preferences.getStringSet(KEY, Set.of()),
                    apps.keySet(), getPackageName());
            } else {
                var old = preferences.getStringSet(LEGACY_KEY, Set.of());
                if (old.isEmpty()) loaded = Map.of();
                else {
                    if (!TorPerAppSelection.valid(old, apps.keySet(), getPackageName()))
                        throw new IllegalArgumentException("Invalid legacy apps");
                    var migrated = new HashMap<String, TorPerAppProfiles.Profile>();
                    for (String name : old)
                        migrated.put(name, new TorPerAppProfiles.Profile(TorPerAppProfiles.Mode.TOR_AUTO, null));
                    loaded = Map.copyOf(migrated);
                }
            }
        } catch (ClassCastException | IllegalArgumentException invalid) {
            loaded = Map.of();
            status.setText("Una preferenza non è più disponibile. Rivedi le assegnazioni prima di salvarle.");
        }
        var saved = loaded;
        if (apps.isEmpty()) status.setText("Nessuna app selezionabile in questo profilo.");
        Locale displayLocale = Locale.getDefault();
        String[] countries = Arrays.stream(Locale.getISOCountries())
            .sorted(Comparator.comparing((String code) -> new Locale.Builder().setRegion(code).build()
                .getDisplayCountry(displayLocale)).thenComparing(Comparator.naturalOrder()))
            .toArray(String[]::new);
        String[] labels = new String[countries.length + 2];
        labels[0] = "Non assegnata";
        labels[1] = "Paese automatico";
        for (int j = 0; j < countries.length; j++)
            labels[j + 2] = new Locale.Builder().setRegion(countries[j]).build()
                .getDisplayCountry(displayLocale) + " (" + countries[j] + ")";
        var options = new ArrayAdapter<>(this, android.R.layout.simple_spinner_item, labels);
        options.setDropDownViewResource(android.R.layout.simple_spinner_dropdown_item);
        apps.entrySet().stream().sorted(Comparator.comparing(Map.Entry<String,String>::getValue)
                .thenComparing(Map.Entry::getKey)).forEach(app -> {
            var label = new TextView(this);
            label.setText(app.getValue());
            label.setPadding(0, inset / 2, 0, 0);
            list.addView(label);
            var spinner = new Spinner(this);
            spinner.setContentDescription("Preferenza Paese: " + app.getValue());
            spinner.setAdapter(options);
            var profile = saved.get(app.getKey());
            int choice = 0;
            if (profile != null) {
                if (profile.mode() == TorPerAppProfiles.Mode.TOR_AUTO) choice = 1;
                else {
                    int countryIndex = Arrays.asList(countries).indexOf(profile.country());
                    if (countryIndex >= 0) choice = countryIndex + 2;
                }
            }
            spinner.setSelection(choice, false);
            controls.put(app.getKey(), spinner);
            list.addView(spinner);
        });

        var save = new Button(this);
        save.setText("Salva preferenze locali");
        save.setOnClickListener(v -> {
            var selected = new HashMap<String, TorPerAppProfiles.Profile>();
            controls.forEach((name, control) -> {
                int choice = control.getSelectedItemPosition();
                if (choice == 1) selected.put(name,
                    new TorPerAppProfiles.Profile(TorPerAppProfiles.Mode.TOR_AUTO, null));
                else if (choice >= 2 && choice < labels.length) selected.put(name,
                    new TorPerAppProfiles.Profile(TorPerAppProfiles.Mode.TOR_COUNTRY, countries[choice - 2]));
            });
            try {
                var entries = TorPerAppProfiles.encodePreview(selected, currentProfileApps().keySet(), getPackageName());
                status.setText(preferences.edit().putStringSet(KEY, entries).remove(LEGACY_KEY).commit()
                    ? "Preferenze locali salvate. VPN e Tor restano disattivati."
                    : "Non è stato possibile salvare le preferenze.");
            } catch (IllegalArgumentException invalid) {
                status.setText("Preferenze non salvate: scegli fino a 64 app disponibili.");
            }
        });
        list.addView(save);
        var clear = new Button(this);
        clear.setText("Azzera preferenze");
        clear.setOnClickListener(v -> {
            if (preferences.edit().remove(KEY).remove(LEGACY_KEY).commit()) {
                controls.values().forEach(control -> control.setSelection(0));
                status.setText("Preferenze rimosse. VPN e Tor restano disattivati.");
            } else status.setText("Non è stato possibile rimuovere le preferenze.");
        });
        list.addView(clear);
    }
}
