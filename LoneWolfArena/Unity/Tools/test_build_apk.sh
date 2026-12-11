#!/usr/bin/env bash
# Tests Tools/build_apk.sh without Unity and without the game's key: its release signing, the signature,
# APK and contents checks, and the package guards, on a debug APK that `uwrun apk` made, with a throwaway
# key made here (the key folder in env.sh is never read). A stand-in for uwrun hands the script that APK,
# so the whole script runs too: it also looks, while the build runs, for any copy of the release keys where
# build_apk.sh works or delivers (the keys must reach uwrun on a pipe alone), and <out.apk> in a git work
# tree is refused unless git ignores it. Takes a few seconds.
#
#   UW_ENV=<env.sh> Tools/test_build_apk.sh [debug.apk]     (default: slot 1's last `uwrun apk` build)
#
# Exit code: 0 all passed, 1 a test failed, 3 setup problem (env.sh, the APK or a tool missing).
set -uo pipefail
here="$(cd "$(dirname "$0")" && pwd -P)"
[ -n "${UW_ENV:-}" ] && [ -f "$UW_ENV" ] || { echo "test_build_apk: set UW_ENV to this machine's env.sh"; exit 3; }
# shellcheck disable=SC1090
. "$UW_ENV"
APK="${1:-${UW_SLOT_DIR:-}/1/Builds/WolfArena.apk}"
[ -f "$APK" ] || { echo "test_build_apk: no debug APK at '$APK': give one made by uwrun apk"; exit 3; }
# shellcheck source=build_apk.sh
. "$here/build_apk.sh"
set +e
setup_tools || exit 3
LICENCES="$here/../Assets/WolfArena/Licences.txt"

# (everything the test makes goes into a fresh temporary folder: with none (a full disk, a TMPDIR that is not
# there) its paths would be the machine's own)
WORK="$(mktemp -d)" || { echo "test_build_apk: no temporary folder (mktemp failed)"; exit 3; }
[ -n "$WORK" ] && [ -d "$WORK" ] || { echo "test_build_apk: no temporary folder (mktemp failed)"; exit 3; }
trap 'rm -rf -- "${WORK:?}"' EXIT
FAILS=0
expect() {  # <0|fail> <name> <command...>: runs the command, wants exit 0 or a failure
  local want="$1" name="$2" rc
  shift 2
  "$@" > "$WORK/out.txt" 2>&1
  rc=$?
  cat "$WORK/out.txt" >> "$WORK/all.txt"
  if { [ "$want" = 0 ] && [ "$rc" = 0 ]; } || { [ "$want" = fail ] && [ "$rc" != 0 ]; }; then
    echo "ok: $name"
  else
    echo "FAILED: $name (exit $rc)"
    grep -v '^Picked up' "$WORK/out.txt" | tail -5 | sed 's/^/    /'
    FAILS=$((FAILS + 1))
  fi
}
said() {  # <name> <text>: the last command's output holds the text
  if grep -qF -- "$2" "$WORK/out.txt"; then echo "ok: $1"; else echo "FAILED: $1 (no '$2')"; FAILS=$((FAILS + 1)); fi
}

# A throwaway key as the Godot build makes the real one: one password (no newline) for store and key.
mkdir -m 700 "$WORK/keys"
head -c 24 /dev/urandom | base64 | tr -dc 'A-Za-z0-9' > "$WORK/keys/release.pass"
"$KEYTOOL" -genkeypair -noprompt -keystore "$WORK/keys/release.keystore" -alias lonewolf -keyalg RSA \
  -keysize 2048 -validity 2 -storepass:file "$WORK/keys/release.pass" -keypass:file "$WORK/keys/release.pass" \
  -dname "CN=Throwaway Test Key" > /dev/null 2>&1 || { echo "test_build_apk: keytool could not make a key"; exit 3; }
KS="$WORK/keys/release.keystore"
PASS="$WORK/keys/release.pass"
printf 'not-the-password' > "$WORK/wrong.pass"
FP="$(key_fingerprint "$KS" "$PASS" lonewolf)"
[[ "$FP" =~ ^[0-9a-f]{64}$ ]] && echo "ok: the key's fingerprint is read with the password from its file" \
  || { echo "FAILED: key_fingerprint"; FAILS=$((FAILS + 1)); }
