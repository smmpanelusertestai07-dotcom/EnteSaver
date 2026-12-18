#!/usr/bin/env bash
# The device lab (lane sp-mobile): changes one phone setting at a time on a real Android phone (or a cloud phone of
# this game) that has the Unity test APK installed, starts the game under it, takes screenshots, keeps the game's log
# lines, the crash buffer and Android's exit reasons, and puts every setting back as it was before the next step (and
# on Ctrl-C or any exit). What to look for in each step: WHAT_TO_LOOK_FOR.txt beside this script.
#
# Usage: settings_lab.sh <adb serial> [options]
#   -o <dir>        where the results go (default: a new folder from mktemp -d, printed at the end)
#   -p <package>    the game's package (default: com.lonewolf.arena.unity, the Unity test build)
#   -w <seconds>    how long the game runs before a screenshot (default 25)
#   -b <seconds>    how long the game stays in the background in the background steps (default 120)
#   -s <steps>      only these steps, comma-separated (default: every step but menu_idle); -l lists them
#   -L              also the long steps (menu_idle: about 7 minutes)
# The serial is the one `adb devices` lists. Nothing here needs root. A step Android does not offer on this phone
# (an older Android, a setting the maker removed) is SKIPPED and says what to do by hand.
#
# THE NETWORK: the airplane, Wi-Fi and data-saver steps take the phone off the internet and back; the test build
# reads the game server's status like any test build, and never writes to the live server (ServerConfig.LiveWrites is
# off in it). THE GAME'S OWN SETTINGS: the heat step lowers the game's GRAPHICS one level on purpose (the game does it
# when the phone is hot): set it back in the game's SETTINGS after the run.
set -u

SERIAL="${1:-}"
if [ -z "$SERIAL" ] || [ "${SERIAL#-}" != "$SERIAL" ]; then
  sed -n '2,20p' "$0" | sed 's/^# \{0,1\}//'
  exit 2
fi
shift
PKG=com.lonewolf.arena.unity
WAIT_S=25
BG_S=120
ONLY=""
LONG=no
OUT=""
LIST=no
while getopts "o:p:w:b:s:lL" opt; do
  case "$opt" in
    o) OUT="$OPTARG" ;;
    p) PKG="$OPTARG" ;;
    w) WAIT_S="$OPTARG" ;;
    b) BG_S="$OPTARG" ;;
    s) ONLY=",$OPTARG," ;;
    l) LIST=yes ;;
    L) LONG=yes ;;
    *) exit 2 ;;
  esac
done

STEPS=(baseline back_key background_resume doze battery_saver data_saver airplane wifi_off_on font_scale display_size
  dark_mode german_locale rotation mic_revoked background_restriction dont_keep_activities low_memory heat menu_idle)
if [ "$LIST" = yes ]; then
  printf '%s\n' "${STEPS[@]}"
  exit 0
fi

case "$WAIT_S$BG_S" in *[!0-9]*) echo "settings_lab: -w and -b take whole seconds" >&2; exit 2 ;; esac

if [ -z "$OUT" ]; then
  T="$(mktemp -d)" || exit 3
  OUT="${T:?}"
fi
mkdir -p "$OUT" || exit 3
SUMMARY="$OUT/summary.txt"

say() { echo "[settings_lab] $*"; }
A() { adb -s "$SERIAL" "$@"; }
# A shell command on the phone, its output without Android's carriage returns.
S() { adb -s "$SERIAL" shell "$@" 2> /dev/null | tr -d '\r'; }

[ "$(A get-state 2> /dev/null)" = "device" ] || { say "no phone '$SERIAL' (adb devices lists the serials)"; exit 3; }
S pm path "$PKG" | grep -q '^package:' || { say "$PKG is not installed on $SERIAL"; exit 3; }
SDK="$(S getprop ro.build.version.sdk)"
case "$SDK" in ''|*[!0-9]*) SDK=0 ;; esac
say "phone $SERIAL: Android SDK $SDK, $(S getprop ro.product.manufacturer) $(S getprop ro.product.model); game $PKG"
say "results: $OUT"
{
  echo "settings_lab: phone SDK $SDK, $(S getprop ro.product.model), package $PKG, wait ${WAIT_S}s, background ${BG_S}s"
  echo "game: $(S dumpsys package "$PKG" | grep -m1 'versionName=' | sed 's/^ *//')"
} > "$SUMMARY"

