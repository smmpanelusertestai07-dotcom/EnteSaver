#!/bin/bash
# THE WHOLE KIT ON A THROW-AWAY MACHINE (HOUSE.txt, WHAT IS PROVEN): the start text as root on a real Ubuntu 24.04, and then
# what a test with stand-ins cannot prove: systemd, Docker and its install, the front, the firewall inside, every order.
#
#   house/rehearsal.sh <commit> [<load>]       in LoneWolfArena/server, by a user who may sudo; the commit is pushed
#                                              <load>: solo (without it), solo,squad,br (an hour) or no
#
# NEVER on a machine that is needed for anything else: it takes Docker away with all it holds, and shuts SSH for good.
# Every key is made on the spot, wa-api is a name that nobody has, and the front makes its certificate itself: it lives for
# half a day, so the one line "certificate" is wrong in the state and in the check, and no other may be.
set -euo pipefail
COMMIT=${1:?which commit?}
LOAD=${2:-solo}
R=${ROOT:-} # (a test's own folder; nothing on a machine)
W=$R/opt/house
NAME=r1 HOST=rehearsal.example.in
BEFORE=e54f2ce2541d59750714e3c0c9c52975e9266a9a # (a commit from before this folder was there: no machine can run it)
SICK=${SICK:-af18cd8855a2901a234a2c407a50a6650ba36592} # (one of the first with this folder: its keeper has no program yet, so it never gets well)
grep -q '^VERSION_ID="24.04"' "$R/etc/os-release" || { echo 'rehearsal.sh: only on Ubuntu 24.04, as the machines have it' >&2; exit 2; }
D=$(mktemp -d)
trap 'rm -rf "$D"' EXIT
OP=(--keys "$D/operator.json" --folder "$D")
bad=0

part() { printf '\n==== %s (%s)\n' "$1" "$(date -u +%T)"; }
ok() { # <what> <command ...>
  local what=$1
  shift
  if "$@"; then
    echo "ok          $what"
  else
    bad=$((bad + 1))
    echo "NOT OK      $what"
  fi
}
is() { [ "$1" = "$2" ] || { echo "            it is \"$1\", and not \"$2\"" && false; }; }
healthy() { # <seconds>: the three parts
  local i s all
  for ((i = 0; i < $1; i += 3)); do
    all=
    for s in match front keeper; do all+=" $(sudo docker inspect -f '{{.State.Health.Status}}' "house-$s-1" 2>/dev/null || echo none)"; done
    [ "$all" != ' healthy healthy healthy' ] || return 0
    sleep "${PAUSE:-3}"
  done
  echo "           $all"
  return 1
}
only_the_certificate() { # <file> <how its bad lines begin>: nothing else is wrong in it
  [ "$(grep -c "^$2" "$1" || true)" = 1 ] && grep -q "^$2 *\(the \)\?certificate" "$1"
}
state() { # what the machine says of itself, asked from its minute to the operator's words
  sudo systemctl start house-minute.service
  sleep "${PAUSE:-45}" # (the keeper seals it anew every half minute)
  node house/house.mjs state "$HOST" "${OP[@]}" "$@" >"$D/state" || true
  cat "$D/state"
  ok 'the state: well, but for the certificate' only_the_certificate "$D/state" WRONG
}
check() { # [--keys <file>]
  node house/check.mjs "$HOST" "$@" >"$D/check" || true
  cat "$D/check"
  ok 'the check: good, but for the certificate' only_the_certificate "$D/check" 'NOT OK'
}
order() { # <how it ends> <order ...>: as the machine finds it at its address, and done at once
  local want=$1 line
  shift
  node house/house.mjs order "$NAME" "$@" --now --out "$D/order" "${OP[@]}" >/dev/null
  sudo install -m 600 "$D/order" "$W/order.mine"
  sudo mv "$W/order.mine" "$W/order.next" # (in one move: its look once a minute goes on beside this)
  sudo systemctl start house-order.service || true
  line=$(sudo tail -n 1 "$W/orders.log")
  echo "            ${line#* * }"
  ok "the order $1: $want" is "$(cut -d ' ' -f 3 <<<"$line")" "$want"
  sleep 1 # (an order's number is its second)
}
works() { order 'done' "$@"; }
fails() { order failed "$@"; }

part 'a machine as a provider gives it: without Docker'
sudo systemctl stop docker.socket docker.service containerd.service 2>/dev/null || true
dpkg-query -W -f '${Package}\n' | { grep -E '^(docker|containerd|moby)' || true; } | xargs -r sudo DEBIAN_FRONTEND=noninteractive apt-get -q -y purge >/dev/null
sudo rm -rf "$R/var/lib/docker" "$R/var/lib/containerd" "$R/etc/docker" "$R"/etc/apt/sources.list.d/docker* "$R"/etc/apt/keyrings/docker* "$R/usr/libexec/docker" "$R/usr/local/lib/docker"
ok 'no Docker is there' is "$(command -v docker || true)" ''
# (a machine of GitHub's has a program of its own at 443 of an inner address, and then nobody gets 443 of every address. The
# front takes that of 127.0.0.1 alone there, and all of this goes by that address: from outside nobody comes to it anyway)
at=$(hostname -I | cut -d ' ' -f 1)
there=$(sudo ss -Hltn 'sport = :80 or sport = :443' | awk '{ print $4 }' | sort -u | xargs)
if [ -n "$there" ]; then
  echo "            somebody is at 80 or 443 already: $there"
  if grep -Eq '(^| )(127\.0\.0\.1|0\.0\.0\.0|\*|\[::\]):' <<<"$there"; then
    echo 'NOT GOOD    the front has no place here'
    exit 1
  fi
  at=127.0.0.1
  sudo systemctl set-environment HTTP_PORT=$at:80 HTTPS_PORT=$at:443
