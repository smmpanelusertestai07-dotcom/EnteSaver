#!/bin/bash
# THE AGENT'S LOGIN AT AWS (HOUSE.txt, AWS), in ONE paste of the account's owner in CloudShell, logged in as the root user,
# with the mail address that opened the account. It may be pasted again at any time: what is right is left alone.
#
#   login.sh              makes the login, closes what a new account leaves open, and says how the account is
#   login.sh away         takes the agent's login away; the protections stay, for they cost nothing
#   login.sh away all     also sets the protections back to what AWS has by itself
#
# There is no password and no key: nothing that could be lost. The agent's orders run on GitHub, in the job "house" of
# .github/workflows/lonewolf-arena.yml. GitHub signs a slip that says for which repository and which branch the job
# runs, and AWS gives a login of one hour for it: only to this repository (github.txt), and only to its branch main.
# What that login may do is agent_policy.json, twice: as its rights, and as the ceiling (permissions boundary) that no
# other right can lift. It has no way to change its own rights, to make a user or a key, or to reach the bills. Nothing
# here starts a machine or costs money, and no machine gets a right in the account: it needs none.
# Its last lines are the one thing that is left for the owner: the number of the account goes to GitHub as a secret. It is
# no key, but the repository is public.
set -euo pipefail
HERE=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
# shellcheck source=cloud.sh
. "$HERE/cloud.sh"
T=$(mktemp -d)
SAID='' CHANGED=0 LATER=0 WHY='' HOW=''
exec 3>&1 # (a key may come while a call's own words go nowhere: what has to be said then goes here)
bye() {
  local c=$?
  exec >&3
  rm -rf "$T"
  [ $c = 0 ] || [ -n "$SAID" ] || end "STOPPED at: $STEP"
}
by_a_key() {
  exec >&3
  [ -n "$SAID" ] || {
    printf '\nIt was stopped by a key. Nothing of it costs money. The same line again goes on.\n'
    end "STOPPED by a key at: $STEP"
  }
  exit 130
}
end() {
  SAID=1
  printf '\n==== SEND THIS LINE TO THE CHAT ====\nLOGIN %s\n' "$(clean <<<"$1")"
}
trap bye EXIT
trap by_a_key INT TERM HUP
case "$*" in '' | away | 'away all') ;; *) stop 'the line did not arrive whole' 'Nothing was changed. Paste it once more, only once, and then press Enter.' ;; esac
[ $# -gt 0 ] || echo 'This takes about a minute. It starts no machine and costs nothing. Do not close the window until it says READY.'

I() { A iam "$@"; }
did() { CHANGED=$((CHANGED + 1)) && echo "  done now: $1"; }
was() { echo "  it was so already: $1"; }
later() { # <what>: a new account may not have this service yet. That is no reason to stop, and it is said at the end
  LATER=$((LATER + 1))
  echo "  NOT YET: $1. AWS says: $(why | clean)"
}
things() { if [ "$1" = 1 ]; then echo '1 thing was'; else echo "$1 things were"; fi; }
no_machine() { # <what is missing> <what to do>: the login stands, but until this is there no machine can start
  WHY+="${WHY:+, }$1"
  HOW+="  - $1: $2"$'\n'
}
TOMORROW='paste the same line again tomorrow.'
gone() { case $(code) in NoSuchEntity* | NotFound* | *.NotFound) ;; *) return 1 ;; esac; }
same() { [ "$(jq -Sc . <<<"$1" 2>/dev/null)" = "$(jq -Sc . "$2")" ]; }
soon() { # <iam ...>: what was made a moment ago is not seen everywhere at once. What AWS says is in ANSWER
  local i
  for i in 1 2 3 4 5 6 7 8; do
    ! ANSWER=$(I "$@" 2>"$T/err") || return 0
    case $(code) in NoSuchEntity | MalformedPolicyDocument | ConcurrentModification*) nap 5 ;; *) return 1 ;; esac
  done
  return 1
}

