#!/usr/bin/env bash
# uwrun - the Wolf Arena Unity slot tool. Every lane runs the Unity Editor through it, never directly.
#
#   uwrun compile <worktree>                          compile check: every assembly in the Editor, then the
#                                                     Android player scripts; errors and warnings as file:line
#   uwrun test <worktree> [editmode|playmode] [filter]  Unity Test Framework run: the counts and every failure
#   uwrun apk <worktree> <out.apk>                    Android APK (debug key) through the Unity CLI's build command
#   uwrun status                                      the slots, who holds them, the Unity Editors running
#   uwrun setup <worktree>                            core lane / integrator only: apply the project settings
#                                                     (WolfArena.EditorTools.ProjectSetup) and copy them back
#
# <worktree> is a git worktree of the repository (uwrun finds LoneWolfArena/Unity in it) or the Unity
# project folder itself. Relative paths are fine.
#
# HOW IT WORKS. A slot is a persistent Unity project folder ($UW_SLOT_DIR/<n>) with a warm Library. A run
# takes a free slot (flock; at most $UW_SLOTS at once) and waits while $UW_EDITORS_MAX Unity Editors
# already run on this machine (Unity Personal's licence limit; asset import workers do not count). It
# mirrors the worktree's Assets, Packages and ProjectSettings into the slot (rsync --delete), runs the
# Editor in batch mode (no graphics, Android as the build target) under a timeout, and prints the result.
# Unity writes a .meta for every new file: uwrun copies new .meta files back into the worktree (it never
# overwrites one) - commit them with the file. Packages/packages-lock.json too, when Unity changed it.
# Whatever happens (an error, a timeout, Ctrl-C, the caller killed), no Editor of the slot is left running.
# The whole Editor log stays in the slot: $UW_SLOT_DIR/<n>/Logs/uwrun-<command>.log (the path is printed).
# The Android build's Gradle runs with its own home (UW_GRADLE_HOME, default $UW_SLOT_DIR/gradle; its
# download cache is shared by the slots); the first build downloads Unity's Gradle dependencies (the
# Android Gradle plugin and AndroidX) from Google's Maven, the Gradle plugin portal and Maven Central.
#
# EXIT CODES (a script can trust them): 0 ok | 1 failed (compile errors, failing tests, the build failed)
#   2 usage | 3 setup problem (env.sh, the project or a tool missing) | 4 timed out | 5 no slot in time
# Times: UW_TIMEOUT (seconds; default compile 1200, test 2400, apk 3600, setup 1800), UW_WAIT_S (the wait
# for a slot, default 5400).
# Machine paths live only in env.sh (UW_ENV, which the launcher sets), never in this file.
set -uo pipefail

say() { printf 'uwrun: %s\n' "$*"; }
fail_setup() { say "$*" >&2; exit 3; }
usage() { sed -n '2,8p' "$0" | sed 's/^# \{0,1\}//'; exit 2; }

[ -n "${UW_ENV:-}" ] && [ -f "${UW_ENV}" ] || fail_setup "UW_ENV is not set to this machine's env.sh: run uwrun through its launcher (Tools/AGENTS.txt)"
# shellcheck disable=SC1090
. "$UW_ENV"
for v in UNITY_EDITOR UNITY_CLI UW_SLOT_DIR; do
  [ -n "${!v:-}" ] || fail_setup "$v is not set in $UW_ENV"
done
[ -x "$UNITY_EDITOR" ] || fail_setup "no Unity Editor at $UNITY_EDITOR"
command -v rsync > /dev/null || fail_setup "rsync is missing (apt-get install -y rsync)"
command -v flock > /dev/null || fail_setup "flock is missing (util-linux)"
SLOTS="${UW_SLOTS:-2}"
EDITORS_MAX="${UW_EDITORS_MAX:-3}"
WAIT_S="${UW_WAIT_S:-5400}"
export DO_NOT_TRACK=1 UNITY_NO_BANNER=1 UNITY_NON_INTERACTIVE=1

