# Closed synthetic harness; never captures account data or loads a real website.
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
  local required="$1"
  # Wait for the actual native accessibility window to settle after taps; then inspect focus flags.
  nexus_xml
  sleep .5
  adb -s "$serial" shell dumpsys window > "$d/nexus-windows.txt"
  python3 - "$d/nexus-windows.txt" "$required" "$d/nexus.xml" <<'PY_FLAG'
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
if secure != (sys.argv[2]=="secure"):
    # Closed synthetic fixture: emit only explicitly allowed identities/labels and structural metadata.
    try:
        import xml.etree.ElementTree as ET
        packages={"android","com.android.systemui","com.google.android.apps.nexuslauncher",
                  "com.google.android.permissioncontroller","com.android.permissioncontroller","dev.aivexus.adskill.beta"}
        classes={"android.widget.FrameLayout","android.widget.LinearLayout","android.widget.TextView",
                 "android.widget.Button","android.widget.ScrollView","android.app.AlertDialog","android.view.View","android.view.ViewGroup"}
        components={"dev.aivexus.adskill.beta/"+c for c in ("dev.aivexus.geckoprobe.EverydayBrowser",
                    "dev.aivexus.adskill.MainActivity","dev.aivexus.adskill.SavedLinksActivity","dev.aivexus.adskill.ProtectedBrowserActivity")}
        titles={"Application Not Responding: com.google.android.apps.nexuslauncher","Application Not Responding: dev.aivexus.adskill.beta"}
        labels={"Application Not Responding","ADS Kill","ADS Kill isn't responding","Pixel Launcher isn't responding",
                "Close app","Wait","Pause screenshot protection","Allow for this session","Restore screenshot protection","Cancel","OK"}
        allowed_flags={"SECURE","FLAG_SECURE","DIM_BEHIND","ALT_FOCUSABLE_IM","SPLIT_TOUCH","HARDWARE_ACCELERATED",
                       "NOT_FOCUSABLE","NOT_TOUCHABLE","NOT_TOUCH_MODAL","LAYOUT_IN_SCREEN","LAYOUT_NO_LIMITS",
                       "FULLSCREEN","KEEP_SCREEN_ON","DRAWS_SYSTEM_BAR_BACKGROUNDS","SHOW_WHEN_LOCKED","TURN_SCREEN_ON"}
        types={"BASE_APPLICATION","APPLICATION","APPLICATION_PANEL","APPLICATION_ATTACHED_DIALOG","APPLICATION_STARTING",
               "SYSTEM_ALERT","SYSTEM_DIALOG","APPLICATION_OVERLAY","INPUT_METHOD","TOAST","KEYGUARD_DIALOG"}
        dialog_ids={"alertTitle","message","button1","button2","button3"}
        def exact(value, allowed):
            return value if value in allowed else "<unknown>"
        def field(pattern,src):
            m=re.search(pattern,src)
            return m.group(1).strip() if m else ""
        def hex_id(value):
            return value if re.fullmatch(r'[0-9a-fA-F]{1,16}',value) else "<unknown>"
        def numeric(value):
            return value if re.fullmatch(r'(?:0x[0-9a-fA-F]{1,8}|[0-9]{1,6})',value) else "<unknown>"
        def flags_summary(value):
            if re.fullmatch(r'(?:0x)?[0-9a-fA-F]{1,8}',value):
                return {"numeric":value}
            tokens=value.split()
            return {"known":sorted(set(tokens)&allowed_flags),"unknown_count":min(100,sum(t not in allowed_flags for t in tokens))}
        def describe(window):
            header=window.splitlines()[0]
            wa=re.search(r'mAttrs=\{(.*?)(?:\n\s*\}|\}\s*\n)',window,re.S)
            if wa is None: wa=re.search(r'mAttrs=(.*)',window)
            at=wa.group(1) if wa else ""
            title=field(r'^[0-9a-fA-F]+\s+u\d+\s+(.*?)\}\s*:?\s*$',header)
            typ=field(r'\bty=([^\s,}]+)',at)
            return {
                "window_id":hex_id(field(r'^([0-9a-fA-F]+)\s',header)),
                "package":exact(field(r'\bpackageName=([^\s,}]+)',at),packages),
                "known_title":exact(title,titles), "known_component":exact(title,components),
                "type":typ if typ in types else numeric(typ),
                "flags":flags_summary(field(r'\bfl=([^\n}]*)',at)),
                "activity_id":hex_id(field(r'(?m)^\s*mActivityRecord=ActivityRecord\{([0-9a-fA-F]+)\b',window)),
                "window_token_id":hex_id(field(r'(?m)^\s*mToken=(?:WindowToken|ActivityRecord)\{([0-9a-fA-F]+)\b',window)),
                "viewVisibility":numeric(field(r'\bmViewVisibility=([^\s,}]+)',window)),
                "hasSurface":exact(field(r'\bmHasSurface=([^\s,}]+)',window),{"true","false"}),
                "isVisible":exact(field(r'\bisVisible=([^\s,}]+)',window),{"true","false"}),
            }
        print("SCREENSHOT_GATE_DIAGNOSTIC focus",describe(block),flush=True)
        for app_window in [w for w in blocks[1:] if "dev.aivexus.adskill.beta" in w.splitlines()[0]
                           or re.search(r'\bpackageName=dev\.aivexus\.adskill\.beta(?:\s|,|})',w)][:16]:
            print("SCREENSHOT_GATE_DIAGNOSTIC app-window",describe(app_window),flush=True)
        xml=ET.parse(sys.argv[3]).getroot()
        for node in list(xml.iter("node"))[:1]:
            print("SCREENSHOT_GATE_DIAGNOSTIC AX root", {
                "package":exact(node.get("package"),packages), "class":exact(node.get("class"),classes)},flush=True)
        for node in [n for n in xml.iter("node") if n.get("resource-id","").rsplit("/",1)[-1] in dialog_ids][:12]:
            print("SCREENSHOT_GATE_DIAGNOSTIC AX dialog", {
                "package":exact(node.get("package"),packages), "class":exact(node.get("class"),classes),
                "resource":exact(node.get("resource-id"),{pkg+":id/"+part for pkg in packages for part in dialog_ids}),
                "known_label":exact(node.get("text"),labels)},flush=True)
    except Exception:
        print("SCREENSHOT_GATE_DIAGNOSTIC incomplete",flush=True)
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