step '1: who you are, and for which repository'
command -v aws >/dev/null && command -v jq >/dev/null || stop 'this is not the shell of AWS' 'Open CloudShell in the AWS console, and paste the line there.'
WHO=$(A sts get-caller-identity --query '[Account,Arn]' 2>"$T/err") || refused 'Nothing was changed.'
read -r NUMBER ARN <<<"$WHO"
[[ $NUMBER =~ ^[0-9]{12}$ ]] || stop 'AWS does not say which account this is' 'Nothing was changed. Send the line.'
[ "$ARN" = "arn:aws:iam::$NUMBER:root" ] || stop 'you are not logged in as the root user' 'Nothing was changed. Log out. Log in with "Root user" and the mail address that opened the account. Open CloudShell, and paste the same line again.'
echo 'You are the owner of this account (root user).'
ROLE=house-agent GITHUB=token.actions.githubusercontent.com
PROVIDER=arn:aws:iam::$NUMBER:oidc-provider/$GITHUB POLICY=arn:aws:iam::$NUMBER:policy/$ROLE
TAG=Key=wolf-house,Value=login

# ---- away
if [ $# -gt 0 ]; then
  step '2: is there still something that the login is needed for?'
  ask() { GOT=$(A ec2 "$@" 2>"$T/err") || refused 'Nothing was changed.'; }
  ask describe-instances --filters Name=tag-key,Values=wolf-house Name=instance-state-name,Values=pending,running,stopping,stopped --query 'Reservations[].Instances[].[InstanceId]'
  THERE=$GOT
  ask describe-addresses --filters Name=tag-key,Values=wolf-house --query 'Addresses[].[AllocationId]'
  [ -z "$THERE$GOT" ] || stop 'a machine or an address of the game is still there, and costs' "Nothing was changed. First take it back with this line, and then paste the same line again:
  bash $HERE/aws.sh away"
  echo 'No machine and no address of the game is there.'

  step "3: the agent's login"
  if I get-role --role-name $ROLE >/dev/null 2>"$T/err"; then
    for p in $(I list-attached-role-policies --role-name $ROLE --query 'AttachedPolicies[].PolicyArn'); do
      I detach-role-policy --role-name $ROLE --policy-arn "$p" 2>"$T/err" || refused 'The login is still there.'
    done
    for p in $(I list-role-policies --role-name $ROLE --query 'PolicyNames[]'); do
      I delete-role-policy --role-name $ROLE --policy-name "$p" 2>"$T/err" || refused 'The login is still there.'
    done
    I delete-role --role-name $ROLE 2>"$T/err" || refused 'The login is still there, without a right.'
    did 'the login is gone'
  else gone || refused 'Nothing was changed.'; was 'there is no login of the agent'; fi
  if I get-policy --policy-arn "$POLICY" >/dev/null 2>"$T/err"; then
    for v in $(I list-policy-versions --policy-arn "$POLICY" --query 'Versions[?!IsDefaultVersion].VersionId'); do
      I delete-policy-version --policy-arn "$POLICY" --version-id "$v" 2>"$T/err" || refused 'The login is gone, its list of rights is still there.'
    done
    I delete-policy --policy-arn "$POLICY" 2>"$T/err" || refused 'The login is gone, its list of rights is still there.'
    did 'its list of rights is gone'
  else gone || refused 'The login is gone.'; was 'there is no list of rights'; fi
  # (AWS's trust in GitHub goes only when this script has made it: something else may use it)
  if ours=$(I list-open-id-connect-provider-tags --open-id-connect-provider-arn "$PROVIDER" --query "Tags[?Key=='wolf-house'].Value" 2>"$T/err"); then
    if [ "$ours" = login ]; then
      I delete-open-id-connect-provider --open-id-connect-provider-arn "$PROVIDER" 2>"$T/err" || refused 'The login is gone.'
      did 'AWS trusts no orders from GitHub any more'
    else echo '  It stays that AWS trusts GitHub: somebody else has set that up. Without a login it opens nothing.'; fi
  else gone || refused 'The login is gone.'; was 'AWS trusts no orders from GitHub'; fi

  if [ "$*" = 'away all' ]; then
    step '4: the protections, as AWS has them by itself'
    A ec2 disable-ebs-encryption-by-default >/dev/null 2>"$T/err" && did 'new disks in Mumbai are not encrypted without a word' || later 'encryption of new disks'
    A ec2 modify-instance-metadata-defaults --http-tokens no-preference --http-put-response-hop-limit=-1 >/dev/null 2>"$T/err" && did 'what a machine in Mumbai knows about itself is given out as AWS does it by itself' || later 'what a machine knows about itself'
    A s3control delete-public-access-block --account-id "$NUMBER" >/dev/null 2>"$T/err" && did 'files may be made public again' || later 'the lock on public files'
  else echo && echo 'The protections stay (in Mumbai new disks are encrypted and machines keep their own secrets; no file can be made public): they cost nothing.'; fi
  page=$(git -C "$HERE" config remote.origin.url 2>/dev/null | sed -nE 's#^(https://github\.com/[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+)$#\1#p' | sed 's/\.git$//' || true)
  cat <<S

ONE THING IS LEFT, AT GITHUB: delete the secret HOUSE_ACCOUNT (the bin beside its name). It opens nothing now, but as long
as it is there the look at the machine, once an hour, fails and turns red for all to see:
  ${page:-the page of the project}/settings/secrets/actions
S
  end "AWAY: the agent has no login any more. $(things $CHANGED) changed"
  exit 0
fi

fact() { sed -nE "s/^$1 ([0-9-]+)$/\1/p" "$HERE/github.txt" 2>/dev/null || true; }
REPO_ID=$(fact repository) OWNER_ID=$(fact owner) MADE=$(fact made)
[[ $REPO_ID =~ ^[0-9]+$ && $OWNER_ID =~ ^[0-9]+$ && $MADE =~ ^20[0-9]{2}-[0-9]{2}-[0-9]{2}$ ]] || stop 'this commit does not say which repository it is (github.txt)' 'Nothing was changed, and it is not your fault: send the line.'
REPO=$(git -C "$HERE" config remote.origin.url || true)
[[ $REPO =~ ^https://github\.com/([A-Za-z0-9_.-]+)/([A-Za-z0-9_.-]+)$ ]] || stop 'this is not the folder that the line makes' 'Nothing was changed. Paste the whole line.'
OWNER=${BASH_REMATCH[1]} NAME=${BASH_REMATCH[2]%.git}
# (GitHub's own spelling of the name, and whether the numbers are its: a copy of the repository has others. No answer is no harm)
if curl -fsS -m 15 "https://api.github.com/repos/$OWNER/$NAME" -o "$T/repo" 2>/dev/null && read -r id by full < <(jq -r '"\(.id) \(.owner.id) \(.full_name)"' "$T/repo" 2>/dev/null); then
  [ "$id $by" = "$REPO_ID $OWNER_ID" ] || stop 'the repository of this line is another one than github.txt says' 'Nothing was changed, and it is not your fault: send the line.'
  OWNER=${full%%/*} NAME=${full#*/}
fi
echo "The agent's orders may come only from github.com/$OWNER/$NAME, and only from its branch main."
# (how GitHub names a job's repository and branch, "sub": for one made after 15 July 2026, and for one that was renamed or
# moved since, with the numbers beside the names; for an older one without them. Only the right one is let in: the form
# without numbers would open to whoever takes the name one day. docs.github.com, OpenID Connect reference)
if [[ $MADE > 2026-07-15 ]]; then SUB="repo:$OWNER@$OWNER_ID/$NAME@$REPO_ID:ref:refs/heads/main"; else SUB="repo:$OWNER/$NAME:ref:refs/heads/main"; fi

# ---- the login
step "2: the agent's login: no password, no key"
jq -n --arg p "$PROVIDER" --arg g "$GITHUB" --arg sub "$SUB" --arg id "$REPO_ID" --arg owner "$OWNER_ID" '{Version: "2012-10-17", Statement: [{Effect: "Allow", Principal: {Federated: $p}, Action: "sts:AssumeRoleWithWebIdentity",
  Condition: {StringEquals: {"\($g):aud": "sts.amazonaws.com", "\($g):sub": $sub, "\($g):repository_id": $id, "\($g):repository_owner_id": $owner, "\($g):ref": "refs/heads/main"}}}]}' >"$T/trust"
