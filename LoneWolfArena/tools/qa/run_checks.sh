#!/usr/bin/env bash
# Every automated check of Lone Wolf Arena, the same set CI runs. Run from anywhere:
#   tools/qa/run_checks.sh            all 44 steps below (about 43 minutes in CI's android job)
#   tools/qa/run_checks.sh quick      the first 10 only: textures, aim_lab_report, manifest, release, cloudphone,
#                                     workflow, import, compile, warnings, unit (a few minutes)
#   LW_CHECKS="cloud room" tools/qa/run_checks.sh    only the steps named (any of the names below)
# Steps (each fails the run on its own):
#   textures               the 3D textures keep their phone import settings (texture_import.py)
#   aim_lab_report         the aim lab's report gives each time to kill with its kills out of the
#                          tries (tools/qa/aim_lab_report.py's doctest examples)
#   manifest               the Android build's manifest checks (tools/qa/check_manifest.py: permissions
#                          only from tools/permissions.txt, not debuggable, no backup, the backup rules)
#                          on sample aapt2 dumps, the presets' permissions, and tools/apk_backup_rules.py's
#                          rule files; with the engine's APK template and aapt2 at hand (CI has both) the
#                          template patched as an export is, read back by aapt2
#   release                what must stop a release build (tools/build_apk.sh, tools/save_secret.sh,
#                          tools/version_codes.txt, tools/qa/check_libs.py for 16 KB pages): the
#                          real scripts with stand-ins for godot, the key and the Android tools; the
#                          three lists of the versions that went out are the same (tools/qa/release_codes.py),
#                          and so are the release's package and certificate wherever they stand
#                          (tools/qa/release_identity.py)
#   cloudphone             the rented phones' tool (tools/qa/cloudphone/vsphone.py), without a phone or a key:
#                          what its `sh` refuses and what it lets through, and that its `install` ends well
#                          only when the phone has the new APK (tools/qa/test_vsphone.py)
#   workflow               the repository's workflow for this game (tools/qa/test_workflow.py): downloads
#                          checked, actions pinned, nothing private in a cache, each job for its changes
#   import                 the project imports (godot --import; once more when a fresh checkout's first
#                          import fails before the class cache exists)
#   compile                every script compiles with the autoloads present (tests/check.tscn)
#   warnings               the same load with the debugger on (-d) reports no GDScript warning
#   unit                   unit tests (tests/run_tests.tscn): damage/TTK, spread, weapon state, HUD layout,
#                          guard, signer list parsing, settings clamping, results honours
#   harness                the harness of every tests/<name>.gd step below (scripts/autotest.gd) on
#                          tests/autotest_fixture.gd: a run that a SCRIPT ERROR stops before its end
#                          exits 101, one whose helper stops exits 1, each with its FAIL lines; a
#                          push_error() alone fails nothing
#   sim                    (--autotest=sim) a full headless match (scripted player vs bot) ends with results
#   aim                    (--autotest=aim) aim assist: pull, head stop, tracking with vs without, red crosshair
#   head_share             (tests/head_share_check.gd) the head's hit zone fits the mesh's head; no drag = body,
#                          a flick = a drag headshot (every gun); no lasting head lock; the bots' share of hits
#                          on the head
#   aim_lab_repeat         (tests/aim_lab.gd, LW_LAB_REPEAT; the measuring tool's own check) every cell played
#                          again after the others meets the same presses: the smg at 13 m, standing and
#                          strafing, the assist on and off
#   login                  (tests/login_check.gd) guest login, first profile setup, the Privacy Notice true to
#                          cloud.gd
#   profile                (tests/shots_profile.gd) PROFILE and other players' cards with real taps and swipes:
#                          CAREER, HISTORY (a row opens the opponent's card), BLOCKED (UNBLOCK, BLOCK asked
#                          first, kept by name, follows changes), lists that scroll from any row,
#                          56 px touch targets, a challenge that waits behind an open question
#                          and is declined by back (headless: every check, no pictures)
#   restore                (tests/shots_restore.gd) the progress back after a reinstall, as a player sees it
#                          (a fake server): the guest note, WELCOME BACK with its card (a new ID), the lobby's
#                          toast once, ACCOUNT, DELETE MY DATA with the server out of reach
#   anim                   (tests/anim_check.gd) every clip merged, toe fix, swap timing, flinch limit, grenade
#                          release
#   bot                    (tests/bot_check.gd) grenade arc accuracy, the bot survives the closing zone
#   collide                (tests/collide_check.gd) bodies never end up inside the map, a prop or each other
#                          (under 1 cm), never through: lying down, crouching, standing up (stand, prone,
#                          stand), jumping and sliding along next to a wall, a corner, a doorway, stairs, a
#                          crate and a shelf; on and next to another fighter; knocked down at a wall and in a
#                          tight corner (it falls out of it, never through); the player walking and
#                          crawling into the dummy, a bot and the other phone's fighter, which comes
#                          into it too (a light push); bots into each other; a TRAINING SQUAD on its own
#   soak                   (tests/flow_soak.gd) several matches in one process: no leaks, corpses stay on the
#                          floor
#   rounds                 (tests/rounds_check.gd) a match over rounds: resets, alternating gun pick, the final
#                          result, HISTORY and CAREER after it; a match left with QUIT MATCH is LEFT
#   guard                  (tests/guard_check.gd) a detection made before a match voids it
#   lan                    (tests/lan_check.gd) PLAY WITHOUT INTERNET with two copies of the game (LW_NET_ROLE
#                          host / guest, each with its own user data) through the lobby's tab: HOST shows a
#                          code and its #TAG, JOIN finds the host, a wrong code is refused, the right
#                          one asks the host's player (the guest's name and #TAG, kept past the
#                          pairing wait), ACCEPT; two rounds (end-to-end encrypted on the local
#                          network), the local ping, lethal hits, the result on both and HISTORY
#                          marked local
#   lan_accept             the same two copies: the host's player says NO, the guest is told so
#                          and no match starts
#   lan_proto              the same two copies, the host of another protocol (LW_LAN_PROTO=99, as
#                          another version of the game): the guest lists it as UPDATE NEEDED and
#                          cannot join it, the host tells its player another version is looking
#   lan_paid               (tests/lan_paid_check.gd) the paid guard (G1, LW_PAID_PROBE=1) on lan's two copies
#                          (the host's player accepts), the game's server a recorder on both
#                          copies: first the lobby refuses a match against the bot and HOST / JOIN while
#                          a paid challenge holds the phone, saying why; then the same LAN match with a
#                          paid challenge whose START went and whose match never started held to the end:
#                          no /beat, no /result, no prize banner, no outcome line
#   cloud                  (tests/cloud_check.gd) online 1 vs 1 with two copies of the game (LW_NET_ROLE host /
#                          guest) through tests/mqtt_mock.gd: find, challenge, accept, two rounds
#                          (end-to-end encrypted), a flood of walls and frags held to one round's
#                          items, back closing the online pause menu, the opponent's footprints,
#                          lethal hits and the result on both, which each one's HISTORY keeps
#                          with the other's id; the direct UDP path (LW_DIRECT=local: loopback,
#                          no STUN) comes up, carries the state, and falls back to the relay when
#                          the guest's UDP is blocked mid-match
#   room                   (tests/room_check.gd) friends (request, accept) and a custom room (password, rules,
#                          host START) online; both back in the room after its match; a player who quits the
#                          room's next match waits for its host on its results (45 s) and is let back in
#   paid_room              (tests/paid_room_check.gd) the paid guard's bind end to end (G1): a PAID CUSTOM room
#                          between two copies, the game's server a fake on each (no coin is real): CREATE PAID,
#                          the player's JOIN and its fee, the host's START; the match is the challenge's on
#                          both (bound in the lobby), each sends /beat, exactly one /result (the host's real
#                          side won: the sides the host's /start roster gives) and shows the prize banner and
#                          the outcome line; the room's rules (its one gun, its one round) reach both matches
#   paid_duo               the same with a DUO room (LW_PAID_SIZE=2: its all-human match, the room's two
#                          players, one a side)
#   room_full              (tests/room_full_check.gd) THREE copies: a full SOLO room says ROOM IS FULL to a third
#                          player; the host's KICK puts the guest out (not let in again when it asks once
#                          more); the third takes the place
#   voice                  (tests/voice_check.gd) voice between two copies (a generated tone for the microphone,
#                          LW_VOICE_TONE=1): the 1 vs 1, a custom room's group and its DUO match; GROUP never
#                          reaches an enemy; with LW_DIRECT=local the 1 vs 1's voice goes over the direct path
#                          while it is up, the relay once it is cut
#   quick                  (tests/quick_check.gd) QUICK MATCH: a lone search never pairs with itself and CANCEL
#                          stops it; two searching copies find each other and play the match (lower id hosts)
#   drop                   (tests/drop_check.gd) online matches that end early or nearly: a slow load is waited
#                          for, a quit before the first fight counts nowhere, a load that freezes 8 s is no
#                          disconnect; a short absence keeps the match (the frozen fighter is
#                          damaged and eliminated on the other copy, both end alike); an absence past
#                          the grace (LW_AWAY_GRACE_MS shortens it) is LEFT for it, a win for the other
#   sync                   (tests/sync_check.gd) online rounds decided once, by the host, under a 600 ms round
#                          trip: both dying in the zone together, no kill credit for the zone, the match
#                          clock running under the online pause menu; both copies end alike
#   resume                 (tests/resume_check.gd) an online 1 vs 1 whose guest app is killed in a fight:
#                          started again in time it rejoins the same match with no tap and both end alike;
#                          started after the grace it opens in the lobby with the match LEFT, counted once
#   team_lobby             (tests/team_lobby_check.gd) DUO / SQUAD / DUEL in the lobby, one copy, no relay: the
#                          mode page, the TEAM box, a team match left over cleared when the lobby opens
#   group_lobby            (tests/group_lobby_check.gd) GROUPS and the CUSTOM ROOM with slots in the lobby, one
#                          copy, a group put in Cloud by the check (nothing leaves the machine)
#   team_offline           (tests/team_offline_check.gd) TRAINING SQUAD scripted through knocks, a revive,
#                          spectating and a team wipe; a DUO played by the bots to its end
#   team_online            (tests/team_online_check.gd) DUO between two copies: a TEAM INVITE (coop DUO vs bots),
#                          PLAY AGAIN TOGETHER from its results and a random DUO; both copies' result tables
#                          match, and every state one sent through the relay the other took
#   team_resume            (tests/team_resume_check.gd) an all-human DUO with four copies: the host away (its
#                          fighter decided by the stand-in, adopted when it is back), a member and then the
#                          host killed and started again into the same match; all four end alike
#   team_direct            (tests/team_direct_check.gd) an all-human DUO with four copies over direct UDP pairs
#                          (LW_DIRECT=local): 3 pairs up per copy carrying the states, TEAM chat to the own team
#                          only, m3's pairs cut fall back to the relay, all four end alike
# Screenshots and the APK have their own tools: tools/qa/capture.sh, tools/build_apk.sh.
set -uo pipefail
cd "$(dirname "$0")/../.."
LOGS="$(mktemp -d)"
# Godot's user data (logs, anything a run writes to user://) goes to a scratch folder: the
# checks never touch the player's own data and parallel runs share nothing (Linux).
export XDG_DATA_HOME="$LOGS/userdata"
# Matches are first to 5 rounds; the checks play one-round matches unless they test the rounds.
export LW_ROUNDS_TO_WIN=1
# No check talks to the game's live relay. The lobby goes online by itself (on the live relay it
# would join the real topics and count whatever anyone publishes there at that moment); a run that
# is not an exported build and names no relay gets a closed local port by itself
# (Cloud.DEAD_RELAY_URL), and the steps name it all the same. The online steps start
# tests/mqtt_mock.gd (the relay's rules) and point LW_MQTT_URL at it; every other step gets this
# closed local port: its connection fails at once and it plays offline.
export LW_MQTT_URL=ws://127.0.0.1:9
# The same for the game's own server (scripts/server_api.gd, ServerApi.DEAD_BASE_URL): a closed
# local port, so the lobby's hello and polls fail at once and the coins read "--"
# (tests/server_unit.gd fakes its answers).
export LW_SERVER_URL=http://127.0.0.1:9
fail=0
step() { # step <name> <command...>
  local name="$1"; shift
  if [ -n "${LW_CHECKS:-}" ] && [[ " $LW_CHECKS " != *" $name "* ]]; then return 0; fi
  if "$@" > "$LOGS/$name.log" 2>&1; then
    echo "ok    $name"
  else
    echo "FAIL  $name (log: $LOGS/$name.log)"
    tail -20 "$LOGS/$name.log"
    fail=1
  fi
}
step textures python3 tools/qa/texture_import.py --check
step aim_lab_report env PYTHONDONTWRITEBYTECODE=1 python3 -m doctest tools/qa/aim_lab_report.py
step manifest env PYTHONDONTWRITEBYTECODE=1 python3 tools/qa/test_check_manifest.py
step release env PYTHONDONTWRITEBYTECODE=1 python3 tools/qa/test_release_tools.py
step cloudphone env PYTHONDONTWRITEBYTECODE=1 python3 tools/qa/test_vsphone.py
step workflow env PYTHONDONTWRITEBYTECODE=1 python3 tools/qa/test_workflow.py
# A fresh checkout's first import can exit non-zero before the class cache exists; retry once.
step import bash -c 'godot --headless --path . --import || godot --headless --path . --import'
step compile godot --headless --path . res://tests/check.tscn
# GDScript reports warnings (shadowed names, unused variables, int-to-enum) only to a debugger.
step warnings bash -c 'out="$(godot --headless -d --path . res://tests/check.tscn </dev/null 2>&1)"
  code=$?; printf "%s\n" "$out"; [ $code -eq 0 ] && ! grep -q "GDScript::reload" <<<"$out"'
