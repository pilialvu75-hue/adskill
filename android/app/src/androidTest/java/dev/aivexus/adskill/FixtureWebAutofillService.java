package dev.aivexus.adskill;

import android.app.assist.AssistStructure;
import android.content.Intent;
import android.os.CancellationSignal;
import android.service.autofill.AutofillService;
import android.service.autofill.Dataset;
import android.service.autofill.FillCallback;
import android.service.autofill.FillContext;
import android.service.autofill.FillRequest;
import android.service.autofill.FillResponse;
import android.service.autofill.SaveCallback;
import android.service.autofill.SaveInfo;
import android.service.autofill.SaveRequest;
import android.view.ViewStructure;
import android.view.autofill.AutofillId;
import android.view.autofill.AutofillValue;
import android.widget.RemoteViews;
import java.util.List;
import java.util.Set;

/** Synthetic AndroidTest provider. Accepts only the test app origin and fixture inputs. */
public final class FixtureWebAutofillService extends AutofillService {
    static final String APP = "dev.aivexus.adskill.bravelab";
    static final String EVENT = APP + ".fixture.AUTOFILL";
    static final String USER = "246802468024";
    static final String PASSWORD = "135791357913579";
    static final String ACCOUNT = "ADS Kill fixture account";
    private static final String FIXTURE_ORIGIN = "localhost";
    private static final String PREFS = "synthetic_provider";
    private static final String TAG = "AdsKillFixtureAutofill";

    private static final class Fields {
        AssistStructure.ViewNode user;
        AssistStructure.ViewNode password;
        boolean complete() { return user != null && password != null; }
    }

    @Override public void onConnected() {
        super.onConnected();
        android.util.Log.i(TAG, "fixture_service_connected");
    }

    @SuppressWarnings("deprecation") // Dataset/RemoteViews constructor is supported at minSdk 29.
    @Override public void onFillRequest(FillRequest request, CancellationSignal cancellation,
            FillCallback callback) {
        android.util.Log.i(TAG, "fill_request");
        Fields fields = findFields(request.getFillContexts());
        if (!fields.complete() || cancellation.isCanceled()) {
            android.util.Log.i(TAG, cancellation.isCanceled() ? "fill_request_cancelled"
                : "fill_request_no_fixture_form");
            callback.onSuccess(null);
            return;
        }
        AutofillId userId = fields.user.getAutofillId();
        AutofillId passwordId = fields.password.getAutofillId();
        FillResponse.Builder result = new FillResponse.Builder();
        if (getSharedPreferences(PREFS, MODE_PRIVATE).getBoolean("saved_fixture", false)) {
            var label = new RemoteViews(getPackageName(), android.R.layout.simple_list_item_1);
            label.setTextViewText(android.R.id.text1, ACCOUNT);
            result.addDataset(new Dataset.Builder(label)
                .setValue(userId, AutofillValue.forText(USER))
                .setValue(passwordId, AutofillValue.forText(PASSWORD))
                .setId("fixture-fixed-dataset").build());
            signal("fill_offered");
        } else {
            result.setSaveInfo(new SaveInfo.Builder(SaveInfo.SAVE_DATA_TYPE_USERNAME
                | SaveInfo.SAVE_DATA_TYPE_PASSWORD, new AutofillId[] {userId, passwordId}).build());
            signal("save_offered");
        }
        callback.onSuccess(result.build());
        android.util.Log.i(TAG, "fill_response_returned");
    }

    @Override public void onSaveRequest(SaveRequest request, SaveCallback callback) {
        android.util.Log.i(TAG, "save_request");
        Fields fields = findFields(request.getFillContexts());
        if (!fields.complete() || !equalsValue(fields.user, USER) || !equalsValue(fields.password, PASSWORD)) {
            android.util.Log.i(TAG, "save_request_not_synthetic");
            callback.onFailure("This provider accepts only the synthetic fixture.");
            return;
        }
        // Never store the input text, even in the fixture. The dataset always uses fixed test strings.
        getSharedPreferences(PREFS, MODE_PRIVATE).edit().putBoolean("saved_fixture", true).apply();
        signal("fixture_saved");
        callback.onSuccess();
    }

    private static boolean equalsValue(AssistStructure.ViewNode node, String expected) {
        AutofillValue value = node.getAutofillValue();
        return value != null && value.isText() && expected.contentEquals(value.getTextValue());
    }

    private void signal(String stage) {
        // Only fixed stage markers, no credential values, XHTML, addresses or form IDs.
        android.util.Log.i(TAG, stage);
        sendBroadcast(new Intent(EVENT).setPackage(APP).putExtra("stage", stage));
    }

    private static Fields findFields(List<FillContext> contexts) {
        for (int i = contexts.size() - 1; i >= 0; i--) {
            AssistStructure structure = contexts.get(i).getStructure();
            if (structure.getActivityComponent() == null
                    || !APP.equals(structure.getActivityComponent().getPackageName())
                    || !Set.of("dev.aivexus.geckoprobe.AuthProbe", "dev.aivexus.geckoprobe.EverydayBrowser")
                        .contains(structure.getActivityComponent().getClassName())) continue;
            Fields fields = new Fields();
            for (int w = 0; w < structure.getWindowNodeCount(); w++)
                walk(structure.getWindowNodeAt(w).getRootViewNode(), false, fields);
            if (fields.complete()) return fields;
        }
        return new Fields();
    }

    private static void walk(AssistStructure.ViewNode node, boolean fixture, Fields fields) {
        String domain = node.getWebDomain();
        if (domain != null) {
            String scheme = node.getWebScheme();
            fixture = (FIXTURE_ORIGIN.equals(domain) || Set.of("localhost:18443", "https://localhost:18443/", "https://localhost:18443").contains(domain))
                && (scheme == null || "https".equals(scheme));
        }
        ViewStructure.HtmlInfo html = node.getHtmlInfo();
        if (fixture && node.getAutofillId() != null) {
            String[] hints = node.getAutofillHints();
            if (hints != null) for (String hint : hints) {
                if ("username".equals(hint)) fields.user = node;
                if ("current-password".equals(hint) || "password".equals(hint)) fields.password = node;
            }
            if (html != null && "input".equals(html.getTag()) && html.getAttributes() != null) for (android.util.Pair<String, String> attribute : html.getAttributes()) {
                if ("name".equals(attribute.first)) {
                    if ("username".equals(attribute.second)) fields.user = node;
                    if ("password".equals(attribute.second)) fields.password = node;
                }
            }
        }
        for (int i = 0; i < node.getChildCount(); i++) walk(node.getChildAt(i), fixture, fields);
    }
}
