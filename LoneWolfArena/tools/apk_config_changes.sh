#!/usr/bin/env bash
# Widens the game screen's android:configChanges in an exported APK (tools/apk_config_changes.py
# says which and why) and adds the backup rules that keep every game file on the phone
# (tools/apk_backup_rules.py), then aligns the APK and signs it again with the same key.
#
#   LW_KEY_PASS=<keystore password> tools/apk_config_changes.sh <apk> <keystore> <alias> [build-tools dir]
#
# The password reaches apksigner through its environment, never its command line. The APK is
# replaced only when every step and check passed.
set -euo pipefail
APK="$1"; KS="$2"; ALIAS="$3"
BT="${4:-$(ls -d "${ANDROID_HOME:-${ANDROID_SDK_ROOT:-/nonexistent}}"/build-tools/* 2>/dev/null | sort -V | tail -1)}"
: "${LW_KEY_PASS:?LW_KEY_PASS: the keystore password}"
[ -x "$BT/apksigner" ] && [ -x "$BT/zipalign" ] || { echo "ERROR: no apksigner/zipalign in '$BT'"; exit 1; }
HERE="$(cd "$(dirname "$0")" && pwd)"
TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT
# Native libraries stored uncompressed must sit on 16 KB page boundaries for newer phones; older
# build-tools only know 4 KB pages (-p). zipalign with no arguments prints its usage and exits
# non-zero, so the usage is read whole first: piped straight into grep, pipefail failed it every time.
PAGE=(-P 16)
usage="$("$BT/zipalign" 2>&1 || true)"
grep -q -- "-P <pagesize" <<< "$usage" || PAGE=(-p)
python3 "$HERE/apk_config_changes.py" apk "$APK" "$TMP/config.apk"
python3 "$HERE/apk_backup_rules.py" apk "$TMP/config.apk" "$TMP/unsigned.apk"
"$BT/zipalign" -f "${PAGE[@]}" 4 "$TMP/unsigned.apk" "$TMP/aligned.apk"
"$BT/apksigner" sign --ks "$KS" --ks-key-alias "$ALIAS" --ks-pass env:LW_KEY_PASS --key-pass env:LW_KEY_PASS \
  --v4-signing-enabled false --out "$TMP/signed.apk" "$TMP/aligned.apk"
"$BT/apksigner" verify "$TMP/signed.apk"
"$BT/zipalign" -c "${PAGE[@]}" 4 "$TMP/signed.apk" || { echo "ERROR: the signed APK is not aligned"; exit 1; }
python3 "$HERE/apk_config_changes.py" check "$TMP/signed.apk"
python3 "$HERE/apk_backup_rules.py" check "$TMP/signed.apk"
mv "$TMP/signed.apk" "$APK"
