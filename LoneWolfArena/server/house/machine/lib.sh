# WHAT THE MACHINE'S PROGRAMS SHARE (house/HOUSE.txt): read by setup.sh, minute.sh, order.sh and night.sh.
#
# All of the machine is in one folder, /opt/house, for root only:
#   house.env    what this machine is: from the start text; an order may change COMMIT, HOST, API and JOINED
#   keys.env     the two keys it made; own.key, own.pub: its pair for what is sealed for it
#   limits.env   the numbers nobody outside knows, when an order brought some
#   run.env      what follows from house.env and the number of cores (run_env)
#   at/<commit>  the kit and the match server of that commit; now: the one that runs
#   facts/       what the machine writes down about itself, for the keeper to seal; box/: what the front hands out;
#                seen/: what the keeper saw of the match server; before/: how it was, while an order changes it
set -euo pipefail
umask 022
R=${ROOT:-} # (a test's own folder; nothing on a machine)
W=$R/opt/house
WHY=

step() { # where the machine is: one line for the state, the journal and the provider's console
  echo "$*" >"$R/run/house.state"
  echo "house: $*"
  echo "house: $*" 2>/dev/null >"$R/dev/console" || true
}
val() { sed -n "s/^$1=//p" "$W/house.env"; }
kit() { echo "$W/at/$(val COMMIT)/LoneWolfArena/server"; }
take() { # <file> [<mode>]: puts what comes in there in one move. Does the disk not take it, what was there stays
  if cat >"$1.new" && chmod "${2:-600}" "$1.new" && mv -f "$1.new" "$1"; then return 0; fi
  rm -f "$1.new"
  return 1
}
set_val() { # <KEY> <value>, in house.env
  { grep -v "^$1=" "$W/house.env" || true; echo "$1=$2"; } | take "$W/house.env"
}

# (hundredths of a core as Docker wants them)
cores_of() { printf '%d.%02d\n' $(($1 / 100)) $(($1 % 100)); }
least() { echo $(($1 < $2 ? $1 : $2)); }
most() { echo $(($1 > $2 ? $1 : $2)); }

# How many processes hold the rooms, and what they and the front may take of this machine: the numbers of
# world/procs.mjs, from the cores it really has. (Always with processes of their own: one that hangs is then
# ended and started again, also when there is only one.)
numbers() {
  local cores want n
  cores=$(nproc)
  want=$(val CORES)
  [ -z "$want" ] || cores=$(least "$cores" "$want")
  n=$(most 1 $((cores * 3 / 4)))
  echo "MATCH_PROCS=$n"
  echo "MATCH_CPUS=$(cores_of "$(least $((cores * 100)) $((n * 100 + 50)))")"
  echo "MATCH_MEM=$(most 1536 $((384 + 340 * n)))m"
  echo "MATCH_PIDS=$((64 + 36 * n))"
  echo "FRONT_CPUS=$(cores_of "$(least $((cores * 100)) "$(most 50 $((n * 35)))")")"
  echo "LOAD_CPUS=$cores"
  echo "LOAD_MEM=$(awk '/^MemTotal/{print int($2 / 1024 * 0.7)}' "$R/proc/meminfo")m"
}
# Until an order says join, the live wa-api hears nothing from here and no player comes here: asks for a seat are
# heard at another path (check.mjs knows it), and the reports go to a program inside the match server's container.
run_env() {
  {
    numbers
    echo "HOUSE=$W"
    if [ "$(val JOINED)" = yes ]; then
      printf 'MATCH_API_URL=%s\nASK=/v1/mm\nWITH=\n' "$(val API)"
    else
      printf 'MATCH_API_URL=http://127.0.0.1:8090\nASK=/house/mm\nWITH=--import /code/%s/LoneWolfArena/server/house/nobody.mjs\n' "$(val COMMIT)"
    fi
  } | take "$W/run.env"
}

house() { # docker compose for the commit in house.env; MORE: one more overlay; LIMIT: so many seconds at most
  local k
  k=$(kit)
  ${LIMIT:+timeout -k 10 "$LIMIT"} docker compose -p house --env-file "$W/house.env" --env-file "$W/keys.env" --env-file "$W/limits.env" --env-file "$W/run.env" \
    -f "$k/world/match_only.yaml" -f "$k/world/many.yaml" -f "$k/house/house.yaml" ${MORE:+-f "$k/house/$MORE"} "$@"
}
once() { # <network> <file of the kit> [<argument> ...]: one program in the match server's own image, for a moment. What it needs comes on its input
  local net=$1 file=$2 image own=()
  shift 2
  image=$(sed -n 's/^ *image: \(node@sha256:[0-9a-f]\{64\}\).*/\1/p' "$(kit)/world/match_only.yaml" | head -n 1)
  # (a front that makes its own certificates, for a rehearsal: then its own authority is trusted, too)
  [ "$(val CERTS)" != local_certs ] || own=(-v house_front:/front:ro -e NODE_EXTRA_CA_CERTS=/front/caddy/pki/authorities/local/root.crt)
  timeout -k 5 "${LIMIT:-60}" docker run --rm -i --network "$net" --user 1000:1000 --read-only --cap-drop ALL \
    --security-opt no-new-privileges:true --memory 512m --cpus 1 --pids-limit 64 --log-driver none -v "$(kit):/kit:ro" "${own[@]}" \
    "$image" node --disable-warning=ExperimentalWarning "/kit/$file" "$@"
}

keys_into_box() { # the keys, sealed for the operator: they lie there until minute.sh or an order takes them out
  { val SEAL; echo "keys of $(val NAME)"; cat "$W/keys.env"; echo "OWN=$(cat "$W/own.pub")"; } | once none house/seal.mjs seal | take "$W/facts/keys" 644
  date +%s >"$W/boxed"
}

