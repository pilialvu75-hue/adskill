#!/usr/bin/env bash
set -euo pipefail
export QA_DIAG_SYNTHETIC=1
helper="$(cd "$(dirname "$0")" && pwd)/diag.sh"
set +e
receipt="$(bash -c 'set -euo pipefail; source "$1"; trap '\''rc=$?; qa_diag_exit "$rc" '\'' EXIT; qa_diag_before open_tap; bash -c "exit 137"; qa_diag_after; echo MUST_NOT_REACH' fixture "$helper")"
rc=$?
set -e
test "$rc" = 137
grep -Fx 'QA_ANDROID_STAGE stage=open_tap moment=begin exit=0 emulator_alive=unknown' <<<"$receipt"
grep -Fx 'QA_ANDROID_STAGE stage=open_tap moment=exit exit=137 emulator_alive=unknown' <<<"$receipt"
! grep -F 'moment=pass' <<<"$receipt"
! grep -F 'MUST_NOT_REACH' <<<"$receipt"
receipt="$(bash -c 'set -euo pipefail; source "$1"; trap '\''rc=$?; qa_diag_exit "$rc" '\'' EXIT; qa_diag_before open_tap; true; qa_diag_after' fixture "$helper")"
grep -Fx 'QA_ANDROID_STAGE stage=open_tap moment=pass exit=0 emulator_alive=unknown' <<<"$receipt"
grep -Fx 'QA_ANDROID_STAGE stage=between moment=exit exit=0 emulator_alive=unknown' <<<"$receipt"
echo QA_ANDROID_DIAG_INJECTED_137_PRESERVED
# Non-Classic legs are explicitly disabled, with no emitted diagnostics.
unset QA_DIAG_SYNTHETIC
receipt="$(QA_DIAG_ENABLED=0 bash -c 'set -euo pipefail; source "$1"; qa_diag_before open_tap; true; qa_diag_after; qa_diag_exit 0' fixture "$helper")"
test -z "$receipt"
