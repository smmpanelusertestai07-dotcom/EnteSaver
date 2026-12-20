#!/usr/bin/env bash
# Installs the APK on a running Android emulator, takes the emulator offline (the APK would talk
# to the live server), launches the game (intro sting, boot screen), passes the first-run guest
# login (PLAY AS GUEST, then CONFIRM on the profile setup), presses START, plays a few seconds
# (hold FIRE, move, look) and collects screenshots + logcat.
# The game logs one-time "[LoneWolf] ..." markers, which are checked at the end.
# Usage: emulator_test.sh <apk> <out_dir>
set -u
APK="$1"; OUT="$2"; PKG=com.lonewolf.arena
mkdir -p "$OUT"
log() { echo "[emu-test] $*"; }
alive() { adb shell pidof "$PKG" >/dev/null 2>&1 && echo yes || echo no; }
shot() { adb exec-out screencap -p > "$OUT/$1.png"; log "screenshot $1 alive=$(alive)"; }
has_mark() { adb logcat -d -s godot:I 2>/dev/null | grep -q "\[LoneWolf\] $1"; }
# The game logs "[LoneWolf] ui <name> <x> <y>" (screen pixels) for the controls this test
# presses; ui_pos <name> <fallback x> <fallback y> prints the logged position or the fallback.
ui_pos() {
  local line
  line=$(adb logcat -d -s godot:I 2>/dev/null | grep -o "\[LoneWolf\] ui $1 [0-9]* [0-9]*" | tail -1)
  if [ -n "$line" ]; then echo "$line" | awk '{print $4, $5}'; else echo "$2 $3"; fi
}
wait_mark() { # wait_mark <text> <seconds>
  local i
  for ((i = 0; i < $2; i += 2)); do has_mark "$1" && { log "marker '$1' after ${i}s"; return 0; }; sleep 2; done
  log "marker '$1' NOT seen after $2s"; return 1
}

# The slow software emulator makes system apps (launcher, Play services) stall; their "isn't
# responding" dialogs would cover the game and swallow the taps. Hide such dialogs.
adb shell settings put global hide_error_dialogs 1
close_dialogs() { adb shell am broadcast -a android.intent.action.CLOSE_SYSTEM_DIALOGS >/dev/null 2>&1; }
close_dialogs
# A normal install (not an incremental one, which streams the APK lazily).
adb install --no-incremental -r -g "$APK" || { log "INSTALL FAILED"; exit 1; }
adb shell settings put system screen_off_timeout 1800000
adb shell svc power stayon true
# The emulator renders in software (SwiftShader): at the pixel_6's 2400x1080 the game runs at
# 1-2 FPS and a 10 s prep takes minutes. A 1280x720 display cuts the pixels about 3x.
adb shell wm size 720x1280
adb shell wm density 280
# Skip the one-time "Viewing full screen" immersive-mode hint, which covers the game.
adb shell settings put secure immersive_mode_confirmations confirmed
# Offline from here on. The APK is a release build, which always talks to the live game server and
# relay (LW_SERVER_URL / LW_MQTT_URL count only outside a release build), and no check may do that
# (tools/qa/run_checks.sh). Nothing played here needs the network. Online, each run made a new live
# account (one of the private test's places), whose WELCOME BONUS popup (SERVER IS FULL once the
# places are taken) covered the lobby and took every START tap. The test never closes a popup for
# the game: one over the offline lobby fails it.
net_state() { adb shell dumpsys connectivity 2>/dev/null | grep -m1 "Active default network:" | tr -d '\r'; }
adb shell cmd connectivity airplane-mode enable >/dev/null 2>&1
adb shell svc wifi disable >/dev/null 2>&1
adb shell svc data disable >/dev/null 2>&1
for ((i = 0; i < 90; i += 3)); do net_state | grep -q "network: none" && break; sleep 3; done
log "$(net_state) (airplane mode: $(adb shell cmd connectivity airplane-mode 2>/dev/null | tr -d '\r'))"
net_state | grep -q "network: none" || { log "THE EMULATOR IS STILL ONLINE: the game would talk to the live server"
  adb logcat -d > "$OUT/logcat.txt"; exit 5; }
# Android is still settling a fresh install for a moment (its broadcasts, the resource overlays).
# A game started in that moment can have its screen recreated by Android before the engine has
# started, and the engine then closes the app: seen on a just-booted emulator, where the screen was
# recreated 3 s after the launch and the test waited for a login that could not come. Wait until
# the system has handed out the install's broadcasts before launching.
timeout 120 adb shell am wait-for-broadcast-idle >/dev/null 2>&1 \
  || log "the system did not report its broadcasts idle within 120 s: launching anyway"