CMD="${1:-}"
[ $# -gt 0 ] && shift

# The Unity project in a worktree (or the project itself), as an absolute path.
find_project() {
  local p
  p="$(cd "${1:-}" 2> /dev/null && pwd -P)" || return 1
  if [ -f "$p/ProjectSettings/ProjectVersion.txt" ] && [ -d "$p/Assets" ]; then
    printf '%s\n' "$p"
  elif [ -f "$p/LoneWolfArena/Unity/ProjectSettings/ProjectVersion.txt" ]; then
    printf '%s\n' "$p/LoneWolfArena/Unity"
  else
    return 1
  fi
}

# Unity Editor processes on this machine (any project, any user); asset import workers are not Editors.
count_editors() {
  local n=0 pid args
  for pid in $(pgrep -x Unity 2> /dev/null); do
    args="$(tr '\0' ' ' < "/proc/$pid/cmdline" 2> /dev/null)" || continue
    case "$args" in *AssetImportWorker*) continue ;; esac
    n=$((n + 1))
  done
  printf '%s\n' "$n"
}

# Is an Editor of this slot running (its -projectPath is the slot)?
slot_editor_running() {
  local pid
  for pid in $(pgrep -x Unity 2> /dev/null); do
    tr '\0' ' ' < "/proc/$pid/cmdline" 2> /dev/null | grep -qE -- "$SLOT_DIR( |/|\$)" && return 0
  done
  return 1
}

# The processes that still work for the slot: the slot in their command line (the Editor, its workers and
# compilers), and the Gradle processes of its Android build (Unity passes our environment on to Gradle, so
# they carry UW_RUN_SLOT_DIR; their command lines do not name the slot).
slot_pids() {
  local dir="$1" p
  pgrep -f -- "$dir( |/|\$)" 2> /dev/null
  for p in $(pgrep -f -- "org\.gradle\." 2> /dev/null); do
    tr '\0' '\n' < "/proc/$p/environ" 2> /dev/null | grep -qxF -- "UW_RUN_SLOT_DIR=$dir" && printf '%s\n' "$p"
  done
  return 0
}

# Kills every process that still works for the slot.
sweep_slot() {
  local dir="$1" i pids
  pids="$(slot_pids "$dir" | grep -vxF "$$")"
  [ -n "$pids" ] || return 0
  for i in 1 2 3; do
    # shellcheck disable=SC2086
    kill -TERM $pids 2> /dev/null || true
    sleep 2
    pids="$(slot_pids "$dir" | grep -vxF "$$")"
    [ -n "$pids" ] || return 0
  done
  # shellcheck disable=SC2086
  kill -KILL $pids 2> /dev/null || true
}

SLOT=""
SLOT_DIR=""
RUN_PID=""
START_HELD=0
cleanup() {
  local rc=$?
  if [ -n "$RUN_PID" ] && kill -0 "$RUN_PID" 2> /dev/null; then
    kill -TERM -- "-$RUN_PID" 2> /dev/null || kill -TERM "$RUN_PID" 2> /dev/null || true
    sleep 3
    kill -KILL -- "-$RUN_PID" 2> /dev/null || true
  fi
  [ -n "$SLOT_DIR" ] && sweep_slot "$SLOT_DIR"
  [ -n "$SLOT" ] && rm -f "$UW_SLOT_DIR/$SLOT.owner"
  return $rc
}
trap cleanup EXIT
trap 'say "interrupted"; exit 130' INT TERM HUP

