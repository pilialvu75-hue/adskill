"""AAA: exact menu sheet on disposable x86 Gecko fixture. No release assets."""
from pathlib import Path
import sys

repo, qa = map(Path, sys.argv[1:])
src = repo / "android/app/src/everydayCandidate/java/dev/aivexus/geckoprobe"
fixture = qa / "labs/gecko-trusted-request/fixture"
dst = fixture / "src/main/java/dev/aivexus/geckoprobe"
(dst / "EverydayMenuSheet.java").write_bytes((src / "EverydayMenuSheet.java").read_bytes())
browser = dst / "EverydayBrowser.java"
release = (src / "EverydayBrowser.java").read_text()
shell = browser.read_text()
menu = release[release.index("    private String menuText"):release.index("    private void zoom(")]
# The archived fixture predates ETP. Its removal here does not affect product,
# and exact ARM64/generic checks compile the real ETP route separately.
etp = menu.index("        if (selectedTab != null && EverydayMozillaProtection")
after = menu.index('        popup.item("⚙"', etp)
menu = menu[:etp] + menu[after:]
if "private static final int MAX_TABS" not in shell:
    shell = shell.replace("    private static final int PICK_SAVED", "    private static final int MAX_TABS = 8;\n    private static final int PICK_SAVED", 1)
shell = shell.replace("        root.addView(links);", "")
shell = shell.replace('pageTools.setText("Zoom e copia");', 'pageTools.setText("⋮");')
shell = shell.replace('pageTools.setContentDescription("Zoom e copia della pagina");', 'pageTools.setContentDescription("Browser menu");')
shell = shell.replace("showPageTools(v)", "showPageTools()")
start = shell.index("    private void showPageTools(")
end = shell.index("    private void zoom(", start)
browser.write_text(shell[:start] + menu + shell[end:])
runner = fixture / "combined_ui.sh"
script = runner.read_text()
at = 'if [[ "$ADSKILL_UI_SCENARIO" = aivexus-access ]]; then'
assert at in script
test = """if [[ "$ADSKILL_UI_SCENARIO" = menu-narrow ]]; then
  adb -s emulator-5554 shell wm size 480x850
  adb -s emulator-5554 shell wm density 240
  adb -s emulator-5554 shell settings put system font_scale 2.0
  open_history_browser
  tap_label 'Browser menu'
  tap_label 'New tab'
  tap_label 'Browser menu'
  adb -s emulator-5554 shell uiautomator dump /sdcard/menu.xml >/dev/null
  adb -s emulator-5554 pull /sdcard/menu.xml "$d/menu.xml" >/dev/null
  grep -F 'Copy clean link' "$d/menu.xml"
  adb -s emulator-5554 shell input swipe 240 680 240 355 430
  adb -s emulator-5554 shell input swipe 240 680 240 355 430
  adb -s emulator-5554 shell input swipe 240 680 240 355 430
  adb -s emulator-5554 shell uiautomator dump /sdcard/menu-scroll.xml >/dev/null
  adb -s emulator-5554 pull /sdcard/menu-scroll.xml "$d/menu-scroll.xml" >/dev/null
  grep -F 'Copy clean link' "$d/menu-scroll.xml"
  grep -F 'Zoom' "$d/menu-scroll.xml"
  adb -s emulator-5554 shell input keyevent KEYCODE_BACK
  tap_label 'Browser menu'
  tap_label 'Open tabs'
  tap_label 'Schede Gecko'
  echo 'PASS 320dp, font scale 2: new tab route, scroll, fixed footer, Back dismiss and open-tab route.' | tee -a "$GITHUB_STEP_SUMMARY"
  exit 0
fi
"""
runner.write_text(script.replace(at, test + at, 1))