sleep 3
adb logcat -c
launch() { adb shell monkey -p "$PKG" -c android.intent.category.LAUNCHER 1 >/dev/null 2>&1; }
launch
# After the intro sting and the boot screen a fresh install opens the guest login; a player who
# passed it before goes straight to the lobby.
first=""
relaunched=no
for ((i = 0; i < 150; i += 2)); do
  if has_mark "login ready"; then first=login; break; fi
  if has_mark "lobby ready"; then first=lobby; break; fi
  # Gone without reaching a screen: a crash fails here; a close by the engine (the case above) gets
  # one more launch, and the log says so.
  if [ "$i" -ge 10 ] && [ "$relaunched" = no ] && [ "$(alive)" = no ]; then
    if adb logcat -d 2>/dev/null | grep -qE "Process: com\.lonewolf\.arena|>>> com\.lonewolf\.arena|Fatal signal .*lonewolf\.arena"; then
      log "CRASH AT START"; break
    fi
    log "the game is not running ${i}s after the launch and did not crash: launching it again"
    relaunched=yes
    launch
  fi
  sleep 2
done
log "first screen: ${first:-none} after ${i}s (launched again: $relaunched)"
sleep 8
shot 01_start
read -r W H < <(python3 -c "import struct;d=open('$OUT/01_start.png','rb').read(24);print(*struct.unpack('>II',d[16:24]))")
log "screen ${W}x${H}"
# Godot stretch: the virtual canvas is 720 px tall and its width expands to the aspect ratio.
S=$(python3 -c "print($H/720.0)")
VW=$(python3 -c "print($W/($H/720.0))")
px() { python3 -c "print(int(round($1)))"; }
# A text field with the focus may have the on-screen keyboard up: BACK closes only the keyboard.
keyboard_away() {
  if adb shell dumpsys input_method 2>/dev/null | grep -q "mInputShown=true"; then
    log "keyboard shown: closing it"
    adb shell input keyevent KEYCODE_BACK
    sleep 2
  fi
}
if [ "$first" = login ]; then
  # PLAY AS GUEST: bottom centre, 150 px above the bottom edge.
  read -r GX GY < <(ui_pos guest "$(px "$VW*0.5*$S")" "$(px "570*$S")")
  for try in 1 2 3; do
    log "tap PLAY AS GUEST at $GX,$GY"
    adb shell input tap "$GX" "$GY"
    wait_mark "profile setup" 60 && break
  done
  sleep 3
  keyboard_away
  shot 01b_profile
  # CONFIRM keeps the offered name, picture and name card: bottom right of the centred box
  # (1176 px plus a 32..110 px gap wide), 72 px above the bottom edge.
  GAP=$(python3 -c "print(min(110, max(32, $VW - 1256)))")
  read -r CX CY < <(ui_pos confirm "$(px "($VW*0.5+(1176+$GAP)*0.5-170)*$S")" "$(px "648*$S")")
  for try in 1 2 3; do
    log "tap CONFIRM at $CX,$CY"
    adb shell input tap "$CX" "$CY"
    wait_mark "profile created" 40 && break
    keyboard_away
  done
  wait_mark "lobby ready" 120
  sleep 8
fi
shot 01_lobby
# Builds before the guest login asked for a name in the lobby on a fresh install: keep the
# offered one (OK) so START is free (the profile setup sets the name, so this does not come).
if ! has_mark "profile created" && wait_mark "name prompt" 40; then
  sleep 3
  if adb shell dumpsys input_method 2>/dev/null | grep -q "mInputShown=true"; then
    log "keyboard shown for the name field"
    adb shell input keyevent KEYCODE_BACK
    sleep 2
  fi
  shot 01b_name_prompt
  read -r NX NY < <(ui_pos name_ok "$(px "($VW*0.5+235)*$S")" "$(px "200*$S")")
  log "tap name OK at $NX,$NY"
  adb shell input tap "$NX" "$NY"
  sleep 3
fi
# START: bottom-right anchored, spans VW-342..VW-12 x 630..708 => centre (VW-177, 669).
read -r SX SY < <(ui_pos start "$(px "($VW-177)*$S")" "$(px "669*$S")")
log "tap START at $SX,$SY"
# Software rendering makes frames slow; tap again if the match did not begin loading.
# The focus now: "dumpsys window displays" is the live state. A plain "dumpsys window" starts with
# the state saved at the last ANR (kept 2 h), whose mCurrentFocus a grep finds first: after a slow
# boot it named the launcher while the game had the focus all along.
focus() { adb shell dumpsys window displays 2>/dev/null | grep -m1 mCurrentFocus | tr -s ' '; }
for try in 1 2 3; do
  # Bring the game back to the front if something else holds the focus.
  focus | grep -q "$PKG" || { log "focus elsewhere:$(focus)"; close_dialogs
    adb shell monkey -p "$PKG" -c android.intent.category.LAUNCHER 1 >/dev/null 2>&1; sleep 5; }
  adb shell input tap "$SX" "$SY"
  wait_mark "prep started" 60 && break
  log "START tap $try not taken; focus:$(focus); $(net_state); display: $(adb shell wm size | tr '\n' ' ')"
