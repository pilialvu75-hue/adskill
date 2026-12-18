"""Overlay the exact chooser sources onto the pinned x86_64 Gecko QA runtime only."""
from pathlib import Path
import sys

repo, qa = map(Path, sys.argv[1:])
src = repo / "android/app/src/everydayCandidate/java/dev/aivexus/geckoprobe"
fixture = qa / "labs/gecko-trusted-request/fixture"
dst = fixture / "src/main/java/dev/aivexus/geckoprobe"
(dst / "EverydayTabOverview.java").write_bytes((src / "EverydayTabOverview.java").read_bytes())
release = (src / "EverydayBrowser.java").read_text()
browser = dst / "EverydayBrowser.java"
shell = browser.read_text()

def section(s, first, last):
    begin = s.index(first)
    return s[begin:s.index(last, begin)]

original = section(shell, "    private void showTabs()", "    private String cleanCopy()")
candidate = section(release, "    private void showTabs()", "    private String cleanCopy()")
shell = shell.replace(original, candidate, 1)
if "private static final int MAX_TABS" not in shell:
    limit = next(line for line in release.splitlines() if "private static final int MAX_TABS" in line)
    shell = shell.replace("    private int serial;", limit + "\n    private int serial;", 1)
    assert limit in shell
shell = shell.replace("    private Button back, forward, reload;", "    private Button back, forward, reload, tabsButton;")
shell = shell.replace('action(navigation, "Schede Gecko", this::showTabs);',
                      'tabsButton = action(navigation, "0", this::showTabs);')
counter = section(release, "        if (tabsButton != null)", "        if (tab.access.active())")
shell = shell.replace("        if (tab == null || titleView == null) return;",
                      "        if (tab == null || titleView == null) return;\n" + counter)
assert "tabsButton = action(" in shell and "tabsButton.setText(" in shell
home_src = repo / "android/app/src/directOverlay/main/java/dev/aivexus/adskill/EverydayHomeView.java"
droid = qa / "android/app/src/main/java/dev/aivexus/adskill"
(droid / "EverydayHomeView.java").write_bytes(home_src.read_bytes())
(droid / "UiPrefs.java").write_bytes((repo / "android/app/src/main/java/dev/aivexus/adskill/UiPrefs.java").read_bytes())
shell = shell.replace("    private Button", "    private dev.aivexus.adskill.EverydayHomeView home;\n    private Button", 1)
shell = shell.replace('        String address = "", title = "";', '        String address = "", title = "";\n        boolean localStart = true;', 1)
shell = shell.replace("        root.addView(engine, new LinearLayout.LayoutParams(-1, 0, 1));",
                      section(release, "        var canvas =", "        downloads =").rstrip())
shell = shell.replace("    private void showPageTools(", section(release, "    private void openSavedSites()", "    private void showPageTools()") + "    private void showPageTools(", 1)
state = section(release, "        boolean start = tab.localStart", "        if (tabsButton != null)")
shell = shell.replace("        if (tabsButton != null)", state + "        if (tabsButton != null)", 1)
shell = shell.replace("        if (tab != null && tab.access.begin(destination.url())) {",
                      "        if (tab != null) tab.localStart = false;\n        renderPosition();\n        if (tab != null && tab.access.begin(destination.url())) {", 1)
assert "boolean localStart = true;" in shell and "tab.localStart = false;" in shell
shell = shell.replace("        root.addView(links);", "")
browser.write_text(shell)
proxy = fixture / "public_tls_proxy.py"
text = proxy.read_text()
needle = '            if host == "www.mozilla.org" and path == "/qa-zoom":'
assert needle in text
proxy.write_text(text.replace(needle, '''            if host == "www.mozilla.org" and path in {"/grid-a", "/grid-b"}:
                title = "Prima pagina QA" if path == "/grid-a" else "Seconda pagina QA"
                print("GRID_A" if path == "/grid-a" else "GRID_B", flush=True)
                body = f'<title>{title}</title><h1>{title}</h1>'.encode()
                conn.sendall((f"HTTP/1.1 200 OK\\r\\nContent-Type: text/html\\r\\nContent-Length: {len(body)}\\r\\nCache-Control: no-store\\r\\nConnection: close\\r\\n\\r\\n").encode() + body)
                return
''' + needle, 1))
runner = fixture / "combined_ui.sh"
script = runner.read_text()
at = 'if [[ "$ADSKILL_UI_SCENARIO" = aivexus-access ]]; then'
assert at in script
test = """if [[ "$ADSKILL_UI_SCENARIO" = home-local ]]; then
  open_history_browser
  tap_label 'Hide DNS statistics'
  tap_label 'Show DNS statistics'
  adb -s emulator-5554 shell uiautomator dump /sdcard/home.xml >/dev/null
  adb -s emulator-5554 pull /sdcard/home.xml "$d/home.xml" >/dev/null
  tap_label 'Hide DNS statistics'
  tap_label 'Show DNS statistics'
  tap_label 'Saved links'
  adb -s emulator-5554 shell dumpsys activity activities | grep -E 'mResumedActivity.*SavedLinksActivity|topResumedActivity.*SavedLinksActivity'
  adb -s emulator-5554 shell input keyevent KEYCODE_BACK
  tap_label 'Search or enter an address'
  test ! -s "$d/pixels.log"
  adb -s emulator-5554 shell input text 'https://www.mozilla.org/grid-a'
  tap_label 'Apri indirizzo'
  wait_pixel GRID_A 1
  tap_label 'Prima pagina QA'
  tap_label 'Cerca o digita un URL'
  adb -s emulator-5554 shell input keyevent KEYCODE_MOVE_END
  adb -s emulator-5554 shell input keycombination 113 29
  adb -s emulator-5554 shell input text 'https://www.mozilla.org/grid-b'
  tap_label 'Apri indirizzo'
  wait_pixel GRID_B 1
  tap_label 'Seconda pagina QA'
  tap_label 'Indietro'
  tap_label 'Prima pagina QA'
  echo 'PASS local home opens with no proxy request, search focus, DNS show/hide, saved-links route, explicit HTTPS and browser Back.' | tee -a "$GITHUB_STEP_SUMMARY"
  exit 0
fi
"""
runner.write_text(script.replace(at, test + at, 1))