fi

part 'the start text, as root'
node house/house.mjs keys "$D/operator.json" "$D/operator.txt" >/dev/null
node house/house.mjs text --name $NAME --host $HOST --api https://api.example.in --commit "$COMMIT" --operator "$D/operator.txt" --mail local_certs >"$D/start"
sudo bash "$D/start"
said=
for ((i = 0; i < 400; i++)); do
  now=$(sudo cat "$R/run/house.state" 2>/dev/null || true)
  [ "$now" = "$said" ] || echo "$(date -u +%T) $now"
  said=$now
  case $now in done* | FAILED*) break ;; esac
  sleep "${PAUSE:-3}"
done
[ "$said" = "done $COMMIT" ] || { sudo journalctl -q --no-pager -u house | tail -n 80; echo 'NOT GOOD    it does not come up'; exit 1; }
ok 'the three parts are healthy' healthy 300
for ((i = 0; i < 100; i++)); do # (and then its own match)
  ! sudo test -s "$W/facts/check" || break
  sleep "${PAUSE:-3}"
done
ok 'its own 1 v 1 was good' sudo grep -q "^[0-9]* good $COMMIT" "$W/facts/check"

part 'what it is like now'
for u in ssh.service ssh.socket; do ok "$u is masked" is "$(systemctl is-enabled $u 2>/dev/null || true)" masked; done
ok 'its keys are for root only' is "$(sudo stat -c '%a %u' "$W/keys.env")" '600 0'
sudo iptables -S HOUSE-IN
sudo iptables -S HOUSE-NET
ok 'the firewall inside is whole' is "$(sudo cat "$W/fire")" 'set'
image=$(sudo docker inspect -f '{{.Config.Image}}' house-match-1)
ok 'no container reaches the address where the provider tells a machine about itself' sudo docker run --rm "$image" node -e \
  'require("net").connect({ host: "169.254.169.254", port: 80, timeout: 4000 }).on("connect", () => process.exit(1)).on("timeout", () => process.exit(0)).on("error", () => process.exit(0))'
echo "$at $HOST" | sudo tee -a "$R/etc/hosts" >/dev/null
front=$(sudo docker volume inspect -f '{{.Mountpoint}}' house_front)
sudo cat "$front/caddy/pki/authorities/local/root.crt" | tee "$D/root.crt" >/dev/null
export NODE_EXTRA_CA_CERTS=$D/root.crt
state --log
node house/house.mjs box "$HOST" "${OP[@]}" >/dev/null || true
ok 'the box opens' test -s "$D/house-$NAME.json"
check --keys "$D/house-$NAME.json"

part 'what goes wrong mends itself'
before=$(sudo sha256sum "$W/keys.env")
sudo pkill -9 -f 'match/src/node/[m]ain.js' # (so that it does not find itself)
sleep "${PAUSE:-5}"
ok 'a match server that dies is back by itself' healthy 180
sudo systemctl restart docker.service
sudo systemctl restart house.service
ok 'after a restart of all of it, too' healthy 300
ok 'with the same keys' is "$(sudo sha256sum "$W/keys.env")" "$before"

part 'the orders'
works check
works restart
printf 'MATCH_FULL_AT=60\nROOM_LIMITS={}\nDUEL_GUN=deal\n' >"$D/values"
works limits --values "$D/values"
ok 'the match server has them' is "$(sudo docker inspect -f '{{range .Config.Env}}{{println .}}{{end}}' house-match-1 | grep -E '^(MATCH_FULL_AT|DUEL_GUN)=' | sort | xargs)" 'DUEL_GUN=deal MATCH_FULL_AT=60'
fails run $BEFORE
fails run "$SICK" # (four minutes: so long it may take to get well)
ok 'and what ran before is back by itself' sudo grep -q "failed run $SICK: .*\. It is as it was before$" "$W/orders.log"
works run "$COMMIT"
works keys-gone
works keys-again
works host second.example.in
works host "$HOST"
works stop
works restart
if [ "$LOAD" != no ]; then
  part "the load test: $LOAD"
  works load "$LOAD"
fi
works join
state
check

part 'how long each step took'
sudo journalctl -q --no-pager -o short-iso -u house | sed -n 's/^\([^ ]*\) .*: house: /\1 /p' | tail -n 60
echo
if [ $bad = 0 ]; then echo 'GOOD        all of it, on a real machine'; else echo "NOT GOOD    $bad of it"; fi
[ $bad = 0 ]
