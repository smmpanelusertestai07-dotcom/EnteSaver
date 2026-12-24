#!/usr/bin/env bash
# THE RELEASE FENCE end to end, with a real Unity build (PLAN 2.11; Tools/AGENTS.txt: RELEASE BUILD). A whole
# `Tools/build_apk.sh --release` with STAND-IN keys made here (a throwaway key and password, a random save secret;
# the machine's key folder is never read: the run's own env.sh names the stand-in folder and nothing else of the
# key folder's), of a copy of the worktree's project (the test app's, as every project is), with a stand-in release
# version (versionCode 1000, the top of the releases' codes, and name 9999.0, above every release's): BuildTools'
# release mode (ReleaseMode) makes that one build the real game (the package that LoneWolfArena/tools/release_identity.txt
# names) with live writes on, through this worktree's uwrun.sh. Then:
#  - build_apk.sh's own checks passed: the APK is the real game's with the stand-in version, signed with the
#    stand-in key, and holds the stand-in keys (IL2CPP's metadata); the APK is deleted at once (it is never
#    installed anywhere);
#  - no slot's project is left the real game's or with the live-writes define (ReleaseMode puts both back);
#  - no stand-in value (the save secret, the stand-in certificate's SHA-256, the key's password; as UTF-8 and as
#    UTF-16 text, as a .NET assembly keeps its strings) is left where a build writes: the slots, the Gradle home,
#    the worktree's project and the copy, Unity's and the Unity CLI's folders and per-user folders, the
#    temporary folders. Each file there written since the stand-in values were made is read (an older one
#    cannot hold them), and what a zip file (nested ones too) or a gzip file holds; only where one was found
#    is printed, never a value.
# A long run (an IL2CPP build for both ABIs: 10 to 30 minutes) that holds a slot and leaves it cold (its next
# build compiles IL2CPP again: about 8 minutes): start it in the background and poll its output. Run it before
# the first real release build, and after any change to the fence (build_apk.sh, uwrun.sh, BuildTools) or to Unity.
#
#   UW_ENV=<env.sh> bash Tools/test_release_fence.sh
#
# Exit code 0: the fence holds; 1: a check failed (each printed); 3: setup problem.
set -uo pipefail
here="$(cd "$(dirname "$0")" && pwd -P)"
project="$(cd "$here/.." && pwd -P)"
say() { echo "test_release_fence: $*"; }
[ -n "${UW_ENV:-}" ] && [ -f "$UW_ENV" ] || { say "set UW_ENV to this machine's env.sh"; exit 3; }
# (nothing of the machine's key folder: neither the caller's variables nor env.sh's)
unset LW_KEY_DIR LW_KEY_ALIAS LW_EXTRA_SIGNERS LW_SAVE_SECRET LW_KEYSTORE LW_KEY_PASS UW_RELEASE_KEYS UW_RELEASE_KEYS_FD
# (the machine's tools, and its settings for uwrun: env.sh's alone count, THE MACHINE in AGENTS.txt)
TOOLVARS="UNITY_VERSION UNITY_EDITOR UNITY_CLI DOTNET UW_HOME UW_SLOT_DIR UW_SLOTS UW_EDITORS_MAX UNITY_ANDROID
  ANDROID_SDK_ROOT ANDROID_NDK_ROOT ANDROID_JDK ANDROID_BUILD_TOOLS DO_NOT_TRACK UNITY_NO_BANNER UNITY_NON_INTERACTIVE
  UNITY_NO_PAGER DOTNET_CLI_TELEMETRY_OPTOUT DOTNET_NOLOGO DOTNET_SKIP_FIRST_TIME_EXPERIENCE GRADLE_OPTS UW_GRADLE_HOME
  UW_MIN_FREE_MB UW_EDITOR_MB UW_EDITOR_START_S UW_APK_MAX UW_JOB_WORKERS UW_GRADLE_HEAP_MB UW_PRIORITY_LANES
  UW_PRIORITY_AGE_S UW_RUN_LOG"
