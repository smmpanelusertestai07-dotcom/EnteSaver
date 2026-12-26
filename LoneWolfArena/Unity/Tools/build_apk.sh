#!/usr/bin/env bash
# The integrator's APK build of the Unity game: the same build as `uwrun apk` (the same slot tool, the same
# project settings check, the same options, always Unity's debug key), then the checks
# LoneWolfArena/tools/build_apk.sh makes for the Godot game: the signature, the package, version and SDK
# levels, both ARM libraries, the permissions (nothing beyond the game's list), no hardware that a phone must
# have, and with the Godot build's own two checks (LoneWolfArena/tools/qa: check_manifest.py, check_libs.py) no
# file of the game in a backup or a transfer to another phone, no clear text, no part of the app but the launcher
# open to other apps, 16 KB pages inside every 64-bit library; and that every Java package and native library in
# the APK is named in Assets/WolfArena/Licences.txt. The app's first line in the phone's log must name the commit it
# was built from and its build number (a release: a commit, with no change beside it), and a release, like a test APK
# built with WA_HARDEN=1, must log nothing of what a player types (check_java_log).
#
#   Tools/build_apk.sh <worktree> <out.apk>                                                       a test build
#   Tools/build_apk.sh --release --version-code <n> --version-name <x.y.z> <worktree> <out.apk>   the release
#   Tools/build_apk.sh --live-test --accounts <id>[,<id>...] <worktree> <out-LIVETEST.apk>      the live-test build
#   Tools/build_apk.sh --test-world <file with the address> <worktree> <out-TESTWORLD.apk>      the test-world build
#   Tools/build_apk.sh --test-world <file with the address> --test-money <worktree> <out-MONEY-TESTWORLD.apk>   .. with money
#
# The APK is built and checked in a temporary folder of its own (mode 700; never inside a git work tree) and
# lands at <out.apk> only when every check passes (an older file at <out.apk> is removed first, so a failed
# build never leaves one that looks new). <out.apk> is refused inside a git work tree unless git ignores that
# path (as uwrun shot refuses a PNG there): an APK is never committed, and a release APK holds the save secret.
# The project always holds the test app (com.lonewolf.arena.unity, ProjectSetup.AndroidId; a project that holds
# the real game's package is refused): BuildTools stamps each build's package, version name and versionCode
# (ReleaseMode: THE ONE RELEASE SWITCH). Test builds: com.lonewolf.arena.unity with BuildInfo.UnityVersionCode
# (1000 + n), Unity's debug key (no --release); the key folder is never read. WA_FAST (a fast test APK: ARM64
# alone, IL2CPP's C++ Debug) is refused: this is the full build, whose checks want both ARM libraries (a fast test
# APK is `uwrun apk <worktree> <out.apk> fast`), and a release build is never a fast build. WA_NO_PACING (a test APK
# without Android's frame pacing: `uwrun apk <worktree> <out.apk> nopacing`) is refused alike: every build made here
# paces its frames.
# --release (THE RELEASE FENCE, PLAN 2.11; Tools/AGENTS.txt: RELEASE BUILD): the real game, com.lonewolf.arena (the
# carry-over rehearsal and the switch-over), with the Android versionCode and version name given here (never from
# the environment): the code above every code the game went out with and at most 1000, the name 2 to 4 plain
# numbers not below the last release's (the project's BuildInfo.cs: GodotReleases, UnityReleases and the rules of
# ReleaseCodeProblem and ReleaseNameProblem, which release_version_problem reads) and the name of no release of this
# game before it; anything else is refused before the key folder is read. So is a project with a change that is in no
# commit (uncommitted): a release says at its start which commit it was built from, and nothing else may be in it.
# uwrun passes them on with the keys alone (WA_RELEASE_VERSION_CODE and
# WA_RELEASE_VERSION_NAME), and BuildTools makes that one build com.lonewolf.arena with that version and the
# live-writes define (ServerConfig.LiveWrites: only the release writes to the live server); the APK must then carry
# exactly that package, code and name. The game tells its server this very name (BuildInfo.Reported: the owner's PAID
# ROOMS NEED VERSION is compared with it) and compares the owner's MINIMUM GAME VERSION with this very code. Before the APK
# leaves the machine it goes into the lists of the versions that went out (LoneWolfArena/tools/qa/release_codes.py: `add`
# writes all three, without it it says the next free code); the last lines here say so.
# From the key folder (LW_KEY_DIR in env.sh: the owner's backup of release.keystore,
# release.pass and save_secret) it takes what the Godot build compiles into its game (build_keys.gd, for
# autoload/guard.gd): the release certificate's SHA-256 (and LW_EXTRA_SIGNERS', as the Godot build) and the
# save secret (save_secret without its spaces and newlines, as the Godot build reads it: 32 or more hex
# digits, or nothing is built: PLAN 2.5d; and the one whose SHA-256 the project's repository names,
# LoneWolfArena/tools/save_secret.sha256, or nothing is built: tools/save_secret.sh, whose `record` the owner runs
# once). The key must be the releases' own: the repository names the package and the SHA-256 of the certificate,
# LoneWolfArena/tools/release_identity.txt (both public; the download site takes no other certificate), and a key with
# another one builds nothing. THE ONE SWITCH to a new package and certificate (a new name of the game) is
# LoneWolfArena/tools/qa/release_identity.py switch: it writes both there and into every place that names them.
# It hands the keys to uwrun as the text of BuildKeys.Release.cs, the release half of WolfArena.App.BuildKeys, on a
# pipe (UW_RELEASE_KEYS_FD: never a file, so no copy of the keys
# lies anywhere while uwrun waits for a slot, nor after a kill): uwrun reads it before it waits, writes the file
# only into its build slot, after the mirror (never into a worktree), and after the build wipes it and every
# build file made from it. The APK must then hold the keys (IL2CPP's metadata) and be no debuggable build;
# apksigner re-signs it with the release key (alias LW_KEY_ALIAS or "lonewolf", as for the Godot build).
# The key never goes to Unity or Gradle: they write a build's signing settings, password included, in
# plain text into the slot and Gradle's caches. apksigner and keytool read the password from its file:
# never a command line or the environment; no value from the key folder is ever printed.
# NEVER make a new key or save secret: updates signed with another key do not install over the game on
# players' phones, and another secret fails every player's signed profile.
# --live-test (THE LIVE-TEST BUILD, the sp-release lane; plan S28): the one marked test APK that may talk to the live
# server within WolfArena.Server.LiveTestBuild's rules (sign-in, the lobby's reads and a custom room's ticket only; no
# money, no paid room, no quick match), for the cloud test phones and the test accounts --accounts names (1 to 4
# account ids of 32 lower-case hex digits, joined by commas: the test phones' own accounts, never a player's). A test
# build in every other way: the test app's package and Unity's debug key; never with --release or WA_FAST, and the
# accounts come from the command line only (UW_LIVE_TEST_ACCOUNTS or WA_LIVE_TEST_ACCOUNTS in the environment or in
# env.sh is refused). uwrun gives them to that build's Editor alone, and BuildTools' release mode (ReleaseMode) makes
# that one build the live-test build: the version name BuildInfo.UnityVersionName + "-LIVETEST", the live-test define,
# the accounts in the APK, and the banner TEST BUILD - NOT FOR PLAYERS on every screen. <out.apk> must end in
# -LIVETEST.apk (and no other build's may), and the APK is delivered only when its version name ends in -LIVETEST (and
# no other build's is). The integrator alone builds it, puts it on the test phones alone and deletes it after the
# test; the download site's pack step refuses an APK whose version name ends so.
# --test-world (THE TEST-WORLD BUILD): the one marked test APK whose servers are a private test world of ours (our
# servers' code on one machine, with its own empty database, its own keys and no money) and nothing else, for the online
# test with two phones (WolfArena.Server.TestWorldBuild has its rules). <file> holds the world's address, one line
# https://<host>/<gate> (WolfArena.Core.TestWorldUrl's rule, asked here before anything is built and again by the release
# mode). The address is a secret: it comes from that file alone, never from the command line or the environment, no line
# here shows it (only https://<host hidden>), and the file may be in no git work tree that does not ignore it. uwrun gets a
# copy of it in the build folder (UW_TEST_WORLD_FILE: the path) for that build alone, and BuildTools' release mode
# (ReleaseMode) makes that one build the test-world build: an app of its own beside the others (com.lonewolf.arena.world,
# WOLF WORLD TEST on the phone; Unity's debug key), the version name BuildInfo.UnityVersionName + "-TESTWORLD", the
# test-world define, the address in the APK, and the banner TEST WORLD - NOT FOR PLAYERS on every screen. Never with
# --release, --live-test, WA_FAST or WA_NO_PACING. <out.apk> must end in -TESTWORLD.apk (and no other build's may), and
# the APK is delivered only when it is that app with that name, its version name ends in -TESTWORLD and the asked address
# is in the one text it reads at its start; an APK of any other kind that has one of these is refused (a text left over in
# a build slot would give the address away). Whoever has the APK can read the address in it: for our own phones alone,
# deleted with the world.
# --test-money after it: THE TEST-WORLD BUILD WITH MONEY, for a world whose money parts are on (server/world/CLOUDFLARE.txt):
# the same app with one define more, so that it makes the game's money calls to its own world too: test coins, paid rooms,
# cups with an entry, withdrawals that pay nothing out; only buying takes real rupees, and its pages say so. Its version name
# ends in -MONEY-TESTWORLD, its banner is TEST WORLD: TEST COINS, <out.apk> must end in -MONEY-TESTWORLD.apk, and no other
# build's name holds MONEY. uwrun gets WA_TEST_WORLD_WITH_MONEY=1 for that build alone (refused from the environment).
# Needs env.sh (UW_ENV): UW_LAUNCHER, ANDROID_BUILD_TOOLS (apksigner, aapt, aapt2, zipalign, dexdump), ANDROID_JDK.
# Tools/test_build_apk.sh tests it with a throwaway key (seconds); Tools/test_release_fence.sh makes a whole
# release build with stand-in keys and then looks for them everywhere (a long run).
set -euo pipefail

