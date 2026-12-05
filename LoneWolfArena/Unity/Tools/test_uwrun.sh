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
#    always works.
# Exit code 0: all passed; 1: a check failed (each printed).
set -uo pipefail
HERE="$(cd "$(dirname "$0")" && pwd -P)"
UWRUN="$HERE/uwrun.sh"
T="$(mktemp -d)"
FAILS=0
cleanup() {
  # (whatever a failed check left running)
  for f in $(grep -lzxF -- "UW_RUN_SLOT_DIR=$T/slots/1" /proc/[0-9]*/environ 2> /dev/null); do
    p="${f#/proc/}"
    kill -KILL "${p%/environ}" 2> /dev/null
  done
  [ -n "${DECOY:-}" ] && kill -KILL "$DECOY" 2> /dev/null
  [ -n "${HOLDER:-}" ] && kill -KILL "$HOLDER" 2> /dev/null
  rm -rf "$T"
}
trap cleanup EXIT
ok() { printf 'test_uwrun: ok   %s\n' "$*"; }
bad() { printf 'test_uwrun: FAIL %s\n' "$*"; FAILS=$((FAILS + 1)); }
check() { local what="$1"; shift; if "$@"; then ok "$what"; else bad "$what"; fi; }

# What still runs for the test slot (its run's processes carry UW_RUN_SLOT_DIR).
left() { grep -lzxF -- "UW_RUN_SLOT_DIR=$T/slots/1" /proc/[0-9]*/environ 2> /dev/null | grep -c . ; }
none_left() { local i; for i in $(seq 1 60); do [ "$(left)" = 0 ] && return 0; sleep 0.25; done; return 1; }
lock_free() { local i; for i in $(seq 1 12); do flock -n "$T/slots/1.lock" true && return 0; sleep 0.25; done; return 1; }
editor_runs() { pgrep -f "$T/fake/Unity" > /dev/null; }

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
EOF
# The Editor stand-in (/bin/bash, so its process name is "Unity" as the real one's): FAKE_MODE ok (writes a
# log line naming a file in the slot, and test results with a failure), hang (never ends) or spawn (leaves
# a process in a new session behind, as a Gradle daemon would).
cat > "$T/fake/Unity" << 'EOF'
#!/bin/bash
log="" proj="" results=""
while [ $# -gt 0 ]; do
  case "$1" in -logFile) log="$2"; shift ;; -projectPath) proj="$2"; shift ;; -testResults) results="$2"; shift ;; esac
  shift
done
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
case "${FAKE_MODE:-ok}" in
  hang) while :; do sleep 1; done ;;
  spawn) setsid sleep 301 < /dev/null > /dev/null 2>&1 & ;;
esac
exit 0
EOF
# The Unity CLI stand-in: `build <project> ... --output <apk> --log-file <log>`; FAKE_MODE leak also writes
# Bee's input data with a keystore password, as Unity does for a build signed with a custom keystore.
cat > "$T/fake/unity-cli" << 'EOF'
#!/bin/bash
proj="$2" out="" log=""
while [ $# -gt 0 ]; do
  case "$1" in --output) out="$2"; shift ;; --log-file) log="$2"; shift ;; esac
  shift
done
echo "WOLFARENA apk Succeeded: $out" >> "$log"
mkdir -p "$proj/Library/Bee"
if [ "${FAKE_MODE:-ok}" = leak ]; then
  echo '{"GradleProjectCreateInfo":{"UseCustomKeystore":true,"KeystorePassword":"not-a-real-one"}}' > "$proj/Library/Bee/Player1-inputdata.json"
else
  echo '{"GradleProjectCreateInfo":{"UseCustomKeystore":false,"KeystorePassword":""}}' > "$proj/Library/Bee/Player1-inputdata.json"
fi
echo "apk" > "$out"
exit 0
EOF
chmod 755 "$T/fake/Unity" "$T/fake/unity-cli"
export UW_ENV="$T/env.sh"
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
out="$(bash "$UWRUN" apk "$T/wt" "$T/out/ok.apk" 2>&1)"
check "a clean build delivers its APK" test -s "$T/out/ok.apk"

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

if [ "$FAILS" = 0 ]; then
  echo "test_uwrun: OK"
  exit 0
fi
echo "test_uwrun: $FAILS check(s) FAILED"
exit 1
