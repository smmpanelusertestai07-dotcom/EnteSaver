#!/bin/bash
# A MATCH HOST IN MUMBAI AT AWS (HOUSE.txt in this folder), in ONE paste of the account's owner in the browser shell of
# the provider, CloudShell. It may be pasted again at any time: what is there is left alone, what is missing is made, and
# it says again how the machine is. For tests, on the provider's Free plan.
#
#   aws.sh up --api <https address> [--hours N | --no-clock] [--size large|small|tiny] [--commit <hash>] [--host <name>] [--name a1] [--paid]
#   aws.sh look [--name a1]      only says how the machine is, and what it costs
#   aws.sh again [--name a1] [--now] [--paid]     switched off and on: one that hangs, or whose time is nearly over
#   aws.sh off [--name a1] [--now]      switched off; its address, its keys and its disk stay, and cost a little
#   aws.sh away [--name a1] [--now]     takes back all that up has made
#   aws.sh guard                 switches off every machine of ours that is past its clock (job.sh asks it every hour)
#
# up makes, in Mumbai and nowhere else: a group of rules where only 80 and 443 come in, a fixed address, and one machine
# that has no right in the account. Each carries the tag wolf-house=<name>, and nothing without that tag is ever changed
# or taken away. The start text of the machine is start.sh of the same commit: nothing in it is secret, and no key is
# made here. The match server is that of the commit in app.txt, and of no other place, unless --commit is said.
# A machine switches ITSELF off (not away) N hours after each start, 6 without a word; --no-clock is for the one machine
# that real players use, and for no other. off, again and away stop while somebody plays there; --now does it all the same.
# On an account that can be charged it stops, and also when AWS does not say which plan it is or how much credit is left,
# unless --paid is said. It never touches organizations, support plans, bills, users or keys: some of these end the Free
# plan for good.
# Its last line is for the chat: the machine's address, size and zone, nothing secret.
set -euo pipefail
HERE=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
# shellcheck source=cloud.sh
. "$HERE/cloud.sh"

DOING='' NAME=a1 HOST='' API='' SIZED=large PAID='' COMMIT='' HOURS='' NOCLOCK='' ATONCE='' ZONE='' SIZE='' SAID='' MORE=''
T=$(mktemp -d)
exec 3>&1 # (a key may come while a call's own words go nowhere: what has to be said then goes here. So 3 is for nothing else)
bye() {
  local c=$?
  exec >&3
  rm -rf "$T"
  [ $c = 0 ] || [ -n "$SAID" ] || end "STOPPED at: $STEP"
}
by_a_key() { # Ctrl+C, or the window is closed
  exec >&3
  [ -n "$SAID" ] || {
    printf '\nIt was stopped by a key. What is there by now stays, and may cost. The same line again goes on.\n'
    end "STOPPED by a key at: $STEP"
  }
  exit 130
}
end() { # <how it is>: the last line, the same form whatever happened
  SAID=1
  printf '\n==== SEND THIS LINE TO THE CHAT ====\nHOUSE %s %s %s %s %s\n' "$NAME" "${HOST:--}" "${SIZE:--}" "${ZONE:--}" "$(clean <<<"$1")"
}
usage() {
  printf 'The line did not arrive whole. Nothing was made. Paste it once more, only once, and then press Enter.\n\naws.sh: %s\n' "$1" >&2
  sed -n 's/^#   aws\.sh/  aws.sh/p' "$HERE/aws.sh" >&2
  NAME=- HOST=''
  end "STOPPED at: the start: the line did not arrive whole: $(tr '\n' ' ' <<<"$1" | cut -c 1-120)"
  exit 2
}
trap bye EXIT
trap by_a_key INT TERM HUP

DOING=${1:-}
[ $# = 0 ] || shift
while [ $# -gt 0 ]; do
  case $1 in
    --paid) PAID=1 && shift && continue ;;
    --now) ATONCE=1 && shift && continue ;;
    --no-clock) NOCLOCK=1 && shift && continue ;;
  esac
  [ $# -ge 2 ] || usage "what is $1 alone?"
  case $1 in
    --api) API=$2 ;; --size) SIZED=$2 ;; --host) HOST=$2 ;; --name) NAME=$2 ;; --hours) HOURS=$2 ;; --commit) COMMIT=$2 ;;
    *) usage "what is $1?" ;;
  esac
  shift 2
done
form() { [[ $2 =~ $3 ]] || usage "$1 has not the form it should have"; }
case $DOING in up | look | again | off | away | guard) ;; *) usage 'up, look, again, off, away or guard?' ;; esac
form --name "$NAME" '^[a-z][a-z0-9-]{0,28}[a-z0-9]$'
form --size "$SIZED" '^(large|small|tiny)$'
form --host "$HOST" '^(([a-z0-9]([a-z0-9-]*[a-z0-9])?\.)+[a-z0-9]([a-z0-9-]*[a-z0-9])?)?$'
form --commit "$COMMIT" '^([0-9a-f]{40})?$'
form --hours "$HOURS" '^([1-9]|[1-6][0-9]|7[0-2])?$'
[ -z "$HOURS" ] || [ -z "$NOCLOCK" ] || usage '--hours and --no-clock: which one?'
[ -n "$HOURS$NOCLOCK" ] || HOURS=6
if [ "$DOING" = up ]; then form --api "$API" '^https://[a-z0-9.-]+$'; fi
# (what the Free plan may have, the best first. Two processors each; 4, 8 and 2 GB of memory, the tiny one 1 GB)
case $SIZED in large) KINDS=(c7i-flex.large m7i-flex.large t3.small) ;; small) KINDS=(t3.small) ;; tiny) KINDS=(t3.micro) ;; esac