say() { echo "build_apk: $*"; }

# THE RELEASE'S IDENTITY: its Android package and the SHA-256 of the certificate it is signed with, two lines of
# LoneWolfArena/tools/release_identity.txt (the one switch for both, and for every place that names them, is in there).
IDENTITY="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd -P)/tools/release_identity.txt"
PROJECT_IDENTITY="../tools/release_identity.txt"   # (beside the project that is built, as SAVE_SECRET_SHA below)
release_identity() {  # <package | certificate> <the file>: prints it
  local value form='[0-9a-f]{64}'
  [ "$1" != package ] || form='[a-z][a-z0-9_]*(\.[a-z][a-z0-9_]*)+'
  value="$(sed -n "s/^$1 //p" "$2" 2> /dev/null)" || value=""
  [[ "$value" =~ ^$form$ ]] || { say "$2 does not name the release's $1 (one line: $1 <...>)" >&2; return 1; }
  printf '%s\n' "$value"
}
RELEASE_PACKAGE="$(release_identity package "$IDENTITY")" || exit 3
TEST_PACKAGE="com.lonewolf.arena.unity"   # (ProjectSetup.AndroidId: the only package a project holds)
BUILD_INFO="Assets/WolfArena/Scripts/Core/BuildInfo.cs"   # (the versions the game went out with: release_version_problem)
# The test-world build's own (BuildInfo.cs's TestWorld*: Tools/test_build_apk_args.sh holds the two together), and the
# address' rule in the game, which names the live servers (this script's own project's: the release mode asks the rule of
# the project that is built).
WORLD_PACKAGE="com.lonewolf.arena.world"
WORLD_LABEL="WOLF WORLD TEST"
WORLD_BANNER="TEST WORLD - NOT FOR PLAYERS"
WORLD_MONEY_BANNER="TEST WORLD: TEST COINS"
WORLD_TEXT="TestWorldAddress"
WORLD_RULE="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd -P)/Assets/WolfArena/Scripts/Core/TestWorldUrl.cs"
# Is a save secret the one of the game's releases? (The Godot build asks the same script; the SHA-256 it compares with is
# committed beside the project that is built: LoneWolfArena/tools.)
SAVE_SECRET_SH="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd -P)/tools/save_secret.sh"
SAVE_SECRET_SHA="../tools/save_secret.sha256"
# The two checks of an APK that both games' builds ask (and CI): the manifest with the files it names, the libraries.
QA="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd -P)/tools/qa"
# The game's permissions (LoneWolfArena/CLAUDE.md, tools/build_apk.sh): vibration, the network (the server,
# the online 1 vs 1, PLAY WITHOUT INTERNET) and the microphone for voice chat. Anything else fails the build.
PERMS_OK="android\.permission\.(VIBRATE|INTERNET|ACCESS_NETWORK_STATE|ACCESS_WIFI_STATE|CHANGE_WIFI_MULTICAST_STATE|RECORD_AUDIO)|.*\.DYNAMIC_RECEIVER_NOT_EXPORTED_PERMISSION"

# The release half of WolfArena.App.BuildKeys (Tools/AGENTS.txt: RELEASE BUILD): where uwrun puts it in its
# slot, the declaring half it needs (the data lane's) and the partial method it implements.
KEYS_FILE="Assets/WolfArena/Scripts/App/BuildKeys.Release.cs"
KEYS_DECLARING="Assets/WolfArena/Scripts/App/BuildKeys.cs"
KEYS_METHOD="static partial void Release(ref string saveSecret, ref string[] signers)"

# The save secret, read as the Godot build reads it (its spaces and newlines removed): 32 or more hex digits
# (at most 1024), and the one the game's releases were built with (another one would take every player's level, friends
# and history away). Prints it (for a variable); its messages, which never show it, go to stderr.
read_save_secret() {  # <file> <the file with the SHA-256 of the releases' secret>
  local s
  if [ ! -f "$1" ]; then
    say "no save secret in the key folder (save_secret): restore the owner's backup there; never make a new one (every player's signed profile would fail)" >&2
    return 1
  fi
  s="$(tr -d ' \n' < "$1")" || return 1
  if [ "${#s}" -lt 32 ]; then
    say "the save secret (save_secret in the key folder) is shorter than 32 characters: a release needs the secret the Godot releases were built with (PLAN 2.5d)" >&2
    return 1
  fi
  if ! [[ "$s" =~ ^[0-9a-f]{32,1024}$ ]]; then
    say "the save secret (save_secret in the key folder) is not 32 to 1024 hex digits (0-9, a-f), as the Godot build has it" >&2
    return 1
  fi
  bash "$SAVE_SECRET_SH" check "$1" "$2" >&2 || return 1
  printf '%s\n' "$s"
}

# The signers the game accepts (guard.gd's SIGNERS): the release certificate's SHA-256, then LW_EXTRA_SIGNERS'
# (a store that re-signs what it delivers, as for the Godot build: hex with or without colons), one per line,
# in lower case; 16 at most.
release_signers() {  # <the release certificate's SHA-256>
  local extra n=1
  printf '%s\n' "$1"
  for extra in ${LW_EXTRA_SIGNERS:-}; do
    extra="$(tr -d ':' <<< "$extra" | tr 'A-F' 'a-f')"
    [[ "$extra" =~ ^[0-9a-f]{64}$ ]] || { say "LW_EXTRA_SIGNERS: not a SHA-256: $extra" >&2; return 1; }
    n=$((n + 1))
    [ "$n" -le 16 ] || { say "LW_EXTRA_SIGNERS: 15 at most" >&2; return 1; }
    printf '%s\n' "$extra"
  done
}

