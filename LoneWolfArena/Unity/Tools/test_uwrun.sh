#!/usr/bin/env bash
# The self-test of Tools/uwrun.sh, with stand-ins for the Unity Editor and the Unity CLI in a temporary
# folder: no Unity, no real slot, a minute or two. Tools/install_uwrun.sh runs it before installing.
#
#   bash Tools/test_uwrun.sh
#
# It checks what a slot tool shared by every lane must never get wrong:
#  - a process that merely names the slot (another lane's `tail` of a slot log) and the caller's own shell
#    survive a run; what the run started (even in a new session) does not;
#  - a uwrun killed with SIGKILL leaves no Editor running and the slot free;
#  - a time limit stops the Editor (exit 4);
#  - a slot held by what a dead uwrun left running is cleared by the next run;
#  - Goldens/ reaches the slot; logs and test results come back into the worktree's Logs/ with the
#    worktree's paths;
#  - a build whose signing settings reach Unity's build files fails and those files are deleted;
#  - no run starts (exit 3, no Editor, no wait for a slot) while a disk it writes to has less than
#    UW_MIN_FREE_GB free (default 5 GB), nor when the disk filled while it waited for its slot; status
#    always works;
#  - a shot (uwrun shot) runs the Editor with graphics (OpenGL core under xvfb-run, never -nographics),
#    delivers its PNG only outside the slots and the repository, deletes what the game wrote outside the
#    slot however the run ends (and nothing else), puts Unity's file of the game view's sizes back as it
#    was (the next shot, when uwrun was killed), runs one at a time, and refuses what it cannot do (exit 2)
#    without starting an Editor; an Editor that has taken its picture and never ends is ended (UW_SHOT_END_S), and the
#    picture delivered;
#  - the goldens APK (uwrun apk ... goldens) changes the slot only, for its build: the engine-free areas' test
#    assemblies and the golden runner's are built for the phone, every other test assembly stays in the
#    Editor, the worktree never changes and the next run's slot is the worktree's again; the APK is delivered
#    only when it holds the runner, every test assembly and golden file its run.txt names and ARM64 code
#    alone; a worktree without the runner is refused before any Editor starts;
#  - THE RELEASE FENCE (UW_RELEASE_KEYS_FD, from Tools/build_apk.sh --release): the keys come on a pipe (never
#    a file), are read before the wait for a slot (no copy of them outside the slot while it waits) and are
#    written into the slot only after the mirror, mode 600, only for the game's build of the test app's project
#    (com.lonewolf.arena.unity), with the release's version (WA_RELEASE_VERSION_CODE and WA_RELEASE_VERSION_NAME,
#    which reach that build's Editor alone; refused without the keys, by every command, and the keys without it);
#    neither a key variable nor the pipe reaches Unity and no development build is made; after the build
#    (done, failed, or killed: then the next run of the slot, first) the file, its .meta and the build files
#    made from it are wiped, with the Gradle home's workspaces that hold a value of the keys (as text, in a
#    jar, in a jar in an aar) and no other (Gradle's build cache stays off), no log is copied into the worktree
#    and no value of the keys is printed; any other use of the keys, keys from a file (a redirected file or an
#    older build_apk.sh's UW_RELEASE_KEYS), keys of another form, and a worktree whose project holds a keys file
#    in any folder are refused before a build starts;
#  - THE DEAD SERVERS (the owner's rule: local runs never touch the live servers): every run that starts an Editor
#    (compile, test, apk, shot, setup) gives it LW_SERVER_URL=http://127.0.0.1:9 and LW_MQTT_URL=ws://127.0.0.1:9
#    when the caller has none (or an empty one), passes the caller's own on this machine (127.0.0.1, localhost,
#    [::1]) as they are, and refuses any other (the live servers', a test name, a look-alike) with exit 2 before
#    anything starts: no Editor, no slot; status needs neither. uwrun test says so when a person's LW_LIVE_STATUS=1
#    (LiveStatusTests' one live call, GET /v1/status) is set.
#  - THE MACHINE'S MEMORY: no second Editor starts while the machine has less than UW_MIN_FREE_MB available (the
#    run waits, exit 5 when it never comes), and UW_EDITOR_MB more for each other run whose Editor is still
#    starting (two runs never count the same free memory: a stand-in Editor that takes its memory only after the
#    start lock is gone); the first Editor starts with what there is; the memory as a run starts and ends and the
#    least while it ran are printed and in the run log (rotated at 1 MB); at most UW_APK_MAX APK builds at once (one
#    that waits holds no slot; a build's command keeps its turn, after uwrun is killed too); every Editor gets
#    -job-worker-count UW_JOB_WORKERS and an APK build's Gradle heap UW_GRADLE_HEAP_MB (4096 for 0); a run that waits
#    for memory ends uwarm's open Editor when nobody used that for 5 minutes; a limit that is
#    no plain number is a setup problem; these settings, the slots' and the queue's are env.sh's alone (a caller's
#    are not taken);
#  - a FAST TEST APK (uwrun apk ... fast, or WA_FAST=1): BuildTools gets WA_FAST=1 for that build only; it is
#    delivered as one only when it holds ARM64 code alone (else with a note); never a release build (the keys'
#    pipe, the release package), never the goldens APK; another WA_FAST than 1 or 0 is a usage error;
#  - a TEST APK WITHOUT FRAME PACING (uwrun apk ... nopacing, or WA_NO_PACING=1): BuildTools gets WA_NO_PACING=1 for
#    that build only; it is delivered only when it holds no frame pacing library (else exit 1, no APK); never a
#    release build, the goldens APK, the live-test or test-world build or a fast test APK; another value than 1 or 0 is a
#    usage error;
#  - THE QUEUE: the runs waiting for a slot take it in turn, a priority lane's (UW_PRIORITY_LANES, by the
#    worktree's branch ulane/<lane>) before one that came first, a run that has waited UW_PRIORITY_AGE_S before
#    both; the APK builds waiting for their turn and the shots alike, and a run that holds its turn goes first for
#    a slot; a dead uwrun's place (and a half-written one) is deleted, one not renewed is passed over; status shows
#    the lines; settings that are not lane names or seconds are a setup problem; no place is left after the runs;
#  - THE C# COMPILER SERVERS (stand-ins that listen on one pipe, the newest taking it over): a run's end stops those
#    of ended runs that nobody can reach (an older one on the pipe, no compile on it), its own too, never the
#    newest, one with a compile on it, one of a run that still runs or of another slot folder; a run that waits for
#    memory stops them too, and says so;
#  - THE LIVE-TEST BUILD (sp-release; UW_LIVE_TEST_ACCOUNTS, from Tools/build_apk.sh --live-test): `uwrun apk` of the
#    game gives the accounts to that build's Editor alone, as WA_LIVE_TEST_ACCOUNTS (a caller's own reaches no
#    Editor); every other command, the goldens APK, a fast test APK, a release and accounts not of the form are
#    refused (exit 2) before any Editor starts;
#  - THE TEST-WORLD BUILD (UW_TEST_WORLD_FILE, from Tools/build_apk.sh --test-world): `uwrun apk` of the game gives that
#    build's Editor alone the path of the file with the world's address, as WA_TEST_WORLD_FILE (a caller's own reaches no
#    Editor), and neither what it prints nor the log it keeps holds a part of the address; every other command, the
#    goldens APK, a fast test APK, one without frame pacing, a release, the live-test build and a file without an address
#    are refused (exit 2) before any Editor starts;
#  - THE COPY into a slot is by content: a file that says the same keeps its date there whatever the worktree's (so Unity
#    compiles nothing for it), a changed one gets the time of the copy even when the worktree's date is older; the run log
#    counts them and names a test run's platform and filter; a run tries the slot its worktree had last first, an APK
#    build the last APK build's, which other runs take last;
#  - THE COMMIT an APK is built from: `uwrun apk` gives the build's Editor the short sha of the worktree's HEAD as
#    WA_COMMIT, with "+changes" when the project's folder holds a file that is not as in it (a changed one, a new one;
#    not one git ignores, nor one outside the project), nothing for a project in no git work tree; never a caller's
#    WA_COMMIT, and no other command's Editor gets one;
#  - THE PROCESSOR: the Editor's own session gets UW_CPU_NICE (default -5), 0 leaves it, no other value of the kind passes
#    (checked where the kernel shares by session and the test may set it: as root); so does every session of an APK build
#    with UW_APK_CPU_NICE (default -16), and its time limit counts only while it has a processor or asks for none: a build
#    that other work keeps from the processor goes on past it, one that hangs or gets next to nothing for four times as
#    long is stopped, and the next build finds what the stopped one made;
#  - the Unity CLI's access token, in the Editor's log, stays out of the log uwrun keeps in the worktree.
# Exit code 0: all passed; 1: a check failed (each printed); 3: no temporary folder.
set -uo pipefail
HERE="$(cd "$(dirname "$0")" && pwd -P)"
UWRUN="$HERE/uwrun.sh"
# (everything the test makes goes into a fresh temporary folder: with none (a full disk, a TMPDIR that is not
# there) its paths would be the machine's own, from /slots to /env.sh)
T="$(mktemp -d)" || { echo "test_uwrun: no temporary folder (mktemp failed)"; exit 3; }
[ -n "$T" ] && [ -d "$T" ] || { echo "test_uwrun: no temporary folder (mktemp failed)"; exit 3; }
FAILS=0
cleanup() {
  # (whatever a failed check left running: the runs of the test's slots, the stand-in compiler servers, the holders)
  for f in $(grep -lz -- "^UW_RUN_SLOT_DIR=$T/" /proc/[0-9]*/environ 2> /dev/null); do
    p="${f#/proc/}"
    kill -KILL "${p%/environ}" 2> /dev/null
  done
  for p in $(cat "$T/vbcs.pids" 2> /dev/null) ${DECOY:-} ${HOLDER:-} ${S2:-} ${CLIENT:-} ${BUSY:-}; do
    kill -KILL "$p" 2> /dev/null
  done
  rm -rf -- "${T:?}"
}
trap cleanup EXIT
ok() { printf 'test_uwrun: ok   %s\n' "$*"; }
bad() { printf 'test_uwrun: FAIL %s\n' "$*"; FAILS=$((FAILS + 1)); }
check() { local what="$1"; shift; if "$@"; then ok "$what"; else bad "$what"; fi; }

# What still runs for a test slot (its run's processes carry UW_RUN_SLOT_DIR; a C# compiler server outlives its run
# by design: 16).
left() {
  local f n=0
  for f in $(grep -lzxF -- "UW_RUN_SLOT_DIR=$T/slots/${1:-1}" /proc/[0-9]*/environ 2> /dev/null); do
    grep -qaF VBCSCompiler "${f%/environ}/cmdline" 2> /dev/null || n=$((n + 1))
  done
  echo "$n"
}
none_left() { local i; for i in $(seq 1 60); do [ "$(left "${1:-1}")" = 0 ] && return 0; sleep 0.25; done; return 1; }
# A process's start time (clock ticks after boot, as uwrun's run tokens have it).
start_of() { local s; s="$(cat "/proc/$1/stat")" && s="${s##*) }" && set -- $s && echo "${20}"; }
lock_free() { local i; for i in $(seq 1 12); do flock -n "$T/slots/1.lock" true && return 0; sleep 0.25; done; return 1; }
editor_runs() { pgrep -f "$T/fake/Unity" > /dev/null; }
# Waits until a file says something: said_in <file> <text> <quarter seconds>.
said_in() { local i; for i in $(seq 1 "$3"); do grep -qF -- "$2" "$1" && return 0; sleep 0.25; done; return 1; }

mkdir -p "$T/fake" "$T/slots" "$T/wt/LoneWolfArena/Unity/Assets/WolfArena/Scripts" "$T/wt/LoneWolfArena/Unity/Packages" \
  "$T/wt/LoneWolfArena/Unity/ProjectSettings" "$T/wt/LoneWolfArena/Unity/Goldens/Core"
P="$T/wt/LoneWolfArena/Unity"
echo "m_EditorVersion: 6000.3.30f1" > "$P/ProjectSettings/ProjectVersion.txt"
echo '{"dependencies":{}}' > "$P/Packages/manifest.json"
echo "class X {}" > "$P/Assets/WolfArena/Scripts/X.cs"
echo '{"probe": 1}' > "$P/Goldens/Core/probe.json"
cat > "$T/env.sh" << EOF
export UNITY_EDITOR="$T/fake/Unity"
export UNITY_CLI="$T/fake/unity-cli"
export UW_SLOT_DIR="$T/slots"
export UW_SLOTS=1
export UW_EDITORS_MAX=99
export UW_WAIT_S=60
export UW_GRADLE_HOME="$T/gradle"
export UW_MEMINFO="$T/meminfo"
export UW_MEMGROUP="$T/memgroup"
EOF
# The memory available on the stand-in machine (the kernel's /proc/meminfo, in the stand-in's file): mem_is <MB>.
mem_is() { printf 'MemTotal:       16000000 kB\nMemFree:          100000 kB\nMemAvailable: %12d kB\n' "$(($1 * 1024))" > "$T/meminfo"; }
mem_is 16000   # (plenty: checks 1 to 12 do not depend on the memory; 13 sets its own)
# (env.sh's settings outrank the caller's: an env.sh like the test's with the given settings changed, NAME VALUE ...;
# its path on stdout, a file of its own for each set of settings)
env_set() {
  local f
  f="$T/env.$(printf '%s\n' "$@" | md5sum | cut -c1-12).sh"
  cp "$T/env.sh" "$f.new"
  while [ $# -ge 2 ]; do
    grep -v "^export $1=" "$f.new" > "$f.tmp"
    printf 'export %s=%q\n' "$1" "$2" >> "$f.tmp"
    mv "$f.tmp" "$f.new"
    shift 2
  done
  mv "$f.new" "$f"
  echo "$f"
}
# The Editor stand-in (/bin/bash, so its process name is "Unity" as the real one's): FAKE_MODE ok (writes a
# log line naming a file in the slot, and test results with a failure), hang (never ends), spawn (leaves
# a process in a new session behind, as a Gradle daemon would), dip (the machine's memory falls to 2929 MB
# for 5 s while it runs), take (an Editor taking its memory late: makes FAKE_MARK, takes 3000 of the stand-in
# machine's 7000 MB after 5 s, gives them back and ends once FAKE_HOLD is gone) or vbcs (starts a stand-in C#
# compiler server on FAKE_PIPE, which adds its pid to FAKE_VBCS_PIDS, then ends; with FAKE_HOLD, once that is
# gone). With FAKE_ARGS_SEEN it adds its arguments and Gradle's heap from uwrun to that file (and WA_FAST and
# WA_NO_PACING, each on a line of its own).
cat > "$T/fake/Unity" << 'EOF'
#!/bin/bash
# (FAKE_MODE session: the head of a session of its own, as the real Editor makes itself; writes its session's share of the
# processor to FAKE_SHARE_SEEN until it is another than the kernel's, for 10 s at most)
if [ "${FAKE_MODE:-}" = session ] && [ "$(ps -o sid= -p $$ | tr -d ' ')" != "$$" ]; then exec setsid "$0" "$@"; fi
log="" proj="" results="" method="" all="$*"
while [ $# -gt 0 ]; do
  case "$1" in
    -logFile) log="$2"; shift ;;
    -projectPath) proj="$2"; shift ;;
    -testResults) results="$2"; shift ;;
    -executeMethod) method="$2"; shift ;;
  esac
  shift
done
# (with FAKE_ENV_SEEN: the game's server and relay as this Editor sees them, "unset" for none)
[ -n "${FAKE_ENV_SEEN:-}" ] && echo "server=${LW_SERVER_URL-unset} relay=${LW_MQTT_URL-unset}" > "$FAKE_ENV_SEEN"
# (with FAKE_CODE_SEEN: the server's code this Editor is given, "unset" for none) [sp-release]
[ -n "${FAKE_CODE_SEEN:-}" ] && echo "code=${LW_SERVER_CODE-unset}" > "$FAKE_CODE_SEEN"
# (with FAKE_LIVE_SEEN: the live-test build's accounts this Editor is given, "unset" for none) [sp-release]
[ -n "${FAKE_LIVE_SEEN:-}" ] && echo "livetest=${WA_LIVE_TEST_ACCOUNTS-unset}" > "$FAKE_LIVE_SEEN"
# (with FAKE_WORLD_SEEN: the test-world build's file with its address this Editor is given, "unset" for none)
[ -n "${FAKE_WORLD_SEEN:-}" ] && echo "testworld=${WA_TEST_WORLD_FILE-unset}" > "$FAKE_WORLD_SEEN"
# (with FAKE_COMMIT_SEEN: the commit an APK is built from, as this Editor is given it, "unset" for none)
[ -n "${FAKE_COMMIT_SEEN:-}" ] && echo "commit=${WA_COMMIT-unset}" > "$FAKE_COMMIT_SEEN"
[ -n "${FAKE_ARGS_SEEN:-}" ] && printf 'args: %s heap=%s\nfast=%s\nnopacing=%s\n' "$all" "${WA_GRADLE_HEAP_MB:-none}" "${WA_FAST:-none}" \
  "${WA_NO_PACING:-none}" >> "$FAKE_ARGS_SEEN"
{
  echo "stand-in editor for $proj"
  [ -f "$proj/Goldens/Core/probe.json" ] && echo "GOLDENS VISIBLE"
  echo "Assets/WolfArena/Scripts/X.cs(1,1): warning CS0219: the stand-in's warning in $proj/Assets/WolfArena/Scripts/X.cs"
  echo "WOLFARENA player scripts (Android): 1 assemblies compiled"
} >> "$log"
if [ -n "$results" ]; then
  cat > "$results" << XML
<test-run total="2" passed="1" failed="1" skipped="0" inconclusive="0"><test-case fullname="WolfArena.Probe.Fails" result="Failed"><failure><message>boom</message><stack-trace>at WolfArena.Probe.Fails () [0x00000] in $proj/Assets/WolfArena/Tests/Probe.cs:10</stack-trace></failure></test-case></test-run>
XML
fi
# Shot.Take: records what it was given, makes the game's own folders (and their list), writes the game view's
# sizes as Unity does, then the PNG (FAKE_MODE noshot: fails without one; hang: never ends; stuck: takes the picture and
# never ends, as an Editor that hangs at its own exit).
if [ "$method" = WolfArena.EditorTools.Shot.Take ]; then
  {
    echo "args: $all"
    echo "scene=$WA_SHOT_SCENE w=$WA_SHOT_W h=$WA_SHOT_H wait=$WA_SHOT_WAIT_S product=$WA_SHOT_PRODUCT mesa=$MESA_SHADER_CACHE_DISABLE display=${DISPLAY:-}"
    echo "sizes=$WA_SHOT_VIEW_SIZES"
  } > "$FAKE_SHOT_SEEN"
  data="$HOME/.config/unity3d/Wolf Arena/$WA_SHOT_PRODUCT"
  cache="$TMPDIR/Wolf Arena/$WA_SHOT_PRODUCT"
  mkdir -p "$data" "$cache" "${WA_SHOT_VIEW_SIZES%/*}"
  echo "a save" > "$data/prefs"
  echo "a cache" > "$cache/cached"
  printf '%s\n%s\n' "$data" "$cache" > "$WA_SHOT_DATA_LIST"
  echo "uwrun shot ${WA_SHOT_W}x${WA_SHOT_H}" > "$WA_SHOT_VIEW_SIZES"
  case "${FAKE_MODE:-ok}" in
    noshot) echo "WOLFARENA shot FAILED: the stand-in's failure" >> "$log"; exit 1 ;;
    hang) while :; do sleep 1; done ;;
  esac
  echo "stand-in png" > "$WA_SHOT_OUT"
  echo "WOLFARENA shot ok: the stand-in's" >> "$log"
  if [ "${FAKE_MODE:-ok}" = stuck ]; then while :; do sleep 1; done; fi
  exit 0
fi
held() { local i; for i in $(seq 1 300); do [ -e "${FAKE_HOLD:-}" ] || return 0; sleep 0.2; done; }
case "${FAKE_MODE:-ok}" in
  hang) while :; do sleep 1; done ;;
  spawn) setsid sleep 301 < /dev/null > /dev/null 2>&1 & ;;
  session)
    for i in $(seq 1 40); do
      cat /proc/$$/autogroup > "$FAKE_SHARE_SEEN"
      grep -q "nice 0$" "$FAKE_SHARE_SEEN" || break
      sleep 0.25
    done ;;
  dip)
    printf 'MemAvailable:  3000000 kB\n' > "$UW_MEMINFO"
    sleep 5
    printf 'MemAvailable: 16384000 kB\n' > "$UW_MEMINFO" ;;
  take)
    : > "$FAKE_MARK"
    sleep 5
    printf 'MemAvailable:  4096000 kB\n' > "$UW_MEMINFO"
    held
    printf 'MemAvailable:  7168000 kB\n' > "$UW_MEMINFO" ;;
  vbcs)
    n="$(grep -sc . "$FAKE_VBCS_PIDS")"
    # (as Unity's: the server gets none of the Editor's other file descriptors, so not the slot's lock or a turn)
    setsid python3 "${0%/*}/VBCSCompiler.py" "$FAKE_PIPE" "$FAKE_VBCS_PIDS" < /dev/null > /dev/null 2>&1 6>&- 7>&- 8>&- 9>&- &
    for i in $(seq 1 40); do m="$(grep -sc . "$FAKE_VBCS_PIDS")"; [ "${m:-0}" -gt "${n:-0}" ] && break; sleep 0.1; done
    held ;;
esac
exit 0
EOF
# The C# compiler server stand-in, as Roslyn's (its command line names VBCSCompiler): takes its pipe over (the file
# goes, a new socket at its path, as .NET's pipe server does), adds its pid to the list, and serves connections
# (holds each until the client closes it) for at most 5 minutes.
cat > "$T/fake/VBCSCompiler.py" << 'EOF'
import os
import select
import socket
import sys
import time

path, pids = sys.argv[1], sys.argv[2]
try:
    os.unlink(path)
except OSError:
    pass
server = socket.socket(socket.AF_UNIX, socket.SOCK_STREAM)
server.bind(path)
server.listen(8)
with open(pids, "a") as f:
    f.write("%d\n" % os.getpid())
conns = []
end = time.time() + 300
while time.time() < end:
    ready, _, _ = select.select([server] + conns, [], [], 1)
    for s in ready:
        if s is server:
            conns.append(server.accept()[0])
        elif not s.recv(64):
            conns.remove(s)
            s.close()
