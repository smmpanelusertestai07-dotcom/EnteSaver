# WHAT aws.sh AND login.sh HAVE TOGETHER: how they ask AWS, what its refusals mean, and which plan the account has.
# Read by them, never run alone. Each brings its own end() (the last line), and T, STEP and NOW_LEFT. The money is said in
# rupees with the tax first, and in AWS's own dollars behind.
# shellcheck shell=bash disable=SC2034
REGION=ap-south-1
unset LC_ALL
export LC_NUMERIC=C LC_COLLATE=C
export AWS_PAGER='' AWS_CLI_AUTO_PROMPT=off AWS_CLI_ERROR_FORMAT=legacy AWS_RETRY_MODE=standard AWS_MAX_ATTEMPTS=5
STEP='the start' NOTE='' NOW_LEFT=''

clean() { # what comes in, without a mail address, the account's number, a key or anybody's name
  sed -E 's/arn:aws[^ ]*/<who>/g; s/[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+/<mail>/g; s/ *[Ee]ncoded authorization failure message:.*//
    s/(AKIA|ASIA|AIDA|AROA)[A-Z0-9]{8,}/<key>/g; s/[0-9]{4}-[0-9]{4}-[0-9]{4}/<number>/g; s/[0-9]{9,}/<number>/g'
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

# ---- asking AWS, and what its refusals mean
A() { aws "$@" --region "$REGION" --output text </dev/null; }
nap() { sleep "${PAUSE:-$1}"; }
code() { # the provider's own word for its refusal
  local c
  c=$(sed -nE 's/.*An error occurred \(([A-Za-z0-9._-]+)\).*/\1/p' "$T/err" | sed -n 1p)
  if [ -z "$c" ] && grep -qiE 'locate credentials|retrieving credentials|refresh.*credentials' "$T/err"; then c=NoCredentials; fi
  if [ -z "$c" ] && grep -qiE 'could not connect|failed to connect|timeout|timed out|connection was closed|connection broken' "$T/err"; then c=NoAnswer; fi
  echo "${c:-Unknown}"
}
why() { # the provider's own words, in one line
  sed -nE 's/^aws: \[ERROR\]: //; s/^An error occurred \([^)]*\) when calling the [^ ]+ operation( \(reached max retries: [0-9]+\))?: //; /[A-Za-z]/p' "$T/err" | tr '\n' ' ' | clean | cut -c 1-240
}
meaning() { # <the word>: WHAT it means, and what to do NOW
  local mail='Look at your mail, and in its spam: does AWS ask for something, or say that the card was not accepted? Do that first.' later='Then paste the same line again.' login='Close this shell. Load the page anew, log in, open CloudShell, and paste the same line again.'
  case $1 in
    PendingVerification)
      WHAT='AWS is still checking the new account'
      NOW="It is not your fault. $mail Else wait 4 hours. $later" ;;
    OptInRequired | SubscriptionRequired*)
      WHAT='AWS has not switched the machines on for this account yet'
      NOW="It is not your fault. $mail Else: a new account may need a day until all of it works. Wait 4 hours. $later" ;;
    Blocked | AccountDisabled | AccountProblem)
      WHAT='AWS has blocked the account'
      NOW='Paste nothing more. Look at your mail, and in its spam, for one from AWS. Send the line: we tell you what to write to AWS.' ;;
    VcpuLimitExceeded | InstanceLimitExceeded)
      WHAT='AWS lets this account use too few processors'
      NOW='New accounts often start so. Waiting alone does not help. Send the line: we tell you where to ask AWS for more.' ;;
    InsufficientInstanceCapacity)
      WHAT='AWS has no free machine of this kind in Mumbai now'
      NOW="It is not your fault. Wait 1 hour. $later" ;;
    Unsupported | UnsupportedOperation)
      WHAT='AWS does not have this kind of machine there'
      NOW='Send the line: we give you another one.' ;;
    InvalidParameterCombination)
      if grep -qi 'free tier' "$T/err"; then WHAT='the Free plan does not allow this kind of machine'; else WHAT='AWS does not take our order as it is'; fi
      NOW='It is not your fault. Send the line: we give you another one.' ;;
    UnauthorizedOperation | AccessDenied* | NotAuthorized)
      if grep -qi 'service control policy' "$T/err"; then
        WHAT='a rule that AWS has set for this account forbids it: this Region, or this service'
        NOW='It is not your fault, and waiting does not help. Change nothing in the account. Send the line.'
      else
        WHAT='this login may not do this'
        NOW='Did you log in with the mail address that opened the account? If not, do that. If yes, the account may be too new: wait 4 hours. Then paste the same line again.'
      fi ;;
    AuthFailure)
      WHAT='AWS does not accept this login, or the account is not ready for machines yet'
      NOW="$mail Else: $login The same again? Then wait 4 hours." ;;
    ExpiredToken* | RequestExpired | InvalidClientTokenId | UnrecognizedClient* | MissingAuthenticationToken | NoCredentials)
      WHAT='the login of this shell is over'
      NOW="$login" ;;
    RequestLimitExceeded | Throttling* | TooManyRequests* | BandwidthLimitExceeded)
      WHAT='AWS was asked too often in a short time'
      NOW="Wait 10 minutes. $later" ;;
    AddressLimitExceeded)
      WHAT='this account has as many addresses as it may have'
      NOW='Send the line: we look at which of them can go.' ;;
    IdempotentParameterMismatch | IdempotentInstanceTerminated)
      WHAT='another window is making this machine just now'
      NOW="Close the other window. Wait 5 minutes. $later" ;;
    InvalidGroup.Duplicate)
      WHAT="there is a group house-$NAME that this line has not made"
      NOW='Send the line.' ;;
    DependencyViolation)
      WHAT='something in the account still uses the group of rules'
      NOW="Wait 10 minutes. $later The same again? Send the line." ;;
    *.NotFound | NoSuchEntity)
      WHAT='AWS does not see yet what it has just made'
      NOW="Wait 5 minutes. $later The same again? Send the line." ;;
    ServiceUnavailable | Unavailable | InternalError | InternalFailure | InternalServer* | NoAnswer)
      WHAT='AWS does not answer now'
      NOW="Wait 10 minutes. $later" ;;
    *)
      WHAT='AWS refuses it, and I do not know this answer'
      NOW='Send the line.' ;;
  esac
}
refused() { # <what is left of what was made>: ends with one plain sentence, and the provider's word for the chat
  local c w
  c=$(code) w=$(why)
  meaning "$c"
  printf '\nIt stops here: %s\n%s\n' "$WHAT" "$NOW"
  [ -z "$1" ] || echo "$1"
  end "STOPPED at: $STEP: $c: $WHAT. AWS says: ${w:-nothing}"
  exit 1
}

