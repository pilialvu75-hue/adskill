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
# The exact startup failure in CI was "adb: unable to connect for root: closed",
# before this fixture installed/launched any app. Reuse the repository's tested
# disposable-emulator helper: it verifies the live PID, recognizes only that one
# closure, allows at most one reconnect retry, and requires a real UID 0 receipt.
# This is test-only and does not alter any browser action or trust gate.
root_bridge = '''if [[ "${QA_SCREENSHOT_ROOT_TRANSPORT:-0}" == 1 && "${QA_FAVORITE_ENGINE:-}" == classic ]]; then
  source fixture_root_transport_qa.sh
  qa_fixture_root "$serial" "$ep"
else
  adb -s "$serial" root
  adb -s "$serial" wait-for-device
  test "$(adb -s "$serial" shell id -u | tr -d '\\r')" = 0
fi'''
assert harness.count(root_bridge) == 1
harness = harness.replace(root_bridge, '''source fixture_root_transport_qa.sh
qa_fixture_root "$serial" "$ep"''')
(dest / "fixture_root_transport_qa.sh").write_bytes(Path("fixture_root_transport_qa.sh").read_bytes())
(dest / "harness.sh").write_text(harness.split(boundary)[0].replace(checkout, 'root="$COSMETIC_REPO"').replace(
    '[[ "$host" == www.mozilla.org ||', '[[ "$host" == manhuaplus.com || "$host" == www.mozilla.org ||', 1))
