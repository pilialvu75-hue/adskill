# Sourced by the closed-TLS Android emulator harness.
# The 360dp display is configured before the app starts. Do not trigger a
# second launcher configuration change while the browser is running.
adb -s "$serial" shell wm size | grep -Fxq 'Override size: 540x1280'
adb -s "$serial" shell wm density | grep -Fxq 'Override density: 240'
toolbar_xml() {
  adb -s "$serial" shell uiautomator dump /sdcard/toolbar.xml >/dev/null
  adb -s "$serial" exec-out cat /sdcard/toolbar.xml > "$d/toolbar.xml"
}
assert_toolbar() {
  if [[ "${2:-}" != ready ]]; then toolbar_xml; fi
  python3 - "$d/toolbar.xml" "$1" <<'PY_UI'
import re, sys, xml.etree.ElementTree as ET
nodes=list(ET.parse(sys.argv[1]).iter("node"))
def unique(desc):
    found=[n for n in nodes if n.get("content-desc")==desc]
    assert len(found)==1, (desc, len(found))
    return found[0]
def rect(n): return tuple(map(int,re.findall(r"\d+",n.attrib["bounds"])))
home, info, url, menu, tabs = [unique(label) for label in
    ("Home","Site information","Search or enter an address","Browser menu","Choose tab")]
rects=list(map(rect,(home,info,url,menu,tabs)))
(a,b,c,d,e)=rects
assert a[2]<=b[0] and b[2]<=c[0] and c[2]<=d[0] and d[3]<e[1], rects
for left,top,right,bottom in (a,b,d):
    assert right-left>=72 and bottom-top>=72, rects
assert tabs.attrib["text"]=="1", tabs.attrib
assert home.attrib["enabled"]==sys.argv[2]
assert info.attrib["enabled"]==sys.argv[2]
stars=[n for n in nodes if n.get("content-desc") in ("Add to favorites", "Edit favorite")]
if sys.argv[2]=="true":
    assert len(stars)==1, "loaded ordinary page needs one address-bar star"
    r=rect(stars[0])
    assert c[2]<=r[0] and r[2]<=d[0] and r[2]-r[0]>=72 and r[3]-r[1]>=72, (rects,r)
    assert c[2]-c[0]>=144, "URL field too narrow at 360dp"
    assert not any(n.get("content-desc")=="Clear address" for n in nodes), "star and editing X should not compete"
else:
    assert not stars, "no star on Home"
PY_UI
}
# ActivityManager can report the browser resumed before its accessibility
# window is ready. Wait for the address
# control, but check Home and all geometry exactly once on the ready layout.
wait_compact_browser() {
  local elapsed
  for elapsed in {1..12}; do
    toolbar_xml || continue
    if grep -Fq 'content-desc="Search or enter an address"' "$d/toolbar.xml" &&
       grep -Eq 'bounds="\[0,[0-9]+\]\[540,[0-9]+\]"' "$d/toolbar.xml"; then
      return 0
    fi
    sleep .5
  done
  echo 'Browser accessibility window did not settle after changing the display size.'
  grep -oE 'package="[^"]+"' "$d/toolbar.xml" | sort -u || true
  return 1
}
wait_compact_browser
assert_toolbar false ready
go pull-qa
wait_count REFRESH_PAGE 1
wait_marker REFRESH_READY
tap 'Site information'
toolbar_xml
grep -Fq 'https://www.mozilla.org' "$d/toolbar.xml"
grep -Fq 'Certificate status not shown' "$d/toolbar.xml"
! grep -Fq 'https://www.mozilla.org/pull-qa</' "$d/toolbar.xml"
tap 'Close'
for i in {1..15}; do
  toolbar_xml
  if grep -Eq 'content-desc="(Add to favorites|Edit favorite)"' "$d/toolbar.xml"; then break; fi
  sleep .5
done
assert_toolbar true
tap 'Search or enter an address'
toolbar_xml
grep -Fq 'content-desc="Clear address"' "$d/toolbar.xml"
! grep -Eq 'content-desc="(Add to favorites|Edit favorite)"' "$d/toolbar.xml"
adb -s "$serial" shell input keyevent KEYCODE_BACK
for i in {1..15}; do
  toolbar_xml
  if grep -Eq 'content-desc="(Add to favorites|Edit favorite)"' "$d/toolbar.xml"; then break; fi
  sleep .5
done
assert_toolbar true
tap 'Home'
assert_toolbar false
test "$(count REFRESH_PAGE)" = 1
tap 'Browser menu'
tap 'Settings'
wait_activity MainActivity
adb -s "$serial" shell input keyevent KEYCODE_BACK
wait_activity EverydayBrowser
go pull-qa
wait_count REFRESH_PAGE 2
echo 'PASS: 360dp native Home/site/address/star/overflow layout, X only while editing an ordinary loaded page; one tab, no request on Home; existing Settings and Enter still work.' | tee -a "$GITHUB_STEP_SUMMARY"
