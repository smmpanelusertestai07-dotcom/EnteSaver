#!/bin/bash
# THE AGENT'S HAND AT AWS (HOUSE.txt, AWS): what the job "house" on GitHub does with one word.
#
#   job.sh [<word>]      without one: the word in order.txt
#
#   nothing              does nothing
#   up                   the test machine is made, or switched on when it is off; it switches itself off after 6 hours.
#                        up-small and up-tiny ask for a smaller kind
#   look                 how it is, until when it runs, what is left of the credit
#   again                off and on: when it hangs, or for 6 hours more
#   off                  switched off; its address, its keys and its disk stay
#   away                 all of it is taken back
#   again-now, off-now, away-now    the same, also while somebody plays there
#   guard                a machine that is past its clock is switched off (once an hour by itself)
#
# The machine without a clock, the one of a PAID plan and another commit than app.txt's are no words here: they are the
# owner's to say. The log of this job is public. So it shows the order, the steps and whether it was done, and nothing of
# the account: its number, the machine's address, the plan, the credit. All that aws.sh says goes out sealed, and only the
# agent's private file opens it: node house/house.mjs line <the text after SEALED>. After look, up and again the machine's
# box comes the same way. And the number and every address are masked before anything can print them, all the same.
# HOUSE_ACCOUNT is the one thing it needs: the account's number, a secret of the repository (login.sh says how). There
# is no key: GitHub signs a slip for this very job, and AWS gives a login of one hour for it.
set -euo pipefail
HERE=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
T=$(mktemp -d)
trap 'rm -rf "$T"' EXIT
umask 077
no() { # <why>
  echo "NOT DONE: $1"
  exit 1
}

WORD=${1:-}
[ -n "$WORD" ] || WORD=$(grep -vE '^[[:space:]]*(#|$)' "$HERE/order.txt" 2>/dev/null | sed -n 1p | tr -d '\r' || true)
[[ $WORD =~ ^([a-z]+(-[a-z]+)?)( [0-9]{1,12})?$ ]] || no 'the order is not one word of the list in job.sh'
WORD=${BASH_REMATCH[1]}
fact() { sed -n "s/^$1 //p" "$HERE/app.txt" 2>/dev/null | sed -n 1p || true; }
case $WORD in
  nothing) echo 'The order is: nothing.' && exit 0 ;;
  up | up-small | up-tiny)
    API=${HOUSE_API:-$(fact api)}
    [[ $API =~ ^https://[a-z0-9.-]+$ ]] || no 'app.txt says no address of a world'
    DO=(up --api "$API")
    case $WORD in *-*) DO+=(--size "${WORD#up-}") ;; esac ;;
  look | again | off | away | guard) DO=("$WORD") ;;
  again-now | off-now | away-now) DO=("${WORD%-now}" --now) ;;
  *) no "there is no order $WORD" ;;
esac
echo "The order is: $WORD."
# (a run that is repeated at GitHub has its old commit with it: the old order, the old scripts, the old app.txt)
if [ "$WORD" != guard ] && [[ ${GITHUB_RUN_ATTEMPT:-1} != 1 ]]; then
  no 'this is an old run that somebody has started once more, and an old order is not done again. Give the word anew (order.txt, with another number behind it)'
fi

# (as it was pasted: the number alone, or a line with it)
if [[ ! ${HOUSE_ACCOUNT:-} =~ (^|[^0-9])([0-9]{12})([^0-9]|$) ]]; then
  if [ "$WORD" = guard ]; then echo 'There is no login at AWS yet (login.sh), so there is no machine either.' && exit 0; fi
  no 'the secret HOUSE_ACCOUNT is not there, or is not the number of an account (login.sh says how it comes to GitHub)'
fi
NUMBER=${BASH_REMATCH[2]}
echo "::add-mask::$NUMBER"
echo "::add-mask::${NUMBER:0:4}-${NUMBER:4:4}-${NUMBER:8}"
[ -z "${HOUSE_API:-}" ] || { echo "::add-mask::$HOUSE_API" && echo "::add-mask::${HOUSE_API#https://}"; }

