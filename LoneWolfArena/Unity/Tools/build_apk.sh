#!/usr/bin/env bash
# The integrator's APK build of the Unity game: the same build as `uwrun apk` (the same slot tool, the same
# project settings check, the same options, always Unity's debug key), then the checks
# LoneWolfArena/tools/build_apk.sh makes for the Godot game: the signature, the package, version and SDK
# levels, both ARM libraries, the permissions (nothing beyond the game's list), the manifest; and that
# every Java package and native library in the APK is named in Assets/WolfArena/Licences.txt.
#
#   Tools/build_apk.sh [--release] <worktree> <out.apk>
#
# The APK is built and checked in a folder next to <out.apk> and lands there only when every check passes
# (an older file at <out.apk> is removed first, so a failed build never leaves one that looks new).
# Test builds: the package com.lonewolf.arena.unity, Unity's debug key (no --release).
# --release: only for the package com.lonewolf.arena (the carry-over rehearsal and the switch-over; the
# script refuses any other package before it touches the key). The finished APK is re-signed with
# apksigner and the game's release key, read at build time from the key folder (LW_KEY_DIR in env.sh:
# release.keystore and release.pass, alias LW_KEY_ALIAS or "lonewolf" as for the Godot build).
# The key never goes to Unity or Gradle: they write a build's signing settings, password included, in
# plain text into the slot and Gradle's caches. apksigner and keytool read the password from its file:
# never a command line or the environment.
# NEVER make a new key: updates signed with another key do not install over the game on players' phones;
# a fresh machine gets the owner's backup of the key folder (release.keystore, release.pass, save_secret).
# Not yet: the Godot build also compiles the signer's SHA-256 and the save secret into the game
# (build_keys.gd, for autoload/guard.gd); the Unity game gets that with its port of guard.gd (PLAN 2.11).
# Needs env.sh (UW_ENV): UW_LAUNCHER, ANDROID_BUILD_TOOLS (apksigner, aapt, zipalign, dexdump), ANDROID_JDK.
# Tools/test_build_apk.sh tests the signing and the checks with a throwaway key.
set -euo pipefail

RELEASE_PACKAGE="com.lonewolf.arena"
# The game's permissions (LoneWolfArena/CLAUDE.md, tools/build_apk.sh): vibration, the network (the server,
# the online 1 vs 1, PLAY WITHOUT INTERNET) and the microphone for voice chat. Anything else fails the build.
PERMS_OK="android\.permission\.(VIBRATE|INTERNET|ACCESS_NETWORK_STATE|ACCESS_WIFI_STATE|CHANGE_WIFI_MULTICAST_STATE|RECORD_AUDIO)|.*\.DYNAMIC_RECEIVER_NOT_EXPORTED_PERMISSION"

say() { echo "build_apk: $*"; }

# env.sh's tools; apksigner runs the first java on PATH, so the JDK of Unity's Android support goes first.
setup_tools() {
  : "${ANDROID_BUILD_TOOLS:?set ANDROID_BUILD_TOOLS in env.sh}" "${ANDROID_JDK:?set ANDROID_JDK in env.sh}"
  BT="$ANDROID_BUILD_TOOLS"
  KEYTOOL="$ANDROID_JDK/bin/keytool"
  export PATH="$ANDROID_JDK/bin:$PATH"
  local t
  for t in "$BT/apksigner" "$BT/aapt" "$BT/zipalign" "$BT/dexdump" "$KEYTOOL"; do
    [ -x "$t" ] || { say "missing $t"; return 3; }
  done
}

# The Unity project in a worktree (or the project folder itself), as uwrun finds it.
find_project() {
  if [ -f "$1/LoneWolfArena/Unity/ProjectSettings/ProjectVersion.txt" ]; then
    printf '%s\n' "$1/LoneWolfArena/Unity"
  elif [ -f "$1/ProjectSettings/ProjectVersion.txt" ]; then
    printf '%s\n' "$1"
  else
    return 1
  fi
}

