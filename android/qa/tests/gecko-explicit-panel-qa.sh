#!/usr/bin/env bash
# Runs only on the already-disposable emulator prepared by the PR workflow.
set -euo pipefail
d="$RUNNER_TEMP/gecko-probe"
export COSMETIC_REPO="$(git rev-parse --show-toplevel)"
work="$d/cosmetic"
mkdir -p "$work"
python3 - "$work" <<'PY'
from pathlib import Path
import os
import sys
dest = Path(sys.argv[1])
harness = Path("refresh_qa.sh").read_text()
boundary = "# Home and the installed fixtures must never issue an unsolicited request."
assert harness.count(boundary) == 1
checkout = 'root="$(git rev-parse --show-toplevel)"'
assert harness.count(checkout) == 1
(dest / "harness.sh").write_text(harness.split(boundary)[0].replace(checkout, 'root="$COSMETIC_REPO"'))
proxy = Path("refresh_proxy.py").read_text()
# Transient diagnostics only in this CI build; no product diagnostic code or URLs are added.
repo = Path(os.environ["COSMETIC_REPO"])
assert (repo / "android/app/build.gradle").is_file()
p = repo / "android/app/src/everydayCandidate/java/dev/aivexus/geckoprobe/EverydayBrowser.java"
source = p.read_text()
needle = '        if (canHidePanel() && engine.hasWindowFocus()) cosmetic.click(session);'
assert source.count(needle) == 1
p.write_text(source.replace(needle, '''        android.util.Log.i("AdSkillPickerQA", "native clicked eligible=" + canHidePanel()
                + " focus=" + engine.hasWindowFocus());
''' + needle))
p = repo / "android/app/src/everydayCandidate/java/dev/aivexus/geckoprobe/EverydayCosmeticAction.java"
source = p.read_text()
needle = '        action.click();'
assert source.count(needle) == 1
p.write_text(source.replace(needle, '        android.util.Log.i("AdSkillPickerQA", "native dispatch");\n' + needle))
p = repo / "android/app/src/directArm64Assets/explicit-cosmetic/action.js"
source = p.read_text()
needle = '  if (!tab.active'
assert source.count(needle) == 1
source = source.replace(needle, '''  console.error("ADSKILL_PICKER_QA action received; active=" + tab.active
      + " private=" + !!tab.incognito + " id=" + Number.isInteger(tab.id) + " URL=" + !!tab.url);
''' + needle).replace('    // No retry,', '    console.error("ADSKILL_PICKER_QA injection rejected");\n    // No retry,')
p.write_text(source)
p = repo / "android/app/src/directArm64Assets/explicit-cosmetic/picker.js"
source = p.read_text()
needle = '  const page = location.href;'
assert source.count(needle) == 1
source = source.replace(needle, '''  const qa = (status) => {
    if (location.hostname === 'www.mozilla.org' && location.pathname === '/cosmetic-qa') 
      document.documentElement.setAttribute('data-adskill-picker-qa',status);
  };
  qa('loaded');
''' + needle)
source = source.replace('  document.body.append(host);', '''  document.body.append(host);
  qa('rendered-' + candidates.length);
  const css = getComputedStyle(host);
  const g = box.getBoundingClientRect();
  const hit = document.elementFromPoint(g.x + g.width / 2, g.y + g.height / 2);
  document.documentElement.setAttribute('data-adskill-picker-geometry',
    [css.display,css.position,css.visibility,[g.x,g.y,g.width,g.height].map(Math.round).join('_'),hit === host ? 'host' : 'other'].join('-'));
''')
p.write_text(source)
anchor = "            conn.sendall(b\'HTTP/1.1 200 OK"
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
                const phases = new MutationObserver(() => {
                    const status = document.documentElement.getAttribute('data-adskill-picker-qa');
                    if (/^(loaded|rendered-[0-4])$/.test(status)) say('cosmetic-'+status);
                });
                phases.observe(document.documentElement,{attributes:true,attributeFilter:['data-adskill-picker-qa']});
                const geometry = new MutationObserver(() => {
                    const status = document.documentElement.getAttribute('data-adskill-picker-geometry');
                    if (/^[A-Za-z0-9_-]{1,120}$/.test(status)) say('cosmetic-geometry-'+status);
                });
                geometry.observe(document.documentElement,{attributes:true,attributeFilter:['data-adskill-picker-geometry']});
                addEventListener('load',()=>say('cosmetic-ready'));
                </script>"""
            elif path.startswith('/cosmetic-geometry-'):
                print('COSMETIC_GEOMETRY ' + path.removeprefix('/cosmetic-geometry-'), flush=True)
            elif path in ('/cosmetic-ready','/cosmetic-hidden','/cosmetic-restored','/cosmetic-regression','/cosmetic-loaded','/cosmetic-rendered-0','/cosmetic-rendered-1'):
                print(path[1:].upper().replace('-','_'), flush=True)
'''
(dest / "refresh_proxy.py").write_text(proxy.replace(anchor, fixture + anchor))
PY
cd "$work"
# Stable shared launcher, app sandbox, ephemeral trust and closed proxy.
source ./harness.sh
go cosmetic-qa
wait_count COSMETIC_PAGE 1
wait_marker COSMETIC_READY
# A disabled native control is a separate failure from the extension or target scan.
for i in {1..12}; do
    adb -s "$serial" shell uiautomator dump /sdcard/cosmetic-action.xml >/dev/null
    adb -s "$serial" exec-out cat /sdcard/cosmetic-action.xml > "$d/cosmetic-action.xml"
    if python3 - "$d/cosmetic-action.xml" <<'PY_UI'
import sys
import xml.etree.ElementTree as ET
nodes = [n for n in ET.parse(sys.argv[1]).iter("node") if n.get("content-desc") == "Hide a panel"]
sys.exit(0 if len(nodes) == 1 and nodes[0].get("enabled") == "true" else 1)
PY_UI
    then ready=1; break; fi
    sleep 1
done
test "${ready:-0}" = 1 || { echo "Native cosmetic action not enabled"; cat "$d/cosmetic-action.xml"; exit 1; }
tap 'Hide a panel'
if ! tap 'Panel 1'; then
    adb -s "$serial" exec-out screencap -p > "$d/synthetic-picker-only.png"
    echo 'Fixture and static diagnostic stages:'
    grep -E '^COSMETIC_' "$d/pixels.log" || true
    adb -s "$serial" logcat -d | grep -E 'AdSkillPickerQA|ADSKILL_PICKER_QA' | tail -n 40 || true
    exit 1
fi
test "$(count COSMETIC_HIDDEN)" = 0  # Opening and previewing never mutates the target.
tap 'Hide this panel'
wait_count COSMETIC_HIDDEN 1
test "$(count COSMETIC_REGRESSION)" = 0
tap 'Restore'
wait_count COSMETIC_RESTORED 1
test "$(count COSMETIC_PAGE)" = 1  # Undo is in-place; no reload.
test "$(count COSMETIC_REGRESSION)" = 0
echo 'PASS: installed Gecko product menu, explicit marked-panel preview, hide and Undo, no reload; consent/video element untouched on a closed local fixture.'