proxy = Path("refresh_proxy.py").read_text()
# Match only the generic response at its exact line indentation, not held subresource replies.
anchor = "\n            conn.sendall(b\'HTTP/1.1 200 OK"
assert proxy.count(anchor) == 1
# This generated proxy is still closed: one more synthetic CONNECT hostname,
# no outbound sockets, no live fixture, and no new app permissions.
connect_anchor = "and not (line[1] in (b'manhuaplus.com:443', b'www.iana.org:443')"
assert proxy.count(connect_anchor) == 1
proxy = proxy.replace(connect_anchor, "and line[1] != b'manhuaplus.com:443' " + connect_anchor)
fixture = '''
            if path in ('/cosmetic-qa', '/cosmetic-nested-qa'):
                print('COSMETIC_PAGE', flush=True)
                body = b"""<!doctype html><meta name=viewport content="width=device-width, initial-scale=1">
                <title>Panel content QA</title><main style="height:1300px">
                <h1>Panel content QA</h1><video id="qa-media" controls width="180" height="90"></video>
                <p id="qa-consent" role="dialog">Cookie consent fixture</p></main>
                <div id="qa-ad" data-ad-slot="fixture" aria-label="Advertisement" style="position:fixed;bottom:15px;left:8px;
                    width:190px;height:60px;background:#fff2b0;"><span id="qa-ad-child" style="display:block;width:100%;height:100%;background:#fff2b0;visibility:visible!important">Marked fixture ad</span></div>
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
                const child=document.querySelector('#qa-ad-child');
                // The old Gecko visibility-only hide reports success while an
                // explicitly visible child still has painted descendant boxes.
                // Require the real native compositor document's actual geometry.
                const panelState=()=>{
                  const c=getComputedStyle(ad);
                  if(c.display==='none'&&ad.getClientRects().length===0&&child.getClientRects().length===0)
                    return 'hidden';
                  if(c.visibility==='hidden'||c.display==='none')return 'regression';
                  return 'restored';
                };
                let last=panelState();
                const observer=new MutationObserver(()=>{
                  const next=panelState();
                  if(next===last)return;
                  last=next;
                  say(!safe()||next==='regression'?'cosmetic-regression':next==='hidden'?'cosmetic-hidden':'cosmetic-restored');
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
                    assert body.count(b'Marked fixture ad</span></div>') == 1
                    body = body.replace(b'<div id="qa-ad"', b'<div id="qa-portal"><div id="qa-neighbor">Unrelated sibling</div><div id="qa-ad"')
                    body = body.replace(b'Marked fixture ad</span></div>', b'Marked fixture ad</span></div></div>')
            elif path.startswith('/cosmetic-state/'):
                print('COSMETIC_FIXTURE_STATE '+path, flush=True)
            elif path in ('/cosmetic-ready','/cosmetic-hidden','/cosmetic-restored','/cosmetic-regression'):
                print(path[1:].upper().replace('-','_'), flush=True)
            elif line[1] == b'manhuaplus.com:443' and path in ('/cosmetic-vendor-qa', '/cosmetic-vendor-next', '/cosmetic-vendor-final', '/cosmetic-vendor-after-undo'):
                print('VENDOR_PAGE', flush=True)
                body = """<!doctype html><meta charset=utf-8><meta name=viewport content="width=device-width,initial-scale=1">
                <meta http-equiv="Content-Security-Policy" content="default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; connect-src 'self'; frame-src 'none'">
                <title>Inert SafeFrame QA</title><style>
                body{background:white;margin:8px} main{height:1300px}
                .pubadx-adcash-sticky{position:fixed;left:8px;right:8px;bottom:15px;pointer-events:none}
                .card{position:relative;pointer-events:auto;width:190px;height:60px;background:#fff2b0}
                .card iframe{width:190px;height:60px;border:0;background:#fff2b0}
                .pubadx-adcash-sticky-close{position:absolute;right:0;bottom:100%;width:22px;height:22px;padding:0}
                </style><main><h1>Inert SafeFrame QA</h1><video id="qa-media" controls width="180" height="90"></video>
                <p id="qa-consent" role="dialog">Cookie consent fixture</p></main>
                <ins class="pubadx-slot" data-zoneid="123456"><div class="pubadx-offer"><div class="pubadx-adcash-sticky stky-a-2"><div class="card"><iframe src="https://sf.diveinthebluesky.biz/sf.html" sandbox="allow-scripts allow-same-origin"></iframe><button class="pubadx-adcash-sticky-close" type="button" aria-label="Close">×</button></div></div></div></ins>
                <script>
                const say=name=>fetch('/vendor-'+name,{cache:'no-store'});
                let slot=document.querySelector('ins.pubadx-slot');
                let replacement=false, last=false, count=0;
                const safe=()=>['#qa-media','#qa-consent'].every(s=>document.querySelector(s).getClientRects().length>0);
                const shell=()=>slot.querySelector('.pubadx-adcash-sticky');
                const hidden=()=>getComputedStyle(shell()).display==='none'&&
                  [shell(),...shell().querySelectorAll('div,iframe,button')].every(e=>e.getClientRects().length===0);
                const watch=()=>{
                  if(!safe()){say('regression');return;}
                  if(getComputedStyle(shell()).display==='none'&&!hidden()){say('regression');return;}
                  const next=hidden();
                  if(next===last)return;
                  last=next;
                  if(next){
                    count++;
                    say(replacement?'hidden-replacement':'hidden-initial');
                    if(!replacement&&location.pathname==='/cosmetic-vendor-qa'){
                      // Replacement only after the actual native hide; never hide in page script.
                      setTimeout(()=>{
                        const old=slot;
                        slot=old.cloneNode(true);
                        slot.querySelector('.pubadx-adcash-sticky').style.removeProperty('display');
                        old.replaceWith(slot);replacement=true;last=false;
                        if(shell().getClientRects().length===0){say('regression');return;}
                        say('replaced');
                      },1000);
                    }
                  }else say('restored');
                };
                document.addEventListener('click',e=>{
                  if(e.target.closest('.pubadx-adcash-sticky-close'))say('regression');
                });
                new MutationObserver(watch).observe(document.body,{subtree:true,childList:true,attributes:true,attributeFilter:['style']});
                addEventListener('load',()=>{
                  const r=shell().querySelector('.card').getBoundingClientRect();
                  if(!safe()||hidden()||r.width!==190||r.height!==60){say('regression');return;}
                  say('ready');
                });
                // New document must remain visible with no inherited rule.
                if(location.pathname!=='/cosmetic-vendor-qa')setTimeout(()=>{
                  if(hidden()||!safe())say('regression');else say('next-visible');
                },2500);
                </script>""".encode('utf-8')
            elif line[1] == b'manhuaplus.com:443' and path in (
                '/vendor-ready','/vendor-hidden-initial','/vendor-replaced','/vendor-hidden-replacement',
                '/vendor-restored','/vendor-next-visible','/vendor-regression'):
                print(path[1:].upper().replace('-','_'), flush=True)
'''
(dest / "refresh_proxy.py").write_text(proxy.replace(anchor, fixture + anchor))
PY
cd "$work"
# Stable shared launcher, app sandbox, ephemeral trust and closed proxy.
source ./harness.sh
# Owner-controlled synthetic screenshot opt-in; production default remains protected.
tap 'Browser menu'
tap 'Pause screenshot protection'
tap 'Allow for this session'
go cosmetic-qa
wait_count COSMETIC_PAGE 1
wait_marker COSMETIC_READY
mkdir -p "$RUNNER_TEMP/cosmetic-diagnostics"
snapshot() {
    adb -s "$serial" exec-out screencap -p > "$RUNNER_TEMP/cosmetic-diagnostics/$1.png" || true
}
# A network load marker does not guarantee Gecko's compositor has painted.
# Use the fixed synthetic fixture colors and the existing diagnostic dimensions
# before touching coordinates; no DOM injection or product bypass.
cat > "$work/painted.py" <<'PY_PAINT'
import struct, sys, zlib
from pathlib import Path