EOF
# The Unity CLI stand-in: `build <project> ... --execute-method <method> --output <apk> --log-file <log>`
# (with FAKE_CLI_ARGS_SEEN it records the Editor's arguments it was given, --args, and Gradle's heap from uwrun,
# and WA_FAST and WA_NO_PACING on lines of their own; with WA_FAST=1 BuildApk writes an APK (a zip) with ARM64 code
# alone, as the fast test APK's settings make it: FAKE_MODE oldfast, a BuildTools that knows no fast build, both ABIs;
# with WA_NO_PACING=1 one without Unity's frame pacing library: FAKE_MODE oldpacing, a BuildTools that knows no such
# build, with it, nozip a file that is no APK);
# FAKE_MODE leak also writes Bee's input data with a keystore password, as Unity does for a build signed with
# a custom keystore. With FAKE_CLI_SEEN it records the method and the slot's test assemblies' platforms as
# the build saw them ("<name> all" or "<name> Editor"). BuildGoldensApk writes a goldens APK (a zip): the
# runner's run.txt (one test assembly, one golden file), that file, IL2CPP's metadata naming the assemblies
# and an ARM64 library; FAKE_MODE norunner leaves the runner out of the metadata, short packs the golden file
# a byte short, armv7 adds ARMv7 code.
cat > "$T/fake/unity-cli" << 'EOF'
#!/bin/bash
proj="$2" out="" log="" method="" cliargs=""
while [ $# -gt 0 ]; do
  case "$1" in
    --output) out="$2"; shift ;; --log-file) log="$2"; shift ;; --execute-method) method="$2"; shift ;; --args) cliargs="$2"; shift ;;
  esac
  shift
done
# (with FAKE_ENV_SEEN: the game's server and relay as the build sees them, as the Editor stand-in records them)
[ -n "${FAKE_ENV_SEEN:-}" ] && echo "server=${LW_SERVER_URL-unset} relay=${LW_MQTT_URL-unset}" > "$FAKE_ENV_SEEN"
[ -n "${FAKE_CODE_SEEN:-}" ] && echo "code=${LW_SERVER_CODE-unset}" > "$FAKE_CODE_SEEN"
[ -n "${FAKE_LIVE_SEEN:-}" ] && echo "livetest=${WA_LIVE_TEST_ACCOUNTS-unset}" > "$FAKE_LIVE_SEEN"
[ -n "${FAKE_COMMIT_SEEN:-}" ] && echo "commit=${WA_COMMIT-unset}" > "$FAKE_COMMIT_SEEN"
if [ -n "${FAKE_WORLD_SEEN:-}" ]; then
  { echo "testworld=${WA_TEST_WORLD_FILE-unset}"; echo "money=${WA_TEST_WORLD_WITH_MONEY-unset}"; env | grep -c "^WA_LIVE_TEST\|^UW_TEST_WORLD"; } > "$FAKE_WORLD_SEEN"
  # (a build that writes the address into its log, whole and in parts: no build of ours does)
  if [ -n "${WA_TEST_WORLD_FILE:-}" ]; then
    cat "$WA_TEST_WORLD_FILE" >> "$FAKE_WORLD_SEEN"
    a="$(cat "$WA_TEST_WORLD_FILE")"
    echo "WOLFARENA settings $a, its gate ${a##*/}, its host $(cut -d/ -f3 <<< "$a")" >> "$log"
  fi
fi
[ -n "${FAKE_CLI_ARGS_SEEN:-}" ] && printf 'args=%s heap=%s\nfast=%s\nnopacing=%s\n' "$cliargs" "${WA_GRADLE_HEAP_MB:-none}" "${WA_FAST:-none}" \
  "${WA_NO_PACING:-none}" > "$FAKE_CLI_ARGS_SEEN"
# (as the real Editor logs the command line the CLI gave it: an argument a line, the access token among them)
[ -n "${FAKE_TOKEN:-}" ] && printf -- '-hubSessionId\nsession\n-accessToken\n%s\nCOMMAND LINE: -accessToken %s -x\n' \
  "$FAKE_TOKEN" "$FAKE_TOKEN" >> "$log"
echo "WOLFARENA apk Succeeded: $out" >> "$log"
mkdir -p "$proj/Library/Bee"
if [ "${FAKE_MODE:-ok}" = leak ]; then
  echo '{"GradleProjectCreateInfo":{"UseCustomKeystore":true,"KeystorePassword":"not-a-real-one"}}' > "$proj/Library/Bee/Player1-inputdata.json"
else
  echo '{"GradleProjectCreateInfo":{"UseCustomKeystore":false,"KeystorePassword":""}}' > "$proj/Library/Bee/Player1-inputdata.json"
fi
# (with FAKE_OBJECTS_SEEN: the compiled files that earlier builds left in this slot, and one more of this build's)
if [ -n "${FAKE_OBJECTS_SEEN:-}" ]; then
  mkdir -p "$proj/Library/Bee/objects"
  ls "$proj/Library/Bee/objects" > "$FAKE_OBJECTS_SEEN"
  : > "$proj/Library/Bee/objects/$(($(grep -c . "$FAKE_OBJECTS_SEEN") + 1)).o"
fi
if [ -n "${FAKE_CLI_SEEN:-}" ]; then
  { echo "method=$method"; python3 "${0%/*}/asmdefs.py" "$proj/Assets/WolfArena/Tests"; } > "$FAKE_CLI_SEEN"
fi
# A release build (its keys file in the slot): what Unity makes from it holds the keys' values, as a real build's
# files do (the compiled scripts, IL2CPP's metadata, the staging area, the .meta, the log and the output). With
# FAKE_KEYS_SEEN it records the file's mode as the build saw it and the key variables of its environment.
# FAKE_MODE fail ends the build without an APK; hang never ends it; work keeps the processor FAKE_CPU busy, as compilers do,
# for FAKE_WORK_S seconds by the clock; session starts an Editor and a Gradle, each in a session of its own, which write
# their session's share of the processor to FAKE_SHARE_SEEN.editor and .gradle.
keys="$proj/Assets/WolfArena/Scripts/App/BuildKeys.Release.cs"
if [ -f "$keys" ]; then
  secret="$(sed -n 's/.*saveSecret = "\([0-9a-f]*\)".*/\1/p' "$keys")"
  mkdir -p "$proj/Library/ScriptAssemblies" "$proj/Library/Bee/artifacts" "$proj/Temp/StagingArea"
  echo "$secret" > "$proj/Library/ScriptAssemblies/WolfArena.App.dll"
  echo "$secret" > "$proj/Library/Bee/artifacts/global-metadata.dat"
  echo "$secret" > "$proj/Temp/StagingArea/global-metadata.dat"
  echo "guid: 0123456789abcdef0123456789abcdef" > "$keys.meta"
  # (and Gradle's workspaces in its home: the unpacked Unity library with IL2CPP's metadata, a jar that holds
  # the secret compressed, an aar that holds such a jar)
  if [ -n "${GRADLE_USER_HOME:-}" ]; then
    ws="$GRADLE_USER_HOME/caches/9.3.1/transforms"
    mkdir -p "$ws/fence-plain/transformed/out/assets/bin/Data/Managed/Metadata" "$ws/fence-jar/transformed/out/jars" \
      "$ws/fence-aar/transformed"
    echo "$secret" > "$ws/fence-plain/transformed/out/assets/bin/Data/Managed/Metadata/global-metadata.dat"
    python3 -c '
import io, sys, zipfile
secret = sys.stdin.read().strip()
def jar():
    b = io.BytesIO()
    with zipfile.ZipFile(b, "w", zipfile.ZIP_DEFLATED) as z:
        z.writestr("keys/Keys.class", ("x" * 64 + secret) * 8)
    return b.getvalue()
open(sys.argv[1], "wb").write(jar())
with zipfile.ZipFile(sys.argv[2], "w", zipfile.ZIP_DEFLATED) as z:
    z.writestr("classes.jar", jar())
' "$ws/fence-jar/transformed/out/jars/classes.jar" "$ws/fence-aar/transformed/unityLibrary.aar" <<< "$secret"
  fi
  echo "WOLFARENA apk the stand-in's release build with $secret" >> "$log"
  echo "Error: the stand-in's error line names $secret" >> "$log"
  echo "the stand-in's output names $secret"
fi
if [ -n "${FAKE_KEYS_SEEN:-}" ]; then
  # (fd 3 looked at in this shell, before any $(...): a command substitution's own pipe takes the lowest free
  # file descriptor, often 3, while it runs)
  if [ -e "/proc/$$/fd/3" ]; then fd3=open; else fd3=closed; fi
  { echo "keys=$([ -f "$keys" ] && stat -c %a "$keys" || echo none)"
    echo "env=${UW_RELEASE_KEYS:-}${UW_RELEASE_KEYS_FD:-}${LW_KEY_DIR:-}${WA_DEVELOPMENT:-}"
    echo "version=${WA_RELEASE_VERSION_CODE-unset} ${WA_RELEASE_VERSION_NAME-unset}"
    echo "fd3=$fd3"; } > "$FAKE_KEYS_SEEN"
fi
case "${FAKE_MODE:-ok}" in
  fail) exit 1 ;;
  hang) while :; do sleep 1; done ;;
  work) taskset -c "$FAKE_CPU" bash -c 'while [ "$SECONDS" -lt "$0" ]; do :; done' "$FAKE_WORK_S" ;;
  session)
    for who in editor gradle; do FAKE_SHARE_SEEN="$FAKE_SHARE_SEEN.$who" "${0%/*}/Unity" -logFile /dev/null & done
    wait ;;
esac
case "$method" in
  *.BuildGoldensApk) python3 "${0%/*}/goldens_apk.py" "$out" "${FAKE_MODE:-ok}" ;;
  *)
    if [ "${WA_FAST:-}" = 1 ]; then
      python3 -c '
import sys, zipfile
with zipfile.ZipFile(sys.argv[1], "w") as apk:
    apk.writestr("lib/arm64-v8a/libil2cpp.so", "code")
    if sys.argv[2] == "oldfast":
        apk.writestr("lib/armeabi-v7a/libil2cpp.so", "code")
' "$out" "${FAKE_MODE:-ok}"
    elif [ "${WA_NO_PACING:-}" = 1 ] && [ "${FAKE_MODE:-ok}" != nozip ]; then
      python3 -c '
import sys, zipfile
with zipfile.ZipFile(sys.argv[1], "w") as apk:
    for abi in ("arm64-v8a", "armeabi-v7a"):
        apk.writestr("lib/%s/libil2cpp.so" % abi, "code")
        if sys.argv[2] == "oldpacing":
            apk.writestr("lib/%s/libswappywrapper.so" % abi, "code")
' "$out" "${FAKE_MODE:-ok}"
    else
      echo "apk" > "$out"
    fi
    ;;
esac
exit 0
EOF
cat > "$T/fake/asmdefs.py" << 'EOF'
import glob
import json
import os
import sys

for path in sorted(glob.glob(os.path.join(sys.argv[1], "*", "*.Tests.asmdef"))):
    with open(path, encoding="utf-8") as f:
        data = json.load(f)
    print(data["name"], ",".join(data.get("includePlatforms", [])) or "all")
EOF
cat > "$T/fake/goldens_apk.py" << 'EOF'
import sys
import zipfile

out, mode = sys.argv[1], sys.argv[2]
golden = b'{"probe": 1}'
names = ["WolfArena.GoldenRunner.Tests", "nunit.framework", "WolfArena.Core.Tests"]
if mode == "norunner":
    names.remove("WolfArena.GoldenRunner.Tests")
with zipfile.ZipFile(out, "w") as apk:
    apk.writestr("assets/GoldenRunner/run.txt", "wolfarena goldens 1\nassembly WolfArena.Core.Tests\nfile 12 Core/probe.json\n")
    apk.writestr("assets/GoldenRunner/Goldens/Core/probe.json", golden[:-1] if mode == "short" else golden)
    apk.writestr("assets/bin/Data/Managed/Metadata/global-metadata.dat", "\0".join(names))
    apk.writestr("lib/arm64-v8a/libil2cpp.so", "code")
    if mode == "armv7":
        apk.writestr("lib/armeabi-v7a/libil2cpp.so", "code")
EOF
chmod 755 "$T/fake/Unity" "$T/fake/unity-cli"
export UW_ENV="$T/env.sh"
# (the caller's own server and relay, and a person's LW_LIVE_STATUS, never reach these runs: section 13 gives each
# run its own)
unset LW_SERVER_URL LW_MQTT_URL LW_LIVE_STATUS LW_SERVER_CODE
# (nor this machine's uwarm: install_uwrun.sh's environment names it, and a check here would end the lanes' open Editor)
unset UW_BIN UW_HOME
# (checks 1 to 8 do not depend on this machine's free disk; check 9 sets its own limits)
export UW_MIN_FREE_GB=0
SLOT="$T/slots/1"

echo "test_uwrun: $UWRUN"

# 1. A normal run: the result, Goldens in the slot, the log in the worktree with the worktree's paths;
#    a process that names the slot's log and the caller (whose command line names the slot) survive.
mkdir -p "$SLOT/Logs"
bash -c 'sleep 120; true' decoy "$SLOT/Logs/uwrun-compile.log" &
DECOY=$!
out="$(bash -c 'bash "$0" compile "$1"; echo "rc=$? caller alive"' "$UWRUN" "$T/wt" "$SLOT/Logs/uwrun-compile.log" 2>&1)"
check "compile succeeds with the stand-in" grep -q "compile OK: 0 errors, 1 warnings" <<< "$out"
check "the caller whose command line names the slot survives" grep -q "rc=0 caller alive" <<< "$out"
check "another process naming the slot's log survives" kill -0 "$DECOY"
check "Goldens reaches the slot" grep -q "GOLDENS VISIBLE" "$SLOT/Logs/uwrun-compile.log"
check "the log is copied into the worktree's Logs/" test -f "$P/Logs/uwrun-compile.log"
check "the printed log path is the worktree's" grep -qF "log: $P/Logs/uwrun-compile.log" <<< "$out"
check "the worktree's log names the worktree's files" grep -qF "in $P/Assets/WolfArena/Scripts/X.cs" "$P/Logs/uwrun-compile.log"
check "the worktree's log does not name the slot" bash -c '! grep -qF "$0/" "$1"' "$SLOT" "$P/Logs/uwrun-compile.log"
check "nothing of the run is left" none_left
check "the slot is free" lock_free
kill -KILL "$DECOY" 2> /dev/null
wait "$DECOY" 2> /dev/null
DECOY=""

# 2. What the run started in a new session (a Gradle daemon would) is stopped at the end.
FAKE_MODE=spawn bash "$UWRUN" compile "$T/wt" > /dev/null 2>&1
check "a process the run started in its own session is stopped" none_left

# 3. Goldens deleted in the worktree are deleted in the slot.
rm -rf "$P/Goldens"
bash "$UWRUN" compile "$T/wt" > /dev/null 2>&1
check "Goldens gone from the worktree is gone from the slot" test ! -e "$SLOT/Goldens"

# 4. Test results: counts, the failure, its stack trace with the worktree's path; results in Logs/.
out="$(bash "$UWRUN" test "$T/wt" 2>&1)"
rc=$?
check "a failing test run exits 1" test "$rc" = 1
check "the failure is printed" grep -q "FAILED WolfArena.Probe.Fails" <<< "$out"
check "the stack trace names the worktree's file" grep -qF "in $P/Assets/WolfArena/Tests/Probe.cs:10" <<< "$out"
check "the results are copied into the worktree" grep -qF "results: $P/Logs/uwrun-test-results.xml" <<< "$out"

# 5. The time limit stops the Editor.
start=$(date +%s)
FAKE_MODE=hang UW_TIMEOUT=4 bash "$UWRUN" compile "$T/wt" > "$T/timeout.out" 2>&1
rc=$?
check "a run over its time limit exits 4" test "$rc" = 4
check "the timed-out Editor is stopped" none_left
check "the slot is free after the timeout" lock_free
check "the time limit is kept (well under a minute)" test $(($(date +%s) - start)) -lt 40

# 6. uwrun killed with SIGKILL: its Editor stops at once (it cannot wait for the time limit).
FAKE_MODE=hang UW_TIMEOUT=600 bash "$UWRUN" compile "$T/wt" > "$T/kill.out" 2>&1 &
U=$!
for i in $(seq 1 80); do pgrep -f "$T/fake/Unity" > /dev/null && break; sleep 0.25; done
check "the hanging stand-in runs" editor_runs
kill -KILL "$U"
wait "$U" 2> /dev/null
check "after SIGKILL of uwrun nothing of its run is left" none_left
check "after SIGKILL of uwrun the slot is free" lock_free

# 7. A slot held by what a dead uwrun left running (an older uwrun, or no parent-death signal): the next
#    run stops it, and only it.
sleep 300 &
DEAD=$!
kill -KILL "$DEAD"
wait "$DEAD" 2> /dev/null
UW_RUN_TOKEN="$DEAD.1" UW_RUN_SLOT_DIR="$SLOT" setsid flock "$T/slots/1.lock" sleep 300 < /dev/null > /dev/null 2>&1 &
for i in $(seq 1 40); do lock_free || break; sleep 0.25; done
printf '%s %s 2026-01-01T00:00:00Z compile %s\n' "$DEAD" "$DEAD.1" "$P" > "$T/slots/1.owner"
status="$(bash "$UWRUN" status 2>&1)"
check "status names the dead owner" grep -q "uwrun $DEAD is gone" <<< "$status"
out="$(bash "$UWRUN" compile "$T/wt" 2>&1)"
check "the next run stops the leftover and runs" grep -q "compile OK" <<< "$out"
check "it said why" grep -q "slot 1: uwrun $DEAD is gone" <<< "$out"
check "nothing is left afterwards" none_left

# 8. Signing settings that reach Unity's build files fail the build and are deleted; a clean build passes.
out="$(FAKE_MODE=leak bash "$UWRUN" apk "$T/wt" "$T/out/leak.apk" 2>&1)"
rc=$?
check "a build with signing settings in Unity's files fails" test "$rc" = 1
check "the leak is reported" grep -q "signing settings reached Unity" <<< "$out"
check "the leaking file is deleted" test ! -e "$SLOT/Library/Bee/Player1-inputdata.json"
check "no APK is delivered" test ! -e "$T/out/leak.apk"
TOKEN_VALUE="$(head -c 24 /dev/urandom | od -An -tx1 | tr -d ' \n')"
out="$(FAKE_TOKEN="$TOKEN_VALUE" bash "$UWRUN" apk "$T/wt" "$T/out/ok.apk" 2>&1)"
check "a clean build delivers its APK" test -s "$T/out/ok.apk"
check "the Unity CLI's access token stays out of the log kept in the worktree" \
  bash -c '[ "$(grep -c "<access token: not kept>" "$1")" = 2 ] && ! grep -qF -- "$0" "$1" && ! grep -qF -- "$0" <<< "$2"' \
  "$TOKEN_VALUE" "$P/Logs/uwrun-apk.log" "$out"
check "  the rest of the log is there" grep -qxF "session" "$P/Logs/uwrun-apk.log"

# 9. Free disk. A run never starts while a disk it writes to has less than UW_MIN_FREE_GB free (default
#    5 GB; 0 turns the check off): exit 3 with one clear line, before it waits for a slot, so no Editor
#    starts and the slot is not touched; the same when the disk filled while it waited for its slot.
#    status always works. A df stand-in reports FAKE_DF_KB free, or FAKE_DF_HELD_KB while slot 1 is held
#    (the disk filled during the wait); the last two checks use the real df.
mkdir -p "$T/fakebin"
cat > "$T/fakebin/df" << 'EOF'
#!/bin/bash
kb="$FAKE_DF_KB"
if [ -n "${FAKE_DF_HELD_KB:-}" ] && ! flock -n "$FAKE_DF_LOCK" true 2> /dev/null; then
  kb="$FAKE_DF_HELD_KB"
fi
echo "Filesystem     1024-blocks      Used Available Capacity Mounted on"
echo "/dev/stand-in    268435456 100000000 $kb 38% /"
EOF
chmod 755 "$T/fakebin/df"
GB=1048576   # (KiB)
disk_run() {  # <UW_MIN_FREE_GB, or - for the default> <free KiB> <uwrun arguments...>
  local min="$1" kb="$2"
  shift 2
  local -a limit=(-u UW_MIN_FREE_GB)
  [ "$min" = - ] || limit=("UW_MIN_FREE_GB=$min")
  env "${limit[@]}" PATH="$T/fakebin:$PATH" FAKE_DF_KB="$kb" FAKE_DF_LOCK="$T/slots/1.lock" bash "$UWRUN" "$@"
}
untouched() { test -e "$SLOT/Assets/untouched.probe" && test ! -e "$SLOT/Logs/uwrun-compile.log"; }
rm -f "$SLOT/Logs/uwrun-compile.log"
touch "$SLOT/Assets/untouched.probe"   # (a run's mirror of the worktree would delete it)
# (slot 1 busy: the process that holds its lock is the one killed below)
bash -c 'exec 7> "$0" && flock 7 && exec sleep 60' "$T/slots/1.lock" < /dev/null > /dev/null 2>&1 &
HOLDER=$!
for i in $(seq 1 40); do flock -n "$T/slots/1.lock" true || break; sleep 0.25; done
start=$(date +%s)
out="$(disk_run - $((GB * 9 / 2)) compile "$T/wt" 2>&1)"
rc=$?
check "below 5 GB free (the default) a run exits 3" test "$rc" = 3
check "it says how much is free, where" grep -qF "only 4.5 GB free on the disk of $T/slots" <<< "$out"
check "it says what a run needs" grep -qF "a run needs 5 GB free (UW_MIN_FREE_GB)" <<< "$out"
check "it does not wait for a busy slot first" test $(($(date +%s) - start)) -lt 20
check "it never said it waits for a slot" bash -c '! grep -q "waiting for a Unity slot" <<< "$0"' "$out"
kill -KILL "$HOLDER" 2> /dev/null
wait "$HOLDER" 2> /dev/null
HOLDER=""
check "its Editor never started and the slot is untouched" untouched
for c in test apk setup; do
  args=("$T/wt")
  [ "$c" = apk ] && args+=("$T/out/low.apk")
  disk_run - "$GB" "$c" "${args[@]}" > /dev/null 2>&1
  rc=$?
  check "uwrun $c refuses below the limit too" test "$rc" = 3
done
check "after the refused runs the slot is untouched" untouched
out="$(disk_run - 0 status 2>&1)"
rc=$?
check "status works on a full disk" test "$rc" = 0
out="$(disk_run - $((GB * 9 / 2)) status 2>&1)"
check "status shows the free disk and what a run needs" \
  grep -qF "free disk: 4.5 GB on the slots' disk (a run needs 5 GB free: UW_MIN_FREE_GB)" <<< "$out"
