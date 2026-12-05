#!/usr/bin/env bash
# The integrator's APK build of the Unity game: the same build as `uwrun apk` (the same slot tool, the same
# project settings check, the same options), then the checks LoneWolfArena/tools/build_apk.sh makes for the
# Godot game: the signature (and, signed for release, that the signer is the game's key), the package,
# version and SDK levels, both ARM libraries, the permissions (nothing beyond the game's list), the size.
#
#   Tools/build_apk.sh [--release] <worktree> <out.apk>
#
# --release signs with the game's release key, read at build time from the key folder (LW_KEY_DIR in
# env.sh: release.keystore and release.pass, alias LW_KEY_ALIAS or "lonewolf" as for the Godot build).
# The Editor reads the password from its file for this one build and forgets the key after it: nothing
# is written into the project, the slot's settings or the repository, and no password goes on a
# command line. Without --release: Unity's debug key (a test build that never installs over a release).
# NEVER make a new key: updates signed with another key do not install over the game on players' phones;
# a fresh machine gets the owner's backup of the key folder (release.keystore, release.pass, save_secret).
# Not yet: the Godot build also compiles the signer's SHA-256 and the save secret into the game
# (build_keys.gd, for autoload/guard.gd); the Unity game gets that with its port of guard.gd.
# Needs env.sh (UW_ENV): UW_LAUNCHER, ANDROID_BUILD_TOOLS (apksigner, aapt), ANDROID_JDK (keytool).
set -euo pipefail
RELEASE=0
if [ "${1:-}" = "--release" ]; then
  RELEASE=1
  shift
fi
[ $# -eq 2 ] || { sed -n '2,8p' "$0" | sed 's/^# \{0,1\}//'; exit 2; }
WORKTREE="$1"
OUT="$2"
[ -n "${UW_ENV:-}" ] && [ -f "$UW_ENV" ] || { echo "build_apk: set UW_ENV to this machine's env.sh"; exit 3; }
# shellcheck disable=SC1090
. "$UW_ENV"
: "${ANDROID_BUILD_TOOLS:?set ANDROID_BUILD_TOOLS in env.sh}" "${ANDROID_JDK:?set ANDROID_JDK in env.sh}"
UWRUN="${UW_LAUNCHER:-uwrun}"
KEYTOOL="$ANDROID_JDK/bin/keytool"

SIGNER=""
if [ "$RELEASE" = 1 ]; then
  KEY_DIR="${LW_KEY_DIR:?set LW_KEY_DIR in env.sh}"
  export WA_KEYSTORE="$KEY_DIR/release.keystore"
  export WA_KEY_PASS_FILE="$KEY_DIR/release.pass"
  export WA_KEY_ALIAS="${LW_KEY_ALIAS:-lonewolf}"
  if [ ! -f "$WA_KEYSTORE" ] || [ ! -f "$WA_KEY_PASS_FILE" ]; then
    echo "build_apk: no release key in $KEY_DIR: restore the owner's backup there (release.keystore,"
    echo "release.pass, save_secret; chmod 600). Never make a new one."
    exit 3
  fi
  # keytool gets the password through its environment only (not its command line).
  SIGNER="$(WA_KP="$(cat "$WA_KEY_PASS_FILE")" "$KEYTOOL" -list -v -keystore "$WA_KEYSTORE" -alias "$WA_KEY_ALIAS" \
    -storepass:env WA_KP 2> /dev/null | grep -m1 "SHA256:" | sed 's/.*SHA256: *//' | tr -d ':' | tr 'A-F' 'a-f')"
  [[ "$SIGNER" =~ ^[0-9a-f]{64}$ ]] || { echo "build_apk: could not read the release certificate's fingerprint"; exit 1; }
  echo "build_apk: release key, certificate SHA-256 $SIGNER"
fi

"$UWRUN" apk "$WORKTREE" "$OUT"

# The checks. Each tool's whole output is captured first (with pipefail, "tool | grep -q" can fail
# when grep stops reading early).
CERTS="$("$ANDROID_BUILD_TOOLS/apksigner" verify --print-certs "$OUT" 2> /dev/null)" \
  || { echo "build_apk: ERROR: the APK's signature does not verify"; exit 1; }
grep -E "Signer #1 certificate (DN|SHA-256)" <<< "$CERTS"
SIGNED="$(grep -m1 "Signer #1 certificate SHA-256" <<< "$CERTS" | sed 's/.*: *//')"
if [ "$RELEASE" = 1 ] && [ "$SIGNED" != "$SIGNER" ]; then
  echo "build_apk: ERROR: APK signer $SIGNED is not the release key ($SIGNER)"
  exit 1
fi
BADGING="$("$ANDROID_BUILD_TOOLS/aapt" dump badging "$OUT")"
grep -E "^package:|^sdkVersion|^targetSdkVersion|^native-code|^application-label:" <<< "$BADGING"
grep -q "^native-code: 'arm64-v8a' 'armeabi-v7a'" <<< "$BADGING" \
  || { echo "build_apk: ERROR: the APK must carry arm64-v8a and armeabi-v7a (and nothing else)"; exit 1; }
# The game's permissions (LoneWolfArena/CLAUDE.md, tools/build_apk.sh): vibration, the network (the server,
# the online 1 vs 1, PLAY WITHOUT INTERNET) and the microphone for voice chat. Anything else fails the build.
PERMS_OK="android\.permission\.(VIBRATE|INTERNET|ACCESS_NETWORK_STATE|ACCESS_WIFI_STATE|CHANGE_WIFI_MULTICAST_STATE|RECORD_AUDIO)|.*\.DYNAMIC_RECEIVER_NOT_EXPORTED_PERMISSION"
PERMS="$(grep -oE "uses-permission: name='[^']+'" <<< "$BADGING" | sed "s/.*name='//; s/'\$//" | sort -u)"
echo "$PERMS"
EXTRA="$(grep -vxE "$PERMS_OK" <<< "$PERMS" || true)"
if [ -n "$EXTRA" ]; then
  echo "build_apk: ERROR: the APK asks for permissions the game does not use: $EXTRA"
  exit 1
fi
# The manifest as the Godot game's: no app backup (the save never leaves the phone), install location auto.
MANIFEST="$("$ANDROID_BUILD_TOOLS/aapt" dump xmltree "$OUT" AndroidManifest.xml)"
grep -qE "android:allowBackup\([^)]*\)=\(type 0x12\)0x0\$" <<< "$MANIFEST" \
  || { echo "build_apk: ERROR: the APK allows app backup (AndroidManifestSetup must set allowBackup false)"; exit 1; }
grep -qE "android:installLocation\([^)]*\)=\(type 0x10\)0x0\$" <<< "$MANIFEST" \
  || { echo "build_apk: ERROR: the APK's install location is not auto (ProjectSetup)"; exit 1; }
ls -la "$OUT"
echo "build_apk: OK ($([ "$RELEASE" = 1 ] && echo "release key" || echo "debug key"), $(stat -c %s "$OUT") bytes)"
