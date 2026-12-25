# Sourced only by the disposable closed-TLS beta17 harness; all values below are synthetic.
# The group uses two home tabs; it does not navigate to any web site.
nexus_xml() {
  adb -s "$serial" shell uiautomator dump /sdcard/nexus.xml >/dev/null
  adb -s "$serial" exec-out cat /sdcard/nexus.xml > "$d/nexus.xml"
}
nexus_tap() {
  local label="$1" coords
  for i in {1..10}; do
    nexus_xml || continue
    if coords="$(python3 "$d/tab_coords.py" "$d/nexus.xml" "$label" 2>/dev/null)"; then
      read -r x y <<<"$coords"
      adb -s "$serial" shell input tap "$x" "$y"
      sleep .3
      return
    fi
    # Scroll only within an actual visible ScrollView, never a page or guessed browser surface.
    if coords="$(python3 - "$d/nexus.xml" <<'PY_SCROLL'
import sys,re,xml.etree.ElementTree as ET
scrolls=[n for n in ET.parse(sys.argv[1]).iter("node") if n.get("scrollable")=="true" and n.get("class")=="android.widget.ScrollView" and n.get("package")=="dev.aivexus.adskill.beta"]
assert len(scrolls)==1
l,t,r,b=map(int,re.findall(r'\d+',scrolls[0].get("bounds","")))
assert b-t>150
print((l+r)//2,b-35,(l+r)//2,t+35)
PY_SCROLL
)"; then
      read -r x1 y1 x2 y2 <<<"$coords"
      adb -s "$serial" shell input swipe "$x1" "$y1" "$x2" "$y2" 450
    fi
    sleep .4
  done
  echo "Missing Nexus UI state: $label"
  cat "$d/nexus.xml"
  return 1
}
assert_nexus_text() {
  local expected="$1"
  for i in {1..8}; do
    nexus_xml || continue
    if python3 - "$d/nexus.xml" "$expected" <<'PY_TXT'
import sys,xml.etree.ElementTree as ET
assert any(sys.argv[2] in n.get("text","") for n in ET.parse(sys.argv[1]).iter("node"))
PY_TXT
    then return; fi
    sleep .4
  done
  echo "Missing expected synthetic text: $expected"
  return 1
}
assert_absent_label() {
  nexus_xml
  python3 - "$d/nexus.xml" "$1" <<'PY_ABSENT'
import sys,xml.etree.ElementTree as ET
assert not any(n.get("text")==sys.argv[2] or n.get("content-desc")==sys.argv[2] for n in ET.parse(sys.argv[1]).iter("node"))
PY_ABSENT
}
focus_nexus_input() {
  local coords
  for i in {1..8}; do
    nexus_xml || continue
    if coords="$(python3 - "$d/nexus.xml" <<'PY_INPUT'
import sys,re,xml.etree.ElementTree as ET
nodes=[n for n in ET.parse(sys.argv[1]).iter("node") if n.get("class")=="android.widget.EditText" and n.get("package")=="dev.aivexus.adskill.beta"]
assert len(nodes)==1
l,t,r,b=map(int,re.findall(r'\d+',nodes[0].get("bounds","")))
print((l+r)//2,(t+b)//2)
PY_INPUT
)"; then
      read -r x y <<<"$coords"
      adb -s "$serial" shell input tap "$x" "$y"
      return
    fi
    sleep .3
  done
  return 1
}
open_nexus() {
  tap 'Browser menu'
  tap 'AIVEXUS Nexus'
}
assert_selected() {
  tap 'Choose tab'
  nexus_xml
  python3 - "$d/nexus.xml" "$1" <<'PY_SEL'
import sys,xml.etree.ElementTree as ET
cards=[n for n in ET.parse(sys.argv[1]).iter('node') if n.get("content-desc","").startswith("Apri scheda ")]
assert len(cards)==2
selected=[n for n in cards if n.get("selected")=="true"]
assert len(selected)==1 and selected[0].get("content-desc","").startswith("Apri scheda "+sys.argv[2]+":")
PY_SEL
  adb -s "$serial" shell input keyevent KEYCODE_BACK
}
# Check the actual focused window's FLAG_SECURE bit (symbolic or numeric dumpsys formatting).
assert_capture_flag() {
  local required="$1" expected_focus="${2:-}" focus_ready=no
  # The initial launch can briefly focus an unrelated system dialog after ActivityManager
  # reports the browser resumed. Require the exact browser window before checking its flag.
  if [[ -n "$expected_focus" ]]; then
    for attempt in {1..20}; do
      adb -s "$serial" shell dumpsys window > "$d/nexus-windows.txt"
      if python3 - "$d/nexus-windows.txt" "$expected_focus" <<'PY_FOCUS'
import re,sys
s=open(sys.argv[1]).read()
focus=re.search(r'mCurrentFocus=Window\{[0-9a-fA-F]+\s+u\d+\s+([^}]+)\}',s)
name=focus.group(1).strip() if focus else "<not focused>"
print("Initial focus:", name)
sys.exit(0 if name == sys.argv[2] else 1)
PY_FOCUS
      then
        focus_ready=yes
        break
      fi
      sleep .5
    done
    [[ "$focus_ready" == yes ]] || { echo "Exact initial browser window did not receive focus"; return 1; }
  else
    # After native taps, retain the established focused-window gate.
    nexus_xml
    sleep .5
    adb -s "$serial" shell dumpsys window > "$d/nexus-windows.txt"
  fi
  python3 - "$d/nexus-windows.txt" "$required" <<'PY_FLAG'
import re,sys
s=open(sys.argv[1]).read()
focus=re.search(r'mCurrentFocus=Window\{([0-9a-fA-F]+)\s',s)
assert focus, "No focused Android window"
blocks=re.split(r'(?m)^\s*Window #\d+ Window\{',s)
matches=[b for b in blocks[1:] if b.startswith(focus.group(1)+" ")]
assert len(matches)==1, "Focused window not unique"
block=matches[0]
attrs=re.search(r'mAttrs=\{(.*?)(?:\n\s*\}|\}\s*\n)',block, re.S)
if attrs is None: attrs=re.search(r'mAttrs=(.*)',block)
assert attrs, "No attributes in focused window"
flags=re.search(r'\bfl=([^\n}]*)', attrs.group(1))
assert flags, "No flags in focused window attributes"
raw=flags.group(1).strip()
num=re.match(r'(?:0x)?([0-9a-fA-F]+)(?:\s|$)',raw)
secure = bool(re.search(r'\b(?:FLAG_)?SECURE\b',raw)) or (bool(int(num.group(1),16)&0x2000) if num else False)
assert secure == (sys.argv[2]=="secure"), (sys.argv[2],raw)
print("PASS: focused ordinary browser/Nexus screen screenshot policy",sys.argv[2])
PY_FLAG
}
assert_disabled() {
  nexus_xml
  python3 - "$d/nexus.xml" "$1" <<'PY_DISABLED'
import sys,xml.etree.ElementTree as ET
nodes=[n for n in ET.parse(sys.argv[1]).iter("node") if n.get("text","").casefold()==sys.argv[2].casefold()]
assert len(nodes)==1 and nodes[0].get("enabled")=="false", [n.attrib for n in nodes]
PY_DISABLED
}
# The real screen capture of the one-shot redacted view must contain its opaque background,
# not a secure-window blackout. Decode synthetic PNG locally; never upload the screenshot.
assert_summary_capture() {
  # Require painted, opaque summary pixels; focus can precede compositor completion.
  for attempt in {1..8}; do
    adb -s "$serial" exec-out screencap -p > "$d/nexus-summary.png"
    if python3 - "$d/nexus-summary.png" <<'PY_PNG'
import sys,struct,zlib
data=open(sys.argv[1],"rb").read()
assert data[:8]==b"\x89PNG\r\n\x1a\n"
pos=8; chunks=[]
while pos+12 <= len(data):
    n=struct.unpack(">I",data[pos:pos+4])[0]; tag=data[pos+4:pos+8]; body=data[pos+8:pos+8+n]
    if tag==b"IHDR":
        w,h,depth,color,*rest=struct.unpack(">IIBBBBB",body)
        assert depth==8 and color in (2,6) and rest[-1]==0
    if tag==b"IDAT": chunks.append(body)
    pos+=n+12
bpp=3 if color==2 else 4
stride=w*bpp
raw=zlib.decompress(b"".join(chunks)); assert len(raw)==h*(stride+1)
previous=bytearray(stride); matched=0
def paeth(a,b,c):
    p=a+b-c; pa,pb,pc=abs(p-a),abs(p-b),abs(p-c)
    return a if pa<=pb and pa<=pc else b if pb<=pc else c
for y in range(h):
    f=raw[y*(stride+1)]; row=bytearray(raw[y*(stride+1)+1:(y+1)*(stride+1)])
    assert f in range(5)
    if f:
        for i in range(stride):
            a=row[i-bpp] if i>=bpp else 0
            b=previous[i]; c=previous[i-bpp] if i>=bpp else 0
            q=a if f==1 else b if f==2 else ((a+b)//2) if f==3 else paeth(a,b,c)
            row[i]=(row[i]+q)&255
    matched += sum(row[i:i+3]==b"\x16\x21\x34" for i in range(0,stride,bpp))
    previous=row
assert matched/(w*h)>0.40, (matched,w,h)
print("PASS: actual device screen capture contains opaque redacted Nexus summary")
PY_PNG
    then
      rm -f "$d/nexus-summary.png"
      return 0
    fi
    sleep .5
  done
  rm -f "$d/nexus-summary.png"
  echo 'Missing actual opaque screenshot summary pixels'
  return 1
}
before="$(count REFRESH_PAGE)"
test "$before" = 0
assert_capture_flag secure 'dev.aivexus.adskill.beta/dev.aivexus.geckoprobe.EverydayBrowser'
tap 'New tab'
assert_selected 2
open_nexus
assert_capture_flag secure
tap 'Tab 1'
tap 'Tab 2'
tap 'Screenshot'
assert_capture_flag secure
tap 'Screenshot preview'
assert_capture_flag secure
tap 'Allow this preview only'
assert_nexus_text 'Tab 1 · In group'
assert_nexus_text 'Tab 2 · In group'
assert_capture_flag ordinary
assert_summary_capture
tap 'Return to protected group'
assert_capture_flag secure
# Ordinary setup can be opted in for this session and revoked before opening the same choices.
tap 'Screenshot'
tap 'Pause screenshot protection'
assert_capture_flag secure
tap 'Allow for this session'
assert_nexus_text 'Tab 1'
assert_capture_flag ordinary
tap 'Screenshot'
assert_capture_flag secure
tap 'Restore screenshot protection'
assert_capture_flag secure
tap 'Open group'
nexus_tap 'Participant labels'
tap 'Tab 1'
tap 'ChatGPT'
nexus_tap 'Participant labels'
tap 'Tab 2'
tap 'Gemini'
nexus_tap 'Participant labels'
tap 'Tab 2 · Gemini'
tap 'Customize label…'
assert_capture_flag secure
focus_nexus_input
adb -s "$serial" shell input keyevent KEYCODE_MOVE_END
adb -s "$serial" shell input text 'Custom'
tap 'Save'
assert_nexus_text 'Tab 2 · GeminiCustom'

# Add an owner-authored note and an imported, explicitly unverified external reply.
nexus_tap 'Write my message'
tap 'Text entered by you'
assert_capture_flag secure
focus_nexus_input
adb -s "$serial" shell input text 'OwnerQuestionQA'
assert_nexus_text 'OwnerQuestionQA'
tap 'Add to conversation'
nexus_tap 'Paste external response'
tap 'Tab 1 · ChatGPT'
tap 'Text entered by you'
focus_nexus_input
adb -s "$serial" shell input text 'ExternalAnswerQA'
assert_nexus_text 'ExternalAnswerQA'
tap 'Add to conversation'
# The protected timeline with messages must not become screenshot-enabled.
assert_capture_flag secure
nexus_tap 'Screenshot preview'
tap 'Allow this preview only'
assert_nexus_text 'Local messages: 2'
assert_absent_label 'OwnerQuestionQA'
assert_absent_label 'ExternalAnswerQA'
python3 - "$d/nexus.xml" <<'PY_NO_PAYLOAD'
import sys
s=open(sys.argv[1]).read()
assert 'OwnerQuestionQA' not in s and 'ExternalAnswerQA' not in s
assert 'GeminiCustom' not in s and 'Custom label' in s
PY_NO_PAYLOAD
assert_capture_flag ordinary
assert_summary_capture
adb -s "$serial" shell input keyevent KEYCODE_BACK
assert_capture_flag secure
# Explicit reversible ordinary workspace toggle; sensitive input and recipient preview stay protected.
nexus_tap 'Pause screenshot protection'
assert_capture_flag secure
tap 'Allow for this session'
assert_nexus_text 'Screenshot protection paused'
assert_capture_flag ordinary
nexus_tap 'Write my message'
tap 'Text entered by you'
assert_capture_flag secure
tap 'Cancel'
assert_capture_flag ordinary
nexus_tap 'Forward message 1'
tap 'Tab 1 · ChatGPT'
assert_nexus_text 'OwnerQuestionQA'
assert_capture_flag secure
tap 'Cancel'
assert_capture_flag ordinary
nexus_tap 'Restore screenshot protection'
assert_capture_flag secure
nexus_tap 'Forward message 1'
tap 'Tab 1 · ChatGPT'
assert_nexus_text 'OwnerQuestionQA'
assert_capture_flag secure
tap 'Cancel'
nexus_tap 'Forward message 2'
tap 'Tab 1 · ChatGPT'
assert_nexus_text 'ExternalAnswerQA'
tap 'Copy and open tab'
assert_selected 1

# Cancel a different preview. It must neither navigate nor replace the prior explicit clipboard content.
open_nexus
nexus_tap 'Forward message 1'
tap 'Tab 2 · GeminiCustom'
assert_nexus_text 'OwnerQuestionQA'
tap 'Cancel'
tap 'Close'
assert_selected 1
open_nexus
nexus_tap 'Write my message'
tap 'Text entered by you'
focus_nexus_input
adb -s "$serial" shell input keyevent KEYCODE_PASTE
assert_nexus_text 'ExternalAnswerQA'
tap 'Cancel'

# Add a user-selected excerpt explicitly from the tab currently open.
nexus_tap 'Add excerpt from this tab'
assert_capture_flag secure
assert_nexus_text 'Manual excerpt — Tab 1 · ChatGPT'
focus_nexus_input
adb -s "$serial" shell input text 'SelectedExcerptQA'
tap 'Add to conversation'
nexus_tap 'Forward message 3'
tap 'Tab 2 · GeminiCustom'
assert_nexus_text 'SelectedExcerptQA'
tap 'Cancel'

# Revoke the second participant. It must no longer appear as an available recipient.
tap 'Edit group'
tap 'Tab 2 · GeminiCustom'
tap 'Open group'
nexus_tap 'Forward message 1'
assert_absent_label 'Tab 2 · GeminiCustom'
assert_absent_label 'Tab 2'
tap 'Tab 1 · ChatGPT'
assert_nexus_text 'OwnerQuestionQA'
tap 'Cancel'
tap 'Close'
assert_selected 1
test "$(count REFRESH_PAGE)" = "$before"
test "$(count SHORT_READY)" = 0
test "$(count NESTED_READY)" = 0
test "$(count BLOCKED_PAGE)" = 0
echo 'PASS: actual Everyday Nexus native menu, 2 opt-in tabs and aliases, owner/pasted reply, preview, explicit copy and tab switch, cancel unchanged clipboard/selection, membership revocation, no fixture navigation.' | tee -a "$GITHUB_STEP_SUMMARY"

# Enable again, then create known managed Access tab. Native context revokes opt-in.
open_nexus
nexus_tap 'Pause screenshot protection'
tap 'Allow for this session'
assert_capture_flag ordinary
tap 'Close'
# Closed proxy + airplane mode; no login, account, credentials or external network access.
tap 'New tab'
tap 'Search or enter an address'
adb -s "$serial" shell input text 'https://aivexus.pages.dev/'
adb -s "$serial" shell input keyevent KEYCODE_ENTER
sleep 1
tap 'Choose tab'
assert_capture_flag secure
assert_nexus_text 'Scheda protetta'
adb -s "$serial" shell input keyevent KEYCODE_BACK
open_nexus
assert_capture_flag secure
assert_disabled 'Screenshot preview'
assert_disabled 'Pause screenshot protection'
tap 'Close'
echo 'PASS: reversible ordinary Nexus screenshot toggle, explicit redacted capture, default and restored setup/timeline secure; editor/recipient preview/protected overview stay secure; managed tab revokes opt-in and denies preview.' | tee -a "$GITHUB_STEP_SUMMARY"