# (for awk: rs(<dollars at list price>) is what it is in rupees, at 93 a dollar (26 Dec 2026), with 18 % GST)
# shellcheck disable=SC2016
RUPEES='function rs(usd,  x) { x = usd * 93 * 1.18; if (x < 20) return sprintf("Rs %.1f", x); x = int(x + 0.5); return x < 1000 ? "Rs " x : sprintf("Rs %d,%03d", int(x / 1000), x % 1000) } '
rupees() { awk -v usd="$1" "$RUPEES"'BEGIN { print rs(usd) }'; }

PLAN='' ENDS='' LEFT='' UNTIL=''
plan() { # FREE, PAID, or nothing: the question is refused. (Its service answers in one region only, for all of them)
  local i
  GOT='' PLAN='' ENDS='' LEFT='' UNTIL=''
  for i in 1 2 3; do
    ! GOT=$(aws freetier get-account-plan-state --region us-east-1 --output text \
      --query '[accountPlanType,accountPlanStatus,accountPlanRemainingCredits.amount,accountPlanExpirationDate]' 2>"$T/err" </dev/null) || break
    # (a service that is only busy may know it a moment later, and PAID must not slip through)
    case $(code) in Throttling* | TooManyRequests* | Internal* | *Unavailable | NoAnswer) [ "$i" = 3 ] || nap 5 ;; *) break ;; esac
  done
  read -r PLAN ENDS LEFT UNTIL <<<"$GOT" || true
  [[ $LEFT =~ ^[0-9]+(\.[0-9]+)?$ ]] || LEFT=''
  [[ $UNTIL =~ ^20[0-9]{2}-[0-9]{2}-[0-9]{2} ]] && UNTIL=${UNTIL:0:10} || UNTIL=''
  case $PLAN in
    FREE)
      if [ "$ENDS" = EXPIRED ]; then echo 'The Free plan of this account is OVER: AWS closes the account.'
      else
        echo 'The Free plan: what is used comes out of the credit, and normally no bill comes. (AWS may charge all the same if it decides that this account may not have the plan, for example because there was an account before.)'
        [ -z "$LEFT$UNTIL" ] || echo "${LEFT:+Credit left: enough for about $(rupees "$LEFT") of use, with GST ($LEFT US dollars). }${UNTIL:+The plan ends on $UNTIL at the latest.}"
      fi ;;
    PAID) echo 'The PAID plan: what is used above the credit is charged.' ;;
    *) PLAN='' && echo 'AWS does not say which plan the account has. On a PAID plan a machine costs money. This page says which one it is: https://console.aws.amazon.com/billing/home' && NOTE=' (the plan is not known)' ;;
  esac
  [ "$PLAN" != PAID ] || NOTE=' (PAID plan)'
}
