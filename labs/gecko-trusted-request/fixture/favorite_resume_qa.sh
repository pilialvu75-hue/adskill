# Sourced only by the disposable closed-TLS Android emulator harness.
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

adb -s "$serial" shell input keyevent KEYCODE_BACK
adb -s "$serial" shell input keyevent KEYCODE_BACK
open_favorite 'Dotted fixture' 'Attiva ripresa per questo preferito'
tap 'Riprendi da dove ero'
wait_count BOOK_DOTTED_FIRST 1
sleep 2
tap 'Jump to chapter 542'
wait_count BOOK_DOTTED_JUMP 1
sleep 2
tap 'Browser menu'
tap 'Salva questo punto'
open_favorite 'Dotted fixture' 'Riprendi da dove ero'
wait_count BOOK_DOTTED_JUMP 2
test "$(count BOOK_DOTTED_FIRST)" = 1
echo 'PASS: selected dotted chapter 540.6, deliberate jump to 542, manual save and reopen from Favorites.' | tee -a "$GITHUB_STEP_SUMMARY"