def read_pixels(data, max_y):
    if data[:8] != b'\x89PNG\r\n\x1a\n':
        raise ValueError('not PNG')
    off, blocks, header = 8, [], None
    while off < len(data):
        size = struct.unpack_from('>I', data, off)[0]
        kind, payload = data[off+4:off+8], data[off+8:off+8+size]
        off += size + 12
        if kind == b'IHDR':
            header = struct.unpack('>IIBBBBB', payload)
        elif kind == b'IDAT':
            blocks.append(payload)
        elif kind == b'IEND':
            break
    if header is None:
        raise ValueError('missing PNG dimensions')
    w, h, depth, typ, compression, filtering, interlace = header
    if (w, h) != (720, 1280) or depth != 8 or typ not in (2, 6) or any((compression, filtering, interlace)):
        raise ValueError('unexpected fixture PNG format')
    channels = 3 if typ == 2 else 4
    stride = w * channels
    raw = zlib.decompress(b''.join(blocks))
    if len(raw) != h * (stride+1):
        raise ValueError('unexpected fixture PNG scanline length')
    rows = []
    prev = bytearray(stride)
    for y in range(max_y+1):
        start = y * (stride+1)
        mode = raw[start]
        row = bytearray(raw[start+1:start+1+stride])
        if mode not in (0, 1, 2, 3, 4):
            raise ValueError('unexpected PNG filter')
        if mode:
            for i, v in enumerate(row):
                a = row[i-channels] if i >= channels else 0
                b = prev[i]
                c = prev[i-channels] if i >= channels else 0
                if mode == 1: q = a
                elif mode == 2: q = b
                elif mode == 3: q = (a+b)//2
                else:
                    p = a+b-c
                    pa, pb, pc = abs(p-a), abs(p-b), abs(p-c)
                    q = a if pa <= pb and pa <= pc else b if pb <= pc else c
                row[i] = (v+q)&255
        rows.append(row)
        prev = row
    def rgb(x, y):
        return tuple(rows[y][x*channels:x*channels+3])
    return rgb

def painted(data, mode):
    rgb = read_pixels(data, 400 if mode == 'picker' else 1130)
    # This synthetic fixture deliberately uses a yellow ad, white document,
    # and blue picker outline. Wait for composited pixels, not network readiness.
    # Android emulator screenshots can have a uniform neutral compositor
    # scale (observed RGB 224/224/224 with Awake, StayOn and foreground
    # browser). Check the fixture-relative colors, not display brightness.
    bg = rgb(350,400)
    if min(bg) < 215 or max(bg)-min(bg)>4:
        return False
    scale = sum(bg)/(3*255)
    def near(p, c, delta=6):
        return all(abs(a-round(b*scale))<=delta for a,b in zip(p,c))
    border = sum(near(rgb(x,y),(38,75,146),8) for y in range(125,155)
                 for x in range(250,470))
    button = sum(near(rgb(x,y),(243,245,250),8) for y in range(235,266)
                 for x in range(42,112))
    if mode == 'picker':
        return border >= 350 and button >= 80
    if mode == 'vendor-ordinary':
        return border == 0 and near(rgb(350,400),(255,255,255))
    if mode == 'ordinary':
        return border == 0 and near(rgb(100,1100),(255,242,176)) and near(rgb(100,1130),(255,242,176)) and near(rgb(350,400),(255,255,255))
    raise ValueError('unknown stage')

