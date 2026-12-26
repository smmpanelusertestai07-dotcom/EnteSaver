#!/bin/bash
# A MATCH HOST IN MUMBAI AT GOOGLE CLOUD (HOUSE.txt in this folder), in ONE paste of the account's owner in the browser
# shell of the provider, https://shell.cloud.google.com, on a phone. house.mjs paste writes the line. It may be pasted
# again at any time: what is there is left alone, what is missing is made, and it says again how the machine is.
#
#   google.sh up --api <https address> [--cores 8|4|2] [--host <name>] [--name g1] [--budget <a month>] [--project <id>]
#   google.sh look [--name g1] [--project <id>]      only says how the machine is
#   google.sh again [--name g1] [--project <id>]     switches it off and on, as with a switch, when it hangs
#   google.sh away [--name g1] [--project <id>]      takes back all that up has made
#
# up makes, in one project and nowhere else: a network of its own where only 80 and 443 come in, a fixed address, one
# machine that has no right in the account, and a budget that writes mails. The start text of the machine is start.sh of
# the same commit: nothing in it is secret, and no key is made here. It switches on three services (machines, budgets, and
# the one for bills that a budget needs), never upgrades an account, never changes which bill a project belongs to, and
# never touches another project.
# Its last line is for the chat: the machine's address, size and zone, nothing secret.
set -euo pipefail
HERE=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
REGION=asia-south1
NET=house

DOING='' MAILS='' NAME=g1 HOST='' API='' CORES=8 BUDGET='' P='' ZONE='' SIZE='' STEP='the start' SAID=''
T=$(mktemp -d)
bye() {
  local c=$?
  rm -rf "$T"
  [ $c = 0 ] || [ -n "$SAID" ] || end "STOPPED at: $STEP"
}
end() { # <how it is>: the last line, the same form whatever happened, without a mail address, the project and its number
  SAID=1
  printf '\n==== SEND THIS LINE TO THE CHAT ====\nHOUSE %s %s %s %s %s\n' "$NAME" "${HOST:--}" "${SIZE:--}" "${ZONE:--}" \
    "$(sed -E "s/[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+/<mail>/g; s/[0-9]{9,}/<number>/g${P:+; s/$P/<project>/g}" <<<"$1")"
}
stop() { # <why>, <what to do>
  printf '\nIt stops here: %s\n' "$1"
  [ -z "${2:-}" ] || echo "$2"
  end "STOPPED at: $STEP: $1"
  exit 1
}
step() {
  STEP=$1
  printf '\n%s\n' "$1"
}
usage() {
  echo "google.sh: $1" >&2
  sed -n 's/^#   google\.sh/  google.sh/p' "$HERE/google.sh" >&2
  SAID=1
  exit 2
}
trap bye EXIT

DOING=${1:-}
[ $# = 0 ] || shift
while [ $# -gt 0 ]; do
  [ $# -ge 2 ] || usage "what is $1 alone?"
  case $1 in
    --api) API=$2 ;; --cores) CORES=$2 ;; --host) HOST=$2 ;; --name) NAME=$2 ;; --budget) BUDGET=$2 ;; --project) P=$2 ;;
    *) usage "what is $1?" ;;
  esac
  shift 2
done
form() { [[ $2 =~ $3 ]] || usage "$1 has not the form it should have"; }
case $DOING in up | look | again | away) ;; *) usage 'up, look, again or away?' ;; esac
form --name "$NAME" '^[a-z][a-z0-9-]{0,28}[a-z0-9]$'
form --cores "$CORES" '^[248]$'
form --budget "$BUDGET" '^([1-9][0-9]{0,7})?$'
form --project "$P" '^([a-z][a-z0-9-]{4,28}[a-z0-9])?$'
form --host "$HOST" '^(([a-z0-9]([a-z0-9-]*[a-z0-9])?\.)+[a-z0-9]([a-z0-9-]*[a-z0-9])?)?$'
if [ "$DOING" = up ]; then form --api "$API" '^https://[a-z0-9.-]+$'; fi

