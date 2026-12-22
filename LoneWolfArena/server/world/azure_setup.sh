#!/usr/bin/env bash
# WHAT THE OWNER OF AN AZURE ACCOUNT RUNS ONCE, in Azure's own Cloud Shell (Bash), before azure.mjs in this
# folder can make a test world in it. It makes no machine and nothing that costs money. It may be run again
# at any time: what is there is put right, nothing is made twice, and a key that still works is left alone.
#
#   bash azure_setup.sh                    all of it, in this order
#   NEW_KEY=yes bash azure_setup.sh        and a new key when the old one was lost; the old one stops working
#   BUDGET=4000 bash azure_setup.sh        mails at 4000 a month instead of 6000 rupees (or 70 where the account
#                                          counts in another money; the number is in the account's own)
#
#   1. THE ACCOUNT   which subscription this is, and whether it is still the free one
#   2. THE GROUP     one empty resource group in Central India (Pune); only in this can the key change anything
#   3. THE SERVICES  the parts of Azure that a machine needs are switched on (they are off in a new account)
#   4. THE LIMITS    rules on that group which the key can not change: small sizes only, Central India only,
#                    one machine with plain Ubuntu (no image whose licence costs), one small disk, one address
#   5. THE MAILS     a budget: Azure writes to the owner at 50, 80 and 100 percent of it. It only writes (it
#                    stops nothing), and its numbers can be up to three days old. So there is an alarm too, by
#                    mail within minutes, for the one thing that no limit holds: data that leaves the machine
#   6. A LOOK        whether the wanted size may be made here. When a paid account may only have too few cores,
#                    Azure is asked for two more (free); a free account is never told to upgrade by itself
#   7. THE KEY       an application with one role of its own on that one group, a second one with which it can only
#                    see that the account is in use, and its password for 60 days
#
# At the end it shows two values for the form in which Claude takes keys, and one line for the chat.
setup() (
  set -euo pipefail
  umask 077
  export AZURE_CORE_ONLY_SHOW_ERRORS=yes          # (az: no warnings, only what goes wrong)

  GROUP=${GROUP:-wolf-world}                      # the names, the place and the sizes are those of azure.mjs
  REGION=centralindia
  SIZES=(Standard_D2als_v7 Standard_D2als_v6 Standard_F1als_v7 Standard_F2als_v7 Standard_F2als_v6 Standard_D4als_v7 Standard_D4als_v6 Standard_D2as_v5)
  THINGS=(
    Microsoft.Compute/virtualMachines=world-machine
    Microsoft.Compute/disks=world-disk
    Microsoft.Network/networkSecurityGroups=world-firewall
    Microsoft.Network/virtualNetworks=world-network
    Microsoft.Network/publicIPAddresses=world-address
    Microsoft.Network/networkInterfaces=world-card
  )
  MAILERS=(                                       # two more that this text makes itself: the key can not touch them
    Microsoft.Insights/actionGroups=world-mail
    Microsoft.Insights/metricAlerts=world-alarm
  )
  RIGHTS=(                                        # what azure.mjs does, and not one more
    Microsoft.Resources/subscriptions/resourceGroups/read
    Microsoft.Compute/virtualMachines/{read,write,delete,start/action,deallocate/action,runCommand/action,instanceView/read}
    Microsoft.Compute/disks/{read,write,delete}
    Microsoft.Compute/locations/operations/read
    Microsoft.Network/networkSecurityGroups/{read,write,delete,join/action}
    Microsoft.Network/virtualNetworks/{read,write,delete}
    Microsoft.Network/virtualNetworks/subnets/{read,write,delete,join/action}
    Microsoft.Network/publicIPAddresses/{read,write,delete,join/action}
    Microsoft.Network/networkInterfaces/{read,write,delete,join/action}
    Microsoft.Network/locations/{operations,operationResults}/read
    Microsoft.Insights/Metrics/Read
  )
  LOOKS=(                                         # what it asks above the group; it can only be looked at
    Microsoft.Resources/subscriptions/read
    Microsoft.Compute/locations/operations/read
    Microsoft.Network/locations/{operations,operationResults}/read
  )
  APP_NAME=world-azure
  DAYS=60

  AT='the start'
  ERR=$(mktemp)
  trap 'code=$?; rm -f "$ERR"; [ "$code" = 0 ] || printf "\nSTOPPED at: %s.\nNothing is lost and nothing costs money. When the text above speaks of a login: type  az login  and do\nwhat it says. Then paste the same line again. If it stops there again, send Claude the text above.\n" "$AT" >&2' EXIT
  step() { AT=$*; printf '\n%s\n' "$*"; }
  ok() { printf '   ok     %s\n' "$*"; }
  note() { printf '   NOTE   %s\n' "$*"; }
  stop() { printf '   NO     %s\n' "$*" >&2; exit 1; }
  words() { local s; s=$(printf '"%s",' "$@"); printf '[%s]' "${s%,}"; }                     # a b -> ["a","b"]
  # (what was made a moment ago is not known everywhere in Azure at once: two minutes of patience)
  again() {
    local i
    for i in 1 2 3 4 5 6 7 8 9 10 11 12; do
      "$@" 2>"$ERR" && return 0
      sleep "${PAUSE:-10}"
    done
    cat "$ERR" >&2
    return 1
  }

  step '1. THE ACCOUNT'
  INFO=$(az account show --query '[[id, tenantId, state]]' -o tsv)
  read -r SUB TENANT STATE <<<"$INFO"
  [ "$STATE" = Enabled ] || stop "the subscription is not in use: Azure calls it \"$STATE\". Look at it in the portal: Subscriptions"
  MANY=$(az account list --query "length([?state=='Enabled'])" -o tsv)
  [ "$MANY" = 1 ] || note "there are $MANY subscriptions; the one that Cloud Shell stands on is used"
  LIMIT=$(az rest --method get --url "/subscriptions/$SUB?api-version=2022-12-01" --query subscriptionPolicies.spendingLimit -o tsv)
  if [ "$LIMIT" = On ]; then
    KIND=free
    ok 'still the free account: Azure stops everything when the free credit is used up, before it costs money'
  else
    KIND=paid
    ok 'pay as you go: what is used is paid for, the free credit first while there is one'
  fi

  step '2. THE GROUP'
  SCOPE=/subscriptions/$SUB/resourceGroups/$GROUP
  THERE=$(az group exists -n "$GROUP")
  if [ "$THERE" = true ]; then
    INFO=$(az group show -n "$GROUP" --query '[[location, tags."made-by"]]' -o tsv)
    read -r PLACE MADE <<<"$INFO"
    [ "$PLACE ${MADE:-}" = "$REGION world-azure" ] || stop "a group named $GROUP is there already, and this text did not make it. Nothing was changed. Tell Claude"
    ok "$GROUP is there already"
  else
    az group create -l "$REGION" -n "$GROUP" --tags made-by=world-azure -o none
    ok "$GROUP is made, and empty"
  fi

  step '3. THE SERVICES (a minute or two)'
  for S in Microsoft.Compute Microsoft.Network Microsoft.Storage Microsoft.Insights Microsoft.PolicyInsights; do az provider register --namespace "$S" -o none; done
  for S in Microsoft.Compute Microsoft.Network; do az provider register --namespace "$S" --wait -o none; done
  ok 'machines and networks are switched on'

  step '4. THE LIMITS on what the key can make'
  # (three of Azure's own rules, by their ids)
  limit() { az policy assignment create --name "$1" --display-name "$2" --policy "$3" --scope "$SCOPE" --params "$4" -o none; ok "$2"; }
  limit world-sizes 'world: only small sizes' cccc23c7-8427-4f53-ad12-b6a63eb452b3 "{\"listOfAllowedSKUs\":{\"value\":$(words "${SIZES[@]}")}}"
  ALL=("${THINGS[@]}" "${MAILERS[@]}")
  limit world-things 'world: only what one machine needs' a08ec900-254a-4555-9bf5-e42af04b5c5c "{\"listOfResourceTypesAllowed\":{\"value\":$(words "${ALL[@]%=*}")}}"
  limit world-place 'world: only in Central India' e56962a6-4747-49cd-b67b-bf8b01975c4c "{\"listOfAllowedLocations\":{\"value\":$(words "$REGION")}}"
  # (and some of our own: a name is there once in a group, so a list of names is a limit on how many)
  LIMITS=yes
  own() {
    if az policy definition create --name "$1" --display-name "$2" --mode Indexed --rules "{\"if\":$3,\"then\":{\"effect\":\"deny\"}}" -o none 2>"$ERR" &&
      again az policy assignment create --name "$1" --display-name "$2" --policy "$1" --scope "$SCOPE" -o none; then
      ok "$2"
    else
      LIMITS=no
      note "Azure did not take this limit: $2. The others hold. Tell Claude: $(head -c 300 "$ERR" | tr '\n' ' ')"
    fi
  }
  ONE=$(for T in "${ALL[@]}"; do printf '{"allOf":[{"field":"type","equals":"%s"},{"field":"name","equals":"%s"}]},' "${T%=*}" "${T#*=}"; done)
  own world-one 'world: one of each thing' "{\"not\":{\"anyOf\":[${ONE%,}]}}"
  DISK=Microsoft.Compute/disks
  VM=Microsoft.Compute/virtualMachines
  # (an image can carry a licence that is paid by the hour, of twenty times the machine's own price)
  own world-image "world: only Ubuntu as it is, without a licence" "{\"allOf\":[{\"field\":\"type\",\"equals\":\"$VM\"},{\"anyOf\":[
    {\"field\":\"$VM/storageProfile.imageReference.publisher\",\"notEquals\":\"Canonical\"},
    {\"field\":\"$VM/storageProfile.imageReference.offer\",\"notEquals\":\"ubuntu-24_04-lts\"},
    {\"field\":\"$VM/storageProfile.imageReference.sku\",\"notEquals\":\"server\"},
    {\"field\":\"$VM/licenseType\",\"exists\":true}]}]}"
  FAST=$(words Premium_LRS Premium_ZRS PremiumV2_LRS UltraSSD_LRS StandardSSD_ZRS)
  own world-disk "world: no big or fast disk" "{\"anyOf\":[
    {\"allOf\":[{\"field\":\"type\",\"equals\":\"$DISK\"},{\"anyOf\":[{\"field\":\"$DISK/diskSizeGB\",\"greater\":64},{\"field\":\"$DISK/sku.name\",\"in\":$FAST}]}]},
    {\"allOf\":[{\"field\":\"type\",\"equals\":\"$VM\"},{\"anyOf\":[{\"field\":\"$VM/storageProfile.osDisk.diskSizeGB\",\"greater\":64},{\"field\":\"$VM/storageProfile.osDisk.managedDisk.storageAccountType\",\"in\":$FAST},{\"count\":{\"field\":\"$VM/storageProfile.dataDisks[*]\"},\"greater\":0}]}]}]}"
  IP=Microsoft.Network/publicIPAddresses
  # (Azure's guard against floods costs 25 rupees an hour for one address; the others are small things)
  own world-extras "world: no paid extras" "{\"anyOf\":[
    {\"field\":\"$IP/ddosSettings.protectionMode\",\"equals\":\"Enabled\"},
    {\"field\":\"$IP/sku.tier\",\"equals\":\"Global\"},
    {\"field\":\"$VM/additionalCapabilities.ultraSSDEnabled\",\"equals\":true},
    {\"count\":{\"field\":\"$VM/networkProfile.networkInterfaceConfigurations[*]\"},\"greater\":0}]}"

  step '5. THE MAILS about the cost'
  MONEY="/subscriptions/$SUB/providers/Microsoft.Consumption/budgets/world-budget?api-version=2026-06-01"
  MAILS=no
  OLD=$(az rest --method get --url "$MONEY" --query '[[properties.amount, properties.timePeriod.startDate, properties.currentSpend.unit]]' -o tsv 2>/dev/null) || OLD=
  read -r WAS START UNIT <<<"$OLD" || true
  UNIT=${UNIT#None}
  # (6000 rupees; in dollars or euros that many would be no warning at all, and 70 are about the same)
  usual() { if [ "${UNIT:-INR}" = INR ]; then echo 6000; else echo 70; fi; }
  TO=${MAIL:-$(az ad signed-in-user show --query mail -o tsv 2>/dev/null)} || TO=
  [ -n "$TO" ] || TO=$(az account show --query user.name -o tsv)
  TO=${TO#live.com#}
  [[ $TO =~ ^[^[:space:]\"\\#]+@[^[:space:]\"\\#]+$ ]] || TO=
  if [ -n "$OLD" ] && [ -z "${BUDGET:-}" ] && { [ "${WAS%.0}" != 6000 ] || [ "$(usual)" = 6000 ]; }; then
    MAILS=late
    ok "they are set already: at 50, 80 and 100 percent of ${WAS%.0}${UNIT:+ $UNIT} a month"
  elif [ -z "$TO" ]; then
    note 'your e-mail address was not found, so no mails yet. Paste the line again with  MAIL=your@address  in front of it'
  else
    at() { printf '"at%s":{"enabled":true,"operator":"GreaterThanOrEqualTo","threshold":%s,"thresholdType":"Actual","contactEmails":["%s"],"contactRoles":["Owner"]}' "$1" "$1" "$TO"; }
    budget() { # <amount>, in the account's own money; Azure's answer says which that is
      BODY="{\"properties\":{\"category\":\"Cost\",\"amount\":$1,\"timeGrain\":\"Monthly\",\"timePeriod\":{\"startDate\":\"${START:-$(date -u +%Y-%m-01T00:00:00Z)}\"},\"notifications\":{$(at 50),$(at 80),$(at 100)}}}"
      AMOUNT=$1
      UNIT=$(az rest --method put --url "$MONEY" --body "$BODY" --query properties.currentSpend.unit -o tsv 2>"$ERR") && UNIT=${UNIT#None}
    }
    if budget "${BUDGET:-$(usual)}" && { [ "$AMOUNT" = "${BUDGET:-$(usual)}" ] || budget "$(usual)"; }; then
      MAILS=late
      ok "Azure writes to you at 50, 80 and 100 percent of $AMOUNT${UNIT:+ $UNIT} a month"
      [ -n "$UNIT${BUDGET:-}" ] || note 'Azure did not say in which money it counts: when that is not rupees, paste the line again with  BUDGET=70  in front of it'
    else
      note 'Azure takes no budget yet; in a new account that can last two days. Paste the same line again the day after tomorrow'
    fi
  fi
  # (the numbers of a budget are a day or more old. What leaves the machine is the one thing here that nothing
  # limits, and Azure counts it by the minute: so a mail of its own when that is more than 5 GB in an hour. An address
  # has to be confirmed with a code first; the account's owner, by his role, does not. So it goes to both)
  if [ -n "$TO" ]; then
    WATCH=$SCOPE/providers/Microsoft.Insights
    if again az rest --method put --url "$WATCH/actionGroups/world-mail?api-version=2023-01-01" -o none --body "{\"location\":\"global\",\"properties\":{
        \"groupShortName\":\"world\",\"enabled\":true,\"emailReceivers\":[{\"name\":\"owner\",\"emailAddress\":\"$TO\",\"useCommonAlertSchema\":true}],
        \"armRoleReceivers\":[{\"name\":\"account\",\"roleId\":\"8e3af657-a8ff-443c-a75c-2fe8c4bcb635\",\"useCommonAlertSchema\":true}]}}" 2>/dev/null &&
      again az rest --method put --url "$WATCH/metricAlerts/world-alarm?api-version=2018-03-01" -o none --body "{\"location\":\"global\",\"properties\":{
        \"description\":\"More than 5 GB have left the test world's machine within an hour. That can cost money. Tell Claude, or take the resource group $GROUP away\",
        \"severity\":1,\"enabled\":true,\"scopes\":[\"$SCOPE\"],\"targetResourceType\":\"$VM\",\"targetResourceRegion\":\"$REGION\",\"evaluationFrequency\":\"PT5M\",\"windowSize\":\"PT1H\",
        \"criteria\":{\"odata.type\":\"Microsoft.Azure.Monitor.MultipleResourceMultipleMetricCriteria\",\"allOf\":[{\"criterionType\":\"StaticThresholdCriterion\",\"name\":\"out\",
          \"metricNamespace\":\"$VM\",\"metricName\":\"Network Out Total\",\"timeAggregation\":\"Total\",\"operator\":\"GreaterThan\",\"threshold\":5000000000,\"skipMetricValidation\":true}]},
        \"actions\":[{\"actionGroupId\":\"$WATCH/actionGroups/world-mail\"}]}}" 2>/dev/null; then
      [ "$MAILS" = no ] || MAILS=yes
      ok 'and within minutes when more than 5 GB leave the machine in an hour'
      note 'for that one Azure may send you a mail with a CODE now: do what it says within 30 minutes'
    else
      note "Azure did not take the quick mail about data that leaves the machine. Tell Claude: $(head -c 300 "$ERR" | tr '\n' ' ')"
    fi
  fi

  step '6. A LOOK at the machine that is wanted'
  # (a size is open to an account or not, and of an open one Azure lets it have so many cores)
  WANTED=(Standard_D2als_v7 Standard_D2als_v6)
  OTHERS=(Standard_D2as_v5 Standard_D2as_v6 Standard_D2ls_v5 Standard_F2s_v2 Standard_B2als_v2)
  usage() { LEFT=$(az vm list-usage -l "$REGION" --query '[].[name.value, limit, currentValue]' -o tsv 2>"$ERR"); }
  left() { awk -v f="$1" 'tolower($1) == tolower(f) { n = $2 - $3 } END { print n + 0 }' <<<"$LEFT"; }
  enough() { [ "$(left "$1")" -ge 2 ] && [ "$(left cores)" -ge 2 ]; }
  look() {                                        # a size -> its FAMILY, and whether it IS open, shut or unknown
    local why
    INFO=$(awk -v s="$1" '$1 == s' <<<"$SEEN")
    read -r _ FAMILY why <<<"$INFO" || true
    IS=open
    if [ -z "$INFO" ]; then IS=unknown; elif [[ $why == *[A-Za-z]* && $why != null ]]; then IS=shut; fi
  }
  FOUND=
  ASK=
  ALSO=
  # (some new accounts are held to a few places by a rule of Azure's own: then no size helps here)
  PLACES=$(az policy assignment list --query "[?displayName=='Allowed resource deployment regions'].parameters.*.value | [][] | join(' ', @)" -o tsv 2>/dev/null) || PLACES=
  if [ -n "$PLACES" ] && [[ " $PLACES " != *" $REGION "* ]]; then
    note "Azure lets this account make things only in these places: $PLACES. Central India is not one of them. Upgrade nothing yet: the line for the chat tells it to Claude"
    ALSO=" places=${PLACES// /,}"
  elif SEEN=$(az vm list-skus -l "$REGION" --all --query "[?resourceType=='virtualMachines' && contains(\`$(words "${WANTED[@]}" "${OTHERS[@]}")\`, name)].[name, family, to_string(restrictions[?type=='Location'].reasonCode)]" -o tsv 2>"$ERR") && usage; then
    for S in "${WANTED[@]}"; do
      look "$S"
      if [ "$IS" = unknown ]; then
        note "$S: Azure does not name it in this place"
      elif [ "$IS" = shut ]; then
        note "$S: not open to this account"
      elif enough "$FAMILY"; then
        ok "$S can be made"
        FOUND=${FOUND:-$S}
      else
        note "$S: open, but it needs 2 cores and this account may have $(left "$FAMILY") of that kind ($(left cores) of all kinds)"
        ASK=${ASK:-$S $FAMILY}
      fi
    done
    if [ -z "$FOUND" ] && [ -n "$ASK" ] && [ "$KIND" = paid ]; then
      # (asking costs nothing, and it is mostly a program that answers, within minutes)
      read -r S FAMILY <<<"$ASK"
      INFO=$(awk -v f="$FAMILY" 'tolower($1) == tolower(f) { print $1, ($2 + 0 > $3 + 0 ? $2 : $3) + 2 }' <<<"$LEFT")
      read -r FAMILY MORE <<<"${INFO:-$FAMILY 2}"
      printf '          so Azure is asked for 2 cores more of that kind now; that is free, and takes some minutes\n'
      if az provider register --namespace Microsoft.Quota --wait -o none 2>"$ERR" &&
        again az rest --method put --url "/subscriptions/$SUB/providers/Microsoft.Compute/locations/$REGION/providers/Microsoft.Quota/quotas/$FAMILY?api-version=2025-09-01" \
          --body "{\"properties\":{\"name\":{\"value\":\"$FAMILY\"},\"limit\":{\"limitObjectType\":\"LimitValue\",\"value\":$MORE}}}" -o none 2>"$ERR"; then
        for _ in 1 2 3 4 5 6 7 8 9 10; do
          sleep "${PAUSE:-20}"
          if usage && enough "$FAMILY"; then FOUND=$S; ok "Azure said yes: $S can be made"; break; fi
        done
      fi
    fi
    if [ -z "$FOUND" ]; then
      # (what else of 2 cores and 4 or 8 GB there would be at once. Only named here: of these the limits above let in the first alone)
      for S in "${OTHERS[@]}"; do
        look "$S"
        if [ "$IS" = open ] && enough "$FAMILY"; then ALSO="${ALSO:- also=}${ALSO:+,}${S#Standard_}"; fi
      done
      if [ "$KIND" = free ]; then
        note 'the free account can have neither of the two, and for a free one Azure raises no number. Upgrade nothing yet: the line for the chat tells it to Claude, and Claude says what there is to choose from'
      else
        note 'so far Azure has not said yes. Paste the same line again in an hour; if it is still so, your steps, part C'
      fi
    fi
  else
    note 'Azure did not say it just now. It does not matter: Claude sees it when the machine is to be made'
    FOUND=unknown
  fi

  step '7. THE KEY'
  APP=$(az ad app list --filter "displayName eq '$APP_NAME'" --query '[0].appId' -o tsv)
  [ -n "$APP" ] || APP=$(az ad app create --display-name "$APP_NAME" --sign-in-audience AzureADMyOrg --query appId -o tsv)
  SP=$(az ad sp list --filter "appId eq '$APP'" --query '[0].id' -o tsv)
  [ -n "$SP" ] || SP=$(again az ad sp create --id "$APP" --query id -o tsv)
  # (a role of our own: made, or put right, and given to the application at one place)
  role() {
    local name=$1 says=$2 place=$3 id has
    shift 3
    INFO=$(az role definition list --custom-role-only true --scope "$place" --query "[?roleName=='$name'].[id, join(' ', sort(permissions[0].actions))]" -o tsv)
    read -r id has <<<"$INFO" || true
    says="\"Description\":\"$says\",\"Actions\":$(words "$@"),\"AssignableScopes\":[\"$place\"]"
    if [ -z "$id" ]; then
      az role definition create --role-definition "{\"Name\":\"$name\",$says}" -o none
    elif [ "$has" != "$(printf '%s\n' "$@" | LC_ALL=C sort | tr '\n' ' ' | sed 's/ $//')" ]; then
      az role definition update --role-definition "{\"roleName\":\"$name\",\"id\":\"$id\",\"roleType\":\"CustomRole\",\"type\":\"Microsoft.Authorization/roleDefinitions\",$says}" -o none
    fi
    has=$(az role assignment list --scope "$place" --query "[?principalId=='$SP'].roleDefinitionName | [0]" -o tsv)
    [ "$has" = "$name" ] || again az role assignment create --assignee-object-id "$SP" --assignee-principal-type ServicePrincipal --role "$name" --scope "$place" -o none
  }
  role "World keeper of $GROUP" "What world/azure.mjs does in the one resource group $GROUP." "$SCOPE" "${RIGHTS[@]}"
  role "World looker of $GROUP" "What world/azure.mjs sees above that group: the subscription's name and state, and how an operation stands." "/subscriptions/$SUB" "${LOOKS[@]}"
  ok "the application $APP_NAME may do its work in $GROUP, and elsewhere only see that the account is in use"

  UNTIL=$(az ad app credential list --id "$APP" --query 'max([].endDateTime)' -o tsv)
  KEY=
  if [ -z "$UNTIL" ] || [ "$(date -d "$UNTIL" +%s)" -lt "$(date -d '+1 day' +%s)" ] || [ "${NEW_KEY:-}" = yes ]; then
    UNTIL=$(date -u -d "+$DAYS days" +%Y-%m-%dT%H:%M:%S+00:00)
    # (only letters that mean the same everywhere; Azure clears the older password itself)
    for S in 1 2 3 4 5 6; do
      KEY=$(again az ad app credential reset --id "$APP" --display-name world --end-date "$UNTIL" --query password -o tsv)
      [[ $KEY =~ ^[A-Za-z0-9._~-]{16,}$ ]] && break
    done
  fi
  UNTIL=$(date -u -d "$UNTIL" '+%d %B %Y')
  ok "its password works until $UNTIL"

  LINE='=================================================================='
  printf '\n%s\nDONE. In the FORM for keys that Claude opens:\n\nuser name:\n%s\n\npassword:\n' "$LINE" "$APP"
  if [ -n "$KEY" ]; then
    printf '%s\n\n(It is shown this one time. Never put it into a chat, a mail or a picture.)\n' "$KEY"
  else
    printf '(the one you have already. Lost it? Paste the line again with  NEW_KEY=yes  in front of it)\n'
  fi
  FOUND=${FOUND#Standard_}
  printf '\nIn the CHAT, this whole line:\n\nworld-azure tenant=%s size=%s account=%s limits=%s mails=%s until=%s%s\n%s\n' "$TENANT" "${FOUND:-none}" "$KIND" "$LIMITS" "$MAILS" "${UNTIL// /-}" "$ALSO" "$LINE"
)
setup
