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
go favorite-wait www.iana.org
wait_marker FAVORITE_HELD
test "$(count FAVORITE_LOAD_READY)" = 0
test "$(count FAVORITE_RELEASED)" = 0
no_bar_star
tap 'Browser menu'
tap 'Add to favorites'
fallback_message
test "$(count FAVORITE_LOAD_READY)" = 0
tap 'Save site'
test "$(count FAVORITE_RELEASED)" = 0
touch "$d/favorite-release"
wait_marker FAVORITE_RELEASED
wait_marker FAVORITE_LOAD_READY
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
# A query-bearing page remains ineligible for the old page star/member save.
# The explicit site-only action still offers only the canonical origin.
go 'favorite-query?qa=synthetic' www.iana.org
wait_marker FAVORITE_QUERY_PAGE
no_bar_star
tap 'Browser menu'
tap 'Add to favorites'
fallback_message
tap 'Cancel'
go 'account/?token=synthetic' www.iana.org
wait_marker FAVORITE_AUTH_PAGE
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
echo 'PASS: explicit Favorites site-only fallback while native page loading; clean origin reopens, query uses only explicit clean-origin confirmation, account and Home remain excluded.' | tee -a "$GITHUB_STEP_SUMMARY"