since="$(date +%s)"   # (before any stand-in value exists)
T="$(mktemp -d)" || { say "no temporary folder (mktemp failed)"; exit 3; }
[ -n "$T" ] && [ -d "$T" ] || { say "no temporary folder (mktemp failed)"; exit 3; }
chmod 700 "$T"
cleanup() { rm -rf -- "${T:?}"; }
trap cleanup EXIT
trap 'say "interrupted"; exit 130' INT TERM HUP

# This run's env.sh: the machine's tools (read in a subshell), the stand-in key folder, this worktree's uwrun.
(
  # (the machine's settings from env.sh alone, as uwrun takes them)
  unset UW_SLOTS UW_EDITORS_MAX UW_MIN_FREE_MB UW_EDITOR_MB UW_EDITOR_START_S UW_APK_MAX UW_JOB_WORKERS \
    UW_GRADLE_HEAP_MB UW_PRIORITY_LANES UW_PRIORITY_AGE_S UW_RUN_LOG
  # shellcheck disable=SC1090
  . "$UW_ENV"
  for v in $TOOLVARS; do
    [ -n "${!v:-}" ] && printf 'export %s=%q\n' "$v" "${!v}"
  done
  printf 'export LW_KEY_DIR=%q\nexport UW_LAUNCHER=%q\n' "$T/keys" "$T/uwrun"
) > "$T/env.sh" || { say "cannot read $UW_ENV"; exit 3; }
grep -q '^export LW_KEY_DIR=' "$T/env.sh" && [ "$(grep -c '^export LW_KEY_DIR=' "$T/env.sh")" = 1 ] \
  || { say "the run's env.sh does not name the stand-in key folder alone"; exit 3; }
printf '#!/usr/bin/env bash\nexport UW_ENV=%q\nexec bash %q "$@"\n' "$T/env.sh" "$here/uwrun.sh" > "$T/uwrun"
chmod 755 "$T/uwrun"
# shellcheck disable=SC1090,SC1091
. "$T/env.sh"
for v in UW_SLOT_DIR ANDROID_JDK; do
  [ -n "${!v:-}" ] || { say "$v is not set in $UW_ENV"; exit 3; }
done

# The stand-in key folder, as the Godot build makes the real one: a key with one password, a 48-hex-digit secret.
mkdir -m 700 "$T/keys"
(umask 077
  head -c 24 /dev/urandom | base64 | tr -dc 'A-Za-z0-9' > "$T/keys/release.pass"
  head -c 24 /dev/urandom | od -An -tx1 | tr -d ' \n' > "$T/keys/save_secret")
"$ANDROID_JDK/bin/keytool" -genkeypair -noprompt -keystore "$T/keys/release.keystore" -alias lonewolf -keyalg RSA \
  -keysize 2048 -validity 2 -storepass:file "$T/keys/release.pass" -keypass:file "$T/keys/release.pass" \
  -dname "CN=Stand-in Release Fence Test" > /dev/null 2>&1 || { say "keytool could not make the stand-in key"; exit 3; }
# (the SHA-256 of the releases' save secret, which build_apk.sh asks for beside the project: here the stand-in's)
mkdir -p "$T/tools"
sha256sum < "$T/keys/save_secret" | cut -c1-64 > "$T/tools/save_secret.sha256"
# (its certificate's SHA-256, one of the game's signers: build_apk.sh prints it, as the Godot build does; it is
# public in every APK the key signs, but here it marks the build files made from the keys)
"$ANDROID_JDK/bin/keytool" -list -v -keystore "$T/keys/release.keystore" -alias lonewolf \
  -storepass:file "$T/keys/release.pass" 2> /dev/null | grep -m1 "SHA256:" | sed 's/.*SHA256: *//' | tr -d ':' \
  | tr 'A-F' 'a-f' > "$T/keys/fingerprint"