# ---- asking AWS (cloud.sh)
E() { A ec2 "$@"; }
ask() { # <ec2 ...>: the answer is in GOT, a refusal ends it all
  GOT=$(E "$@" 2>"$T/err") || refused "$NOW_LEFT"
}
soon() { # <ec2 ...>: what was made a moment ago is not seen everywhere at once (eventual consistency): some tries more
  local i
  for ((i = 0; i < 6; i++)); do
    [ $i = 0 ] || nap 5
    ! E "$@" 2>"$T/err" || return 0
    case $(code) in *.NotFound) ;; *) return 1 ;; esac
  done
  return 1
}
# ---- what is ours: all of it carries this tag
MINE="Name=tag:wolf-house,Values=$NAME"
tag() { echo "ResourceType=$1,Tags=[{Key=wolf-house,Value=$NAME},{Key=Name,Value=house-$NAME}${2:-}]"; }
LIVE='Name=instance-state-name,Values=pending,running,stopping,stopped'
# (CLOCK: after how many hours it switches itself off, none, or None when no tag says it)
ID='' RUNS='' BORN='' CLOCK='' ALLOC='' IP='' ON='' ADDRESSES=0
ours() { # our machine and our address, as long as there is one: more than one of a kind is said, for each costs
  ask describe-instances --filters "$MINE" "$LIVE" --query "Reservations[].Instances[].[InstanceId,InstanceType,Placement.AvailabilityZone,State.Name,LaunchTime,Tags[?Key=='wolf-house-hours'].Value|[0]]"
  sort <<<"$GOT" | sed '/^$/d' >"$T/machines"
  find_address
  ID='' RUNS='' BORN='' CLOCK=''
  # (the one that has the address, else the first one)
  local one n
  one=$(awk 'NR == FNR {on[$3]; next} $1 in on {print; exit}' "$T/addresses" "$T/machines")
  read -r ID SIZE ZONE RUNS BORN CLOCK <<<"${one:-$(sed -n 1p "$T/machines")}" || true
  [ -z "$ID" ] || ! grep -qF -- "$ID" "$T/addresses" || read -r ALLOC IP ON <<<"$(grep -F -- "$ID" "$T/addresses")"
  n=$(wc -l <"$T/machines")
  if [ "$n" -gt 1 ]; then
    echo "$n machines are there, and not one: each of them costs. The line with away takes all of them back. Send the line."
    MORE+=" ($n MACHINES, each costs: away takes all back)"
  fi
  if [ "$ADDRESSES" -gt 1 ]; then
    echo "$ADDRESSES addresses are there, and not one: each of them costs a little. The line with away takes all of them back."
    MORE+=" ($ADDRESSES ADDRESSES, each costs)"
  fi
}
find_address() {
  ask describe-addresses --filters "$MINE" --query 'Addresses[].[AllocationId,PublicIp,InstanceId]'
  sort <<<"$GOT" | sed '/^$/d' >"$T/addresses"
  ADDRESSES=$(wc -l <"$T/addresses")
  ALLOC='' IP='' ON=''
  read -r ALLOC IP ON <"$T/addresses" || true
}
host_of() { # the name that the machine's own start text has
  E describe-instance-attribute --instance-id "$ID" --attribute userData --query UserData.Value 2>/dev/null | base64 -d 2>/dev/null | sed -n 's/^HOST=//p' | sed -n 1p || true
}
look_at() { # how one machine is, and why, in RUNS and WHY: nothing as long as AWS does not know it itself
  RUNS='' WHY=''
  if ! GOT=$(E describe-instances --instance-ids "$ID" --query 'Reservations[].Instances[].[State.Name,StateReason.Message]' 2>"$T/err"); then
    case $(code) in *.NotFound | NoAnswer | RequestLimitExceeded | Throttling* | Internal* | *Unavailable) return 0 ;; esac
    refused "$NOW_LEFT"
  fi
  read -r RUNS WHY <<<"$GOT" || true
}
until_it_is() { # <state> [<seconds>]: waits for it, five minutes at most
  local i start=$SECONDS most=${2:-300}
  for ((i = 0; i < most / 5 && SECONDS - start < most; i++)); do
    look_at
    [ "$RUNS" != "$1" ] || return 0
    case $RUNS in shutting-down | terminated) echo "${WHY:-no reason is told}" >"$T/err" && return 1 ;; esac
    nap 5
  done
  echo "after $((most / 60)) minutes it is still ${RUNS:-unknown}" >"$T/err"
  return 1
}
switched_on() { # a machine that is off, or on its way there
  NOW_LEFT='The machine and its address are there, and cost. The same line again goes on.'
  if [ "$RUNS" = stopping ]; then until_it_is stopped 600 || stop "the machine does not switch off: $(why)" 'Wait 10 minutes. Then paste the same line again.'; fi
  E start-instances --instance-ids "$ID" >/dev/null 2>"$T/err" || refused 'The machine is there, and is off. Its address and its disk cost a little.'
  until_it_is running || stop "the machine does not start: $(why)" 'Send the line.'
  BORN=$(date -u +%Y-%m-%dT%H:%M:%SZ)
}

stops() { # <id ...>: told to switch off, and off. (A system that hangs is given some minutes by AWS, and is then cut off)
  local what=$ID
  E stop-instances --instance-ids "$@" >/dev/null 2>"$T/err" || refused 'The machine runs on, and costs.'
  for ID in "$@"; do until_it_is stopped 600 || stop "the machine does not switch off: $(why)" 'It may still run, and cost. Wait 10 minutes. Then paste the same line again.'; done
  ID=$what
}
# (India has the same time all year. Said so, it needs no list of time zones on the machine)
when() { echo "$(TZ=IST-5:30 date -d "@$1" '+%d %b %H:%M') Indian time ($(date -u -d "@$1" '+%H:%M') UTC)"; }
own_clock() { # <when it was started> <its tag>: when it switches itself off, in unix seconds; nothing when it has no clock
  local s
  s=$(date -u -d "$1" +%s 2>/dev/null) || return 0
  if [[ $2 =~ ^[1-9][0-9]?$ ]]; then echo $((s + $2 * 3600)); fi
}
clock() { # says it
  local end
  end=$(own_clock "$BORN" "$CLOCK")
  if [ -n "$end" ] && [ "$RUNS" = running ]; then echo "It switches itself off at $(when "$end"), $CLOCK hours after its start. The word again gives it $CLOCK hours more."
  elif [ "$RUNS" = running ]; then echo 'IT HAS NO CLOCK: it runs, and costs, until somebody switches it off.'; fi
}

