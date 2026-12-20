# Sourced by the closed-TLS Android emulator harness.
adb -s "$serial" shell wm size 540x1280 # 360dp at the harness' 240dpi
toolbar_xml() {
  adb -s "$serial" shell uiautomator dump /sdcard/toolbar.xml >/dev/null
  adb -s "$serial" exec-out cat /sdcard/toolbar.xml > "$d/toolbar.xml"
}
assert_toolbar() {
  toolbar_xml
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
PY_UI
}
assert_toolbar false
go pull-qa
wait_count REFRESH_PAGE 1
wait_marker REFRESH_READY
tap 'Site information'
toolbar_xml
grep -Fq 'https://www.mozilla.org' "$d/toolbar.xml"
grep -Fq 'Certificate status not shown' "$d/toolbar.xml"
! grep -Fq 'https://www.mozilla.org/pull-qa</' "$d/toolbar.xml"
tap 'Close'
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
echo 'PASS: 360dp native Home/site/address/overflow layout; one tab, no request on Home; existing Settings and Enter still work.' | tee -a "$GITHUB_STEP_SUMMARY"