# The text of BuildKeys.Release.cs, the release half of WolfArena.App.BuildKeys, on stdout: main gives it to uwrun
# on a pipe, never as a file, and uwrun takes nothing but exactly this form (THE RELEASE FENCE in uwrun.sh).
# (printf is bash's own: no value on a command line.)
release_keys_text() {  # <save secret> <signer>...
  local secret="$1" list="" s
  shift
  for s in "$@"; do list+="${list:+, }\"$s\""; done
  printf '%s\n' \
    "// WolfArena.App.BuildKeys, its release half: GENERATED by Tools/build_apk.sh --release for one build of" \
    "// $RELEASE_PACKAGE and written by uwrun into its build slot only, after the mirror; wiped there with every" \
    "// build file made from it after the build (PLAN 2.11). Never in a worktree, never in git." \
    "// Godot: res://build_keys.gd (LoneWolfArena/tools/build_apk.sh)." \
    "namespace WolfArena.App" \
    "{" \
    "    partial class BuildKeys" \
    "    {" \
    "        $KEYS_METHOD" \
    "        {" \
    "            saveSecret = \"$secret\";" \
    "            signers = new string[] { $list };" \
    "        }" \
    "    }" \
    "}"
}

# A path inside a git work tree that git does not ignore (tracked, or not ignored): what a `git add -A` there
# would take. False outside every work tree, and for an ignored path.
in_git_tree() {  # <path> (its folder must exist)
  local dir
  dir="$(dirname "$1")"
  git -C "$dir" rev-parse --is-inside-work-tree > /dev/null 2>&1 || return 1
  ! git -C "$dir" check-ignore -q -- "$1" 2> /dev/null
}

# The files of a project that are in no commit, as `git status --porcelain` names them, the first ten; nothing when there
# are none, or when git does not know the project. uwrun asks the same (commit_of) for the APK's first log line, and
# check_java_log refuses a release for what it finds: here it is asked before the build, which takes half an hour.
uncommitted() {  # <project>
  local -a git=(env -u GIT_DIR -u GIT_WORK_TREE -u GIT_INDEX_FILE git --no-optional-locks -C "$1")
  local found
  "${git[@]}" rev-parse --verify -q 'HEAD^{commit}' > /dev/null 2>&1 || return 0
  found="$("${git[@]}" status --porcelain -- . 2> /dev/null)" || found="?? (git cannot say which)"
  [ -z "$found" ] || sed -n '1,10p' <<< "$found"
}

# The keys are in the APK: the save secret and every signer in IL2CPP's metadata, which holds the build's
# string literals. The values come on stdin, one per line (never on a command line). Without them the game
# would sign profiles with "dev" (an older uwrun, without the release hook, builds without them).
check_release_keys() {  # <apk>
  python3 -c '
import sys, zipfile
values = [v for v in sys.stdin.read().split("\n") if v]
META = "assets/bin/Data/Managed/Metadata/global-metadata.dat"
try:
    with zipfile.ZipFile(sys.argv[1]) as apk:
        data = apk.read(META)
except (OSError, KeyError, zipfile.BadZipFile) as error:
    sys.exit("build_apk: ERROR: no IL2CPP metadata in the APK (%s)" % type(error).__name__)
missing = sum(1 for v in values if v.encode("ascii") not in data)
if len(values) < 2 or missing:
    sys.exit("build_apk: ERROR: the release keys are not in the APK (%d of %d values missing): BuildKeys.Release.cs "
             "did not reach the build (an older uwrun without the release hook? Tools/install_uwrun.sh)" % (missing, len(values)))
n = len(values) - 1
print("build_apk: the release keys are in the APK: the save secret and %d signer%s" % (n, "" if n == 1 else "s"))
' "$1"
}

# [sp-release] THE LIVE-TEST BUILD's accounts as --accounts gives them: 1 to 4 account ids (32 lower-case hex digits,
# src/util.js ID_RE) joined by commas, no space. Nothing (exit 0) when they are; else why, on stdout.
live_test_accounts_problem() {  # <accounts>
  [[ "$1" =~ ^[0-9a-f]{32}(,[0-9a-f]{32}){0,3}$ ]] && return 0
  echo "--accounts must be 1 to 4 account ids (32 lower-case hex digits each) joined by commas, not '$1'"
  return 1
}

# [sp-release] The live-test marker of a build's version name: a live-test build's ends in -LIVETEST (ReleaseMode stamps
# it: BuildInfo.LiveTestSuffix) and no other build's does. Nothing (exit 0) when it holds; else why, on stdout.
live_test_name_problem() {  # <version name> <1: a live-test build | 0: any other>
  if [ "$2" = 1 ]; then
    case "$1" in *-LIVETEST) return 0 ;; esac
    echo "the live-test APK's version name '$1' does not end in -LIVETEST"
  else
    case "$1" in *LIVETEST*) ;; *) return 0 ;; esac
    echo "the APK's version name '$1' holds LIVETEST, and this is no live-test build"
  fi
  return 1
}

# [sp-release] The APK's version name (aapt's badging) with its live-test marker as the build wants it.
check_live_test_marker() {  # <apk> <1|0>
  local badging name why
  badging="$("$BT/aapt" dump badging "$1")" || { say "ERROR: aapt could not read the APK"; return 1; }
  name="$(grep -m1 "^package:" <<< "$badging" | sed -n "s/.* versionName='\([^']*\)'.*/\1/p")"
  why="$(live_test_name_problem "$name" "$2")" || { say "ERROR: $why"; return 1; }
  [ "$2" != 1 ] || say "live-test build: version name $name (TEST BUILD - NOT FOR PLAYERS)"
}

# THE TEST-WORLD BUILD's address (on stdin: never on a command line): one line https://<host>/<gate>, as the game's own
# rule has it (WolfArena.Core.TestWorldUrl.Problem; the live servers, which no test world is, are read from its file).
# Nothing (exit 0) when it is; else why, on stdout, never with the address or a part of it.
test_world_problem() {  # <TestWorldUrl.cs>
  python3 -I -c '
import re, sys

def no(why):
    print(why)
    sys.exit(1)

try:
    with open(sys.argv[1], encoding="utf-8") as f:
        rule = f.read()
except OSError as error:
    no("the live servers are not known (%s: %s)" % (sys.argv[1], error.strerror))
domain = re.search(r"\bconst\s+string\s+LIVE_DOMAIN\s*=\s*\"([^\"]+)\"", rule)
front = re.search(r"\bconst\s+string\s+WORLD_FRONT\s*=\s*\"([^\"]+)\"", rule)
names = re.search(r"\bLIVE_HOSTS\s*=\s*new\[\]\s*\{(.*?)\};", rule, re.S)
live = re.findall(r"\"([^\"]+)\"", names.group(1)) if names else []
if domain is None or not live:
    no("the live servers are not known (%s names none: LIVE_DOMAIN, LIVE_HOSTS)" % sys.argv[1])
data = sys.stdin.buffer.read(4097)
if len(data) > 4096:
    no("the text is longer than an address")
line = re.sub(r"\r?\n\Z", "", data.decode("latin-1"), count=1)
if not line:
    no("there is no address")
if re.search(r"[\r\n]", line):
    no("there is more than one line: a test world has one address")
if not line.startswith("https://"):
    no("the address does not start with https://")
rest = line[len("https://"):]
if "https://" in rest:
    no("there is more than one address on the line")
if re.search(r"[^a-z0-9./-]", rest):
    no("the address holds a character that has no place in it (a user name, a port, a query, a fragment, a percent sign, a "
       "backslash, a space, a capital letter or another: lower-case letters, digits, dots and hyphens only)")
host, slash, gate = rest.partition("/")
if not slash:
    no("the address has no gate (https://<host>/<gate>)")
part = r"(?!-)[a-z0-9-]{1,63}(?<!-)"
if len(host) > 253 or not re.fullmatch(part + r"(\." + part + r")+", host) or not re.search(r"[a-z]", host.rsplit(".", 1)[1]):
    no("the host is no full name (name.domain, no number address)")
# (one name under the live servers domain is the test world on their own platform: its front, <front>.<account>.<domain>)
world = front is not None and re.fullmatch(re.escape(front.group(1)) + r"\." + part + r"\." + re.escape(domain.group(1)), host)
if host in live or host == domain.group(1) or (host.endswith("." + domain.group(1)) and not world):
    no("the address is a live server\x27s of the game: a test world is never one")
if "/" in gate:
    no("the address has more than one part after its host, or a slash at its end")
if re.search(r"[^a-z0-9]", gate):
    no("the gate holds a character that is not a-z or 0-9")
if not 24 <= len(gate) <= 40:
    no("the gate must be 24 to 40 characters a-z and 0-9, not %d" % len(gate))
' "$1"
}

