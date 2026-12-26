#!/bin/bash
# NOT FOR NOW. A LIMIT IN DOLLARS for the account at AWS (HOUSE.txt, AWS), for the day when it is on the PAID plan and a
# machine without a clock stands there for players. On the Free plan normally no bill comes (HOUSE.txt, WHAT IT COSTS, has
# the exception), and every other machine switches itself off: until that day nobody pastes this, and nothing calls it. It
# has met no real account.
#
#   guard.sh make [<dollars a month>]     100 without a number. It asks for one mail address, which stays at AWS
#   guard.sh away                         takes the limit back; what it has stopped may start again
#
# In one paste of the account's owner in CloudShell, as login.sh. It makes a budget that counts what is used before any
# credit is taken off (else it would say 0 until the credit is gone). At 50 % a mail. At 90 % a mail, the agent's login
# may start no machine and take no address any more, and the machines of ours that run at the time of this paste are
# switched off: AWS wants their numbers beforehand, so after a new machine the same line is pasted once more. AWS counts
# some hours late, three times a day or so: a limit of this kind is a net, not a wall.
set -euo pipefail
HERE=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
# shellcheck source=cloud.sh
. "$HERE/cloud.sh"
T=$(mktemp -d)
SAID=''
bye() {
  local c=$?
  rm -rf "$T"
  [ $c = 0 ] || [ -n "$SAID" ] || end "STOPPED at: $STEP"
}
trap bye EXIT
end() {
  SAID=1
  printf '\n==== SEND THIS LINE TO THE CHAT ====\nLIMIT %s\n' "$(clean <<<"$1")"
}
B() { aws budgets "$@" --region us-east-1 --output text </dev/null; } # (this service answers there, for all regions)
gone() { case $(code) in NoSuchEntity* | NotFound*) ;; *) return 1 ;; esac; }
WORD=${1:-} USD=${2:-100} NAME=house-month
[[ "$WORD $USD" =~ ^(make|away)\ [1-9][0-9]{0,3}$ ]] || stop 'the line did not arrive whole' 'Nothing was changed.'

step 'the account'
WHO=$(A sts get-caller-identity --query '[Account,Arn]' 2>"$T/err") || refused 'Nothing was changed.'
read -r NUMBER ARN <<<"$WHO"
[ "$ARN" = "arn:aws:iam::$NUMBER:root" ] || stop 'you are not logged in as the root user' 'Nothing was changed.'
STOPS=arn:aws:iam::$NUMBER:policy/house-agent-stop RUNNER=arn:aws:iam::$NUMBER:role/house-budget

away() { # (the actions first: they hold the budget)
  local a
  if GOT=$(B describe-budget-actions-for-budget --account-id "$NUMBER" --budget-name $NAME --query 'Actions[].ActionId' 2>"$T/err"); then
    for a in $GOT; do B delete-budget-action --account-id "$NUMBER" --budget-name $NAME --action-id "$a" >/dev/null 2>"$T/err" || refused ''; done
    B delete-budget --account-id "$NUMBER" --budget-name $NAME 2>"$T/err" || refused ''
  else gone || refused ''; fi
}
if [ "$WORD" = away ]; then
  step 'the limit is taken back'
  away
  A iam detach-role-policy --role-name house-agent --policy-arn "$STOPS" 2>"$T/err" || gone || refused ''
  A iam delete-policy --policy-arn "$STOPS" 2>"$T/err" || gone || refused ''
  A iam delete-role-policy --role-name house-budget --policy-name house-budget 2>"$T/err" || gone || refused ''
  A iam delete-role --role-name house-budget 2>"$T/err" || gone || refused ''
  end 'AWAY: there is no limit in dollars any more'
  exit 0
fi

A iam get-role --role-name house-agent >/dev/null 2>"$T/err" || stop 'the agent has no login here' 'First login.sh.'
MAIL=''
for _ in 1 2 3; do
  read -r -p 'The mail address for the warnings (it stays in your AWS account): ' MAIL || true
  [[ $MAIL =~ ^[^@[:space:],]+@[^@[:space:],]+\.[^@[:space:],]+$ ]] && break || MAIL=''
done
[ -n "$MAIL" ] || stop 'that is no mail address' 'Nothing was changed.'