# ------------------------------------------------------------------ putting things back

# Every change pushes the command that undoes it; a step's end runs its own (newest first), and the exit runs what
# is left, so the phone is as it was however the run ends.
UNDO=()
undo_push() {
  local cmd
  printf -v cmd '%q ' "$@"
  UNDO+=("$cmd")
}
undo_to() {   # undo_to <count>: runs the undos above the first <count>
  local keep="$1" i
  for ((i = ${#UNDO[@]} - 1; i >= keep; i--)); do
    eval "${UNDO[$i]}" > /dev/null 2>&1 || say "could not undo: ${UNDO[$i]}"
    unset 'UNDO[i]'
  done
  UNDO=("${UNDO[@]}")
}
finish() {
  if [ "${#UNDO[@]}" -gt 0 ]; then
    say "putting the phone's settings back"
    undo_to 0
  fi
}
trap finish EXIT
trap 'exit 130' INT TERM

# A setting (namespace system, secure or global) to a value, and back to what it was (deleted when it was not set).
setting_put() {
  local ns="$1" key="$2" value="$3" was
  was="$(S settings get "$ns" "$key")"
  if [ "$was" = "null" ] || [ -z "$was" ]; then
    undo_push S settings delete "$ns" "$key"
  else
    undo_push S settings put "$ns" "$key" "$was"
  fi
  S settings put "$ns" "$key" "$value" > /dev/null
}

# ------------------------------------------------------------------ the game

pid_of() { S pidof "$PKG"; }
alive() { [ -n "$(pid_of)" ] && echo yes || echo no; }
start_game() {
  S monkey -p "$PKG" -c android.intent.category.LAUNCHER 1 > /dev/null
  sleep "$WAIT_S"
}
stop_game() { S am force-stop "$PKG" > /dev/null; sleep 2; }
home() { S input keyevent KEYCODE_HOME > /dev/null; sleep 2; }
# The game is the app in front (Android's resumed activity is one of the game's).
in_front() { S dumpsys activity activities | grep -m1 -E 'ResumedActivity' | grep -q "$PKG/" && echo yes || echo no; }
# Back to the front without a new start when it still runs (the launcher's intent brings the running task back).
come_back() { start_game; }

STEP=""
STEP_DIR=""
STEP_UNDO=0
STEP_NOTE=""
SHOTS=0
begin_step() {
  STEP="$1"
  STEP_DIR="$OUT/$(printf '%02d' "$2")_$1"
  mkdir -p "$STEP_DIR"
  STEP_UNDO=${#UNDO[@]}
  STEP_NOTE=""
  SHOTS=0
  say "== $STEP"
  stop_game
  A logcat -c > /dev/null 2>&1
  A logcat -b crash -c > /dev/null 2>&1
}
shot() {   # shot <name>
  SHOTS=$((SHOTS + 1))
  A exec-out screencap -p > "$STEP_DIR/$(printf '%d' "$SHOTS")_$1.png" 2> /dev/null
  say "  screenshot $1 (game running: $(alive))"
}
note() { STEP_NOTE="${STEP_NOTE:+$STEP_NOTE; }$*"; say "  $*"; }
# The game's lines (the Unity game logs "WolfArena: ..." and "[LoneWolf] ...", the phone lane "WolfArena: phone ..."),
# Unity's errors and exceptions, the crash buffer and Android's exit reasons, then the step's undos.
end_step() {
  A logcat -d -v time > "$STEP_DIR/logcat.txt" 2> /dev/null
  grep -E 'WolfArena|LoneWolf|\[Phone\]|E/Unity|Exception|FATAL|ANR in|Fatal signal' "$STEP_DIR/logcat.txt" \
    > "$STEP_DIR/game.txt" 2> /dev/null
  A logcat -d -b crash -v time > "$STEP_DIR/crash.txt" 2> /dev/null
  if [ "$SDK" -ge 30 ]; then
    S dumpsys activity exit-info "$PKG" | head -80 > "$STEP_DIR/exit-info.txt"
  fi
  local crashed=no errors
  grep -qE "Process: $PKG|>>> $PKG|Fatal signal.*$PKG" "$STEP_DIR/crash.txt" "$STEP_DIR/logcat.txt" 2> /dev/null && crashed=yes
  grep -q "ANR in $PKG" "$STEP_DIR/logcat.txt" 2> /dev/null && crashed="$crashed (ANR)"
  errors="$(grep -cE 'E/Unity|Exception' "$STEP_DIR/game.txt" 2> /dev/null)"
  undo_to "$STEP_UNDO"
  local line="$STEP: crash=$crashed alive=$(alive) unity-errors=${errors:-0}${STEP_NOTE:+ | $STEP_NOTE}"
  echo "$line" >> "$SUMMARY"
  say "  $line"
}
# For a change made while the game runs: the game must keep its process (no restart by Android).
same_process() {   # same_process <pid before>
  local now
  now="$(pid_of)"
  if [ -z "$1" ]; then
    note "the game was not running before the change"
  elif [ "$now" = "$1" ]; then
    note "same process after the change ($now)"
  else
    note "RESTARTED: process ${1} before, ${now:-none} after"
  fi
}

# ------------------------------------------------------------------ the steps

step_baseline() {
  start_game
  shot started
}

# Android back (the back key, or the back gesture: on Android 13 and later it reaches the app as its back callback,
# which Unity's predictive back support turns into the game's back key): at the first screen the game asks before
# quitting and stays in front; back again closes the question.
step_back_key() {
  local before
  start_game
  before="$(pid_of)"
  shot before
  S input keyevent KEYCODE_BACK > /dev/null
  sleep 3
  shot quit_question
  note "after one back: game in front: $(in_front)"
  S input keyevent KEYCODE_BACK > /dev/null
  sleep 3
  shot question_closed
  note "after a second back: game in front: $(in_front)"
  same_process "$before"
}

# Minutes in the background, then back (lifecycle: no double actions, timers right, sound back).
step_background_resume() {
  start_game
  shot before
  home
  sleep "$BG_S"
  come_back
  shot back
}

# Doze while in the background.
step_doze() {
  start_game
  home
  undo_push S dumpsys battery reset
  undo_push S dumpsys deviceidle unforce
  S dumpsys battery unplug > /dev/null
  if S dumpsys deviceidle force-idle | grep -qi 'forced in'; then
    note "phone forced into Doze"
  else
    note "Doze could not be forced on this phone"
  fi
  sleep 30
  S dumpsys deviceidle unforce > /dev/null
  S dumpsys battery reset > /dev/null
  come_back
  shot back
}

step_battery_saver() {
  undo_push S dumpsys battery reset
  S dumpsys battery unplug > /dev/null     # some phones refuse Battery Saver while charging
  setting_put global low_power 1
  if [ "$SDK" -ge 29 ]; then
    undo_push S cmd power set-mode 0
    S cmd power set-mode 1 > /dev/null
  fi
  note "battery saver: $(S settings get global low_power)"
  start_game
  shot saver_on
}

step_data_saver() {
  local was
  was="$(S cmd netpolicy get restrict-background)"
  if [ -z "$was" ]; then
    note "SKIPPED: no Data Saver command on this phone (turn it on by hand: Settings > Network > Data Saver)"
    return
  fi
  case "$was" in
    *enabled*) undo_push S cmd netpolicy set restrict-background true ;;
    *) undo_push S cmd netpolicy set restrict-background false ;;
  esac
  S cmd netpolicy set restrict-background true > /dev/null
  note "data saver: $(S cmd netpolicy get restrict-background)"
  start_game
  shot saver_on
}

airplane() {   # airplane on|off
  if [ "$SDK" -ge 30 ]; then
    S cmd connectivity airplane-mode "$([ "$1" = on ] && echo enable || echo disable)" > /dev/null
  else
    S settings put global airplane_mode_on "$([ "$1" = on ] && echo 1 || echo 0)" > /dev/null
    S am broadcast -a android.intent.action.AIRPLANE_MODE --ez state "$([ "$1" = on ] && echo true || echo false)" > /dev/null
  fi
}
step_airplane() {
  local was
  was="$(S settings get global airplane_mode_on)"
  if [ "$was" = "1" ]; then
    undo_push airplane on
  else
    undo_push airplane off
  fi
  start_game
  shot online
  airplane on
  sleep 15
  note "airplane mode: $(S settings get global airplane_mode_on)"
  if [ "$SDK" -lt 30 ]; then
    note "before Android 11 adb may only set the switch: the screenshot shows whether the phone went offline"
  fi
  shot airplane_on
  airplane off
  sleep 25
  shot back_online
}

step_wifi_off_on() {
  local was
  was="$(S settings get global wifi_on)"
  if [ "$was" = "0" ]; then
    undo_push S svc wifi disable
  else
    undo_push S svc wifi enable
  fi
  start_game
  shot wifi_on
  S svc wifi disable > /dev/null
  sleep 15
  shot wifi_off
  S svc wifi enable > /dev/null
  sleep 25
  shot wifi_back
}

step_font_scale() {
  local pid
  start_game
  pid="$(pid_of)"
  setting_put system font_scale 1.3
  sleep 8
  same_process "$pid"
  shot changed_while_running
  stop_game
  start_game
  shot started_with_it
}

step_display_size() {
  local pid physical over bigger
  physical="$(S wm density | sed -n 's/^Physical density: *//p')"
  over="$(S wm density | sed -n 's/^Override density: *//p')"
  case "$physical" in ''|*[!0-9]*) note "SKIPPED: wm density gave no number"; return ;; esac
  if [ -n "$over" ]; then
    undo_push S wm density "$over"
  else
    undo_push S wm density reset
  fi
  bigger=$(( (physical * 115 + 50) / 100 ))      # Settings' "Larger" display size is about 1.15x
  start_game
  pid="$(pid_of)"
  S wm density "$bigger" > /dev/null
  sleep 8
  note "density $physical -> $bigger"
  same_process "$pid"
  shot changed_while_running
  stop_game
  start_game
  shot started_with_it
}

step_dark_mode() {
  local pid was
  was="$(S cmd uimode night | sed -n 's/^Night mode: *//p')"
  if [ -z "$was" ]; then
    note "SKIPPED: no dark mode command on this phone (Android 10+: Settings > Display > Dark theme)"
    return
  fi
  undo_push S cmd uimode night "$was"
  start_game
  pid="$(pid_of)"
  if [ "$was" = "yes" ]; then
    S cmd uimode night no > /dev/null
  else
    S cmd uimode night yes > /dev/null
  fi
  sleep 8
  same_process "$pid"
  shot changed_while_running
}

step_german_locale() {
  local pid
  if [ "$SDK" -lt 33 ]; then
    note "SKIPPED: Android before 13 has no per-app language from adb (by hand: Settings > System > Languages > Deutsch, start the game, then back)"
    return
  fi
  undo_push S cmd locale set-app-locales "$PKG" --user current --locales "''"
  start_game
  pid="$(pid_of)"
  S cmd locale set-app-locales "$PKG" --user current --locales de-DE > /dev/null
  sleep 8
  note "app locales: $(S cmd locale get-app-locales "$PKG" --user current)"
  same_process "$pid"
  shot changed_while_running
  stop_game
  start_game
  shot started_with_it
}

# Both landscapes, with auto-rotate off (the game follows the phone's auto-rotate setting: userLandscape).
step_rotation() {
  local pid
  setting_put system accelerometer_rotation 0
  setting_put system user_rotation 1
  start_game
  pid="$(pid_of)"
  shot landscape
  S settings put system user_rotation 3 > /dev/null
  sleep 6
  same_process "$pid"
  shot landscape_other_way
  S settings put system user_rotation 0 > /dev/null
  sleep 6
  shot portrait_asked
}

step_mic_revoked() {
  local had
  had="$(S dumpsys package "$PKG" | grep -m1 'android.permission.RECORD_AUDIO: granted=' | sed 's/.*granted=\([a-z]*\).*/\1/')"
  if [ "$had" = "true" ]; then
    undo_push S pm grant "$PKG" android.permission.RECORD_AUDIO
  fi
  if [ "$SDK" -ge 30 ]; then
    undo_push S pm clear-permission-flags "$PKG" android.permission.RECORD_AUDIO user-set user-fixed
  fi
  S pm revoke "$PKG" android.permission.RECORD_AUDIO > /dev/null      # Android ends a running game for this
  if [ "$SDK" -ge 30 ]; then
    S pm set-permission-flags "$PKG" android.permission.RECORD_AUDIO user-set user-fixed > /dev/null   # "don't ask again"
  fi
  note "microphone was granted: ${had:-unknown}; now revoked (with don't-ask-again on Android 11+)"
  start_game
  shot mic_revoked
}

step_background_restriction() {
  local was bucket
  was="$(S cmd appops get "$PKG" RUN_ANY_IN_BACKGROUND | sed -n 's/^RUN_ANY_IN_BACKGROUND: *\([a-z]*\).*/\1/p')"
  undo_push S cmd appops set "$PKG" RUN_ANY_IN_BACKGROUND "${was:-default}"
  S cmd appops set "$PKG" RUN_ANY_IN_BACKGROUND ignore > /dev/null
  if [ "$SDK" -ge 30 ]; then
    bucket="$(S am get-standby-bucket "$PKG")"
    case "$bucket" in
      10) undo_push S am set-standby-bucket "$PKG" active ;;
      20) undo_push S am set-standby-bucket "$PKG" working_set ;;
      30) undo_push S am set-standby-bucket "$PKG" frequent ;;
      40) undo_push S am set-standby-bucket "$PKG" rare ;;
      45) undo_push S am set-standby-bucket "$PKG" restricted ;;
      *) note "standby bucket $bucket is not put back by name: check Settings > Apps > the game > Battery" ;;
    esac
    S am set-standby-bucket "$PKG" restricted > /dev/null
  fi
  note "background: $(S cmd appops get "$PKG" RUN_ANY_IN_BACKGROUND | head -1)"
  start_game
  shot started
  home
  sleep 60
  come_back
  shot back
}

