favorite_scope_count() {
  adb -s "$serial" logcat -d -s FavoriteMethod:D | awk -v marker="$1" 'index($0,marker){n++} END{print n+0}'
}
# Wait only for real Gecko's new active-scope receipt, never assume timing or grant.
wait_new_favorite_scope() {
  [[ "${QA_FAVORITE_ENGINE:-gecko}" == gecko ]] || return 0
  local before="$1"
  for i in {1..15}; do
    if [[ "$(favorite_scope_count EXACT_SCOPE_ARMED)" -gt "$before" ]]; then return 0; fi
    sleep 1
  done
  echo 'Missing new exact favorite method scope (Gecko)' >&2
  return 1
}
# A newly consented root favorite may seed a recognized title only from a deliberate
# verified chapter navigation, then it remains bounded to that exact title.
root_arms="$(favorite_scope_count EXACT_SCOPE_ARMED)"
open_anchored_favorite 'Origin fixture' 'Attiva ripresa per questo preferito'
tap 'Open in protected browser'
wait_count BOOK_ORIGIN_ROOT 1
wait_new_favorite_scope "$root_arms"
sleep 2
tap 'Open anchored chapter 540'
wait_count BOOK_ANCHOR_FIRST 1
sleep 2
tap 'Next anchored chapter'
wait_count BOOK_ANCHOR_SECOND 1
sleep 2
open_anchored_favorite 'Origin fixture' 'Open in protected browser'
wait_count BOOK_ANCHOR_SECOND 2
test "$(count BOOK_ORIGIN_ROOT)" = 1
# Reset keeps consent but discards the point, and the explicit manual save remains available.
open_anchored_favorite 'Origin fixture' 'Azzera avanzamento'
tap 'Origin fixture'
tap 'Open in protected browser'
wait_count BOOK_ORIGIN_ROOT 2
sleep 4
tap 'Open anchored chapter 540'
wait_count BOOK_ANCHOR_FIRST 2
sleep 2
tap 'Browser menu'
tap 'Salva questo punto'
open_anchored_favorite 'Origin fixture' 'Open in protected browser'
wait_count BOOK_ANCHOR_FIRST 3
sleep 2
tap 'Next anchored chapter'
wait_count BOOK_ANCHOR_SECOND 3
sleep 2
open_anchored_favorite 'Origin fixture' 'Open in protected browser'
wait_count BOOK_ANCHOR_SECOND 4
test "$(count BOOK_ORIGIN_ROOT)" = 2
# Reopen after a real process restart; no new manual save or history.
adb -s "$serial" shell am force-stop "$app"
adb -s "$serial" shell am start -W -a android.intent.action.MAIN -c android.intent.category.LAUNCHER -n "$app/dev.aivexus.adskill.MainActivity"
if [[ "${QA_FAVORITE_ENGINE:-gecko}" == classic ]]; then
  wait_activity ProtectedBrowserActivity
else
  wait_activity EverydayBrowser
fi
open_anchored_favorite 'Origin fixture' 'Open in protected browser'
wait_count BOOK_ANCHOR_SECOND 5
# Deliberate query-bearing pages, redirected pages and an unrelated series
# never replace the explicitly anchored favorite.
sleep 2
tap 'Query anchored chapter'
wait_count BOOK_ANCHOR_QUERY 1
open_anchored_favorite 'Origin fixture' 'Open in protected browser'
wait_count BOOK_ANCHOR_SECOND 6
sleep 2
tap 'Redirect anchored chapter'
wait_count BOOK_ANCHOR_REDIRECT 1
open_anchored_favorite 'Origin fixture' 'Open in protected browser'
wait_count BOOK_ANCHOR_SECOND 7
sleep 2
tap 'Other anchored title'
wait_count BOOK_ANCHOR_OTHER 1
sleep 2
tap 'Next other anchored chapter'
wait_count BOOK_ANCHOR_OTHER_NEXT 1
sleep 2
open_anchored_favorite 'Origin fixture' 'Open in protected browser'
wait_count BOOK_ANCHOR_SECOND 8
# Reset the opt-in switch: even the former anchored point is no longer resumed.
open_anchored_favorite 'Origin fixture' 'Ripresa attiva per questo preferito'
tap 'Open in protected browser'
wait_count BOOK_ORIGIN_ROOT 3
echo 'PASS: newly consented root favorite acquires exact title from verified deliberate chapter; manual save/reset remain available, cold restart and query/redirect/other title/disabled guards preserved.' | tee -a "$GITHUB_STEP_SUMMARY"