expect fail "a wrong password reads no fingerprint" key_fingerprint "$KS" "$WORK/wrong.pass" lonewolf

# The package guards.
expect fail "--release refuses the test package" package_allowed 1 com.lonewolf.arena.unity
expect fail "the real game's package needs --release" package_allowed 0 com.lonewolf.arena
expect 0 "a test build of the test package" package_allowed 0 com.lonewolf.arena.unity
expect 0 "a release build of the real package" package_allowed 1 com.lonewolf.arena

# The checks on the debug APK.
expect 0 "the debug APK carries Unity's debug key" check_signature "$APK" ""
expect fail "the debug APK is not the release key" check_signature "$APK" "$FP"
expect 0 "the debug APK passes the APK checks" check_apk "$APK" com.lonewolf.arena.unity
expect fail "the APK check wants the expected package" check_apk "$APK" com.lonewolf.arena
expect 0 "every part of the APK is named in Licences.txt" check_contents "$APK" "$LICENCES" "$WORK"
grep -v "In the APK: kotlin\.\* kotlinx\.coroutines\.\*" "$LICENCES" > "$WORK/no_kotlin.txt"
expect fail "a Java library missing from Licences.txt fails the build" check_contents "$APK" "$WORK/no_kotlin.txt" "$WORK"
said "  ... and the failure names it" "kotlinx.coroutines"
sed 's/ libgame\.so / /' "$LICENCES" > "$WORK/no_libgame.txt"
expect fail "a native library missing from Licences.txt fails the build" check_contents "$APK" "$WORK/no_libgame.txt" "$WORK"
said "  ... and the failure names it" "libgame.so"
printf '%s\n' "  In the APK: com.lonewolf.* stray" > "$WORK/bad_token.txt"
expect fail "a malformed 'In the APK:' token fails" check_contents "$APK" "$WORK/bad_token.txt" "$WORK"

# Release signing with the throwaway key.
expect 0 "apksigner re-signs with the key, the password from its file" \
  sign_release "$APK" "$WORK/signed.apk" "$KS" "$PASS" lonewolf
expect 0 "the re-signed APK's only signer is the key" check_signature "$WORK/signed.apk" "$FP"
expect fail "the re-signed APK no longer carries the debug key" check_signature "$WORK/signed.apk" ""
expect 0 "the re-signed APK stays aligned and passes the APK checks" check_apk "$WORK/signed.apk" com.lonewolf.arena.unity
expect fail "a wrong password signs nothing (and never waits for a prompt)" \
  timeout 120 bash -c '. "$1"; set +e; setup_tools && sign_release "$2" "$3" "$4" "$5" lonewolf' _ \
  "$here/build_apk.sh" "$APK" "$WORK/bad.apk" "$KS" "$WORK/wrong.pass"
[ ! -e "$WORK/bad.apk" ] && echo "ok:   ... and leaves no APK" || { echo "FAILED: a failed signing left an APK"; FAILS=$((FAILS + 1)); }