G() { gcloud "$@" --project="$P" --quiet; }
C() { G compute "$@"; }
there() { C "$@" --format='value(name)' >/dev/null 2>&1; }
why() { # the provider's own words, in one line: what went wrong
  sed -nE 's/^(ERROR: )?(\(gcloud[^)]*\) )?//; /[A-Za-z]/p' "$T/err" | grep -v '^WARNING' | tail -n 4 | tr '\n' ' ' | cut -c 1-300
}
machine() { # where our machine is, its size, whether it runs, whose it is: nothing when there is none
  C instances list --filter="name=$NAME" --format='value[separator=" "](zone.basename(),machineType.basename(),status,labels.house)' 2>/dev/null | head -n 1
}

# ---- the project: the one that is asked for, else the one this shell is in, else the only one that has a bill
bill_of() { # yes, no, or unsure: the question itself is refused, and then the next step finds it out
  local b
  b=$(gcloud billing projects describe "$1" --format='value(billingEnabled)' --quiet 2>/dev/null) || b=unsure
  case $b in True) echo yes ;; unsure) echo unsure ;; *) echo no ;; esac
}
step '1 of 8: your project'
echo '(A window "Authorize" may come: press it.)'
ASKED=$P
[ -n "$P" ] || P=${DEVSHELL_PROJECT_ID:-$(gcloud config get-value project 2>/dev/null || true)}
HAS=
[ -z "$P" ] || HAS=$(bill_of "$P")
if [ -n "$ASKED" ]; then
  [ "$HAS" != no ] || stop 'this project has no bill' 'Nothing was made.'
elif [ "$HAS" != yes ]; then
  gcloud projects list --filter='lifecycleState=ACTIVE' --format='value(projectId)' --quiet >"$T/all" 2>"$T/err" || stop "the shell may not look into your account: $(why)" 'Press "Authorize" when it asks, and paste the line again.'
  : >"$T/yes"
  : >"$T/unsure"
  while read -r p; do echo "$p" >>"$T/$(bill_of "$p" </dev/null)"; done <"$T/all"
  WITH='with a bill'
  if [ ! -s "$T/yes" ] && [ -s "$T/unsure" ]; then
    WITH='that may have a bill'
    if ! grep -xF -- "$P" "$T/unsure" >"$T/yes"; then mv "$T/unsure" "$T/yes"; fi # (of these, the one that the shell is in)
  fi
  case $(wc -l <"$T/yes") in
    0) stop 'no project of this account has a bill yet: the trial is not open' 'Nothing was made. Open the trial first, then paste the same line again.' ;;
    1) P=$(cat "$T/yes") ;;
    *) stop "there are $(wc -l <"$T/yes") projects $WITH, and I do not guess" "Nothing was made. They are: $(tr '\n' ' ' <"$T/yes")" ;;
  esac
fi
echo 'Found. Nothing outside of this one project is touched.'

# ---- how it is, as far as the account can see it: what the machine says at its start, and whether its box is there
box() { curl -fsS -m 10 -o "$T/box" "https://$HOST/house/box" 2>/dev/null && grep -q '"state"' "$T/box"; }
said() { # the newest line of the machine's own program on its screen
  C instances get-serial-port-output "$NAME" --zone="$ZONE" 2>/dev/null | tr -d '\r' | sed -n 's/^.*house: //p' | tail -n 1 | cut -c 1-160
}
host_of() { sed -n 's/^HOST=//p' "$1" | head -n 1; }
wait_for_it() {
  local last='' now i
  for ((i = 0; i < ${TRIES:-90}; i++)); do
    if box; then
      echo 'It answers.'
      end "ready$MAILS"
      return
    fi
    now=$(said || true)
    [ -z "$now" ] || [ "$now" = "$last" ] || echo "  the machine: $now"
    last=${now:-$last}
    sleep "${PAUSE:-10}"
  done
  echo 'It does not answer yet. That is no harm: it goes on by itself.'
  end "NOT READY YET$MAILS, it says: ${last:-nothing}"
}

M=$(machine || true)
if [ -n "$M" ]; then read -r ZONE SIZE RUNS OURS <<<"$M"; fi
if [ -n "$M" ] && [ "${OURS:-}" != "$NAME" ]; then stop "there is a machine called $NAME that this line has not made" 'Nothing was changed.'; fi

