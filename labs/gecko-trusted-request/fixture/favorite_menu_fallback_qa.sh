# Only closed TLS, no real Gemini/account. The actual native overflow control and
# site confirmation must work before the main document completes, without
# qualifying a toolbar star or a reading-progress authorization.
fallback_xml() {
  adb -s "$serial" shell uiautomator dump /sdcard/favorite-menu.xml >/dev/null
  adb -s "$serial" exec-out cat /sdcard/favorite-menu.xml > "$d/favorite-menu.xml"
}
fallback_message() {
  fallback_xml
  python3 - "$d/favorite-menu.xml" <<'PY_UI'
import sys, xml.etree.ElementTree as ET
nodes=list(ET.parse(sys.argv[1]).iter('node'))
message=[n.get('text','') for n in nodes if n.get('resource-id') == 'android:id/message']
assert len(message)==1, message
assert message[0].split()[0] == 'https://www.iana.org/', message
assert "Save only the site's home address" in message[0], message
assert 'favorite-wait' not in message[0] and 'qa=synthetic' not in message[0], message
PY_UI
}
wait_spinner() {
  local expected="$1"
  for i in {1..15}; do
    fallback_xml
    if grep -Fq 'content-desc="Page loading"' "$d/favorite-menu.xml"; then
      [[ "$expected" == yes ]] && return 0
    else
      [[ "$expected" == no ]] && return 0
    fi
    sleep .5
  done
  echo "Missing expected spinner state: $expected"
  grep -E '^FAVORITE_(MAIN|READY|LOAD|HELD|RELEASED|ERROR)' "$d/pixels.log" || true
  return 1
}
favorite_tabs() {
  if [[ "${QA_FAVORITE_ENGINE:-gecko}" == classic ]]; then tap "Tabs ($1/8)"
  else tap 'Choose tab'; fi
}
favorite_card() {
  local label
  fallback_xml
  label="$(python3 - "$d/favorite-menu.xml" "$1" <<'PY_CARD'
import sys, xml.etree.ElementTree as ET
items=[n.get('content-desc','') for n in ET.parse(sys.argv[1]).iter('node')
       if n.get('content-desc','').startswith('Apri scheda '+sys.argv[2]+':')]
assert len(items)==1, items
print(items[0])
PY_CARD
)"
  tap "$label"
}
# Unsaved settled query is a site-only action, never an exact query/page star.
go 'favorite-query?qa=synthetic' www.iana.org
wait_marker FAVORITE_QUERY_PAGE
tap 'Add site to favorites'
fallback_message
tap 'Cancel'
wait_spinner no
# Keep the explicit origin confirmation open while the synthetic page changes.
query_before="$(count FAVORITE_QUERY_PAGE)"
go 'favorite-lease?qa=synthetic' www.iana.org
wait_marker FAVORITE_LEASE_GATE
tap 'Add site to favorites'
fallback_message
touch "$d/favorite-lease-release"
wait_count FAVORITE_QUERY_PAGE "$((query_before+1))"
tap 'Save site'
# The stale confirmation must not create even the clean site row.
tap 'Add site to favorites'
fallback_message
tap 'Cancel'

go favorite-wait www.iana.org
wait_marker FAVORITE_HELD
test "$(count FAVORITE_LOAD_READY)" = 0
test "$(count FAVORITE_RELEASED)" = 0
if [[ "${QA_FAVORITE_ENGINE:-gecko}" != classic ]]; then
  wait_spinner yes
  no_bar_star
else
  # The WebView may already have a visible top-level commit while its script
  # resource is held. Only the exact page star is forbidden until full proof.
  fallback_xml
  ! grep -Eq 'content-desc="(Add to favorites|Edit favorite)"' "$d/favorite-menu.xml"
fi
tap 'Browser menu'
tap 'Add to favorites'
fallback_message
test "$(count FAVORITE_LOAD_READY)" = 0
tap 'Save site'
test "$(count FAVORITE_RELEASED)" = 0
favorite_tabs 1
tap 'Aggiungi una scheda'
wait_spinner no
if [[ "${QA_FAVORITE_ENGINE:-gecko}" == classic ]]; then
  # Classic pause may defer content execution. Re-select while still held.
  favorite_tabs 2
  favorite_card 1
  touch "$d/favorite-release"
  wait_marker FAVORITE_LOAD_READY