jq -c . "$HERE/agent_policy.json" >"$T/policy" 2>/dev/null || stop 'the list of rights is not whole' 'Nothing was changed, and it is not your fault: send the line.'
LEFT_NOW='Nothing of it costs money. The same line again goes on.'

if GOT=$(I get-open-id-connect-provider --open-id-connect-provider-arn "$PROVIDER" --query 'ClientIDList[]' 2>"$T/err"); then
  if grep -qwF sts.amazonaws.com <<<"$GOT"; then was 'AWS trusts orders from our GitHub project'
  else
    I add-client-id-to-open-id-connect-provider --open-id-connect-provider-arn "$PROVIDER" --client-id sts.amazonaws.com 2>"$T/err" || refused "$LEFT_NOW"
    did 'AWS trusts orders from our GitHub project'
  fi
else
  gone || refused 'Nothing was changed.'
  I create-open-id-connect-provider --url "https://$GITHUB" --client-id-list sts.amazonaws.com --tags "$TAG" >/dev/null 2>"$T/err" || refused 'Nothing was changed.'
  did 'AWS trusts orders from our GitHub project'
fi

if v=$(I get-policy --policy-arn "$POLICY" --query Policy.DefaultVersionId 2>"$T/err"); then
  GOT=$(aws iam get-policy-version --policy-arn "$POLICY" --version-id "$v" --query PolicyVersion.Document --output json --region "$REGION" 2>"$T/err" </dev/null) || refused "$LEFT_NOW"
  if same "$GOT" "$T/policy"; then was 'what it may do: only our small machine in Mumbai'
  else
    # (AWS keeps five of them at most)
    for v in $(I list-policy-versions --policy-arn "$POLICY" --query 'Versions[?!IsDefaultVersion].VersionId'); do
      I delete-policy-version --policy-arn "$POLICY" --version-id "$v" 2>"$T/err" || refused "$LEFT_NOW"
    done
    I create-policy-version --policy-arn "$POLICY" --policy-document "file://$T/policy" --set-as-default >/dev/null 2>"$T/err" || refused "$LEFT_NOW"
    did 'what it may do is the new list now: only our small machine in Mumbai'
  fi
