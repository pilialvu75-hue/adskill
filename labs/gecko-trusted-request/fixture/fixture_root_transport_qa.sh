# This function is sourced only by the closed CI fixture; never a user device.
qa_fixture_root() {
  local serial="$1" emulator_pid="$2" reply rc uid
  [[ "$serial" == emulator-5554 && "$emulator_pid" =~ ^[0-9]+$ ]] || return 1
  qa_fixture_live() { kill -0 "$emulator_pid" 2>/dev/null; }
  qa_fixture_uid() {
    local expected="$1" state observed attempt
    for attempt in 1 2 3 4; do
      qa_fixture_live || return 1
      if state="$(timeout --kill-after=1s 2s adb -s "$serial" get-state 2>/dev/null)" &&
          [[ "$state" == device ]] &&
          observed="$(timeout --kill-after=1s 2s adb -s "$serial" shell id -u 2>/dev/null | tr -d '\r')" &&
          [[ "$observed" == 0 || "$observed" == 2000 ]] &&
          [[ "$expected" == either || "$observed" == "$expected" ]]; then
        printf '%s\n' "$observed"
        return 0
      fi
      [[ "$attempt" == 4 ]] || sleep 1
    done
    return 1
  }
  qa_fixture_live || return 1
  if reply="$(timeout --kill-after=1s 5s adb -s "$serial" root 2>&1)"; then
    rc=0
  else
    rc=$?
  fi
  if [[ "$rc" != 0 ]]; then
    # One narrowly recognized transport closure may have restarted adbd.
    # Do not retry denied root, timeouts, dead guests or unrelated failures.
    [[ "$rc" == 1 && "$reply" == 'adb: unable to connect for root: closed' ]] || return 1
    echo 'QA_ROOT_TRANSPORT status=closed' >&2
    sleep 1
    uid="$(qa_fixture_uid either)" || return 1
    if [[ "$uid" == 2000 ]]; then
      qa_fixture_live || return 1
      echo 'QA_ROOT_TRANSPORT status=reconnected_retry' >&2
      timeout --kill-after=1s 5s adb -s "$serial" root || return 1
    else
      echo 'QA_ROOT_TRANSPORT status=reconnected_root' >&2
    fi
  fi
  uid="$(qa_fixture_uid 0)" || return 1
  [[ "$uid" == 0 ]] || return 1
  echo 'QA_ROOT_TRANSPORT status=root_verified'
}