else
  # Gecko native proof must recover after real document completion in background.
  touch "$d/favorite-release"
  wait_marker FAVORITE_LOAD_READY
  sleep 3
  favorite_tabs 2
  favorite_card 1
  tap 'Edit favorite'
  tap 'Cancel'
  wait_spinner no
  # Revisit the now-proved tab; a new tab must neither inherit proof nor reload.
  favorite_tabs 2
  favorite_card 2
  no_bar_star
  wait_spinner no
  favorite_tabs 2
  favorite_card 1
  tap 'Edit favorite'
  tap 'Cancel'
  # The dialog returns before Android necessarily restores the browser window.
  # Observe the actual native foreground window, page marker, exact page star,
  # and absent loading indicator before delivering a single deliberate gesture.
  # A failure to return to this state remains a failure; no retry of the swipe.
  favorite_ui_ready=0
  for i in {1..15}; do
    fallback_xml
    if grep -Fq 'content-desc="Edit favorite"' "$d/favorite-menu.xml" &&
       ! grep -Fq 'content-desc="Page loading"' "$d/favorite-menu.xml" &&
       ! grep -Fq 'resource-id="android:id/message"' "$d/favorite-menu.xml" &&
       [[ "$(count FAVORITE_LOAD_READY)" == 1 ]]; then
      favorite_ui_ready=1
      break
    fi
    sleep .5
  done
  if [[ "$favorite_ui_ready" != 1 ]]; then
    echo 'Browser did not regain a settled native favorite UI after dialog'
    return 1
  fi
  # Same stabilization as the independent integrated-gestures 90dp fixture.
  sleep 2
  # Reuse the runner's tested full dumpsys-window plus topResumedActivity
  # collector (two stable samples, fail closed on ANR or missing evidence).
  focus_ready gecko favorite-revisit-before-pull
  test "$(count FAVORITE_LOADING_PAGE)" = 1
  swipe 355 375 355 510
  wait_count FAVORITE_LOAD_READY 2
  test "$(count FAVORITE_LOADING_PAGE)" = 2
fi
wait_marker FAVORITE_RELEASED
wait_spinner no
favorite_tabs 2
tap 'Chiudi scheda 2'
if [[ "${QA_FAVORITE_ENGINE:-gecko}" != classic ]]; then tap 'Torna al browser'; fi
test "$(count FAVORITE_HOLD_EXPIRED)" = 0
# Verify the actual saved native list entry and reopen at the clean origin.
tap 'Browser menu'
if [[ "${QA_FAVORITE_ENGINE:-gecko}" == classic ]]; then
  tap 'Preferiti'
else
  tap 'Bookmarks'
fi
tap 'https://www.iana.org/'
tap 'Open in protected browser'
wait_marker FAVORITE_ROOT
# A real top-level document becomes interactive while its image resource stays
# outstanding. Site-only star must be available without page/grant readiness.
go 'favorite-ready-wait?qa=synthetic' www.iana.org
wait_marker FAVORITE_READY_IMAGE_HELD
wait_marker FAVORITE_READY_DOM
test "$(count FAVORITE_READY_IMAGE_RELEASED)" = 0
test "$(count FAVORITE_READY_LOAD)" = 0
tap 'Edit site favorite'
tap 'Cancel'
wait_spinner no
fallback_xml
! grep -Eq 'content-desc="(Add to favorites|Edit favorite)"' "$d/favorite-menu.xml"
if [[ "${QA_FAVORITE_ENGINE:-gecko}" != classic ]]; then
  # History update must remain the same browser-owned top-level document;
  # old full-page proof is not promoted, clean site-only reproof is sufficient.
  tap 'Change site route'
  wait_marker FAVORITE_READY_SPA
  tap 'Edit site favorite'
  tap 'Cancel'
  fallback_xml
  ! grep -Eq 'content-desc="(Add to favorites|Edit favorite)"' "$d/favorite-menu.xml"
