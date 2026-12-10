#!/usr/bin/env bash
# The aim lab (tests/aim_lab.gd) gun by gun, each in its own headless game (a crash costs one gun),
# then the per-gun tables (tools/qa/aim_lab_report.py) in <out_dir>/report.txt. A measuring tool:
# it fails only on a run that breaks (a script error, a crash, a cell with no shot, a gun it does not
# know, a run that measured no cell), never on the numbers.
#   tools/qa/aim_lab.sh <out_dir> [gun ...]      (default: every pickable gun)
# The lab's own options pass through the environment: LW_LAB_DISTS, LW_LAB_TARGETS, LW_LAB_ASSIST,
# LW_LAB_REPS, LW_LAB_KILLS, LW_LAB_SEED, LW_LAB_PRACTICE, LW_LAB_START, LW_LAB_GESTURES,
# LW_LAB_REPEAT (tests/aim_lab.gd). LW_LAB_WRAP is put in front of each game's command line (e.g. a
# test-slot or nice wrapper); LW_LAB_TIMEOUT (s, per gun, default 3600).
set -u
OUT="${1:?usage: aim_lab.sh <out_dir> [gun ...]}"
shift
HERE="$(cd "$(dirname "$0")/../.." && pwd)"
mkdir -p "$OUT"
OUT="$(cd "$OUT" && pwd)"
# Godot's user data goes to a scratch folder: the lab never touches the player's own data.
export XDG_DATA_HOME="${XDG_DATA_HOME:-$(mktemp -d)}"
# No run reaches the live game server or relay.
export LW_SERVER_URL="${LW_SERVER_URL:-http://127.0.0.1:9}" LW_MQTT_URL="${LW_MQTT_URL:-ws://127.0.0.1:9}"
if [ "$#" -gt 0 ]; then
  GUNS=("$@")
else
  read -r -a GUNS <<< "$(grep -m1 '^const PICKABLE' "$HERE/scripts/weapons.gd" | grep -o '"[a-z0-9_]*"' | tr -d '"' | tr '\n' ' ')"
fi
read -r -a WRAP <<< "${LW_LAB_WRAP:-}"
fail=0
for gun in "${GUNS[@]}"; do
  start=$(date +%s)
  LW_LAB_GUNS="$gun" LW_LAB_OUT="$OUT/$gun.jsonl" "${WRAP[@]}" timeout "${LW_LAB_TIMEOUT:-3600}" \
    godot --headless --fixed-fps 60 --path "$HERE" -- --autotest=script:res://tests/aim_lab.gd > "$OUT/$gun.log" 2>&1
  rc=$?
  errs=$(grep -c "SCRIPT ERROR" "$OUT/$gun.log")
  done_line=$(grep -o "AIM LAB DONE.*" "$OUT/$gun.log" | tail -1)
  echo "$gun: exit=$rc script_errors=$errs ${done_line:-NO DONE LINE} ($(( $(date +%s) - start )) s)"
  if [ "$rc" -ne 0 ] || [ "$errs" -ne 0 ] || [ -z "$done_line" ]; then fail=1; fi
  case "$done_line" in *"cells=0 "*) echo "$gun: no cell measured"; fail=1;; esac
done
rows=("$OUT"/*.jsonl)
if [ -e "${rows[0]}" ]; then
  python3 "$HERE/tools/qa/aim_lab_report.py" "${rows[@]}" > "$OUT/report.txt" || fail=1
  echo "report: $OUT/report.txt"
else
  echo "report: none (no gun wrote a row)"
  fail=1
fi
exit $fail