# Takes a free slot (SLOT, SLOT_DIR; its lock on fd 8) once the licence allows another Editor; holds the
# start lock (fd 9) until the Editor runs, so two runs never both take the last licence place.
acquire_slot() {
  mkdir -p "$UW_SLOT_DIR"
  local started said=0 i
  started=$(date +%s)
  while :; do
    for i in $(seq 1 "$SLOTS"); do
      exec 8> "$UW_SLOT_DIR/$i.lock"
      if flock -n 8; then
        exec 9> "$UW_SLOT_DIR/start.lock"
        until flock -w 5 9; do   # (in steps, so a signal to uwrun is handled while it waits)
          [ $(($(date +%s) - started)) -lt "$WAIT_S" ] || { say "no free slot within ${WAIT_S}s"; exit 5; }
        done
        if [ "$(count_editors)" -lt "$EDITORS_MAX" ]; then
          SLOT="$i"
          SLOT_DIR="$UW_SLOT_DIR/$i"
          START_HELD=1
          printf '%s %s %s %s\n' "$$" "$(date -u +%FT%TZ)" "$CMD" "$PROJECT" > "$UW_SLOT_DIR/$i.owner"
          return 0
        fi
        exec 9>&-
        exec 8>&-
        break
      fi
      exec 8>&-
    done
    if [ "$said" = 0 ]; then
      say "waiting for a Unity slot (all $SLOTS busy, or $EDITORS_MAX Editors running: Unity Personal's limit) ..."
      said=1
    fi
    if [ $(($(date +%s) - started)) -ge "$WAIT_S" ]; then
      say "no free slot within ${WAIT_S}s"
      exit 5
    fi
    sleep 5
  done
}

release_start_lock() {
  if [ "$START_HELD" = 1 ]; then
    exec 9>&-
    START_HELD=0
  fi
}

sync_in() {
  mkdir -p "$SLOT_DIR/Assets" "$SLOT_DIR/Packages" "$SLOT_DIR/ProjectSettings" "$SLOT_DIR/Logs"
  local part
  for part in Assets Packages ProjectSettings; do
    rsync -a --delete --exclude=/PackageManager.policy "$PROJECT/$part/" "$SLOT_DIR/$part/" || fail_setup "could not copy $part into slot $SLOT"
  done
  rm -f "$SLOT_DIR/Temp/UnityLockfile"
}

# New .meta files (Unity made one for a new file of the worktree) and a changed packages-lock.json go back.
copy_back() {
  local meta rel asset n=0
  while IFS= read -r -d '' meta; do
    rel="${meta#"$SLOT_DIR"/}"
    [ -e "$PROJECT/$rel" ] && continue
    asset="${rel%.meta}"
    [ -e "$PROJECT/$asset" ] || continue
    cp -p "$meta" "$PROJECT/$rel" && n=$((n + 1)) && say "new $rel (commit it with its file)"
  done < <(find "$SLOT_DIR/Assets" -name '*.meta' -print0 2> /dev/null)
  local lock="Packages/packages-lock.json"
  if [ -f "$SLOT_DIR/$lock" ] && ! cmp -s "$SLOT_DIR/$lock" "$PROJECT/$lock"; then
    cp -p "$SLOT_DIR/$lock" "$PROJECT/$lock" && say "updated $lock (commit it)"
  fi
  return 0
}

# Runs a command in its own process group under a timeout. Sets RC (124 = timed out). The command keeps
# the slot's lock (fd 8: no second Editor on this slot while it lives, even if uwrun is killed) but not
# the start lock (fd 9), which goes as soon as its Editor runs.
run_timed() {
  local limit="$1" out="$2"
  shift 2
  setsid "$@" > "$out" 2>&1 < /dev/null 9>&- &
  RUN_PID=$!
  local t=0 shown=0
  while kill -0 "$RUN_PID" 2> /dev/null; do
    if [ "$START_HELD" = 1 ] && { [ "$t" -ge 30 ] || slot_editor_running; }; then
      release_start_lock   # (the Editor counts now: the next run sees it)
    fi
    if [ "$t" -ge "$limit" ]; then
      say "timed out after ${limit}s: stopping the Editor"
      kill -TERM -- "-$RUN_PID" 2> /dev/null || true
      sleep 10
      kill -KILL -- "-$RUN_PID" 2> /dev/null || true
      wait "$RUN_PID" 2> /dev/null
      RUN_PID=""
      release_start_lock
      RC=124
      return
    fi
    if [ $((t - shown)) -ge 120 ]; then
      say "... ${t}s"
      shown=$t
    fi
    sleep 2
    t=$((t + 2))
  done
  wait "$RUN_PID"
  RC=$?
  RUN_PID=""
  release_start_lock
}