grep -qxE '[0-9a-f]{64}' "$T/keys/fingerprint" || { say "keytool could not read the stand-in certificate"; exit 3; }
# (whose release it is, which build_apk.sh asks for beside the project: the game's package, the stand-in's certificate)
GAME="$(sed -n 's/^package //p' "$here/../../tools/release_identity.txt")"
[ -n "$GAME" ] || { say "LoneWolfArena/tools/release_identity.txt names no package"; exit 3; }
printf 'package %s\ncertificate %s\n' "$GAME" "$(cat "$T/keys/fingerprint")" > "$T/tools/release_identity.txt"

# The copy of the project, as it is (the test app's: the release mode makes the build the real game) and, until
# the data lane's Scripts/App/BuildKeys.cs exists, a stand-in of its declaring half that the game keeps.
mkdir -p "$T/proj" "$T/out"
for part in Assets Packages ProjectSettings; do
  cp -a "$project/$part" "$T/proj/" || { say "cannot copy $part"; exit 3; }
done
# (a release is built from a commit and nothing beside it: build_apk.sh's check_java_log, uwrun's THE COMMIT. So the copy is a
# repository of its own with one commit, whose git ignores every file here: none counts as a change of it)
git init -q "$T/proj" && mkdir -p "$T/proj/.git/info" && echo '*' > "$T/proj/.git/info/exclude" \
  && git -C "$T/proj" -c user.name=stand-in -c user.email=stand-in -c commit.gpgsign=false -c core.hooksPath=/dev/null \
    commit -q --allow-empty -m "stand-in" || { say "git could not give the copy a commit"; exit 3; }
declaring="$T/proj/Assets/WolfArena/Scripts/App/BuildKeys.cs"
if [ ! -f "$declaring" ]; then
  say "(no Scripts/App/BuildKeys.cs yet: the copy gets a stand-in of the data lane's declaring half)"
  cat > "$declaring" << 'EOF'
// A STAND-IN of the data lane's declaring half (Tools/test_release_fence.sh, in its copy of the project only).
namespace WolfArena.App
{
    public static partial class BuildKeys
    {
        public static readonly string SAVE_SECRET;
        public static readonly string[] SIGNERS;
        public static int Kept;
        static BuildKeys()
        {
            string secret = "dev";
            string[] signers = new string[0];
            Release(ref secret, ref signers);
            SAVE_SECRET = secret;
            SIGNERS = signers;
        }
        static partial void Release(ref string saveSecret, ref string[] signers);

        // (the game uses its keys: so the player keeps them)
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Keep() => Kept = SAVE_SECRET.Length + SIGNERS.Length;
    }
}
EOF
fi

# The build.
say "building $GAME with the stand-in keys (Tools/build_apk.sh --release; long) ..."
started=$(date +%s)
# (build_apk.sh builds in a folder of its own under TMPDIR, build_apk.XXXXXX: the ones there before it)
build_dirs() { find "${TMPDIR:-/tmp}" -maxdepth 1 -name "build_apk.*" -print 2> /dev/null | sort; }
dirs_before="$(build_dirs)"
env UW_ENV="$T/env.sh" bash "$here/build_apk.sh" --release --version-code 1000 --version-name 9999.0 "$T/proj" \
  "$T/out/release.apk" > "$T/build.out" 2>&1
rc=$?
FAILS=0
# Its output names no secret (uwrun shows a key's value in Unity's lines as <release key>); the certificate's
# SHA-256 (build_apk.sh's "release key" line) is shown here by name, so that this output holds no stand-in value.
python3 - "$T/keys" "$T/build.out" << 'PY' || FAILS=$((FAILS + 1))
import sys

keys, out = sys.argv[1], sys.argv[2]
text = open(out, "rb").read()
bad = 0
for name in ("save_secret", "release.pass"):
    value = open(keys + "/" + name, "rb").read().strip()
    if value in text:
        print("test_release_fence: FAILED: the build's output shows the stand-in " + name)
        bad = 1
    text = text.replace(value, b"<the stand-in " + name.encode() + b">")
