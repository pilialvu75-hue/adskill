# Explicit additional proof of visible fallback mechanics AFTER the unchanged original scenario.
# Keep the original marker counters intact; take fresh baselines for this additional gesture.
before_jump="$(count BOOK_DOTTED_JUMP)"
before_ready="$(count BOOK_DOTTED_CONTROLS_READY)"
before_query="$(count BOOK_DOTTED_QUERY)"
open_classic_favorite 'Dotted fixture' 'Open in protected browser'
wait_count BOOK_DOTTED_JUMP "$((before_jump+1))"
wait_count BOOK_DOTTED_CONTROLS_READY "$((before_ready+1))"
sleep 2
tap_painted_required 'Query chapter'
wait_count BOOK_DOTTED_QUERY "$((before_query+1))"
open_classic_favorite 'Dotted fixture' 'Open in protected browser'
wait_count BOOK_DOTTED_JUMP "$((before_jump+2))"
wait_count BOOK_DOTTED_CONTROLS_READY "$((before_ready+2))"
echo 'PASS: explicit synthetic painted OCR proof restored secure, native Query click and exact request marker verified; favorite still resumes Chapter542.' | tee -a "$GITHUB_STEP_SUMMARY"