# The compiler's messages in a log, once each: errors from anywhere, warnings from our Assets only.
compiler_messages() {
  local log="$1"
  grep -aE '^[^ ].*\.cs\([0-9]+,[0-9]+\): (error|warning) [A-Z]+[0-9]+: ' "$log" 2> /dev/null \
    | grep -avE '^(Library|Packages)/.*: warning ' | awk '!seen[$0]++'
  grep -aE "(error|Error).*\.asmdef|Assembly has reference to non-existent assembly|\.asmdef.*(error|Error)|executeMethod (class|method) .* could not be found|Scripts have compiler errors|Aborting batchmode due to|No valid Unity Editor license|License is not active|licen[cs]e.*(error|fail)" "$log" 2> /dev/null \
    | grep -avE "^\s*$" | awk '!seen[$0]++' | head -40
}

editor() {
  # -buildTarget Android everywhere: one target per slot, so the Library never re-imports for another.
  run_timed "$1" "$2" "$UNITY_EDITOR" -batchmode -nographics -silent-crashes -projectPath "$SLOT_DIR" \
    -buildTarget Android -logFile "${@:3}"
}

prepare() {
  PROJECT="$(find_project "${1:-}")" || fail_setup "no Unity project in '${1:-}' (want a worktree with LoneWolfArena/Unity, or the project)"
  acquire_slot
  export UW_RUN_SLOT_DIR="$SLOT_DIR"
  cd / || exit 3   # (every path is absolute from here; uwrun never works inside a slot)
  sweep_slot "$SLOT_DIR"
  say "slot $SLOT: $PROJECT"
  sync_in
}

# Gradle (Unity's Android build) does not get JAVA_TOOL_OPTIONS from the Editor, so before each build the
# machine's proxy and trust store settings go from the environment into the Gradle home's gradle.properties
# (with no daemon: nothing stays behind). The Gradle home and its download cache are shared by the slots.
gradle_setup() {
  local home="${UW_GRADLE_HOME:-$UW_SLOT_DIR/gradle}" props o proxy
  local -a opts=()
  mkdir -p "$home" || fail_setup "cannot make $home"
  props="org.gradle.daemon=false"$'\n'
  read -r -a opts <<< "${JAVA_TOOL_OPTIONS:-}"
  for o in "${opts[@]}"; do
    case "$o" in
      -Dhttps.proxyHost=* | -Dhttps.proxyPort=* | -Dhttp.proxyHost=* | -Dhttp.proxyPort=* | -Dhttp.nonProxyHosts=* | \
        -Djavax.net.ssl.trustStore=* | -Djavax.net.ssl.trustStoreType=*)
        props+="systemProp.${o#-D}"$'\n' ;;
    esac
  done
  proxy="${HTTPS_PROXY:-${https_proxy:-}}"
  if [[ "$props" != *"systemProp.https.proxyHost="* ]] && [ -n "$proxy" ]; then
    proxy="${proxy#*://}"
    proxy="${proxy##*@}"
    proxy="${proxy%%/*}"
    props+="systemProp.https.proxyHost=${proxy%:*}"$'\n'"systemProp.https.proxyPort=${proxy##*:}"$'\n'
  fi
  printf '# Written by uwrun before each Android build, from the environment.\n%s' "$props" > "$home/gradle.properties.$$" \
    && mv -f "$home/gradle.properties.$$" "$home/gradle.properties" || fail_setup "cannot write $home/gradle.properties"
  export GRADLE_USER_HOME="$home"
}

