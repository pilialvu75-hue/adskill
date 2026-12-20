#!/usr/bin/env bash
# Runs only on the already-disposable emulator prepared by the PR workflow.
set -euo pipefail
d="$RUNNER_TEMP/gecko-probe"
export COSMETIC_REPO="$(git rev-parse --show-toplevel)"
work="$d/cosmetic"
mkdir -p "$work"
python3 - "$work" <<'PY'
from pathlib import Path
import sys
dest = Path(sys.argv[1])
harness = Path("refresh_qa.sh").read_text()
boundary = "# Home and the installed fixtures must never issue an unsolicited request."
assert harness.count(boundary) == 1
checkout = 'root="$(git rev-parse --show-toplevel)"'
assert harness.count(checkout) == 1
phone = 'shell wm size 720x1280'
assert harness.count(phone) == 1
(dest / "harness.sh").write_text(harness.split(boundary)[0]
    .replace(checkout, 'root="$COSMETIC_REPO"').replace(phone, 'shell wm size 540x1280'))
proxy = Path("refresh_proxy.py").read_text()
anchor = "            conn.sendall("
assert proxy.count(anchor) == 1
fixture = '''
            if path == '/cosmetic-qa':
                print('COSMETIC_PAGE', flush=True)
                body = b"""<!doctype html><meta name=viewport content="width=device-width, initial-scale=1">
                <title>Panel content QA</title><main style="height:1300px">
                <h1>Panel content QA</h1><video id="qa-media" controls width="180" height="90"></video>
                <p id="qa-consent" role="dialog">Cookie consent fixture</p></main>
                <aside id="qa-ad" aria-label="Advertisement" style="position:fixed;bottom:15px;left:8px;
                    width:190px;height:60px;background:#fff2b0;">Marked fixture ad</aside>
                <script>
                const ad=document.querySelector('#qa-ad');
                const safe=()=>['#qa-media','#qa-consent'].every(s=>getComputedStyle(document.querySelector(s)).visibility==='visible');
                const say=path=>fetch('/'+path,{cache:'no-store'});
                let last=getComputedStyle(ad).visibility;
                const observer=new MutationObserver(()=>{
                  const next=getComputedStyle(ad).visibility;
                  if(next===last)return;
                  last=next;
                  say(!safe()?'cosmetic-regression':next==='hidden'?'cosmetic-hidden':'cosmetic-restored');
                });
                observer.observe(ad,{attributes:true,attributeFilter:['style']});
                addEventListener('load',()=>say('cosmetic-ready'));
                </script>"""
            elif path in ('/cosmetic-ready','/cosmetic-hidden','/cosmetic-restored','/cosmetic-regression'):
                print(path[1:].upper().replace('-','_'), flush=True)
'''
(dest / "refresh_proxy.py").write_text(proxy.replace(anchor, fixture + anchor))
PY
cd "$work"
# Stable shared launcher, app sandbox, ephemeral trust and closed proxy.
source ./harness.sh
# Sourced by the closed-TLS Android emulator harness.
# The harness sets 360dp before the Activity starts (240dpi).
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
hide=unique("Hide a panel")
assert rect(hide)[1]>d[3] and rect(hide)[2]-rect(hide)[0]>=72, rect(hide)
assert hide.attrib["enabled"]==sys.argv[2]
assert home.attrib["enabled"]==sys.argv[2]
assert info.attrib["enabled"]==sys.argv[2]
PY_UI
}

# Wait for the first stable browser window; never skip the geometry/disabled assertions.
for retry in {1..9}; do
  toolbar_xml
  if grep -Fq 'content-desc="Home"' "$d/toolbar.xml"; then break; fi
  sleep 1
done
if ! grep -Fq 'content-desc="Home"' "$d/toolbar.xml"; then
  python3 - "$d/toolbar.xml" <<'PY_START'
import sys, xml.etree.ElementTree as ET
for n in ET.parse(sys.argv[1]).iter("node"):
    if n.get("content-desc") or n.get("text"):
        print(n.get("package"), n.get("text"), n.get("content-desc"), n.get("bounds"))
PY_START
fi
assert_toolbar false
go cosmetic-qa
wait_count COSMETIC_PAGE 1
wait_marker COSMETIC_READY
tap 'Site information'
toolbar_xml
grep -Fq 'https://www.mozilla.org' "$d/toolbar.xml"
grep -Fq 'Certificate status not shown' "$d/toolbar.xml"
tap 'Close'
tap 'Browser menu'
toolbar_xml
if grep -Fq 'text="Hide a panel"' "$d/toolbar.xml"; then exit 1; fi
tap 'Settings'
wait_activity MainActivity
adb -s "$serial" shell input keyevent KEYCODE_BACK
wait_activity EverydayBrowser
tap 'Hide a panel'
tap 'Panel 1'
tap 'Cancel'
test "$(count COSMETIC_HIDDEN)" = 0
test "$(count COSMETIC_REGRESSION)" = 0
tap 'Hide a panel'
tap 'Panel 1'
test "$(count COSMETIC_HIDDEN)" = 0  # Opening and previewing never mutates the target.
tap 'Hide this panel'
wait_count COSMETIC_HIDDEN 1
test "$(count COSMETIC_REGRESSION)" = 0
tap 'Restore'
wait_count COSMETIC_RESTORED 1
test "$(count COSMETIC_PAGE)" = 1  # Undo is in-place; no reload.
test "$(count COSMETIC_REGRESSION)" = 0
assert_toolbar true
tap 'Home'
assert_toolbar false
test "$(count COSMETIC_PAGE)" = 1
go cosmetic-qa
wait_count COSMETIC_PAGE 2
echo 'PASS: one 360dp tab, native Home/site/menu/bottom action, explicit preview/cancel/hide and Restore; consent/video element untouched on a closed local fixture.' | tee -a "$GITHUB_STEP_SUMMARY"
