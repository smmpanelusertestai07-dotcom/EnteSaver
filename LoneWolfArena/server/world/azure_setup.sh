#!/usr/bin/env bash
# WHAT THE OWNER OF AN AZURE ACCOUNT RUNS ONCE, in Azure's own Cloud Shell (Bash), before azure.mjs in this
# folder can make a test world in it. It makes no machine and nothing that costs money. It may be run again
# at any time: what is there is put right, nothing is made twice, and a key that still works is left alone.
#
#   bash azure_setup.sh                    all of it, in this order
#   NEW_KEY=yes bash azure_setup.sh        and a new key when the old one was lost; the old one stops working
#   BUDGET=4000 bash azure_setup.sh        mails at 4000 a month instead of 6000 (in the account's own money)
#
#   1. THE ACCOUNT   which subscription this is, and whether it is still the free one
#   2. THE GROUP     one empty resource group in Central India (Pune); the key reaches this and nothing else
#   3. THE SERVICES  the parts of Azure that a machine needs are switched on (they are off in a new account)
#   4. THE LIMITS    rules on that group which the key can not change: small sizes only, Central India only,
#                    one machine, one small disk, one address. A stolen key can not make expensive things
#   5. THE MAILS     a budget: Azure writes to the owner at 50, 80 and 100 percent of it. It only writes (it
#                    stops nothing), and its numbers can be up to three days old
#   6. A LOOK        whether the wanted size may be made here, or what has to be asked for first
#   7. THE KEY       an application with one role of its own on that one group, and its password for 60 days
#
# At the end it shows two values for the form in which Claude takes keys, and one line for the chat.
setup() (
  set -euo pipefail
  umask 077
  export AZURE_CORE_ONLY_SHOW_ERRORS=yes          # (az: no warnings, only what goes wrong)

  GROUP=${GROUP:-wolf-world}                      # the names, the place and the sizes are those of azure.mjs
  REGION=centralindia
  SIZES=(Standard_D2als_v7 Standard_D2als_v6 Standard_F1als_v7 Standard_F2als_v7 Standard_F2als_v6 Standard_D4als_v7 Standard_D4als_v6)
  THINGS=(
    Microsoft.Compute/virtualMachines=world-machine
    Microsoft.Compute/disks=world-disk
    Microsoft.Network/networkSecurityGroups=world-firewall
    Microsoft.Network/virtualNetworks=world-network
    Microsoft.Network/publicIPAddresses=world-address
    Microsoft.Network/networkInterfaces=world-card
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
  APP_NAME=world-azure
  ROLE="World keeper of $GROUP"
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
  limit world-things 'world: only what one machine needs' a08ec900-254a-4555-9bf5-e42af04b5c5c "{\"listOfResourceTypesAllowed\":{\"value\":$(words "${THINGS[@]%=*}")}}"
  limit world-place 'world: only in Central India' e56962a6-4747-49cd-b67b-bf8b01975c4c "{\"listOfAllowedLocations\":{\"value\":$(words "$REGION")}}"
  # (and two of our own: a name is there once in a group, so a list of names is a limit on how many)
  own() {
    if az policy definition create --name "$1" --display-name "$2" --mode Indexed --rules "{\"if\":$3,\"then\":{\"effect\":\"deny\"}}" -o none 2>"$ERR" &&
      again az policy assignment create --name "$1" --display-name "$2" --policy "$1" --scope "$SCOPE" -o none; then
      ok "$2"
    else
      note "Azure did not take this limit: $2. The others hold. Tell Claude: $(head -c 300 "$ERR" | tr '\n' ' ')"
    fi
  }
  ONE=$(for T in "${THINGS[@]}"; do printf '{"allOf":[{"field":"type","equals":"%s"},{"field":"name","equals":"%s"}]},' "${T%=*}" "${T#*=}"; done)
  own world-one 'world: one of each thing' "{\"not\":{\"anyOf\":[${ONE%,}]}}"
  DISK=Microsoft.Compute/disks
  VM=Microsoft.Compute/virtualMachines
  FAST=$(words Premium_LRS Premium_ZRS PremiumV2_LRS UltraSSD_LRS StandardSSD_ZRS)
  own world-disk "world: no big or fast disk" "{\"anyOf\":[
    {\"allOf\":[{\"field\":\"type\",\"equals\":\"$DISK\"},{\"anyOf\":[{\"field\":\"$DISK/diskSizeGB\",\"greater\":64},{\"field\":\"$DISK/sku.name\",\"in\":$FAST}]}]},
    {\"allOf\":[{\"field\":\"type\",\"equals\":\"$VM\"},{\"anyOf\":[{\"field\":\"$VM/storageProfile.osDisk.diskSizeGB\",\"greater\":64},{\"field\":\"$VM/storageProfile.osDisk.managedDisk.storageAccountType\",\"in\":$FAST},{\"count\":{\"field\":\"$VM/storageProfile.dataDisks[*]\"},\"greater\":0}]}]}]}"

  step '5. THE MAILS about the cost'
  MONEY="/subscriptions/$SUB/providers/Microsoft.Consumption/budgets/world-budget?api-version=2026-06-01"
  MAILS=no
  OLD=$(az rest --method get --url "$MONEY" --query '[[properties.amount, properties.timePeriod.startDate, properties.currentSpend.unit]]' -o tsv 2>/dev/null) || OLD=
  read -r WAS START UNIT <<<"$OLD" || true
  if [ -n "$OLD" ] && [ -z "${BUDGET:-}" ]; then
    MAILS=yes
    ok "they are set already: at 50, 80 and 100 percent of $WAS ${UNIT:-} a month"
  else
    TO=${MAIL:-$(az ad signed-in-user show --query mail -o tsv 2>/dev/null)} || TO=
    [ -n "$TO" ] || TO=$(az account show --query user.name -o tsv)
    TO=${TO#live.com#}
    if ! [[ $TO =~ ^[^[:space:]\"\\#]+@[^[:space:]\"\\#]+$ ]]; then
      note 'your e-mail address was not found, so no mails yet. Paste the line again with  MAIL=your@address  in front of it'
    else
      at() { printf '"at%s":{"enabled":true,"operator":"GreaterThanOrEqualTo","threshold":%s,"thresholdType":"Actual","contactEmails":["%s"],"contactRoles":["Owner"]}' "$1" "$1" "$TO"; }
      BODY="{\"properties\":{\"category\":\"Cost\",\"amount\":${BUDGET:-6000},\"timeGrain\":\"Monthly\",\"timePeriod\":{\"startDate\":\"${START:-$(date -u +%Y-%m-01T00:00:00Z)}\"},\"notifications\":{$(at 50),$(at 80),$(at 100)}}}"
      if UNIT=$(az rest --method put --url "$MONEY" --body "$BODY" --query properties.currentSpend.unit -o tsv 2>"$ERR"); then
        MAILS=yes
        ok "Azure writes to you at 50, 80 and 100 percent of ${BUDGET:-6000} ${UNIT:-} a month"
      else
        note 'Azure takes no budget yet; in a new account that can last two days. Paste the same line again the day after tomorrow'
      fi
    fi
  fi
  [ -z "${UNIT:-}" ] || [ "$UNIT" = INR ] || note "this account counts in $UNIT, not in rupees: paste the line again with the right amount in front of it, such as  BUDGET=70"

  step '6. A LOOK at the machine that is wanted'
  FOUND=
  WANTED=(Standard_D2als_v7 Standard_D2als_v6)
  if ! SEEN=$(az vm list-skus -l "$REGION" --size Standard_D2als_v --all --query "[?resourceType=='virtualMachines'].[name, family, to_string(restrictions[?type=='Location'].reasonCode)]" -o tsv 2>"$ERR") ||
    ! LEFT=$(az vm list-usage -l "$REGION" --query '[].[name.value, limit, currentValue]' -o tsv 2>"$ERR"); then
    note 'Azure did not say it just now. It does not matter: Claude sees it when the machine is to be made'
    FOUND=unknown
    WANTED=()
  fi
  left() { awk -v f="$1" 'tolower($1) == tolower(f) { n = $2 - $3 } END { print n + 0 }' <<<"$LEFT"; }
  for S in "${WANTED[@]}"; do
    INFO=$(awk -v s="$S" '$1 == s' <<<"$SEEN")
    read -r _ FAMILY WHY <<<"$INFO" || true
    if [ -z "$INFO" ]; then
      note "$S: Azure does not name it in this place"
    elif [[ $WHY == *[A-Za-z]* && $WHY != null ]]; then
      note "$S: not open to this account yet"
    elif [ "$(left "$FAMILY")" -lt 2 ] || [ "$(left cores)" -lt 2 ]; then
      note "$S: open, but the number this account may have is $(left "$FAMILY") ($(left cores) of all kinds), and 2 are needed"
    else
      ok "$S can be made"
      FOUND=${FOUND:-${S#Standard_}}
    fi
  done
  if [ -z "$FOUND" ] && [ "$KIND" = free ]; then
    note 'so the free account is too small for it: upgrade it to pay as you go, then paste the same line again'
  elif [ -z "$FOUND" ]; then
    note 'so it has to be asked for, which is free: portal, search "Quotas", then as in your steps, part B'
  fi

  step '7. THE KEY'
  APP=$(az ad app list --filter "displayName eq '$APP_NAME'" --query '[0].appId' -o tsv)
  [ -n "$APP" ] || APP=$(az ad app create --display-name "$APP_NAME" --sign-in-audience AzureADMyOrg --query appId -o tsv)
  SP=$(az ad sp list --filter "appId eq '$APP'" --query '[0].id' -o tsv)
  [ -n "$SP" ] || SP=$(again az ad sp create --id "$APP" --query id -o tsv)
  INFO=$(az role definition list --custom-role-only true --scope "$SCOPE" --query "[?roleName=='$ROLE'].[id, join(' ', sort(permissions[0].actions))]" -o tsv)
  read -r ID HAS <<<"$INFO" || true
  SAYS="\"Description\":\"What world/azure.mjs does in the one resource group $GROUP.\",\"Actions\":$(words "${RIGHTS[@]}"),\"AssignableScopes\":[\"$SCOPE\"]"
  if [ -z "$ID" ]; then
    az role definition create --role-definition "{\"Name\":\"$ROLE\",$SAYS}" -o none
  elif [ "$HAS" != "$(printf '%s\n' "${RIGHTS[@]}" | LC_ALL=C sort | tr '\n' ' ' | sed 's/ $//')" ]; then
    az role definition update --role-definition "{\"roleName\":\"$ROLE\",\"id\":\"$ID\",\"roleType\":\"CustomRole\",\"type\":\"Microsoft.Authorization/roleDefinitions\",$SAYS}" -o none
  fi
  HAS=$(az role assignment list --scope "$SCOPE" --query "[?principalId=='$SP'].roleDefinitionName | [0]" -o tsv)
  [ "$HAS" = "$ROLE" ] || again az role assignment create --assignee-object-id "$SP" --assignee-principal-type ServicePrincipal --role "$ROLE" --scope "$SCOPE" -o none
  ok "the application $APP_NAME may do its work in $GROUP, and nothing anywhere else"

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
  printf '\nIn the CHAT, this whole line:\n\nworld-azure tenant=%s size=%s account=%s mails=%s until=%s\n%s\n' "$TENANT" "${FOUND:-none}" "$KIND" "$MAILS" "${UNTIL// /-}" "$LINE"
)
setup