# The test-world build's marks: its version name ends in -TESTWORLD (BuildInfo.TestWorldSuffix) and the phone shows it as
# WOLF WORLD TEST, and no other build has one of the two; the kind with money, and no other, has -MONEY before that end
# (BuildInfo.TestWorldMoneyMark). Nothing (exit 0) when that holds; else why, on stdout.
test_world_name_problem() {  # <version name> <the app's name on the phone> <1: the test-world build | 0: any other> [1: with money]
  case "${4:-0}:$1" in
    1:*-MONEY-TESTWORLD | 0:*) ;;
    *) echo "the version name '$1' of the test-world APK with money does not end in -MONEY-TESTWORLD: this machine's build tool made the other kind"; return 1 ;;
  esac
  case "${4:-0}:$1" in
    0:*MONEY*) echo "the APK's version name '$1' holds MONEY, and this is no test-world build with money"; return 1 ;;
  esac
  if [ "$3" = 1 ]; then
    case "$1" in
      *-TESTWORLD) ;;
      *) echo "the test-world APK's version name '$1' does not end in -TESTWORLD"; return 1 ;;
    esac
    [ "$2" = "$WORLD_LABEL" ] || { echo "the test-world APK's name on the phone is '$2', not $WORLD_LABEL"; return 1; }
  else
    case "$1" in
      *TESTWORLD*) echo "the APK's version name '$1' holds TESTWORLD, and this is no test-world build"; return 1 ;;
    esac
    [ "$2" != "$WORLD_LABEL" ] || { echo "the APK's name on the phone is $WORLD_LABEL, and this is no test-world build"; return 1; }
  fi
}

# The text with the world's address in an APK's data (Unity keeps each text of a Resources folder in a file of its own, with
# the text's name): the test-world build holds exactly one, with the asked address (on stdin), which is in no other file;
# any other build holds none (the name alone is in every build's code: BuildInfo).
check_world_text() {  # <apk> <1: the test-world build | 0: any other>
  python3 -I -c '
import sys, zipfile

apk, world, name = sys.argv[1], sys.argv[2] == "1", sys.argv[3].encode("ascii")
address = sys.stdin.read().strip().encode("ascii") if world else None
texts, right, stray = 0, 0, 0
try:
    with zipfile.ZipFile(apk) as z:
        for entry in z.namelist():
            data = z.read(entry)
            text = name in data and entry.startswith("assets/bin/Data/") and not entry.startswith("assets/bin/Data/Managed/")
            here = bool(address) and address in data
            texts += text
            right += text and here
            stray += here and not text
except (OSError, zipfile.BadZipFile) as error:
    sys.exit("build_apk: ERROR: the APK cannot be read (%s)" % type(error).__name__)
if not world and texts:
    sys.exit("build_apk: ERROR: the APK holds a test world\x27s address (%s), and this is no test-world build: something of one "
             "is left in the build slot" % sys.argv[3])
if world and (not address or (texts, right, stray) != (1, 1, 0)):
    sys.exit("build_apk: ERROR: the test world\x27s address is not in the APK as it must be (texts with an address: %d, with the "
             "asked one: %d; other files that hold it: %d)" % (texts, right, stray))
' "$1" "$2" "$WORLD_TEXT"
}

# The APK is the test-world build as it was asked for (its address on stdin), or has nothing of one.
check_test_world() {  # <apk> <1: the test-world build | 0: any other> [1: with money]
  local badging name label why
  badging="$("$BT/aapt" dump badging "$1")" || { say "ERROR: aapt could not read the APK"; return 1; }
  name="$(grep -m1 "^package:" <<< "$badging" | sed -n "s/.* versionName='\([^']*\)'.*/\1/p")"
  label="$(grep -m1 "^application-label:" <<< "$badging" | sed -n "s/^application-label:'\(.*\)'\$/\1/p")"
  why="$(test_world_name_problem "$name" "$label" "$2" "${3:-0}")" || { say "ERROR: $why"; return 1; }
  check_world_text "$1" "$2" || return 1
  [ "$2" != 1 ] || say "test-world build$([ "${3:-0}" != 1 ] || echo " WITH MONEY"): $label, version name $name, its only server https://<host hidden> ($([ "${3:-0}" = 1 ] && echo "$WORLD_MONEY_BANNER" || echo "$WORLD_BANNER"))"
}

# A release is no debuggable (development) build.
check_not_debuggable() {  # <apk>
  local badging
  badging="$("$BT/aapt" dump badging "$1")" || { say "ERROR: aapt could not read the APK"; return 1; }
  if grep -q "^application-debuggable" <<< "$badging"; then
    say "ERROR: the APK is debuggable (a development build): not a release"
    return 1
  fi
}

