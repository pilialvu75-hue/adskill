# Sourced only by the disposable closed-TLS Android emulator harness.
# Exercise the new star using the real menu before opening existing favorite fixtures.
favorite_star_xml() {
  adb -s "$serial" shell uiautomator dump /sdcard/favorite-star.xml >/dev/null
  adb -s "$serial" exec-out cat /sdcard/favorite-star.xml > "$d/favorite-star.xml"
}
no_bar_star() {
  favorite_star_xml
  ! grep -Eq 'content-desc="(Add to favorites|Edit favorite|Add site to favorites|Edit site favorite)"' "$d/favorite-star.xml"
}
no_favorite_star() {
  favorite_star_xml
  grep -Fq 'text="Bookmarks"' "$d/favorite-star.xml"
  ! grep -Eq 'Bookmark this site|Site bookmarked|Bookmark this page|Page bookmarked|Add to favorites|Edit favorite' "$d/favorite-star.xml"
}
source ./favorite_menu_fallback_qa.sh
no_bar_star
tap 'Browser menu'
no_favorite_star
adb -s "$serial" shell input keyevent KEYCODE_BACK
go pull-short
wait_count SHORT_READY 1
tap 'Add to favorites'
tap 'Edit favorite'
tap 'Cancel'
tap 'Browser menu'
tap 'Site bookmarked · Edit'
tap 'Cancel'
go 'pull-short?qa=synthetic'
wait_count SHORT_READY 2
tap 'Edit site favorite'
tap 'Cancel'
favorite_star_xml
! grep -Eq 'content-desc="(Add to favorites|Edit favorite)"' "$d/favorite-star.xml"
tap 'Browser menu'
favorite_star_xml
grep -Fq 'text="Add to favorites"' "$d/favorite-star.xml"
! grep -Eq 'Bookmark this site|Site bookmarked|Bookmark this page|Page bookmarked' "$d/favorite-star.xml"
tap 'Add to favorites'
favorite_star_xml
grep -Fq 'https://www.mozilla.org/' "$d/favorite-star.xml"
tap 'Cancel'
tap 'Home'
no_bar_star
tap 'Browser menu'
no_favorite_star
adb -s "$serial" shell input keyevent KEYCODE_BACK

open_favorite() {
  tap 'Browser menu'
  tap 'Bookmarks'
  tap "$1"
  tap "$2"
}
open_favorite 'Selected fixture' 'Attiva ripresa per questo preferito'
tap 'Riprendi da dove ero'
wait_count BOOK_TRACKED_FIRST 1
sleep 2
tap 'Next fixture chapter'
wait_count BOOK_TRACKED_SECOND 1
sleep 2
tap 'Unrelated fixture page'
wait_count BOOK_UNRELATED 1
open_favorite 'Selected fixture' 'Riprendi da dove ero'
wait_count BOOK_TRACKED_SECOND 2
test "$(count BOOK_TRACKED_FIRST)" = 1
sleep 1
tap 'Other title fixture'
wait_count BOOK_WRONG_TITLE 1
tap 'Browser menu'
adb -s "$serial" shell uiautomator dump /sdcard/resume-wrong-series.xml >/dev/null
adb -s "$serial" exec-out cat /sdcard/resume-wrong-series.xml > "$d/resume-wrong-series.xml"
! grep -Fq 'Salva questo punto' "$d/resume-wrong-series.xml"
adb -s "$serial" shell input keyevent KEYCODE_BACK
open_favorite 'Selected fixture' 'Riprendi da dove ero'
wait_count BOOK_TRACKED_SECOND 3

open_favorite 'Unchecked fixture' 'Open in protected browser'
wait_count BOOK_UNCHECKED_FIRST 1
tap 'Unchecked next chapter'
wait_count BOOK_UNCHECKED_SECOND 1
open_favorite 'Unchecked fixture' 'Open in protected browser'
wait_count BOOK_UNCHECKED_FIRST 2
test "$(count BOOK_UNCHECKED_SECOND)" = 1
test "$(count BOOK_UNRELATED)" = 1
echo 'Favorite resume: opt-in, committed next chapter, unrelated path ignored, unchecked bookmark reopens original.' | tee -a "$GITHUB_STEP_SUMMARY"

open_favorite 'Manual fixture' 'Attiva ripresa per questo preferito'
tap 'Riprendi da dove ero'
wait_count BOOK_MANUAL_FIRST 1
sleep 2
tap 'Manual next fixture page'
wait_count BOOK_MANUAL_SECOND 1
sleep 2
tap 'Browser menu'
tap 'Salva questo punto'
open_favorite 'Manual fixture' 'Riprendi da dove ero'
wait_count BOOK_MANUAL_SECOND 2
open_favorite 'Manual fixture' 'Azzera avanzamento'
tap 'Manual fixture'
tap 'Riprendi da dove ero'
wait_count BOOK_MANUAL_FIRST 2
open_favorite 'Ineligible fixture' 'Attiva ripresa per questo preferito'
tap 'Ripresa attiva per questo preferito'
tap 'Annulla'
test "$(count BOOK_UNSAFE)" = 0
echo 'Favorite check state, manual point, reset, and ineligible route stayed local; auto remains verified.' | tee -a "$GITHUB_STEP_SUMMARY"

