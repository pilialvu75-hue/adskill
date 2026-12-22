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
# Deliberate query-bearing pages, redirected pages and an unrelated series
# never replace the explicitly anchored favorite.
sleep 2
tap 'Query anchored chapter'
wait_count BOOK_ANCHOR_QUERY 1
open_anchored_favorite 'Origin fixture' 'Open in protected browser'
wait_count BOOK_ANCHOR_SECOND 4
sleep 2
tap 'Redirect anchored chapter'
wait_count BOOK_ANCHOR_REDIRECT 1
open_anchored_favorite 'Origin fixture' 'Open in protected browser'
wait_count BOOK_ANCHOR_SECOND 5
sleep 2
tap 'Other anchored title'
wait_count BOOK_ANCHOR_OTHER 1
sleep 2
tap 'Next other anchored chapter'
wait_count BOOK_ANCHOR_OTHER_NEXT 1
sleep 2
open_anchored_favorite 'Origin fixture' 'Open in protected browser'
wait_count BOOK_ANCHOR_SECOND 6
# Reset the opt-in switch: even the former anchored point is no longer resumed.
open_anchored_favorite 'Origin fixture' 'Ripresa attiva per questo preferito'
tap 'Open in protected browser'
wait_count BOOK_ORIGIN_ROOT 3
echo 'PASS: root favorite acquires series only from an explicitly saved chapter, later resume advances; query, redirect, other series and disabled opt-in do not move it.' | tee -a "$GITHUB_STEP_SUMMARY"