else
  gone || refused "$LEFT_NOW"
  I create-policy --policy-name $ROLE --policy-document "file://$T/policy" --tags "$TAG" >/dev/null 2>"$T/err" || refused "$LEFT_NOW"
  did 'what it may do: only our small machine in Mumbai'
fi

if GOT=$(aws iam get-role --role-name $ROLE --query Role --output json --region "$REGION" 2>"$T/err" </dev/null); then
  if same "$(jq .AssumeRolePolicyDocument <<<"$GOT")" "$T/trust"; then was 'who may use it: only this repository, only its branch main'
  else
    soon update-assume-role-policy --role-name $ROLE --policy-document "file://$T/trust" || refused "$LEFT_NOW"
    did 'who may use it: only this repository, only its branch main'
  fi
  if [ "$(jq -r .MaxSessionDuration <<<"$GOT")" != 3600 ]; then
    I update-role --role-name $ROLE --max-session-duration 3600 >/dev/null 2>"$T/err" || refused "$LEFT_NOW"
    did 'it lasts one hour at most'
  fi
  if [ "$(jq -r '.PermissionsBoundary.PermissionsBoundaryArn // ""' <<<"$GOT")" != "$POLICY" ]; then
    soon put-role-permissions-boundary --role-name $ROLE --permissions-boundary "$POLICY" || refused "$LEFT_NOW"
    did 'the ceiling over its rights'
  fi
else
  gone || refused "$LEFT_NOW"
  soon create-role --role-name $ROLE --assume-role-policy-document "file://$T/trust" --permissions-boundary "$POLICY" --max-session-duration 3600 --description 'The match host, by orders from GitHub (login.sh)' --tags "$TAG" || refused "$LEFT_NOW"
  did 'the login: only for this repository, only for its branch main, one hour at most'
fi
soon list-attached-role-policies --role-name $ROLE --query 'AttachedPolicies[].PolicyArn' || refused "$LEFT_NOW"
if ! grep -qwF -- "$POLICY" <<<"$ANSWER"; then
  soon attach-role-policy --role-name $ROLE --policy-arn "$POLICY" || refused "$LEFT_NOW"
  did 'the login has its rights'
fi