# env.sh's tools; apksigner runs the first java on PATH, so the JDK of Unity's Android support goes first.
setup_tools() {
  : "${ANDROID_BUILD_TOOLS:?set ANDROID_BUILD_TOOLS in env.sh}" "${ANDROID_JDK:?set ANDROID_JDK in env.sh}"
  BT="$ANDROID_BUILD_TOOLS"
  KEYTOOL="$ANDROID_JDK/bin/keytool"
  export PATH="$ANDROID_JDK/bin:$PATH"
  local t
  for t in "$BT/apksigner" "$BT/aapt" "$BT/aapt2" "$BT/zipalign" "$BT/dexdump" "$KEYTOOL"; do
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

# The project's package: always the test app's (ProjectSetup.AndroidId; ProjectSetup.Check refuses any other), for a
# test build and for the release alike: the release's package is the release mode's, for its one build (BuildTools:
# ReleaseMode). A project that holds the real game's package is refused (a debug-key build of it would block the real
# game's install on that phone).
package_allowed() {  # <release 0|1> <package>
  if [ "$2" = "$RELEASE_PACKAGE" ]; then
    say "the project holds $RELEASE_PACKAGE, the real game's package: a project never does (ProjectSetup.Check refuses it);"
    say "  the release is \`--release --version-code <n> --version-name <x.y.z>\` of the test app's project ($TEST_PACKAGE)"
    return 1
  fi
  if [ "$2" != "$TEST_PACKAGE" ]; then
    say "the project builds '$2', not the test app's package $TEST_PACKAGE (ProjectSetup.AndroidId; \`uwrun setup\`)"
    return 1
  fi
}

# Why a release's Android versionCode and version name cannot be the release's, as one line; nothing (exit 0) when they
# can. The rules and the versions the game went out with are the project's BuildInfo.cs (GodotReleases, UnityReleases,
# TestCodeBase; ReleaseCodeProblem and ReleaseNameProblem, which BuildTools applies again: ReleaseMode). And a name is given
# to one release of this game: LoneWolfArena/tools/qa/release_codes.py takes it into the lists once.
release_version_problem() {  # <code> <name> <BuildInfo.cs>
  python3 -I - "$1" "$2" "$3" <<'PY'
import re
import sys

code, name, path = sys.argv[1:4]
try:
    with open(path, encoding="utf-8") as f:
        text = f.read()
except OSError as error:
    sys.exit("build_apk: cannot read %s (%s): the versions the game went out with are there" % (path, error.strerror))


def table(field):
    m = re.search(r"\bShippedVersion\[\]\s+%s\s*=\s*\{(.*?)\};" % field, text, re.S)
    if m is None:
        sys.exit("build_apk: %s has no %s table (BuildInfo.ShippedVersion[])" % (path, field))
    body = re.sub(r"//[^\n]*", "", m.group(1))
    return [(n, int(c)) for n, c in re.findall(r'new\s+ShippedVersion\(\s*"([^"]*)"\s*,\s*([0-9]+)\s*\)', body)]


def numbers(version):
    if not re.fullmatch(r"(0|[1-9][0-9]{0,3})(\.(0|[1-9][0-9]{0,3})){1,3}", version):
        return None
    return [int(x) for x in version.split(".")]


def plain(version):  # ("1.15" is "1.15.0")
    n = numbers(version) or []
    while n and n[-1] == 0:
        n.pop()
    return n


shipped = table("GodotReleases") + table("UnityReleases")
base = re.search(r"\bconst\s+int\s+TestCodeBase\s*=\s*([0-9]+)\s*;", text)
if not shipped or base is None:
    sys.exit("build_apk: %s has no GodotReleases lines or no TestCodeBase" % path)
top = int(base.group(1))
highest = max(shipped, key=lambda v: v[1])
if not re.fullmatch(r"[1-9][0-9]{0,6}", code):
    sys.exit("build_apk: --version-code must be the release's Android versionCode (digits 0-9, no leading zero), not '%s'" % code)
if int(code) <= highest[1]:
    sys.exit("build_apk: the release's version code %s is at or below %d (%s, the highest code the game went out with: "
             "BuildInfo.GodotReleases and UnityReleases): Android installs an update only over a lower code"
             % (code, highest[1], highest[0]))
if int(code) > top:
    sys.exit("build_apk: the release's version code %s is above %d: codes from %d up are the test builds' (1000 + n), and "
             "no two builds of the game share a code" % (code, top, top + 1))
want, floor = numbers(name), numbers(highest[0])
if want is None:
    sys.exit("build_apk: --version-name must be 2 to 4 numbers joined by \".\" (digits 0-9, no leading zero, no suffix), "
             "not '%s'" % name)
n = max(len(want), len(floor or []))
if floor is not None and want + [0] * (n - len(want)) < floor + [0] * (n - len(floor)):
    sys.exit("build_apk: the release's version name %s is lower than %s (the highest release's): players would see the "
             "version go back" % (name, highest[0]))
for given, number in table("UnityReleases"):
    if plain(given) == plain(name):
        sys.exit("build_apk: the release's version name %s is the name of the release with the code %d: a new release has a "
                 "new name (tools/qa/release_codes.py takes no name twice into the lists)" % (name, number))
PY
}

# What is left to do before a release that was built leaves this machine, in its order.
release_next_steps() {  # <code> <name>
  say "before this APK leaves this machine:"
  say "  1. python3 LoneWolfArena/tools/qa/release_codes.py add $1 $2   (the lists of the versions that went out); commit them"
  say "  2. deploy the crash server (LoneWolfArena/server/diag/README.txt, DEPLOY 6): it takes no report from a build it does not know"
}

# The APK carries the version it was built with (the release: --version-code and --version-name, which ReleaseMode
# stamps into that build).
check_version() {  # <apk> <code> <name>
  local badging
  badging="$("$BT/aapt" dump badging "$1")" || { say "ERROR: aapt could not read the APK"; return 1; }
  grep -q "^package: name='[^']*' versionCode='$2' versionName='$3' " <<< "$badging" \
    || { say "ERROR: the APK's version is not code $2, name $3: $(grep -m1 '^package:' <<< "$badging" | cut -c1-160)"; return 1; }
}

# The SHA-256 of the key's certificate (lower-case hex), the password read by keytool from its file.
key_fingerprint() {  # <keystore> <pass file> <alias>
  local listing
  listing="$("$KEYTOOL" -list -v -keystore "$1" -alias "$3" -storepass:file "$2" 2> /dev/null)" || return 1
  grep -m1 "SHA256:" <<< "$listing" | sed 's/.*SHA256: *//' | tr -d ':' | tr 'A-F' 'a-f'
}

# Is the key in the key folder the release's? Nothing (exit 0) when it is; else why, and what to do. Android installs an
# update only over an app signed with the same key, so a release signed with another one reaches no phone that has the game.
release_key_problem() {  # <the SHA-256 of the key's certificate> <the release's (release_identity.txt)>
  [ "$1" != "$2" ] || return 0
  say "the key in the key folder is NOT the release's: the SHA-256 of its certificate is"
  say "  $1, and the releases are signed with"
  say "  $2 (LoneWolfArena/tools/release_identity.txt)."
  say "  No phone that has the game installs a build signed with another key, and the download site refuses it: put the owner's"
  say "  backup of the release key back (release.keystore, release.pass). Only a new name of the game takes a new key, with"
  say "  python3 LoneWolfArena/tools/qa/release_identity.py switch <package> <the new certificate's SHA-256>"
  return 1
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
    # (the one name every Android debug key has, in either order: keytool writes it one way round, the Android Gradle
    # plugin, which makes the key on a machine that has none, the other)
    grep -qxE "Signer #1 certificate DN: (CN=Android Debug, O=Android, C=US|C=US, O=Android, CN=Android Debug)" <<< "$certs" \
      || { say "ERROR: a test build must carry Unity's debug key (CN=Android Debug)"; return 1; }
  fi
}

# Package, ABIs, alignment, permissions and manifest. Each tool's whole output is captured first (with
# pipefail, "tool | grep -q" can fail when grep stops reading early).
# A store hides the game from every phone without a piece of hardware the APK requires: it requires none. aapt's
# badging also names what a permission implies (the Wi-Fi permissions: Wi-Fi), unless the manifest makes it optional
# (LanManifestSetup; Unity does it for the microphone and the touch screen).
hardware_problem() {  # <file: aapt dump badging>
  local required
  required="$(sed -n "s/^ *uses-feature: name='\([^']*\)'.*/\1/p" "$1" | sort -u | tr '\n' ' ')"
  [ -z "$required" ] \
    || { say "ERROR: the APK requires hardware that not every phone has: ${required% } (LanManifestSetup: android:required false)"; return 1; }
}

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
  hardware_problem <(printf '%s\n' "$badging") || return 1
  # The manifest as the Godot game's: no app backup (the save never leaves the phone), install location auto.
  manifest="$("$BT/aapt" dump xmltree "$1" AndroidManifest.xml)"
  grep -qE "android:allowBackup\([^)]*\)=\(type 0x12\)0x0\$" <<< "$manifest" \
    || { say "ERROR: the APK allows app backup (AndroidManifestSetup must set allowBackup false)"; return 1; }
  grep -qE "android:installLocation\([^)]*\)=\(type 0x10\)0x0\$" <<< "$manifest" \
    || { say "ERROR: the APK's install location is not auto (ProjectSetup)"; return 1; }
  launcher_problem <(printf '%s\n' "$manifest") || return 1
  # What stands in the files the manifest names, and in the libraries' own headers.
  python3 -I -B "$QA/check_manifest.py" apk "$1" "$BT/aapt2" \
    || { say "ERROR: the manifest is not what a release needs (SecurityManifestSetup)"; return 1; }
  python3 -I -B "$QA/check_libs.py" "$1" \
    || { say "ERROR: a phone with 16 KB memory pages cannot load every library"; return 1; }
}

