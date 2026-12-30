#!/usr/bin/env bash
set -euo pipefail
source fixture_root_transport_qa.sh
qa_tmp="$(mktemp -d)"
trap 'rm -rf "$qa_tmp"' EXIT
# No emulator or real adb in this test. Mock the bounded wrapper and transport.
timeout() {
  [[ "$1" == --kill-after=1s && ( "$2" == 2s || "$2" == 5s ) ]] || return 99
  shift 2
  [[ "$1" == adb ]] || return 99
  "$@"
}
sleep() { [[ "$1" == 1 ]]; }
adb() {
  [[ "$1" == -s && "$2" == emulator-5554 ]] || return 99
  shift 2
  case "$*" in
    root)
      local n
      n="$(cat "$qa_tmp/roots")"
      printf '%s\n' "$((n+1))" > "$qa_tmp/roots"
      case "$qa_case:$n" in
        denied:0) echo 'adbd cannot run as root in production builds'; return 1 ;;
        timeout:0) return 124 ;;
        unexpected:0) echo 'adb: device offline' >&2; return 1 ;;
        closed_retry:0|closed_root:0|closed_offline:0|closed_invalid:0|closed_retry_fails:0)
          echo 'adb: unable to connect for root: closed' >&2; return 1 ;;
        closed_retry_fails:1) echo 'adb: unable to connect for root: closed' >&2; return 1 ;;
        *) printf '%s\n' 0 > "$qa_tmp/uid" ;;
      esac
      ;;
    get-state)
      [[ "$qa_case" != closed_offline ]] || return 1
      echo device
      ;;
    'shell id -u')
      [[ "$qa_case" != wrong_uid ]] || { echo 2000; return 0; }
      [[ "$qa_case" != closed_invalid ]] || { echo 1234; return 0; }
      cat "$qa_tmp/uid"
      ;;
    *) return 99 ;;
  esac
}
verify() {
  local scenario="$1" initial="$2" expected="$3" roots="$4" serial="${5:-emulator-5554}" pid="${6:-$$}" status=success
  qa_case="$scenario"
  printf '%s\n' "$initial" > "$qa_tmp/uid"
  printf '%s\n' 0 > "$qa_tmp/roots"
  if qa_fixture_root "$serial" "$pid" > "$qa_tmp/receipt" 2>&1; then
    :
  else
    status=failure
  fi
  [[ "$status" == "$expected" && "$(cat "$qa_tmp/roots")" == "$roots" ]]
  if [[ "$expected" == success ]]; then
    grep -Fxq 'QA_ROOT_TRANSPORT status=root_verified' "$qa_tmp/receipt"
  else
    ! grep -Fxq 'QA_ROOT_TRANSPORT status=root_verified' "$qa_tmp/receipt"
  fi
}
verify normal 2000 success 1
verify closed_root 0 success 1
verify closed_retry 2000 success 2
verify denied 2000 failure 1
verify timeout 2000 failure 1
verify unexpected 2000 failure 1
verify wrong_uid 2000 failure 1
verify closed_offline 2000 failure 1
verify closed_invalid 2000 failure 1
verify closed_retry_fails 2000 failure 2
verify bad_serial 2000 failure 0 emulator-5556
verify dead 2000 failure 0 emulator-5554 2147483647
echo 'PASS: closed disposable root transport, one exact recovery, UID receipt, fail-closed invalid/dead/denied; no actual ADB.'