# ---- does anybody play there? It says it itself (/house/idle, keeper.mjs), as long as its front is up
hears() { curl -fsS -m 5 -o "$T/heard" "$1" 2>/dev/null; }
nobody_plays() { # yes when it says so, and when nothing at all answers there: then nobody can. WHY else
  local i
  WHY='somebody plays on it now, or a result still waits there'
  for ((i = 0; i < 3; i++)); do
    [ $i = 0 ] || nap 5
    if [ -n "$HOST" ]; then
      if { hears "https://$HOST/house/idle" || hears "http://$HOST/house/idle"; } && grep -q '^idle' "$T/heard"; then return 0; fi
      if box || { hears "http://$HOST/house/box" && grep -q '"state"' "$T/heard"; }; then return 1; fi
    fi
  done
  # (an order may have given it another name since: then something answers at its address, and it is not known what it does)
  if [ -n "$IP" ] && curl -sS -m 5 -o /dev/null "http://$IP/" 2>/dev/null; then WHY='something answers there, and does not say whether anybody plays (another name? --host)' && return 1; fi
}
in_peace() { # <what stays as it is>: stops here while somebody plays, unless --now
  [ "$RUNS" = running ] && [ -z "$ATONCE" ] || return 0
  nobody_plays || stop "$WHY" "$1 Wait until the match is over. With --now at the end of the line it is done all the same, and the match ends."
}

# ---- the plan, and the money (list prices in Mumbai, in US dollars, read on 25 Dec 2026)
agreed() { # <what is there now>: nothing that costs by the hour begins on a PAID plan without --paid, nor when that is not known, nor on a Free plan without credit
  local anyway='With --paid at the end of the line it goes on all the same.'
  [ -n "$PLAN" ] || [ -n "$PAID" ] || stop 'AWS does not say which plan this account has, and on a PAID one a machine costs money' "$1 Send the line. $anyway"
  [ "$PLAN" != PAID ] || [ -n "$PAID" ] || stop 'this account is on the PAID plan: AWS can charge money for a machine' "$1 Send the line. We go on only when we have agreed on the costs."
  [ "$PLAN" != FREE ] || [ -n "$LEFT" ] || [ -n "$PAID" ] || stop 'AWS does not say how much credit is left, and without credit it would close the account' "$1 Send the line. $anyway"
  if [ "$PLAN" = FREE ] && [ -n "$LEFT" ] && awk -v left="$LEFT" 'BEGIN { exit !(left < 1) }'; then
    stop 'the Free plan of this account has no credit left: with a machine AWS would close the account' "$1 Send the line."
  fi
}
cost() { # all that is ours, and not only the first one
  local days=''
  # (the plan has a last day of its own, whatever is left of the credit)
  [ -z "$UNTIL" ] || days=$((($(date -u -d "$UNTIL" +%s) - $(date -u +%s)) / 86400))
  awk -v id="$ID" -v runs="$RUNS" -v clock="$CLOCK" -v addresses="$ADDRESSES" -v left="$LEFT" -v plan="$PLAN" -v ends="$UNTIL" -v days="$days" "$RUPEES"'
  BEGIN { hour["c7i-flex.large"] = 0.08479; hour["m7i-flex.large"] = 0.10075; hour["t3.small"] = 0.0224; hour["t3.micro"] = 0.0112 }
  { n++; if (!($2 in hour)) strange = 1
    if (($1 == id ? runs : $4) != "stopped") { m += hour[$2] * 730; if ($2 ~ /^t3/) slow = 1 } }
  END {
    if (!n || strange) exit
    a = addresses * 0.005 * 730; d = n * 0.0912 * 10; all = m + a + d
    if (m) printf "Day and night, at Rs 93 a dollar and with 18 %% GST: %s %s, %s %s, disk %s, together about %s a month (%s an hour). At AWS: %.0f US dollars a month before tax (%.3f an hour).\n", (n > 1 ? n " machines" : "machine"), rs(m), (addresses > 1 ? addresses " addresses" : "address"), rs(a), rs(d), rs(all), rs(all / 730), all, all / 730
    printf "Switched off, address and disk still cost: about %s a day, %s a month (%.1f US dollars). Only away ends that.\n", rs((a + d) / 730 * 24), rs(a + d), a + d
    if (m && clock + 0) printf "From a start until its clock switches it off: about %s (%.2f US dollars).\n", rs(all / 730 * clock), all / 730 * clock
    printf "What leaves it: 100 GB a month are free, then %s a GB (0.1093 US dollars).\n", rs(0.1093)
    if (slow) print "This kind is for looking, not for many players: after hard work it goes on slowly, and it never costs more for it."
    if (plan == "FREE") print "On the Free plan this is taken from the credit. Is the credit gone, AWS closes the account."
    if (plan != "FREE" || left == "") exit
    lasts = left / (all / 730 * 24)
    if (days != "" && lasts > days) printf "The credit would last longer than the plan: AWS closes the account on %s.\n", ends
    else printf "The credit is enough for about %d days %s.\n", lasts, (m ? "day and night" : "if it stays off")
  }' "$T/machines"
}