# The Android package a project builds (PlayerSettings, applicationIdentifier).
project_package() {
  awk '/^  applicationIdentifier:/ {f = 1; next} f && /^    Android:/ {print $2; exit} f && !/^    / {exit}' \
    "$1/ProjectSettings/ProjectSettings.asset"
}

# --release only for the real game's package; the real game's package only with --release (a debug-key
# build of it would block the real game's install on that phone).
package_allowed() {  # <release 0|1> <package>
  if [ "$1" = 1 ] && [ "$2" != "$RELEASE_PACKAGE" ]; then
    say "--release is only for $RELEASE_PACKAGE (the carry-over rehearsal and the switch-over); this project builds '$2': test builds use the debug key (no --release)"
    return 1
  fi
  if [ "$1" = 0 ] && [ "$2" = "$RELEASE_PACKAGE" ]; then
    say "$RELEASE_PACKAGE is the real game's package: build it only with --release"
    return 1
  fi
}

# The SHA-256 of the key's certificate (lower-case hex), the password read by keytool from its file.
key_fingerprint() {  # <keystore> <pass file> <alias>
  local listing
  listing="$("$KEYTOOL" -list -v -keystore "$1" -alias "$3" -storepass:file "$2" 2> /dev/null)" || return 1
  grep -m1 "SHA256:" <<< "$listing" | sed 's/.*SHA256: *//' | tr -d ':' | tr 'A-F' 'a-f'
}

# Re-signs an APK with the key (all earlier signatures replaced). apksigner reads the store password from
# its file (no --key-pass: it tries the store password for the key, as the Godot build made it) and never
# prompts (stdin is /dev/null); native libraries stay page-aligned.
sign_release() {  # <in.apk> <out.apk> <keystore> <pass file> <alias>
  local err
  err="$("$BT/apksigner" sign --ks "$3" --ks-key-alias "$5" --ks-pass "file:$4" --v4-signing-enabled false \
    --in "$1" --out "$2" < /dev/null 2>&1)" && return 0
  grep -v '^Picked up' <<< "$err" | head -3
  rm -f "$2"
  say "ERROR: apksigner could not sign (the key folder's keystore, alias or password)"
  return 1
}

# The signature: one signer; the release key's certificate for a release, Unity's debug key otherwise.
check_signature() {  # <apk> <expected signer sha-256, or "" for the debug key>
  local certs signed
  certs="$("$BT/apksigner" verify --print-certs -v "$1" 2> /dev/null)" \
    || { say "ERROR: the APK's signature does not verify"; return 1; }
  grep -E "Signer #1 certificate (DN|SHA-256)" <<< "$certs"
  grep -qx "Number of signers: 1" <<< "$certs" || { say "ERROR: the APK must have exactly one signer"; return 1; }
  signed="$(grep -m1 "Signer #1 certificate SHA-256" <<< "$certs" | sed 's/.*: *//')"
  if [ -n "$2" ]; then
    [ "$signed" = "$2" ] || { say "ERROR: APK signer $signed is not the release key ($2)"; return 1; }
  else
    grep -q "^Signer #1 certificate DN: CN=Android Debug, O=Android, C=US$" <<< "$certs" \
      || { say "ERROR: a test build must carry Unity's debug key (CN=Android Debug)"; return 1; }
  fi
}