fp = open(keys + "/fingerprint", "rb").read().strip()
text = text.replace(fp, b"<the stand-in certificate's SHA-256>")
open(out, "wb").write(text)
if not bad:
    print("test_release_fence: ok: the build's output shows no stand-in secret")
sys.exit(bad)
PY
sed 's/^/  | /' "$T/build.out"
if [ "$rc" = 0 ] && [ -s "$T/out/release.apk" ]; then
  say "ok: the release build passed build_apk.sh's checks: $GAME 9999.0 (versionCode 1000), the stand-in key signs it and the stand-in keys are in it ($(($(date +%s) - started)) s)"
else
  say "FAILED: the release build (exit $rc)"
  FAILS=$((FAILS + 1))
fi
rm -f -- "$T/out/release.apk"
left_dirs="$(comm -13 <(printf '%s\n' "$dirs_before") <(build_dirs) | grep -c .)"
if [ "$left_dirs" != 0 ]; then
  say "FAILED: build_apk.sh left its build folder in ${TMPDIR:-/tmp}"
  FAILS=$((FAILS + 1))
fi
if [ -n "$(ls -A "$T/out")" ]; then
  say "FAILED: something is left beside <out.apk>: $(ls -A "$T/out" | tr '\n' ' ')"
  FAILS=$((FAILS + 1))
fi
slot="$(sed -n 's/^uwrun: slot \([0-9]*\): .*/\1/p' "$T/build.out" | head -1)"
if [ -n "$slot" ]; then
  if [ -e "$UW_SLOT_DIR/$slot/uwrun-release.wipe" ] || [ -e "$UW_SLOT_DIR/$slot/Assets/WolfArena/Scripts/App/BuildKeys.Release.cs" ]; then
    say "FAILED: slot $slot still holds the keys file or its mark"
    FAILS=$((FAILS + 1))
  else
    say "ok: slot $slot holds no keys file and no mark"
  fi
  # (ReleaseMode stamps the real game's package, version and live-writes define for that one build and puts the
  # project back after it: the slot's project is the test app's again, without the define)
  settings="$UW_SLOT_DIR/$slot/ProjectSettings/ProjectSettings.asset"
  if grep -qxF "    Android: $GAME" "$settings" || grep -qF WA_LIVE_WRITES "$settings"; then
    say "FAILED: slot $slot's project was left the real game's or with the live-writes define (ReleaseMode.Restore)"
    FAILS=$((FAILS + 1))
  else
    say "ok: slot $slot's project is the test app's again, without the live-writes define"
  fi
fi

# Where a build writes: nowhere may a stand-in value be left (the stand-in key folder itself aside). A file that
# holds one was written after the values were made: so of every file there, those changed since (ctime, which
# neither a copy nor an unpacked archive sets back) are read.
roots=("$UW_SLOT_DIR" "${UW_GRADLE_HOME:-$UW_SLOT_DIR/gradle}" "$project" "$T" "/tmp")
[ -n "${TMPDIR:-}" ] && roots+=("$TMPDIR")
for v in UNITY_EDITOR UNITY_CLI; do
  [ -n "${!v:-}" ] && roots+=("$(dirname "${!v}")")
done
for d in "$HOME/.config/unity3d" "$HOME/.cache" "$HOME/.local/share/unity3d" "$HOME/.unity" "$HOME/.gradle" \
  "$HOME/.android" "$HOME/.dotnet" /var/tmp; do
  [ -d "$d" ] && roots+=("$d")
done
# (what the repository says in the open of a real certificate is no trace of the build)
rm -f -- "$T/tools/release_identity.txt"
say "looking for the stand-in values in ${roots[*]} (the stand-in key folder aside) ..."
python3 - "$T/keys" "$since" "${roots[@]}" << 'PY'
import gzip
import io
import os
import stat
import sys
import zipfile
import zlib