out="$(FAKE_DF_HELD_KB=$GB disk_run - $((GB * 6)) compile "$T/wt" 2>&1)"
rc=$?
check "a disk that filled while the run waited for its slot: exit 3" test "$rc" = 3
check "it says so" grep -qF "only 1.0 GB free on the disk of $T/slots" <<< "$out"
check "its Editor never started (the disk filled first)" untouched
check "the slot is free after the refusal" lock_free
check "its owner file is gone" test ! -e "$T/slots/1.owner"
out="$(disk_run 8 $((GB * 6)) compile "$T/wt" 2>&1)"
rc=$?
check "UW_MIN_FREE_GB=8 refuses with 6 GB free" test "$rc" = 3
check "and names its limit" grep -qF "a run needs 8 GB free (UW_MIN_FREE_GB)" <<< "$out"
out="$(disk_run abc $((GB * 6)) compile "$T/wt" 2>&1)"
rc=$?
check "a UW_MIN_FREE_GB that is not a number is a setup problem" test "$rc" = 3
check "and says so" grep -qF "UW_MIN_FREE_GB must be" <<< "$out"
out="$(disk_run - $((GB * 6)) compile "$T/wt" 2>&1)"
check "with 6 GB free a run goes" grep -q "compile OK" <<< "$out"
out="$(disk_run 0 0 compile "$T/wt" 2>&1)"
check "UW_MIN_FREE_GB=0 turns the check off" grep -q "compile OK" <<< "$out"
out="$(UW_MIN_FREE_GB=999999 bash "$UWRUN" compile "$T/wt" 2>&1)"
rc=$?
check "the real df: a run that needs 999999 GB exits 3" test "$rc" = 3
check "the real df: the free space is read and named" grep -qE "only [0-9]+\.[0-9] GB free on the disk of $T/slots" <<< "$out"
out="$(UW_MIN_FREE_GB=0.001 bash "$UWRUN" compile "$T/wt" 2>&1)"
check "the real df: a run that needs 1 MB goes" grep -q "compile OK" <<< "$out"

# 10. Shots. The Editor runs with graphics (OpenGL core under xvfb-run, never -nographics); the PNG goes only
#     where it was asked; the game's own folders (the list the Editor writes) are deleted however the run
#     ends, and nothing else; Unity's file of the game view's sizes is put back as it was (deleted when there
#     was none; by the next shot when uwrun was killed); one shot at a time; a refusal (exit 2) says why and
#     starts no Editor. The xvfb-run stand-in records its options and runs the command on display :99; the
#     shot's home and temporary folder are the test's.
mkdir -p "$T/xbin" "$T/home" "$T/tmp" "$T/shots"
cat > "$T/xbin/xvfb-run" << 'EOF'
#!/bin/bash
seen=""
while [ $# -gt 0 ]; do
  case "$1" in
    -a) seen+=" -a" ;;
    -f) seen+=" -f $2"; [ -e "$2" ] && seen+=" (there)"; shift ;;
    -e | -s) seen+=" $1 $2"; shift ;;
    *) break ;;
  esac
  shift
done
echo "$seen" > "$FAKE_XVFB_SEEN"
DISPLAY=:99 exec "$@"
EOF
chmod 755 "$T/xbin/xvfb-run"
SHOT_ENV=(-u XDG_CONFIG_HOME PATH="$T/xbin:$PATH" HOME="$T/home" TMPDIR="$T/tmp" FAKE_SHOT_SEEN="$T/shot.seen"
  FAKE_XVFB_SEEN="$T/xvfb.seen")
shot() { env "${SHOT_ENV[@]}" bash "$UWRUN" shot "$@"; }
CONFIG="$T/home/.config/unity3d"
SIZES="$CONFIG/Preferences/Editor-5.x/GameViewSizes.asset"
GAME="$CONFIG/Wolf Arena/Wolf Arena shot 1"
CACHE="$T/tmp/Wolf Arena/Wolf Arena shot 1"
REAL="$CONFIG/Wolf Arena/Wolf Arena"   # (the game's real folder: PlayMode tests and other runs share it)
gone() { local f; for f in "$@"; do [ ! -e "$f" ] || return 1; done; }
shot_free() { local i; for i in $(seq 1 12); do flock -n "$T/slots/shot.lock" true && return 0; sleep 0.25; done; return 1; }
mkdir -p "${SIZES%/*}" "$REAL"
echo "the user's own sizes" > "$SIZES"
cp -p "$SIZES" "$T/sizes.before"
echo "the real save" > "$REAL/prefs"
out="$(shot "$T/wt" Lobby "$T/shots/lobby.png" 2>&1)"
rc=$?
check "a shot succeeds with the stand-ins" test "$rc" = 0
check "it names the PNG" grep -qF "shot OK: $T/shots/lobby.png" <<< "$out"
check "an Editor that ends by itself is left to it" bash -c '! grep -q "ending it" <<< "$0"' "$out"
check "the PNG is delivered" grep -q "stand-in png" "$T/shots/lobby.png"
check "no PNG stays in the slot" gone "$SLOT/Logs/uwrun-shot.png"
check "the Editor has graphics: OpenGL core" grep -q -- " -force-glcore " "$T/shot.seen"
check "never -nographics" bash -c '! grep -q -- "-nographics" "$0"' "$T/shot.seen"
check "batch mode, the shot's method" grep -q -- "-batchmode .*-executeMethod WolfArena.EditorTools.Shot.Take" "$T/shot.seen"
check "the scene, 1280 x 720 and 2 s by default, the slot's product, no Mesa cache, the display" \
  grep -qxF "scene=Lobby w=1280 h=720 wait=2 product=Wolf Arena shot 1 mesa=true display=:99" "$T/shot.seen"
check "the Editor is told the game view sizes file uwrun puts back" grep -qxF "sizes=$SIZES" "$T/shot.seen"
check "xvfb-run: a free display, the auth file in the slot, the screen's size" \
  grep -qxF " -a -f $SLOT/uwrun-shot.xauth (there) -e $SLOT/Logs/uwrun-shot-xvfb.log -s -screen 0 1280x720x24" "$T/xvfb.seen"
check "the auth file is gone" gone "$SLOT/uwrun-shot.xauth"
check "the game's own folders are gone" gone "$GAME" "$CACHE"
check "an emptied company folder goes too" gone "$T/tmp/Wolf Arena"
check "the game's real folder stays" grep -q "the real save" "$REAL/prefs"
check "the list of the folders is gone" gone "$SLOT/uwrun-shot.data"
check "Unity's game view sizes are put back as they were" cmp -s "$SIZES" "$T/sizes.before"
check "nothing kept of them is left" gone "$T/slots/shot-sizes"
check "the log is in the worktree's Logs/" grep -qF "log: $P/Logs/uwrun-shot.log" <<< "$out"
check "nothing of the shot is left" none_left
check "the slot is free after the shot" lock_free
check "the shot lock is free after the shot" shot_free
check "status says no shot runs" bash -c '! grep -q "shot:" <<< "$(bash "$0" status 2>&1)"' "$UWRUN"

rm -f "$SIZES"
out="$(UW_SHOT_WAIT_S=0.5 shot "$T/wt" Bootstrap "$T/shots/boot.png" 960 540 2>&1)"
check "a shot with a size and a wait succeeds" grep -q "shot OK" <<< "$out"
check "the size and the wait reach the Editor" grep -qF "scene=Bootstrap w=960 h=540 wait=0.5 " "$T/shot.seen"
check "the screen has that size" grep -qF " -s -screen 0 960x540x24" "$T/xvfb.seen"
check "the game view sizes a shot made are deleted when there were none" gone "$SIZES"

echo "the user's own sizes" > "$SIZES"
out="$(FAKE_MODE=noshot shot "$T/wt" Lobby "$T/shots/no.png" 2>&1)"
rc=$?
check "a failed shot exits 1" test "$rc" = 1
check "it says so" grep -q "shot FAILED: exit 1" <<< "$out"
check "with the Editor's reason" grep -q "WOLFARENA shot FAILED: the stand-in's failure" <<< "$out"
check "a failed shot delivers no PNG" gone "$T/shots/no.png" "$SLOT/Logs/uwrun-shot.png"
check "a failed shot's folders are deleted too" gone "$GAME" "$CACHE"
check "a failed shot's game view sizes are put back" cmp -s "$SIZES" "$T/sizes.before"

# (an Editor that has taken its picture and hangs at its own exit: the picture counts, and uwrun ends the Editor)
start=$(date +%s)
out="$(FAKE_MODE=stuck UW_TIMEOUT=60 UW_ENV="$(env_set UW_SHOT_END_S 4)" shot "$T/wt" Lobby "$T/shots/stuck.png" 2>&1)"
rc=$?
check "a shot whose Editor never ends after its picture succeeds" test "$rc" = 0
check "it says what it did" grep -qF "the picture is taken, and Unity has not ended 4s later: ending it" <<< "$out"
check "its PNG is delivered" grep -q "stand-in png" "$T/shots/stuck.png"
check "well before its time limit" test $(($(date +%s) - start)) -lt 45
check "nothing of it is left" none_left
check "its folders are deleted and the game view sizes put back too" \
  bash -c '[ ! -e "$0" ] && [ ! -e "$1" ] && cmp -s "$2" "$3"' "$GAME" "$CACHE" "$SIZES" "$T/sizes.before"
for bad in x -1 1.5 601; do
  out="$(UW_ENV="$(env_set UW_SHOT_END_S "$bad")" shot "$T/wt" Lobby "$T/shots/x.png" 2>&1)"
  rc=$?
  check "UW_SHOT_END_S='$bad' is a setup problem" bash -c '[ "$0" = 3 ] && grep -qF "UW_SHOT_END_S must be" <<< "$1"' "$rc" "$out"
done

# (uwrun killed with SIGKILL during a shot: its Editor stops; the next shot deletes the folders and puts the
# game view sizes back)
env "${SHOT_ENV[@]}" FAKE_MODE=hang UW_TIMEOUT=600 bash "$UWRUN" shot "$T/wt" Arena "$T/shots/killed.png" > "$T/killed.out" 2>&1 &
U=$!
for i in $(seq 1 80); do grep -qs "uwrun shot" "$SIZES" && break; sleep 0.25; done
check "the hanging shot wrote the game view sizes" grep -q "uwrun shot 1280x720" "$SIZES"
check "a running shot holds the shot lock" bash -c '! flock -n "$0" true' "$T/slots/shot.lock"
check "status says a shot has its turn" grep -q "shot: one has its turn" <<< "$(bash "$UWRUN" status 2>&1)"
{ kill -KILL "$U"; wait "$U"; } 2> /dev/null   # (and no "Killed" notice)
check "after SIGKILL of uwrun nothing of the shot is left" none_left
check "the killed shot's folders are still there" test -e "$GAME"
mkdir -p "$T/elsewhere/Wolf Arena shot 1" "$CONFIG/Wolf Arena shot 1"
printf '%s\n' "$REAL" "$T/elsewhere/Wolf Arena shot 1" "$CONFIG/Wolf Arena/../Wolf Arena shot 1" >> "$SLOT/uwrun-shot.data"
out="$(shot "$T/wt" Lobby "$T/shots/after.png" 2>&1)"
check "the next shot runs" grep -q "shot OK" <<< "$out"
check "it deleted the killed shot's folders" gone "$GAME" "$CACHE"
check "never the game's real folder named in a list" grep -q "the real save" "$REAL/prefs"
check "never a folder outside Unity's and the temporary folders" test -d "$T/elsewhere/Wolf Arena shot 1"
check "never a path through /../" test -d "$CONFIG/Wolf Arena shot 1"
check "the game view sizes are as before the killed shot" cmp -s "$SIZES" "$T/sizes.before"
check "nothing kept of them is left after the next shot" gone "$T/slots/shot-sizes"

# (one shot at a time: a shot waits while another holds the shot lock, without a slot)
bash -c 'exec 7> "$0" && flock 7 && exec sleep 4' "$T/slots/shot.lock" < /dev/null > /dev/null 2>&1 &
HOLDER=$!
for i in $(seq 1 40); do shot_free || break; sleep 0.25; done
start=$(date +%s)
out="$(shot "$T/wt" Lobby "$T/shots/turn.png" 2>&1)"
check "a shot waits for the shot that runs" grep -q "waiting for the shot that runs to end" <<< "$out"
check "then it runs" grep -q "shot OK" <<< "$out"
check "only after the other one ended" test $(($(date +%s) - start)) -ge 3
wait "$HOLDER" 2> /dev/null
HOLDER=""

refused() {  # <what the refusal says> <uwrun shot arguments...>: exit 2, says so, no Editor
  local why="$1" out rc
  shift
  rm -f "$T/shot.seen"
  out="$(shot "$@" 2>&1)"
  rc=$?
  [ "$rc" = 2 ] && grep -qF -- "$why" <<< "$out" && [ ! -e "$T/shot.seen" ]
}
SIZE_WHY="each from 64 to 1920 and 1920 x 1080 in all at most"
check "a width without a height is refused" refused "uwrun shot <worktree> <scene> <out.png> [w h]" "$T/wt" Lobby "$T/shots/x.png" 1280
check "a scene that is not a name is refused" refused "the scene is a name of SceneNames.All" "$T/wt" ../Lobby "$T/shots/x.png"
check "an output that is not a PNG is refused" refused "the output must end in .png" "$T/wt" Lobby "$T/shots/x.jpg"
check "a side under 64 pixels is refused" refused "$SIZE_WHY" "$T/wt" Lobby "$T/shots/x.png" 63 720
check "a side over 1920 pixels is refused" refused "$SIZE_WHY" "$T/wt" Lobby "$T/shots/x.png" 1921 720
check "more than 1920 x 1080 pixels is refused" refused "$SIZE_WHY" "$T/wt" Lobby "$T/shots/x.png" 1920 1920
check "a size that is not a number is refused" refused "$SIZE_WHY" "$T/wt" Lobby "$T/shots/x.png" 12a0 720
UW_SHOT_WAIT_S=121 check "a wait over 120 s is refused" refused "UW_SHOT_WAIT_S is the seconds the scene runs" "$T/wt" Lobby "$T/shots/x.png"
UW_SHOT_WAIT_S=2,5 check "a wait in another language's numbers is refused" refused "UW_SHOT_WAIT_S is the seconds the scene runs" "$T/wt" Lobby "$T/shots/x.png"
check "a PNG into a slot is refused" refused "the PNG cannot go into a slot" "$T/wt" Lobby "$SLOT/Logs/x.png"
mkdir -p "$T/repo"
git init -q "$T/repo"
echo "ignored/" > "$T/repo/.gitignore"
check "a PNG into a git work tree is refused" refused "the PNG cannot go into the repository" "$T/wt" Lobby "$T/repo/shots/x.png"
out="$(shot "$T/wt" Lobby "$T/repo/ignored/x.png" 2>&1)"
check "a PNG into a folder git ignores is fine" test -s "$T/repo/ignored/x.png"
out="$(env "${SHOT_ENV[@]}" PATH="$T/fakebin:$T/xbin:$PATH" UW_MIN_FREE_GB=5 FAKE_DF_KB=$GB FAKE_DF_LOCK="$T/slots/1.lock" \
  bash "$UWRUN" shot "$T/wt" Lobby "$T/shots/x.png" 2>&1)"
rc=$?
check "a shot does not start below the free disk limit either (exit 3)" test "$rc" = 3
check "it says why" grep -qF "only 1.0 GB free on the disk of $T/slots" <<< "$out"
check "the refused shots left nothing" gone "$T/shots/x.png" "$SLOT/uwrun-shot.data" "$T/slots/shot-sizes" "$GAME"
check "and the game view sizes as they were" cmp -s "$SIZES" "$T/sizes.before"

# 11. The goldens APK (uwrun apk <worktree> <out.apk> goldens). In the slot only, for its build: the test
#     assemblies of the engine-free areas (Scripts/<Area>'s asmdef has noEngineReferences) and the runner's
#     (Tests/GoldenRunner) are built for the phone, every other test assembly stays in the Editor; the worktree
#     never changes and the next run's mirror puts the slot back. The APK is delivered only when it holds what
#     its run.txt names, and ARM64 code alone; a worktree without the runner is refused before the build, and
#     an unknown kind of APK is a usage error. (The CLI stand-in records what the build saw in $T/cli.seen.)
A="$P/Assets/WolfArena"
mkdir -p "$A/Scripts/Core" "$A/Scripts/App" "$A/Scripts/Editor" "$A/Tests/Core" "$A/Tests/App" "$A/Tests/Editor" "$A/Tests/GoldenRunner"
echo '{ "name": "WolfArena.Core", "noEngineReferences": true }' > "$A/Scripts/Core/WolfArena.Core.asmdef"
echo '{ "name": "WolfArena.App", "noEngineReferences": false }' > "$A/Scripts/App/WolfArena.App.asmdef"
echo '{ "name": "WolfArena.Editor", "includePlatforms": ["Editor"] }' > "$A/Scripts/Editor/WolfArena.Editor.asmdef"
echo '{ "name": "WolfArena.Core.Tests", "includePlatforms": ["Editor"], "excludePlatforms": [] }' > "$A/Tests/Core/WolfArena.Core.Tests.asmdef"
echo '{ "name": "WolfArena.App.Tests", "includePlatforms": [], "excludePlatforms": [] }' > "$A/Tests/App/WolfArena.App.Tests.asmdef"
echo '{ "name": "WolfArena.Editor.Tests", "includePlatforms": ["Editor"], "excludePlatforms": [] }' > "$A/Tests/Editor/WolfArena.Editor.Tests.asmdef"
echo '{ "name": "WolfArena.GoldenRunner.Tests", "includePlatforms": ["Editor"], "excludePlatforms": [] }' \
  > "$A/Tests/GoldenRunner/WolfArena.GoldenRunner.Tests.asmdef"
worktree_sum() { (cd "$P" && find Assets -type f -exec md5sum {} + | sort | md5sum); }
before="$(worktree_sum)"
rm -f "$T/cli.seen"
out="$(FAKE_CLI_SEEN="$T/cli.seen" bash "$UWRUN" apk "$T/wt" "$T/out/goldens.apk" goldens 2>&1)"
rc=$?
check "a goldens APK builds with the stand-ins" test "$rc" = 0
check "it is delivered" test -s "$T/out/goldens.apk"
check "its OK line names the goldens app" grep -qF "apk OK: $T/out/goldens.apk" <<< "$(grep -F "goldens: com.lonewolf.arena.unity.goldens" <<< "$out")"
check "it says what the APK holds" \
  grep -qF "uwrun: goldens APK: the runner, 1 test assemblies (WolfArena.Core.Tests), 1 golden files, arm64-v8a" <<< "$out"
check "the build ran BuildGoldensApk" grep -qxF "method=WolfArena.EditorTools.BuildTools.BuildGoldensApk" "$T/cli.seen"
check "for the build the engine-free area's tests were built for the phone" grep -qxF "WolfArena.Core.Tests all" "$T/cli.seen"
check "and the runner's" grep -qxF "WolfArena.GoldenRunner.Tests all" "$T/cli.seen"
check "the PlayMode tests stayed in the Editor" grep -qxF "WolfArena.App.Tests Editor" "$T/cli.seen"
check "the Editor's tests stayed in the Editor" grep -qxF "WolfArena.Editor.Tests Editor" "$T/cli.seen"
check "uwrun said which went where" grep -qF "uwrun: goldens: test assemblies built for the phone: WolfArena.Core.Tests WolfArena.GoldenRunner.Tests" <<< "$out"
check "the worktree did not change" test "$before" = "$(worktree_sum)"
check "no APK stays in the slot" gone "$SLOT/Builds/WolfArena.apk"
rm -f "$T/cli.seen"
out="$(FAKE_CLI_SEEN="$T/cli.seen" bash "$UWRUN" apk "$T/wt" "$T/out/game.apk" 2>&1)"
check "the next APK is the game's" grep -qxF "method=WolfArena.EditorTools.BuildTools.BuildApk" "$T/cli.seen"
check "its slot has the worktree's test assemblies again" \
  test "$(grep -v '^method=' "$T/cli.seen" | tr '\n' ' ')" = "WolfArena.App.Tests all WolfArena.Core.Tests Editor WolfArena.Editor.Tests Editor WolfArena.GoldenRunner.Tests Editor "
check "and no goldens line" bash -c '! grep -q "goldens" <<< "$0"' "$out"
bad_goldens() {  # <FAKE_MODE> <what uwrun must say>: exit 1, says it, no APK delivered or left in the slot
  local out rc
  rm -f "$T/out/bad.apk"
  out="$(FAKE_MODE="$1" bash "$UWRUN" apk "$T/wt" "$T/out/bad.apk" goldens 2>&1)"
  rc=$?
  [ "$rc" = 1 ] && grep -qF -- "$2" <<< "$out" && grep -qF "apk FAILED: the goldens APK is not complete" <<< "$out" \
    && gone "$T/out/bad.apk" "$SLOT/Builds/WolfArena.apk"
}
check "a goldens APK without the runner is not delivered" bad_goldens norunner \
  "uwrun: goldens APK: WolfArena.GoldenRunner.Tests is not in the app (IL2CPP's metadata)"
check "nor one with a golden file short" bad_goldens short \
  "uwrun: goldens APK: assets/GoldenRunner/Goldens/Core/probe.json is 11 bytes, run.txt says 12"
check "nor one with ARMv7 code" bad_goldens armv7 "uwrun: goldens APK: native libraries for arm64-v8a, armeabi-v7a (want arm64-v8a only)"
mv "$A/Tests/GoldenRunner" "$T/runner.away"
rm -f "$T/cli.seen"
out="$(FAKE_CLI_SEEN="$T/cli.seen" bash "$UWRUN" apk "$T/wt" "$T/out/norunner.apk" goldens 2>&1)"
rc=$?
check "a worktree without the golden runner is refused (exit 1)" test "$rc" = 1
check "it says to merge the runner first" grep -qF "this worktree has no golden runner (Assets/WolfArena/Tests/GoldenRunner): merge ulane/core first" <<< "$out"
check "no build ran for it" gone "$T/cli.seen" "$T/out/norunner.apk"
mv "$T/runner.away" "$A/Tests/GoldenRunner"
out="$(bash "$UWRUN" apk "$T/wt" "$T/out/x.apk" gold 2>&1)"
rc=$?
check "an unknown kind of APK is a usage error (exit 2)" test "$rc" = 2
check "the usage names the goldens APK (and the two other test APKs)" grep -qF "uwrun apk <worktree> <out.apk> [goldens|fast|nopacing]" <<< "$out"
check "  and every other command (its last: status)" grep -qF "  uwrun status " <<< "$out"
check "nothing of the goldens runs is left" none_left
check "the slot is free after them" lock_free