# ---- the login: GitHub's slip, and AWS's hour for it
[ -n "${ACTIONS_ID_TOKEN_REQUEST_URL:-}" ] && [ -n "${ACTIONS_ID_TOKEN_REQUEST_TOKEN:-}" ] || no 'GitHub gives this job no slip (id-token: write)'
# (through files: what stands in a command can be seen in the list of processes)
printf 'Authorization: bearer %s\n' "$ACTIONS_ID_TOKEN_REQUEST_TOKEN" >"$T/ask"
curl -fsS --retry 3 --retry-all-errors -m 30 -H "@$T/ask" -o "$T/slip" "$ACTIONS_ID_TOKEN_REQUEST_URL&audience=sts.amazonaws.com" || no 'GitHub gives no slip now'
jq -j '.value // empty' "$T/slip" >"$T/token"
[ -s "$T/token" ] || no 'GitHub gives no slip now'
echo "::add-mask::$(cat "$T/token")"
unset ACTIONS_ID_TOKEN_REQUEST_TOKEN ACTIONS_ID_TOKEN_REQUEST_URL
export AWS_PAGER='' AWS_CLI_ERROR_FORMAT=legacy AWS_EC2_METADATA_DISABLED=true AWS_DEFAULT_REGION=ap-south-1
if ! aws sts assume-role-with-web-identity --role-arn "arn:aws:iam::$NUMBER:role/house-agent" --role-session-name "house-${GITHUB_RUN_ID:-0}" --web-identity-token "file://$T/token" \
  --duration-seconds 3600 --query 'Credentials.[AccessKeyId,SecretAccessKey,SessionToken]' --output text >"$T/login" 2>"$T/err" </dev/null; then
  code=$(sed -nE 's/.*An error occurred \(([A-Za-z0-9._-]+)\).*/\1/p' "$T/err" | sed -n 1p)
  echo "AWS gives no login: ${code:-no answer}. This job is, in GitHub's words: $(jq -rR 'split(".")[1] | gsub("-"; "+") | gsub("_"; "/") | @base64d | fromjson | .sub' "$T/token" 2>/dev/null || echo unknown)"
  no 'login.sh, pasted once more, puts the login right; or the secret HOUSE_ACCOUNT has another number'
fi
read -r AWS_ACCESS_KEY_ID AWS_SECRET_ACCESS_KEY AWS_SESSION_TOKEN <"$T/login"
for x in "$AWS_ACCESS_KEY_ID" "$AWS_SECRET_ACCESS_KEY" "$AWS_SESSION_TOKEN"; do echo "::add-mask::$x"; done
export AWS_ACCESS_KEY_ID AWS_SECRET_ACCESS_KEY AWS_SESSION_TOKEN
rm -f "$T/ask" "$T/slip" "$T/token" "$T/login"
echo 'AWS has given a login of one hour.'

# ---- the word
covered() { # what aws.sh says is for the operator: here only which step it is at. Each address is masked before that all the same
  local l a
  while IFS= read -r l || [ -n "$l" ]; do
    while [[ $l =~ (^|[^0-9.-])([0-9]{1,3}([.-][0-9]{1,3}){3})($|[^0-9]) ]]; do
      a=${BASH_REMATCH[2]}
      grep -qxF -- "$a" "$T/seen" || { echo "$a" >>"$T/seen" && echo "::add-mask::$a"; }
      l=${l//"$a"/}
    done
    if [[ $l =~ ^[1-9]\ of\ [1-9]:\ [A-Za-z0-9\ .,\(\)]+$ ]]; then echo "  $l"; fi
  done
}
sealed() { # <file>: only the operator opens it
  local key
  key=$(sed -nE 's/^seal ([A-Za-z0-9+/]{43}=)$/\1/p' "$HERE/operator.txt")
  { printf '%s\nthe line of the job\n' "$key" && cat "$1"; } | node "$HERE/seal.mjs" seal
}
: >"$T/seen"
: >"$T/out"
failed=0
bash "$HERE/aws.sh" "${DO[@]}" 2>&1 | tee "$T/out" | covered || failed=1
grep '^HOUSE ' "$T/out" | tail -n 1 >"$T/line" || true
[ -s "$T/line" ] || no 'aws.sh has not said how it ended'
echo
echo "SEALED $(sealed "$T/out")"
case $WORD in
  look | up* | again*)
    host=$(awk '{print $3}' "$T/line")
    if [[ $host == *.* ]] && { curl -fsS -m 20 -o "$T/box" "https://$host/house/box" 2>/dev/null || curl -fsS -m 20 -o "$T/box" "http://$host/house/box" 2>/dev/null; } && grep -q '"state"' "$T/box"; then
      echo "THE BOX SEALED $(sealed "$T/box")"
    fi ;;
esac
# (nothing there is an answer too, when nothing was to be made)
if grep -q 'STOPPED at: .*: there is no machine$' "$T/line"; then
  case $WORD in look | off*) failed=0 ;; esac
fi
[ $failed = 0 ] || no "aws.sh stopped (above). The order was: $WORD"
echo "DONE: $WORD"