step 'who switches off'
echo '{"Version":"2012-10-17","Statement":[{"Effect":"Deny","Action":["ec2:RunInstances","ec2:StartInstances","ec2:AllocateAddress"],"Resource":"*"}]}' >"$T/stops"
jq -n --arg n "$NUMBER" '{Version: "2012-10-17", Statement: [{Effect: "Allow", Principal: {Service: "budgets.amazonaws.com"}, Action: "sts:AssumeRole", Condition: {StringEquals: {"aws:SourceAccount": $n}}}]}' >"$T/trust"
# (as in AWS's own AWSBudgetsActions_RolePolicyForResourceAdministrationWithSSM, without what starts, and for ours alone)
jq -n --arg n "$NUMBER" --arg p "$STOPS" '{Version: "2012-10-17", Statement: [
  {Effect: "Allow", Action: ["iam:AttachRolePolicy", "iam:DetachRolePolicy"], Resource: "arn:aws:iam::\($n):role/house-agent", Condition: {ArnEquals: {"iam:PolicyARN": $p}}},
  {Effect: "Allow", Action: "ssm:StartAutomationExecution", Resource: ["arn:aws:ssm:*:*:document/AWS-StopEC2Instance", "arn:aws:ssm:*:*:automation-definition/AWS-StopEC2Instance:*", "arn:aws:ssm:*:*:automation-execution/*"]},
  {Effect: "Allow", Action: "ec2:DescribeInstanceStatus", Resource: "*"},
  {Effect: "Allow", Action: "ec2:StopInstances", Resource: "*", Condition: {Null: {"aws:ResourceTag/wolf-house": "false"}}}]}' >"$T/may"
A iam create-policy --policy-name house-agent-stop --policy-document "file://$T/stops" >/dev/null 2>"$T/err" || [ "$(code)" = EntityAlreadyExists ] || refused ''
A iam create-role --role-name house-budget --assume-role-policy-document "file://$T/trust" >/dev/null 2>"$T/err" || [ "$(code)" = EntityAlreadyExists ] || refused ''
A iam put-role-policy --role-name house-budget --policy-name house-budget --policy-document "file://$T/may" 2>"$T/err" || refused ''

step "the limit: $USD dollars a month"
away # (a budget of an earlier paste: the machines may be others now, and the number too)
jq -n --arg usd "$USD" --arg name $NAME '{BudgetName: $name, BudgetType: "COST", TimeUnit: "MONTHLY", BudgetLimit: {Amount: $usd, Unit: "USD"}, CostTypes: {IncludeCredit: false, IncludeRefund: false}}' >"$T/budget"
jq -n --arg mail "$MAIL" '[50, 90 | {Notification: {NotificationType: "ACTUAL", ComparisonOperator: "GREATER_THAN", Threshold: ., ThresholdType: "PERCENTAGE"}, Subscribers: [{SubscriptionType: "EMAIL", Address: $mail}]}]' >"$T/mails"
B create-budget --account-id "$NUMBER" --budget "file://$T/budget" --notifications-with-subscribers "file://$T/mails" 2>"$T/err" || refused 'There is no limit.'
action() { # <kind> <what it does>: a new role is not known everywhere at once
  local i
  for i in 1 2 3 4 5 6; do
    ! B create-budget-action --account-id "$NUMBER" --budget-name $NAME --notification-type ACTUAL --action-type "$1" --action-threshold ActionThresholdValue=90,ActionThresholdType=PERCENTAGE \
      --definition "$2" --execution-role-arn "$RUNNER" --approval-model AUTOMATIC --subscribers "SubscriptionType=EMAIL,Address=$MAIL" >/dev/null 2>"$T/err" || return 0
    nap 10
  done
  refused 'The mails are set, but at 90 % nothing is stopped by itself.'
}
action APPLY_IAM_POLICY "IamActionDefinition={PolicyArn=$STOPS,Roles=[house-agent]}"
ids=$(A ec2 describe-instances --filters Name=tag-key,Values=wolf-house Name=instance-state-name,Values=pending,running,stopping,stopped --query 'Reservations[].Instances[].InstanceId' 2>"$T/err") || refused 'At 90 % no new machine starts, but none is switched off.'
if [ -n "$ids" ]; then
  action RUN_SSM_DOCUMENTS "SsmActionDefinition={ActionSubType=STOP_EC2_INSTANCES,Region=$REGION,InstanceIds=[$(tr -s '[:space:]' ',' <<<"$ids" | sed 's/,$//')]}"
  end "SET: $USD dollars a month; at 50 % a mail, at 90 % no new machine and $(wc -w <<<"$ids") switched off"
else end "SET: $USD dollars a month; at 50 % a mail, at 90 % no new machine. None is there now: paste it again after one is made"; fi