# 12. THE RELEASE FENCE (UW_RELEASE_KEYS_FD, from Tools/build_apk.sh --release). The keys, the text of
#     build_apk.sh's own release_keys_text with stand-in values, come on a pipe (file descriptor 3, as
#     build_apk.sh gives them) and reach the slot only after the mirror, mode 600, only for the game's build of
#     the test app's project (com.lonewolf.arena.unity, which BuildTools' ReleaseMode makes com.lonewolf.arena for
#     that build) with the release's version, which reaches that build's Editor alone (and is refused without the
#     keys, by every command); no key variable and not the pipe reach Unity and the build is no development build;
#     after it (done, failed, or killed: then the next run of the slot, first) the file, its .meta and the build
#     files made from it are wiped, no log goes into the worktree and no value of the keys is printed (the lines
#     show "<release key>"); any other use, keys from a file, keys of another form, another package and a
#     worktree whose project holds a keys file (in any folder) are refused before a build starts.
KEYS="Assets/WolfArena/Scripts/App/BuildKeys.Release.cs"
SECRET="$(head -c 24 /dev/urandom | od -An -tx1 | tr -d ' \n')"
SIGNER="$(head -c 32 /dev/urandom | od -An -tx1 | tr -d ' \n')"
EXTRA="$(head -c 32 /dev/urandom | od -An -tx1 | tr -d ' \n')"
keys_text() {  # [secret]: the keys as build_apk.sh gives them (stand-in values)
  bash -c '. "$1" && release_keys_text "$2" "$3" "$4"' _ "$HERE/build_apk.sh" "${1:-$SECRET}" "$SIGNER" "$EXTRA"
}
# uwrun with the keys on a pipe, file descriptor 3, and the release's version, as build_apk.sh runs it:
# release <uwrun arguments...>
RV=(WA_RELEASE_VERSION_CODE=33 WA_RELEASE_VERSION_NAME=1.15.0)
release() { env "${RV[@]}" UW_RELEASE_KEYS_FD=3 bash "$UWRUN" "$@" 3< <(keys_text); }
in_files() { grep -rqaF -- "$SECRET" "$@" 2> /dev/null; }   # (a value of the keys in these files or folders)
G="$T/gradle/caches/9.3.1/transforms"   # (the stand-in Unity CLI's Gradle workspaces of a release build)
release_gone() {  # what a release build put into the slot or made there from the keys, and its mark
  gone "$SLOT/$KEYS" "$SLOT/$KEYS.meta" "$SLOT/Library/ScriptAssemblies" "$SLOT/Library/Bee" "$SLOT/Temp" \
    "$SLOT/Builds" "$SLOT/Logs/uwrun-apk.log" "$SLOT/Logs/uwrun-apk.out" "$SLOT/uwrun-release.wipe" && ! in_files "$SLOT" \
    && gone "$G/fence-plain" "$G/fence-jar" "$G/fence-aar" && ! in_files "$T/gradle"
}
package_is() { printf 'PlayerSettings:\n  applicationIdentifier:\n    Android: %s\n  buildNumber:\n' "$1" > "$P/ProjectSettings/ProjectSettings.asset"; }
mkdir -p "$T/keys" "$P/Logs" "$G/other/transformed"
echo "another build's workspace" > "$G/other/transformed/classes.dex"
K="$T/keys/BuildKeys.Release.cs"
package_is com.lonewolf.arena.unity   # (the release is built from the test app's project, as every build)
before="$(worktree_sum)"
echo "an earlier build's log" > "$P/Logs/uwrun-apk.log"
rm -f "$T/keys.seen"
out="$(LW_KEY_DIR="$T/keys" WA_DEVELOPMENT=1 FAKE_KEYS_SEEN="$T/keys.seen" release apk "$T/wt" "$T/out/release.apk" 2>&1)"
rc=$?
check "a release build with the keys on a pipe builds" test "$rc" = 0
check "it delivers its APK" test -s "$T/out/release.apk"
check "the build saw the keys file in the slot, mode 600" grep -qxF "keys=600" "$T/keys.seen"
check "no key variable reached Unity, nor WA_DEVELOPMENT" grep -qxF "env=" "$T/keys.seen"
check "nor the keys' pipe (uwrun closed it once read)" grep -qxF "fd3=closed" "$T/keys.seen"
check "the build was given the release's version (BuildTools' ReleaseMode makes it the release)" \
  grep -qxF "version=33 1.15.0" "$T/keys.seen"
check "no keys file anywhere but the slot (the test's folders, the slot aside)" \
  bash -c '! grep -rlaF --exclude-dir=slots -- "$0" "$1"' "$SECRET" "$T"
check "the keys file, its .meta, the build files made from it and the run's logs are wiped in the slot" release_gone
check "  and Gradle's workspaces that hold the keys (plain, in a jar, in a jar in an aar)" \
  gone "$G/fence-plain" "$G/fence-jar" "$G/fence-aar"
check "  but not the Gradle home's other workspaces" test -s "$G/other/transformed/classes.dex"
check "  and it says so" grep -qF "release build: removed 3 workspace(s) or file(s) holding its keys from the Gradle home" <<< "$out"
check "Gradle's build cache stays off (its entries are gzipped tar files: the keys in one would escape the wipe)" \
  grep -qxF "org.gradle.caching=false" "$T/gradle/gradle.properties"
check "no log went into the worktree (nor stays from an earlier build)" gone "$P/Logs/uwrun-apk.log"
check "the worktree did not change" test "$before" = "$(worktree_sum)"
check "no value of the keys is in the worktree" bash -c '! grep -rqaF -- "$0" "$1"' "$SECRET" "$P"
check "nor in what uwrun printed" bash -c '! grep -qF -- "$0" <<< "$1"' "$SECRET" "$out"
check "the build's lines are printed with the values blanked out" \
  grep -qF "WOLFARENA apk the stand-in's release build with <release key>" <<< "$out"
check "it says the keys were in the slot for this build only" \
  grep -qF "release build of com.lonewolf.arena 1.15.0 (versionCode 33): the keys are in slot 1 for this build only" <<< "$out"
check "its OK line says the slot was wiped" grep -qF "release build: its keys and build files wiped in slot 1" <<< "$out"
check "nothing of the release build is left running" none_left
check "the slot is free after it" lock_free

out="$(FAKE_MODE=fail release apk "$T/wt" "$T/out/failed.apk" 2>&1)"
rc=$?
check "a failed release build exits 1" test "$rc" = 1
check "it delivers nothing" gone "$T/out/failed.apk"
check "its keys and build files are wiped too" release_gone
check "its error lines are printed with the values blanked out" grep -qF "Error: the stand-in's error line names <release key>" <<< "$out"
check "no value in what it printed" bash -c '! grep -qF -- "$0" <<< "$1"' "$SECRET" "$out"

# (uwrun itself in the background, not release(): $! would be the subshell that runs the function, and its
# SIGKILL would leave uwrun running; env replaces itself with uwrun, so $! is uwrun)
FAKE_MODE=hang UW_TIMEOUT=600 UW_RELEASE_KEYS_FD=3 env "${RV[@]}" bash "$UWRUN" apk "$T/wt" "$T/out/killed.apk" 3< <(keys_text) \
  > "$T/killed_release.out" 2>&1 &
U=$!
for i in $(seq 1 80); do [ -e "$SLOT/Library/ScriptAssemblies/WolfArena.App.dll" ] && break; sleep 0.25; done
check "the hanging release build has its keys in the slot" test -e "$SLOT/$KEYS"
check "status says a release build holds the slot" \
  grep -qF "slot 1: a release build: its keys and build files are in the slot until it ends" <<< "$(bash "$UWRUN" status 2>&1)"
{ kill -KILL "$U"; wait "$U"; } 2> /dev/null
check "after SIGKILL of uwrun nothing of the release build runs" none_left
check "the slot stays marked, its files there" test -e "$SLOT/uwrun-release.wipe" -a -e "$SLOT/Library/Bee"
check "  and its Gradle workspaces" test -e "$G/fence-plain" -a -e "$G/fence-jar" -a -e "$G/fence-aar"
check "status says the slot holds a release build's files" \
  grep -qF "slot 1: a release build's keys and build files are still there" <<< "$(bash "$UWRUN" status 2>&1)"
out="$(bash "$UWRUN" setup "$T/wt" 2>&1)"
check "the next run of the slot wipes them first" \
  grep -qF "slot 1: a release build that was killed left its keys and build files here: wiping them first" <<< "$out"
check "then runs" grep -q "setup OK" <<< "$out"
check "nothing of the killed release build is left in the slot, nor in the Gradle home" release_gone
check "  where the other workspaces stay" test -s "$G/other/transformed/classes.dex"
check "setup's copy of the slot's assets brought no keys file into the worktree" gone "$P/$KEYS" "$P/$KEYS.meta"
check "no value of the keys is in the worktree after it" bash -c '! grep -rqaF -- "$0" "$1"' "$SECRET" "$P"

refused_release() {  # <keys text file> <what uwrun says> <uwrun arguments...>: the text on a pipe (fd 3): exit 2,
  # says it, shows no value, no build, keys not in the slot
  local file="$1" why="$2" out rc
  shift 2
  rm -f "${T:?}/keys.seen"
  out="$(env ${RV[@]+"${RV[@]}"} UW_RELEASE_KEYS_FD=3 FAKE_KEYS_SEEN="$T/keys.seen" bash "$UWRUN" "$@" 3< <(cat "$file") 2>&1)"
  rc=$?
  [ "$rc" = 2 ] && grep -qF -- "$why" <<< "$out" && gone "$T/keys.seen" "$SLOT/$KEYS" "$SLOT/uwrun-release.wipe" \
    && ! grep -qF -- "$SECRET" <<< "$out"
}
refused_with() {  # <what uwrun says> <variable=value...> -- <uwrun arguments...>: fd 3 a plain file: exit 2, says
  # it, no build
  local why="$1" out rc
  local -a vars=()
  shift
  while [ "$1" != -- ]; do vars+=("$1"); shift; done
  shift
  rm -f "${T:?}/keys.seen"
  out="$(env "${vars[@]}" FAKE_KEYS_SEEN="$T/keys.seen" bash "$UWRUN" "$@" 3< "$K" 2>&1)"
  rc=$?
  [ "$rc" = 2 ] && grep -qF -- "$why" <<< "$out" && gone "$T/keys.seen" "$SLOT/$KEYS" "$SLOT/uwrun-release.wipe"
}
keys_text > "$K"
chmod 600 "$K"
check "the keys are refused for the goldens APK" refused_release "$K" "never the goldens APK" apk "$T/wt" "$T/out/x.apk" goldens
for c in compile test setup status; do
  args=("$T/wt")
  [ "$c" = status ] && args=()
  check "the keys are refused for uwrun $c" refused_release "$K" "UW_RELEASE_KEYS_FD is only for the release APK build" "$c" ${args[@]+"${args[@]}"}
done
check "and for a shot" refused_release "$K" "UW_RELEASE_KEYS_FD is only for the release APK build" shot "$T/wt" Lobby "$T/shots/x.png"
check "keys from a file (a redirect, not a pipe) are refused" \
  refused_with "file descriptor 3 is no pipe" UW_RELEASE_KEYS_FD=3 -- apk "$T/wt" "$T/out/x.apk"
check "a keys file named in UW_RELEASE_KEYS (an older build_apk.sh) is refused" \
  refused_with "UW_RELEASE_KEYS (a keys file) is not taken" UW_RELEASE_KEYS="$K" -- apk "$T/wt" "$T/out/x.apk"
check "a file descriptor that is not 3 to 9 is refused" \
  refused_with "UW_RELEASE_KEYS_FD is the file descriptor (3 to 9)" UW_RELEASE_KEYS_FD=0 -- apk "$T/wt" "$T/out/x.apk"
check "a closed file descriptor is refused" \
  refused_with "file descriptor 5 is no pipe" UW_RELEASE_KEYS_FD=5 -- apk "$T/wt" "$T/out/x.apk"
{ cat "$K"; echo "class More { }"; } > "$T/keys/more.cs"
check "keys with more in them are refused" refused_release "$T/keys/more.cs" "not the release keys that Tools/build_apk.sh --release gives" apk "$T/wt" "$T/out/x.apk"
sed 's/saveSecret = "[0-9a-f]\([0-9a-f]*\)"/saveSecret = "X\1"/' "$K" > "$T/keys/hexless.cs"
check "a secret that is not hex is refused" refused_release "$T/keys/hexless.cs" "not the release keys that" apk "$T/wt" "$T/out/x.apk"
keys_text "${SECRET:0:31}" > "$T/keys/short.cs"
check "a secret of 31 characters is refused" refused_release "$T/keys/short.cs" "not the release keys that" apk "$T/wt" "$T/out/x.apk"
{ cat "$K"; head -c 17000 /dev/zero | tr '\0' '/'; } > "$T/keys/big.cs"
check "keys of more than 16 KB are refused" refused_release "$T/keys/big.cs" "too big for the release keys" apk "$T/wt" "$T/out/x.apk"
package_is com.lonewolf.arena
check "the keys go into no project that holds the real game's package (a project is always the test app's)" \
  refused_release "$K" "the release is built from the test app's project (com.lonewolf.arena.unity" apk "$T/wt" "$T/out/x.apk"
package_is com.example.other
check "  nor into one of another package" \
  refused_release "$K" "builds 'com.example.other': nothing built" apk "$T/wt" "$T/out/x.apk"
package_is com.lonewolf.arena.unity
RV=()
check "the keys without the release's version build nothing" \
  refused_release "$K" "the release's version comes with the keys" apk "$T/wt" "$T/out/x.apk"
RV=(WA_RELEASE_VERSION_CODE=33)
check "  nor with its code alone" refused_release "$K" "the release's version comes with the keys" apk "$T/wt" "$T/out/x.apk"
RV=(WA_RELEASE_VERSION_CODE=033 WA_RELEASE_VERSION_NAME=1.15.0)
check "  nor with a code that is not plain digits" refused_release "$K" "the release's version comes with the keys" apk "$T/wt" "$T/out/x.apk"
RV=(WA_RELEASE_VERSION_CODE=33 WA_RELEASE_VERSION_NAME=1.15.0-test)
check "  nor with a name that is not 2 to 4 numbers" refused_release "$K" "the release's version comes with the keys" apk "$T/wt" "$T/out/x.apk"
RV=(WA_RELEASE_VERSION_CODE=33 WA_RELEASE_VERSION_NAME=1.15.0)
for c in compile test setup apk status; do
  args=("$T/wt")
  [ "$c" = apk ] && args+=("$T/out/x.apk")
  [ "$c" = status ] && args=()
  check "a release version without the keys is refused by uwrun $c" \
    refused_with "come only with the release keys" WA_RELEASE_VERSION_CODE=33 WA_RELEASE_VERSION_NAME=1.15.0 -- "$c" ${args[@]+"${args[@]}"}
done
check "  and so is an empty one" refused_with "come only with the release keys" WA_RELEASE_VERSION_NAME= -- apk "$T/wt" "$T/out/x.apk"
rm -f "${T:?}/keys/"*.cs
for where in "$KEYS" "$KEYS.meta" "Assets/WolfArena/Scripts/Game/BuildKeys.Release.cs" "Logs/BuildKeys.Release.cs.old" \
  ".build_apk.abc123/BuildKeys.Release.cs"; do
  mkdir -p "$(dirname "$P/$where")"
  keys_text > "$P/$where"
  for c in compile apk setup; do
    args=("$T/wt")
    [ "$c" = apk ] && args+=("$T/out/x.apk")
    out="$(bash "$UWRUN" "$c" "${args[@]}" 2>&1)"
    rc=$?
    check "a worktree whose project holds $where: uwrun $c refuses (exit 3)" test "$rc" = 3
    check "  and says to delete it" grep -qF "$P/$where is a release build's keys file: it never belongs in a worktree" <<< "$out"
  done
  rm -f "${P:?}/${where:?}"
done
rmdir "$P/.build_apk.abc123"
check "nothing of the release fence's runs is left" none_left
check "the slot is free after them" lock_free

# 13. THE DEAD SERVERS (the owner's rule: local runs never touch the live servers). Every run that starts an
#     Editor gives it the dead server and relay (this machine's discard port) when the caller has none or an empty
#     one; the caller's own on this machine reach the Editor as they are; any other (the live servers', a test
#     name, a look-alike) stops the run with exit 2 and one line that shows no value, before anything starts: no
#     Editor, no slot (the mirror would delete the probe), no keys read; status needs neither. The stand-ins record
#     the server and relay their environment holds (FAKE_ENV_SEEN).
ENV_SEEN="$T/env.seen"
DEAD="server=http://127.0.0.1:9 relay=ws://127.0.0.1:9"
LIVE_SERVER="https://wa-api.wolfarena.workers.dev"   # (ServerConfig.BaseUrl)
LIVE_RELAY="wss://wa-relay.wolfarena.workers.dev/mqtt"   # (Cloud.RELAY_URL)
SERVER_NO="LW_SERVER_URL is not a server on this machine"
RELAY_NO="LW_MQTT_URL is not a relay on this machine"
with_env() {  # <variable=value...> -- <uwrun arguments...>: uwrun with these and no other server or relay (out, rc)
  local -a vars=()
  while [ "$1" != -- ]; do vars+=("$1"); shift; done
  shift
  rm -f "${ENV_SEEN:?}"
  out="$(env -u LW_SERVER_URL -u LW_MQTT_URL ${vars[@]+"${vars[@]}"} FAKE_ENV_SEEN="$ENV_SEEN" bash "$UWRUN" "$@" 2>&1)"
  rc=$?
}
seen() { cat "$ENV_SEEN" 2> /dev/null; }
for c in compile test setup apk; do
  args=("$T/wt")
  [ "$c" = apk ] && args+=("$T/out/dead.apk")
  with_env -- "$c" "${args[@]}"
  check "uwrun $c without LW_SERVER_URL and LW_MQTT_URL: its Editor gets the dead server and relay" test "$(seen)" = "$DEAD"
done
check "  and the APK is built all the same" test -s "$T/out/dead.apk"
rm -f "$T/out/dead.apk"
with_env "${SHOT_ENV[@]}" -- shot "$T/wt" Lobby "$T/shots/dead.png"
check "uwrun shot without them: its Editor gets the dead server and relay" test "$(seen)" = "$DEAD"
check "  and the shot is taken" test "$rc" = 0
rm -f "$T/shots/dead.png"
with_env LW_SERVER_URL= LW_MQTT_URL= -- compile "$T/wt"
check "empty ones count as none" test "$(seen)" = "$DEAD"
own() {  # <server> <relay>: the run goes, and both reach its Editor as they are
  with_env LW_SERVER_URL="$1" LW_MQTT_URL="$2" -- compile "$T/wt"
  [ "$rc" = 0 ] && [ "$(seen)" = "server=$1 relay=$2" ]
}
check "a lane's mocks on 127.0.0.1 reach the Editor as they are" own http://127.0.0.1:47841 ws://127.0.0.1:47821/mqtt
check "  on localhost, with a path and a query" own http://localhost:8787/api/ "wss://localhost/mqtt?v=1"
check "  on [::1], over https" own "https://[::1]:8787" "ws://[::1]:47821/mqtt"
with_env LW_SERVER_URL=http://127.0.0.1:47841 -- compile "$T/wt"
check "a server of its own and no relay: the relay is the dead one" \
  test "$(seen)" = "server=http://127.0.0.1:47841 relay=ws://127.0.0.1:9"
refused_url() {  # <what uwrun says> <variable=value...> -- <uwrun arguments...>: exit 2, says it, shows none of the
  # addresses, no Editor, the slot untouched (the run's mirror of the worktree would delete the probe)
  local why="$1" v
  shift
  local -a vars=()
  while [ "$1" != -- ]; do vars+=("$1"); shift; done
  touch "$SLOT/Assets/untouched.probe"
  with_env "${vars[@]}" "$@"
  [ "$rc" = 2 ] && grep -qF -- "$why" <<< "$out" && gone "$ENV_SEEN" && test -e "$SLOT/Assets/untouched.probe" || return 1
  for v in "${vars[@]}"; do
    case "$v" in LW_SERVER_URL=* | LW_MQTT_URL=*) ! grep -qF -- "${v#*=}" <<< "$out" || return 1 ;; esac
  done
}
for c in compile test apk shot setup; do
  args=("$T/wt")
  pre=()
  case "$c" in
    apk) args+=("$T/out/live.apk") ;;
    shot) args+=(Lobby "$T/shots/live.png"); pre=("${SHOT_ENV[@]}") ;;
  esac
  check "uwrun $c refuses the live server (exit 2, before anything starts)" \
    refused_url "$SERVER_NO" ${pre[@]+"${pre[@]}"} LW_SERVER_URL="$LIVE_SERVER" -- "$c" "${args[@]}"
  check "uwrun $c refuses the live relay" refused_url "$RELAY_NO" ${pre[@]+"${pre[@]}"} LW_MQTT_URL="$LIVE_RELAY" -- "$c" "${args[@]}"
  check "  and both, with a mock of its own for the other" \
    refused_url "$SERVER_NO" ${pre[@]+"${pre[@]}"} LW_SERVER_URL="$LIVE_SERVER" LW_MQTT_URL=ws://127.0.0.1:47821 -- "$c" "${args[@]}"
done
check "no APK and no PNG of the refused runs" gone "$T/out/live.apk" "$T/shots/live.png"
for url in https://x.test/api/ http://127.0.0.1.example.com http://localhost.example.com:8787 \
  http://127.0.0.1:9@wa-api.wolfarena.workers.dev "http://127.0.0.1?@wa-api.wolfarena.workers.dev" ws://127.0.0.1:9; do
  check "LW_SERVER_URL=$url is refused" refused_url "$SERVER_NO" LW_SERVER_URL="$url" -- compile "$T/wt"
done
for url in wss://x.test/mqtt ws://localhost.example.com/mqtt "ws://[::1]@wa-relay.wolfarena.workers.dev/mqtt" \
  http://127.0.0.1:9; do
  check "LW_MQTT_URL=$url is refused" refused_url "$RELAY_NO" LW_MQTT_URL="$url" -- compile "$T/wt"
done
rm -f "${T:?}/keys.seen"
touch "$SLOT/Assets/untouched.probe"
out="$(LW_SERVER_URL="$LIVE_SERVER" FAKE_KEYS_SEEN="$T/keys.seen" release apk "$T/wt" "$T/out/live.apk" 2>&1)"
rc=$?
check "a release build with the live server is refused too (exit 2), its keys never read into the slot" \
  bash -c '[ "$0" = 2 ] && grep -qF -- "$1" <<< "$2"' "$rc" "$SERVER_NO" "$out"