if [ "$DOING" = look ] || [ "$DOING" = again ]; then
  if [ "$DOING" = look ]; then step 'How the machine is'; else step 'The machine is switched off and on'; fi
  [ -n "$M" ] || stop 'there is no machine' ''
  C instances describe "$NAME" --zone="$ZONE" --format='value(metadata.items.user-data)' >"$T/text" 2>/dev/null || true
  [ -n "$HOST" ] || HOST=$(host_of "$T/text")
  echo "It is $RUNS, a $SIZE in $ZONE."
  if [ "$DOING" = again ]; then
    # (reset, and not off and then on: a machine that is off gives its place in Mumbai away)
    if [ "$RUNS" = TERMINATED ]; then verb=start; else verb=reset; fi
    C instances $verb "$NAME" --zone="$ZONE" >/dev/null 2>"$T/err" || stop "it does not: $(why)" ''
    echo 'Done. It comes up by itself now (2 to 5 minutes).'
    wait_for_it
  elif box; then
    end ready
  else
    end "$RUNS, its box does not answer, it says: $(said || true)"
  fi
  exit 0
fi

if [ "$DOING" = away ]; then
  step 'Everything is taken back'
  if [ -n "$M" ]; then
    echo 'the machine (a minute or two)'
    C instances update "$NAME" --zone="$ZONE" --no-deletion-protection >/dev/null 2>"$T/err" || stop "its protection stays: $(why)" ''
    C instances delete "$NAME" --zone="$ZONE" --delete-disks=all >/dev/null 2>"$T/err" || stop "the machine stays: $(why)" ''
  fi
  if there addresses describe "$NAME" --region="$REGION"; then
    echo 'the address'
    C addresses delete "$NAME" --region="$REGION" >/dev/null 2>"$T/err" || stop "the address stays, and costs money: $(why)" ''
  fi
  if there networks describe "$NET" && [ -z "$(C instances list --filter='labels.house:*' --format='value(name)' 2>/dev/null)" ]; then
    echo 'the network'
    if there firewall-rules describe "$NET-web"; then C firewall-rules delete "$NET-web" >/dev/null 2>"$T/err" || stop "the network stays: $(why)" ''; fi
    if there networks subnets describe "$NET" --region="$REGION"; then C networks subnets delete "$NET" --region="$REGION" >/dev/null 2>"$T/err" || stop "the network stays: $(why)" ''; fi
    C networks delete "$NET" >/dev/null 2>"$T/err" || stop "the network stays: $(why)" ''
    echo '(The budget stays: it costs nothing, and its mails say when anything else does.)'
  fi
  SIZE='' ZONE=''
  end 'AWAY, nothing of it is left that costs money'
  exit 0
fi

