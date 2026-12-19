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

open_favorite 'Unchecked fixture' 'Open in protected browsing'
wait_count BOOK_UNCHECKED_FIRST 1
tap 'Unchecked next chapter'
wait_count BOOK_UNCHECKED_SECOND 1
open_favorite 'Unchecked fixture' 'Open in protected browsing'
wait_count BOOK_UNCHECKED_FIRST 2
test "$(count BOOK_UNCHECKED_SECOND)" = 1
test "$(count BOOK_UNRELATED)" = 1
echo 'Favorite resume: opt-in, committed next chapter, unrelated path ignored, unchecked bookmark reopens original.' | tee -a "$GITHUB_STEP_SUMMARY"