check "  no build ran" gone "$T/keys.seen" "$SLOT/$KEYS" "$SLOT/uwrun-release.wipe" "$T/out/live.apk"
check "  the slot is untouched" test -e "$SLOT/Assets/untouched.probe"
with_env LW_SERVER_URL="$LIVE_SERVER" LW_MQTT_URL="$LIVE_RELAY" -- status
check "status starts no Editor and needs neither: it works with any" test "$rc" = 0
# LW_LIVE_STATUS=1, a person's opt-in for one run (Tests/Net/Http/LiveStatusTests name the live server in-process
# and ask it for GET /v1/status): uwrun test says so, and the Editor still gets the dead two (the stand-ins' test
# run ends 1: its probe fails on purpose, section 4)
LIVE_STATUS_SAID="uwrun: LW_LIVE_STATUS=1: LiveStatusTests ask the live server for GET /v1/status (read only), on purpose"
with_env LW_LIVE_STATUS=1 -- test "$T/wt"
check "uwrun test with LW_LIVE_STATUS=1 says that LiveStatusTests will ask the live server" grep -qF -- "$LIVE_STATUS_SAID" <<< "$out"
check "  and runs: its Editor gets the dead server and relay all the same" test "$(seen)" = "$DEAD"
with_env -- test "$T/wt"
check "  without it nothing is said" bash -c '[ -n "$1" ] && ! grep -qF LW_LIVE_STATUS <<< "$0"' "$out" "$(seen)"
with_env LW_LIVE_STATUS=yes -- test "$T/wt"
check "  nor for another value (LiveStatusTests open for 1 alone)" bash -c '! grep -qF LW_LIVE_STATUS <<< "$0"' "$out"
with_env LW_LIVE_STATUS=1 -- compile "$T/wt"
check "  nor by a run that runs no test" bash -c '[ "$0" = 0 ] && ! grep -qF LW_LIVE_STATUS <<< "$1"' "$rc" "$out"
# THE SERVER'S CODE (sp-release): uwrun test gives its Editor LW_SERVER_CODE, the worktree's LoneWolfArena/server, when
# that holds the server's code (src/index.js), else none; a caller's own reaches it as it is; the other commands never
# pass one on (Tests/Server/ServerCode.cs: the node suites in a slot).
CODE_SEEN="$T/code.seen"
code_seen() { cat "$CODE_SEEN" 2> /dev/null; }
with_code() { rm -f "${CODE_SEEN:?}"; with_env FAKE_CODE_SEEN="$CODE_SEEN" "$@"; }
mkdir -p "$T/wt/LoneWolfArena/server/src" && : > "$T/wt/LoneWolfArena/server/src/index.js"
WT_CODE="$(cd "$T/wt/LoneWolfArena/server" && pwd -P)"
with_code -- test "$T/wt"
check "uwrun test gives its Editor the worktree's server code (LW_SERVER_CODE)" test "$(code_seen)" = "code=$WT_CODE"
with_code LW_SERVER_CODE=/elsewhere/LoneWolfArena/server -- test "$T/wt"
check "  a caller's own reaches it as it is" test "$(code_seen)" = "code=/elsewhere/LoneWolfArena/server"
for c in compile setup apk; do
  args=("$T/wt")
  [ "$c" = apk ] && args+=("$T/out/code.apk")
  with_code LW_SERVER_CODE=/elsewhere/LoneWolfArena/server -- "$c" "${args[@]}"
  check "  uwrun $c never passes one on" test "$(code_seen)" = "code=unset"
done
rm -f "$T/out/code.apk"
rm -rf "${T:?}/wt/LoneWolfArena/server"
with_code -- test "$T/wt"
check "  a worktree without the server's code: none" test "$(code_seen)" = "code=unset"
check "nothing of the dead servers' runs is left" none_left
check "the slot is free after them" lock_free

# 14. THE MACHINE'S MEMORY. A run starts its Editor only while the machine has UW_MIN_FREE_MB MB available
#     (default 5000; 0: no check), and UW_EDITOR_MB more (default 3000; 0: none) for each other run that took its slot
#     less than UW_EDITOR_START_S ago (its Editor still takes its memory, after the start lock is gone), else it waits
#     as for a slot (exit 5 when the memory never comes) and goes once it is back; the first Editor (no other run holds
#     a slot, and uwarm has none open) starts with what there is. The memory is the machine's or what is left of uwrun's
#     memory group, whichever is less. It prints the memory as it starts and ends and the least while it ran
#     (sampled every 2 s), and writes them to the run log (kept as .1 past 1 MB). At most UW_APK_MAX APK builds run at
#     once (default 1): one waits for its turn holding no slot (exit 5 after UW_WAIT_S), and its command keeps the turn
#     (after uwrun is killed too). Every Editor gets -job-worker-count UW_JOB_WORKERS (default 2; 0: none), an APK
#     build's Editor Gradle's heap (UW_GRADLE_HEAP_MB, default 2048; 4096 for 0; never a caller's WA_GRADLE_HEAP_MB); a
#     limit that is not a plain number is a setup problem (exit 3). These are env.sh's alone: a caller's are not taken.
#     (The stand-in machine's memory: mem_is. Slot 2 busy: busy_slot2, a run that took it long ago, its uwrun alive.)
package_is com.lonewolf.arena.unity
RUNLOG="$T/slots/uwrun-runs.log"
APKLOCK="$T/slots/apk.1.lock"
apk_free() { local i; for i in $(seq 1 12); do flock -n "$APKLOCK" true && return 0; sleep 0.25; done; return 1; }
E2="$(env_set UW_SLOTS 2)"   # (two slots: the memory is checked for a second Editor)
busy_slot2() {
  : > "$T/s2.hold"
  bash -c 'exec 8> "$0" && flock 8 && for i in $(seq 1 1500); do [ -e "$1" ] || exit 0; sleep 0.2; done' \
    "$T/slots/2.lock" "$T/s2.hold" < /dev/null > /dev/null 2>&1 &
  S2=$!
  for i in $(seq 1 40); do flock -n "$T/slots/2.lock" true || break; sleep 0.25; done
  printf '%s %s.%s 2026-01-01T00:00:00Z compile %s\n' "$S2" "$S2" "$(start_of "$S2")" "$P" > "$T/slots/2.owner"
}
free_slot2() {
  rm -f "$T/s2.hold" "$T/slots/2.owner"
  [ -z "${S2:-}" ] || wait "$S2" 2> /dev/null
  S2=""
}
both_none_left() { none_left 1 && none_left 2; }
rm -f "$RUNLOG" "$T/args.seen"
busy_slot2
mem_is 4000
start=$(date +%s)
out="$(FAKE_ARGS_SEEN="$T/args.seen" UW_ENV="$(env_set UW_SLOTS 2 UW_WAIT_S 6)" bash "$UWRUN" compile "$T/wt" 2>&1)"
rc=$?
check "with 4000 MB available (a run needs 5000 by default) a second Editor waits, then exits 5" test "$rc" = 5
check "  it says it waits for memory, and how much there is" \
  grep -qF "waiting for memory: 4000 MB available on the machine; a run starts its Editor with 5000 MB available (UW_MIN_FREE_MB) ..." <<< "$out"
check "  and why it gave up" grep -qF "no free slot within 6s (too little memory: 4000 MB available, UW_MIN_FREE_MB 5000)" <<< "$out"
check "  after UW_WAIT_S" bash -c '[ "$0" -ge 6 ] && [ "$0" -lt 30 ]' $(($(date +%s) - start))
check "  its Editor never started" gone "$T/args.seen"
check "  the slot is free, no owner left" bash -c 'flock -n "$0" true && [ ! -e "$1" ]' "$T/slots/1.lock" "$T/slots/1.owner"
check "  and nothing in the run log (it never started)" gone "$RUNLOG"
out="$(UW_MIN_FREE_MB=0 UW_EDITOR_MB=0 UW_ENV="$(env_set UW_SLOTS 2 UW_WAIT_S 3)" bash "$UWRUN" compile "$T/wt" 2>&1)"
rc=$?
check "a caller's UW_MIN_FREE_MB=0 opens no gate: env.sh's settings alone count" \
  bash -c '[ "$0" = 5 ] && grep -qF "waiting for memory: 4000 MB available" <<< "$1"' "$rc" "$out"
grep -v '^export UW_MEMINFO=' "$T/env.sh" > "$T/env.kernel.sh"
check "a caller's UW_MEMINFO is not taken either (env.sh without one: the kernel's)" \
  grep -qE "^uwrun: memory: [0-9]+ MB available on the machine \(" <<< "$(UW_MEMINFO=/dev/null UW_ENV="$T/env.kernel.sh" bash "$UWRUN" status 2>&1)"
FAKE_ARGS_SEEN="$T/args.seen" UW_ENV="$E2" bash "$UWRUN" compile "$T/wt" > "$T/memwait.out" 2>&1 &
U=$!
for i in $(seq 1 80); do grep -q "waiting for memory" "$T/memwait.out" && break; sleep 0.25; done
check "a run waits while the memory is short" grep -qF "waiting for memory: 4000 MB available" "$T/memwait.out"
check "  without starting its Editor" gone "$T/args.seen"
mem_is 5000
wait "$U"
rc=$?
check "  and runs once 5000 MB are available" test "$rc" = 0
check "  its Editor has 2 job worker threads (-job-worker-count, UW_JOB_WORKERS' default)" \
  grep -qF -- "-batchmode -nographics -silent-crashes -job-worker-count 2 -projectPath $SLOT " "$T/args.seen"
check "  and no Gradle heap (an APK build's Editor alone gets one)" grep -q " heap=none$" "$T/args.seen"
check "it printed the memory as the run started (the Editors running then)" \
  grep -qE "^uwrun: memory: 5000 MB available on the machine as the run starts, [0-9]+ Unity Editors running \(a run starts with 5000 MB: UW_MIN_FREE_MB\)$" "$T/memwait.out"
check "  and as it ended, with the least while it ran" \
  grep -qxF "uwrun: memory: 5000 MB available on the machine as the run ends, 5000 MB the least while it ran" "$T/memwait.out"
check "the run log has its start: the Editors and the other runs (none starting), the memory, the time it waited, the project" \
  grep -qE "^20[0-9-]+T[0-9:]+Z start pid=[0-9]+ cmd=compile slot=1 editors=[0-9]+ others=1 starting=0 mem_mb=5000 waited_s=[0-9]+ project=" "$RUNLOG"
check "  and its end: the exit code, the time it ran, the memory then and the least, the compiler servers stopped" \
  grep -qE "^20[0-9-]+T[0-9:]+Z end pid=[0-9]+ cmd=compile slot=1 exit=0 run_s=[0-9]+ mem_mb=5000 mem_least_mb=5000 compilers_stopped=0 compilers_mb=0 files=[0-9]+$" "$RUNLOG"
check "  (one line each)" test "$(grep -c . "$RUNLOG")" = 2
mem_is 9000
out="$(FAKE_MODE=dip bash "$UWRUN" compile "$T/wt" 2>&1)"
check "the least memory while a run ran is measured (the stand-in's dip to 2929 MB)" \
  grep -qF "as the run ends, 2929 MB the least while it ran" <<< "$out"
check "  and logged" grep -qE " end pid=[0-9]+ cmd=compile slot=1 exit=0 run_s=[0-9]+ mem_mb=16000 mem_least_mb=2929 " "$RUNLOG"
mem_is 4000
out="$(UW_ENV="$(env_set UW_SLOTS 2 UW_MIN_FREE_MB 3000)" bash "$UWRUN" compile "$T/wt" 2>&1)"
check "UW_MIN_FREE_MB=3000 (env.sh): a run goes with 4000 MB" grep -q "compile OK" <<< "$out"
# (uwarm's open Editor, unused for 5 minutes, ends when a run waits for memory: this stand-in gives its 2000 MB back)
mkdir -p "$T/bin"
cat > "$T/bin/uwarm" << EOF
#!/bin/bash
echo "\$*" >> "$T/warm.asked"
printf 'MemAvailable: 6144000 kB\n' > "$T/meminfo"
echo "uwarm: stopping the Editor"
EOF
chmod 755 "$T/bin/uwarm"
out="$(UW_ENV="$(env_set UW_SLOTS 2 UW_BIN "$T/bin")" bash "$UWRUN" compile "$T/wt" 2>&1)"
check "a run that waits for memory ends uwarm's open Editor when nobody used it for 5 minutes, and goes" \
  bash -c 'grep -q "compile OK" <<< "$0" && grep -qF "stopped uwarm" <<< "$0" && [ "$(cat "$1")" = "stop idle 300" ]' "$out" "$T/warm.asked"
rm -f "$T/warm.asked"
mem_is 100
out="$(UW_ENV="$(env_set UW_SLOTS 2 UW_MIN_FREE_MB 0)" bash "$UWRUN" compile "$T/wt" 2>&1)"
check "UW_MIN_FREE_MB=0 (env.sh) turns the check off" grep -q "compile OK" <<< "$out"
printf 'MemTotal:       16000000 kB\n' > "$T/meminfo"
out="$(UW_ENV="$E2" bash "$UWRUN" compile "$T/wt" 2>&1)"
check "a kernel that does not say how much memory is available holds no run back" grep -q "compile OK" <<< "$out"
check "  (its memory shows as ?)" grep -qF "memory: ? MB available on the machine as the run starts" <<< "$out"
free_slot2
mem_is 100
out="$(UW_ENV="$E2" bash "$UWRUN" compile "$T/wt" 2>&1)"
check "the first Editor (no other run holds a slot) starts with what memory there is" \
  bash -c 'grep -q "compile OK" <<< "$0" && grep -qF "no other run holds a slot: the first Editor starts with what there is" <<< "$0"' "$out"
out="$(UW_ENV="$(env_set UW_SLOTS 2 UW_BIN "$T/bin")" bash "$UWRUN" compile "$T/wt" 2>&1)"
check "  but asks for the memory of uwarm's unused Editor first" \
  bash -c 'grep -q "compile OK" <<< "$0" && grep -qF "stopped uwarm" <<< "$0" && [ "$(cat "$1")" = "stop idle 300" ] && grep -q "memory: 6000 MB available on the machine as the run starts" <<< "$0"' "$out" "$T/warm.asked"
# (uwarm's open Editor is another Editor: here this test's own process plays it)
warm_is() { mkdir -p "$T/warm" && printf '{"pid": %s, "start": "%s", "token": "t", "settings": "s", "since": "%s"}' "$1" "$2" "$3" > "$T/warm/1.json"; }
warm_is $$ "$(start_of $$)" 2026-01-01T00:00:00Z
mem_is 4000
out="$(UW_ENV="$(env_set UW_SLOTS 2 UW_WARM_DIR "$T/warm" UW_WAIT_S 3)" bash "$UWRUN" compile "$T/wt" 2>&1)"
rc=$?
check "beside uwarm's open Editor a run is no first Editor: it waits for memory" \
  bash -c '[ "$0" = 5 ] && grep -qF "waiting for memory: 4000 MB available on the machine; a run starts its Editor with 5000 MB available (UW_MIN_FREE_MB) ..." <<< "$1"' "$rc" "$out"
warm_is $$ "$(start_of $$)" "$(date -u +%Y-%m-%dT%H:%M:%SZ)"
mem_is 7000
out="$(UW_ENV="$(env_set UW_SLOTS 2 UW_WARM_DIR "$T/warm" UW_WAIT_S 3)" bash "$UWRUN" compile "$T/wt" 2>&1)"
check "  and leaves it the memory it still takes when it has just started" grep -qF "less than 120s ago): 1, so 8000 MB" <<< "$out"
warm_is $$ 12345 "$(date -u +%Y-%m-%dT%H:%M:%SZ)"
mem_is 100
out="$(UW_ENV="$(env_set UW_SLOTS 2 UW_WARM_DIR "$T/warm" UW_WAIT_S 3)" bash "$UWRUN" compile "$T/wt" 2>&1)"
check "  one that is gone (its number another process's) does not count" grep -q "compile OK" <<< "$out"
mem_is 16000
# (uwrun's memory group, version 1's files and version 2's: 10000 MB allowed, 8000 used, 1500 of them file caches)
group_is() {  # <limit's file> <its text> <use's file> <memory.stat's lines, MB>
  rm -rf "${T:?}/memgroup"
  mkdir -p "$T/memgroup"
  echo "$2" > "$T/memgroup/$1"
  echo $((8000 * 1048576)) > "$T/memgroup/$3"
  local line
  for line in $4; do printf '%s %s\n' "${line%=*}" "$((${line#*=} * 1048576))"; done > "$T/memgroup/memory.stat"
}
says_memory() { grep -qF "memory: $1 MB available on the machine (a run" <<< "$(bash "$UWRUN" status 2>&1)"; }
group_is memory.limit_in_bytes $((10000 * 1048576)) memory.usage_in_bytes "cache=9 inactive_file=1 total_inactive_file=1000 total_active_file=500"
check "what is left of uwrun's memory group counts when it is less than the machine's" says_memory 3500
mem_is 2000
check "  and the machine's when that is less" says_memory 2000
mem_is 16000
group_is memory.max $((10000 * 1048576)) memory.current "anon=5 inactive_file=1000 active_file=500"
check "  (version 2's files)" says_memory 3500
group_is memory.max max memory.current "inactive_file=1000"
check "  no limit: the machine's" says_memory 16000
group_is memory.limit_in_bytes 9223372036854771712 memory.usage_in_bytes "total_inactive_file=1000"
check "  (version 1's number for none)" says_memory 16000
rm -rf "${T:?}/memgroup"
check "status shows the memory available and what a run needs" \
  grep -qF "memory: 16000 MB available on the machine (a run starts its Editor with 5000 MB: UW_MIN_FREE_MB, and 3000 MB more for each other run that took its slot less than 120s ago: UW_EDITOR_MB; the first Editor with what there is)" <<< "$(bash "$UWRUN" status 2>&1)"
# (two runs, two free slots and 7000 MB: the first run's Editor takes its 3000 MB only seconds after the start lock is
# gone; the second must not count the same free memory: it waits until the first has ended)
race() {  # <env.sh>: the first run (take) in the background, the second once the first's Editor runs
  rm -f "$RUNLOG" "$T/take.mark"
  : > "$T/take.hold"
  mem_is 7000
  FAKE_MODE=take FAKE_MARK="$T/take.mark" FAKE_HOLD="$T/take.hold" UW_ENV="$1" bash "$UWRUN" compile "$T/wt" \
    > "$T/race1.out" 2>&1 &
  R1=$!
  for i in $(seq 1 80); do [ -e "$T/take.mark" ] && break; sleep 0.25; done
  UW_ENV="$1" bash "$UWRUN" compile "$T/wt" > "$T/race2.out" 2>&1 &
  R2=$!
}
race_end() { rm -f "$T/take.hold"; wait "$R1"; RC1=$?; wait "$R2"; RC2=$?; }
logged() { grep -nE " $1 pid=$2 " "$RUNLOG" | cut -d: -f1; }   # (the line of a run's start or end in the run log)
race "$E2"
said_in "$T/race2.out" "waiting for memory" 40
check "the second of two runs does not count the memory the first one's Editor is still taking: it waits" \
  grep -qE "^uwrun: waiting for memory: (7000|4000) MB available on the machine; a run starts its Editor with 5000 MB available \(UW_MIN_FREE_MB\), and 3000 MB more for each other run whose Editor is still starting \(UW_EDITOR_MB; it took its slot less than 120s ago\): 1, so 8000 MB \.\.\.$" "$T/race2.out"
for i in $(seq 1 40); do grep -q "^MemAvailable: *4096000 kB" "$T/meminfo" && break; sleep 0.25; done
sleep 6   # (the second run looked at the memory again meanwhile: every 5 s)
check "  the first one's Editor took its memory (4000 MB left), and the second has not started" \
  bash -c 'grep -q "^MemAvailable: *4096000 kB" "$0" && [ -z "$1" ]' "$T/meminfo" "$(logged start "$R2")"
race_end
check "  once the first one has ended, the second runs" bash -c '[ "$0" = 0 ] && [ "$1" = 0 ]' "$RC1" "$RC2"
check "  (the run log: the first one's end before the second one's start)" \
  bash -c '[ -n "$0" ] && [ -n "$1" ] && [ "$0" -lt "$1" ]' "$(logged end "$R1")" "$(logged start "$R2")"
race "$(env_set UW_SLOTS 2 UW_EDITOR_MB 0)"
for i in $(seq 1 40); do [ -n "$(logged start "$R2")" ] && break; sleep 0.25; done
check "UW_EDITOR_MB=0 (env.sh): no memory is set aside for an Editor that starts (the second runs beside the first)" \
  bash -c '[ -n "$0" ] && ! grep -q "waiting for memory" "$1"' "$(logged start "$R2")" "$T/race2.out"
race_end
check "  both ran" bash -c '[ "$0" = 0 ] && [ "$1" = 0 ]' "$RC1" "$RC2"
check "nothing of the two runs is left, in either slot" both_none_left
mem_is 16000
for bad in UW_MIN_FREE_MB=5e3 UW_MIN_FREE_MB=-1 UW_MIN_FREE_MB=05000 UW_EDITOR_MB=3e3 UW_EDITOR_MB=-1 UW_EDITOR_MB=100000 \
  UW_EDITOR_START_S=two UW_EDITOR_START_S=10000 UW_APK_MAX=0 UW_APK_MAX=10 UW_JOB_WORKERS=65 UW_JOB_WORKERS=two \
  UW_GRADLE_HEAP_MB=100 UW_GRADLE_HEAP_MB=02048 UW_GRADLE_HEAP_MB=20000; do
  rm -f "$T/args.seen"
  out="$(FAKE_ARGS_SEEN="$T/args.seen" UW_ENV="$(env_set "${bad%%=*}" "${bad#*=}")" bash "$UWRUN" compile "$T/wt" 2>&1)"
  rc=$?
  check "$bad (env.sh) is a setup problem (exit 3) that says what it must be, before any Editor" \
    bash -c '[ "$0" = 3 ] && grep -qF "${1%%=*} must be" <<< "$2" && [ ! -e "$3" ]' "$rc" "$bad" "$out" "$T/args.seen"
done
rm -f "$T/args.seen"
out="$(FAKE_ARGS_SEEN="$T/args.seen" UW_ENV="$(env_set UW_JOB_WORKERS 0)" bash "$UWRUN" compile "$T/wt" 2>&1)"
check "UW_JOB_WORKERS=0: no -job-worker-count (Unity's own count)" \
  bash -c 'grep -q "args: " "$0" && ! grep -q -- "-job-worker-count" "$0"' "$T/args.seen"
