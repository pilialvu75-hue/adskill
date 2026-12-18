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
import android.widget.CheckBox;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;

import java.util.Comparator;
import java.util.HashMap;
import java.util.HashSet;
import java.util.Map;
import java.util.Set;

/** Opt-in debug UX only. No VPN, no requirement for internet, no launch of listed apps. */
public final class TorPerAppPreviewActivity extends Activity {
    private static final String KEY = "package_allowlist";
    private final Map<String, CheckBox> boxes = new HashMap<>();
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
        explanation.setText("Tor disattivato. Salvi solo una lista locale, senza cambiare connessioni o DNS.\n\n"
            + "Una futura attivazione userebbe Tor solo per queste app, al posto della VPN DNS di ADS Kill. "
            + "Il paese di uscita non si sceglie per app: l’uscita è assegnata automaticamente da Tor. "
            + "Il lettore Tor integrato è una funzione separata.");
        list.addView(explanation);
        status = new TextView(this);
        list.addView(status);
        var apps = currentProfileApps();
        Set<String> stored;
        try {
            stored = new HashSet<>(preferences.getStringSet(KEY, Set.of()));
        } catch (ClassCastException invalid) {
            stored = Set.of();
        }
        Set<String> saved = stored;
        boolean known = TorPerAppSelection.valid(saved, apps.keySet(), getPackageName());
        if (!saved.isEmpty() && !known) status.setText("Una scelta salvata non è più disponibile. Seleziona di nuovo le app.");
        if (apps.isEmpty()) status.setText("Nessuna app selezionabile in questo profilo.");
        apps.entrySet().stream().sorted(Comparator.comparing(Map.Entry<String,String>::getValue)
                .thenComparing(Map.Entry::getKey)).forEach(app -> {
            var checkbox = new CheckBox(this);
            checkbox.setText(app.getValue() + "\n" + app.getKey());
            checkbox.setChecked(known && saved.contains(app.getKey()));
            boxes.put(app.getKey(), checkbox);
            list.addView(checkbox);
        });

        var save = new Button(this);
        save.setText("Salva lista di prova");
        save.setOnClickListener(v -> {
            var selected = new HashSet<String>();
            boxes.forEach((name, checkbox) -> { if (checkbox.isChecked()) selected.add(name); });
            if (!TorPerAppSelection.valid(selected, currentProfileApps().keySet(), getPackageName())) {
                status.setText("Lista non salvata: scegli almeno un’app disponibile, fino a 64.");
                return;
            }
            status.setText(preferences.edit().putStringSet(KEY, selected).commit()
                ? "Lista locale salvata. Tor resta disattivato."
                : "Non è stato possibile salvare la lista.");
        });
        list.addView(save);
        var clear = new Button(this);
        clear.setText("Azzera lista");
        clear.setOnClickListener(v -> {
            if (preferences.edit().remove(KEY).commit()) {
                boxes.values().forEach(box -> box.setChecked(false));
                status.setText("Lista rimossa. Tor resta disattivato.");
            } else status.setText("Non è stato possibile rimuovere la lista.");
        });
        list.addView(clear);
    }
}