# ---- up
key() { sed -n "s/^$1 \([A-Za-z0-9+/]\{43\}=\)\$/\1/p" "$HERE/operator.txt" 2>/dev/null || true; }
SEAL=$(key seal) SIGN=$(key sign)
COMMIT=$(git -C "$HERE" rev-parse FETCH_HEAD 2>/dev/null || true)
REPO=$(git -C "$HERE" config remote.origin.url || true)
[ -n "$SEAL" ] && [ -n "$SIGN" ] || stop 'this commit has no keys of the operator (operator.txt)' 'Nothing was made, and it is not your fault: send the line.'
[[ $COMMIT =~ ^[0-9a-f]{40}$ && $REPO =~ ^https://github\.com/[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$ ]] || stop 'this is not the folder that the line makes' 'Nothing was made. Paste the whole line.'

if [ -z "$M" ]; then
  step '2 of 8: machines and budgets are switched on (2 minutes)'
  G services enable compute.googleapis.com billingbudgets.googleapis.com cloudbilling.googleapis.com >/dev/null 2>"$T/err" || stop "it is refused: $(why)" 'Nothing was made.'

  step '3 of 8: how many cores the account may use'
  limits() { # (a service that was just switched on answers some minutes later)
    local i
    for ((i = 0; i < 20; i++)); do
      if C regions describe "$REGION" --flatten='quotas[]' --format='value[separator=" "](quotas.metric,quotas.limit,quotas.usage)' >"$T/region" 2>"$T/err" \
        && C project-info describe --flatten='quotas[]' --format='value[separator=" "](quotas.metric,quotas.limit,quotas.usage)' >"$T/project" 2>"$T/err"; then return 0; fi
      sleep "${PAUSE:-10}"
    done
    return 1
  }
  limits || stop "the limits cannot be read: $(why)" ''
  left() { awk -v m="$2" '$1 == m {print int($2 - $3); f = 1} END {if (!f) print 9999}' "$T/$1"; } # (no such limit: none)
  HERE_LEFT=$(left region T2D_CPUS) ALL_LEFT=$(left project CPUS_ALL_REGIONS)
  echo "In Mumbai $HERE_LEFT of the first kind, in all of the account $ALL_LEFT."
  # The best first: eight whole cores; two kinds whose eight are four faster cores with two threads each, which hold more
  # than four of the first kind; then four and two whole ones. (c3d's limit is not in the region's list: asking tells)
  KINDS=()
  for k in 't2d-standard-8 T2D_CPUS' 'c3d-highcpu-8 C3D_CPUS' 'c2d-highcpu-8 C2D_CPUS' 't2d-standard-4 T2D_CPUS' 't2d-standard-2 T2D_CPUS'; do
    n=${k% *} n=${n##*-}
    if [ "$n" -le "$CORES" ] && [ "$n" -le "$ALL_LEFT" ] && [ "$n" -le "$(left region "${k#* }")" ]; then KINDS+=("${k% *}"); fi
  done
  [ ${#KINDS[@]} -gt 0 ] || stop "the account may use too few cores (Mumbai $HERE_LEFT, all $ALL_LEFT)" 'Nothing was made.'

  step '4 of 8: a network where only the game comes in'
  there networks describe "$NET" || C networks create "$NET" --subnet-mode=custom >/dev/null 2>"$T/err" || stop "$(why)" ''
  there networks subnets describe "$NET" --region="$REGION" || C networks subnets create "$NET" --network="$NET" --region="$REGION" --range=10.20.0.0/24 >/dev/null 2>"$T/err" || stop "$(why)" ''
  there firewall-rules describe "$NET-web" || C firewall-rules create "$NET-web" --network="$NET" --direction=INGRESS --allow=tcp:80,tcp:443 --source-ranges=0.0.0.0/0 --target-tags="$NET" >/dev/null 2>"$T/err" || stop "$(why)" ''
fi

step '5 of 8: an address that stays'
# (PREMIUM: a player's packets go over the provider's own lines from near him on. An address cannot change its level later)
NEW='' NAMED=$HOST
if ! there addresses describe "$NAME" --region="$REGION"; then
  C addresses create "$NAME" --region="$REGION" --network-tier=PREMIUM >/dev/null 2>"$T/err" || stop "$(why)" ''
  NEW=1
fi
IP=$(C addresses describe "$NAME" --region="$REGION" --format='value(address)' 2>"$T/err") || stop "$(why)" ''
form 'the address' "$IP" '^[0-9]{1,3}(\.[0-9]{1,3}){3}$'
# (a name that leads to an address without anybody setting it up; another one can follow by an order: HOUSE.txt)
[ -n "$HOST" ] || HOST=${IP//./-}.sslip.io
echo "$IP"

step '6 of 8: the machine'
if [ -n "$M" ]; then
  C instances describe "$NAME" --zone="$ZONE" --format='value(metadata.items.user-data)' >"$T/text" 2>/dev/null || true
  [ -z "$(host_of "$T/text")" ] || HOST=$(host_of "$T/text")
  echo 'It is there already.'
  [ "$RUNS" != TERMINATED ] || C instances start "$NAME" --zone="$ZONE" >/dev/null 2>"$T/err" || stop "it does not start: $(why)" ''
else
  own=${REPO#https://github.com/}
  own=${own%.git}
  file=LoneWolfArena/server/house/orders/$NAME.txt
  # (start.mjs fills in the same form, and house.mjs text shows it. What leaves a machine at this level costs from the first GB on: 0)
  sed -e "s|@NAME@|$NAME|g; s|@HOST@|$HOST|; s|@API@|$API|; s|@REPO@|$REPO|; s|@COMMIT@|$COMMIT|; s|@CORES@||; s|@FREE_GB@|0|; s|@HOURS@||; s|@CERTS@||" \
    -e "s|@SEAL@|$SEAL|; s|@SIGN@|$SIGN|; s|@ORDERS@|https://raw.githubusercontent.com/$own/main/$file|; s|@RESERVE@|https://api.github.com/repos/$own/contents/$file?ref=main|" "$HERE/start.sh" >"$T/text"
  ! grep -qE '@[A-Z_]+@' "$T/text" || stop 'the start text is not whole' ''
  made='' tried='' fault=''
  for kind in "${KINDS[@]}"; do
    net=(--subnet="$NET" --address="$NAME" --network-tier=PREMIUM)
    [[ $kind != c3d-* ]] || net=(--network-interface="subnet=$NET,address=$NAME,network-tier=PREMIUM,nic-type=GVNIC") # (it knows no other card)
    how='no room'
    for z in a b c; do
      echo "$kind, zone $z ..."
      if C instances create "$NAME" --zone="$REGION-$z" --machine-type="$kind" \
        --image-family=ubuntu-2404-lts-amd64 --image-project=ubuntu-os-cloud --boot-disk-size=20GB --boot-disk-type=pd-balanced \
        "${net[@]}" --tags="$NET" --labels="house=$NAME" \
        --no-service-account --no-scopes --metadata=block-project-ssh-keys=TRUE,serial-port-enable=FALSE --metadata-from-file="user-data=$T/text" \
        --deletion-protection --restart-on-failure >/dev/null 2>"$T/err"; then
        made=1 ZONE=$REGION-$z SIZE=$kind
        break 2
      fi
      # (no room in this zone: the next one; a limit: the next kind. All else is a fault that another try does not mend,
      # unless it is about one of the two kinds that not every account may have)
      if grep -qiE 'quota' "$T/err"; then how='a limit' && break; fi
      if ! grep -qiE 'RESOURCE_POOL_EXHAUSTED|enough resources|does not exist in zone|STOCKOUT' "$T/err"; then
        [[ $kind != t2d-* ]] || { fault=1 && break 2; }
        how='refused' && break
      fi
    done
    tried+="${tried:+, }$kind $how"
  done
  if [ -z "$made" ]; then
    said=$(why) left='The address stays, and costs a little every hour.'
    # (an address without a machine costs money. One that was there before this line is not its to take away)
    if [ -n "$NEW" ] && C addresses delete "$NAME" --region="$REGION" >/dev/null 2>&1; then HOST=$NAMED left='Nothing is left that costs money.'; fi
    [ -z "$fault" ] || stop "$said" "$left Send the line."
    stop "Mumbai has none now ($tried): $said" "$left Paste the same line again in an hour."
  fi
  echo "Made: $SIZE in $ZONE."
fi

step '7 of 8: a budget that writes you mails'
# (it stops nothing. What is used counts also while a credit pays for it: else no mail would come before the credit is gone)
bill=$(gcloud billing projects describe "$P" --format='value(billingAccountName)' --quiet 2>/dev/null || true)
bill=${bill#billingAccounts/}
money=$(gcloud billing accounts describe "$bill" --format='value(currencyCode)' --quiet 2>/dev/null || true)
[ -n "$BUDGET" ] || case $money in INR) BUDGET=20000 ;; USD) BUDGET=220 ;; esac
if [ -n "$(gcloud billing budgets list --billing-account="$bill" --billing-project="$P" --filter='displayName=house' --format='value(name)' --quiet 2>/dev/null)" ]; then
  echo 'It is there already.'
elif [ -n "$BUDGET" ] && gcloud billing budgets create --billing-account="$bill" --billing-project="$P" --display-name=house --budget-amount="$BUDGET$money" --filter-projects="projects/$P" \
  --credit-types-treatment=exclude-all-credits --calendar-period=month --threshold-rule=percent=0.25 --threshold-rule=percent=0.5 --threshold-rule=percent=0.75 --threshold-rule=percent=1.0 --quiet >/dev/null 2>"$T/err"; then
  echo "Mails at a quarter, a half, three quarters and all of $BUDGET $money a month."
else
  echo 'It did not work. The machine does not need it. The last line says it, too.'
  MAILS=' (no budget could be made)'
fi

step '8 of 8: the machine sets itself up (5 to 15 minutes)'
echo 'You may close this now. The same line again says how far it is.'
wait_for_it