# [sp-release] The update over the Godot game keeps its home-screen icons (LauncherAliasSetup): the manifest's one
# launcher entry (action MAIN, category LAUNCHER) is the activity-alias com.godot.game.GodotAppLauncher of every
# Godot release, exported, with the Godot alias's categories (DEFAULT and LAUNCHER), over an activity declared before
# it (Android wants the alias's target first). aapt's badging lists no launchable-activity for an alias, so this
# reads the manifest's tree (aapt dump xmltree).
launcher_problem() {  # <file: aapt dump xmltree of AndroidManifest.xml>
  python3 -I - "$1" <<'PY'
import re, sys

ALIAS = "com.godot.game.GodotAppLauncher"
MAIN, DEFAULT, LAUNCHER = "android.intent.action.MAIN", "android.intent.category.DEFAULT", "android.intent.category.LAUNCHER"
TRUE = "(type 0x12)0xffffffff"
root = {"name": "", "attrs": {}, "children": [], "indent": -1}
stack = [root]
with open(sys.argv[1], encoding="utf-8", errors="replace") as f:
    for line in f:
        text = line.rstrip("\n").lstrip(" ")
        indent = len(line.rstrip("\n")) - len(text)
        element = re.match(r"E: (\S+) \(line=\d+\)$", text)
        attribute = re.match(r"A: android:([A-Za-z]+)\(0x[0-9a-f]+\)=(.*)$", text)
        if not element and not attribute:
            continue
        while stack[-1]["indent"] >= indent:
            stack.pop()
        if element:
            node = {"name": element.group(1), "attrs": {}, "children": [], "indent": indent}
            stack[-1]["children"].append(node)
            stack.append(node)
        else:
            quoted = re.match(r'"([^"]*)"', attribute.group(2))
            stack[-1]["attrs"][attribute.group(1)] = quoted.group(1) if quoted else attribute.group(2)

def fail(why):
    sys.exit("build_apk: ERROR: the APK's launcher entry: " + why + " (the Godot game's icons open " + ALIAS
             + ": LauncherAliasSetup)")

def names(node, tag):
    return {c["attrs"].get("name") for c in node["children"] if c["name"] == tag}

apps = [a for m in root["children"] if m["name"] == "manifest" for a in m["children"] if a["name"] == "application"]
if len(apps) != 1:
    fail("the manifest has %d application elements" % len(apps))
components = [c for c in apps[0]["children"] if c["name"] in ("activity", "activity-alias", "service", "receiver", "provider")]
launchers = []
for c in components:
    filters = [f for f in c["children"] if f["name"] == "intent-filter" and MAIN in names(f, "action") and LAUNCHER in names(f, "category")]
    if filters:
        launchers.append((c, filters[0]))
found = ["%s %s" % (c["name"], c["attrs"].get("name")) for c, _ in launchers]
if found != ["activity-alias " + ALIAS]:
    fail("the launcher entries are [%s], not the one activity-alias %s" % (", ".join(found), ALIAS))
alias, launcher_filter = launchers[0]
if alias["attrs"].get("exported") != TRUE:
    fail("the alias is not exported")
if DEFAULT not in names(launcher_filter, "category"):
    fail("its intent filter lacks the category DEFAULT of the Godot alias")
target = alias["attrs"].get("targetActivity", "")
before = [c["attrs"].get("name") for c in components[:components.index(alias)] if c["name"] == "activity"]
if target not in before:
    fail("its target activity '%s' is not an activity declared before it" % target)
print("launcher entry: %s -> %s" % (ALIAS, target))
PY
}

