package dev.aivexus.adskill;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.ClipData;
import android.content.ClipboardManager;
import android.content.Intent;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.text.Editable;
import android.text.InputFilter;
import android.text.TextUtils;
import android.text.TextWatcher;
import android.view.View;
import android.view.ViewGroup;
import android.widget.ArrayAdapter;
import android.widget.Button;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.ListView;
import android.widget.TextView;
import java.util.ArrayList;
import java.util.List;
import java.util.function.Consumer;

public final class SavedLinksActivity extends Activity {
    static final String LINK = "dev.aivexus.adskill.SAVED_LINK";
    private final Handler main = new Handler(Looper.getMainLooper());
    private final ArrayList<Long> earlier = new ArrayList<>();
    private final Runnable searchPage = this::refresh;
    private SavedLinkDatabase store;
    private ListView list;
    private EditText search;
    private TextView status;
    private Button previous;
    private Button next;
    private long before;
    private long generation;
    private String feedback = "";

    @Override public void onCreate(Bundle state) {
        super.onCreate(state);
        store = SavedLinkDatabase.get(this);
        LinearLayout shell = new LinearLayout(this);
        shell.setOrientation(LinearLayout.VERTICAL);
        shell.setFitsSystemWindows(true);
        int padding = Math.round(12 * getResources().getDisplayMetrics().density);
        shell.setPadding(padding, padding, padding, padding);
        TextView title = new TextView(this);
        title.setText("Link salvati");
        title.setTextSize(24);
        title.setAccessibilityHeading(true);
        shell.addView(title);
        Button save = button("Salva link copiato", () -> saveCopied(this, message -> {
            feedback = message;
            before = 0;
            earlier.clear();
            refresh();
        }));
        shell.addView(save);
        search = new EditText(this);
        search.setSingleLine(true);
        search.setHint("Cerca per indirizzo o dominio");
        search.setContentDescription("Cerca nei link salvati");
        search.setFilters(new InputFilter[] { new InputFilter.LengthFilter(256) });
        if (state != null) search.setText(state.getString("search", ""));
        shell.addView(search);
        status = new TextView(this);
        status.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        shell.addView(status);
        list = new ListView(this);
        shell.addView(list, new LinearLayout.LayoutParams(-1, 0, 1));
        LinearLayout nav = new LinearLayout(this);
        previous = button("Precedenti", () -> {
            if (earlier.isEmpty()) return;
            before = earlier.remove(earlier.size() - 1);
            refresh();
        });
        next = button("Successivi", () -> {});
        nav.addView(previous, new LinearLayout.LayoutParams(0, -2, 1));
        nav.addView(next, new LinearLayout.LayoutParams(0, -2, 1));
        shell.addView(nav);
        shell.addView(button("Indietro", this::finish));
        shell.setFocusableInTouchMode(true);
        setContentView(shell);
        shell.requestFocus();
        search.addTextChangedListener(new TextWatcher() {
            @Override public void beforeTextChanged(CharSequence s, int start, int count, int after) {}
            @Override public void onTextChanged(CharSequence s, int start, int beforeText, int count) {
                generation++;
                before = 0;
                earlier.clear();
                feedback = "";
                setLoading();
                main.removeCallbacks(searchPage);
                main.postDelayed(searchPage, 200);
            }
            @Override public void afterTextChanged(Editable s) {}
        });
        refresh();
    }

    @Override protected void onSaveInstanceState(Bundle out) {
        out.putString("search", search.getText().toString());
        super.onSaveInstanceState(out);
    }

    @Override protected void onDestroy() {
        main.removeCallbacks(searchPage);
        super.onDestroy();
    }

    private Button button(String text, Runnable click) {
        Button result = new Button(this);
        result.setText(text);
        result.setOnClickListener(v -> click.run());
        return result;
    }

    private void setLoading() {
        list.setEnabled(false);
        previous.setEnabled(false);
        next.setEnabled(false);
        status.setText("Caricamento…");
    }

    private void refresh() {
        main.removeCallbacks(searchPage);
        long token = ++generation;
        long cursor = before;
        String query = search.getText().toString().trim();
        setLoading();
        SavedLinkDatabase.IO.execute(() -> {
            try {
                SavedLinkDatabase.Page result = store.page(query, cursor);
                runOnUiThread(() -> {
                    if (isFinishing() || isDestroyed() || token != generation) return;
                    if (result.links.isEmpty() && !earlier.isEmpty()) {
                        before = earlier.remove(earlier.size() - 1);
                        refresh();
                    } else {
                        show(result, query);
                    }
                });
            } catch (RuntimeException error) {
                runOnUiThread(() -> {
                    if (!isFinishing() && !isDestroyed() && token == generation) {
                        status.setText("Impossibile leggere i link salvati");
                        next.setText("Riprova");
                        next.setOnClickListener(v -> refresh());
                        next.setEnabled(true);
                    }
                });
            }
        });
    }

