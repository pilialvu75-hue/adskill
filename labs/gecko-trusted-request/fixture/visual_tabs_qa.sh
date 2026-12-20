# Reuse the same installed beta6 APK but start the visual scenario from a clean Activity.
# The shared Find-in-page test ends with the browser menu open, not the chooser.
adb -s "$serial" shell am force-stop "$app"
adb -s "$serial" shell am start -W -a android.intent.action.MAIN -c android.intent.category.LAUNCHER -n "$app/dev.aivexus.adskill.MainActivity"
wait_activity EverydayBrowser
before_grid="$(count REFRESH_PAGE)"
go pull-qa
wait_count REFRESH_PAGE "$((before_grid + 1))"
tap 'Choose tab'
tap 'Aggiungi una scheda'
go pull-qa
wait_count REFRESH_PAGE "$((before_grid + 2))"
tap 'Choose tab'
adb -s "$serial" shell uiautomator dump /sdcard/burst.xml >/dev/null
adb -s "$serial" exec-out cat /sdcard/burst.xml > "$d/grid.xml"
python3 - "$d/grid.xml" <<'PY'
import re, sys, xml.etree.ElementTree as ET
nodes = list(ET.parse(sys.argv[1]).iter("node"))
bounds = lambda n: tuple(map(int, re.findall(r'\d+', n.get("bounds", ""))))
card = lambda k: next(n for n in nodes if n.get("content-desc", "").startswith(f"Apri scheda {k}:"))
a,b = bounds(card(2)), bounds(card(2))
assert a[2] <= b[0] and a[1] == b[1] and a[3] == b[3], (a,b)
assert sum(n.get("selected") == "true" for n in (card(1), card(2))) == 1
plus = next(n for n in nodes if n.get("content-desc") == "Aggiungi una scheda")
p=bounds(plus)
assert p[0] >= b[0] and p[1] > b[3], (p,b)
PY
adb -s "$serial" shell input keyevent KEYCODE_BACK
adb -s "$serial" shell uiautomator dump /sdcard/burst.xml >/dev/null
! adb -s "$serial" exec-out cat /sdcard/burst.xml | grep -q 'Scegli scheda'

echo 'PASS: Gecko geometry, selected state, add, system Back and existing closed-tab guards.'
# Enter Classic activity under the normal app identity; use real chooser controls
# in the blank offline session. The fixture does not inspect any saved user state.
adb -s "$serial" shell am force-stop "$app"
adb -s "$serial" shell am start -W -n "$app/dev.aivexus.adskill.ProtectedBrowserActivity"
wait_activity ProtectedBrowserActivity
classic_tabs() {
  local expected="$1" coords
  for i in {1..10}; do
    adb -s "$serial" shell uiautomator dump /sdcard/burst.xml >/dev/null || continue
    adb -s "$serial" exec-out cat /sdcard/burst.xml > "$d/classic-toolbar.xml"
    if coords="$(python3 "$d/tab_coords.py" "$d/classic-toolbar.xml" "$expected" 2>/dev/null)"; then
      read -r x y <<<"$coords"; adb -s "$serial" shell input tap "$x" "$y"; return
    fi
    sleep 1
  done
  python3 "$d/tab_coords.py" "$d/classic-toolbar.xml" "$expected"
}
classic_tabs 1
if ! tap 'Aggiungi una scheda'; then
  python3 - "$d/ui.xml" <<'PY'
import sys, xml.etree.ElementTree as ET
for n in ET.parse(sys.argv[1]).iter('node'):
    if n.get('text') or n.get('content-desc'):
        print(n.get('text'), n.get('content-desc'), n.get('bounds'))
PY
  exit 1
fi
classic_tabs 2
adb -s "$serial" shell uiautomator dump /sdcard/burst.xml >/dev/null
adb -s "$serial" exec-out cat /sdcard/burst.xml > "$d/classic-grid.xml"
python3 - "$d/classic-grid.xml" <<'PY'
import re, sys, xml.etree.ElementTree as ET
cards=[n for n in ET.parse(sys.argv[1]).iter("node") if n.get("content-desc","").startswith("Apri scheda ")]
assert len(cards) == 2, [n.attrib for n in cards]
a,b=[tuple(map(int,re.findall(r'\d+',n.get("bounds","")))) for n in cards]
assert a[2] <= b[0] and a[1] == b[1], (a,b)
assert [n.get("selected") for n in cards] == ["false","true"]
PY
tap 'Chiudi scheda 1'
echo 'PASS checkpoint: Classic closed the inactive first card.'
classic_tabs 1
tap 'Chiudi scheda 1'
classic_tabs 1
tap 'Torna al browser'
echo 'PASS: Gecko/Classic visual two-column tab entry, selected state, new tab, inactive and last close, and Back.'
