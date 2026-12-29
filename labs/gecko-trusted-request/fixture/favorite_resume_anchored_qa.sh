# This root bookmark lacks a chapter anchor until a manual save. Merely
# observing navigation must not pick a series, even with its own switch on.
open_anchored_favorite 'Origin fixture' 'Attiva ripresa per questo preferito'
tap 'Open in protected browser'
wait_count BOOK_ORIGIN_ROOT 1
sleep 2
tap 'Open anchored chapter 540'
wait_count BOOK_ANCHOR_FIRST 1
sleep 2
tap 'Next anchored chapter'
wait_count BOOK_ANCHOR_SECOND 1
sleep 2
open_anchored_favorite 'Origin fixture' 'Open in protected browser'
wait_count BOOK_ORIGIN_ROOT 2
# Now explicitly save chapter 540. A fresh reopening is the only anchor acquisition.
sleep 2
tap 'Open anchored chapter 540'
wait_count BOOK_ANCHOR_FIRST 2
sleep 2
tap 'Browser menu'
tap 'Salva questo punto'
open_anchored_favorite 'Origin fixture' 'Open in protected browser'
wait_count BOOK_ANCHOR_FIRST 3
sleep 2
tap 'Next anchored chapter'
wait_count BOOK_ANCHOR_SECOND 2
sleep 2
open_anchored_favorite 'Origin fixture' 'Open in protected browser'
wait_count BOOK_ANCHOR_SECOND 3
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
wait_count BOOK_ANCHOR_SECOND 4
# Deliberate query-bearing pages, redirected pages and an unrelated series
# never replace the explicitly anchored favorite.
sleep 2
tap 'Query anchored chapter'
wait_count BOOK_ANCHOR_QUERY 1
open_anchored_favorite 'Origin fixture' 'Open in protected browser'
wait_count BOOK_ANCHOR_SECOND 5
sleep 2
tap 'Redirect anchored chapter'
wait_count BOOK_ANCHOR_REDIRECT 1
open_anchored_favorite 'Origin fixture' 'Open in protected browser'
wait_count BOOK_ANCHOR_SECOND 6
sleep 2
tap 'Other anchored title'
wait_count BOOK_ANCHOR_OTHER 1
sleep 2
tap 'Next other anchored chapter'
wait_count BOOK_ANCHOR_OTHER_NEXT 1
sleep 2
open_anchored_favorite 'Origin fixture' 'Open in protected browser'
wait_count BOOK_ANCHOR_SECOND 7
# Reset the opt-in switch: even the former anchored point is no longer resumed.
open_anchored_favorite 'Origin fixture' 'Ripresa attiva per questo preferito'
tap 'Open in protected browser'
wait_count BOOK_ORIGIN_ROOT 3
echo 'PASS: root favorite acquires series only from an explicitly saved chapter, 540 -> 542 survives a cold app restart; query, redirect, other series and disabled opt-in do not move it.' | tee -a "$GITHUB_STEP_SUMMARY"

# The same root favorite must also accept the already supported split chapter
# grammar, without acquiring any anchor before the owner's explicit save.
open_anchored_favorite 'Origin fixture' 'Attiva ripresa per questo preferito'
tap 'Open in protected browser'
wait_count BOOK_ORIGIN_ROOT 4
sleep 2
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
