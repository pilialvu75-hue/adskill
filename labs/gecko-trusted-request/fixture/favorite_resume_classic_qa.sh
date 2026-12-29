# Sourced only by the disposable Classic WebView closed-TLS favorite leg.
open_classic_favorite() {
  tap 'Browser menu'
  tap 'Preferiti'
  tap "$1"
  tap "$2"
}
classic_xml() {
  adb -s "$serial" shell uiautomator dump /sdcard/classic-favorite.xml >/dev/null
  adb -s "$serial" exec-out cat /sdcard/classic-favorite.xml > "$d/classic-favorite.xml"
}
no_bar_star() {
  classic_xml
  ! grep -Eq 'content-desc="(Add to favorites|Edit favorite|Add site to favorites|Edit site favorite)"' "$d/classic-favorite.xml"
}
check_star() {
  for i in {1..15}; do
    classic_xml
    if grep -Fq 'content-desc="Edit favorite"' "$d/classic-favorite.xml"; then break; fi
    sleep .5
  done
  python3 - "$d/classic-favorite.xml" <<'PY_UI'
import re,sys,xml.etree.ElementTree as ET
nodes=list(ET.parse(sys.argv[1]).iter("node"))
def unique(desc):
    a=[n for n in nodes if n.get("content-desc")==desc]
    assert len(a)==1,(desc,len(a))
    return a[0]
def rect(n): return tuple(map(int,re.findall(r"\d+",n.attrib["bounds"])))
home,info,address,star,menu = [rect(unique(x)) for x in
    ("Home","Site information","Search or enter an address","Edit favorite","Browser menu")]
assert home[2]<=info[0] and info[2]<=address[0] and address[2]<=star[0] and star[2]<=menu[0],(home,info,address,star,menu)
assert star[2]-star[0]>=72 and star[3]-star[1]>=72 and address[2]-address[0]>=144
assert not any(n.get("content-desc")=="Clear address" for n in nodes)
PY_UI
  tap 'Edit favorite'
  classic_xml
  grep -Fq 'Dotted fixture' "$d/classic-favorite.xml"
  tap 'Cancel'
}
# Exact page star requires the ordinary WebView visible and finished callbacks
# to agree with the current address and native progress. A site-only star is
# not enough to leave the page in this resume qualification.
wait_classic_dotted_ready() {
  local chapter="$1"
  for i in {1..15}; do
    classic_xml
    if python3 - "$d/classic-favorite.xml" "$chapter" <<'PY_READY'
import sys, xml.etree.ElementTree as ET
expected='https://manhuaplus.com/manga/dotted-reading-fixture/chapter-'+sys.argv[2]+'/'
nodes=list(ET.parse(sys.argv[1]).iter('node'))
assert any(n.get('content-desc')=='Search or enter an address' and n.get('text')==expected
           and n.get('focused')!='true' for n in nodes)
assert sum(n.get('content-desc')=='Edit favorite' for n in nodes)==1
assert not any(n.get('content-desc')=='Page loading' or n.get('resource-id')=='android:id/message' for n in nodes)
PY_READY
    then echo "QA_CLASSIC_DOTTED_READY chapter=$chapter"; return 0; fi
    sleep .5
  done
  echo "Missing fully settled exact chapter star: $chapter"; return 1
}
# The rooted, isolated test guest was seeded with this exact synthetic row.
# Check only its enabled flag and local resume value at each fully committed
# chapter. No real user database, page text or unrelated preferences are read.
wait_classic_dotted_saved() {
  local chapter="$1" id
  id="$(python3 - "$d/saved_links.db" <<'PY_ID'
import sqlite3,sys
with sqlite3.connect(sys.argv[1]) as db:
    rows=db.execute("SELECT id FROM bookmarks WHERE url=?",('https://manhuaplus.com/manga/dotted-reading-fixture/chapter-540.6/',)).fetchall()
assert len(rows)==1 and rows[0][0]>0
print(rows[0][0])
PY_ID
)"
  for i in {1..15}; do
    if adb -s "$serial" exec-out cat "$dir/shared_prefs/selected_favorite_resume_v1.xml" 2>/dev/null |
       python3 -c 'import sys,xml.etree.ElementTree as ET
