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
(dest / "harness.sh").write_text(harness.split(boundary)[0].replace(checkout, 'root="$COSMETIC_REPO"'))
proxy = Path("refresh_proxy.py").read_text()
anchor = "            conn.sendall(b\'HTTP/1.1 200 OK"
assert proxy.count(anchor) == 1
fixture = '''
            if path in ('/cosmetic-qa', '/cosmetic-nested-qa'):
                print('COSMETIC_PAGE', flush=True)
                body = b"""<!doctype html><meta name=viewport content="width=device-width, initial-scale=1">
                <title>Panel content QA</title><main style="height:1300px">
                <h1>Panel content QA</h1><video id="qa-media" controls width="180" height="90"></video>
                <p id="qa-consent" role="dialog">Cookie consent fixture</p></main>
                <div id="qa-ad" data-ad-slot="fixture" aria-label="Advertisement" style="position:fixed;bottom:15px;left:8px;
                    width:190px;height:60px;background:#fff2b0;">Marked fixture ad</div>
                <script>
                const ad=document.querySelector('#qa-ad');
                const earlier=document.createDocumentFragment();
                for(let i=0;i<26;i++){
                  const hidden=document.createElement('aside');
                  hidden.setAttribute('aria-label','Advertisement');
                  hidden.hidden=true;
                  earlier.append(hidden);
                }
                ad.before(earlier);
                const safe=()=>['#qa-media','#qa-consent','#qa-neighbor'].filter(s=>document.querySelector(s))
                    .every(s=>getComputedStyle(document.querySelector(s)).visibility==='visible');
                const say=path=>fetch('/'+path,{cache:'no-store'});
                let last=getComputedStyle(ad).visibility;
                const observer=new MutationObserver(()=>{
                  const next=getComputedStyle(ad).visibility;
                  if(next===last)return;
                  last=next;
                  say(!safe()?'cosmetic-regression':next==='hidden'?'cosmetic-hidden':'cosmetic-restored');
                });
                observer.observe(ad,{attributes:true,attributeFilter:['style']});
                addEventListener('load',()=>{
                  const r=ad.getBoundingClientRect();
                  const c=getComputedStyle(ad);
                  const slots=document.querySelectorAll('aside[aria-label],div[data-ad-slot][aria-label]');
                  const at=Array.from(slots).indexOf(ad);
                  const dims=[r.width,r.height,r.left,r.top,r.right,r.bottom,innerWidth,innerHeight].map(x=>Math.round(x)).join('-');
                  const state=(ad.parentElement===document.body?'body':'nested')+'-'+c.position+'-'+c.display+'-'+c.visibility;
                  say('cosmetic-state/'+at+'/'+state+'/'+dims);
                  say('cosmetic-ready');
                });
                </script>"""
                if path == '/cosmetic-nested-qa':
                    assert body.count(b'<div id="qa-ad"') == 1
                    assert body.count(b'Marked fixture ad</div>') == 1
                    body = body.replace(b'<div id="qa-ad"', b'<div id="qa-portal"><div id="qa-neighbor">Unrelated sibling</div><div id="qa-ad"')
                    body = body.replace(b'Marked fixture ad</div>', b'Marked fixture ad</div></div>')
            elif path.startswith('/cosmetic-state/'):
                print('COSMETIC_FIXTURE_STATE '+path, flush=True)
            elif path in ('/cosmetic-ready','/cosmetic-hidden','/cosmetic-restored','/cosmetic-regression'):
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
mkdir -p "$RUNNER_TEMP/cosmetic-diagnostics"
snapshot() {
    adb -s "$serial" exec-out screencap -p > "$RUNNER_TEMP/cosmetic-diagnostics/$1.png" || true
}
snapshot before-toolbar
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

# On this exact 720x1280 / 240dpi fixture Gecko paints the closed-shadow
# UI (diagnostic screenshot artifact 17371238813) but UIAutomator does not
# enumerate its controls. These are native touch events, never DOM clicks.
# The strict counter assertions are the success criteria, not coordinates.
first_control() { adb -s "$serial" shell input tap 75 250; sleep 1; }
cancel_control() { adb -s "$serial" shell input tap 168 250; sleep 1; }
tap 'Hide a panel'
sleep 1
snapshot after-toolbar
cancel_control
test "$(count COSMETIC_HIDDEN)" = 0
test "$(count COSMETIC_RESTORED)" = 0
tap 'Hide a panel'
sleep 1
first_control  # Selects the visible panel and draws its outline only.
snapshot after-panel-choice
test "$(count COSMETIC_HIDDEN)" = 0
first_control  # Trusted tap confirms hide on the first action in the dialog.
snapshot after-confirmation

wait_count COSMETIC_HIDDEN 1
test "$(count COSMETIC_REGRESSION)" = 0
first_control  # Trusted tap restores inline visibility without a reload.
wait_count COSMETIC_RESTORED 1
test "$(count COSMETIC_PAGE)" = 1  # Undo is in-place; no reload.
test "$(count COSMETIC_REGRESSION)" = 0
echo 'PASS: installed Gecko bottom toolbar, native taps for preview, Cancel, Hide and Restore, no reload; consent/video element untouched on a closed local fixture.'

# Same native action on a separate document with one neutral portal wrapper.
# The direct-body path above remains mandatory.
go cosmetic-nested-qa
wait_count COSMETIC_PAGE 2
wait_count COSMETIC_READY 2
for i in {1..15}; do
  if grep -Eq 'COSMETIC_FIXTURE_STATE .*/26/nested-fixed-block-visible/' "$d/pixels.log"; then break; fi
  sleep 1
done
grep -Eq 'COSMETIC_FIXTURE_STATE .*/26/nested-fixed-block-visible/' "$d/pixels.log"
tap 'Hide a panel'
sleep 1
first_control
snapshot nested-preview
test "$(count COSMETIC_HIDDEN)" = 1
first_control
wait_count COSMETIC_HIDDEN 2
test "$(count COSMETIC_REGRESSION)" = 0
snapshot nested-hidden
first_control
wait_count COSMETIC_RESTORED 2
test "$(count COSMETIC_PAGE)" = 2
test "$(count COSMETIC_REGRESSION)" = 0
echo 'PASS: nested explicitly marked ad under one neutral portal, native confirmation and restore; sibling, consent and media remain visible.' | tee -a "$GITHUB_STEP_SUMMARY"
