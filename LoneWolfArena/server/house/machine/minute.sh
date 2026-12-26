#!/bin/bash
# ONCE A MINUTE (house/HOUSE.txt): what this machine says of itself is written down for the keeper, who seals it; the
# keys leave the box after a day; and the address of the orders is asked for a new one. order.sh does what it says:
# it may wait for hours, and this goes on.
#   minute.sh facts    only writes it down
. "$(dirname "${BASH_SOURCE[0]}")/lib.sh"
now=$(date +%s)
export TZ=UTC

parts() { # part <name> <how it is> <restarts> <since> <the memory ran out>
  local s
  for s in match front keeper; do
    docker inspect -f "part $s {{if .State.Health}}{{.State.Health.Status}}{{else}}{{.State.Status}}{{end}} {{.RestartCount}} {{.State.StartedAt}} {{.State.OOMKilled}}" "house-$s-1" 2>/dev/null || echo "part $s missing 0 - false"
  done
}
cert() { # the days that are left of the certificate that a caller gets here (-: none)
  local end
  end=$(timeout 8 openssl s_client -connect localhost:443 -servername "$(val HOST)" </dev/null 2>/dev/null | openssl x509 -noout -enddate 2>/dev/null | cut -d= -f2) || true
  if [ -n "$end" ]; then echo $((($(date -d "$end" +%s) - now) / 86400)); else echo -; fi
}
sent() { # what has left this machine in this month, in GB (the card counts from nothing after every start)
  local card tx month='' sum=0 last=0
  card=$(ip -o -4 route show default | sed -nE '1s/.* dev ([^ ]+).*/\1/p')
  tx=$(cat "$R/sys/class/net/$card/statistics/tx_bytes")
  read -r month sum last 2>/dev/null <"$W/sent" || true
  [ "$tx" -ge "$last" ] || last=0
  [ "$month" = "$(date +%Y-%m)" ] || { month=$(date +%Y-%m) sum=0; }
  sum=$((sum + tx - last))
  echo "$month $sum $tx" | take "$W/sent"
  echo "$month $((sum / 100000000))" # (tenths)
}
facts() {
  local up
  echo "name $(val NAME)"
  echo "host $(val HOST)"
  echo "at $now"
  echo "commit $(val COMMIT)"
  echo "joined $(val JOINED)"
  echo "step $(cat "$R/run/house.state" 2>/dev/null || echo 'nothing since the start')"
  read -r up _ <"$R/proc/uptime"
  echo "boot $((now - ${up%.*}))"
  # (a machine for tests: when its own clock switches it off)
  [ -z "$(val HOURS)" ] || echo "ends $((now - ${up%.*} + $(val HOURS) * 3600))"
  parts
  echo "cores $(nproc) $(cut -d ' ' -f 1-3 "$R/proc/loadavg")"
  awk '{m[$1] = int($2 / 1024)} END {print "memory", m["MemTotal:"], m["MemAvailable:"], m["SwapTotal:"], m["SwapTotal:"] - m["SwapFree:"]}' "$R/proc/meminfo"
  df -Pk "$W" | awk 'NR == 2 {print "disk", int($2 / 1048576), int($5)}'
  # (how far this clock is off, in seconds, and whether chrony has found the right time)
  chronyc -c tracking 2>/dev/null | awk -F, '{print "clock", $5, $14}' || echo 'clock - -'
  echo "cert $(cert)"
  echo "sent $(sent) $(val FREE_GB)"
  echo "fire $(cat "$W/fire" 2>/dev/null || echo '-')"
  echo "own $(cat "$W/own.pub" 2>/dev/null || echo '-')"
  [ ! -s "$W/limits.env" ] || echo "limits $(stat -c %Y "$W/limits.env")"
  [ ! -s "$W/facts/keys" ] || echo "keys $(cat "$W/boxed")"
  [ ! -e "$R/run/reboot-required" ] || echo "restart $(stat -c %Y "$R/run/reboot-required")"
  [ ! -e "$W/refused" ] || echo "refused $(cat "$W/refused")"
  tail -n 8 "$W/orders.log" 2>/dev/null | sed 's/^/order /' || true
}
words() { # the last lines of all that writes any, in the order of their times, without an address, a name, an id, a ticket or a key
  local s h
  h=$(val HOST)
  {
    for s in match front keeper; do
      docker logs --timestamps --since 48h --tail 60 "house-$s-1" 2>&1 | sed -E "s/^([0-9-]{10}T[0-9:]{8})[^ ]* /\1 $s: /" || true
    done
    journalctl -q -o short-iso --utc -n 40 -u house -u house-order 2>/dev/null | sed -E 's/^([0-9-]{10}T[0-9:]{8})[^ ]* [^ ]+ [^ ]+: /\1 machine: /' || true
  } | LC_ALL=C tr -cd '\n\40-\176' | grep -E '^[0-9-]{10}T' | sort -s -k 1,1 | tail -n 100 \
    | sed -E "s/${h//./\\.}/<host>/g; s/[0-9]{1,3}(\.[0-9]{1,3}){3}/<address>/g; s/([0-9A-Fa-f]{0,4}:){3,7}[0-9A-Fa-f]{0,4}/<address>/g; s/[A-Za-z0-9+_=-]{24,}|[A-Za-z0-9_-]*[0-9a-f]{12}[A-Za-z0-9_-]*/<id>/g" | cut -c 1-300
}

if [ "${1:-}" = facts ]; then
  facts | take "$W/facts/host" 644
  exit
fi
# What has to go goes first: that needs no room on the disk. Then what can fail, and none of it keeps an order away.
if [ -e "$W/facts/keys" ] && [ $((now - $(cat "$W/boxed"))) -ge 86400 ]; then rm -f "$W/facts/keys"; fi
# (who asks whether all is well, asks this file: an old one is no answer. The keeper writes it new all the time)
if [ -e "$W/box/well" ] && [ "$(age "$(stat -c %Y "$W/box/well")")" -ge 180 ]; then rm -f "$W/box/well"; fi
if [ -e "$W/box/idle" ] && [ "$(age "$(stat -c %Y "$W/box/idle")")" -ge 60 ]; then rm -f "$W/box/idle"; fi
# (made while this clock was ahead: until that time comes, no order would count. Once one was done, its number stands)
if [ ! -e "$W/orders.log" ] && [ "$(cat "$W/number")" -gt "$now" ]; then echo "$now" | take "$W/number" || true; fi
"${BASH_SOURCE[0]}" facts || echo 'house: it could not write down how it is'
words | take "$W/facts/words" 644 || true

# The first address every minute; the second one every other minute, in case the first is slow or away.
for a in "$(val ORDERS)" "$([ $((now / 60 % 2)) = 0 ] || val RESERVE)"; do
  [ -n "$a" ] || continue
  rm -f "$W/order.new"
  curl -fsSL --proto =https --proto-redir =https --max-redirs 3 -m 15 --max-filesize 4096 -H 'Accept: application/vnd.github.raw+json' -o "$W/order.new" "$a" 2>/dev/null || continue
  if ours "$W/order.new"; then
    # (one that waits is replaced by a newer one)
    [ "$(sed -n 's/^number //p' "$W/order.next" 2>/dev/null)" = "$N" ] || mv "$W/order.new" "$W/order.next"
    rm -f "$W/refused"
  elif [ "$WHY" != 'it is not newer than the last one' ]; then
    echo "$now $WHY" | take "$W/refused"
  fi
done
rm -f "$W/order.new"
[ ! -e "$W/order.next" ] || systemctl start --no-block house-order.service