# ---- how it is, as far as one can see it from outside: what the machine says at its start, and whether its box is there
box() { curl -fsS -m 5 -o "$T/box" "https://$HOST/house/box" 2>/dev/null && grep -q '"state"' "$T/box"; }
said() { # the newest line of the machine's own program on its screen
  AWS_MAX_ATTEMPTS=1 E get-console-output --cli-connect-timeout 5 --cli-read-timeout 10 --instance-id "$ID" --latest --query Output 2>/dev/null | tr -d '\r' | LC_ALL=C sed -n 's/^.*house: //p' | tail -n 1 | LC_ALL=C tr -cd '[:print:]\n' | cut -c 1-160
}
wait_for_it() {
  local last='' now i
  # (by the clock, from the paste on: after 20 minutes without a key AWS closes the shell, and the last line with it)
  for ((i = 0; i < ${TRIES:-90} && SECONDS < ${UNTIL_SECOND:-900}; i++)); do
    if box; then
      echo 'It answers.'
      end "ready$NOTE$MORE"
      return
    fi
    now=$(said || true)
    [ -z "$now" ] || [ "$now" = "$last" ] || echo "  the machine: $now"
    last=${now:-$last}
    nap 10
  done
  echo 'It does not answer yet. That is no harm: it goes on by itself. In 10 minutes the same line says more.'
  end "NOT READY YET$NOTE$MORE, it says: ${last:-nothing}"
}