    private void show(SavedLinkDatabase.Page page, String query) {
        List<SavedLinkDatabase.Entry> links = page.links;
        String info = links.isEmpty()
                ? (query.isEmpty() ? "Nessun link salvato" : "Nessun risultato")
                : "Pagina " + (earlier.size() + 1);
        status.setText(feedback.isEmpty() ? info : feedback + " · " + info);
        feedback = "";
        list.setAdapter(new ArrayAdapter<SavedLinkDatabase.Entry>(this,
                android.R.layout.simple_list_item_1, links) {
            @Override public View getView(int position, View recycled, ViewGroup parent) {
                TextView text = (TextView) super.getView(position, recycled, parent);
                text.setMaxLines(2);
                text.setEllipsize(TextUtils.TruncateAt.END);
                return text;
            }
        });
        list.setOnItemClickListener((parent, row, index, id) -> actions(links.get(index)));
        list.setEnabled(true);
        previous.setEnabled(!earlier.isEmpty());
        next.setText("Successivi");
        next.setEnabled(page.hasNext);
        next.setOnClickListener(v -> {
            if (!page.hasNext || links.isEmpty()) return;
            earlier.add(before);
            before = links.get(links.size() - 1).id;
            refresh();
        });
    }

    private void actions(SavedLinkDatabase.Entry entry) {
        new AlertDialog.Builder(this).setTitle("Link salvato").setMessage(entry.url)
            .setPositiveButton("Apri nella navigazione protetta", (dialog, which) -> open(entry.url))
            .setNeutralButton("Elimina…", (dialog, which) -> confirmDelete(entry))
            .setNegativeButton("Annulla", null).show();
    }

    private void open(String url) {
        if (BrowserGuard.https(url) == null) return;
        if (getCallingActivity() != null) {
            setResult(RESULT_OK, new Intent().putExtra(LINK, url));
            finish();
        } else {
            startActivity(new Intent(this, ProtectedBrowserActivity.class).putExtra(LINK, url));
        }
    }

    private void confirmDelete(SavedLinkDatabase.Entry entry) {
        new AlertDialog.Builder(this).setTitle("Eliminare questo link?")
            .setMessage(entry.url).setNegativeButton("Annulla", null)
            .setPositiveButton("Elimina", (dialog, which) -> SavedLinkDatabase.IO.execute(() -> {
                String result;
                try {
                    result = store.delete(entry.id) ? "Link eliminato" : "Link già rimosso";
                } catch (RuntimeException error) {
                    result = "Eliminazione non riuscita";
                }
                String message = result;
                runOnUiThread(() -> {
                    if (isFinishing() || isDestroyed()) return;
                    feedback = message;
                    refresh();
                });
            })).show();
    }

    /** This callback is invoked only by an explicit foreground button tap. */
    static void saveCopied(Activity activity, Consumer<String> result) {
        ClipboardManager clipboard = activity.getSystemService(ClipboardManager.class);
        ClipData clip = clipboard == null ? null : clipboard.getPrimaryClip();
        if (clip == null || clip.getItemCount() == 0) {
            result.accept("Nessun link copiato negli appunti");
            return;
        }
        if (clip.getItemCount() != 1) {
            result.accept("Copia un solo link HTTPS");
            return;
        }
        ClipData.Item item = clip.getItemAt(0);
        CharSequence plainText = item.getText();
        // Inspect text/the URI string only; never resolve content or open a link while saving.
        String input = plainText != null ? plainText.toString()
            : item.getUri() == null ? null : item.getUri().toString();
        SavedLinkDatabase.IO.execute(() -> {
            String outcome;
            try {
                switch (SavedLinkDatabase.get(activity).save(input)) {
                    case SAVED: outcome = "Link copiato salvato"; break;
                    case DUPLICATE: outcome = "Link già salvato"; break;
                    default: outcome = "Copia un indirizzo HTTPS valido, senza altro testo";
                }
            } catch (RuntimeException error) {
                outcome = "Salvataggio non riuscito";
            }
            String message = outcome;
            activity.runOnUiThread(() -> {
                if (!activity.isFinishing() && !activity.isDestroyed()) result.accept(message);
            });
        });
    }
}