# Newly consented root also supports exact split chapter grammar with verified method;
# the explicit manual save remains available.
open_anchored_favorite 'Origin fixture' 'Attiva ripresa per questo preferito'
tap 'Open in protected browser'
wait_count BOOK_ORIGIN_ROOT 4
sleep 4
tap 'Open split anchor chapter'
wait_count BOOK_SPLIT_ANCHOR_FIRST 1
sleep 2
tap 'Browser menu'
if ! tap 'Salva questo punto'; then
  echo 'REGRESSION: root favorite loses its deliberate reading lease on supported chapter-540.6; cannot save this point.' | tee -a "$GITHUB_STEP_SUMMARY"
  return 1
fi
open_anchored_favorite 'Origin fixture' 'Open in protected browser'
wait_count BOOK_SPLIT_ANCHOR_FIRST 2
sleep 2
tap 'Next split whole chapter'
wait_count BOOK_SPLIT_ANCHOR_WHOLE 1
sleep 2
tap 'Read split chapter part'
wait_count BOOK_SPLIT_ANCHOR_PART 1
sleep 2
tap 'Finish split chapter'
wait_count BOOK_SPLIT_ANCHOR_LAST 1
sleep 2
open_anchored_favorite 'Origin fixture' 'Open in protected browser'
wait_count BOOK_SPLIT_ANCHOR_LAST 2
adb -s "$serial" shell am force-stop "$app"
adb -s "$serial" shell am start -W -a android.intent.action.MAIN -c android.intent.category.LAUNCHER -n "$app/dev.aivexus.adskill.MainActivity"
if [[ "${QA_FAVORITE_ENGINE:-gecko}" == classic ]]; then
  wait_activity ProtectedBrowserActivity
else
  wait_activity EverydayBrowser
fi
open_anchored_favorite 'Origin fixture' 'Open in protected browser'
wait_count BOOK_SPLIT_ANCHOR_LAST 3
test "$(count BOOK_ORIGIN_ROOT)" = 4
test "$(count BOOK_SPLIT_ANCHOR_FIRST)" = 2
test "$(count BOOK_SPLIT_ANCHOR_WHOLE)" = 1
test "$(count BOOK_SPLIT_ANCHOR_PART)" = 1
echo 'PASS: exact root favorite split anchor via deliberate save, 540.6 -> 541 -> 541.6 -> 542, persisted after cold process restart.' | tee -a "$GITHUB_STEP_SUMMARY"

# Publisher adjacent split numbering is 542.1 then 542.6, not consecutive part integers.
open_anchored_favorite 'Split pair fixture' 'Attiva ripresa per questo preferito'
tap 'Open in protected browser'
wait_count BOOK_PAIR_FIRST 1
sleep 2
tap 'Read next split part'
wait_count BOOK_PAIR_SECOND 1
sleep 2
open_anchored_favorite 'Split pair fixture' 'Open in protected browser'
wait_count BOOK_PAIR_SECOND 2
test "$(count BOOK_PAIR_FIRST)" = 1
sleep 2
tap 'Read next split chapter'
wait_count BOOK_PAIR_NEXT 1
sleep 2
adb -s "$serial" shell am force-stop "$app"
adb -s "$serial" shell am start -W -a android.intent.action.MAIN -c android.intent.category.LAUNCHER -n "$app/dev.aivexus.adskill.MainActivity"
if [[ "${QA_FAVORITE_ENGINE:-gecko}" == classic ]]; then
  wait_activity ProtectedBrowserActivity
else
  wait_activity EverydayBrowser
fi
open_anchored_favorite 'Split pair fixture' 'Open in protected browser'
wait_count BOOK_PAIR_NEXT 2
test "$(count BOOK_PAIR_FIRST)" = 1
test "$(count BOOK_PAIR_SECOND)" = 2
echo 'PASS: explicit publisher split pair 542.1 -> 542.6 -> 543.1 resumes through normal favorite and cold restart.' | tee -a "$GITHUB_STEP_SUMMARY"