rm -f "$T/args.seen"
out="$(WA_GRADLE_HEAP_MB=999 FAKE_ARGS_SEEN="$T/args.seen" UW_ENV="$(env_set UW_JOB_WORKERS 3)" bash "$UWRUN" test "$T/wt" 2>&1)"
check "UW_JOB_WORKERS=3: uwrun test's Editor has 3" grep -qF -- " -silent-crashes -job-worker-count 3 -projectPath " "$T/args.seen"
check "a caller's WA_GRADLE_HEAP_MB reaches no Editor" grep -q " heap=none$" "$T/args.seen"
rm -f "$T/args.seen"
out="$(FAKE_ARGS_SEEN="$T/args.seen" UW_ENV="$(env_set UW_JOB_WORKERS 1)" bash "$UWRUN" setup "$T/wt" 2>&1)"
check "uwrun setup's Editor has them too" grep -qF -- " -silent-crashes -job-worker-count 1 -projectPath " "$T/args.seen"
out="$(shot "$T/wt" Lobby "$T/shots/jobs.png" 2>&1)"
check "a shot's Editor too (with graphics)" grep -qF -- "-batchmode -force-glcore -silent-crashes -job-worker-count 2 -projectPath " "$T/shot.seen"
rm -f "$T/cli.args"
out="$(WA_GRADLE_HEAP_MB=999 UW_JOB_WORKERS=7 UW_GRADLE_HEAP_MB=999 FAKE_CLI_ARGS_SEEN="$T/cli.args" bash "$UWRUN" apk "$T/wt" "$T/out/jobs.apk" 2>&1)"
check "an APK build's Editor gets -job-worker-count 2 (the Unity CLI's --args) and Gradle's heap, 2048 MB (env.sh's: not the caller's)" \
  grep -qxF "args=-silent-crashes -job-worker-count 2 heap=2048" "$T/cli.args"
check "  its start and end are in the run log, its kind with them" \
  bash -c 'grep -qE " start pid=[0-9]+ cmd=apk kind=game slot=1 " "$0" && grep -qE " end pid=[0-9]+ cmd=apk kind=game slot=1 exit=0 " "$0"' "$RUNLOG"
out="$(FAKE_CLI_ARGS_SEEN="$T/cli.args" UW_ENV="$(env_set UW_GRADLE_HEAP_MB 3072 UW_JOB_WORKERS 0)" bash "$UWRUN" apk "$T/wt" "$T/out/jobs.apk" 2>&1)"
check "UW_GRADLE_HEAP_MB=3072, UW_JOB_WORKERS=0: Gradle's heap 3072 MB, no -job-worker-count" \
  grep -qxF "args=-silent-crashes heap=3072" "$T/cli.args"
out="$(FAKE_CLI_ARGS_SEEN="$T/cli.args" UW_ENV="$(env_set UW_GRADLE_HEAP_MB 0)" bash "$UWRUN" apk "$T/wt" "$T/out/jobs.apk" 2>&1)"
check "UW_GRADLE_HEAP_MB=0: Unity's default, 4096 MB, given (never what an earlier build left in the shared setting)" \
  grep -qxF "args=-silent-crashes -job-worker-count 2 heap=4096" "$T/cli.args"
# (the run log is kept as .1 once it passes 1 MB, and a new one begun)
head -c 1100000 /dev/zero | tr '\0' '#' > "$RUNLOG"
out="$(bash "$UWRUN" compile "$T/wt" 2>&1)"
check "a run log over 1 MB is kept as .1, a new one begun" \
  bash -c '[ "$(stat -c %s "$0.1")" = 1100000 ] && [ "$(grep -c . "$0")" = 2 ] && grep -q " start pid=" "$0"' "$RUNLOG"
rm -f "$RUNLOG.1"
# (the APK turn: another APK build holds apk.1.lock)
: > "$T/apk.hold"
bash -c 'exec 6> "$0" && flock 6 && for i in $(seq 1 600); do [ -e "$1" ] || exit 0; sleep 0.2; done' "$APKLOCK" "$T/apk.hold" \
  < /dev/null > /dev/null 2>&1 &
HOLDER=$!
for i in $(seq 1 40); do flock -n "$APKLOCK" true || break; sleep 0.25; done
check "status counts the APK build that holds its turn" \
  grep -qF "APK builds: 1 running or waiting for a slot (at most 1 at once: UW_APK_MAX)" <<< "$(bash "$UWRUN" status 2>&1)"
out="$(UW_ENV="$(env_set UW_APK_MAX 2)" bash "$UWRUN" apk "$T/wt" "$T/out/two.apk" 2>&1)"
check "UW_APK_MAX=2 (env.sh): another APK build runs beside it, at once" \
  bash -c 'test -s "$0" && ! grep -q "waiting for an APK build" <<< "$1"' "$T/out/two.apk" "$out"
rm -f "$T/out/late.apk"
out="$(UW_APK_MAX=2 UW_ENV="$(env_set UW_WAIT_S 2)" bash "$UWRUN" apk "$T/wt" "$T/out/late.apk" 2>&1)"
rc=$?
check "a caller's UW_APK_MAX=2 takes no turn past env.sh's limit (it waits, exit 5)" \
  bash -c '[ "$0" = 5 ] && grep -qF "waiting for an APK build to end (at most 1 at once" <<< "$1" && test ! -e "$2"' "$rc" "$out" "$T/out/late.apk"
rm -f "$T/out/turn.apk"
bash "$UWRUN" apk "$T/wt" "$T/out/turn.apk" > "$T/turn.out" 2>&1 &
U=$!
for i in $(seq 1 80); do grep -q "waiting for an APK build" "$T/turn.out" && break; sleep 0.25; done
check "an APK build waits while another runs (UW_APK_MAX 1)" \
  grep -qF "waiting for an APK build to end (at most 1 at once on the machine: UW_APK_MAX)" "$T/turn.out"
check "  holding no slot meanwhile" lock_free
out="$(bash "$UWRUN" compile "$T/wt" 2>&1)"
check "  so a compile runs meanwhile" grep -q "compile OK" <<< "$out"
check "  (it has not built yet)" gone "$T/out/turn.apk"
check "  status shows it waiting for its turn" \
  grep -qE "^uwrun:   1\. uwrun $U: apk $P, lane -, waiting [0-9]+s$" <<< "$(bash "$UWRUN" status 2>&1)"
rm -f "$T/cli.args"
out="$(UW_ENV="$(env_set UW_WAIT_S 2)" FAKE_CLI_ARGS_SEEN="$T/cli.args" bash "$UWRUN" apk "$T/wt" "$T/out/late.apk" 2>&1)"
rc=$?
check "an APK build that gets no turn within UW_WAIT_S exits 5" test "$rc" = 5
check "  saying so" grep -qF "no turn for the APK build within 2s" <<< "$out"
check "  (it waited behind the one that came first)" grep -qF "waiting for an APK build's turn: 1 waiting APK build(s) go first" <<< "$out"
check "  having built nothing" gone "$T/cli.args" "$T/out/late.apk"
rm -f "$T/apk.hold"   # (the other build ends)
wait "$U"
rc=$?
check "the waiting APK build builds once the other ends" bash -c '[ "$0" = 0 ] && test -s "$1"' "$rc" "$T/out/turn.apk"
check "  the time it waited for its turn counts as waiting (the run log)" \
  bash -c 'w="$(grep -E " start pid=$0 " "$1" | sed -n "s/.* waited_s=\([0-9]*\) .*/\1/p")"; [ -n "$w" ] && [ "$w" -ge 3 ]' "$U" "$RUNLOG"
check "  no place is left in the APK builds' line" bash -c '[ -z "$(ls -A "$0" 2> /dev/null)" ]' "$T/slots/queue.apk"
wait "$HOLDER" 2> /dev/null
HOLDER=""
FAKE_MODE=hang UW_TIMEOUT=600 bash "$UWRUN" apk "$T/wt" "$T/out/hang.apk" > "$T/hang.out" 2>&1 &
U=$!
for i in $(seq 1 80); do pgrep -f "$T/fake/unity-cli" > /dev/null && break; sleep 0.25; done
check "a running APK build holds its turn" bash -c '! flock -n "$0" true' "$APKLOCK"
{ kill -KILL "$U"; wait "$U"; } 2> /dev/null
check "after SIGKILL of its uwrun nothing of the APK build is left" none_left
check "  and its turn is free" apk_free
# (an APK build that a dead uwrun left running, as in 7: it holds the turn and the slot; the next build stops it)
sleep 300 &
DEAD=$!
kill -KILL "$DEAD"
wait "$DEAD" 2> /dev/null
UW_RUN_TOKEN="$DEAD.1" UW_RUN_SLOT_DIR="$SLOT" setsid bash -c 'exec 6> "$0" && flock 6 && exec flock "$1" sleep 300' \
  "$APKLOCK" "$T/slots/1.lock" < /dev/null > /dev/null 2>&1 &
for i in $(seq 1 40); do lock_free || break; sleep 0.25; done
printf '%s %s 2026-01-01T00:00:00Z apk %s\n' "$DEAD" "$DEAD.1" "$P" > "$T/slots/1.owner"
rm -f "$T/out/orphan.apk"
out="$(bash "$UWRUN" apk "$T/wt" "$T/out/orphan.apk" 2>&1)"
check "an APK build that a dead uwrun left running (holding the turn) is stopped by the next, which builds" \
  bash -c 'grep -q "slot 1: uwrun $1 is gone" <<< "$0" && grep -q "apk OK" <<< "$0" && test -s "$2"' "$out" "$DEAD" "$T/out/orphan.apk"
check "nothing of the memory and APK runs is left" none_left
check "the slot is free after them" lock_free

# 15. A FAST TEST APK (uwrun apk <worktree> <out.apk> fast, or WA_FAST=1). BuildTools gets WA_FAST=1 for that
#     build only (it sets the fast settings in the slot); uwrun delivers it as a fast test APK only when it holds
#     ARM64 code alone (an older BuildTools builds both ABIs: delivered with a note). Never a release build (the
#     keys' pipe, a project that builds the release package), never the goldens APK; another WA_FAST than 1 or 0
#     is a usage error, and every refusal comes before any build.
package_is com.lonewolf.arena.unity
rm -f "$T/cli.args" "$T/out/fast.apk" "$RUNLOG"
out="$(FAKE_CLI_ARGS_SEEN="$T/cli.args" bash "$UWRUN" apk "$T/wt" "$T/out/fast.apk" fast 2>&1)"
rc=$?
check "uwrun apk ... fast builds a fast test APK" bash -c '[ "$0" = 0 ] && test -s "$1"' "$rc" "$T/out/fast.apk"
check "  BuildTools got WA_FAST=1 for it" grep -qxF "fast=1" "$T/cli.args"
check "  and says it is one (ARM64 code alone)" grep -qF ", fast test APK: ARM64 only, IL2CPP C++ Debug); log: " <<< "$out"
check "  its kind in the run log" grep -qE " start pid=[0-9]+ cmd=apk kind=fast slot=1 " "$RUNLOG"
rm -f "$T/cli.args" "$T/out/fast.apk"
out="$(WA_FAST=1 FAKE_CLI_ARGS_SEEN="$T/cli.args" bash "$UWRUN" apk "$T/wt" "$T/out/fast.apk" 2>&1)"
check "WA_FAST=1 asks for one too" \
  bash -c 'grep -qxF "fast=1" "$0" && grep -qF ", fast test APK: ARM64 only, IL2CPP C++ Debug); log: " <<< "$1"' "$T/cli.args" "$out"
out="$(FAKE_CLI_ARGS_SEEN="$T/cli.args" bash "$UWRUN" apk "$T/wt" "$T/out/game.apk" 2>&1)"
check "the next build without it is no fast build (no WA_FAST)" \
  bash -c 'grep -qxF "fast=none" "$0" && grep -q "apk OK" <<< "$1" && ! grep -q "fast test APK" <<< "$1"' "$T/cli.args" "$out"
out="$(WA_FAST=0 FAKE_CLI_ARGS_SEEN="$T/cli.args" bash "$UWRUN" apk "$T/wt" "$T/out/game.apk" 2>&1)"
check "WA_FAST=0: no fast build" bash -c 'grep -qxF "fast=none" "$0" && grep -q "apk OK" <<< "$1"' "$T/cli.args" "$out"
rm -f "$T/args.seen"
out="$(WA_FAST=1 FAKE_ARGS_SEEN="$T/args.seen" bash "$UWRUN" compile "$T/wt" 2>&1)"
check "a caller's WA_FAST reaches no Editor of another command" bash -c 'grep -q "compile OK" <<< "$0" && grep -qxF "fast=none" "$1"' "$out" "$T/args.seen"
rm -f "$T/out/old.apk"
out="$(FAKE_MODE=oldfast bash "$UWRUN" apk "$T/wt" "$T/out/old.apk" fast 2>&1)"
rc=$?
check "an APK with more than ARM64 code (an older BuildTools) is delivered" bash -c '[ "$0" = 0 ] && test -s "$1"' "$rc" "$T/out/old.apk"
check "  with a note that it is no fast test APK" \
  bash -c 'grep -qF "note: no fast test APK: it holds native code for arm64-v8a, armeabi-v7a, not ARM64 alone" <<< "$0" && ! grep -q ", fast test APK" <<< "$0"' "$out"
refused_fast() {  # <message> <env...> -- <uwrun arguments...>: exit 2 with the message, no build, nothing left
  local msg="$1" rc
  shift
  local -a envs=()
  while [ "$1" != -- ]; do envs+=("$1"); shift; done
  shift
  rm -f "$T/cli.args"
  out="$(env "${envs[@]}" FAKE_CLI_ARGS_SEEN="$T/cli.args" bash "$UWRUN" "$@" 2>&1)"
  rc=$?
  [ "$rc" = 2 ] && grep -qF -- "$msg" <<< "$out" && [ ! -e "$T/cli.args" ] && lock_free
}
for v in yes 2 true " 1"; do
  check "WA_FAST='$v' is a usage error, before any build" refused_fast "WA_FAST must be 1 (a fast test APK" "WA_FAST=$v" -- apk "$T/wt" "$T/out/x.apk"
done
check "WA_FAST=1 never makes the goldens APK" refused_fast "never the goldens APK" WA_FAST=1 -- apk "$T/wt" "$T/out/x.apk" goldens
check "nor does 'goldens fast'" refused_fast "uwrun apk <worktree> <out.apk> [goldens|fast|nopacing]" -- apk "$T/wt" "$T/out/x.apk" goldens fast
for how in "fast" "WA_FAST=1"; do
  rm -f "$T/cli.args"
  if [ "$how" = fast ]; then
    out="$(FAKE_CLI_ARGS_SEEN="$T/cli.args" release apk "$T/wt" "$T/out/x.apk" fast 2>&1)"
  else
    out="$(WA_FAST=1 FAKE_CLI_ARGS_SEEN="$T/cli.args" release apk "$T/wt" "$T/out/x.apk" 2>&1)"
  fi
  rc=$?
  check "the release keys never go into a fast test APK ($how): refused before any build" \
    bash -c '[ "$0" = 2 ] && grep -qF "never a fast test APK (a release build is never a fast build)" <<< "$1" && [ ! -e "$2" ]' \
    "$rc" "$out" "$T/cli.args"
done
package_is com.lonewolf.arena
check "a project that builds the release package makes no fast test APK" \
  refused_fast "a fast test APK is never a release build, and $P builds com.lonewolf.arena" -- apk "$T/wt" "$T/out/x.apk" fast
check "  WA_FAST=1 alike" refused_fast "a fast test APK is never a release build" WA_FAST=1 -- apk "$T/wt" "$T/out/x.apk"
package_is com.lonewolf.arena.unity
check "nothing of the fast builds is left" none_left
check "the slot is free after them" lock_free

# 15b. A TEST APK WITHOUT FRAME PACING (uwrun apk <worktree> <out.apk> nopacing, or WA_NO_PACING=1). BuildTools gets
#      WA_NO_PACING=1 for that build only (FramePacingOff turns the one setting off in the slot); uwrun delivers the APK
#      only when it holds no frame pacing library. Refused as a fast test APK is, and never both; every refusal comes
#      before any build.
rm -f "$T/cli.args" "$T/out/nopacing.apk" "$RUNLOG"
out="$(FAKE_CLI_ARGS_SEEN="$T/cli.args" bash "$UWRUN" apk "$T/wt" "$T/out/nopacing.apk" nopacing 2>&1)"
rc=$?
check "uwrun apk ... nopacing builds a test APK without frame pacing" bash -c '[ "$0" = 0 ] && test -s "$1"' "$rc" "$T/out/nopacing.apk"
check "  BuildTools got WA_NO_PACING=1 for it, and no WA_FAST" \
  bash -c 'grep -qxF "nopacing=1" "$0" && grep -qxF "fast=none" "$0"' "$T/cli.args"
check "  and says it is one" grep -qF ", test APK without frame pacing (no libswappywrapper.so in it)); log: " <<< "$out"
check "  its kind in the run log" grep -qE " start pid=[0-9]+ cmd=apk kind=nopacing slot=1 " "$RUNLOG"
rm -f "$T/cli.args" "$T/out/nopacing.apk"
out="$(WA_NO_PACING=1 FAKE_CLI_ARGS_SEEN="$T/cli.args" bash "$UWRUN" apk "$T/wt" "$T/out/nopacing.apk" 2>&1)"
check "WA_NO_PACING=1 asks for one too" \
  bash -c 'grep -qxF "nopacing=1" "$0" && grep -qF ", test APK without frame pacing (" <<< "$1"' "$T/cli.args" "$out"
for v in "" 0; do
  out="$(WA_NO_PACING="$v" FAKE_CLI_ARGS_SEEN="$T/cli.args" bash "$UWRUN" apk "$T/wt" "$T/out/game.apk" 2>&1)"
  check "WA_NO_PACING='$v': the usual build (no WA_NO_PACING)" \
    bash -c 'grep -qxF "nopacing=none" "$0" && grep -q "apk OK" <<< "$1" && ! grep -q "without frame pacing" <<< "$1"' "$T/cli.args" "$out"
done
rm -f "$T/args.seen"
out="$(WA_NO_PACING=1 FAKE_ARGS_SEEN="$T/args.seen" bash "$UWRUN" compile "$T/wt" 2>&1)"
check "a caller's WA_NO_PACING reaches no Editor of another command" \
  bash -c 'grep -q "compile OK" <<< "$0" && grep -qxF "nopacing=none" "$1"' "$out" "$T/args.seen"
for mode in oldpacing nozip; do
  rm -f "$T/out/old.apk"
  out="$(FAKE_MODE=$mode bash "$UWRUN" apk "$T/wt" "$T/out/old.apk" nopacing 2>&1)"
  rc=$?
  check "an APK that still paces its frames, or cannot be read, is not delivered ($mode)" \
    bash -c '[ "$0" = 1 ] && grep -qF "apk FAILED: this APK is not one without frame pacing" <<< "$1" && [ ! -e "$2" ] && [ ! -e "$3/Builds/WolfArena.apk" ]' \
    "$rc" "$out" "$T/out/old.apk" "$SLOT"
done
for v in yes 2 true " 1"; do
  check "WA_NO_PACING='$v' is a usage error, before any build" \
    refused_fast "WA_NO_PACING must be 1 (a test APK without" "WA_NO_PACING=$v" -- apk "$T/wt" "$T/out/x.apk"
done
check "WA_NO_PACING=1 never makes the goldens APK" refused_fast "never the goldens APK" WA_NO_PACING=1 -- apk "$T/wt" "$T/out/x.apk" goldens
check "nor a fast test APK" refused_fast "is never a fast one" WA_NO_PACING=1 -- apk "$T/wt" "$T/out/x.apk" fast
check "  WA_FAST=1 with nopacing alike" refused_fast "is never a fast one" WA_FAST=1 -- apk "$T/wt" "$T/out/x.apk" nopacing
check "  and the two variables" refused_fast "is never a fast one" WA_FAST=1 WA_NO_PACING=1 -- apk "$T/wt" "$T/out/x.apk"
check "nor the live-test build" refused_fast "never a test APK without frame pacing" \
  UW_LIVE_TEST_ACCOUNTS=0123456789abcdef0123456789abcdef -- apk "$T/wt" "$T/out/x.apk" nopacing
check "nor the test-world build" refused_fast "never a test APK without frame pacing" \
  UW_TEST_WORLD_FILE="$T/world.txt" -- apk "$T/wt" "$T/out/x.apk" nopacing
rm -f "$T/cli.args"
out="$(FAKE_CLI_ARGS_SEEN="$T/cli.args" release apk "$T/wt" "$T/out/x.apk" nopacing 2>&1)"
rc=$?
check "the release keys never go into one: refused before any build" \
  bash -c '[ "$0" = 2 ] && grep -qF "never a test APK without frame pacing" <<< "$1" && [ ! -e "$2" ]' "$rc" "$out" "$T/cli.args"
package_is com.lonewolf.arena
check "a project that builds the release package makes none" \
  refused_fast "a test APK without frame pacing is never a release build, and $P builds com.lonewolf.arena" -- apk "$T/wt" "$T/out/x.apk" nopacing
check "  WA_NO_PACING=1 alike" refused_fast "is never a release build" WA_NO_PACING=1 -- apk "$T/wt" "$T/out/x.apk"
package_is com.lonewolf.arena.unity
check "nothing of the builds without frame pacing is left" none_left
check "the slot is free after them" lock_free

# 16. THE QUEUE. The runs waiting for a slot take it in turn: a priority lane's (UW_PRIORITY_LANES; a run's lane
#     is its worktree's branch, ulane/<lane>) before the others, and a run that has waited UW_PRIORITY_AGE_S
#     before both; only the run first in line takes a slot. The APK builds waiting for their turn take it by the same
#     rules, and a run that holds its turn goes first for a slot. A dead uwrun's place (and a half-written one) is
#     deleted, one not renewed for a minute is passed over; status shows the lines; the settings are env.sh's alone
#     (a caller's are not taken); no place is left once the runs are done.
QUEUE="$T/slots/queue"
# (worktrees on lane branches: a git repository each, with the test's project; the branch needs no commit)
for w in combat other; do
  git init -q -b "ulane/$w" "$T/q$w" && cp -a "$T/wt/LoneWolfArena" "$T/q$w/"