# THE RELEASE FENCE: the release keys (the Godot build's build_keys.gd) from the key folder: the save secret as the
# Godot build reads it, the signers, the keys file uwrun takes (it compiles with its declaring half and gives the
# values), and that the APK holds them. Stand-in values only.
hex() { head -c "$1" /dev/urandom | od -An -tx1 | tr -d ' \n'; }
SECRET="$(hex 24)"
printf '%s\n' "$SECRET" > "$WORK/keys/save_secret"   # (as the Godot build makes it: 48 hex digits, a newline)
chmod 600 "$WORK/keys/save_secret"
equal() {  # <name> <want> <got>
  if [ "$2" = "$3" ]; then echo "ok: $1"; else echo "FAILED: $1"; FAILS=$((FAILS + 1)); fi
}
equal "the save secret is read as the Godot build reads it" "$SECRET" "$(read_save_secret "$WORK/keys/save_secret" 2> /dev/null)"
printf ' %s \n%s\n\n' "${SECRET:0:20}" "${SECRET:20}" > "$WORK/spaced_secret"
equal "  ... its spaces and newlines removed, as tools/build_apk.sh does" "$SECRET" "$(read_save_secret "$WORK/spaced_secret" 2> /dev/null)"
printf '%s\n' "${SECRET:0:31}" > "$WORK/short_secret"
expect fail "a save secret shorter than 32 characters stops the build" read_save_secret "$WORK/short_secret"
said "  ... saying why" "shorter than 32 characters"
grep -qF -- "${SECRET:0:31}" "$WORK/out.txt" && { echo "FAILED:   ... and shows it"; FAILS=$((FAILS + 1)); } || echo "ok:   ... without showing it"
printf '%s\n' "$(tr 'a-f' 'A-F' <<< "$SECRET")" > "$WORK/upper_secret"
expect fail "a save secret that is not lower-case hex stops the build" read_save_secret "$WORK/upper_secret"
said "  ... saying why" "not 32 to 1024 hex digits"
expect fail "no save secret stops the build" read_save_secret "$WORK/keys/none"
said "  ... saying why" "never make a new one"

EXTRA="$(hex 32)"
EXTRA_COLONS="$(tr 'a-f' 'A-F' <<< "$EXTRA" | sed 's/../&:/g; s/:$//')"
equal "the signers: the release certificate's, then LW_EXTRA_SIGNERS' (colons and capitals as the Godot build takes them)" \
  "$FP $EXTRA" "$(LW_EXTRA_SIGNERS="$EXTRA_COLONS" release_signers "$FP" | tr '\n' ' ' | sed 's/ $//')"
LW_EXTRA_SIGNERS="abc" expect fail "an extra signer that is not a SHA-256 stops the build" release_signers "$FP"

release_keys_text "$SECRET" "$FP" "$EXTRA" > "$WORK/keys.cs"
printf '%s\n' \
  "// WolfArena.App.BuildKeys, its release half: GENERATED by Tools/build_apk.sh --release for one build of" \
  "// com.lonewolf.arena and written by uwrun into its build slot only, after the mirror; wiped there with every" \
  "// build file made from it after the build (PLAN 2.11). Never in a worktree, never in git." \
  "// Godot: res://build_keys.gd (LoneWolfArena/tools/build_apk.sh)." \
  "namespace WolfArena.App" "{" "    partial class BuildKeys" "    {" \
  "        static partial void Release(ref string saveSecret, ref string[] signers)" "        {" \
  "            saveSecret = \"$SECRET\";" "            signers = new string[] { \"$FP\", \"$EXTRA\" };" \
  "        }" "    }" "}" > "$WORK/keys.want"
cmp -s "$WORK/keys.cs" "$WORK/keys.want" && echo "ok: the keys file is exactly what Tools/AGENTS.txt (RELEASE BUILD) shows the data lane" \
  || { echo "FAILED: the keys file is not the form Tools/AGENTS.txt shows"; diff "$WORK/keys.want" "$WORK/keys.cs" | head -5; FAILS=$((FAILS + 1)); }
# The declaring half (what the data lane's Scripts/App/BuildKeys.cs declares; Tools/AGENTS.txt: RELEASE BUILD).
DECLARING='namespace WolfArena.App
{
    public static partial class BuildKeys
    {
        public static readonly string SAVE_SECRET;
        public static readonly string[] SIGNERS;
        static BuildKeys()
        {
            string secret = "dev";
            string[] signers = new string[0];
            Release(ref secret, ref signers);
            SAVE_SECRET = secret;
            SIGNERS = signers;
        }
        static partial void Release(ref string saveSecret, ref string[] signers);
    }
}'
if [ -x "${DOTNET:-}" ]; then
  # C# 9, warnings as errors, as Unity compiles the game: with the keys file the values, without it "dev".
  # (no build server: no compiler process outlives the test with the stand-in values)
  mkdir -p "$WORK/cs"
  printf '%s\n' '<Project Sdk="Microsoft.NET.Sdk">' '  <PropertyGroup>' '    <OutputType>Exe</OutputType>' \
    '    <TargetFramework>net8.0</TargetFramework>' '    <LangVersion>9.0</LangVersion>' '    <Nullable>disable</Nullable>' \
    '    <ImplicitUsings>disable</ImplicitUsings>' '    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>' \
    '  </PropertyGroup>' '</Project>' > "$WORK/cs/keys.csproj"
  printf '%s\n' "$DECLARING" > "$WORK/cs/BuildKeys.cs"
  printf '%s\n' 'static class Show { static void Main() { System.Console.WriteLine(WolfArena.App.BuildKeys.SAVE_SECRET'\