# What the app's Java side writes into the phone's log, read from the APK's dex files (dexdump -d):
#   - the app's first line names the commit it was built from and the APK's own build number (BuildStampSetup; the commit is
#     uwrun's): a phone's log says which code it ran. A release is built from a commit, with no change beside it.
#   - in a hardened APK (a release, or WA_HARDEN=1) and in the test-world APK with money, Google's text input library has no
#     Log.v, Log.d, Log.i or println: with them what a player types would be in the log (QuietTextInputSetup). A library that is
#     not there under the name the step looks for is refused too.
check_java_log() {  # <apk> <scratch folder> <hardened, or with money: 1|0> <release: 1|0>
  local badging
  badging="$("$BT/aapt" dump badging "$1" | grep '^package:')"
  python3 -I - "$1" "$BT/dexdump" "$2" "$3" "$4" "$badging" <<'PY'
import os, re, subprocess, sys, zipfile

apk, dexdump, scratch, hardened, release, badging = sys.argv[1:7]
STAMP = "com/lonewolf/arena/build/StampedApplication"
TEXT = "com/google/androidgamesdk/gametextinput/"
SHA = "[0-9a-f]{7,16}"


def fail(why):
    sys.exit("build_apk: ERROR: " + why)


stamps, calls, library, name = [], {}, set(), ""
with zipfile.ZipFile(apk) as z:
    for dex in sorted(n for n in z.namelist() if re.fullmatch(r"classes\d*\.dex", n)):
        path = os.path.join(scratch, dex)
        try:
            with open(path, "wb") as out:
                out.write(z.read(dex))
            run = subprocess.Popen([dexdump, "-d", path], stdout=subprocess.PIPE, stderr=subprocess.DEVNULL,
                                   encoding="utf-8", errors="replace")
            for line in run.stdout:
                if line.startswith("  Class descriptor"):
                    name = line.split("'L", 1)[-1].rstrip().rstrip("';")
                    if name.startswith(TEXT):
                        library.add(name)
                elif name == STAMP and "const-string" in line:
                    stamps += re.findall(r'"(WolfArena: [^"]*)"', line)
                elif "Landroid/util/Log;." in line and name.startswith(TEXT):
                    call = re.search(r"Landroid/util/Log;\.(v|d|i|println):", line)
                    if call:
                        key = name.rsplit("/", 1)[-1] + " calls Log." + call.group(1)
                        calls[key] = calls.get(key, 0) + 1
            if run.wait() != 0:
                fail("dexdump could not read %s" % dex)
        finally:
            if os.path.exists(path):
                os.remove(path)
if len(stamps) != 1:
    fail("the app writes no first line that says which code it was built from (BuildStampSetup)")
m = re.fullmatch(r"WolfArena: built from (.+), build (\d+) \(([^)]*)\)", stamps[0])
version = re.search(r" versionCode='(\d+)' versionName='([^']*)'", badging)
if not m or not version or m.groups()[1:] != version.groups():
    fail("the app's first log line, '%s', does not name the APK's own build number (%s)" % (stamps[0], badging))
print("build_apk: first log line: " + stamps[0])
if release == "1" and not re.fullmatch(SHA, m.group(1)):
    fail("a release is built from a commit and nothing else, and this APK from %s: commit the project's files first (and "
         "when nobody named a commit, this machine's uwrun is an older one: Tools/install_uwrun.sh)" % m.group(1))
if hardened == "1":
    if TEXT + "InputConnection" not in library:
        fail("Google's text input library is not in the APK under the name QuietTextInputSetup looks for (%s): find out what it "
             "is called now, or what players type may be in the phone's log" % TEXT.replace("/", "."))
    if calls:
        fail("the text input library writes what a player types into the phone's log (QuietTextInputSetup): "
             + ", ".join("%s %d times" % c for c in sorted(calls.items())))
    print("build_apk: typed text: the text input library (%d classes) logs nothing below a warning" % len(library))
PY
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
  local secret="" signers_text code="" name="" live=0 accounts="" why world=0 money=0 address="" hard=0 certificate="" loose=""
  local -a signers=() launch=()
  # THE TEST-WORLD BUILD: --test-world <file with the address> first, and never with --release or --live-test
  if [ "${1:-}" = "--test-world" ]; then
    world=1
    shift
    if [ $# -lt 1 ] || [ ! -f "$1" ]; then
      # (the argument is not shown: it may be the address itself)
      say "--test-world needs the file that holds the test world's address, one line https://<host>/<gate>: there is no such file"
      say "  (the address itself never goes on the command line: other programs of the machine can read that)"
      exit 2
    fi
    if in_git_tree "$1"; then
      say "the file with the test world's address is in a git work tree and not git-ignored: move it out of the repository (the"
      say "  address is a secret)"
      exit 2
    fi
    # (read once: what is checked here is what is built; the x keeps the line breaks at its end)
    address="$(head -c 4097 -- "$1" && echo x)" || { say "the file with the test world's address cannot be read"; exit 2; }
    address="${address%x}"
    shift
    why="$(printf '%s' "$address" | test_world_problem "$WORLD_RULE")" || { say "the file with the test world's address: $why"; exit 2; }
    address="${address%$'\n'}"
    address="${address%$'\r'}"
    # (its second kind, with money)
    if [ "${1:-}" = "--test-money" ]; then
      money=1
      shift
    fi
    case "${1:-}" in
      --release)
        say "--test-world is never a release: the test-world build is a test build (an app of its own, Unity's debug key)"
        exit 2
        ;;
      --live-test) say "--test-world is never the live-test build: its only server is the test world"; exit 2 ;;
    esac
  fi
  # [sp-release] THE LIVE-TEST BUILD: --live-test --accounts <ids> first, and never with --release
  if [ "${1:-}" = "--live-test" ]; then
    live=1
    shift
    if [ "${1:-}" = "--accounts" ] && [ $# -ge 2 ]; then
      accounts="$2"
      shift 2
    fi
    if [ -z "$accounts" ]; then
      say "--live-test needs --accounts <id>[,<id>...]: the test phones' own account ids (32 lower-case hex digits each),"
      say "  the only accounts that build signs in (WolfArena.Server.LiveTestBuild)"
      exit 2
    fi
    why="$(live_test_accounts_problem "$accounts")" || { say "$why"; exit 2; }
    if [ "${1:-}" = "--release" ]; then
      say "--live-test is never a release: the live-test build is a test build (the test app, Unity's debug key)"
      exit 2
    fi
  fi
  if [ "${1:-}" = "--release" ]; then
    release=1
    shift
    while [ $# -gt 2 ]; do
      case "$1" in
        --version-code) code="$2"; shift 2 ;;
        --version-name) name="$2"; shift 2 ;;
        *) break ;;
      esac
    done
    if [ -z "$code" ] || [ -z "$name" ]; then
      say "--release needs --version-code <n> and --version-name <x.y.z>: the release's Android versionCode (above every"
      say "  code the game went out with: BuildInfo.GodotReleases) and its version name"
      exit 2
    fi
  fi
  case "${1:-}" in
    --version-code | --version-name) say "$1 is only for the release: \`--release --version-code <n> --version-name <x.y.z>\`"; exit 2 ;;
    --live-test | --accounts)
      say "$1: a live-test build is \`--live-test --accounts <id>[,<id>...] <worktree> <out-LIVETEST.apk>\` (options first; never"
      say "  with --release)"
      exit 2
      ;;
    --test-money)
      say "--test-money: only a test-world build has a kind with money: \`--test-world <file with the address> --test-money <worktree>"
      say "  <out-MONEY-TESTWORLD.apk>\`"
      exit 2
      ;;
    --test-world)
      say "$1: a test-world build is \`--test-world <file with the address> <worktree> <out-TESTWORLD.apk>\` (options first; never"
      say "  with --release or --live-test)"
      exit 2
      ;;
  esac
  [ $# -eq 2 ] || { sed -n '2,/^set -euo pipefail$/p' "$0" | sed '$d' | sed 's/^# \{0,1\}//'; exit 2; }
  worktree="$1"
  out="$2"
  case "$out" in *.apk) ;; *) say "the output must end in .apk"; exit 2 ;; esac
  # [sp-release] (the live-test APK's file name says what it is; no other build's says so)
  case "$live:$out" in
    1:*-LIVETEST.apk | 0:*) ;;
    *) say "a live-test APK's file name ends in -LIVETEST.apk (it never goes to a player): not '$out'"; exit 2 ;;
  esac
  case "$live:$out" in
    0:*LIVETEST*) say "only a live-test build (--live-test) makes an APK whose name holds LIVETEST: not '$out'"; exit 2 ;;
  esac
  # (nor a test-world APK's)
  case "$world:${out##*/}" in
    1:*-TESTWORLD.apk) ;;
    1:*) say "a test-world APK's file name ends in -TESTWORLD.apk (it never goes to a player): not '$out'"; exit 2 ;;
    0:*TESTWORLD*) say "only a test-world build (--test-world) makes an APK whose name holds TESTWORLD: not '$out'"; exit 2 ;;
  esac
  case "$money:${out##*/}" in
    1:*-MONEY-TESTWORLD.apk) ;;
    1:*) say "the file name of a test-world APK with money ends in -MONEY-TESTWORLD.apk: not '$out'"; exit 2 ;;
    0:*MONEY*) say "only a test-world build with money (--test-world <file> --test-money) makes an APK whose name holds MONEY: not '$out'"; exit 2 ;;
  esac
  [ -n "${UW_ENV:-}" ] && [ -f "$UW_ENV" ] || { say "set UW_ENV to this machine's env.sh"; exit 3; }
  # shellcheck disable=SC1090
  . "$UW_ENV"
  # (the release's version comes from the command line only, checked here and by uwrun; one set in the environment
  # or in env.sh would reach the Editor's release mode unchecked)
  if [ -n "${WA_RELEASE_VERSION_CODE+x}${WA_RELEASE_VERSION_NAME+x}" ]; then
    say "WA_RELEASE_VERSION_CODE or WA_RELEASE_VERSION_NAME is set (environment or $UW_ENV): unset it; the release's"
    say "  version is given as \`--release --version-code <n> --version-name <x.y.z>\`"
    exit 2
  fi
  # [sp-release] (a live-test build's accounts come from the command line only, as the release's version does)
  if [ -n "${UW_LIVE_TEST_ACCOUNTS+x}${WA_LIVE_TEST_ACCOUNTS+x}" ]; then
    say "UW_LIVE_TEST_ACCOUNTS or WA_LIVE_TEST_ACCOUNTS is set (environment or $UW_ENV): unset it; a live-test build's"
    say "  accounts are given as \`--live-test --accounts <id>[,<id>...]\`"
    exit 2
  fi
  # (a test-world build's address comes from the file the command line names only)
  if [ -n "${UW_TEST_WORLD_FILE+x}${WA_TEST_WORLD_FILE+x}" ]; then
    say "UW_TEST_WORLD_FILE or WA_TEST_WORLD_FILE is set (environment or $UW_ENV): unset it; a test-world build's address"
    say "  is given as \`--test-world <file with the address>\`"
    exit 2
  fi
  if [ -n "${WA_TEST_WORLD_WITH_MONEY+x}" ]; then
    say "WA_TEST_WORLD_WITH_MONEY is set (environment or $UW_ENV): unset it; a test-world build with money is asked for with"
    say "  \`--test-world <file with the address> --test-money\`"
    exit 2
  fi
  case "${WA_FAST:-}" in
    "" | 0) ;;
    *)
      if [ "$release" = 1 ]; then
        say "WA_FAST: a release build is never a fast build: unset WA_FAST"
      else
        say "WA_FAST: this is the full build (both ARM libraries, checked); a fast test APK is \`uwrun apk <worktree> <out.apk> fast\`"
      fi
      exit 2
      ;;
  esac
  case "${WA_NO_PACING:-}" in
    "" | 0) ;;
    *)
      if [ "$release" = 1 ]; then
        say "WA_NO_PACING: a release build is never one without frame pacing: unset WA_NO_PACING"
      else
        say "WA_NO_PACING: this build always paces its frames; a test APK without frame pacing is \`uwrun apk <worktree> <out.apk> nopacing\`"
      fi
      exit 2
      ;;
  esac
  # (a hardened APK, BuildTools' ReleaseHardening: every release, and a test APK with WA_HARDEN=1)
  if [ "$release" = 1 ] || [ "${WA_HARDEN:-}" = 1 ]; then hard=1; fi
  setup_tools || exit 3
  project="$(find_project "$worktree")" || { say "no Unity project in '$worktree'"; exit 3; }
  licences="$project/Assets/WolfArena/Licences.txt"
  [ -f "$licences" ] || { say "no $licences"; exit 3; }
  package="$(project_package "$project")"
  package_allowed "$release" "$package" || exit 2
  [ "$world" != 1 ] || package="$WORLD_PACKAGE"   # (the release mode's, for that build: an app beside the others)

  if [ "$release" = 1 ]; then
    # (the versions the game went out with are the project's: BuildInfo.cs; ReleaseMode checks them again)
    release_version_problem "$code" "$name" "$project/$BUILD_INFO" || exit 2
    # (whose release it is: the repository's of the project that is built, whose game names the package itself)
    certificate="$(release_identity certificate "$project/$PROJECT_IDENTITY")" || exit 3
    if [ "$(release_identity package "$project/$PROJECT_IDENTITY")" != "$RELEASE_PACKAGE" ] \
      || ! grep -qF "const string ReleasePackage = \"$RELEASE_PACKAGE\";" "$project/$BUILD_INFO"; then
      say "the project's game or its ../tools/release_identity.txt names another package than $RELEASE_PACKAGE:"
      say "  LoneWolfArena/tools/qa/release_identity.py says which place is not in step, and the one command that ends it"
      exit 3
    fi
    # (what check_java_log would refuse after the build)
    loose="$(uncommitted "$project")"
    if [ -n "$loose" ]; then
      say "a release is built from a commit and nothing else, and these files of the project are in none (git status):"
      sed 's/^/  /' <<< "$loose"
      say "commit them, or take them out of the project, before the release is built"
      exit 3
    fi
    say "release: $RELEASE_PACKAGE $name (versionCode $code)"
    package="$RELEASE_PACKAGE"
    # (the keys have somewhere to go in the game before the key folder is read)
    if ! grep -qF "$KEYS_METHOD;" "$project/$KEYS_DECLARING" 2> /dev/null; then
      say "no declaring half of the release keys in the project: $KEYS_DECLARING must declare"
      say "  $KEYS_METHOD;"
      say "(the data lane's file; Tools/AGENTS.txt: RELEASE BUILD): without it the keys could not reach the game"
      exit 3
    fi
    keystore="${LW_KEY_DIR:?set LW_KEY_DIR in env.sh}/release.keystore"
    pass_file="$LW_KEY_DIR/release.pass"
    key_alias="${LW_KEY_ALIAS:-lonewolf}"
    if [ ! -f "$keystore" ] || [ ! -f "$pass_file" ]; then
      say "no release key in $LW_KEY_DIR: restore the owner's backup there (release.keystore, release.pass,"
      say "save_secret; chmod 600). Never make a new one."
      exit 3
    fi
    secret="$(read_save_secret "$LW_KEY_DIR/save_secret" "$project/$SAVE_SECRET_SHA")" || exit 1
    signer="$(key_fingerprint "$keystore" "$pass_file" "$key_alias")" || signer=""
    [[ "$signer" =~ ^[0-9a-f]{64}$ ]] || { say "could not read the release certificate (keystore, alias or password)"; exit 1; }
    release_key_problem "$signer" "$certificate" || exit 1
    say "release key, certificate SHA-256 $signer (the release's)"
    signers_text="$(release_signers "$signer")" || exit 1
    mapfile -t signers <<< "$signers_text"
    say "the game's release keys: the save secret (from the key folder) and ${#signers[@]} signer$([ "${#signers[@]}" = 1 ] || echo s)"
  fi

  mkdir -p "$(dirname "$out")"
  out="$(cd "$(dirname "$out")" && pwd -P)/$(basename "$out")"
  if in_git_tree "$out"; then
    say "the APK cannot go into the repository ($out is in a git work tree and not git-ignored): give a path"
    say "outside it (your scratch folder) or one git ignores (the Unity project's Builds/); a release APK holds the save secret"
    exit 2
  fi
  rm -f "$out"
  # The build folder: the APK before its checks (and a release APK holds the keys): a temporary folder of its
  # own, mode 700, never inside a git work tree.
  work="$(mktemp -d -t build_apk.XXXXXX)" || { say "cannot make a temporary build folder (mktemp; TMPDIR)"; exit 3; }
  [ -n "$work" ] && [ -d "$work" ] || { say "cannot make a temporary build folder (mktemp; TMPDIR)"; exit 3; }
  # shellcheck disable=SC2064
  trap "rm -rf -- '$work'" EXIT
  chmod 700 "$work"
  if git -C "$work" rev-parse --is-inside-work-tree > /dev/null 2>&1; then
    say "the temporary folder ($work) is in a git work tree: set TMPDIR to a folder outside every repository"
    exit 3
  fi
  launch=("${UW_LAUNCHER:-uwrun}" apk "$worktree" "$work/unity.apk")
  if [ "$release" = 1 ]; then
    # The keys go to uwrun on a pipe (file descriptor 3, which the process substitution fills at once: they
    # wait in the pipe, in memory, until uwrun reads them), never as a file; uwrun writes the file only into
    # its slot, after the mirror, and wipes it there after the build. The release's version goes with them: with
    # the keys in the project it makes the build the release (BuildTools: ReleaseMode).
    WA_RELEASE_VERSION_CODE="$code" WA_RELEASE_VERSION_NAME="$name" UW_RELEASE_KEYS_FD=3 "${launch[@]}" \
      3< <(release_keys_text "$secret" "${signers[@]}")
  elif [ "$live" = 1 ]; then
    # [sp-release] (the accounts to uwrun for this build alone: its Editor's release mode makes it the live-test build)
    say "live-test build for $(tr ',' '\n' <<< "$accounts" | sort -u | wc -l) test account(s): TEST BUILD - NOT FOR PLAYERS"
    UW_LIVE_TEST_ACCOUNTS="$accounts" "${launch[@]}"
  elif [ "$world" = 1 ]; then
    # (the address to uwrun in a file of the build folder, for this build alone: its Editor's release mode makes it the
    # test-world build. A path, not the address: Unity and Gradle print environment values when a build fails)
    if [ "$money" = 1 ]; then
      say "test-world build WITH MONEY (its own world's test coins; nothing is paid out), its only server https://<host hidden>: $WORLD_MONEY_BANNER"
    else
      say "test-world build, its only server https://<host hidden>: $WORLD_BANNER"
    fi
    (umask 077 && printf '%s\n' "$address" > "$work/test-world") || { say "cannot write in the build folder"; exit 3; }
    # (a uwrun that knows this build refuses its variable for every other command; one that does not would build a test APK)
    if UW_TEST_WORLD_FILE="$work/test-world" "${UW_LAUNCHER:-uwrun}" status > /dev/null 2>&1; then
      say "this machine's uwrun knows no test-world build yet: run Tools/install_uwrun.sh of this project first; nothing built"
      exit 3
    fi
    if [ "$money" = 1 ]; then
      WA_TEST_WORLD_WITH_MONEY=1 UW_TEST_WORLD_FILE="$work/test-world" "${launch[@]}"
    else
      UW_TEST_WORLD_FILE="$work/test-world" "${launch[@]}"
    fi
    rm -f "$work/test-world"
  else
    "${launch[@]}"
  fi
  cand="$work/unity.apk"
  if [ "$release" = 1 ]; then
    # The package once more, from the APK itself, before the key signs anything; the keys must be in it.
    grep -q "^package: name='$RELEASE_PACKAGE' " <<< "$("$BT/aapt" dump badging "$cand")" \
      || { say "ERROR: the built APK is not $RELEASE_PACKAGE: not signed"; exit 1; }
    check_version "$cand" "$code" "$name" || { say "ERROR: not signed"; exit 1; }
    printf '%s\n' "$secret" "${signers[@]}" | check_release_keys "$cand" || exit 1
    check_not_debuggable "$cand" || exit 1
    sign_release "$cand" "$work/signed.apk" "$keystore" "$pass_file" "$key_alias" || exit 1
    rm -f "$cand"
    cand="$work/signed.apk"
  fi
  check_signature "$cand" "$signer" || exit 1
  check_apk "$cand" "$package" || exit 1
  check_java_log "$cand" "$work" "$([ "$hard$money" = 00 ] && echo 0 || echo 1)" "$release" || exit 1
  check_live_test_marker "$cand" "$live" || exit 1   # [sp-release]
  printf '%s' "$address" | check_test_world "$cand" "$world" "$money" || exit 1
  check_contents "$cand" "$licences" "$work" || exit 1
  mv -f "$cand" "$out"
  ls -la "$out"
  say "OK ($([ "$release" = 1 ] && echo "release key and keys" || echo "debug key")$([ "$live" = 1 ] && echo ", live-test build: TEST BUILD - NOT FOR PLAYERS, the test phones only, delete it after the test")$([ "$world" = 1 ] && echo ", test-world build$([ "$money" != 1 ] || echo " WITH MONEY"): $WORLD_BANNER, our own phones only, delete it with its world"), $(stat -c %s "$out") bytes)"
  [ "$release" != 1 ] || release_next_steps "$code" "$name"
}

# Tools/test_build_apk.sh sources this file for its functions.
if [ "${BASH_SOURCE[0]}" = "$0" ]; then
  main "$@"
fi
