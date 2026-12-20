"""Only a disposable Android host gets the fixture browser action and bundled lab."""
from pathlib import Path
import shutil
import sys
base = Path(sys.argv[1])
gradle = base / "android/app/build.gradle"
assert "applicationId('dev.aivexus.adskill.widgetqa')" in gradle.read_text()
activity = base / "android/app/src/everydayCandidate/java/dev/aivexus/geckoprobe/EverydayBrowser.java"
source = activity.read_text()
needle = "        connectFilter(runtime);"
assert source.count(needle) == 1
source = source.replace(needle, """        if (!getPackageName().equals("dev.aivexus.adskill.widgetqa"))
            throw new IllegalStateException("Lab cannot run in product");
        var qaButton = new android.widget.Button(this);
        qaButton.setText("QA Browser Action");
        qaButton.setEnabled(false);
        root.addView(qaButton, 0);
        runtime.getWebExtensionController().ensureBuiltIn("resource://android/assets/qa-widget/",
                "adskill-widget-lab@aivexus.test").accept(addon -> {
            android.util.Log.i("WidgetQA", "bundle installed");
            addon.setActionDelegate(new WebExtension.ActionDelegate() {
                @Override public void onBrowserAction(WebExtension sourceAddon, GeckoSession reported,
                                                       WebExtension.Action action) {
                    if (sourceAddon != addon || (reported != null && reported != session)) return;
                    android.util.Log.i("WidgetQA", "browser action ready");
                    qaButton.setEnabled(true);
                    qaButton.setOnClickListener(v -> {
                        if (!visible || session == null || engine.getSession() != session
                                || !"https://publisher.example.test/page".equals(current)) return;
                        runtime.getWebExtensionController().setTabActive(session, true);
                        android.util.Log.i("WidgetQA", "native click dispatched");
                        action.click();
                    });
                }
            });
        });
        connectFilter(runtime);""")
activity.write_text(source)
out = base / "android/app/src/directArm64Assets/qa-widget"
shutil.copytree(Path(__file__).with_name("extension"), out)