' + " " + string.Join(" ", WolfArena.App.BuildKeys.SIGNERS)); } }' > "$WORK/cs/Show.cs"
  cp -p "$WORK/keys.cs" "$WORK/cs/BuildKeys.Release.cs"
  equal "the keys file compiles with its declaring half (C# 9) and gives the save secret and the signers" \
    "$SECRET $FP $EXTRA" "$(cd "$WORK/cs" && "$DOTNET" run -m:1 --nologo --disable-build-servers 2> /dev/null | tail -1)"
  rm -f "$WORK/cs/BuildKeys.Release.cs"
  equal "  ... and without it the game has \"dev\" and no signers" "dev " "$(cd "$WORK/cs" && "$DOTNET" run -m:1 --nologo --disable-build-servers 2> /dev/null | tail -1)"
else
  echo "test_build_apk: (no dotnet in env.sh: the keys file's compile check is skipped)"
fi

# The keys in the APK: IL2CPP's metadata must hold every value (stdin), a missing one fails without showing any.
mkzip() {  # <out.zip> <metadata text>
  python3 -c 'import sys, zipfile
with zipfile.ZipFile(sys.argv[1], "w") as z:
    z.writestr("assets/bin/Data/Managed/Metadata/global-metadata.dat", sys.argv[2])' "$1" "$2"
}
mkzip "$WORK/keys_in.apk" "x${SECRET}x${FP}x${EXTRA}x"
mkzip "$WORK/keys_part.apk" "x${SECRET}x${FP}x"
expect 0 "an APK whose metadata holds the keys passes" bash -c '. "$1"; printf "%s\n" "$3" "$4" "$5" | check_release_keys "$2"' _ \
  "$here/build_apk.sh" "$WORK/keys_in.apk" "$SECRET" "$FP" "$EXTRA"
expect fail "an APK without one of them fails" bash -c '. "$1"; printf "%s\n" "$3" "$4" "$5" | check_release_keys "$2"' _ \
  "$here/build_apk.sh" "$WORK/keys_part.apk" "$SECRET" "$FP" "$EXTRA"
said "  ... saying so" "the release keys are not in the APK (1 of 3 values missing)"
expect fail "the debug APK holds no release keys" bash -c '. "$1"; printf "%s\n" "$3" "$4" | check_release_keys "$2"' _ \
  "$here/build_apk.sh" "$APK" "$SECRET" "$FP"
grep -qF -- "$SECRET" "$WORK/out.txt" && { echo "FAILED:   ... and shows the secret"; FAILS=$((FAILS + 1)); } || echo "ok:   ... without showing a value"
expect 0 "the debug APK is no debuggable build" check_not_debuggable "$APK"

# The whole script, with a stand-in for uwrun that hands it the debug APK. It records the keys it was given
# (whether they came on a pipe, and their SHA-256) and, while the build runs, every file in STUB_SCAN's folders
# (the out folder, the build folder's TMPDIR, the project, a git work tree) that holds the save secret or is
# named BuildKeys.Release.cs*: "leaks none" when there is none.
cat > "$WORK/uwrun" << 'EOF'
#!/usr/bin/env bash
echo "$*" >> "$STUB_LOG"
[ -n "${UW_RELEASE_KEYS:-}" ] && echo "a keys file was named (UW_RELEASE_KEYS)" >> "$STUB_LOG"
if [ -n "${UW_RELEASE_KEYS_FD:-}" ]; then
  fd="$UW_RELEASE_KEYS_FD"
  kind=pipe
  [ -p "/dev/fd/$fd" ] || kind=not-a-pipe
  text="$(cat <&"$fd"; echo x)"
  text="${text%x}"
  echo "keys $kind $(printf '%s' "$text" | sha256sum | cut -c1-64)" >> "$STUB_LOG"
  secret="$(sed -n 's/.*saveSecret = "\([0-9a-f]*\)".*/\1/p' <<< "$text")"
  leaks="$(for d in $STUB_SCAN; do
    [ -d "$d" ] || continue
    [ -n "$secret" ] && grep -rlaF -- "$secret" "$d"
    find "$d" -name 'BuildKeys.Release.cs*'
  done 2> /dev/null | sort -u | tr '\n' ' ')"
  echo "leaks ${leaks:-none}" >> "$STUB_LOG"
