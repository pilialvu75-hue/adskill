#!/usr/bin/env bash
# Populate Robolectric 4.14.1's normal Maven cache on cold CI runners.
# Both the configured API 34 test SDK and the API 35 resource SDK are pinned.
set -euo pipefail

fetch_sdk() {
  local version="$1" digest="$2" artifact="android-all-instrumented"
  local file="${artifact}-${version}.jar"
  local target="${HOME}/.m2/repository/org/robolectric/${artifact}/${version}"
  local relative="org/robolectric/${artifact}/${version}"
  mkdir -p "$target"
  if [[ -f "$target/$file" ]] && printf '%s  %s\n' "$digest" "$target/$file" | sha512sum -c --status; then
    printf 'Verified cached Robolectric SDK: %s\n' "$version"
    return
  fi
  local staging
  staging=$(mktemp "$target/.adskill-XXXXXX")
  trap 'rm -f -- "$staging"' RETURN
  local host verified=false
  for host in 'https://maven-central.storage-download.googleapis.com/maven2' 'https://repo.maven.apache.org/maven2'; do
    if curl --fail --silent --show-error --retry 1 --retry-max-time 45 \
        --connect-timeout 10 --max-time 75 --proto '=https' "$host/$relative/$file" -o "$staging" &&
        printf '%s  %s\n' "$digest" "$staging" | sha512sum -c --status; then
      verified=true
      break
    fi
    printf 'Robolectric SDK %s could not be verified using %s\n' "$version" "$host" >&2
  done
  [[ "$verified" == true ]]
  mv -f -- "$staging" "$target/$file"
  trap - RETURN
  printf 'Fetched and verified Robolectric SDK: %s\n' "$version"
}

fetch_sdk 14-robolectric-10818077-i7 7cdc0b1306e7865f1acd25a363073149654caee5b8e278c5ae37ff4724185724eff39f0b0111800b521e640bb28698d9d2e655134a801569a0f07470e7b5f455
fetch_sdk 15-robolectric-12650502-i7 87bdd0341838f5f630e1ff412ab29cb2f06e0f8cb7751f14679d11b4ee6084873001f8f6a8581ae6e139fa7c9a654b632412827430f984ebecc3c2588674f7e7