case "$CMD" in
  compile)
    [ $# -eq 1 ] || usage
    prepare "$1"
    LOG="$SLOT_DIR/Logs/uwrun-compile.log"
    rm -f "$LOG"   # (a run that dies early never shows the last run's messages)
    started=$(date +%s)
    editor "${UW_TIMEOUT:-1200}" "$SLOT_DIR/Logs/uwrun-compile.out" "$LOG" -executeMethod WolfArena.EditorTools.BuildTools.CompileCheck
    copy_back
    msgs="$(compiler_messages "$LOG")"
    errors=$(grep -c ': error ' <<< "$msgs" || true)
    warnings=$(grep -c ': warning ' <<< "$msgs" || true)
    [ -n "$msgs" ] && printf '%s\n' "$msgs"
    grep -a "WOLFARENA player scripts" "$LOG" | tail -1
    secs=$(($(date +%s) - started))
    if [ "$RC" = 124 ]; then say "compile TIMED OUT (${secs}s); log: $LOG"; exit 4; fi
    if [ "$RC" = 0 ] && [ "$errors" = 0 ]; then
      say "compile OK: 0 errors, $warnings warnings in Assets (${secs}s); log: $LOG"
      exit 0
    fi
    say "compile FAILED: $errors errors, $warnings warnings, Editor exit $RC (${secs}s); log: $LOG"
    exit 1
    ;;
  test)
    [ $# -ge 1 ] && [ $# -le 3 ] || usage
    mode="$(tr 'A-Z' 'a-z' <<< "${2:-editmode}")"
    case "$mode" in editmode) platform=EditMode ;; playmode) platform=PlayMode ;; *) usage ;; esac
    prepare "$1"
    LOG="$SLOT_DIR/Logs/uwrun-test.log"
    rm -f "$LOG"
    XML="$SLOT_DIR/Logs/uwrun-test-results.xml"
    rm -f "$XML"
    extra=()
    [ -n "${3:-}" ] && extra=(-testFilter "$3")
    started=$(date +%s)
    editor "${UW_TIMEOUT:-2400}" "$SLOT_DIR/Logs/uwrun-test.out" "$LOG" -runTests -testPlatform "$platform" -testResults "$XML" "${extra[@]}"
    copy_back
    secs=$(($(date +%s) - started))
    if [ "$RC" = 124 ]; then say "test TIMED OUT (${secs}s); log: $LOG"; exit 4; fi
    if [ ! -s "$XML" ]; then
      compiler_messages "$LOG"
      say "test FAILED: no results (compile errors, or the run broke), Editor exit $RC (${secs}s); log: $LOG"
      exit 1
    fi
    python3 - "$XML" "$platform" "$secs" << 'PY'
import sys
import xml.etree.ElementTree as ET
path, platform, secs = sys.argv[1], sys.argv[2], sys.argv[3]
root = ET.parse(path).getroot()
a = root.attrib
total, passed, failed = a.get("total", "0"), a.get("passed", "0"), a.get("failed", "0")
skipped, inconclusive = a.get("skipped", "0"), a.get("inconclusive", "0")
for case in root.iter("test-case"):
    if case.get("result") == "Failed":
        print("FAILED " + case.get("fullname", "?"))
        msg = case.find("failure/message")
        if msg is not None and (msg.text or "").strip():
            print("  " + msg.text.strip().replace("\n", "\n  "))
        trace = case.find("failure/stack-trace")
        if trace is not None and (trace.text or "").strip():
            lines = [l for l in trace.text.strip().splitlines() if "/WolfArena/" in l or "Assets/" in l][:4]
            for l in lines:
                print("  " + l.strip())
print("uwrun: test %s %s: %s tests, %s passed, %s failed, %s skipped, %s inconclusive (%ss)"
      % (platform, "OK" if failed == "0" and int(total) > 0 else "FAILED", total, passed, failed, skipped, inconclusive, secs))
