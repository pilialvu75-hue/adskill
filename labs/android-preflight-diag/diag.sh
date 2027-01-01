# QA-only, source in the exact isolated hosted runner. Never replace a test command.
qa_diag_stage=between
qa_diag_state=""
qa_diag_probe() {
  local stage="$1" moment="$2" rc="$3" live=unknown
  if [[ "${QA_DIAG_ENABLED:-0}" != 1 && "${QA_DIAG_SYNTHETIC:-0}" != 1 ]]; then return 0; fi
  [[ "$stage" =~ ^[a-z][a-z0-9_]{0,47}$ && "$moment" =~ ^(begin|pass|exit)$ && "$rc" =~ ^[0-9]{1,3}$ ]] || return 0
  if [[ "${qa_emulator_pid:-}" =~ ^[0-9]{1,10}$ ]]; then
    if kill -0 "$qa_emulator_pid" 2>/dev/null; then live=yes; else live=no; fi
  fi
  printf 'QA_ANDROID_STAGE stage=%s moment=%s exit=%s emulator_alive=%s\n' "$stage" "$moment" "$rc" "$live"
  if [[ "${QA_DIAG_SYNTHETIC:-0}" == 1 ]]; then return 0; fi
  if [[ "${GITHUB_ACTIONS:-}" == true && "${RUNNER_ENVIRONMENT:-}" == github-hosted && -n "$qa_diag_state" ]]; then
    timeout --kill-after=1s 2s python3 -B "$GITHUB_WORKSPACE/labs/android-preflight-diag/counters.py" "$qa_diag_state" "$stage" "$moment" 2>/dev/null || true
  fi
  return 0
}
qa_diag_before() {
  qa_diag_stage="$1"
  qa_diag_probe "$qa_diag_stage" begin 0 || true
}
qa_diag_after() {
  qa_diag_probe "$qa_diag_stage" pass 0 || true
  qa_diag_stage=between
}
qa_diag_exit() {
  local code="$1"
  qa_diag_probe "$qa_diag_stage" exit "$code" || true
  return 0
}