else
  echo "no keys" >> "$STUB_LOG"
fi
[ "$1" = apk ] && cp "$STUB_APK" "$3"
EOF
chmod +x "$WORK/uwrun"
{
  printf 'ANDROID_BUILD_TOOLS=%q\nANDROID_JDK=%q\n' "$ANDROID_BUILD_TOOLS" "$ANDROID_JDK"
  printf 'UW_LAUNCHER=%q\nLW_KEY_DIR=%q\n' "$WORK/uwrun" "$WORK/keys"
} > "$WORK/env.sh"
export STUB_APK="$APK" STUB_LOG="$WORK/uwrun.log" STUB_SCAN="$WORK/out $WORK/tmp $WORK/proj $WORK/repo"
mkdir -p "$WORK/out" "$WORK/tmp"
echo "old" > "$WORK/out/game.apk"
BUILD_TMP="$WORK/tmp"   # (the TMPDIR build_apk.sh makes its build folder in)
script() {  # <0|fail> <name> <build_apk.sh arguments...>: the whole script; its output also kept in script.txt
  local want="$1" name="$2"
  shift 2
  expect "$want" "$name" env TMPDIR="$BUILD_TMP" UW_ENV="$WORK/env.sh" bash "$here/build_apk.sh" "$@"
  cat "$WORK/out.txt" >> "$WORK/script.txt"
}
nothing_left() {  # <what> : no build folder (nor anything else) of build_apk.sh's left in its TMPDIR
  [ -z "$(ls -A "$WORK/tmp")" ] && echo "ok:   ... $1" || { echo "FAILED: build_apk.sh left $(ls -A "$WORK/tmp") in its TMPDIR"; FAILS=$((FAILS + 1)); }
}
script 0 "build_apk.sh (debug) builds, checks and delivers" "$here/.." "$WORK/out/game.apk"
cmp -s "$APK" "$WORK/out/game.apk" && echo "ok:   ... the APK at <out.apk>" || { echo "FAILED: no APK delivered"; FAILS=$((FAILS + 1)); }
[ -z "$(ls -A "$WORK/out" | grep -v '^game\.apk$')" ] && echo "ok:   ... and nothing else beside it" \
  || { echo "FAILED: build files left in $WORK/out"; FAILS=$((FAILS + 1)); }
grep -q "^apk $here/\.\. $WORK/tmp/build_apk\.[A-Za-z0-9]*/unity\.apk\$" "$STUB_LOG" \
  && echo "ok:   ... built in a temporary folder of its own (TMPDIR), not beside <out.apk>" \
  || { echo "FAILED: the build folder is not a temporary one: $(head -1 "$STUB_LOG")"; FAILS=$((FAILS + 1)); }
nothing_left "and its build folder is gone"
grep -qx "no keys" "$STUB_LOG" && echo "ok:   ... and gave uwrun no keys" || { echo "FAILED: a debug build got keys"; FAILS=$((FAILS + 1)); }