keys = os.path.realpath(sys.argv[1])
since = float(sys.argv[2]) - 2
values = []
for name in ("save_secret", "fingerprint", "release.pass"):
    with open(os.path.join(keys, name), "rb") as f:
        value = f.read().strip()
    if len(value) < 16:
        sys.exit("test_release_fence: FAILED: the stand-in %s is missing" % name)
    values.append((name, value))
needles = []
for name, value in values:
    needles.append((name, value))
    needles.append((name + " (UTF-16)", value.decode("ascii").encode("utf-16-le")))
longest = max(len(n) for _, n in needles)


def stream_finds(f):  # the needles found in a stream
    hits, tail = set(), b""
    while True:
        chunk = f.read(1 << 22)
        if not chunk:
            return hits
        block = tail + chunk
        hits.update(what for what, needle in needles if needle in block)
        tail = block[-longest:]


def zip_finds(z, where, depth):  # (where, what) for the needles in a zip file's members, and in zips in it
    hits = []
    for info in z.infolist():
        if info.is_dir():
            continue
        with z.open(info) as m:
            hits += [(where + "!" + info.filename, what) for what in stream_finds(m)]
        if depth < 2 and info.file_size <= (256 << 20):
            with z.open(info) as m:
                inner = m.read(4) == b"PK\x03\x04"
            if inner:
                with zipfile.ZipFile(io.BytesIO(z.read(info))) as nested:
                    hits += zip_finds(nested, where + "!" + info.filename, depth + 1)
    return hits


found, inodes, walked, read, done = [], set(), 0, 0, []
for root in sys.argv[3:]:
    root = os.path.realpath(root)
    if not os.path.isdir(root) or any(root == r or root.startswith(r + os.sep) for r in done):
        continue
    done.append(root)
    for d, subdirs, names in os.walk(root):
        # (no key folder is opened: neither the stand-in one nor one named as the machine's)
        subdirs[:] = [s for s in subdirs if s != ".lonewolf" and os.path.join(d, s) != keys]
        for n in names:
            p = os.path.join(d, n)
            try:
                st = os.lstat(p)
            except OSError:
                continue
            if not stat.S_ISREG(st.st_mode) or (st.st_dev, st.st_ino) in inodes:
                continue
            inodes.add((st.st_dev, st.st_ino))
            walked += 1
            if max(st.st_ctime, st.st_mtime) < since:
                continue
            read += 1
            # (as text, and inside a zip file such as an APK, an aar or a jar, or a gzip file, where it may be
            # compressed)
            try:
                with open(p, "rb") as f:
                    found += ["%s: %s" % (p, what) for what in stream_finds(f)]
                    f.seek(0)
                    magic = f.read(4)
                if magic == b"PK\x03\x04":
                    with zipfile.ZipFile(p) as z:
                        found += ["%s: %s" % hit for hit in zip_finds(z, p, 1)]
                elif magic[:2] == b"\x1f\x8b":
                    with gzip.open(p, "rb") as g:
                        found += ["%s (gunzipped): %s" % (p, what) for what in stream_finds(g)]
            except (OSError, zipfile.BadZipFile, RuntimeError, NotImplementedError, EOFError, zlib.error, ValueError):
                pass
for line in sorted(set(found)):
    print("test_release_fence: FAILED: a stand-in value is left in " + line)
print("test_release_fence: %s: read the %d files written since the stand-in values were made, of %d"
      % ("FAILED" if found else "ok: no stand-in value anywhere", read, walked))
sys.exit(1 if found else 0)
PY
[ $? = 0 ] || FAILS=$((FAILS + 1))

if [ "$FAILS" = 0 ]; then
  say "OK: the release fence holds (the stand-in key folder, the copy and the run's env.sh are deleted now)"
  exit 0
fi
say "FAILED ($FAILS)"
exit 1