# Package, ABIs, alignment, permissions and manifest. Each tool's whole output is captured first (with
# pipefail, "tool | grep -q" can fail when grep stops reading early).
check_apk() {  # <apk> <expected package>
  local badging perms extra manifest
  "$BT/zipalign" -c -P 16 4 "$1" > /dev/null \
    || { say "ERROR: the APK is not aligned (4 bytes; native libraries on 16 KB pages)"; return 1; }
  badging="$("$BT/aapt" dump badging "$1")"
  grep -E "^package:|^sdkVersion|^targetSdkVersion|^native-code|^application-label:" <<< "$badging"
  grep -q "^package: name='$2' " <<< "$badging" || { say "ERROR: the APK's package is not $2"; return 1; }
  grep -q "^native-code: 'arm64-v8a' 'armeabi-v7a'\$" <<< "$badging" \
    || { say "ERROR: the APK must carry arm64-v8a and armeabi-v7a (and nothing else)"; return 1; }
  perms="$(grep -oE "uses-permission: name='[^']+'" <<< "$badging" | sed "s/.*name='//; s/'\$//" | sort -u)"
  echo "$perms"
  extra="$(grep -vxE "$PERMS_OK" <<< "$perms" || true)"
  [ -z "$extra" ] || { say "ERROR: the APK asks for permissions the game does not use: $extra"; return 1; }
  # The manifest as the Godot game's: no app backup (the save never leaves the phone), install location auto.
  manifest="$("$BT/aapt" dump xmltree "$1" AndroidManifest.xml)"
  grep -qE "android:allowBackup\([^)]*\)=\(type 0x12\)0x0\$" <<< "$manifest" \
    || { say "ERROR: the APK allows app backup (AndroidManifestSetup must set allowBackup false)"; return 1; }
  grep -qE "android:installLocation\([^)]*\)=\(type 0x10\)0x0\$" <<< "$manifest" \
    || { say "ERROR: the APK's install location is not auto (ProjectSetup)"; return 1; }
}

# Every Java class (from the APK's dex files) and every native library must belong to a part that
# Licences.txt names on an "In the APK:" line (Java packages as name.*, libraries as libname.so): a new
# library slipped in by a package or Unity's Android template fails the build until its licence is listed.
check_contents() {  # <apk> <Licences.txt> <scratch folder>
  python3 - "$1" "$2" "$BT/dexdump" "$3" <<'PY'
import os, re, subprocess, sys, zipfile

apk, licences, dexdump, scratch = sys.argv[1:5]
prefixes, libs = set(), set()
with open(licences, encoding="utf-8") as f:
    for line in f:
        m = re.match(r"\s*In the APK:\s*(.*)$", line)
        for token in (m.group(1).split() if m else []):
            if re.fullmatch(r"[a-z][a-z0-9_]*(\.[A-Za-z0-9_]+)*\.\*", token):
                prefixes.add(token[:-1])
            elif re.fullmatch(r"lib[A-Za-z0-9_+.-]*\.so", token):
                libs.add(token)
            else:
                sys.exit("build_apk: ERROR: Licences.txt: '%s' on an 'In the APK:' line is neither a Java package "
                         "(name.*) nor a native library (libname.so)" % token)
if not prefixes or not libs:
    sys.exit("build_apk: ERROR: Licences.txt names no parts of the APK ('In the APK:' lines)")
classes, natives = [], set()
with zipfile.ZipFile(apk) as z:
    for name in z.namelist():
        if re.fullmatch(r"classes\d*\.dex", name):
            path = os.path.join(scratch, name)
            try:
                with open(path, "wb") as out:
                    out.write(z.read(name))
                # (dexdump prints the dex's strings as they are: not always UTF-8)
                run = subprocess.run([dexdump, path], stdout=subprocess.PIPE, stderr=subprocess.DEVNULL,
                                     encoding="utf-8", errors="replace")
            finally:
                os.remove(path)
            if run.returncode != 0:
                sys.exit("build_apk: ERROR: dexdump could not read %s" % name)
            classes += [c.replace("/", ".") for c in re.findall(r"Class descriptor\s*:\s*'L([^;]+);'", run.stdout)]
        elif name.endswith(".so"):
            natives.add(os.path.basename(name))
if not classes:
    sys.exit("build_apk: ERROR: no Java classes found in the APK (dexdump)")
packages = {c.rsplit(".", 1)[0] for c in classes if not any(c.startswith(p) for p in prefixes)}
# (reported by their outermost packages: kotlin.* rather than its forty sub-packages)
unnamed = sorted(p + ".*" for p in packages if not any(p.startswith(q + ".") for q in packages))
unnamed_libs = sorted(natives - libs)
if unnamed or unnamed_libs:
    print("build_apk: ERROR: the APK holds parts that Licences.txt does not name (add each part, its licence "
          "and an 'In the APK:' line):")
    for part in unnamed[:40] + unnamed_libs:
        print("  " + part)
    sys.exit(1)
print("build_apk: contents: %d Java classes and %d native libraries, all named in Licences.txt"
      % (len(classes), len(natives)))
PY
}

