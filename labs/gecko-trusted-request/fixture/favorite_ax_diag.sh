# Sourced before the original Classic Favorites scenario. Only exact synthetic source URL/label pairs may be captured.
diagnostic_xml() {
  local name="$1"
  adb -s "$serial" shell uiautomator dump /sdcard/axdiag.xml >/dev/null
  adb -s "$serial" exec-out cat /sdcard/axdiag.xml > "$name"
}
diagnostic_flag() {
  local required="$1"
  adb -s "$serial" shell dumpsys window > "$RUNNER_TEMP/ax-diagnostics/focus-$required.txt"
  python3 - "$RUNNER_TEMP/ax-diagnostics/focus-$required.txt" "$required" <<'PY_FLAG'
import re,sys
s=open(sys.argv[1]).read()
focus=re.search(r'mCurrentFocus=Window\{([0-9a-fA-F]+)\s([^\n]*)',s)
assert focus and 'dev.aivexus.adskill.beta' in focus.group(2), "Not app focus; refusing capture"
blocks=re.split(r'(?m)^\s*Window #\d+ Window\{',s)
matches=[b for b in blocks[1:] if b.startswith(focus.group(1)+" ")]
assert len(matches)==1
attrs=re.search(r'mAttrs=\{(.*?)(?:\n\s*\}|\}\s*\n)',matches[0], re.S)
if attrs is None: attrs=re.search(r'mAttrs=(.*)',matches[0])
assert attrs
flags=re.search(r'\bfl=([^\n}]*)',attrs.group(1))
assert flags
raw=flags.group(1).strip()
num=re.match(r'(?:0x)?([0-9a-fA-F]+)(?:\s|$)',raw)
secure=bool(re.search(r'\b(?:FLAG_)?SECURE\b',raw)) or (bool(int(num.group(1),16)&0x2000) if num else False)
assert secure==(sys.argv[2]=="secure"), (sys.argv[2],raw)
print("QA_FAVORITE_CAPTURE_FLAG",sys.argv[2])
PY_FLAG
}
AX_CAPTURE_SEQUENCE=0
tap_visual_if_ax_missing() {
  local label="$1"
  if tap "$label"; then echo "QA_FAVORITE_AX_VISIBLE $label"; return; fi
  tap_painted_required "$label"
}
tap_painted_required() {
  local label="$1" key bounds painted after coords x y result
  case "$label" in
    'Read chapter 541'|'Read chapter 541.6'|'Continue to chapter 542'|'Query chapter'|'Redirecting chapter'|'Unchecked next chapter'|'Jump whole to chapter 542'|'Open anchored chapter 540'|'Next anchored chapter'|'Query anchored chapter'|'Redirect anchored chapter'|'Other anchored title'|'Next other anchored chapter'|'Open split anchor chapter'|'Next split whole chapter'|'Read split chapter part'|'Finish split chapter'|'Read next split part'|'Read next split chapter'|'Read generic next'|'Read generic query'|'Read generic redirect'|'Submit generic form'|'Read unchecked generic next'|'Read legacy next') ;;
    *) return 64 ;;
  esac
  AX_CAPTURE_SEQUENCE=$((AX_CAPTURE_SEQUENCE+1))
  key="$(printf '%s' "$label" | tr ' ' '-')-$AX_CAPTURE_SEQUENCE"
  mkdir -p "$RUNNER_TEMP/ax-diagnostics"
  diagnostic_xml "$RUNNER_TEMP/ax-diagnostics/$key-before.xml"
  bounds="$(python3 favorite_ax_ocr.py bounds "$RUNNER_TEMP/ax-diagnostics/$key-before.xml" "$label")"
  diagnostic_flag secure
  # Real owner-facing ordinary screenshot permission, only this closed synthetic fixture.
  tap 'Browser menu'
  tap 'Protezione pagina'
  tap 'Pause screenshot protection'
  tap 'Allow for this session'
  sleep .5
  diagnostic_xml "$RUNNER_TEMP/ax-diagnostics/$key-painted.xml"
  painted="$(python3 favorite_ax_ocr.py bounds "$RUNNER_TEMP/ax-diagnostics/$key-painted.xml" "$label")"
  test "$painted" = "$bounds"
  diagnostic_flag ordinary
  adb -s "$serial" exec-out screencap -p > "$RUNNER_TEMP/ax-diagnostics/$key.png"
  # OCR only the already rendered synthetic page; never inspect a browser DOM or private page.
  tesseract "$RUNNER_TEMP/ax-diagnostics/$key.png" "$RUNNER_TEMP/ax-diagnostics/$key" --psm 11 tsv
  if coords="$(python3 favorite_ax_ocr.py target "$RUNNER_TEMP/ax-diagnostics/$key-painted.xml" "$RUNNER_TEMP/ax-diagnostics/$key.tsv" "$label")"; then
    :
  else
    result=$?
    coords=""
    # For this exact synthetic submit button, retry only a missing match.
    # An ambiguous match or invalid viewport must never lead to a touch.
    if [[ "$label" != 'Submit generic form' || "$result" == 3 ]]; then
      tesseract "$RUNNER_TEMP/ax-diagnostics/$key.png" "$RUNNER_TEMP/ax-diagnostics/$key-psm6" --psm 6 tsv
      if coords="$(python3 favorite_ax_ocr.py target "$RUNNER_TEMP/ax-diagnostics/$key-painted.xml" "$RUNNER_TEMP/ax-diagnostics/$key-psm6.tsv" "$label")"; then
        :
      else
        result=$?
        coords=""
        # A painted gray Chromium form button was missed by PSM 11 and 6.
        # PSM 3 recognizes the exact words on the original PNG; retain the
        # same verified WebView bounds, confidence and unique-match gate.
        if [[ "$label" == 'Submit generic form' && "$result" == 3 ]]; then
          if tesseract "$RUNNER_TEMP/ax-diagnostics/$key.png" "$RUNNER_TEMP/ax-diagnostics/$key-psm3" --psm 3 tsv; then
            coords="$(python3 favorite_ax_ocr.py target "$RUNNER_TEMP/ax-diagnostics/$key-painted.xml" "$RUNNER_TEMP/ax-diagnostics/$key-psm3.tsv" "$label")" || coords=""
          fi
        fi
      fi
    fi
  fi
  echo "QA_FAVORITE_PAINTED_LINK $label at $coords in WebView $bounds"
  # Restore screenshot protection before the genuine link touch; same native viewport/address.
  tap 'Browser menu'
  tap 'Protezione pagina'
  tap 'Restore screenshot protection'
  sleep .5
  diagnostic_xml "$RUNNER_TEMP/ax-diagnostics/$key-restored.xml"
  after="$(python3 favorite_ax_ocr.py bounds "$RUNNER_TEMP/ax-diagnostics/$key-restored.xml" "$label")"
  test "$after" = "$bounds"
  diagnostic_flag secure
  test -n "$coords" || { echo "QA_FAVORITE_LINK_NOT_VISUALLY_VERIFIED $label"; return 1; }
  read -r x y <<<"$coords"
  adb -s "$serial" shell input tap "$x" "$y"
  # Original caller's exact genuine link request marker assertion remains mandatory.
}