done
QC_P="$T/qcombat/LoneWolfArena/Unity"
QO_P="$T/qother/LoneWolfArena/Unity"
# (the slot busy: another run holds it until q.hold is gone)
hold_slot() {
  : > "$T/q.hold"
  bash -c 'exec 8> "$0" && flock 8 && for i in $(seq 1 900); do [ -e "$1" ] || exit 0; sleep 0.2; done' \
    "$T/slots/1.lock" "$T/q.hold" < /dev/null > /dev/null 2>&1 &
  HOLDER=$!
  for i in $(seq 1 40); do flock -n "$T/slots/1.lock" true || break; sleep 0.25; done
}
started_order() { sed -n 's/.* start pid=.* project=//p' "$RUNLOG" | tr '\n' ' '; }
EQ="$(env_set UW_PRIORITY_LANES "chars, ulane/combat")"
rm -f "$T/slots/1.owner" "$RUNLOG"
hold_slot
# (the other lane's run with a caller's queue settings that would put it first: not taken)
UW_PRIORITY_LANES=other UW_PRIORITY_AGE_S=0 UW_ENV="$EQ" bash "$UWRUN" compile "$T/qother" > "$T/q.other" 2>&1 &
QO=$!
said_in "$T/q.other" "waiting for a Unity slot" 80
UW_ENV="$EQ" bash "$UWRUN" compile "$T/qcombat" > "$T/q.combat" 2>&1 &
QC=$!
said_in "$T/q.combat" "waiting for a Unity slot" 80
check "a priority lane's run goes before one that came first (whose caller's UW_PRIORITY_LANES, UW_PRIORITY_AGE_S=0 count for nothing)" \
  said_in "$T/q.other" \
  "waiting for a Unity slot: 1 waiting run(s) go first (the queue: first the lanes chars combat, UW_PRIORITY_LANES; before them a run that has waited 600s; this run's lane: other) ..." 60
check "  (it waits for the slot itself)" grep -qF "waiting for a Unity slot (all 1 busy" "$T/q.combat"
check "  each has its place in the queue" bash -c 'ls "$0" | grep -qx "$1\.[0-9]*" && ls "$0" | grep -qx "$2\.[0-9]*"' "$QUEUE" "$QO" "$QC"
st="$(UW_ENV="$EQ" bash "$UWRUN" status 2>&1)"
check "status shows the line, the priority lane's run first" bash -c '
  grep -qF "$5" <<< "$0" \
    && grep -qE "^uwrun:   1\. uwrun $1: compile $3, lane combat, waiting [0-9]+s, a priority lane$" <<< "$0" \
    && grep -qE "^uwrun:   2\. uwrun $2: compile $4, lane other, waiting [0-9]+s$" <<< "$0"' "$st" "$QC" "$QO" "$QC_P" "$QO_P" \
  "uwrun: queue: 2 run(s) waiting for a slot (first the lanes chars, ulane/combat: UW_PRIORITY_LANES; before them a run that has waited 600s: UW_PRIORITY_AGE_S, or holds an APK build's or a shot's turn)"
rm -f "$T/q.hold"
wait "$QC"
rc_c=$?
wait "$QO"
rc_o=$?
wait "$HOLDER" 2> /dev/null
HOLDER=""
check "  both run once the slot is free" bash -c '[ "$0" = 0 ] && [ "$1" = 0 ]' "$rc_c" "$rc_o"
check "  the priority lane's first" test "$(started_order)" = "$QC_P $QO_P "
check "  and their places are gone" bash -c '[ -z "$(ls -A "$0")" ]' "$QUEUE"
# (no run waits for ever: one that has waited UW_PRIORITY_AGE_S goes before a priority lane's)
EA="$(env_set UW_PRIORITY_LANES combat UW_PRIORITY_AGE_S 3)"
rm -f "$RUNLOG"
hold_slot
UW_ENV="$EA" bash "$UWRUN" compile "$T/qother" > "$T/q.other" 2>&1 &
QO=$!
said_in "$T/q.other" "waiting for a Unity slot" 80
sleep 4
UW_ENV="$EA" bash "$UWRUN" compile "$T/qcombat" > "$T/q.combat" 2>&1 &
QC=$!
check "a run that has waited UW_PRIORITY_AGE_S goes before a priority lane's" said_in "$T/q.combat" \
  "waiting for a Unity slot: 1 waiting run(s) go first (the queue: first the lanes combat, UW_PRIORITY_LANES; before them a run that has waited 3s; this run's lane: combat, a priority lane) ..." 80
rm -f "$T/q.hold"
wait "$QC"
rc_c=$?
wait "$QO"
rc_o=$?
wait "$HOLDER" 2> /dev/null
HOLDER=""
check "  both run, the one that waited longer first" \
  bash -c '[ "$0" = 0 ] && [ "$1" = 0 ] && [ "$2" = "$3 $4 " ]' "$rc_c" "$rc_o" "$(started_order)" "$QO_P" "$QC_P"
# (the APK builds that wait for their turn take it by the same rules: another APK build holds the turn)
rm -f "$RUNLOG"
: > "$T/apk.hold"
bash -c 'exec 6> "$0" && flock 6 && for i in $(seq 1 900); do [ -e "$1" ] || exit 0; sleep 0.2; done' "$APKLOCK" "$T/apk.hold" \
  < /dev/null > /dev/null 2>&1 &
HOLDER=$!
for i in $(seq 1 40); do flock -n "$APKLOCK" true || break; sleep 0.25; done
UW_ENV="$EQ" bash "$UWRUN" apk "$T/qother" "$T/out/qother.apk" > "$T/q.other" 2>&1 &
QO=$!
said_in "$T/q.other" "waiting for an APK build to end" 80
UW_ENV="$EQ" bash "$UWRUN" apk "$T/qcombat" "$T/out/qcombat.apk" > "$T/q.combat" 2>&1 &
QC=$!
said_in "$T/q.combat" "waiting for an APK build to end" 80
check "a priority lane's APK build takes the next turn before one that came first" said_in "$T/q.other" \
  "waiting for an APK build's turn: 1 waiting APK build(s) go first (the queue: first the lanes chars combat, UW_PRIORITY_LANES; before them a run that has waited 600s; this run's lane: other) ..." 60
st="$(UW_ENV="$EQ" bash "$UWRUN" status 2>&1)"
check "  status shows their line" bash -c '
  grep -qF "uwrun: queue: 2 APK build(s) waiting for their turn (the same order)" <<< "$0" \
    && grep -qE "^uwrun:   1\. uwrun $1: apk $2, lane combat, waiting [0-9]+s, a priority lane$" <<< "$0"' "$st" "$QC" "$QC_P"
rm -f "$T/apk.hold"
wait "$QC"
rc_c=$?
wait "$QO"
rc_o=$?
wait "$HOLDER" 2> /dev/null
HOLDER=""
check "  both build once the turn is free, the priority lane's first" \
  bash -c '[ "$0" = 0 ] && [ "$1" = 0 ] && [ "$2" = "$3 $4 " ]' "$rc_c" "$rc_o" "$(started_order)" "$QC_P" "$QO_P"
check "  no place is left in their line" bash -c '[ -z "$(ls -A "$0")" ]' "$T/slots/queue.apk"
# (a run that holds its APK build's turn goes first for a slot: no other APK build can start while it waits)
rm -f "$RUNLOG"
hold_slot
UW_ENV="$EQ" bash "$UWRUN" compile "$T/qcombat" > "$T/q.combat" 2>&1 &
QC=$!
said_in "$T/q.combat" "waiting for a Unity slot" 80
UW_ENV="$EQ" bash "$UWRUN" apk "$T/qother" "$T/out/qother.apk" > "$T/q.other" 2>&1 &
QO=$!
said_in "$T/q.other" "waiting for a Unity slot" 80
check "a run that holds its APK build's turn goes first for a slot, before a priority lane's" said_in "$T/q.combat" \
  "waiting for a Unity slot: 1 waiting run(s) go first (the queue: first the lanes chars combat, UW_PRIORITY_LANES; before them a run that has waited 600s; this run's lane: combat, a priority lane) ..." 60
check "  status shows it so" \
  grep -qE "^uwrun:   1\. uwrun $QO: apk $QO_P, lane other, waiting [0-9]+s, holds its APK build's or shot's turn$" <<< "$(UW_ENV="$EQ" bash "$UWRUN" status 2>&1)"
rm -f "$T/q.hold"
wait "$QC"
rc_c=$?
wait "$QO"
rc_o=$?
wait "$HOLDER" 2> /dev/null
HOLDER=""
check "  both run, the APK build first" \
  bash -c '[ "$0" = 0 ] && [ "$1" = 0 ] && [ "$2" = "$3 $4 " ]' "$rc_c" "$rc_o" "$(started_order)" "$QO_P" "$QC_P"
# (a place whose uwrun is dead (killed while it waited) is deleted, and a half-written one; one not renewed for a
# minute, a stopped uwrun's, is passed over)
mkdir -p "$QUEUE"
sleep 300 &
DEAD=$!
kill -KILL "$DEAD"
wait "$DEAD" 2> /dev/null
now=$(date +%s)
printf '%s 1 %s combat compile %s\n' "$((now - 100))" "$((now + 500))" "$QC_P" > "$QUEUE/$DEAD.12345"
printf '%s 1 %s com' "$((now - 100))" "$((now + 500))" > "$QUEUE/$DEAD.12345.new"
sleep 300 &
STOPPED=$!
STOPPED_TOKEN="$STOPPED.$(start_of "$STOPPED")"
printf '%s 1 %s combat compile %s\n' "$((now - 200))" "$((now + 400))" "$QC_P" > "$QUEUE/$STOPPED_TOKEN"
touch -d "2 minutes ago" "$QUEUE/$STOPPED_TOKEN"
out="$(UW_ENV="$(env_set UW_PRIORITY_LANES combat)" bash "$UWRUN" compile "$T/qother" 2>&1)"
check "a dead uwrun's place and one not renewed for a minute hold no run back" \
  bash -c 'grep -q "compile OK" <<< "$0" && ! grep -q "waiting" <<< "$0"' "$out"
check "  the dead one's place is deleted, and its half-written one" gone "$QUEUE/$DEAD.12345" "$QUEUE/$DEAD.12345.new"
check "  the other one's is kept (its uwrun lives)" test -e "$QUEUE/$STOPPED_TOKEN"
kill "$STOPPED"
wait "$STOPPED" 2> /dev/null
out="$(bash "$UWRUN" status 2>&1)"
check "  and goes with its uwrun" bash -c 'grep -qF "uwrun: queue: 0 run(s) waiting for a slot" <<< "$0" && [ -z "$(ls -A "$1")" ]' "$out" "$QUEUE"
for bad in "UW_PRIORITY_LANES=comb@t" "UW_PRIORITY_LANES=ulane/" "UW_PRIORITY_LANES=a/b" "UW_PRIORITY_AGE_S=ten" "UW_PRIORITY_AGE_S=-5" \
  "UW_PRIORITY_AGE_S=0600"; do
  rm -f "$T/args.seen"
  out="$(FAKE_ARGS_SEEN="$T/args.seen" UW_ENV="$(env_set "${bad%%=*}" "${bad#*=}")" bash "$UWRUN" compile "$T/wt" 2>&1)"
  rc=$?
  check "$bad (env.sh) is a setup problem (exit 3) that says what it must be, before any Editor" \
    bash -c '[ "$0" = 3 ] && grep -qF "${1%%=*} must be" <<< "$2" && [ ! -e "$3" ]' "$rc" "$bad" "$out" "$T/args.seen"
done
check "nothing of the queue's runs is left" none_left
check "the slot is free after them" lock_free
check "no place is left in the queues" bash -c '[ -z "$(find "$0" "$1" "$2" -mindepth 1 2> /dev/null)" ]' \
  "$QUEUE" "$T/slots/queue.apk" "$T/slots/queue.shot"

# 17. THE C# COMPILER SERVERS. Each Editor starts one (Roslyn's VBCSCompiler; here a stand-in that the Editor
#     stand-in starts with FAKE_MODE=vbcs, in a session of its own, as the real one is): every server listens on one
#     pipe, the newest takes it over, and an older one idles on, reached by nobody. A run's end stops (SIGTERM) the
#     servers of this machine's slots whose run has ended (its own among them) that nobody can reach: never the
#     newest on its pipe, one with a compile on it (a client connected), one whose run still runs, or one of another
#     slot folder; the run log counts them. A run that waits for memory stops them too, and says so.
PIPE="$T/vbcs.pipe"
PIDS="$T/vbcs.pids"
rm -f "$PIDS" "$RUNLOG"
mem_is 16000
server() { sed -n "${1}p" "$PIDS"; }   # (the pid of the n-th server started)
servers_up() { local i n; for i in $(seq 1 40); do n="$(grep -sc . "$PIDS")"; [ "${n:-0}" -ge "$1" ] && return 0; sleep 0.25; done; return 1; }
runs() { local s; s="$(cat "/proc/$1/stat" 2> /dev/null)" || return 1; s="${s##*) }"; [ "${s%% *}" != Z ]; }
stopped() { local i; for i in $(seq 1 40); do runs "$1" || return 0; sleep 0.25; done; return 1; }
vbcs_run() { FAKE_MODE=vbcs FAKE_PIPE="$PIPE" FAKE_VBCS_PIDS="$PIDS" bash "$UWRUN" "$@"; }
last_end() { grep " end pid=" "$RUNLOG" | tail -n 1; }
sleep 300 &
DEAD=$!
kill -KILL "$DEAD"
wait "$DEAD" 2> /dev/null
mkdir -p "$T/otherslots/1"
# (server 1: another slot folder's, its run gone)
UW_RUN_SLOT_DIR="$T/otherslots/1" UW_RUN_TOKEN="$DEAD.1" setsid python3 "$T/fake/VBCSCompiler.py" "$PIPE" "$PIDS" \
  < /dev/null > /dev/null 2>&1 &
servers_up 1
out="$(vbcs_run compile "$T/wt" 2>&1)"   # (server 2)
check "a run's Editor started a compiler server that outlives it (the stand-in)" \
  eval 'grep -q "compile OK" <<< "$out" && servers_up 2 && runs "$(server 2)"'
check "  the newest is kept at the run's end (the next compile goes to it)" \
  eval 'runs "$(server 2)" && last_end | grep -qE "compilers_stopped=0 compilers_mb=0 "'
out="$(vbcs_run compile "$T/wt" 2>&1)"   # (server 3)
servers_up 3
check "the next run's end stops the server of the ended run before it, which nobody can reach any more" stopped "$(server 2)"
check "  the run log counts it" grep -qE "compilers_stopped=1 compilers_mb=[0-9]+ " <<< "$(last_end)"
check "  the newest (its own) is kept" runs "$(server 3)"
check "  never one of another slot folder" runs "$(server 1)"
# (a compile on server 3, the newest: a client connected to the pipe)
python3 -c '
import socket, sys, time
s = socket.socket(socket.AF_UNIX, socket.SOCK_STREAM)
s.connect(sys.argv[1])
open(sys.argv[2], "w").close()
time.sleep(120)
' "$PIPE" "$T/client.ok" < /dev/null > /dev/null 2>&1 &
CLIENT=$!
for i in $(seq 1 40); do [ -e "$T/client.ok" ] && break; sleep 0.25; done
sleep 1   # (the server has taken the connection)
out="$(vbcs_run compile "$T/wt" 2>&1)"   # (server 4)
servers_up 4
check "a server with a compile on it is kept, though nobody else can reach it any more" \
  eval 'runs "$(server 3)" && runs "$(server 4)" && last_end | grep -qE "compilers_stopped=0 "'
kill "$CLIENT" 2> /dev/null
wait "$CLIENT" 2> /dev/null
CLIENT=""
# (two slots: run A's Editor runs on, its server 5; run B in slot 2 starts server 6)
: > "$T/vbcs.hold"
FAKE_MODE=vbcs FAKE_PIPE="$PIPE" FAKE_VBCS_PIDS="$PIDS" FAKE_HOLD="$T/vbcs.hold" UW_ENV="$E2" bash "$UWRUN" compile "$T/wt" \
  > "$T/vbcs.a" 2>&1 &
RA=$!
servers_up 5
out="$(UW_ENV="$E2" vbcs_run compile "$T/wt" 2>&1)"   # (server 6)
servers_up 6
check "a run in another slot stops the servers of ended runs nobody can reach (3 without its compile, 4)" \
  eval 'grep -q "compile OK" <<< "$out" && stopped "$(server 3)" && stopped "$(server 4)"'
check "  never the server of a run that still runs" runs "$(server 5)"
check "  (the run log: 2 stopped)" grep -qE " cmd=compile slot=2 exit=0 .* compilers_stopped=2 compilers_mb=[0-9]+ " <<< "$(last_end)"
rm -f "$T/vbcs.hold"
wait "$RA"
rc=$?
check "a run stops its own server at its end once another has taken the pipe over" \
  eval '[ "$rc" = 0 ] && stopped "$(server 5)" && runs "$(server 6)"'
check "  (the run log)" grep -qE " end pid=$RA .* compilers_stopped=1 compilers_mb=[0-9]+ " "$RUNLOG"
# (a run that waits for memory: server 7, of a run gone, takes the pipe over from server 6)
UW_RUN_SLOT_DIR="$T/slots/1" UW_RUN_TOKEN="$DEAD.1" setsid python3 "$T/fake/VBCSCompiler.py" "$PIPE" "$PIDS" \
  < /dev/null > /dev/null 2>&1 &
servers_up 7
busy_slot2
mem_is 4000
out="$(UW_ENV="$(env_set UW_SLOTS 2 UW_WAIT_S 4)" bash "$UWRUN" compile "$T/wt" 2>&1)"
rc=$?
check "a run that waits for memory stops the servers nobody can reach, and says so" \
  bash -c '[ "$0" = 5 ] && grep -qE "^uwrun: stopped 1 C# compiler server\(s\) that ended runs left and nobody could reach any more: about [0-9]+ MB back$" <<< "$1"' "$rc" "$out"
check "  (server 6)" stopped "$(server 6)"
check "  never the newest, nor another slot folder's" eval 'runs "$(server 7)" && runs "$(server 1)"'
free_slot2
mem_is 16000
for p in $(cat "$PIDS"); do kill "$p" 2> /dev/null; done
check "nothing of the compiler servers' runs is left" both_none_left
check "the slots are free after them" bash -c 'flock -n "$0" true && flock -n "$1" true' "$T/slots/1.lock" "$T/slots/2.lock"


# 18. THE LIVE-TEST BUILD (sp-release; UW_LIVE_TEST_ACCOUNTS, from Tools/build_apk.sh --live-test --accounts). uwrun
#     apk of the game gives the accounts to that build's Editor alone, as WA_LIVE_TEST_ACCOUNTS (a caller's own never
#     reaches an Editor); every other command, the goldens APK, a fast test APK, a release and accounts not of the
#     form (1 to 4 ids of 32 lower-case hex digits, joined by commas) are refused before any build.
A1=0123456789abcdef0123456789abcdef
A2=fedcba9876543210fedcba9876543210
package_is com.lonewolf.arena.unity
rm -f "$T/live.seen" "$T/out/live.apk" "$RUNLOG"
out="$(UW_LIVE_TEST_ACCOUNTS="$A1,$A2" FAKE_LIVE_SEEN="$T/live.seen" bash "$UWRUN" apk "$T/wt" "$T/out/live.apk" 2>&1)"
rc=$?
check "uwrun apk with UW_LIVE_TEST_ACCOUNTS builds the live-test APK" bash -c '[ "$0" = 0 ] && test -s "$1"' "$rc" "$T/out/live.apk"
check "  its Editor got the accounts as WA_LIVE_TEST_ACCOUNTS" grep -qxF "livetest=$A1,$A2" "$T/live.seen"
check "  and says it is one" grep -qF ", live-test build: TEST BUILD - NOT FOR PLAYERS); log: " <<< "$out"
check "  its kind in the run log" grep -qE " start pid=[0-9]+ cmd=apk kind=livetest slot=1 " "$RUNLOG"
rm -f "$T/live.seen"
out="$(WA_LIVE_TEST_ACCOUNTS="$A1" FAKE_LIVE_SEEN="$T/live.seen" bash "$UWRUN" apk "$T/wt" "$T/out/game.apk" 2>&1)"
check "a caller's WA_LIVE_TEST_ACCOUNTS never reaches a build's Editor" \
  bash -c 'grep -q "apk OK" <<< "$0" && grep -qxF "livetest=unset" "$1" && ! grep -q "live-test build" <<< "$0"' "$out" "$T/live.seen"
rm -f "$T/live.seen"
out="$(WA_LIVE_TEST_ACCOUNTS="$A1" FAKE_LIVE_SEEN="$T/live.seen" bash "$UWRUN" test "$T/wt" 2>&1)"
check "  nor a test run's" grep -qxF "livetest=unset" "$T/live.seen"
refused_live() {  # <message> <accounts> <uwrun arguments...>: exit 2 with the message, no Editor, the slot free
  local msg="$1" accounts="$2" rc
  shift 2
  rm -f "$T/live.seen"
  out="$(UW_LIVE_TEST_ACCOUNTS="$accounts" FAKE_LIVE_SEEN="$T/live.seen" bash "$UWRUN" "$@" 2>&1)"
  rc=$?
  [ "$rc" = 2 ] && grep -qF -- "$msg" <<< "$out" && [ ! -e "$T/live.seen" ] && lock_free
}
for c in compile test setup status; do
  args=("$T/wt")
  [ "$c" = status ] && args=()
  check "UW_LIVE_TEST_ACCOUNTS is refused for uwrun $c" \
    refused_live "UW_LIVE_TEST_ACCOUNTS is only for the live-test APK build" "$A1" "$c" ${args[@]+"${args[@]}"}
done
check "  and for a shot" refused_live "UW_LIVE_TEST_ACCOUNTS is only for the live-test APK build" "$A1" shot "$T/wt" Lobby "$T/shots/x.png"
check "  and for the goldens APK" refused_live "never the goldens APK" "$A1" apk "$T/wt" "$T/out/x.apk" goldens
check "  and for a fast test APK" refused_live "never a fast test APK" "$A1" apk "$T/wt" "$T/out/x.apk" fast
for bad in "" "0123456789ABCDEF0123456789ABCDEF" "$A1 $A2" "$A1," ",$A1" "$A1,$A2,$A1,$A2,$A1" "${A1:0:31}" "$A1;$A2"; do
  check "accounts '$bad' are refused before any build" refused_live "must be 1 to 4 account ids" "$bad" apk "$T/wt" "$T/out/x.apk"
done
rm -f "$T/live.seen"
out="$(UW_LIVE_TEST_ACCOUNTS="$A1" FAKE_LIVE_SEEN="$T/live.seen" release apk "$T/wt" "$T/out/x.apk" 2>&1)"
rc=$?
check "a live-test build is never a release: refused before any build" \
  bash -c '[ "$0" = 2 ] && grep -qF "a live-test build is never a release" <<< "$1" && [ ! -e "$2" ]' "$rc" "$out" "$T/live.seen"
check "nothing of the live-test builds is left" none_left
check "the slot is free after them" lock_free