main() {
  local release=0 worktree out project package licences work cand signer="" keystore pass_file key_alias
  if [ "${1:-}" = "--release" ]; then
    release=1
    shift
  fi
  [ $# -eq 2 ] || { sed -n '2,25p' "$0" | sed 's/^# \{0,1\}//'; exit 2; }
  worktree="$1"
  out="$2"
  case "$out" in *.apk) ;; *) say "the output must end in .apk"; exit 2 ;; esac
  [ -n "${UW_ENV:-}" ] && [ -f "$UW_ENV" ] || { say "set UW_ENV to this machine's env.sh"; exit 3; }
  # shellcheck disable=SC1090
  . "$UW_ENV"
  setup_tools || exit 3
  project="$(find_project "$worktree")" || { say "no Unity project in '$worktree'"; exit 3; }
  licences="$project/Assets/WolfArena/Licences.txt"
  [ -f "$licences" ] || { say "no $licences"; exit 3; }
  package="$(project_package "$project")"
  package_allowed "$release" "$package" || exit 2

  if [ "$release" = 1 ]; then
    keystore="${LW_KEY_DIR:?set LW_KEY_DIR in env.sh}/release.keystore"
    pass_file="$LW_KEY_DIR/release.pass"
    key_alias="${LW_KEY_ALIAS:-lonewolf}"
    if [ ! -f "$keystore" ] || [ ! -f "$pass_file" ]; then
      say "no release key in $LW_KEY_DIR: restore the owner's backup there (release.keystore, release.pass,"
      say "save_secret; chmod 600). Never make a new one."
      exit 3
    fi
    signer="$(key_fingerprint "$keystore" "$pass_file" "$key_alias")" || signer=""
    [[ "$signer" =~ ^[0-9a-f]{64}$ ]] || { say "could not read the release certificate (keystore, alias or password)"; exit 1; }
    say "release key, certificate SHA-256 $signer"
  fi

  mkdir -p "$(dirname "$out")"
  out="$(cd "$(dirname "$out")" && pwd -P)/$(basename "$out")"
  rm -f "$out"
  work="$(mktemp -d "$(dirname "$out")/.build_apk.XXXXXX")"
  # shellcheck disable=SC2064
  trap "rm -rf '$work'" EXIT
  "${UW_LAUNCHER:-uwrun}" apk "$worktree" "$work/unity.apk"
  cand="$work/unity.apk"
  if [ "$release" = 1 ]; then
    # The package once more, from the APK itself, before the key signs anything.
    grep -q "^package: name='$RELEASE_PACKAGE' " <<< "$("$BT/aapt" dump badging "$cand")" \
      || { say "ERROR: the built APK is not $RELEASE_PACKAGE: not signed"; exit 1; }
    sign_release "$cand" "$work/signed.apk" "$keystore" "$pass_file" "$key_alias" || exit 1
    rm -f "$cand"
    cand="$work/signed.apk"
  fi
  check_signature "$cand" "$signer" || exit 1
  check_apk "$cand" "$package" || exit 1
  check_contents "$cand" "$licences" "$work" || exit 1
  mv -f "$cand" "$out"
  ls -la "$out"
  say "OK ($([ "$release" = 1 ] && echo "release key" || echo "debug key"), $(stat -c %s "$out") bytes)"
}

# Tools/test_build_apk.sh sources this file for its functions.
if [ "${BASH_SOURCE[0]}" = "$0" ]; then
  main "$@"
fi