step unit godot --headless --path . res://tests/run_tests.tscn
if [ "${1:-}" != "quick" ]; then
  # The harness first: every script step below trusts its exit code (a stopped run is never 0).
  # Its log shows the fixture's own lines with its SCRIPT ERRORs (wanted here) as SCRIPT-ERROR: the
  # last scan below fails the run for any log that holds the words.
  step harness bash -c 'f=res://tests/autotest_fixture.gd
    LW_FIXTURE=stop timeout 120 godot --headless --path . -- --autotest=script:$f > "$0.stop" 2>&1; s=$?
    LW_FIXTURE=helper timeout 120 godot --headless --path . -- --autotest=script:$f > "$0.helper" 2>&1; h=$?
    LW_FIXTURE=pass timeout 120 godot --headless --path . -- --autotest=script:$f > "$0.pass" 2>&1; p=$?
    for r in stop helper pass; do echo "--- $r:"; grep -E "^FAIL|^fixture|exit [0-9]+ \(run" "$0.$r" | sed "s/SCRIPT ERROR/SCRIPT-ERROR/g"; done
    echo "exits: stop $s (101), helper $h (1), pass $p (0)"
    [ $s -eq 101 ] && grep -q "^FAIL  $f ran to its end (a SCRIPT ERROR stopped its run() at line [0-9]*)" "$0.stop" \
      && grep -q "^FAIL  SCRIPT ERROR at $f:[0-9]* in run:" "$0.stop" && ! grep -q "went on" "$0.stop" \
      && [ $h -eq 1 ] && grep -q "^FAIL  SCRIPT ERROR at $f:[0-9]* in _stops_half_way:" "$0.helper" && grep -q "reached its end" "$0.helper" \
      && ! grep -q "^FAIL  $f ran to its end" "$0.helper" \
      && [ $p -eq 0 ] && ! grep -q "^FAIL" "$0.pass"' "$LOGS/harness"
  step sim godot --headless --path . -- --autotest=sim
  step aim godot --headless --path . -- --autotest=aim
  step head_share godot --headless --path . -- --autotest=script:res://tests/head_share_check.gd
  step aim_lab_repeat env LW_LAB_GUNS=smg LW_LAB_DISTS=13 LW_LAB_TARGETS=stand,strafe LW_LAB_ASSIST=on,off \
    LW_LAB_REPS=1 LW_LAB_KILLS=1 LW_LAB_REPEAT=1 LW_LAB_OUT="$LOGS/aim_lab_repeat.jsonl" \
    godot --headless --fixed-fps 60 --path . -- --autotest=script:res://tests/aim_lab.gd
  step login godot --headless --path . -- --autotest=script:res://tests/login_check.gd
  step profile godot --headless --path . -- --autotest=script:res://tests/shots_profile.gd
  step restore godot --headless --path . -- --autotest=script:res://tests/shots_restore.gd
  step anim godot --headless --path . -- --autotest=script:res://tests/anim_check.gd
  step bot godot --headless --path . -- --autotest=script:res://tests/bot_check.gd
  # (its clocks are the physics ticks: --fixed-fps runs them as fast as the machine goes, not 60 a second
  # of wall clock as headless Godot does without it, a quarter of the time with the same results)
  step collide godot --headless --fixed-fps 60 --path . -- --autotest=script:res://tests/collide_check.gd
  step soak env LW_ROUNDS=4 godot --headless --path . -- --autotest=script:res://tests/flow_soak.gd
  step rounds env LW_ROUNDS_TO_WIN=2 godot --headless --path . -- --autotest=script:res://tests/rounds_check.gd
  step guard godot --headless --path . -- --autotest=script:res://tests/guard_check.gd
  # tests/lan_check.gd as two phones: each copy its own user data, the code and the tags handed over
  # in a shared folder (LW_LAN_SHARE); LW_LAN_CASE says how the host's player answers (accept, no) or
  # that the host is of another protocol (proto, with LW_LAN_PROTO=99 on the host only).
  lan_two() { # lan_two <step> <case> <the host's LW_LAN_PROTO or "">: the host's output in <step>.host
    local o="$LOGS/$1" g r
    mkdir -p "$o.share"
    LW_ROUNDS_TO_WIN=2 LW_LAN_CASE="$2" LW_LAN_SHARE="$o.share" LW_LAN_PROTO="$3" XDG_DATA_HOME="$XDG_DATA_HOME/$1_host" \
      LW_NET_ROLE=host timeout 150 godot --headless --path . -- --autotest=script:res://tests/lan_check.gd > "$o.host" 2>&1 &
    local h=$!
    LW_ROUNDS_TO_WIN=2 LW_LAN_CASE="$2" LW_LAN_SHARE="$o.share" XDG_DATA_HOME="$XDG_DATA_HOME/$1_guest" \
      LW_NET_ROLE=guest timeout 150 godot --headless --path . -- --autotest=script:res://tests/lan_check.gd; g=$?
    wait $h; r=$?; echo "--- host:"; cat "$o.host"; [ $g -eq 0 ] && [ $r -eq 0 ]
  }
  step lan lan_two lan accept ""
  step lan_accept lan_two lan_accept no ""
  step lan_proto lan_two lan_proto proto 99
  # tests/lan_paid_check.gd: lan_two's two copies (each its own user data, the host's player accepts) with the
  # paid guard's probe on both; both copies must print PAID PROBE DONE bad=0.
  lan_paid_two() {
    local o="$LOGS/lan_paid" g r
    mkdir -p "$o.share"
    LW_PAID_PROBE=1 LW_ROUNDS_TO_WIN=2 LW_LAN_CASE=accept LW_LAN_SHARE="$o.share" XDG_DATA_HOME="$XDG_DATA_HOME/lan_paid_host" \
      LW_NET_ROLE=host timeout 150 godot --headless --path . -- --autotest=script:res://tests/lan_paid_check.gd > "$o.host" 2>&1 &
    local h=$!
    LW_PAID_PROBE=1 LW_ROUNDS_TO_WIN=2 LW_LAN_CASE=accept LW_LAN_SHARE="$o.share" XDG_DATA_HOME="$XDG_DATA_HOME/lan_paid_guest" \
      LW_NET_ROLE=guest timeout 150 godot --headless --path . -- --autotest=script:res://tests/lan_paid_check.gd > "$o.guest" 2>&1; g=$?
    wait $h; r=$?; echo "--- guest:"; cat "$o.guest"; echo "--- host:"; cat "$o.host"
    [ $g -eq 0 ] && [ $r -eq 0 ] && grep -q "PAID PROBE DONE bad=0" "$o.host" && grep -q "PAID PROBE DONE bad=0" "$o.guest"
  }
  step lan_paid lan_paid_two
  step cloud bash -c 'LW_MOCK_S=200 timeout 200 godot --headless -s res://tests/mqtt_mock.gd -- 47810 > "$0.mock" 2>&1 & m=$!
    sleep 2; export LW_MQTT_URL=ws://127.0.0.1:47810 LW_ROUNDS_TO_WIN=2 LW_DIRECT=local
    LW_NET_ROLE=host timeout 150 godot --headless --path . -- --autotest=script:res://tests/cloud_check.gd > "$0" 2>&1 &
    h=$!; LW_NET_ROLE=guest timeout 150 godot --headless --path . -- --autotest=script:res://tests/cloud_check.gd; g=$?
    wait $h; r=$?; kill $m 2>/dev/null; echo "--- host:"; cat "$0"; [ $g -eq 0 ] && [ $r -eq 0 ]' "$LOGS/cloud_host.txt"
  step room bash -c 'LW_MOCK_S=290 timeout 290 godot --headless -s res://tests/mqtt_mock.gd -- 47811 > "$0.mock" 2>&1 & m=$!
    sleep 2; export LW_MQTT_URL=ws://127.0.0.1:47811
    LW_NET_ROLE=host timeout 260 godot --headless --path . -- --autotest=script:res://tests/room_check.gd > "$0" 2>&1 &
    h=$!; LW_NET_ROLE=guest timeout 260 godot --headless --path . -- --autotest=script:res://tests/room_check.gd; g=$?
    wait $h; r=$?; kill $m 2>/dev/null; echo "--- host:"; cat "$0"; [ $g -eq 0 ] && [ $r -eq 0 ]' "$LOGS/room_host.txt"
  # tests/paid_room_check.gd: a PAID CUSTOM room's match between two copies over the mock relay, the game's server a
  # fake inside each copy (nothing leaves the machine). Each copy keeps its own data folder. Mock port 47838.
  # LW_ROUNDS_TO_WIN=2: the room's own rules (one round) must decide its match, never the environment's number.
  step paid_room bash -c 'LW_MOCK_S=230 timeout 230 godot --headless -s res://tests/mqtt_mock.gd -- 47838 > "$0.mock" 2>&1 & m=$!
    sleep 2; export LW_MQTT_URL=ws://127.0.0.1:47838 LW_ROUNDS_TO_WIN=2; d="$XDG_DATA_HOME"
    XDG_DATA_HOME="$d/paid_host" LW_NET_ROLE=host timeout 200 godot --headless --path . -- --autotest=script:res://tests/paid_room_check.gd > "$0" 2>&1 &
    h=$!; XDG_DATA_HOME="$d/paid_guest" LW_NET_ROLE=guest timeout 200 godot --headless --path . -- --autotest=script:res://tests/paid_room_check.gd; g=$?
    wait $h; r=$?; kill $m 2>/dev/null; echo "--- host:"; cat "$0"
    [ $g -eq 0 ] && [ $r -eq 0 ] && grep -q "PAID ROOM CHECK DONE bad=0" "$0"' "$LOGS/paid_room_host.txt"
  # The same with a DUO room (LW_PAID_SIZE=2): the host BLUE, the player ORANGE, no bots. Mock port 47839.
  step paid_duo bash -c 'LW_MOCK_S=250 timeout 250 godot --headless -s res://tests/mqtt_mock.gd -- 47839 > "$0.mock" 2>&1 & m=$!
    sleep 2; export LW_MQTT_URL=ws://127.0.0.1:47839 LW_ROUNDS_TO_WIN=2 LW_PAID_SIZE=2; d="$XDG_DATA_HOME"
    XDG_DATA_HOME="$d/paid_duo_host" LW_NET_ROLE=host timeout 220 godot --headless --path . -- --autotest=script:res://tests/paid_room_check.gd > "$0" 2>&1 &
    h=$!; XDG_DATA_HOME="$d/paid_duo_guest" LW_NET_ROLE=guest timeout 220 godot --headless --path . -- --autotest=script:res://tests/paid_room_check.gd; g=$?
    wait $h; r=$?; kill $m 2>/dev/null; echo "--- host:"; cat "$0"
    [ $g -eq 0 ] && [ $r -eq 0 ] && grep -q "PAID ROOM CHECK DONE bad=0" "$0"' "$LOGS/paid_duo_host.txt"
  # tests/room_full_check.gd: three copies (host, guest, third) over the mock relay. Mock port 47819.
  step room_full bash -c 'LW_MOCK_S=150 timeout 150 godot --headless -s res://tests/mqtt_mock.gd -- 47819 > "$0.mock" 2>&1 & m=$!
    sleep 2; export LW_MQTT_URL=ws://127.0.0.1:47819
    LW_NET_ROLE=host timeout 130 godot --headless --path . -- --autotest=script:res://tests/room_full_check.gd > "$0" 2>&1 &
    h=$!; LW_NET_ROLE=third timeout 130 godot --headless --path . -- --autotest=script:res://tests/room_full_check.gd > "$0.third" 2>&1 &
    t=$!; LW_NET_ROLE=guest timeout 130 godot --headless --path . -- --autotest=script:res://tests/room_full_check.gd; g=$?
    wait $h; r=$?; wait $t; s=$?; kill $m 2>/dev/null; echo "--- host:"; cat "$0"; echo "--- third:"; cat "$0.third"
    [ $g -eq 0 ] && [ $r -eq 0 ] && [ $s -eq 0 ]' "$LOGS/room_full_host.txt"
  # tests/voice_check.gd: voice between two copies (a generated tone for the microphone, LW_VOICE_TONE=1): the
  # 1 vs 1, a custom room's group (DUO, waiting) and its DUO match; GROUP never reaches an enemy; with LW_DIRECT=local
  # the 1 vs 1's voice goes over the direct path while it is up (none through the relay), the relay once it is cut. Mock port 47834.
  step voice bash -c 'LW_MOCK_S=200 timeout 200 godot --headless -s res://tests/mqtt_mock.gd -- 47834 > "$0.mock" 2>&1 & m=$!
    sleep 2; export LW_MQTT_URL=ws://127.0.0.1:47834 LW_VOICE_TONE=1 LW_ROUNDS_TO_WIN=1 LW_DIRECT=local
    LW_NET_ROLE=host timeout 170 godot --headless --path . -- --autotest=script:res://tests/voice_check.gd > "$0" 2>&1 &
    h=$!; LW_NET_ROLE=guest timeout 170 godot --headless --path . -- --autotest=script:res://tests/voice_check.gd; g=$?
    wait $h; r=$?; kill $m 2>/dev/null; echo "--- host:"; cat "$0"; [ $g -eq 0 ] && [ $r -eq 0 ]' "$LOGS/voice_host.txt"
  step quick bash -c 'LW_MOCK_S=200 timeout 200 godot --headless -s res://tests/mqtt_mock.gd -- 47818 > "$0.mock" 2>&1 & m=$!
    sleep 2; export LW_MQTT_URL=ws://127.0.0.1:47818
    LW_NET_ROLE=host timeout 170 godot --headless --path . -- --autotest=script:res://tests/quick_check.gd > "$0" 2>&1 &
    h=$!; LW_NET_ROLE=guest timeout 170 godot --headless --path . -- --autotest=script:res://tests/quick_check.gd; g=$?
    wait $h; r=$?; kill $m 2>/dev/null; echo "--- host:"; cat "$0"; [ $g -eq 0 ] && [ $r -eq 0 ]' "$LOGS/quick_host.txt"
  step drop bash -c 'LW_MOCK_S=270 timeout 270 godot --headless -s res://tests/mqtt_mock.gd -- 47812 > "$0.mock" 2>&1 & m=$!
    sleep 2; export LW_MQTT_URL=ws://127.0.0.1:47812 LW_AWAY_GRACE_MS=10000
    LW_NET_ROLE=host timeout 240 godot --headless --path . -- --autotest=script:res://tests/drop_check.gd > "$0" 2>&1 &
    h=$!; LW_NET_ROLE=guest timeout 240 godot --headless --path . -- --autotest=script:res://tests/drop_check.gd; g=$?
    wait $h; r=$?; kill $m 2>/dev/null; echo "--- host:"; cat "$0"; [ $g -eq 0 ] && [ $r -eq 0 ]' "$LOGS/drop_host.txt"
  step sync bash -c 'LW_MOCK_S=200 timeout 200 godot --headless -s res://tests/mqtt_mock.gd -- 47816 300 > "$0.mock" 2>&1 & m=$!
    sleep 2; export LW_MQTT_URL=ws://127.0.0.1:47816 LW_ROUNDS_TO_WIN=2
    LW_NET_ROLE=host LW_SYNC_OUT="$0.host" timeout 170 godot --headless --path . -- --autotest=script:res://tests/sync_check.gd > "$0" 2>&1 &
    h=$!; LW_NET_ROLE=guest LW_SYNC_OUT="$0.guest" timeout 170 godot --headless --path . -- --autotest=script:res://tests/sync_check.gd; g=$?
    wait $h; r=$?; kill $m 2>/dev/null; echo "--- host:"; cat "$0"; echo "--- as each saw it:"; cat "$0.host" "$0.guest"
    [ $g -eq 0 ] && [ $r -eq 0 ] && [ -s "$0.host" ] && cmp -s "$0.host" "$0.guest"' "$LOGS/sync_host.txt"
  # tests/resume_check.gd: an online 1 vs 1 whose guest process is killed in a fight and started again (run 1 at
  # once: it rejoins the same match, which both end alike; run 2 after the grace: the normal lobby, nothing counted
  # twice). Mock port 47824; host and guest keep their own data folders (the guest's survives its restart).
  step resume bash -c 'LW_MOCK_S=420 timeout 420 godot --headless -s res://tests/mqtt_mock.gd -- 47824 > "$0.mock" 2>&1 & m=$!
    sleep 2; export LW_MQTT_URL=ws://127.0.0.1:47824 LW_ROUNDS_TO_WIN=2 LW_AWAY_GRACE_MS=20000; ok=0; d="$XDG_DATA_HOME"
    for n in 1 2; do
      XDG_DATA_HOME="$d/rh$n" LW_RESUME_RUN=$n LW_NET_ROLE=host timeout 180 godot --headless --path . -- --autotest=script:res://tests/resume_check.gd > "$0.h$n" 2>&1 &
      h=$!
      XDG_DATA_HOME="$d/rg$n" LW_RESUME_RUN=$n LW_RESUME_PART=1 LW_NET_ROLE=guest timeout 120 godot --headless --path . -- --autotest=script:res://tests/resume_check.gd > "$0.g$n" 2>&1
      grep -q "RESUME PART 1 DONE bad=0" "$0.g$n" || ok=1
      if [ $n = 2 ]; then sleep 24; else sleep 4; fi      # (the player opens the app again: in time, or after the grace)
      XDG_DATA_HOME="$d/rg$n" LW_RESUME_RUN=$n LW_RESUME_PART=2 LW_NET_ROLE=guest timeout 120 godot --headless --path . -- --autotest=script:res://tests/resume_check.gd; g=$?
      wait $h; r=$?
      echo "--- run $n, the host:"; cat "$0.h$n"; echo "--- run $n, the guest before its restart:"; cat "$0.g$n"
      if [ $g -ne 0 ] || [ $r -ne 0 ]; then ok=1; fi
    done; kill $m 2>/dev/null; [ $ok -eq 0 ]' "$LOGS/resume.txt"
  # --- DUO / SQUAD: WP-B1's steps (team_lobby) go right below this line ---
  step team_lobby env LW_FILL_S=3 LW_MQTT_URL=ws://127.0.0.1:9 godot --headless --path . -- --autotest=script:res://tests/team_lobby_check.gd
  # GROUPS and the CUSTOM ROOM with slots in the lobby: one copy, a group put in Cloud by the check, nothing leaves the machine
  step group_lobby env LW_MQTT_URL=ws://127.0.0.1:9 godot --headless --path . -- --autotest=script:res://tests/group_lobby_check.gd

  # --- DUO / SQUAD: WP-B2's steps (none planned) go right below this line ---

  # --- DUO / SQUAD: WP-C's steps (team_offline) go right below this line ---
  # TRAINING SQUAD scripted through knocks, a revive, spectating and a team wipe; a DUO played by the bots to its end
  step team_offline timeout 170 godot --headless --path . -- --autotest=script:res://tests/team_offline_check.gd

  # --- DUO / SQUAD: WP-N's steps (team_online: two copies, mock port 47820) go right below this line ---
  # tests/team_online_check.gd: a TEAM INVITE (coop DUO vs bots), PLAY AGAIN TOGETHER from its results,
  # and a random DUO between two copies; both copies' first result tables must match, and every
  # state one sent through the relay the other took.
  step team_online bash -c 'LW_MOCK_S=260 timeout 260 godot --headless -s res://tests/mqtt_mock.gd -- 47820 > "$0.mock" 2>&1 & m=$!
    sleep 2; export LW_MQTT_URL=ws://127.0.0.1:47820 LW_FILL_S=3
    LW_NET_ROLE=host LW_TEAM_OUT="$0.host" timeout 230 godot --headless --path . -- --autotest=script:res://tests/team_online_check.gd > "$0" 2>&1 &
    h=$!; LW_NET_ROLE=guest LW_TEAM_OUT="$0.guest" timeout 230 godot --headless --path . -- --autotest=script:res://tests/team_online_check.gd; g=$?
    wait $h; r=$?; kill $m 2>/dev/null; echo "--- host:"; cat "$0"; echo "--- tables:"; cat "$0.host" "$0.guest"
    read -r ho hi < "$0.host.st"; read -r go gi < "$0.guest.st"
    echo "relay states: host sent $ho, guest took $gi; guest sent $go, host took $hi"
    [ $g -eq 0 ] && [ $r -eq 0 ] && [ -s "$0.host" ] && cmp -s "$0.host" "$0.guest" && [ -n "$ho" ] && [ "$ho" = "$gi" ] && [ "$go" = "$hi" ]' "$LOGS/team_online_host.txt"

  # --- DUO / SQUAD: the integration's steps (team_invite_e2e, mock port 47822) go right below this line ---

  # tests/team_resume_check.gd: an all-human DUO with four copies (host, m1, m2, m3) joined by a custom room's code.
  # The host goes away (a stand-in decides its fighter, the host adopts it); then the member with the highest id,
  # and after it the host, is killed and started again into the same match; all four end alike. Mock port 47826; each copy keeps its own
  # data folder, and the one whose part 1 ends with the kill is started again with LW_RESUME_PART=2.
  step team_resume bash -c 'LW_MOCK_S=330 timeout 330 godot --headless -s res://tests/mqtt_mock.gd -- 47826 > "$0.mock" 2>&1 & m=$!
    sleep 2; export LW_MQTT_URL=ws://127.0.0.1:47826 LW_ROUNDS_TO_WIN=1 LW_AWAY_GRACE_MS=40000; d="$XDG_DATA_HOME"; o="$0"
    copy() {
      XDG_DATA_HOME="$d/$1" LW_NET_ROLE=$1 LW_RESUME_PART=1 timeout 240 godot --headless --path . -- --autotest=script:res://tests/team_resume_check.gd > "$o.$1" 2>&1
      local c=$?
      if grep -q "TEAM RESUME PART 1 DONE bad=0" "$o.$1"; then
        sleep 3                      # (the player opens the app again)
        XDG_DATA_HOME="$d/$1" LW_NET_ROLE=$1 LW_RESUME_PART=2 timeout 150 godot --headless --path . -- --autotest=script:res://tests/team_resume_check.gd > "$o.$1.again" 2>&1
        c=$?
      fi
      return $c
    }
    copy host & a=$!; sleep 1; copy m1 & b=$!; copy m2 & c=$!; copy m3; e=$?
    wait $a; ra=$?; wait $b; rb=$?; wait $c; rc=$?; kill $m 2>/dev/null
    for r in host m1 m2 m3; do echo "--- $r:"; cat "$o.$r"; if [ -f "$o.$r.again" ]; then echo "--- $r after its restart:"; cat "$o.$r.again"; fi; done
    [ $ra -eq 0 ] && [ $rb -eq 0 ] && [ $rc -eq 0 ] && [ $e -eq 0 ] && [ "$(ls "$o".*.again 2>/dev/null | wc -l)" -eq 2 ]' "$LOGS/team_resume.txt"
  # tests/team_direct_check.gd: an all-human DUO with four copies (host, m1, m2, m3) and LW_DIRECT=local: each copy's
  # 3 direct pairs come up and carry the states, TEAM chat reaches only the sender's teammate and ALL everyone, m3's
  # pairs cut fall back to the relay at once, and all four end alike (the same RESULT line). Mock port 47836.
  step team_direct bash -c 'LW_MOCK_S=200 timeout 200 godot --headless -s res://tests/mqtt_mock.gd -- 47836 > "$0.mock" 2>&1 & m=$!
    sleep 2; export LW_MQTT_URL=ws://127.0.0.1:47836 LW_ROUNDS_TO_WIN=1 LW_DIRECT=local; d="$XDG_DATA_HOME"; o="$0"
    copy() { XDG_DATA_HOME="$d/$1" LW_NET_ROLE=$1 timeout 170 godot --headless --path . -- --autotest=script:res://tests/team_direct_check.gd > "$o.$1" 2>&1; }
    copy host & a=$!; sleep 1; copy m1 & b=$!; copy m2 & c=$!; copy m3; e=$?
    wait $a; ra=$?; wait $b; rb=$?; wait $c; rc=$?; kill $m 2>/dev/null
    for r in host m1 m2 m3; do echo "--- $r:"; cat "$o.$r"; done
    n=$(cat "$o".host "$o".m1 "$o".m2 "$o".m3 | grep -o "RESULT .*" | sort -u | wc -l)
    [ $ra -eq 0 ] && [ $rb -eq 0 ] && [ $rc -eq 0 ] && [ $e -eq 0 ] && [ "$n" -eq 1 ]' "$LOGS/team_direct.txt"
fi
# A script error anywhere fails the run even when the check itself exited 0.
if grep -l "SCRIPT ERROR" "$LOGS"/*.log >/dev/null 2>&1; then
  echo "FAIL  script errors in: $(grep -l "SCRIPT ERROR" "$LOGS"/*.log | tr '\n' ' ')"
  fail=1
fi
# The online steps' relay (tests/mqtt_mock.gd, its output next to the step's log as <log>.mock)
# holds the game to the real relay's rules: a rule broken anywhere fails the run, as the relay
# would refuse or cut that phone (the login's form, a topic, a retained message, the limits).
if grep -l "RELAY RULE BROKEN" "$LOGS"/*.mock >/dev/null 2>&1; then
  echo "FAIL  relay rules broken in: $(grep -l "RELAY RULE BROKEN" "$LOGS"/*.mock | tr '\n' ' ')"
  grep -h "RELAY RULE BROKEN" "$LOGS"/*.mock | sort | uniq -c | head -20
  fail=1
fi
echo "logs: $LOGS"
exit $fail