done
shot 02_countdown
# Game time runs slower than real time at a few FPS (physics catches up 6 steps per frame).
wait_mark "match started" 420
sleep 2
shot 03_fight_start
# Hold FIRE (right fire button), then push the joystick forward, then drag to look.
read -r FX FY < <(ui_pos fire "$(px "0.845*$VW*$S")" "$(px "0.63*720*$S")")
log "hold FIRE at $FX,$FY"
adb shell input swipe "$FX" "$FY" "$FX" "$FY" 3000
shot 04_after_fire
# Android back during the fight opens the pause menu; a second back closes it again.
adb shell input keyevent KEYCODE_BACK
wait_mark "pause opened" 60 && shot 04b_paused
adb shell input keyevent KEYCODE_BACK
wait_mark "pause closed" 60
read -r JX JY < <(ui_pos joystick "$(px "0.15*$VW*$S")" "$(px "0.71*720*$S")")
JY2=$(( JY - $(px "0.16*720*$S") ))
adb shell input swipe "$JX" "$JY" "$JX" "$JY2" 3000
shot 05_after_move
LX=$(px "0.62*$VW*$S"); LY=$(px "0.4*720*$S"); LX2=$(px "0.74*$VW*$S")
adb shell input swipe "$LX" "$LY" "$LX2" "$LY" 700
sleep 2
shot 06_look
sleep 25
shot 07_later
# A system font size change must not close the game: Android recreates a screen for a change it
# does not list as handled, and the engine closes the app then (tools/apk_config_changes.py).
pid_before="$(adb shell pidof "$PKG" 2>/dev/null | tr -d '\r')"
adb shell settings put system font_scale 1.15
sleep 10
pid_after="$(adb shell pidof "$PKG" 2>/dev/null | tr -d '\r')"
adb shell settings put system font_scale 1.0
sleep 4
log "font size change: game pid ${pid_before:-none} -> ${pid_after:-gone}"
font_ok=yes
[ -n "$pid_before" ] && [ "$pid_after" = "$pid_before" ] || font_ok=no
log "alive after test=$(alive)"
adb logcat -d > "$OUT/logcat.txt"
grep -o "\[LoneWolf\].*" "$OUT/logcat.txt" > "$OUT/markers.txt" || true
grep -E "FATAL EXCEPTION|SIGSEGV|SIGABRT|Abort message" "$OUT/logcat.txt" > "$OUT/crashes.txt" || true
log "script errors:"; grep -E "SCRIPT ERROR|Parse Error|Invalid call|Invalid access" "$OUT/logcat.txt" | head -40 || true
grep -iE " godot " "$OUT/logcat.txt" | grep -iE "error|script|OpenGL API" | head -200 > "$OUT/godot_errors.txt" || true
log "markers:"; cat "$OUT/markers.txt"
log "crash lines: $(wc -l < "$OUT/crashes.txt")  godot error lines: $(wc -l < "$OUT/godot_errors.txt")"
status=0
for m in "intro done" "lobby ready" "match started" "player fired" "player moved" "signature ok" "pause opened" "pause closed"; do
  grep -q "\] $m" "$OUT/markers.txt" || { log "MISSING marker: $m"; status=3; }
done
if grep -q "\] login ready" "$OUT/markers.txt" && ! grep -q "\] profile created" "$OUT/markers.txt"; then
  log "MISSING marker: profile created (the guest login was shown but not passed)"; status=3
fi
if [ "$font_ok" != yes ]; then log "THE GAME CLOSED ON A SYSTEM FONT SIZE CHANGE"; status=4; fi
if [ "$(alive)" != "yes" ]; then log "GAME NOT RUNNING AT END"; status=2; fi
# A script error anywhere fails the run, as in tools/qa/run_checks.sh, even when every marker came.
grep -E "SCRIPT ERROR|Parse Error" "$OUT/logcat.txt" > "$OUT/script_errors.txt" || true
if [ -s "$OUT/script_errors.txt" ]; then log "SCRIPT ERRORS: $(wc -l < "$OUT/script_errors.txt") (script_errors.txt)"; status=6; fi
exit $status