if __name__ == '__main__':
    sys.exit(0 if painted(Path(sys.argv[1]).read_bytes(),sys.argv[2]) else 1)
PY_PAINT
wait_visual() {
    local state="$1" name="$2" attempt
    for attempt in {1..12}; do
        snapshot "$name"
        if python3 "$work/painted.py" "$RUNNER_TEMP/cosmetic-diagnostics/$name.png" "$state"; then
            return
        fi
        sleep 1
    done
    echo "Expected composited $state before native touch ($name)"
    fixture_readiness
    adb -s "$serial" shell uiautomator dump /sdcard/cosmetic-failure.xml >/dev/null || true
    adb -s "$serial" exec-out cat /sdcard/cosmetic-failure.xml > "$RUNNER_TEMP/cosmetic-diagnostics/failure-ui.xml" || true
    return 1
}
wait_visual ordinary before-toolbar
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
wait_visual picker after-toolbar
cancel_control
wait_visual ordinary after-cancel
test "$(count COSMETIC_HIDDEN)" = 0
test "$(count COSMETIC_RESTORED)" = 0
tap 'Hide a panel'
wait_visual picker before-panel-choice
first_control  # Selects the visible panel and draws its outline only.
wait_visual picker after-panel-choice
test "$(count COSMETIC_HIDDEN)" = 0
first_control  # Trusted tap confirms hide on the first action in the dialog.
snapshot after-confirmation

wait_count COSMETIC_HIDDEN 1
wait_visual picker after-confirmation
test "$(count COSMETIC_REGRESSION)" = 0
first_control  # Trusted tap restores exact inline display without a reload.
wait_count COSMETIC_RESTORED 1
wait_visual ordinary after-restore
test "$(count COSMETIC_PAGE)" = 1  # Undo is in-place; no reload.
test "$(count COSMETIC_REGRESSION)" = 0
echo 'PASS: installed Gecko bottom toolbar, native taps for preview, Cancel, Hide and Restore, no reload; explicitly visible ad descendant has no boxes, consent/video element untouched on a closed local fixture.'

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
wait_visual ordinary nested-before-toolbar
tap 'Hide a panel'
wait_visual picker nested-picker
first_control
wait_visual picker nested-preview
test "$(count COSMETIC_HIDDEN)" = 1
first_control
wait_count COSMETIC_HIDDEN 2
test "$(count COSMETIC_REGRESSION)" = 0
wait_visual picker nested-hidden
first_control
wait_count COSMETIC_RESTORED 2
wait_visual ordinary nested-restored
test "$(count COSMETIC_PAGE)" = 2
test "$(count COSMETIC_REGRESSION)" = 0
echo 'PASS: nested explicitly marked ad under one neutral portal, native confirmation and restore; sibling, consent and media remain visible.' | tee -a "$GITHUB_STEP_SUMMARY"

# Exact synthetic vendor SafeFrame, same native control and closed TLS proxy.
# The iframe URL is an inert marker: CSP forbids all frame loads; the closed
# proxy cannot open external sockets or accept its CONNECT even on failure.
go cosmetic-vendor-qa manhuaplus.com
wait_count VENDOR_PAGE 1
wait_count VENDOR_READY 1
wait_visual vendor-ordinary vendor-before-toolbar
tap 'Hide a panel'
wait_visual picker vendor-picker
first_control
wait_visual picker vendor-preview
test "$(count VENDOR_HIDDEN_INITIAL)" = 0
test "$(count VENDOR_HIDDEN_REPLACEMENT)" = 0
first_control
wait_count VENDOR_HIDDEN_INITIAL 1
wait_count VENDOR_REPLACED 1
wait_count VENDOR_HIDDEN_REPLACEMENT 1
test "$(count VENDOR_REGRESSION)" = 0
wait_visual picker vendor-replacement-hidden
first_control
wait_count VENDOR_RESTORED 1
wait_visual vendor-ordinary vendor-replacement-restored
test "$(count VENDOR_PAGE)" = 1
# Re-confirm on the now-visible replacement, then navigate without undo.
tap 'Hide a panel'
wait_visual picker vendor-reconfirm-picker
first_control
wait_visual picker vendor-reconfirm-preview
test "$(count VENDOR_HIDDEN_REPLACEMENT)" = 1
first_control
wait_count VENDOR_HIDDEN_REPLACEMENT 2
go cosmetic-vendor-next manhuaplus.com
wait_count VENDOR_PAGE 2
wait_count VENDOR_READY 2
wait_marker VENDOR_NEXT_VISIBLE
test "$(count VENDOR_REGRESSION)" = 0
test "$(count VENDOR_HIDDEN_INITIAL)" = 1
test "$(count VENDOR_HIDDEN_REPLACEMENT)" = 2
wait_visual vendor-ordinary vendor-new-document
echo 'PASS: inert exact SafeFrame native preview, explicit hide, replacement re-hide, undo and no inheritance on chapter navigation; close control, consent and media untouched.' | tee -a "$GITHUB_STEP_SUMMARY"