sys.exit(0 if failed == "0" and int(total) > 0 else 1)
PY
    rc=$?
    say "results: $XML; log: $LOG"
    exit $rc
    ;;
  apk)
    [ $# -eq 2 ] || usage
    out="$2"
    case "$out" in *.apk) ;; *) say "the output must end in .apk"; exit 2 ;; esac
    mkdir -p "$(dirname "$out")" || fail_setup "cannot make $(dirname "$out")"
    out="$(cd "$(dirname "$out")" && pwd -P)/$(basename "$out")"
    [ -x "$UNITY_CLI" ] || fail_setup "no Unity CLI at $UNITY_CLI"
    prepare "$1"
    gradle_setup
    LOG="$SLOT_DIR/Logs/uwrun-apk.log"
    rm -f "$LOG"
    built="$SLOT_DIR/Builds/WolfArena.apk"
    rm -f "$built"
    mkdir -p "$SLOT_DIR/Builds"
    started=$(date +%s)
    run_timed "${UW_TIMEOUT:-3600}" "$SLOT_DIR/Logs/uwrun-apk.out" "$UNITY_CLI" build "$SLOT_DIR" --target Android \
      --execute-method WolfArena.EditorTools.BuildTools.BuildApk --output "$built" --editor-path "$UNITY_EDITOR" \
      --log-file "$LOG" --no-tail --android-export-type apk --no-accelerator --args "-silent-crashes"
    copy_back
    secs=$(($(date +%s) - started))
    compiler_messages "$LOG" | grep -a ': error ' || true
    grep -aE "WOLFARENA (settings|apk)" "$LOG" | tail -5
    if [ "$RC" = 124 ]; then say "apk TIMED OUT (${secs}s); log: $LOG"; exit 4; fi
    if [ "$RC" != 0 ] || [ ! -s "$built" ]; then
      grep -aE "^(Error|BuildFailedException|.*Exception:|FAILURE:|> |\* What went wrong)" "$LOG" | awk '!seen[$0]++' | head -20
      say "apk FAILED: exit $RC (${secs}s); log: $LOG"
      exit 1
    fi
    cp -p "$built" "$out" || fail_setup "could not write $out"
    say "apk OK: $out ($(stat -c %s "$out") bytes, ${secs}s); log: $LOG"
    exit 0
    ;;
  setup)
    [ $# -eq 1 ] || usage
    prepare "$1"
    LOG="$SLOT_DIR/Logs/uwrun-setup.log"
    rm -f "$LOG"
    started=$(date +%s)
    editor "${UW_TIMEOUT:-1800}" "$SLOT_DIR/Logs/uwrun-setup.out" "$LOG" -executeMethod WolfArena.EditorTools.BuildTools.Setup
    msgs="$(compiler_messages "$LOG")"
    [ -n "$msgs" ] && printf '%s\n' "$msgs"
    grep -aE "WOLFARENA setup" "$LOG" | tail -20
    if [ "$RC" != 0 ]; then say "setup FAILED: exit $RC; log: $LOG"; exit 1; fi
    # The settings Unity wrote, and every asset it made, go back into the worktree.
    rsync -a "$SLOT_DIR/ProjectSettings/" "$PROJECT/ProjectSettings/"
    rsync -a "$SLOT_DIR/Assets/" "$PROJECT/Assets/"
    cp -p "$SLOT_DIR/Packages/packages-lock.json" "$PROJECT/Packages/" 2> /dev/null || true
    say "setup OK ($(($(date +%s) - started))s): ProjectSettings, new assets and packages-lock.json copied back; review git status"
    exit 0
    ;;
  status)
    mkdir -p "$UW_SLOT_DIR"
    say "Unity Editors running: $(count_editors) (licence limit $EDITORS_MAX); slots: $SLOTS"
    for i in $(seq 1 "$SLOTS"); do
      if [ -f "$UW_SLOT_DIR/$i.lock" ] && ! flock -n "$UW_SLOT_DIR/$i.lock" true 2> /dev/null; then
        say "slot $i: busy - $(cat "$UW_SLOT_DIR/$i.owner" 2> /dev/null || echo '?')"
      else
        say "slot $i: free$([ -d "$UW_SLOT_DIR/$i/Library" ] && echo ' (warm Library)')"
      fi
    done
    exit 0
    ;;
  -h | --help | help | "") usage ;;
  *) say "unknown command: $CMD"; usage ;;
esac