# Generic sites: ordinary descriptive links across path prefixes, with local address only.
generic_arms="$(favorite_scope_count EXACT_SCOPE_ARMED)"
open_anchored_favorite 'Generic fixture' 'Attiva ripresa per questo preferito'
tap 'Open in protected browser'
wait_count BOOK_GENERIC_FIRST 1
wait_new_favorite_scope "$generic_arms"
sleep 2
tap 'Read generic next'
wait_count BOOK_GENERIC_NEXT 1
sleep 3
open_anchored_favorite 'Generic fixture' 'Open in protected browser'
wait_count BOOK_GENERIC_NEXT 2
test "$(count BOOK_GENERIC_FIRST)" = 1
sleep 4
tap 'Read generic query'
wait_count BOOK_GENERIC_QUERY 1
open_anchored_favorite 'Generic fixture' 'Open in protected browser'
wait_count BOOK_GENERIC_NEXT 3
sleep 4
tap 'Read generic redirect'
wait_count BOOK_GENERIC_REDIRECT 1
open_anchored_favorite 'Generic fixture' 'Open in protected browser'
wait_count BOOK_GENERIC_NEXT 4
sleep 4
tap 'Submit generic form'
wait_count BOOK_GENERIC_POST 1
test "$(count BOOK_GENERIC_POST_WRONG_METHOD)" = 0
open_anchored_favorite 'Generic fixture' 'Open in protected browser'
wait_count BOOK_GENERIC_NEXT 5
test "$(count BOOK_GENERIC_FIRST)" = 1
# A different same-origin favorite in a new native tab was never opted in.
# It cannot inherit the original tab's grant or overwrite its progress.
sleep 3
if [[ "${QA_FAVORITE_ENGINE:-gecko}" == gecko ]]; then unchecked_arms="$(favorite_scope_count EXACT_SCOPE_ARMED)"; fi
tap 'New tab'
open_anchored_favorite 'Generic unchecked fixture' 'Open in protected browser'
wait_count BOOK_GENERIC_UNCHECKED_FIRST 1
sleep 4
tap 'Read unchecked generic next'
wait_count BOOK_GENERIC_UNCHECKED_NEXT 1
open_anchored_favorite 'Generic unchecked fixture' 'Open in protected browser'
wait_count BOOK_GENERIC_UNCHECKED_FIRST 2
sleep 3
if [[ "${QA_FAVORITE_ENGINE:-gecko}" == gecko ]]; then test "$(favorite_scope_count EXACT_SCOPE_ARMED)" = "$unchecked_arms"; fi
open_anchored_favorite 'Generic fixture' 'Open in protected browser'
wait_count BOOK_GENERIC_NEXT 6
# Revoke the original favorite's permission/point via its own existing checkbox.
open_anchored_favorite 'Generic fixture' 'Ripresa attiva per questo preferito'
tap 'Open in protected browser'
wait_count BOOK_GENERIC_FIRST 2
echo 'PASS: consented readable page across prefixes resumes; query/redirect/POST, unchecked same-site favorite and disabled toggle preserve original or last eligible point.' | tee -a "$GITHUB_STEP_SUMMARY"

# Existing opt-in must not acquire optional permission silently; cancel preserves old point.
if [[ "${QA_FAVORITE_ENGINE:-gecko}" == gecko ]]; then
  sleep 3
  refused_arms="$(favorite_scope_count EXACT_SCOPE_ARMED)"
fi
open_anchored_favorite 'Generic legacy fixture' 'Ripresa attiva per questo preferito'
tap 'CANCEL'
tap 'Open in protected browser'
wait_count BOOK_GENERIC_LEGACY_POINT 1
sleep 4
tap 'Read legacy next'
wait_count BOOK_GENERIC_LEGACY_NEXT 1
open_anchored_favorite 'Generic legacy fixture' 'Open in protected browser'
wait_count BOOK_GENERIC_LEGACY_POINT 2
sleep 4
if [[ "${QA_FAVORITE_ENGINE:-gecko}" == gecko ]]; then test "$(favorite_scope_count EXACT_SCOPE_ARMED)" = "$refused_arms"; fi
open_anchored_favorite 'Generic legacy fixture' 'Ripresa attiva per questo preferito'
tap 'AUTHORIZE NEW RESUME'
tap 'Open in protected browser'
wait_count BOOK_GENERIC_LEGACY_POINT 3
wait_new_favorite_scope "${refused_arms:-0}"
sleep 2
tap 'Read legacy next'
wait_count BOOK_GENERIC_LEGACY_NEXT 2
sleep 3
open_anchored_favorite 'Generic legacy fixture' 'Open in protected browser'
wait_count BOOK_GENERIC_LEGACY_NEXT 3
sleep 3
if [[ "${QA_FAVORITE_ENGINE:-gecko}" == gecko ]]; then
  test "$(favorite_scope_count EXACT_SCOPE_ARMED)" -gt "$refused_arms"
  test "$(favorite_scope_count OPTIONAL_SCOPE_CLEARED)" -gt 0
fi
echo 'PASS: existing favorite retains its old point when consent is declined, explicit upgrade retains it and enables verified next point.' | tee -a "$GITHUB_STEP_SUMMARY"