door() { # what the front answers to an ask that nobody signed: 401 when the match server hears it; 000 without a certificate
  local h
  h=$(val HOST)
  curl -sk -o /dev/null -m 8 -w '%{http_code}' --resolve "$h:443:127.0.0.1" -X POST -d '{}' "https://$h$(sed -n 's/^ASK=//p' "$W/run.env")" || true
}
ill() { # what is not up, in words; nothing when all is. <what the front answered before>: 401, or it need not answer now either
  local s h
  for s in match front keeper; do
    h=$(docker inspect -f '{{.State.Health.Status}}' "house-$s-1" 2>/dev/null) || h='not there'
    [ "$h" = healthy ] || { echo "$s is $h"; return; }
  done
  [ "$1" = 401 ] || return 0
  h=$(door)
  [ "$h" = 401 ] || echo "the front answers $h to an ask without a signature, and not 401"
}
well() { # <seconds> [<what the front answered before>]: waits so long until everything is up. WHY: what is not
  local end=$((SECONDS + ${WELL_S:-$1})) # (WELL_S, PAUSE: the tests')
  while :; do
    WHY=$(ill "${2:-401}")
    [ -n "$WHY" ] || return 0
    [ $SECONDS -lt $end ] || return 1
    sleep "${PAUSE:-3}"
  done
}
age() { # <unix seconds>: how long ago that was. No time at all, or one that lies ahead (this clock was put back since): very long
  local s=-1
  [[ ! $1 =~ ^[1-9][0-9]{0,10}$ ]] || s=$(($(date +%s) - $1))
  [ $s -ge 0 ] || s=$((1 << 40))
  echo $s
}
quiet() { # no match runs (the keeper asks the match server all the time; a match server that is not there holds none)
  local at=- rooms=-
  docker inspect -f '{{.State.Running}}' house-match-1 2>/dev/null | grep -qx true || return 0
  read -r at rooms _ 2>/dev/null <"$W/seen/match" || true
  [ "$rooms" = 0 ] && [ "$(age "$at")" -lt 60 ]
}

prove() { # one whole 1 v 1 of two simulated phones, through the front by this machine's own name
  local r=bad said
  said=$(printf '{"host":"%s","ask":"/house/mm","ticket":"%s","server":"%s"}' "$(val HOST)" "$(sed -n 's/^MATCH_TICKET_KEY=//p' "$W/keys.env")" "$(sed -n 's/^MATCH_SERVER_KEY_NODE=//p' "$W/keys.env")" \
    | LIMIT=180 once house_in house/check.mjs --inside 2>&1) && r=good
  printf '%s %s %s\n%s\n' "$(date +%s)" $r "$(val COMMIT)" "$said" | take "$W/facts/check" 644
  [ $r = good ]
}

# One order, looked at from its first byte to its last (house.mjs order writes it): eight lines of one form, for
# this machine, now, signed by the operator. It sets N, WHEN and DO; WHY says what is wrong with it.
ours() { # <file>
  local f=$1 l t now
  now=$(date +%s)
  WHY='it has not the form of an order'
  [ -s "$f" ] && [ "$(wc -c <"$f")" -le 4096 ] && [ "$(wc -l <"$f")" = 8 ] && [ "$(LC_ALL=C tr -d '\n\40-\176' <"$f" | wc -c)" = 0 ] || return 1
  mapfile -t l <"$f"
  [ "${#l[@]}" = 8 ] && [ "${l[0]}" = 'house 1' ] && [[ ${l[1]} =~ ^number\ [1-9][0-9]{8,10}$ && ${l[2]} =~ ^machine\ [a-z0-9-]+$ && ${l[3]} =~ ^from\ [1-9][0-9]{8,10}$ && ${l[4]} =~ ^until\ [1-9][0-9]{8,10}$ && ${l[5]} =~ ^when\ (quiet|now)$ ]] || return 1
  [[ ${l[6]} =~ ^do\ (run\ [0-9a-f]{40}|restart|join|host\ [a-z0-9.-]{4,100}|limits\ [A-Za-z0-9+/=]{60,3000}|keys-gone|keys-again|check|load|load\ [a-z,]{2,20}|stop)$ && ${l[7]} =~ ^signed\ [A-Za-z0-9+/]{86}==$ ]] || return 1
  WHY='it is for another machine'
  [ "${l[2]}" = "machine $(val NAME)" ] || return 1
  WHY='the disk does not take it'
  t=$(mktemp -d "$W/order.XXXXXX") || return 1
  head -n 7 "$f" >"$t/text"
  echo "${l[7]#signed }" | base64 -d >"$t/sig"
  printf -- '-----BEGIN PUBLIC KEY-----\nMCowBQYDK2VwAyEA%s\n-----END PUBLIC KEY-----\n' "$(val SIGN)" >"$t/pub"
  WHY='its signature is not the operator'\''s'
  if openssl pkeyutl -verify -pubin -inkey "$t/pub" -rawin -in "$t/text" -sigfile "$t/sig" >/dev/null 2>&1; then WHY=; fi
  rm -rf "$t"
  [ -z "$WHY" ] || return 1
  N=${l[1]#number } WHEN=${l[5]#when } DO=${l[6]#do }
  WHY='it is not newer than the last one'
  [ "$N" -gt "$(cat "$W/number")" ] || return 1
  WHY='its time has not come'
  [ "$now" -ge "${l[3]#from }" ] || return 1
  WHY='its time is over'
  [ "$now" -lt "${l[4]#until }" ] || return 1
  WHY=
}