# ---- the account
step '3: the account is closed where a new one is open'
state=$(A ec2 get-ebs-encryption-by-default --query EbsEncryptionByDefault 2>"$T/err" || true)
if [ "$state" = True ]; then was 'every new disk in Mumbai is encrypted'
elif A ec2 enable-ebs-encryption-by-default >/dev/null 2>"$T/err"; then did 'every new disk in Mumbai is encrypted'
else later 'encryption of every new disk in Mumbai'; fi
# (the first look at AWS's own key for disks makes it. The agent may use it through a machine, but could not make it)
A kms describe-key --key-id alias/aws/ebs >/dev/null 2>"$T/err" || { later "AWS's key for the disks" && no_machine "AWS's key for the disks" "$TOMORROW"; }
PASS='a machine in Mumbai gives out what it knows about itself only against a pass (IMDSv2)'
state=$(A ec2 get-instance-metadata-defaults --query '[AccountLevel.HttpTokens,AccountLevel.HttpPutResponseHopLimit]' 2>"$T/err" || true)
if [ "$state" = $'required\t1' ]; then was "$PASS"
elif A ec2 modify-instance-metadata-defaults --http-tokens required --http-put-response-hop-limit 1 >/dev/null 2>"$T/err"; then did "$PASS"
else later "the pass for what a machine knows about itself (IMDSv2)"; fi
state=$(A s3control get-public-access-block --account-id "$NUMBER" --query 'PublicAccessBlockConfiguration.[BlockPublicAcls,IgnorePublicAcls,BlockPublicPolicy,RestrictPublicBuckets]' 2>"$T/err" || true)
if [ "$state" = $'True\tTrue\tTrue\tTrue' ]; then was 'no file of this account can be made public'
elif A s3control put-public-access-block --account-id "$NUMBER" --public-access-block-configuration BlockPublicAcls=true,IgnorePublicAcls=true,BlockPublicPolicy=true,RestrictPublicBuckets=true >/dev/null 2>"$T/err"; then did 'no file of this account can be made public'
else later 'the lock on public files'; fi
# (a machine needs AWS's ready network, and the agent may not make one)
if ! state=$(A ec2 describe-vpcs --filters Name=is-default,Values=true --query 'Vpcs[].[VpcId]' 2>"$T/err"); then later 'the network in Mumbai' && no_machine 'the network in Mumbai' "$TOMORROW"
elif [ -n "$state" ]; then was 'the network in Mumbai is there'
elif A ec2 create-default-vpc >/dev/null 2>"$T/err"; then did 'the network in Mumbai is there'
else later 'the network in Mumbai' && no_machine 'the network in Mumbai' "$TOMORROW"; fi

step '4: how the account is'
# (each number at list price for the first kind of machine: aws.sh reckons it exactly)
OURS='Name=tag-key,Values=wolf-house'
if state=$(A ec2 describe-instances --filters "$OURS" Name=instance-state-name,Values=pending,running,stopping,stopped --query 'Reservations[].Instances[].[State.Name]' 2>"$T/err") \
  && ips=$(A ec2 describe-addresses --filters "$OURS" --query 'Addresses[].[AllocationId]' 2>"$T/err"); then
  on=$(grep -cE '^(pending|running)$' <<<"$state" || true)
  if [ "$on" != 0 ]; then
    if [ "$on" = 1 ]; then echo 'A MACHINE OF OURS IS ON: it uses about Rs 10 an hour.'; else echo "$on MACHINES OF OURS ARE ON: each uses about Rs 10 an hour."; fi
    echo 'This paste has not started it. A test machine switches itself off six hours after its start. By hand: on the page below tick it, then "Instance state", "Stop instance".'
  elif [ -n "$state" ]; then echo 'A machine of ours is there, and it is OFF. Its address and its disk use about Rs 16 a day. This paste costs nothing.'
  elif [ -n "$ips" ]; then echo 'No machine of ours is there now, but an address of ours is: it uses about Rs 13 a day. Say that in the chat. This paste costs nothing.'
  else echo 'No machine of ours is there now. This paste started none and costs nothing.'; fi