id,chapter=sys.argv[1:]
try: root=ET.parse(sys.stdin).getroot()
except ET.ParseError: sys.exit(1)
opt=root.find("boolean[@name=\"opt_"+id+"\"]")
saved=root.find("string[@name=\"resume_"+id+"\"]")
expected="https://manhuaplus.com/manga/dotted-reading-fixture/chapter-"+chapter+"/"
assert opt is not None and opt.get("value")=="true"
assert (saved is None if chapter=="540.6" else saved is not None and saved.text==expected)' "$id" "$chapter" 2>/dev/null; then
      echo "QA_CLASSIC_DOTTED_SAVED chapter=$chapter"; return 0
    fi
    sleep .5
  done
  echo "Missing persisted synthetic reading point at fully settled chapter=$chapter"
  if [[ "${QA_CLASSIC_FLOW_DIAG:-0}" == 1 ]]; then
    # Fixed local enums only, no timestamps, URLs, history, IDs or page text.
    adb -s "$serial" logcat -d -v raw -s AdsQaFavorite:I '*:S' |
      grep -Ex '(REQUEST_NO_LEASE|INITIAL_REQUEST|REQUEST_NOT_ORDINARY|REQUEST_PAUSED|REQUEST_FAILED_FRAME|REQUEST_NO_VISIBLE_PAGE|REQUEST_VIEW_URL_MISMATCH|REQUEST_FLOW_NOT_CURRENT|REQUEST_NEXT_ACCEPTED|REQUEST_NEXT_DENIED|REQUEST_NO_GESTURE|COMMIT_PROTECTED|COMMIT_WAITING|COMMIT_DENIED|COMMIT_ACCEPTED|HISTORY_MISMATCH|START_MISMATCH|LEASE_OPEN_PRESENT|LEASE_OPEN_ABSENT|LEASE_DEACTIVATE|LEASE_PAUSE|LEASE_MAINFRAME_ERROR|PENDING_AUTO|PENDING_MANUAL|STORE_ADVANCE_ACCEPTED|STORE_ADVANCE_DENIED)' |
      tail -80 || true
  fi
  return 1
}
source ./favorite_menu_fallback_qa.sh
no_bar_star
open_classic_favorite 'Dotted fixture' 'Attiva ripresa per questo preferito'
tap 'Open in protected browser'
wait_count BOOK_DOTTED_FIRST 1
sleep 2
check_star
wait_classic_dotted_saved 540.6
tap 'Search or enter an address'
classic_xml
grep -Fq 'content-desc="Clear address"' "$d/classic-favorite.xml"
! grep -Eq 'content-desc="(Add to favorites|Edit favorite|Add site to favorites|Edit site favorite)"' "$d/classic-favorite.xml"
adb -s "$serial" shell input keyevent KEYCODE_BACK
check_star
tap 'Read chapter 541'
wait_count BOOK_DOTTED_WHOLE 1
wait_classic_dotted_ready 541
wait_classic_dotted_saved 541
tap 'Read chapter 541.6'
wait_count BOOK_DOTTED_PART 1
wait_classic_dotted_ready 541.6
wait_classic_dotted_saved 541.6
check_star
tap 'Continue to chapter 542'
wait_count BOOK_DOTTED_JUMP 1
wait_count BOOK_DOTTED_CONTROLS_READY 1
wait_classic_dotted_ready 542
wait_classic_dotted_saved 542
open_classic_favorite 'Dotted fixture' 'Open in protected browser'
wait_count BOOK_DOTTED_JUMP 2
wait_count BOOK_DOTTED_CONTROLS_READY 2
test "$(count BOOK_DOTTED_FIRST)" = 1
sleep 2
tap 'Query chapter'
wait_count BOOK_DOTTED_QUERY 1
open_classic_favorite 'Dotted fixture' 'Open in protected browser'
wait_count BOOK_DOTTED_JUMP 3
wait_count BOOK_DOTTED_CONTROLS_READY 3
sleep 2
tap 'Redirecting chapter'
wait_count BOOK_DOTTED_REDIRECT 1
open_classic_favorite 'Dotted fixture' 'Open in protected browser'
wait_count BOOK_DOTTED_JUMP 4
sleep 2
tap 'Home'
no_bar_star
tap 'Dotted fixture'
wait_count BOOK_DOTTED_JUMP 5
test "$(count BOOK_DOTTED_FIRST)" = 1
open_classic_favorite 'Unchecked fixture' 'Open in protected browser'
wait_count BOOK_UNCHECKED_FIRST 1
tap 'Unchecked next chapter'
wait_count BOOK_UNCHECKED_SECOND 1
open_classic_favorite 'Unchecked fixture' 'Open in protected browser'
wait_count BOOK_UNCHECKED_FIRST 2
echo 'PASS: Classic at 360dp native address-bar star, old exact and same-series bookmark, focus exchanges star for X; normal list and Home openings resume 542, query/redirect ignored, non-opt-in remains original.' | tee -a "$GITHUB_STEP_SUMMARY"

# Same direct jump on the genuine Classic browser, followed by closure and restart.
open_classic_favorite 'Whole fixture' 'Attiva ripresa per questo preferito'
tap 'Open in protected browser'
wait_count BOOK_WHOLE_FIRST 1
sleep 2
tap 'Jump whole to chapter 542'
wait_count BOOK_WHOLE_JUMP 1
sleep 2
# Closing the tab must not discard the persisted progress.
tap 'Browser menu'
tap 'Schede'
tap 'Chiudi scheda'
wait_activity ProtectedBrowserActivity
open_classic_favorite 'Whole fixture' 'Open in protected browser'
wait_count BOOK_WHOLE_JUMP 2
test "$(count BOOK_WHOLE_FIRST)" = 1
sleep 2
# A fresh process must restore the exact favorite; no manual save and no history.
adb -s "$serial" shell am force-stop "$app"
adb -s "$serial" shell am start -W -a android.intent.action.MAIN -c android.intent.category.LAUNCHER -n "$app/dev.aivexus.adskill.MainActivity"
wait_activity ProtectedBrowserActivity
open_classic_favorite 'Whole fixture' 'Open in protected browser'
wait_count BOOK_WHOLE_JUMP 3
test "$(count BOOK_WHOLE_FIRST)" = 1
echo 'PASS: deliberate whole chapter 540 -> 542 persists through tab closure and cold app restart.' | tee -a "$GITHUB_STEP_SUMMARY"

open_anchored_favorite() { open_classic_favorite "$@"; }
source ./favorite_resume_anchored_qa.sh
