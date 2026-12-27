# Sourced only by the isolated historical Android upgrade QA.
# The caller keeps its original EXIT cleanup and set -euo pipefail.
qa_settings_stage=0
qa_historic_settings_report() {
  local rc="$1" predecessor="$2" engine="$3" label
  [[ "$rc" =~ ^[0-9]{1,3}$ ]] && (( 10#$rc > 0 && 10#$rc <= 255 )) || return 0
  case "$predecessor" in
    33|34|36|37|38|39|40|41|42|43|44|45|46|47|48) ;;
    *) return 0 ;;
  esac
  case "$engine" in classic|gecko) ;; *) return 0 ;; esac
  case "$qa_settings_stage" in
    1) label=open_menu ;;
    2) label=dump_menu ;;
    3) label=copy_menu ;;
    4) label=tap_settings ;;
    5) label=dump_settings ;;
    6) label=copy_settings ;;
    7) label=settings_focus ;;
    8) label=settings_assert ;;
    9) label=tap_protection ;;
    10) label=dump_protection ;;
    11) label=copy_protection ;;
    12) label=tap_settings_return ;;
    13) label=dump_settings_return ;;
    14) label=copy_settings_return ;;
    15) label=settings_return_receipt ;;
    16) label=back_action ;;
    17) label=browser_focus ;;
    18) label=pass_receipt ;;
    *) return 0 ;;
  esac
  printf 'QA_HISTORIC_SETTINGS predecessor_code=%s engine=%s stage=%s exit=%d\n' \
    "$predecessor" "$engine" "$label" "$((10#$rc))" || true
}
qa_historic_settings_roundtrip() {
  # Open settings by the real browser menu and check the French report.
  qa_settings_stage=1
  tap_from "$d/opened.xml" 'Menu du navigateur'
  qa_settings_stage=2
  adb -s emulator-5554 shell uiautomator dump /sdcard/adskill.xml >/dev/null
  qa_settings_stage=3
  adb -s emulator-5554 exec-out cat /sdcard/adskill.xml > "$d/browser-menu.xml"
  qa_settings_stage=4
  tap_from "$d/browser-menu.xml" 'Paramètres' row
  qa_settings_stage=5
  adb -s emulator-5554 shell uiautomator dump /sdcard/adskill.xml >/dev/null
  qa_settings_stage=6
  adb -s emulator-5554 exec-out cat /sdcard/adskill.xml > "$d/settings.xml"
  qa_settings_stage=7
  adb -s emulator-5554 shell dumpsys activity activities | grep -E 'topResumedActivity.*MainActivity'
  qa_settings_stage=8
  python3 - "$d/settings.xml" <<'PYSET'
import sys, xml.etree.ElementTree as ET
nodes=list(ET.parse(sys.argv[1]).iter("node"))
settings=[n for n in nodes if n.get("text") == "Paramètres"]
assert len(settings)==1 and settings[0].get("clickable")=="false", "Settings should be a heading only"
assert any(n.get("text")=="Navigateur par défaut" for n in nodes), "Settings content absent"
assert any(n.get("text")=="PROTECTION" and n.get("clickable")=="true" for n in nodes), "Protection navigation absent"
PYSET
  qa_settings_stage=9
  tap_from "$d/settings.xml" 'PROTECTION'
  qa_settings_stage=10
  adb -s emulator-5554 shell uiautomator dump /sdcard/adskill.xml >/dev/null
  qa_settings_stage=11
  adb -s emulator-5554 exec-out cat /sdcard/adskill.xml > "$d/protection.xml"
  qa_settings_stage=12
  tap_from "$d/protection.xml" 'Paramètres'
  qa_settings_stage=13
  adb -s emulator-5554 shell uiautomator dump /sdcard/adskill.xml >/dev/null
  qa_settings_stage=14
  adb -s emulator-5554 exec-out cat /sdcard/adskill.xml > "$d/settings-return.xml"
  qa_settings_stage=15
  grep -Fq 'Navigateur par défaut' "$d/settings-return.xml"
  qa_settings_stage=16
  adb -s emulator-5554 shell input keyevent KEYCODE_BACK
  qa_settings_stage=17
  adb -s emulator-5554 shell dumpsys activity activities | grep -E "topResumedActivity.*$expected"
  qa_settings_stage=18
  echo 'PASS: one Settings heading, direct browser options, and working Protection navigation.'
  qa_settings_stage=0
}