else echo 'AWS does not say now whether a machine of ours is there. This paste started none and costs nothing.'; fi
echo 'To look yourself at any time ("Running" = it uses credit):'
echo "  https://$REGION.console.aws.amazon.com/ec2/home?region=$REGION#Instances:"
plan
[ "$PLAN$ENDS" != FREEEXPIRED ] || stop 'the Free plan of this account is over, and AWS closes the account' 'No machine can start here any more. Send this line.'
[ -n "$PLAN" ] || echo 'This paste costs nothing, and no machine is started before the plan is known.'
QUOTA='--service-code ec2 --quota-code L-1216C47A' MANY=8 # (more than 5, AWS's usual number: it refuses a wish for that or less, also when an account has 1)
# shellcheck disable=SC2086
cores=$(A service-quotas get-service-quota $QUOTA --query Quota.Value 2>"$T/err" || true)
if [[ ! $cores =~ ^[0-9]+(\.[0-9]+)?$ ]]; then echo 'AWS does not say how much computing power this account may use at a time.'
elif [ "${cores%.*}" -ge 2 ]; then echo "Computing power that this account may use at a time: ${cores%.*} (AWS counts it in vCPU). Our machine needs 2: enough."
else
  short="computing power (${cores%.*} vCPU, and our machine needs 2)" asked=1
  # shellcheck disable=SC2086
  if [ -n "$(A service-quotas list-requested-service-quota-change-history-by-quota $QUOTA --query "RequestedQuotas[?Status=='PENDING' || Status=='CASE_OPENED'].DesiredValue" 2>/dev/null || true)" ]; then was "AWS is asked for more computing power, and has not answered yet"
  elif A service-quotas request-service-quota-increase $QUOTA --desired-value $MANY >/dev/null 2>"$T/err"; then did "AWS is asked for more computing power ($MANY vCPU). Asking costs nothing"
  else
    case $(code) in
      ResourceAlreadyExists*) was 'AWS is asked for more computing power, and has not answered yet' ;;
      IllegalArgument*) asked='' && echo "  AWS takes no wish for more computing power from here. It says: $(why)" ;;
      *) asked=no && later 'more computing power' ;;
    esac
  fi
  case $asked in
    1) no_machine "$short" 'AWS answers by mail, and does not say when. When its mail is there, say so in the chat.' ;;
    no) no_machine "$short" "$TOMORROW" ;;
    *) no_machine "$short" "waiting or pasting again does not help: AWS has to be asked by hand. Open
    https://console.aws.amazon.com/support/home , then \"Create case\", \"Account and billing\", and write there:
    My account may use only ${cores%.*} vCPU of Running On-Demand Standard instances in Mumbai (ap-south-1). Please raise it to $MANY.
    When AWS answers by mail, say so in the chat." ;;
  esac
fi
keys='' mfa=''
read -r keys mfa <<<"$(I get-account-summary --query '[SummaryMap.AccountAccessKeysPresent,SummaryMap.AccountMFAEnabled]' 2>/dev/null || true)" || true
case $keys in
  0) echo 'The root user has no access key: good.' ;;
  [1-9]*) echo 'THE ROOT USER HAS AN ACCESS KEY: whoever has it can do everything here. We never need one. At the top right: your name, "Security credentials", "Access keys": delete it.' ;;
  *) echo 'AWS does not say whether the root user has an access key.' ;;
esac
case $mfa in
  1) echo 'The root login has its second step: good.' ;;
  0) echo 'THE ROOT LOGIN HAS NO SECOND STEP. At the top right: your name, "Security credentials", "Multi-factor authentication (MFA)": assign a device.' ;;
esac

# ---- the end: what is left for the owner is the very last thing on the screen
echo
if [ $CHANGED = 0 ]; then echo 'Nothing was changed: all was so already.'
else echo "$(things $CHANGED) made or changed.$([ $LATER != 0 ] || echo ' The same line again would change nothing.')"; fi
[ $LATER = 0 ] || echo "$(things $LATER) not done by AWS yet (above: NOT YET). A new account may need a day: $TOMORROW"
SAID=1 READY=READY
if [ -z "$WHY" ]; then printf '\n==== READY. ONE THING IS LEFT, AT GITHUB ====\n'
else
  READY="READY, BUT NO MACHINE CAN START YET: $WHY"
  printf '\n==== READY, BUT NO MACHINE CAN START YET. WHAT IS MISSING ====\n%s\n==== AND ONE THING IS LEFT, AT GITHUB: DO IT NOW ====\n' "$HOW"
fi
cat <<S
(Was it done after an earlier paste? Then only number 5.)
  1  Open this page, logged in at GitHub as the owner of the project:
     https://github.com/$OWNER/$NAME/settings/secrets/actions/new
  2  Name:    HOUSE_ACCOUNT
  3  Secret:  $NUMBER
  4  Press "Add secret". If GitHub says that this name is there already: send a photo.
  5  Write in the chat, without the number:
     $READY
S
