#!/bin/bash
# ONE ORDER, DONE (house/HOUSE.txt, ORDERS). minute.sh has found it and looked at it; it is looked at again here. It
# waits for a moment without matches unless it says now, and is done once at most: its number is written down before
# anything happens, so a machine that stops in the middle does not begin it again.
. "$(dirname "${BASH_SOURCE[0]}")/lib.sh"
O=$W/order.next
N=- DO=order

note() { # <how it stands> [<words>]: the line of this order in the state; how it stood before is replaced
  { grep -v "^$N " "$W/orders.log" 2>/dev/null | tail -n 30 || true; echo "$N $(date +%s) $1 ${DO:0:60}${2:+: $2}"; } | take "$W/orders.log"
}
fail() {
  note failed "$1"
  exit 0
}
set_up() { "$(kit)/house/machine/setup.sh" only; }

back() { # what a change has put away comes back. (Only names change: that needs no room on the disk, and does no harm twice)
  local f
  for f in "$W/before/"*; do [ ! -e "$f" ] || mv -f "$f" "$W/"; done
  rm -rf "$W/before"
}
# house.env with other values; and as it was before when the house is not well with them within four minutes
change() { # <KEY> <value> [<KEY> <value> ...]
  local was why
  was=$(door)
  WHY='the disk does not take it'
  rm -rf "$W/before.new"
  if ! { mkdir "$W/before.new" && cp -p "$W/house.env" "$W/limits.env" "$W/before.new/" && sync "$W/before.new/house.env" "$W/before.new/limits.env" && mv -T "$W/before.new" "$W/before"; }; then
    rm -rf "$W/before.new"
    return 1
  fi # (from here on a restart of the machine goes back to it: begin.sh)
  while [ $# -gt 0 ]; do
    if [ "$1" = LIMITS ]; then mv "$2" "$W/limits.env"; else set_val "$1" "$2"; fi || break
    shift 2
  done
  if [ $# = 0 ] && { WHY='its setup did not come to its end'; set_up; } && well 240 "$was" && { WHY='its look once a minute does not work'; "$W/now/house/machine/minute.sh" facts; }; then
    rm -rf "$W/before"
    return 0
  fi
  why=$WHY
  back
  if set_up && well 240 "$was"; then WHY="$why. It is as it was before"; else WHY="$why. AND WHAT RAN BEFORE DOES NOT COME BACK: $WHY"; fi
  return 1
}

while :; do
  if ! ours "$O"; then
    [ "$WHY" != 'its time is over' ] || { echo "$N" | take "$W/number"; note lapsed 'no moment without matches came in its time'; }
    rm -f "$O"
    exit 0
  fi
  if [ "$WHEN" = now ] || quiet; then
    exec 9>"$R/run/house.lock" # (not while the machine sets itself up)
    flock -w 3600 9 || exit 0
    # (that may have taken long, and another one may have come in its place)
    if ours "$O" && { [ "$WHEN" = now ] || quiet; }; then break; fi
    exec 9>&-
  fi
  note waits 'for a moment without matches'
  sleep "${PAUSE:-10}"
done
note begun
echo "$N" | take "$W/number"
rm -f "$O"
back # (an order that was cut off in the middle of a change, without a restart of the machine)
trap 'c=$?; [ $c = 0 ] || note failed "it stopped in the middle, at: $(cat "$R/run/house.state")"' EXIT

WHAT=${DO%% *} ARG=
[ "$WHAT" = "$DO" ] || ARG=${DO#* }
case $WHAT in
  run)
    "$W/begin.sh" "$ARG" || fail 'its files could not be fetched'
    for f in "$W/at/$ARG/LoneWolfArena/server/house/machine/"*.sh; do bash -n "$f" || fail 'the kit of that commit does not read'; done
    change COMMIT "$ARG" || fail "$WHY"
    # (the three newest stay: what ran before is among them)
    find "$W/at" -mindepth 1 -maxdepth 1 -type d -printf '%T@ %f\n' | sort -rn | cut -d ' ' -f 2 | tail -n +4 | grep -vx "$ARG" | while read -r f; do rm -rf "${W:?}/at/$f"; done || true
    ;;
  restart)
    rm -f "$W/stopped"
    set_up || fail 'its setup did not come to its end'
    house restart -t 20
    well 240 "$(door)" || fail "$WHY"
    ;;
  join)
    [ "$(cut -d ' ' -f 2-3 "$W/facts/check" 2>/dev/null | head -n 1)" = "good $(val COMMIT)" ] || prove || fail 'the match that the machine plays with itself is not good'
    change JOINED yes || fail "$WHY"
    ;;
  host) change HOST "$ARG" || fail "$WHY" ;;
  limits)
    { cat "$W/own.key"; echo "limits of $(val NAME)"; echo "$ARG"; } | once none house/seal.mjs open | take "$W/limits.new" || { rm -f "$W/limits.new"; fail 'they do not open: they were sealed for another machine'; }
    # (one line each, of characters that mean nothing to a shell or to compose)
    if grep -vqxE "MATCH_FULL_AT=(3[0-9]|[4-8][0-9]|9[0-5])|DUEL_GUN=(pick|deal)|ROOM_LIMITS='\{[]A-Za-z0-9_\":,.{} [-]*\}'" "$W/limits.new"; then
      rm -f "$W/limits.new"
      fail 'they have not the form they should have'
    fi
    change LIMITS "$W/limits.new" || fail "$WHY"
    ;;
  keys-gone) rm -f "$W/facts/keys" ;;
  keys-again) keys_into_box ;;
  check)
    [ "$(val JOINED)" = no ] || fail 'players come here: no test match among them'
    prove || fail 'the match was not good: the lines are in the state'
    ;;
  load)
    step "the load test, since $(date -u +%H:%M) UTC"
    rm -f "$W/seen/load"
    OWN=
    if [ "$(val CERTS)" = local_certs ]; then # (a rehearsal: its phones trust the authority that the front has made for itself)
      docker cp house-front-1:/var/tmp/caddy/pki/authorities/local/root.crt "$W/at/own.crt"
      chmod 644 "$W/at/own.crt"
      OWN=/code/own.crt
    fi
    OWN_CA=$OWN LOAD_MODES=${ARG:-solo,squad,br} MORE=load.yaml house up -d match front
    for ((i = 0; i < 1200; i++)); do
      sleep "${PAUSE:-6}"
      ! head -n 1 "$W/seen/load" 2>/dev/null | grep -qE '^[0-9]+ (done|failed)' || break
    done
    [ ! -s "$W/seen/load" ] || take "$W/facts/load" 644 <"$W/seen/load"
    WHY='its setup did not come to its end'
    if ! set_up || ! well 240 "$(door)"; then fail "after the load test: $WHY"; fi
    head -n 1 "$W/facts/load" 2>/dev/null | grep -q '^[0-9]* done' || fail 'the load test did not come to its end: its lines are in the state'
    ;;
  stop)
    : >"$W/stopped"
    house stop -t 20 match
    ;;
esac
note 'done'
