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
test = """if [[ "$ADSKILL_UI_SCENARIO" = tab-overview ]]; then
  open_history_browser
  open_grid_url() {
    tap_label 'Cerca o digita un URL'
    adb -s emulator-5554 shell input text "$1"
    tap_label 'Apri indirizzo'
  }
  open_grid_url https://www.mozilla.org/grid-a
  wait_pixel GRID_A 1
  tap_label 'Prima pagina QA'
  tap_label 'Scegli scheda'
  tap_label '+ Nuova scheda'
  open_grid_url https://www.mozilla.org/grid-b
  wait_pixel GRID_B 1
  tap_label 'Seconda pagina QA'
  tap_label 'Scegli scheda'
  tap_label 'Scheda attiva'
  tap_label 'Apri scheda 1: Prima pagina QA'
  tap_label 'Scegli scheda'
  tap_label 'Chiudi scheda 2'
  tap_label '+ Nuova scheda'
  test "$(grep -Fxc GRID_A "$d/pixels.log")" = 1
  test "$(grep -Fxc GRID_B "$d/pixels.log")" = 1
  open_grid_url https://aivexus.pages.dev/protected-qa
  wait_pixel ACCESS_IDENTITY_QUERY_GET 1
  tap_label 'Scegli scheda'
  tap_label 'Anteprima nascosta'
  adb -s emulator-5554 shell uiautomator dump /sdcard/grid.xml >/dev/null
  adb -s emulator-5554 pull /sdcard/grid.xml "$d/grid.xml" >/dev/null
  ! grep -E 'cloudflareaccess\\.com|fixture=synthetic|AIVEXUS fixture login' "$d/grid.xml"
  test "$(grep -Fxc ACCESS_EXPLICIT_POST "$d/pixels.log" || true)" = 0
  echo 'Two Gecko tabs and titles, explicit switch/close/add, no automatic GET, protected Access placeholder.' | tee -a "$GITHUB_STEP_SUMMARY"
  exit 0
fi
"""
runner.write_text(script.replace(at, test + at, 1))