step_dont_keep_activities() {
  setting_put global always_finish_activities 1
  start_game
  shot started
  home
  sleep 10
  come_back
  shot back
}

step_low_memory() {
  start_game
  S am send-trim-memory "$PKG" RUNNING_CRITICAL > /dev/null
  sleep 5
  S am send-trim-memory "$PKG" RUNNING_CRITICAL > /dev/null    # the second within 30 s frees nothing more
  sleep 3
  shot after_warnings
}

step_heat() {
  if [ "$SDK" -lt 29 ]; then
    note "SKIPPED: no thermal status before Android 10"
    return
  fi
  local said status
  undo_push S cmd thermalservice reset
  start_game
  # S's own status is tr's (its pipe), never the phone's: the override counts when the thermal service then says it
  # is at 3 (severe), whatever the command printed (nothing, or its help on a phone without it).
  said="$(S cmd thermalservice override-status 3 | tr '\n' ' ' | cut -c1-160)"
  status="$(S dumpsys thermalservice | sed -n 's/^[[:space:]]*Thermal Status:[[:space:]]*//p' | head -n 1)"
  if [ "$status" != "3" ]; then
    note "SKIPPED: this phone does not let adb set the thermal status (it said: ${said:-nothing}; thermal status: ${status:-not shown})"
    return
  fi
  note "thermal status set to 3 (severe) by adb"
  sleep 15
  note "the game's GRAPHICS is one level lower now: set it back in its SETTINGS"
  shot hot
}

# A menu left alone: the screen sleeps after the phone's own timeout once 5 minutes have passed without a touch.
step_menu_idle() {
  setting_put system screen_off_timeout 30000
  start_game
  shot menu
  sleep 360
  note "power after 6 minutes alone: $(S dumpsys power | grep -m1 -E 'mWakefulness=' | sed 's/^ *//')"
  S input keyevent KEYCODE_WAKEUP > /dev/null
  sleep 3
  shot woken
}

n=0
for step in "${STEPS[@]}"; do
  n=$((n + 1))
  if [ -n "$ONLY" ]; then
    case "$ONLY" in *",$step,"*) ;; *) continue ;; esac
  elif [ "$step" = menu_idle ] && [ "$LONG" != yes ]; then
    continue
  fi
  begin_step "$step" "$n"
  "step_$step"
  end_step
done
stop_game
say "done: $SUMMARY"
cat "$SUMMARY"