# The previous scenario ends in the still-open Bookmarks picker.
tap 'Dotted fixture'
tap 'Attiva ripresa per questo preferito'
tap 'Riprendi da dove ero'
wait_count BOOK_DOTTED_FIRST 1
sleep 2
tap 'Jump to chapter 542'
wait_count BOOK_DOTTED_JUMP 1
sleep 2
open_favorite 'Dotted fixture' 'Riprendi da dove ero'
wait_count BOOK_DOTTED_JUMP 2
test "$(count BOOK_DOTTED_FIRST)" = 1

tap 'Query chapter'
wait_count BOOK_DOTTED_QUERY 1
open_favorite 'Dotted fixture' 'Riprendi da dove ero'
wait_count BOOK_DOTTED_JUMP 3
sleep 2
tap 'Redirecting chapter'
wait_count BOOK_DOTTED_REDIRECT 1
open_favorite 'Dotted fixture' 'Riprendi da dove ero'
wait_count BOOK_DOTTED_JUMP 4
sleep 2
tap 'Far chapter'
wait_count BOOK_DOTTED_FAR 1
sleep 2
tap 'Browser menu'
tap 'Salva questo punto'
open_favorite 'Dotted fixture' 'Riprendi da dove ero'
wait_count BOOK_DOTTED_FAR 2
test "$(count BOOK_DOTTED_FIRST)" = 1
echo 'PASS: automatic 540.6 to 542 on deliberate link, query and redirect do not move progress; manual fallback for 545.' | tee -a "$GITHUB_STEP_SUMMARY"

# Reproduce the reported sequence on one opt-in favorite, with no manual save.
open_favorite 'Dotted fixture' 'Azzera avanzamento'
tap 'Dotted fixture'
tap 'Open in protected browser'
wait_count BOOK_DOTTED_FIRST 2
sleep 2
# The address-bar star resolves the old exact chapter rather than the site's root.
tap 'Edit favorite'
favorite_star_xml
grep -Fq 'Dotted fixture' "$d/favorite-star.xml"
tap 'Cancel'
tap 'Read chapter 541'
wait_count BOOK_DOTTED_WHOLE 1
sleep 2
tap 'Read chapter 541.6'
wait_count BOOK_DOTTED_PART 1
sleep 2
# Current chapter differs, but the only opted-in same-series item is still the star target.
tap 'Edit favorite'
favorite_star_xml
grep -Fq 'Dotted fixture' "$d/favorite-star.xml"
tap 'Cancel'
tap 'Continue to chapter 542'
wait_count BOOK_DOTTED_JUMP 5
sleep 2
open_favorite 'Dotted fixture' 'Open in protected browser'
wait_count BOOK_DOTTED_JUMP 6
test "$(count BOOK_DOTTED_FIRST)" = 2
test "$(count BOOK_DOTTED_WHOLE)" = 1
test "$(count BOOK_DOTTED_PART)" = 1
echo 'PASS: 540.6 -> 541 -> 541.6 -> 542 reopens at 542 without saving manually.' | tee -a "$GITHUB_STEP_SUMMARY"

tap 'Home'
tap 'Dotted fixture'
wait_count BOOK_DOTTED_JUMP 7
test "$(count BOOK_DOTTED_FIRST)" = 2
echo 'PASS: address-bar star uses the old exact saved item and unique enabled series; ordinary open and Home shortcut both resume latest chapter.' | tee -a "$GITHUB_STEP_SUMMARY"

# Whole chapter direct jump was not covered by the dotted route above.
open_favorite 'Whole fixture' 'Attiva ripresa per questo preferito'
tap 'Open in protected browser'
wait_count BOOK_WHOLE_FIRST 1
sleep 2
tap 'Jump whole to chapter 542'
wait_count BOOK_WHOLE_JUMP 1
sleep 2
# Closing the tab must not discard the persisted progress.
tap 'Choose tab'
tap 'Chiudi scheda 1'
# Wait for the replacement overview before dismissing it. A blind Back can exit the app.
tap 'Torna al browser'
wait_activity EverydayBrowser
open_favorite 'Whole fixture' 'Open in protected browser'
wait_count BOOK_WHOLE_JUMP 2
test "$(count BOOK_WHOLE_FIRST)" = 1
sleep 2
# A fresh process must restore the exact favorite; no manual save and no history.
adb -s "$serial" shell am force-stop "$app"
adb -s "$serial" shell am start -W -a android.intent.action.MAIN -c android.intent.category.LAUNCHER -n "$app/dev.aivexus.adskill.MainActivity"
wait_activity EverydayBrowser
open_favorite 'Whole fixture' 'Open in protected browser'
wait_count BOOK_WHOLE_JUMP 3
test "$(count BOOK_WHOLE_FIRST)" = 1
echo 'PASS: deliberate whole chapter 540 -> 542 persists through tab closure and cold app restart.' | tee -a "$GITHUB_STEP_SUMMARY"

open_anchored_favorite() { open_favorite "$@"; }
source ./favorite_resume_anchored_qa.sh
