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
before="$(count REFRESH_PAGE)"
test "$before" = 0
tap 'New tab'
assert_selected 2
open_nexus
tap 'Tab 1'
tap 'Tab 2'
tap 'Open group'
nexus_tap 'Participant labels'
tap 'Tab 1'
tap 'Dudù'
nexus_tap 'Participant labels'
tap 'Tab 2'
tap 'Gemini'

# Add an owner-authored note and an imported, explicitly unverified external reply.
nexus_tap 'Write my message'
tap 'Text entered by you'
focus_nexus_input
adb -s "$serial" shell input text 'OwnerQuestionQA'
assert_nexus_text 'OwnerQuestionQA'
tap 'Add to conversation'
nexus_tap 'Paste external response'
tap 'Tab 1 · Dudù'
tap 'Text entered by you'
focus_nexus_input
adb -s "$serial" shell input text 'ExternalAnswerQA'
assert_nexus_text 'ExternalAnswerQA'
tap 'Add to conversation'
nexus_tap 'Forward message 1'
tap 'Tab 1 · Dudù'
assert_nexus_text 'OwnerQuestionQA'
tap 'Cancel'
nexus_tap 'Forward message 2'
tap 'Tab 1 · Dudù'
assert_nexus_text 'ExternalAnswerQA'
tap 'Copy and open tab'
assert_selected 1

# Cancel a different preview. It must neither navigate nor replace the prior explicit clipboard content.
open_nexus
nexus_tap 'Forward message 1'
tap 'Tab 2 · Gemini'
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

# Revoke the second participant. It must no longer appear as an available recipient.
tap 'Edit group'
tap 'Tab 2 · Gemini'
tap 'Open group'
nexus_tap 'Forward message 1'
assert_absent_label 'Tab 2 · Gemini'
assert_absent_label 'Tab 2'
tap 'Tab 1 · Dudù'
assert_nexus_text 'OwnerQuestionQA'
tap 'Cancel'
tap 'Close'
assert_selected 1
test "$(count REFRESH_PAGE)" = "$before"
test "$(count SHORT_READY)" = 0
test "$(count NESTED_READY)" = 0
test "$(count BLOCKED_PAGE)" = 0
echo 'PASS: actual Everyday Nexus native menu, 2 opt-in tabs and aliases, owner/pasted reply, preview, explicit copy and tab switch, cancel unchanged clipboard/selection, membership revocation, no fixture navigation.' | tee -a "$GITHUB_STEP_SUMMARY"