# ---- up, before anything is asked: is this the folder that the line makes?
if [ "$DOING" = up ]; then
  key() { sed -n "s/^$1 \([A-Za-z0-9+/]\{43\}=\)\$/\1/p" "$HERE/operator.txt" 2>/dev/null || true; }
  SEAL=$(key seal) SIGN=$(key sign)
  # (a whole checkout has HEAD; the folder that the line makes has only what it has fetched)
  THIS=$(git -C "$HERE" rev-parse -q --verify HEAD 2>/dev/null || git -C "$HERE" rev-parse -q --verify FETCH_HEAD 2>/dev/null || true)
  REPO=$(git -C "$HERE" config remote.origin.url || true)
  [ -n "$SEAL" ] && [ -n "$SIGN" ] || stop 'this commit has no keys of the operator (operator.txt)' 'Nothing was made, and it is not your fault: send the line.'
  [[ $THIS =~ ^[0-9a-f]{40}$ && $REPO =~ ^https://github\.com/[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$ ]] || stop 'this is not the folder that the line makes' 'Nothing was made. Paste the whole line.'
  if [ -z "$COMMIT" ]; then
    COMMIT=$(sed -n 's/^commit //p' "$HERE/app.txt" 2>/dev/null || true)
    case $COMMIT in '' | this) COMMIT=$THIS ;; esac
  fi
  [[ $COMMIT =~ ^[0-9a-f]{40}$ ]] || stop 'app.txt does not say which commit the match server is of' 'Nothing was made, and it is not your fault: send the line.'
  # (a machine that cannot fetch it would only cost: is it there, and is all in it that a machine needs?)
  if [ "$COMMIT" != "$THIS" ]; then
    parts=(LoneWolfArena/server/{house/machine,match,world})
    if ! git -C "$HERE" fetch -q --no-write-fetch-head --depth 1 --filter=blob:none origin "$COMMIT" 2>/dev/null \
      || [ "$(git -C "$HERE" ls-tree --full-tree --name-only "$COMMIT" "${parts[@]}" 2>/dev/null | wc -l)" != ${#parts[@]} ]; then
      stop "the repository has no match server for a machine at commit ${COMMIT:0:12}" 'Nothing was made, and it is not your fault: send the line.'
    fi
  fi
  step '1 of 7: your account'
  echo "The match server is that of commit ${COMMIT:0:12}. Its box opens with the operator's key ${SEAL:0:8}."
elif [ "$DOING" = look ]; then step 'How the machine is'
elif [ "$DOING" = again ]; then step 'The machine is started anew'
elif [ "$DOING" = off ]; then step 'The machine is switched off'
elif [ "$DOING" = guard ]; then NAME=all && step 'Is a machine past its clock?'
else step 'Everything is taken back'; fi

command -v aws >/dev/null || stop 'this is not the shell of AWS' 'Open CloudShell in the AWS console, and paste the line there.'
A sts get-caller-identity --query UserId >/dev/null 2>"$T/err" || refused ''

if [ "$DOING" = guard ]; then
  # (the second belt: a machine that is on an hour after its own clock did not go off by itself. One without a word about
  # its clock was made by hand, and has the usual six hours; "none" is the one for players)
  ask describe-instances --filters Name=tag-key,Values=wolf-house Name=instance-state-name,Values=pending,running \
    --query "Reservations[].Instances[].[InstanceId,LaunchTime,Tags[?Key=='wolf-house-hours'].Value|[0],Tags[?Key=='wolf-house'].Value|[0]]"
  sort <<<"$GOT" | sed '/^$/d' >"$T/run"
  now=$(date -u +%s) over='' on='' ids=()
  while read -r i born hours name; do
    [ "$hours" != None ] || hours=6
    end=$(own_clock "$born" "$hours")
    if [ -z "$end" ]; then on+=" $name (no clock)"
    elif [ "$now" -ge $((end + 3600)) ]; then over+=" $name" && ids+=("$i")
    else on+=" $name (until $(when "$end"))"; fi
  done <"$T/run"
  if [ ${#ids[@]} -gt 0 ]; then
    echo "past its clock, and still on:$over"
    E stop-instances --instance-ids "${ids[@]}" >/dev/null 2>"$T/err" || refused 'It runs on, and costs.'
  fi
  end "GUARD: ${over:+switched off, for it was past its clock:$over. }on:${on:- nothing}"
  exit 0
fi

if [ "$DOING" = away ]; then
  NOW_LEFT='Nothing was taken back yet, and what is there goes on costing.'
  waits() { # <what>, <ec2 describe-... with the query for its ids>: until nothing of it is there, some minutes at most
    local i what=$1
    shift
    for ((i = 0; i < 60; i++)); do
      ask "$@"
      [ -n "$GOT" ] || return 0
      nap 5
    done
    stop "$what is not gone yet, and may cost" 'Wait 10 minutes. Then paste the same line again.'
  }
  takes() { # <id>, <ec2 ...>: tries for a minute or two, for AWS lets go of a thing a little later than it says
    local i
    for ((i = 0; i < 24; i++)); do
      ! E "${@:2}" >/dev/null 2>"$T/err" || return 0
      case $(code) in *.NotFound) return 0 ;; DependencyViolation | *.InUse) nap 5 ;; *) return 1 ;; esac
    done
    return 1
  }
  still_used() { # <group>: it does not go. What uses it may be a machine, made by hand and without our tag, and that costs
    local users=''
    cp "$T/err" "$T/group"
    ask describe-instances --filters "Name=instance.group-id,Values=$1" "$LIVE" --query 'Reservations[].Instances[].[InstanceId]'
    users=$GOT
    ask "${all[@]}"
    users=$(printf '%s\n%s\n' "$users" "$GOT" | sort -u | tr '\n' ' ' | sed 's/^ *//; s/ *$//')
    [ -z "$users" ] || stop "a machine still uses our group, and costs: $users" 'This line has not made it, or it is new. Send the line.'
    cp "$T/group" "$T/err"
    refused 'Only a group of rules is left. It costs nothing.'
  }
  all=(describe-instances --filters "$MINE" 'Name=instance-state-name,Values=pending,running,shutting-down,stopping,stopped' --query 'Reservations[].Instances[].[InstanceId]')
  ask describe-instances --filters "$MINE" Name=instance-state-name,Values=running --query 'Reservations[].Instances[].[InstanceId]'
  if [ -n "$GOT" ] && [ -z "$ATONCE" ]; then
    given=$HOST
    while read -r ID; do
      # (its address, if AWS says it; the name from its start text, unless the line says another one)
      IP=$(E describe-instances --instance-ids "$ID" --query 'Reservations[].Instances[].[PublicIpAddress]' 2>/dev/null || true)
      [[ $IP =~ ^[0-9.]+$ ]] || IP=''
      HOST=${given:-$(host_of)} RUNS=running
      in_peace 'Nothing was taken back, and it goes on costing.'
    done <<<"$GOT"
    HOST='' ID=''
  fi
  ask "${all[@]}"
  if [ -n "$GOT" ]; then
    echo 'the machine and its disk (a minute or two)'
    mapfile -t ids <<<"$GOT"
    E terminate-instances --instance-ids "${ids[@]}" >/dev/null 2>"$T/err" || refused 'The machine stays, and costs. Paste the same line again later.'
    NOW_LEFT='The machine is told to go. It and its address may still be there, and cost. Paste the same line again.'
    waits 'the machine' "${all[@]}"
  fi
  NOW_LEFT='The machine is gone. Its address may still be there, and costs a little. Paste the same line again.'
  ask describe-addresses --filters "$MINE" --query 'Addresses[].[AllocationId]'
  if [ -n "$GOT" ]; then
    echo 'the address'
    mapfile -t ids <<<"$GOT"
    for i in "${ids[@]}"; do takes "$i" release-address --allocation-id "$i" || refused 'The address stays, and costs. Paste the same line again later.'; done
  fi
  NOW_LEFT='The machine and its address are taken back. It is not sure yet that nothing else is left. Paste the same line again.'
  ask describe-security-groups --filters "$MINE" --query 'SecurityGroups[].[GroupId]'
  if [ -n "$GOT" ]; then
    echo 'the group'
    mapfile -t ids <<<"$GOT"
    for i in "${ids[@]}"; do takes "$i" delete-security-group --group-id "$i" || still_used "$i"; done
  fi
  # (what a thing says at its end is not enough: AWS is asked once more for all that could cost)
  waits 'the machine' "${all[@]}"
  waits 'a disk' describe-volumes --filters "$MINE" --query 'Volumes[].[VolumeId]'
  waits 'the address' describe-addresses --filters "$MINE" --query 'Addresses[].[AllocationId]'
  # (one with another name is not this line's to take, but it costs)
  NOW_LEFT="Nothing of $NAME is left. If there is one with another name, it costs."
  ask describe-instances --filters Name=tag-key,Values=wolf-house "$LIVE" --query "Reservations[].Instances[].[Tags[?Key=='wolf-house'].Value|[0]]"
  others=$GOT
  ask describe-addresses --filters Name=tag-key,Values=wolf-house --query "Addresses[].[Tags[?Key=='wolf-house'].Value|[0]]"
  others=$(printf '%s\n%s\n' "$others" "$GOT" | sort -u | tr '\n' ' ' | sed 's/^ *//; s/ *$//')
  if [ -n "$others" ]; then
    echo "Nothing of $NAME is left. But this is still there, and costs: $others"
    end "AWAY, nothing of it is left. STILL THERE, and costs: $others"
    exit 0
  fi
  echo 'Nothing of ours is left in Mumbai, and nothing of ours costs any more. (What somebody made by hand, without our tag or in another region, this line does not see.)'
  end 'AWAY, nothing of ours is left, nothing of ours costs'
  exit 0
fi

ours
GIVEN=$HOST
if [ -n "$ID" ]; then
  h=$(host_of)
  HOST=${h:-${HOST:-${IP:+${IP//./-}.sslip.io}}}
  [ "$DOING" = up ] || HOST=${GIVEN:-$HOST} # (an order may have given the machine another name since)
fi

if [ "$DOING" != up ]; then
  if [ -z "$ID" ]; then
    [ -z "$ALLOC" ] || stop 'there is no machine, but its address is left, and costs a little every hour' 'The line with away takes it back.'
    stop 'there is no machine' ''
  fi
  echo "It is $RUNS, a $SIZE in $ZONE. Its address: ${IP:-none}"
  if [ "$DOING" = look ]; then
    clock
    plan
    cost
    if [ -z "$ON" ] || [ "$ON" != "$ID" ]; then end "$RUNS, but its address is not on it$NOTE$MORE: up puts it there"
    elif [ "$RUNS" != running ]; then end "$RUNS$NOTE$MORE: the word again switches it on"
    elif box; then end "ready$NOTE$MORE"
    else end "$RUNS, its box does not answer$NOTE$MORE, it says: $(said || true)"; fi
    exit 0
  fi
  if [ "$DOING" = off ]; then
    mapfile -t ids < <(awk '$4 != "stopped" {print $1}' "$T/machines")
    if [ ${#ids[@]} -gt 0 ]; then
      in_peace 'It runs on, and costs.'
      stops "${ids[@]}"
    fi
    sed -i -E 's/\t(pending|running|stopping)\t/\tstopped\t/' "$T/machines"
    RUNS=stopped
    plan
    cost
    end "OFF$NOTE$MORE. Its address, its keys and its disk stay, and cost a little: the word again switches it on, away ends the cost"
    exit 0
  fi
  plan
  case $RUNS in
    running)
      in_peace 'It runs on as it was.'
      if [[ $CLOCK =~ ^[0-9]+$ ]]; then
        # (off and on, and not only a restart: its own clock and that of the guard both begin anew)
        agreed 'It runs on until its clock switches it off.'
        stops "$ID"
        RUNS=stopped
        switched_on
      else
        E reboot-instances --instance-ids "$ID" >/dev/null 2>"$T/err" || refused 'The machine is as it was.'
        # (it goes on for a moment, and what answers then is not the new start)
        for ((i = 0; i < 12; i++)); do box || break; nap 5; done
      fi ;;
    stop*)
      agreed 'It is off, and stays off. Its address and its disk cost a little.'
      switched_on ;;
  esac
  echo 'Done. It comes up by itself now (2 to 5 minutes).'
  clock
  wait_for_it
  exit 0
fi

# ---- up
plan
if [ -z "$ID" ]; then
  [ "$PLAN$ENDS" != FREEEXPIRED ] || stop 'the Free plan of this account is over' 'Nothing was made. Send the line.'
  agreed 'Nothing was made.'
  # (a new account may have less than one machine needs, and then every order is refused. AWS's own word for it: L-1216C47A)
  cores=$(A service-quotas get-service-quota --service-code ec2 --quota-code L-1216C47A --query Quota.Value 2>/dev/null || true)
  if [[ ! $cores =~ ^[0-9]+(\.[0-9]+)?$ ]]; then echo 'AWS does not say how many processors this account may use. The order for the machine will tell.'
  elif [ "${cores%.*}" -lt 2 ]; then stop "AWS lets this account use ${cores%.*} processor thread(s), and a machine of ours needs 2" 'Nothing was made. It is not your fault, and waiting alone does not help: login.sh asks AWS for 8, or says how to ask. Send the line.'
  else echo "Processor threads that this account may use: ${cores%.*}. A machine of ours needs 2."; fi

  step '2 of 7: the network that AWS has ready in Mumbai'
  NONE='Nothing was made.'
  net() { # the network in VPC, and in GOT its parts where a machine can stand
    ask describe-vpcs --filters Name=is-default,Values=true --query 'Vpcs[].[VpcId]'
    VPC=$GOT
    [ -z "$VPC" ] || ask describe-subnets --filters "Name=vpc-id,Values=$VPC" Name=default-for-az,Values=true Name=state,Values=available --query 'Subnets[].[AvailabilityZone,SubnetId]'
  }
  net
  if [ -z "$VPC" ]; then
    echo 'It is not there. I let AWS make it: it costs nothing.'
    if ! E create-default-vpc >/dev/null 2>"$T/err" && [ "$(code)" != DefaultVpcAlreadyExists ]; then refused "$NONE"; fi
    NONE='Only the network was made: it costs nothing.' NOW_LEFT=$NONE
    for ((i = 0; i < 12; i++)); do
      net
      [ -z "$GOT" ] || break
      nap 5
    done
    [ -n "$GOT" ] || stop 'the new network is not to be seen yet' "$NONE Wait 5 minutes. Then paste the same line again."
  fi
  [ -n "$GOT" ] || stop 'the network of this account has no part where a machine can stand' "$NONE Send the line."
  sort <<<"$GOT" >"$T/nets"

  step '3 of 7: only the game comes in'
  group() { ask describe-security-groups --filters "$MINE" "Name=vpc-id,Values=$VPC" --query 'SecurityGroups[].[GroupId]'; }
  group
  if [ -z "$GOT" ]; then
    if GOT=$(soon create-security-group --group-name "house-$NAME" --description 'The match host: 80 and 443 come in, nothing else' --vpc-id "$VPC" \
      --tag-specifications "$(tag security-group)" --query GroupId 2>"$T/err"); then :
    elif [ "$(code)" = InvalidGroup.Duplicate ]; then
      cp "$T/err" "$T/twice"
      group # (another window was quicker; and else it is somebody else's)
      [ -n "$GOT" ] || { cp "$T/twice" "$T/err" && refused "$NONE"; }
    else refused "$NONE"; fi
  fi
  GROUP=${GOT%%$'\n'*}
  for p in 80 443; do
    soon authorize-security-group-ingress --group-id "$GROUP" --protocol tcp --port $p --cidr 0.0.0.0/0 >/dev/null 2>"$T/err" || [ "$(code)" = InvalidPermission.Duplicate ] || refused 'Nothing is left that costs money.'
  done
  # (a group that was there before may have a port that was opened by hand)
  if ! GOT=$(E describe-security-group-rules --filters "Name=group-id,Values=$GROUP" --query 'SecurityGroupRules[?!IsEgress].[IpProtocol,FromPort,ToPort]' 2>/dev/null); then
    echo 'Ports 80 and 443 are open. AWS does not say whether another one is.'
  else
    open=$(awk 'NF && !($1 == "tcp" && $2 == $3 && ($2 == 80 || $2 == 443)) {print ($1 == "-1" ? "all" : $1 " " $2 "-" $3)}' <<<"$GOT" | sort -u | tr '\n' ' ' | sed 's/ $//')
    if [ -z "$open" ]; then echo 'Ports 80 and 443. No other one, and no login from outside.'
    else
      echo "Ports 80 and 443. But somebody has opened more in this group: $open"
      MORE+=" (the group has more open: $open)"
    fi
  fi

  step '4 of 7: the picture of the machine (Ubuntu 24.04)'
  IMAGE=$(A ssm get-parameter --name /aws/service/canonical/ubuntu/server/24.04/stable/current/amd64/hvm/ebs-gp3/ami-id --query Parameter.Value 2>/dev/null || true)
  if [[ ! $IMAGE =~ ^ami-[0-9a-f]+$ ]]; then
    # (the list is another service, which a new account may not have yet. The same pictures, by the number of their maker)
    ask describe-images --owners 099720109477 --filters 'Name=name,Values=ubuntu/images/hvm-ssd-gp3/ubuntu-noble-24.04-amd64-server-*' Name=state,Values=available --query 'Images[].[CreationDate,ImageId]'
    IMAGE=$(sort <<<"$GOT" | awk 'END {print $2}')
  fi
  [[ $IMAGE =~ ^ami-[0-9a-f]+$ ]] || stop 'AWS shows no picture of Ubuntu 24.04' 'Nothing is left that costs money. Send the line.'
  echo 'Found.'
fi

step '5 of 7: an address that stays'
NEW=''
if [ -n "$ID" ] && [ -z "$ALLOC" ]; then stop 'the machine is there, but its address is gone' 'The line with away takes the machine back. Then paste this line again: it makes a new one.'; fi
if [ -z "$ALLOC" ]; then
  NOW_LEFT='An address may have been made, and then it costs a little. The same line again finds it; the line with away takes it back.'
  for i in 1 2 3; do
    # (once each time: AWS does not know a repeated order for an address, and gives a second one)
    if GOT=$(AWS_MAX_ATTEMPTS=1 E allocate-address --domain vpc --tag-specifications "$(tag elastic-ip)" --query '[AllocationId,PublicIp]' 2>"$T/err"); then
      read -r ALLOC IP <<<"$GOT"
      break
    fi
    case $(code) in
      RequestLimitExceeded | Throttling*) [ "$i" != 3 ] || refused '' ;;
      NoAnswer | Unknown | Internal* | *Unavailable) # (was the answer lost, and not the order?)
        cp "$T/err" "$T/lost"
        nap 10
        find_address
        [ -z "$ALLOC" ] || break
        cp "$T/lost" "$T/err"
        refused "$NOW_LEFT" ;;
      *) refused '' ;;
    esac
    nap 10
  done
  ADDRESSES=1
  NEW=1
fi
[[ $IP =~ ^[0-9]{1,3}(\.[0-9]{1,3}){3}$ ]] || stop 'AWS gave an address that is none' 'The line with away takes it back. Send the line.'
# (a name that leads to an address without anybody setting it up; another one can follow by an order: HOUSE.txt)
[ -n "$HOST" ] || HOST=${IP//./-}.sslip.io
echo "$IP"

step '6 of 7: the machine'
if [ -n "$ID" ]; then
  echo 'It is there already.'
  case $RUNS in stop*) agreed 'It is off, and stays off. Its address and its disk cost a little.' ;; esac
  case $RUNS in
    stop*) switched_on ;;
    pending)
      NOW_LEFT='The machine and its address are there, and cost. The same line again goes on.'
      until_it_is running || stop "the machine does not start: $(why)" 'Wait 10 minutes. Then paste the same line again.' ;;
  esac
else
  own=${REPO#https://github.com/}
  own=${own%.git}
  file=LoneWolfArena/server/house/orders/$NAME.txt
  # (start.mjs fills in the same form, and house.mjs text shows it. 100 GB a month leave a machine here without a price)
  sed -e "s|@NAME@|$NAME|g; s|@HOST@|$HOST|; s|@API@|$API|; s|@REPO@|$REPO|; s|@COMMIT@|$COMMIT|; s|@CORES@||; s|@FREE_GB@|100|; s|@HOURS@|$HOURS|; s|@CERTS@||" \
    -e "s|@SEAL@|$SEAL|; s|@SIGN@|$SIGN|; s|@ORDERS@|https://raw.githubusercontent.com/$own/main/$file|; s|@RESERVE@|https://api.github.com/repos/$own/contents/$file?ref=main|" "$HERE/start.sh" >"$T/text"
  return_it() {
    if [ -n "$NEW" ] && E release-address --allocation-id "$ALLOC" >/dev/null 2>&1; then HOST=$GIVEN LEFTOVER='Nothing is left that costs money.'; fi
  }
  give_up() { # LEFTOVER: what is left. An address without a machine costs money; one that was there before is not this line's to take away
    LEFTOVER='The address stays, and costs a little every hour. The line with away takes it back.'
    # (was the answer lost, and not the order? Then a machine may stand there, and it needs its address)
    case $(code) in NoAnswer | Unknown | Internal* | *Unavailable) ;; *) return_it && return ;; esac
    nap 10
    if ! E describe-instances --filters "$MINE" "$LIVE" --query 'Reservations[].Instances[].[InstanceId]' >"$T/there" 2>/dev/null; then echo '?' >"$T/there"; fi
    if [ -s "$T/there" ]; then LEFTOVER='A machine may have been made all the same, and then it costs. The same line again finds it.'
    else return_it; fi
  }
  if grep -qE '@[A-Z_]+@' "$T/text" || [ "$(wc -c <"$T/text")" -gt 16384 ]; then LEFTOVER='' && return_it && stop 'the start text is not whole, or too long' "$LEFTOVER Send the line."; fi
  launch() { # <kind> <subnet> [<token>]
    local credit=()
    # (a t3 kind is "unlimited" by itself, and then hard work costs more than its price)
    case $1 in t3.*) credit=(--credit-specification CpuCredits=standard) ;; esac
    soon run-instances --image-id "$IMAGE" --instance-type "$1" --count 1 --subnet-id "$2" --security-group-ids "$GROUP" --no-associate-public-ip-address \
      --block-device-mappings 'DeviceName=/dev/sda1,Ebs={VolumeSize=10,VolumeType=gp3,Encrypted=true,DeleteOnTermination=true}' \
      --metadata-options HttpTokens=required,HttpPutResponseHopLimit=1,HttpEndpoint=enabled "${credit[@]}" --instance-initiated-shutdown-behavior stop --user-data "file://$T/text" \
      --tag-specifications "$(tag instance ",{Key=wolf-house-hours,Value=${HOURS:-none}}")" "$(tag volume)" "$(tag network-interface)" ${3:+--client-token "$3"} --query 'Instances[].[InstanceId]'
  }
  NOW_LEFT='The address stays, and costs a little every hour. A machine may be there too. The same line again goes on; the line with away takes all back.'
  # (AWS answers an order that it knows with the old machine, also when that one was ended by hand. So those that have ended,
  # as long as AWS still shows them, and the hour, make another order)
  ended=$(E describe-instances --filters "$MINE" Name=instance-state-name,Values=shutting-down,terminated --query 'Reservations[].Instances[].[InstanceId]' 2>/dev/null | sort | tr '\n' ' ' || true)
  hour=$(date -u +%Y%m%d%H)
  tried=''
  for kind in "${KINDS[@]}"; do
    how='not there'
    E describe-instance-type-offerings --location-type availability-zone --filters "Name=instance-type,Values=$kind" --query 'InstanceTypeOfferings[].[Location]' >"$T/zones" 2>/dev/null || : >"$T/zones"
    while read -r -u 4 z sub; do
      if [ -s "$T/zones" ] && ! grep -qxF -- "$z" "$T/zones"; then continue; fi
      echo "$kind, zone $z ..."
      # (the same word for the same order: AWS takes it once in each zone. Two windows in two zones: see below)
      token=house-$(printf '%s %s %s %s %s' "$NAME" "$kind" "$GROUP" "$hour" "$ended" | sha256sum | cut -c 1-40)
      ID=$(launch "$kind" "$sub" "$token") || ID=''
      if [ -n "$ID" ]; then
        look_at
        case "$RUNS $WHY" in 'shutting-down '*UserInitiated* | 'terminated '*UserInitiated*) ID=$(launch "$kind" "$sub") || ID='' ;; esac
      elif [[ $(code) =~ ^Idempotent(ParameterMismatch|InstanceTerminated)$ ]]; then
        cp "$T/err" "$T/twice"
        nap 20
        ask describe-instances --filters "$MINE" "$LIVE" --query 'Reservations[].Instances[].[InstanceId]'
        if [ -n "$GOT" ]; then # (its own address goes back, the other window's machine has one)
          [ -z "$NEW" ] || E release-address --allocation-id "$ALLOC" >/dev/null 2>&1 || true
          HOST=$GIVEN
          cp "$T/twice" "$T/err"
          refused ''
        fi
        ID=$(launch "$kind" "$sub") || ID='' # (an old order had this word, and nothing of it is there)
      fi
      if [ -n "$ID" ]; then
        SIZE=$kind ZONE=$z
        break 2
      fi
      # (no room in this zone: the next one. Not on this plan: the next kind. All else is a fault that another try does not mend)
      if grep -qiE 'free (tier|plan)' "$T/err"; then how='not on this plan' && break; fi
      case $(code) in
        InsufficientInstanceCapacity) how='no room' ;;
        Unsupported) how='not there' ;;
        *)
          give_up
          refused "$LEFTOVER" ;;
      esac
    done 4<"$T/nets"
    tried+="${tried:+, }$kind $how"
  done
  if [ -z "$ID" ]; then
    give_up
    w=$(why)
    case $tried in *'no room'*) NOW='Paste the same line again in an hour.' ;; *) NOW='Send the line.' ;; esac
    stop "Mumbai has none for this account now ($tried). AWS says: ${w:-nothing}" "$LEFTOVER It is not your fault. $NOW"
  fi
  NOW_LEFT='The machine and its address are there, and cost. The same line again goes on.'
  if ! until_it_is running; then
    case $RUNS in
      shutting-down | terminated) LEFTOVER='The address stays, and costs. The line with away takes it back.' && return_it ;;
      *) LEFTOVER='The machine and its address are there, and cost. The same line again goes on.' ;;
    esac
    stop "AWS made the machine, and it did not start: $(why)" "$LEFTOVER Send the line."
  fi
  # (another window may have made one in another zone meanwhile. The older one stays: so the later of the two always sees it)
  ask describe-instances --filters "$MINE" "$LIVE" --query 'Reservations[].Instances[].[LaunchTime,InstanceId]'
  first=$(sort <<<"$GOT" | awk 'NR == 1 {print $2}')
  if [ -n "$first" ] && [ "$first" != "$ID" ]; then
    E terminate-instances --instance-ids "$ID" >/dev/null 2>"$T/err" || refused 'Two machines are there, and each costs. The line with away takes both back.'
    LEFTOVER='The machine of this window is taken back.' SIZE='' ZONE=''
    if [ -n "$NEW" ]; then E release-address --allocation-id "$ALLOC" >/dev/null 2>&1 && HOST=$GIVEN || LEFTOVER+=' Its address stays, and costs a little: the line with away takes it back.'; fi
    stop 'another window has made this machine just now' "$LEFTOVER Close the other window. Wait 5 minutes. Then paste the same line again."
  fi
  [ "$(grep -c . <<<"$GOT")" -le 1 ] || MORE+=' (another window has made one too: look in 10 minutes)'
  BORN=$(date -u +%Y-%m-%dT%H:%M:%SZ) CLOCK=${HOURS:-none}
  echo "$ID $SIZE $ZONE running" >"$T/machines"
  echo "Made: $SIZE in $ZONE."
fi
if [ "$ON" != "$ID" ]; then
  soon associate-address --instance-id "$ID" --allocation-id "$ALLOC" >/dev/null 2>"$T/err" || refused 'The machine and its address are there, and cost. The same line again goes on; the line with away takes them back.'
  echo 'It has its address.'
fi
RUNS=running
clock
cost

step '7 of 7: the machine sets itself up (5 to 15 minutes)'
echo 'You may close this now. The same line again says how far it is.'
wait_for_it
