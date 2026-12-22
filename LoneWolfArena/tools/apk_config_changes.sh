#!/usr/bin/env bash
# Widens the game screen's android:configChanges in an exported APK (tools/apk_config_changes.py
# says which and why) and adds the backup rules that keep every game file on the phone
# (tools/apk_backup_rules.py), then aligns the APK and signs it again with the same key.
#
#   LW_KEY_PASS=<keystore password> tools/apk_config_changes.sh <apk> <keystore> <alias> [build-tools dir]
#   tools/apk_config_changes.sh --tools <build-tools dir>    only asks whether these build-tools can do it
#
# It needs Android SDK build-tools 35 or newer: older ones align native libraries for 4 KB pages alone,
# and phones with 16 KB pages warn about such an APK or do not run it. The password reaches apksigner through its environment, never its command line. The APK is
# replaced only when every step and check passed.
set -euo pipefail
# (zipalign with no arguments prints its usage and exits non-zero, so the usage is read whole first)
good_tools() {  # <build-tools dir>
  local usage
  [ -x "$1/apksigner" ] && [ -x "$1/zipalign" ] || { echo "no apksigner or no zipalign in '$1'"; return 1; }
  usage="$("$1/zipalign" 2>&1 || true)"
  grep -q -- "-P <pagesize" <<< "$usage" || {
    echo "zipalign in '$1' cannot align libraries for 16 KB pages: install Android SDK build-tools 35 or newer"
    return 1
  }
}
if [ "${1:-}" = --tools ]; then good_tools "$2"; exit; fi
APK="$1"; KS="$2"; ALIAS="$3"
BT="${4:-$(ls -d "${ANDROID_HOME:-${ANDROID_SDK_ROOT:-/nonexistent}}"/build-tools/* 2>/dev/null | sort -V | tail -1)}"
: "${LW_KEY_PASS:?LW_KEY_PASS: the keystore password}"
WHY="$(good_tools "$BT")" || { echo "ERROR: $WHY"; exit 1; }
HERE="$(cd "$(dirname "$0")" && pwd)"
TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT
python3 "$HERE/apk_config_changes.py" apk "$APK" "$TMP/config.apk"
python3 "$HERE/apk_backup_rules.py" apk "$TMP/config.apk" "$TMP/unsigned.apk"
# (native libraries stored uncompressed must sit on 16 KB page boundaries for newer phones)
"$BT/zipalign" -f -P 16 4 "$TMP/unsigned.apk" "$TMP/aligned.apk"
"$BT/apksigner" sign --ks "$KS" --ks-key-alias "$ALIAS" --ks-pass env:LW_KEY_PASS --key-pass env:LW_KEY_PASS \
  --v4-signing-enabled false --out "$TMP/signed.apk" "$TMP/aligned.apk"
"$BT/apksigner" verify "$TMP/signed.apk"
"$BT/zipalign" -c -P 16 4 "$TMP/signed.apk" || { echo "ERROR: the signed APK is not aligned"; exit 1; }
python3 "$HERE/apk_config_changes.py" check "$TMP/signed.apk"
python3 "$HERE/apk_backup_rules.py" check "$TMP/signed.apk"
mv "$TMP/signed.apk" "$APK"