# Opt-in memory never grants access to a new Gecko document. New native action
# plus the exact verified slot on that origin is required for recalling it.
# The additional choice is a block button beneath the original confirmation
# controls. Locate its composited synthetic UI fill before a native tap; no DOM
# injection, test-only app hooks or page-side clicks are used.
remember_control() {
    local point attempt
    for attempt in {1..12}; do
        snapshot vendor-remember-control
        if point=$(python3 - "$RUNNER_TEMP/cosmetic-diagnostics/vendor-remember-control.png" <<'PY_REMEMBER'
import sys
from pathlib import Path
from painted import read_pixels
rgb=read_pixels(Path(sys.argv[1]).read_bytes(),600)
bg=rgb(350,550)
if min(bg)<215 or max(bg)-min(bg)>4: sys.exit(1)
scale=sum(bg)/(3*255)
def pale(p): return all(abs(a-round(b*scale))<=8 for a,b in zip(p,(243,245,250)))
# Match the button fill near the left edge, independent of the label text.
rows=[y for y in range(215,440) if sum(pale(rgb(x,y)) for x in range(42,112))>=35]
runs=[]
for y in rows:
    if not runs or y-runs[-1][-1]>10: runs.append([y])
    else: runs[-1].append(y)
runs=[r for r in runs if r[-1]-r[0]>=25]
if len(runs)!=2 or runs[1][0]<=runs[0][-1]: sys.exit(1)
print(75,(runs[1][0]+runs[1][-1])//2)
PY_REMEMBER
        ); then
            read -r x y <<< "$point"
            adb -s "$serial" shell input tap "$x" "$y"
            sleep 1
            return
        fi
        sleep 1
    done
    echo "Expected composited second memory button before native touch"
    return 1
}
tap 'Hide a panel'
wait_visual picker vendor-remember-picker
first_control
wait_visual picker vendor-remember-preview
test "$(count VENDOR_HIDDEN_INITIAL)" = 1
remember_control
wait_count VENDOR_HIDDEN_INITIAL 2
go cosmetic-vendor-final manhuaplus.com
wait_count VENDOR_PAGE 3
wait_count VENDOR_READY 3
wait_count VENDOR_NEXT_VISIBLE 2
test "$(count VENDOR_HIDDEN_INITIAL)" = 2
wait_visual vendor-ordinary vendor-memory-new-document
tap 'Hide a panel'
wait_count VENDOR_HIDDEN_INITIAL 3
wait_visual picker vendor-memory-recalled
test "$(count VENDOR_REGRESSION)" = 0
before_restore="$(count VENDOR_RESTORED)"
# Undo via the same native toolbar; this must restore and forget.
tap 'Hide a panel'
wait_count VENDOR_RESTORED "$((before_restore+1))"
wait_visual vendor-ordinary vendor-memory-restored
go cosmetic-vendor-after-undo manhuaplus.com
wait_count VENDOR_PAGE 4
wait_count VENDOR_READY 4
wait_count VENDOR_NEXT_VISIBLE 3
tap 'Hide a panel'
wait_visual picker vendor-forgotten-picker
test "$(count VENDOR_HIDDEN_INITIAL)" = 3
cancel_control
wait_visual vendor-ordinary vendor-forgotten-visible
test "$(count VENDOR_REGRESSION)" = 0
echo 'PASS: fresh Gecko document requires native action; explicit same-origin memory recalls exact SafeFrame only; toolbar undo forgets for the following chapter.' | tee -a "$GITHUB_STEP_SUMMARY"