assert_capture_flag secure
tap 'Browser menu'
if [[ "${QA_FAVORITE_ENGINE:-gecko}" == classic ]]; then tap 'Protezione pagina'; fi
nexus_tap 'Pause screenshot protection'
assert_capture_flag secure
tap 'Allow for this session'
assert_capture_flag ordinary
tap 'Browser menu'
if [[ "${QA_FAVORITE_ENGINE:-gecko}" == classic ]]; then
  tap 'Preferiti'
else
  nexus_tap 'Bookmarks'
fi
wait_activity SavedLinksActivity
assert_capture_flag ordinary
adb -s "$serial" shell input keyevent KEYCODE_BACK
assert_capture_flag ordinary
tap 'Browser menu'
nexus_tap 'Settings'
wait_activity MainActivity
assert_capture_flag ordinary
nexus_tap 'Restore screenshot protection'
assert_capture_flag secure
adb -s "$serial" shell input keyevent KEYCODE_BACK
assert_capture_flag secure
tap 'Browser menu'
if [[ "${QA_FAVORITE_ENGINE:-gecko}" == classic ]]; then tap 'Protezione pagina'; fi
nexus_tap 'Pause screenshot protection'
tap 'Allow for this session'
assert_capture_flag ordinary
if [[ "${QA_FAVORITE_ENGINE:-gecko}" == classic ]]; then
  tap 'Browser menu'
  tap 'Tor'
  tap 'Nuovo indirizzo in Tor Browser (app esterna)'
  assert_capture_flag secure
  tap 'Annulla'
  assert_capture_flag secure
  tap 'Browser menu'
  tap 'Protezione pagina'
  nexus_tap 'Pause screenshot protection'
  tap 'Allow for this session'
  assert_capture_flag ordinary
fi
adb -s "$serial" shell am force-stop "$app"
adb -s "$serial" shell am start -W -a android.intent.action.MAIN -c android.intent.category.LAUNCHER -n "$app/dev.aivexus.adskill.MainActivity"
if [[ "${QA_FAVORITE_ENGINE:-gecko}" == classic ]]; then
  wait_activity ProtectedBrowserActivity
else
  wait_activity EverydayBrowser
fi
assert_capture_flag secure
echo 'PASS: default app secure, explicit session toggle, browser/favorites/settings propagation, restores and resets after process restart.' | tee -a "$GITHUB_STEP_SUMMARY"
