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
  ! grep -Eq 'content-desc="(Add to favorites|Edit favorite)"' "$d/classic-favorite.xml"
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
no_bar_star
open_classic_favorite 'Dotted fixture' 'Attiva ripresa per questo preferito'
tap 'Open in protected browser'
wait_count BOOK_DOTTED_FIRST 1
sleep 2
check_star
tap 'Search or enter an address'
classic_xml
grep -Fq 'content-desc="Clear address"' "$d/classic-favorite.xml"
! grep -Eq 'content-desc="(Add to favorites|Edit favorite)"' "$d/classic-favorite.xml"
adb -s "$serial" shell input keyevent KEYCODE_BACK
check_star
tap 'Read chapter 541'
wait_count BOOK_DOTTED_WHOLE 1
sleep 2
tap 'Read chapter 541.6'
wait_count BOOK_DOTTED_PART 1
sleep 2
check_star
tap 'Continue to chapter 542'
wait_count BOOK_DOTTED_JUMP 1
sleep 2
open_classic_favorite 'Dotted fixture' 'Open in protected browser'
wait_count BOOK_DOTTED_JUMP 2
test "$(count BOOK_DOTTED_FIRST)" = 1
sleep 2
tap 'Query chapter'
wait_count BOOK_DOTTED_QUERY 1
open_classic_favorite 'Dotted fixture' 'Open in protected browser'
wait_count BOOK_DOTTED_JUMP 3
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