# 18b. THE TEST-WORLD BUILD (UW_TEST_WORLD_FILE, from Tools/build_apk.sh --test-world <file>). uwrun apk of the game gives
#      that build's Editor alone the file's path, as WA_TEST_WORLD_FILE (a caller's own never reaches an Editor); no part of
#      the address is printed or in the kept log; every other command and build, and a file without an address (one line
#      https://<host>/<gate>), are refused before any build. (the address is made up: no such host exists, RFC 2606)
WHOST=world.invalid
WGATE=a1b2c3d4e5f6g7h8i9j0k1l2
printf 'https://%s/%s\n' "$WHOST" "$WGATE" > "$T/world.txt"
no_address() { ! grep -qF -- "$WGATE" "$@" && ! grep -qF -- "$WHOST" "$@"; }   # (no part of it in these files)
rm -f "$T/world.seen" "$T/out/world.apk" "$RUNLOG"
(cd "$T" && UW_TEST_WORLD_FILE=world.txt FAKE_WORLD_SEEN="$T/world.seen" bash "$UWRUN" apk "$T/wt" "$T/out/world.apk" > "$T/world.out" 2>&1)
rc=$?
check "uwrun apk with UW_TEST_WORLD_FILE builds the test-world APK" bash -c '[ "$0" = 0 ] && test -s "$1"' "$rc" "$T/out/world.apk"
check "  its Editor got the file's whole path as WA_TEST_WORLD_FILE" grep -qxF "testworld=$(cd "$T" && pwd -P)/world.txt" "$T/world.seen"
check "  and neither uwrun's own variable nor a live-test build's" grep -qx 0 "$T/world.seen"
check "  without money" grep -qxF "money=unset" "$T/world.seen"
check "  with the address in that file" grep -qxF "https://$WHOST/$WGATE" "$T/world.seen"
check "  and says it is one" grep -qF ", test-world build: TEST WORLD - NOT FOR PLAYERS); log: " "$T/world.out"
check "  its kind in the run log" grep -qE " start pid=[0-9]+ cmd=apk kind=testworld slot=1 " "$RUNLOG"
check "  no part of the address is printed, though the build wrote it into its log" \
  bash -c 'grep -qF "WOLFARENA settings <test world>, its gate <test world>, its host <test world>" "$0"' "$T/world.out"
check "    (nor in the run log)" no_address "$T/world.out" "$RUNLOG"
check "  nor is it in the log kept in the worktree" \
  bash -c 'grep -qF "WOLFARENA settings <test world>, its gate <test world>, its host <test world>" "$0"' "$P/Logs/uwrun-apk.log"
check "    (anywhere)" no_address "$P/Logs/uwrun-apk.log"
rm -f "$T/world.seen"
out="$(WA_TEST_WORLD_FILE="$T/world.txt" FAKE_WORLD_SEEN="$T/world.seen" bash "$UWRUN" apk "$T/wt" "$T/out/game.apk" 2>&1)"
check "a caller's WA_TEST_WORLD_FILE never reaches a build's Editor" \
  bash -c 'grep -q "apk OK" <<< "$0" && grep -qxF "testworld=unset" "$1" && ! grep -q "test-world build" <<< "$0"' "$out" "$T/world.seen"
rm -f "$T/world.seen"
out="$(WA_TEST_WORLD_FILE="$T/world.txt" FAKE_WORLD_SEEN="$T/world.seen" bash "$UWRUN" test "$T/wt" 2>&1)"
check "  nor a test run's" grep -qxF "testworld=unset" "$T/world.seen"
# (its kind with money: WA_TEST_WORLD_WITH_MONEY=1 beside the file, to that build's Editor alone)
rm -f "$T/world.seen"
out="$(UW_TEST_WORLD_FILE="$T/world.txt" WA_TEST_WORLD_WITH_MONEY=1 FAKE_WORLD_SEEN="$T/world.seen" bash "$UWRUN" apk "$T/wt" "$T/out/world.apk" 2>&1)"
check "with WA_TEST_WORLD_WITH_MONEY=1 it is the kind with money" \
  bash -c 'grep -qF ", test-world build WITH MONEY: " <<< "$0" && grep -qxF "money=1" "$1"' "$out" "$T/world.seen"
rm -f "$T/world.seen"
out="$(WA_TEST_WORLD_WITH_MONEY=1 FAKE_WORLD_SEEN="$T/world.seen" bash "$UWRUN" apk "$T/wt" "$T/out/game.apk" 2>&1)"
check "  which without a test world reaches no Editor" \
  bash -c 'grep -q "apk OK" <<< "$0" && grep -qxF "money=unset" "$1" && ! grep -q "MONEY" <<< "$0"' "$out" "$T/world.seen"
rm -f "$T/world.seen"
out="$(UW_TEST_WORLD_FILE="$T/world.txt" WA_TEST_WORLD_WITH_MONEY=yes FAKE_WORLD_SEEN="$T/world.seen" bash "$UWRUN" apk "$T/wt" "$T/out/world.apk" 2>&1)"
check "  and any other value is refused before any build" \
  bash -c 'grep -qF "WA_TEST_WORLD_WITH_MONEY is 1 or not set" <<< "$0" && [ ! -e "$1" ]' "$out" "$T/world.seen"
refused_testworld() {  # <message> <file> <uwrun arguments...>: exit 2 with the message, no part of the address, no Editor, the slot free
  local msg="$1" file="$2" rc
  shift 2
  rm -f "$T/world.seen"
  UW_TEST_WORLD_FILE="$file" FAKE_WORLD_SEEN="$T/world.seen" bash "$UWRUN" "$@" > "$T/world.out" 2>&1
  rc=$?
  [ "$rc" = 2 ] && grep -qF -- "$msg" "$T/world.out" && no_address "$T/world.out" && [ ! -e "$T/world.seen" ] && lock_free
}
for c in compile test setup status; do
  args=("$T/wt")
  [ "$c" = status ] && args=()
  check "UW_TEST_WORLD_FILE is refused for uwrun $c" \
    refused_testworld "UW_TEST_WORLD_FILE is only for the test-world APK build" "$T/world.txt" "$c" ${args[@]+"${args[@]}"}
done
check "  and for a shot" refused_testworld "UW_TEST_WORLD_FILE is only for the test-world APK build" "$T/world.txt" shot "$T/wt" Lobby "$T/shots/x.png"
check "  and for the goldens APK" refused_testworld "never the goldens APK" "$T/world.txt" apk "$T/wt" "$T/out/x.apk" goldens
check "  and for a fast test APK" refused_testworld "never a fast test APK" "$T/world.txt" apk "$T/wt" "$T/out/x.apk" fast
check "  and with a live-test build's accounts" env UW_LIVE_TEST_ACCOUNTS="$A1" bash -c 'UW_TEST_WORLD_FILE="$1" bash "$0" apk "$2" "$3" 2>&1 \
  | grep -qF "a test-world build is never the live-test build"' "$UWRUN" "$T/world.txt" "$T/wt" "$T/out/x.apk"
check "a file that is not there is refused before any build" refused_testworld "UW_TEST_WORLD_FILE names no file" "$T/gone.txt" apk "$T/wt" "$T/out/x.apk"
check "  and the address in the file's place" refused_testworld "UW_TEST_WORLD_FILE names no file" "https://$WHOST/$WGATE" apk "$T/wt" "$T/out/x.apk"
check "  and an empty value" refused_testworld "UW_TEST_WORLD_FILE names no file" "" apk "$T/wt" "$T/out/x.apk"
for bad in "" "http://$WHOST/$WGATE" "https://$WHOST" "https://$WHOST/${WGATE:0:23}" "https://$WHOST/$WGATE/v1" "https://$WHOST:8443/$WGATE" \
  "https://u@$WHOST/$WGATE" "https://$WHOST/$WGATE?x" "https://$WHOST/$WGATE\nhttps://$WHOST/$WGATE" "https://$WHOST/$WGATE\n\n" "# $WGATE"; do
  printf "$bad" > "$T/bad.txt"
  check "a file without an address of the form is refused ('${bad//"$WGATE"/<gate>}')" \
    refused_testworld "UW_TEST_WORLD_FILE must name a file with a test world's address" "$T/bad.txt" apk "$T/wt" "$T/out/x.apk"
done
rm -f "$T/world.seen"
UW_TEST_WORLD_FILE="$T/world.txt" FAKE_WORLD_SEEN="$T/world.seen" release apk "$T/wt" "$T/out/x.apk" > "$T/world.out" 2>&1
rc=$?
check "a test-world build is never a release: refused before any build" \
  bash -c '[ "$0" = 2 ] && grep -qF "a test-world build is never a release" "$1" && [ ! -e "$2" ]' "$rc" "$T/world.out" "$T/world.seen"
check "nothing of the test-world builds is left" none_left
check "the slot is free after them" lock_free

# 19. THE COPY by content, the slot a run tries first, and THE PROCESSOR.
X="Assets/WolfArena/Scripts/X.cs"
stamp() { stat -c %Y.%i "$SLOT/$X"; }
ran() { tail -n 1 "$RUNLOG" | grep -qE -- "$1"; }
rm -f "$T"/slots/*.last
bash "$UWRUN" test "$T/wt" > /dev/null 2>&1
was="$(stamp)"
touch -d '2020-02-02 02:02:02' "$P/$X"
# (test, not compile: that one gives every script a new date itself, for the warnings of all)
bash "$UWRUN" test "$T/wt" > /dev/null 2>&1
check "a file that only has another date in the worktree is not copied: its date in the slot stays" test "$(stamp)" = "$was"
check "  and the run log counts no file" ran " end .* files=0 what=EditMode:all$"
sleep 1.1   # (a date of its own for the changed file)
echo "class X { int y; }" > "$P/$X"
touch -d '2019-01-01 01:01:01' "$P/$X"
bash "$UWRUN" test "$T/wt" playmode "A.B;!C (d)" > /dev/null 2>&1
check "a changed file is copied, however old its date in the worktree" cmp -s "$P/$X" "$SLOT/$X"
check "  and is newer in the slot than before (Unity compiles it)" test "$(stat -c %Y "$SLOT/$X")" -gt "${was%.*}"
check "  the run log counts it and names the test run" ran " end .* files=1 what=PlayMode:A\.B;!C_\(d\)$"
lines="$(grep -c . "$RUNLOG")"
bash "$UWRUN" test "$T/wt" editmode $'A\n2026-01-01T00:00:00Z end pid=1' > /dev/null 2>&1
check "  in one line, whatever the filter holds" bash -c '[ "$0" = 2 ] && [ -n "$1" ]' "$(($(grep -c . "$RUNLOG") - lines))" \
  "$(tail -n 1 "$RUNLOG" | grep -E " end .* what=EditMode:A_2026-01-01T00_00_00Z_end_pid_1$")"
cp -a "$T/wt" "$T/wt19"
P19="$T/wt19/LoneWolfArena/Unity"
two="$(env_set UW_SLOTS 2)"
printf '%s\n' "$P19" > "$T/slots/2.last"
UW_ENV="$two" bash "$UWRUN" compile "$T/wt19" > /dev/null 2>&1
check "a run takes the free slot that had its worktree last" ran " end pid=[0-9]+ cmd=compile slot=2 "
UW_ENV="$two" bash "$UWRUN" compile "$T/wt" > /dev/null 2>&1
check "  each its own" ran " end pid=[0-9]+ cmd=compile slot=1 "
echo 2 > "$T/slots/apk.last"
rm -f "$T"/slots/[12].last
UW_ENV="$two" bash "$UWRUN" apk "$T/wt" "$T/out/last.apk" > /dev/null 2>&1
check "an APK build takes the slot of the last APK build" ran " end pid=[0-9]+ cmd=apk kind=game slot=2 "
echo 1 > "$T/slots/apk.last"
rm -f "$T"/slots/[12].last
UW_ENV="$two" bash "$UWRUN" compile "$T/wt" > /dev/null 2>&1
check "  and another run leaves it that slot while it can" ran " end pid=[0-9]+ cmd=compile slot=2 "
: > "$SLOT/uwrun-release.wipe"
out="$(UW_ENV="$two" bash "$UWRUN" compile "$T/wt" 2>&1)"
check "  but not when a killed release build's keys may still be in it: the next run takes it and wipes them" \
  bash -c 'grep -qF "left its keys and build files here: wiping them first" <<< "$0" && [ ! -e "$1" ]' "$out" "$SLOT/uwrun-release.wipe"
check "  (that slot)" ran " end pid=[0-9]+ cmd=compile slot=1 "
rm -f "$T/slots/apk.last"
if [ "$(id -u)" = 0 ] && [ "$(cat /proc/sys/kernel/sched_autogroup_enabled 2> /dev/null)" = 1 ]; then
  FAKE_MODE=session FAKE_SHARE_SEEN="$T/share.seen" bash "$UWRUN" compile "$T/wt" > /dev/null 2>&1
  check "the Editor's session gets the processor's share (nice -5)" grep -q "nice -5$" "$T/share.seen"
  FAKE_MODE=session FAKE_SHARE_SEEN="$T/share.seen" UW_ENV="$(env_set UW_CPU_NICE 0)" bash "$UWRUN" compile "$T/wt" > /dev/null 2>&1
  check "  UW_CPU_NICE=0 leaves it" grep -q "nice 0$" "$T/share.seen"
else
  echo "test_uwrun: (no root, or a kernel that does not share by session: the Editor's share is not checked)"
fi
for bad in x -21 20 1.5; do
  out="$(UW_ENV="$(env_set UW_CPU_NICE "$bad")" bash "$UWRUN" compile "$T/wt" 2>&1)"
  rc=$?
  check "UW_CPU_NICE='$bad' is a setup problem" bash -c '[ "$0" = 3 ] && grep -qF "UW_CPU_NICE must be" <<< "$1"' "$rc" "$out"
done

# 20. THE COMMIT an APK is built from (WA_COMMIT: BuildTools' BuildStampSetup writes it into the app's first line in the
#     phone's log). The worktree here is a git repository of the test's own, with one commit.
QG="$T/qgit"
QG_P="$QG/LoneWolfArena/Unity"
mkdir -p "$QG/LoneWolfArena/server" && git init -q "$QG" && cp -a "$P" "$QG_P" && rm -rf "${QG_P:?}/Logs"
echo "/Logs/" > "$QG_P/.gitignore"
echo one > "$QG/LoneWolfArena/server/x.txt"
git -C "$QG" add . && git -C "$QG" -c user.name=t -c user.email=t -c commit.gpgsign=false -c core.hooksPath=/dev/null commit -q -m test
SHA="$(git -C "$QG" rev-parse --short=8 HEAD)"
# built_from <what the Editor must be given>: one APK build of the repository's project
built_from() {
  rm -f "$T/commit.seen"
  FAKE_COMMIT_SEEN="$T/commit.seen" bash "$UWRUN" apk "$QG" "$T/out/commit.apk" > "$T/commit.out" 2>&1
  grep -qxF "commit=$1" "$T/commit.seen" && grep -qF "uwrun: commit: ${2:-$1}" "$T/commit.out" && grep -q "apk OK" "$T/commit.out"
}
check "an APK's Editor is given the worktree's commit, and uwrun says it" built_from "$SHA"
check "  again, after a build that kept its log in the project (git ignores it)" built_from "$SHA"
echo two > "$QG/LoneWolfArena/server/x.txt"
check "  a file outside the project counts for nothing" built_from "$SHA"
echo "class New {}" > "$QG_P/Assets/WolfArena/Scripts/New.cs"
check "  a new file in the project: with changes" built_from "$SHA+changes"
rm -f "$QG_P/Assets/WolfArena/Scripts/New.cs"
echo "class X { int inNoCommit; }" > "$QG_P/Assets/WolfArena/Scripts/X.cs"
check "  a changed one: with changes" built_from "$SHA+changes"
git -C "$QG" checkout -q -- LoneWolfArena/Unity
export WA_COMMIT=0123abcd
check "  never a caller's WA_COMMIT" built_from "$SHA"
FAKE_COMMIT_SEEN="$T/commit.seen" bash "$UWRUN" apk "$T/wt" "$T/out/commit.apk" > "$T/commit.out" 2>&1
check "a project in no git work tree: none" \
  bash -c 'grep -qxF "commit=" "$0" && grep -qF "uwrun: commit: none" "$1"' "$T/commit.seen" "$T/commit.out"
FAKE_COMMIT_SEEN="$T/commit.seen" bash "$UWRUN" compile "$QG" > /dev/null 2>&1
check "no other command's Editor gets one" grep -qxF "commit=unset" "$T/commit.seen"
unset WA_COMMIT
check "the repository is as it was: git's own files are only read" bash -c '[ -z "$(git -C "$0" status --porcelain -- LoneWolfArena/Unity)" ]' "$QG"

# 21. AN APK BUILD ON A BUSY MACHINE (THE PROCESSOR): its sessions' share, and its time limit, which other work does not use up.
#     The other work here: ten busy loops, each in a session of its own, on the one processor the build may use.
busy_apk() { bash "$UWRUN" apk "$T/wt" "$T/out/busy.apk" 2>&1; }
unwatched() { local i; for i in $(seq 1 40); do pgrep -f "$T/slots/[0-9]/Logs/uwrun-apk.used" > /dev/null || return 0; sleep 0.25; done; return 1; }
if [ "$(id -u)" = 0 ] && [ "$(cat /proc/sys/kernel/sched_autogroup_enabled 2> /dev/null)" = 1 ]; then
  FAKE_MODE=session FAKE_SHARE_SEEN="$T/share21" busy_apk > /dev/null
  check "an APK build's Editor gets a bigger share of the processor (nice -16)" grep -q "nice -16$" "$T/share21.editor"
  check "  and so does its Gradle, in a session of its own" grep -q "nice -16$" "$T/share21.gradle"
  FAKE_MODE=session FAKE_SHARE_SEEN="$T/share21" UW_ENV="$(env_set UW_APK_CPU_NICE 0)" busy_apk > /dev/null
  check "  UW_APK_CPU_NICE=0 leaves both" grep -q "nice 0$" "$T/share21.editor" "$T/share21.gradle"
else
  echo "test_uwrun: (no root, or a kernel that does not share by session: an APK build's share is not checked)"
fi
for bad in x -21 20 1.5; do
  out="$(UW_ENV="$(env_set UW_APK_CPU_NICE "$bad")" busy_apk)"
  rc=$?
  check "UW_APK_CPU_NICE='$bad' is a setup problem" bash -c '[ "$0" = 3 ] && grep -qF "UW_APK_CPU_NICE must be" <<< "$1"' "$rc" "$out"
done
if grep -qE '^[0-9]+ [0-9]+ [0-9]+$' /proc/self/schedstat 2> /dev/null && command -v taskset > /dev/null; then
  CPU="$(python3 -I -c 'import os; print(max(os.sched_getaffinity(0)))')"
  plain="$(env_set UW_APK_CPU_NICE 0)"
  BUSY=""
  for i in 1 2 3 4 5 6 7 8 9 10; do
    setsid taskset -c "$CPU" bash -c 'while [ "$SECONDS" -lt 200 ]; do :; done' < /dev/null > /dev/null 2>&1 &
    BUSY+=" $!"
  done
  rm -f "$T/out/busy.apk"
  out="$(FAKE_MODE=work FAKE_CPU="$CPU" FAKE_WORK_S=12 UW_TIMEOUT=6 UW_ENV="$plain" busy_apk)"
  rc=$?
  check "an APK build that other work keeps from the processor goes on past its time limit" \
    bash -c '[ "$0" = 0 ] && test -s "$1"' "$rc" "$T/out/busy.apk"
  check "  and both times are said" grep -qE "^uwrun: time: [0-5]s with the processor \((1[2-9]|2[0-3])s by the clock\)$" <<< "$out"
  out="$(FAKE_MODE=work FAKE_CPU="$CPU" FAKE_WORK_S=100 UW_TIMEOUT=5 UW_ENV="$plain" busy_apk)"
  rc=$?
  check "one that gets next to nothing is stopped at four times its limit by the clock" \
    bash -c '[ "$0" = 4 ] && grep -qE "timed out after [0-4]s with the processor \(2[0-9]s by the clock\)" <<< "$1"' "$rc" "$out"
  # shellcheck disable=SC2086
  { kill -KILL $BUSY; wait $BUSY; } 2> /dev/null
  BUSY=""
else
  echo "test_uwrun: (a kernel that does not count what a thread waits for a processor, or no taskset: an APK build's time is not checked)"
fi
# (a build that hangs asks for no processor; the slot of the last APK build is the second one here)
two="$(env_set UW_SLOTS 2)"
rm -f "$T"/slots/[12].last
rm -rf "$T"/slots/[12]/Library/Bee/objects
echo 2 > "$T/slots/apk.last"
out="$(FAKE_MODE=hang FAKE_OBJECTS_SEEN="$T/objects.seen" UW_TIMEOUT=4 UW_ENV="$two" busy_apk)"
rc=$?
check "an APK build that hangs is stopped at its time limit" \
  bash -c '[ "$0" = 4 ] && grep -qE "timed out after [4-9]s with the processor \(([4-9]|1[0-5])s by the clock\)" <<< "$1"' "$rc" "$out"
check "  nothing of it is left" none_left 2
FAKE_OBJECTS_SEEN="$T/objects.seen" UW_ENV="$two" busy_apk > /dev/null
check "  and the next build goes on from what it had made" grep -qx "1.o" "$T/objects.seen"
FAKE_MODE=hang UW_TIMEOUT=600 bash "$UWRUN" apk "$T/wt" "$T/out/busy.apk" > /dev/null 2>&1 &
U=$!
for i in $(seq 1 80); do pgrep -f "$T/fake/unity-cli" > /dev/null && break; sleep 0.25; done
{ kill -KILL "$U"; wait "$U"; } 2> /dev/null
check "after SIGKILL of its uwrun nothing watches an APK build any more" unwatched
check "  and nothing of the build is left" none_left
# (the same with a watcher that is up only once its uwrun is gone: the start of its python3 takes a second here)
mkdir -p "$T/slow"
{ echo '#!/bin/bash'
  echo 'case "$*" in *uwrun-apk.used*) sleep 1 ;; esac'
  printf 'exec %q "$@"\n' "$(command -v python3)"; } > "$T/slow/python3"
chmod 755 "$T/slow/python3"
PATH="$T/slow:$PATH" FAKE_MODE=hang UW_TIMEOUT=600 bash "$UWRUN" apk "$T/wt" "$T/out/busy.apk" > /dev/null 2>&1 &
U=$!
for i in $(seq 1 80); do pgrep -f "$T/fake/unity-cli" > /dev/null && break; sleep 0.25; done
{ kill -KILL "$U"; wait "$U"; } 2> /dev/null
check "  nor when its uwrun is gone before the watcher is up" unwatched
check "  (nothing of that build is left either)" none_left

if [ "$FAILS" = 0 ]; then
  echo "test_uwrun: OK"
  exit 0
fi
echo "test_uwrun: $FAILS check(s) FAILED"
exit 1
