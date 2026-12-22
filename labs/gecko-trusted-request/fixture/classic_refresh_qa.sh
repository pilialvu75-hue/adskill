# Real Classic fallback, physical adb swipes through the installed ordinary browser.
swipe 270 360 270 805
test "$(count SHORT_PAGE)" = 0

go pull-short
wait_count SHORT_READY 1
sleep 2
swipe 270 360 270 410
swipe 100 380 450 520
swipe 100 520 450 522
sleep 2
test "$(count SHORT_PAGE)" = 1
swipe 270 375 270 510
wait_count SHORT_READY 2
sleep 2
test "$(count SHORT_PAGE)" = 2
echo 'PASS: Classic short ordinary page reloads exactly once after a deliberate native pull.'

go pull-qa
wait_count REFRESH_READY 1
sleep 2
swipe 270 375 270 510
wait_count REFRESH_READY 2
sleep 2
test "$(count REFRESH_PAGE)" = 2
swipe 270 900 270 300
wait_marker SCROLLED_AWAY
sleep 1
swipe 270 320 270 950
sleep 2
test "$(count REFRESH_PAGE)" = 2
tap 'Reload'
wait_count REFRESH_READY 3

go 'pull-short?qa=synthetic'
wait_count SHORT_READY 3
sleep 2
swipe 270 375 270 510
sleep 2
test "$(count SHORT_PAGE)" = 3

for test_case in 'short-blocked SHORT_BLOCKED' 'touch-css TOUCH_CSS' 'touch-js TOUCH_JS' 'input INPUT' 'selection SELECTION'; do
  read -r route marker <<<"$test_case"
  go "pull-$route"
  wait_count "${marker}_READY" 1
  sleep 2
  swipe 270 375 270 510
  if [[ "$marker" == TOUCH_JS ]]; then wait_count TOUCH_CANCELLED 1; fi
  sleep 2
  test "$(count "${marker}_PAGE")" = 1
done

go pull-nested
wait_count NESTED_READY 1
sleep 2
swipe 270 440 270 580
sleep 2
test "$(count NESTED_PAGE)" = 1
swipe 270 850 270 450
wait_marker NESTED_SCROLLED
swipe 270 440 270 580
sleep 2
test "$(count NESTED_PAGE)" = 1
tap 'Home'
swipe 270 360 270 805
sleep 2
test "$(count NESTED_PAGE)" = 1
echo 'PASS: Classic ordinary & short root refresh, off-top, low/diagonal/horizontal, CSS, content veto, input, selection, nested, query and Home guards.' | tee -a "$GITHUB_STEP_SUMMARY"