fi
test "$(count FAVORITE_READY_LOAD)" = 0
touch "$d/favorite-ready-release"
wait_marker FAVORITE_READY_IMAGE_RELEASED
wait_marker FAVORITE_READY_LOAD
wait_spinner no
# A query-bearing page remains ineligible for the exact page star/reading save.
# The site-only star edits the existing canonical origin, not the current query.
go 'favorite-query?qa=synthetic' www.iana.org
wait_marker FAVORITE_QUERY_PAGE
tap 'Edit site favorite'
tap 'Cancel'
fallback_xml
! grep -Eq 'content-desc="(Add to favorites|Edit favorite)"' "$d/favorite-menu.xml"
tap 'Browser menu'
tap 'Add to favorites'
fallback_message
tap 'Cancel'
go 'account/?token=synthetic' www.iana.org
wait_marker FAVORITE_AUTH_PAGE
wait_spinner no
no_bar_star
tap 'Browser menu'
fallback_xml
! grep -Eq 'text="(Add to favorites|☆ Bookmark this page|★ Page bookmarked)' "$d/favorite-menu.xml"
adb -s "$serial" shell input keyevent KEYCODE_BACK
tap 'Home'
no_bar_star
# On home, the manual action is absent too.
tap 'Browser menu'
fallback_xml
! grep -Fq 'text="Add to favorites"' "$d/favorite-menu.xml"
adb -s "$serial" shell input keyevent KEYCODE_BACK
# Main-frame response itself has not committed; unlike the interactive image
# fixture, neither star nor ready state may appear. Switch back while pending.
echo 'QA_FAVORITE_STAGE main-headers-held initial'
go favorite-main-held www.iana.org
wait_marker FAVORITE_MAIN_HELD
test "$(count FAVORITE_MAIN_RESPONSE_READY)" = 0
test "$(count FAVORITE_MAIN_EXPIRED)" = 0
wait_spinner yes
no_bar_star
echo 'QA_FAVORITE_STAGE main-headers-held switch-away'
favorite_tabs 1
tap 'Aggiungi una scheda'
wait_spinner no
echo 'QA_FAVORITE_STAGE main-headers-held reselect'
favorite_tabs 2
if [[ "${QA_FAVORITE_ENGINE:-gecko}" != classic ]]; then
  fallback_xml
  held_new_tab="$(python3 - "$d/favorite-menu.xml" <<'PY_TAB'
import re,sys,xml.etree.ElementTree as ET
cards=[re.fullmatch(r'Apri scheda (\d+): (.*)', n.get('content-desc',''))
       for n in ET.parse(sys.argv[1]).iter('node')]
cards=[m for m in cards if m]
assert len(cards)==2 and len({m[1] for m in cards})==2
active=[m for m in cards if m[2].endswith(', scheda attiva')]
assert len(active)==1 and active[0][1]!='1' and any(m[1]=='1' for m in cards)
print(active[0][1])
PY_TAB
)"
fi
favorite_card 1
test "$(count FAVORITE_MAIN_RESPONSE_READY)" = 0
test "$(count FAVORITE_MAIN_EXPIRED)" = 0
wait_spinner yes
no_bar_star
echo 'QA_FAVORITE_STAGE main-headers-held cancel-home'
tap 'Home'
wait_spinner no
test "$(count FAVORITE_MAIN_RESPONSE_READY)" = 0
test "$(count FAVORITE_MAIN_EXPIRED)" = 0
touch "$d/favorite-main-release"
no_bar_star
favorite_tabs 2
if [[ "${QA_FAVORITE_ENGINE:-gecko}" == classic ]]; then
  tap 'Chiudi scheda 2'
else
  fallback_xml
  # Gecko IDs are stable, not renumbered after closing the earlier second tab.
  close_label="$(python3 - "$d/favorite-menu.xml" "$held_new_tab" <<'PY_CLOSE'
import re,sys,xml.etree.ElementTree as ET
nodes=list(ET.parse(sys.argv[1]).iter('node'))
cards=[re.fullmatch(r'Apri scheda (\d+): (.*)',n.get('content-desc','')) for n in nodes]
cards=[m for m in cards if m]
assert len(cards)==2 and {m[1] for m in cards}=={'1',sys.argv[2]}
active=[m for m in cards if m[2].endswith(', scheda attiva')]
assert len(active)==1 and active[0][1]=='1'
label='Chiudi scheda '+sys.argv[2]
assert sum(n.get('content-desc')==label for n in nodes)==1
print(label)
PY_CLOSE
)"
  tap "$close_label"
  tap 'Torna al browser'
fi
# Controlled main-frame HTTP error also terminates the native indicator.
go favorite-error www.iana.org
wait_marker FAVORITE_ERROR
wait_spinner no
# A native main-frame network failure may show an error document, but it
# must not reacquire site-only readiness.
go favorite-network-error www.iana.org
wait_marker FAVORITE_NETWORK_ERROR
# Require observable terminal error content, not merely an absent spinner.
error_visible=0
for i in {1..15}; do
  fallback_xml
  if grep -Eqi 'Connessione al sito non riuscita|The connection was reset|Web page not available|net::ERR_EMPTY_RESPONSE|net::ERR_CONNECTION_RESET|Unable to connect|Problem loading' "$d/favorite-menu.xml"; then
    error_visible=1; break
  fi
  sleep .5
done
test "$error_visible" = 1
wait_spinner no
no_bar_star
tap 'Home'
no_bar_star
echo 'PASS: explicit site-only favorites, held loading and cancellation, tab isolation, Gecko background proof recovery/revisit/pull and error guards.' | tee -a "$GITHUB_STEP_SUMMARY"