# <out.apk> in a git work tree is refused unless git ignores the path (an APK is never committed; a release APK
# holds the save secret), as uwrun shot refuses a PNG there.
git init -q "$WORK/repo"
: > "$STUB_LOG"
script fail "build_apk.sh refuses an APK into a git work tree that does not ignore it" "$here/.." "$WORK/repo/game.apk"
said "  ... saying why" "the APK cannot go into the repository"
[ ! -s "$STUB_LOG" ] && echo "ok:   ... before building anything" || { echo "FAILED: it built"; FAILS=$((FAILS + 1)); }
printf '*.apk\n' > "$WORK/repo/.gitignore"
script 0 "build_apk.sh delivers into a git work tree where git ignores the APK" "$here/.." "$WORK/repo/game.apk"
[ -s "$WORK/repo/game.apk" ] && [ "$(ls -A "$WORK/repo")" = "$(printf '.git\n.gitignore\ngame.apk')" ] \
  && echo "ok:   ... the APK alone (no build folder in the work tree)" || { echo "FAILED: $(ls -A "$WORK/repo")"; FAILS=$((FAILS + 1)); }
rm -f "$WORK/repo/game.apk"
mkdir -p "$WORK/repo/tmp"
BUILD_TMP="$WORK/repo/tmp"
: > "$STUB_LOG"
script fail "build_apk.sh refuses a TMPDIR inside a git work tree for its build folder" "$here/.." "$WORK/out/game.apk"
said "  ... saying why" "is in a git work tree: set TMPDIR to a folder outside every repository"
[ ! -s "$STUB_LOG" ] && echo "ok:   ... before building anything" || { echo "FAILED: it built"; FAILS=$((FAILS + 1)); }
[ -z "$(ls -A "$WORK/repo/tmp")" ] && echo "ok:   ... and leaves nothing there" || { echo "FAILED: left $(ls -A "$WORK/repo/tmp")"; FAILS=$((FAILS + 1)); }
rmdir "$WORK/repo/tmp"
BUILD_TMP="$WORK/tmp"
# A fast test APK (WA_FAST: ARM64 alone, IL2CPP's C++ Debug) is uwrun's alone: this build is the full one (both
# ARM libraries, checked), and a release build is never a fast build.
: > "$STUB_LOG"
WA_FAST=1 script fail "build_apk.sh refuses WA_FAST (it is the full build)" "$here/.." "$WORK/out/fast.apk"
said "  ... saying where a fast test APK comes from" "a fast test APK is \`uwrun apk <worktree> <out.apk> fast\`"
[ ! -s "$STUB_LOG" ] && echo "ok:   ... before building anything" || { echo "FAILED: it built"; FAILS=$((FAILS + 1)); }
WA_FAST=1 script fail "build_apk.sh --release refuses WA_FAST" --release "$here/.." "$WORK/out/rel.apk"
said "  ... saying why" "a release build is never a fast build"
[ ! -s "$STUB_LOG" ] && echo "ok:   ... before the key folder is read or anything is built" || { echo "FAILED: it built"; FAILS=$((FAILS + 1)); }
WA_FAST=0 script 0 "build_apk.sh with WA_FAST=0 builds as without it" "$here/.." "$WORK/out/game.apk"
grep -q "^apk " "$STUB_LOG" && ! grep -q " fast$" "$STUB_LOG" && echo "ok:   ... a full build" || { echo "FAILED: $(head -1 "$STUB_LOG")"; FAILS=$((FAILS + 1)); }
: > "$STUB_LOG"
script fail "build_apk.sh --release refuses the test package" --release "$here/.." "$WORK/out/rel.apk"
said "  ... saying why" "only for com.lonewolf.arena"
[ ! -s "$STUB_LOG" ] && echo "ok:   ... before building anything" || { echo "FAILED: it built"; FAILS=$((FAILS + 1)); }
# A project that claims the real package but builds the test one: the keys must have a declaring half and a
# save secret of 32+ characters before anything is built; then the APK is checked before signing.
mkdir -p "$WORK/proj/ProjectSettings" "$WORK/proj/Assets/WolfArena/Scripts/App"
touch "$WORK/proj/ProjectSettings/ProjectVersion.txt"
cp "$LICENCES" "$WORK/proj/Assets/WolfArena/Licences.txt"
printf 'PlayerSettings:\n  applicationIdentifier:\n    Android: com.lonewolf.arena\n  buildNumber:\n' \
  > "$WORK/proj/ProjectSettings/ProjectSettings.asset"
