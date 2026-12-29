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
  echo "Missing expected spinner state: $expected"; return 1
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
wait_spinner yes
no_bar_star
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
  wait_spinner yes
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
  test "$(count FAVORITE_LOADING_PAGE)" = 1
  swipe 270 375 270 510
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
# Real cancellation while new page is held; Home must immediately hide the indicator.
held_before="$(count FAVORITE_HELD)"
rm -f "$d/favorite-release"
go favorite-wait www.iana.org
wait_count FAVORITE_HELD "$((held_before+1))"
wait_spinner yes
tap 'Home'
wait_spinner no
touch "$d/favorite-release"
no_bar_star
# Controlled main-frame HTTP error also terminates the native indicator.
go favorite-error www.iana.org
wait_marker FAVORITE_ERROR
wait_spinner no
tap 'Home'
no_bar_star
echo 'PASS: explicit site-only favorites, held loading and cancellation, tab isolation, Gecko background proof recovery/revisit/pull and error guards.' | tee -a "$GITHUB_STEP_SUMMARY"