: > "$STUB_LOG"
script fail "build_apk.sh --release needs the keys' declaring half (the data lane's BuildKeys.cs)" --release "$WORK/proj" "$WORK/out/rel.apk"
said "  ... saying which" "static partial void Release(ref string saveSecret, ref string[] signers);"
[ ! -s "$STUB_LOG" ] && echo "ok:   ... before building anything" || { echo "FAILED: it built"; FAILS=$((FAILS + 1)); }
printf '%s\n' "$DECLARING" > "$WORK/proj/Assets/WolfArena/Scripts/App/BuildKeys.cs"
cp -p "$WORK/keys/save_secret" "$WORK/save_secret.kept"
cp -p "$WORK/short_secret" "$WORK/keys/save_secret"
script fail "build_apk.sh --release stops at a save secret shorter than 32 characters" --release "$WORK/proj" "$WORK/out/rel.apk"
said "  ... saying why" "shorter than 32 characters"
[ ! -s "$STUB_LOG" ] && echo "ok:   ... before building anything" || { echo "FAILED: it built"; FAILS=$((FAILS + 1)); }
cp -p "$WORK/save_secret.kept" "$WORK/keys/save_secret"
release_keys_text "$SECRET" "$FP" > "$WORK/keys.expected"
# (<out.apk> in a git work tree that ignores it: the keys must never be there, nor beside it, nor in the build
# folder, while uwrun waits and builds)
: > "$STUB_LOG"
script fail "build_apk.sh --release signs only an APK of com.lonewolf.arena" --release "$WORK/proj" "$WORK/repo/rel.apk"
said "  ... saying why" "not signed"
[ ! -e "$WORK/repo/rel.apk" ] && echo "ok:   ... and delivers nothing" || { echo "FAILED: an APK was delivered"; FAILS=$((FAILS + 1)); }
grep -qxF "keys pipe $(sha256sum < "$WORK/keys.expected" | cut -c1-64)" "$STUB_LOG" \
  && echo "ok:   ... uwrun was given the keys on a pipe: the save secret and the release certificate" \
  || { echo "FAILED: uwrun was not given the expected keys on a pipe: $(grep '^keys' "$STUB_LOG")"; FAILS=$((FAILS + 1)); }
! grep -q "UW_RELEASE_KEYS" "$STUB_LOG" && echo "ok:   ... and no keys file named" || { echo "FAILED: a keys file was named"; FAILS=$((FAILS + 1)); }
grep -qx "leaks none" "$STUB_LOG" \
  && echo "ok:   ... and while it built no file held the keys in the work tree, beside <out.apk>, in the build folder or the project" \
  || { echo "FAILED: the keys were on disk during the build: $(grep '^leaks' "$STUB_LOG")"; FAILS=$((FAILS + 1)); }
[ -z "$(find "$WORK/out" "$WORK/repo" "$WORK/tmp" -name 'BuildKeys.Release.cs*')" ] && ! grep -rqaF -- "$SECRET" "$WORK/repo" "$WORK/tmp" \
  && echo "ok:   ... nor after it" || { echo "FAILED: the keys are left after the build"; FAILS=$((FAILS + 1)); }
nothing_left "and its build folder is gone"
script fail "build_apk.sh refuses a debug build of the real package" "$WORK/proj" "$WORK/out/dbg.apk"

if grep -qF -- "$(cat "$PASS")" "$WORK/all.txt"; then
  echo "FAILED: the key's password appeared in the output"
  FAILS=$((FAILS + 1))
else
  echo "ok: the password never appears in any output"
fi
if grep -qF -- "$SECRET" "$WORK/script.txt" || grep -qF -- "${SECRET:0:31}" "$WORK/script.txt"; then
  echo "FAILED: the save secret appeared in build_apk.sh's output"
  FAILS=$((FAILS + 1))
else
  echo "ok: the save secret never appears in build_apk.sh's output"
fi
if [ "$FAILS" = 0 ]; then
  echo "test_build_apk: OK"
  exit 0
fi
echo "test_build_apk: FAILED ($FAILS)"
exit 1
