// The machine in Mumbai at AWS in one paste (../aws.sh): the line itself runs here, git really fetches the kit from a
// repository beside it, and the provider's program is a stand-in that keeps what exists in a folder, refuses what the
// real one refuses (a group that is in use, an address on a machine that is not running yet), can be told to give any
// other refusal, and writes every call down. Nothing outside is asked.
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { appendFileSync, chmodSync, mkdirSync, readFileSync, readdirSync, rmSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { test } from 'node:test';
import { newPair } from '../seal.mjs';
import { textOf } from '../start.mjs';
import { API, REPO, folder, repository } from './machine.mjs';

const OPERATOR = `seal ${newPair('seal').pub}\nsign ${newPair('sign').pub}\n`;
const COMMIT = repository().again((dir) => writeFileSync(join(dir, 'house/operator.txt'), OPERATOR));
const HOST = '203-0-113-7.sslip.io';

// What exists: is/i-1 "<kind> <zone> <state> <tag> <address>", is/eipalloc-1 "<ip> <machine> <tag>", is/sg-1 "<name> <tag>",
// is/vpc-1. is/i-1.why: why it ended, is/i-1.born: when it was started, is/i-1.hours: its clock. quota: the processors. plays: somebody plays. later: the other window's machine, seen after a refusal;
// beside: the same, made in the same moment as ours. no: "<operation>|<a part of the call>|once or always|<word>|<message>", the refusals it is told to give.
const AWS = `#!/bin/bash
printf '%q ' "$@" >>"$CLOUD/calls"; echo >>"$CLOUD/calls"
service=$1 op=$2 all="$*" is=$CLOUD/is
no() { printf '\\naws: [ERROR]: An error occurred (%s) when calling the %s operation: %s\\n' "$1" "$op" "$2" >&2; exit 254; }
while IFS='|' read -r o part often word message; do
  [ "$o" = "$op" ] && [[ "$all" == *"$part"* ]] || continue
  [ "$often" != once ] || { grep -vxF -- "$o|$part|$often|$word|$message" "$CLOUD/no" >"$CLOUD/no.n"; mv "$CLOUD/no.n" "$CLOUD/no"; }
  case $word in
    lost) lost=1 ;;
    slow) sleep "$message" ;;
    key) kill -s "$message" 0; sleep 1 ;; # (Ctrl+C reaches all that runs in the window)
    raw) echo "$message" >&2; exit 255 ;;
    empty) exit 0 ;;
    IdempotentParameterMismatch) [ ! -e "$CLOUD/later" ] || mv "$CLOUD/later" "$is/i-1"; no "$word" "$message" ;; # (now the other window's machine is seen)
    *) no "$word" "$message" ;;
  esac
done <"$CLOUD/no"
shift 2
args=("$@")
of() { local i; for ((i = 0; i < \${#args[@]}; i++)); do [ "\${args[i]}" != "$1" ] || { echo "\${args[i + 1]}"; return; }; done; }
query=$(of --query)
want() { [ "$query" = "$1" ] || { echo "the stand-in does not know this question: $query" >&2; exit 252; }; }
put() { echo "$2" >"$is/$1"; }
tagged() { sed -nE 's/.*Key=wolf-house,Value=([a-z0-9-]+)\\}.*/\\1/p' <<<"$1"; }
mine=$(sed -nE 's/.*Name=tag:wolf-house,Values=([a-z0-9-]+).*/\\1/p' <<<"$all")
each() { local f; for f in "$is/$1"-*; do case $f in *'*' | *.*) ;; *) echo "\${f##*/} $(cat "$f")" ;; esac; done; }
case "$service $op" in
  'sts get-caller-identity') echo 123456789012; exit ;;
  'freetier get-account-plan-state') [ "$(of --region)" = us-east-1 ] || no EndpointError 'no such region'; cat "$CLOUD/plan"; exit ;;
esac
[ "$(of --region)" = ap-south-1 ] || { echo 'another region' >&2; exit 252; }
case "$service $op" in
  'service-quotas get-service-quota') [ "$(of --quota-code)" = L-1216C47A ] || no NoSuchResourceException 'no such quota'; cat "$CLOUD/quota" ;;
  'ssm get-parameter') echo ami-0123456789abcdef0 ;;
  'ec2 describe-images') printf '2026-12-01T00:00:00.000Z\\tami-0bbb\\n2026-12-15T00:00:00.000Z\\tami-0ccc\\n2026-11-01T00:00:00.000Z\\tami-0aaa\\n' ;;
  'ec2 describe-vpcs') [ ! -e "$is/vpc-1" ] || echo vpc-1 ;;
  'ec2 create-default-vpc') [ ! -e "$is/vpc-1" ] || no DefaultVpcAlreadyExists 'A default VPC already exists'; put vpc-1 x ;;
  'ec2 describe-subnets') cat "$CLOUD/nets" ;;
  'ec2 describe-instance-type-offerings') cat "$CLOUD/zones" ;;
  'ec2 describe-security-groups') want 'SecurityGroups[].[GroupId]'; each sg | awk -v t="$mine" '$3 == t {print $1}' ;;
  'ec2 create-security-group')
    ! each sg | grep -q " $(of --group-name) " || no InvalidGroup.Duplicate 'The security group already exists for VPC'
    put sg-1 "$(of --group-name) $(tagged "$all")"; echo sg-1 ;;
  'ec2 authorize-security-group-ingress')
    ! grep -qx "$(of --port)" "$is/sg-1.in" 2>/dev/null || no InvalidPermission.Duplicate 'the specified rule already exists'
    of --port >>"$is/sg-1.in" ;;
  'ec2 describe-security-group-rules')
    want 'SecurityGroupRules[?!IsEgress].[IpProtocol,FromPort,ToPort]'
    sort -u "$is/$(sed -nE 's/.*Name=group-id,Values=([a-z0-9-]+).*/\\1/p' <<<"$all").in" | awk '{print "tcp\\t" $1 "\\t" $1}' ;;
  'ec2 delete-security-group')
    ! each i | grep -vq terminated || no DependencyViolation 'resource sg-1 has a dependent object'
    rm -f "$is/$(of --group-id)" "$is/$(of --group-id).in" ;;
  'ec2 describe-addresses')
    if [[ $query == *wolf-house* ]]; then each eipalloc | awk '$4 {print $4}'; exit; fi
    each eipalloc | awk -v t="$mine" -v q="$query" '$4 == t {if (q ~ /PublicIp/) print $1 "\\t" $2 "\\t" $3; else print $1}' ;;
  'ec2 allocate-address') put eipalloc-1 "203.0.113.7 None $(tagged "$all")"; 
    [ -z "$lost" ] || { echo 'Read timeout on endpoint URL: "https://ec2.ap-south-1.amazonaws.com/"' >&2; exit 255; }
    printf 'eipalloc-1\\t203.0.113.7\\n' ;;
  'ec2 associate-address')
    m=$(of --instance-id); read -r k z s t <"$is/$m"
    [ "$s" = running ] || no IncorrectInstanceState "The pending-instance-creation instance to which 'eni-1' is attached is not in a valid state for this operation"
    read -r ip was t <"$is/$(of --allocation-id)"; put "$(of --allocation-id)" "$ip $m $t" ;;
  'ec2 release-address')
    a=$(of --allocation-id); [ -e "$is/$a" ] || no InvalidAllocationID.NotFound 'The allocation ID does not exist'
    read -r ip m t <"$is/$a"
    [ "$m" = None ] || grep -q terminated "$is/$m" || no InvalidIPAddress.InUse 'Address is in use'
    rm "$is/$a" ;;
  'ec2 run-instances')
    grep -qxF -- "$(of --instance-type) $(of --subnet-id)" "$CLOUD/full" && no InsufficientInstanceCapacity 'We currently do not have sufficient capacity in the Availability Zone you requested'
    grep -qxF -- "$(of --instance-type)" "$CLOUD/notfree" && no InvalidParameterCombination "The specified instance type is not eligible for Free Tier. For a list of Free Tier instance types, run 'describe-instance-types' with the filter 'free-tier-eligible=true'."
    [ -e "$is/$(of --security-group-ids)" ] || no InvalidGroup.NotFound 'The security group does not exist'
    f=$(of --user-data)
    # (AWS's own rule, ec2-api-idempotency: a word counts once in each zone, for as long as AWS keeps it, also when the machine has ended)
    word=$CLOUD/word-$(of --subnet-id)-$(of --client-token)
    order=$( { printf '%s\\n' "$@" | grep -v '^file://'; cat "\${f#file://}"; } | sha256sum)
    if [ -n "$(of --client-token)" ] && [ -e "$word" ]; then
      [ "$(sed -n 1p "$word")" = "$order" ] || no IdempotentParameterMismatch 'The request uses the same client token as a previous, but non-identical request'
      sed -n 2p "$word"; exit
    fi
    n=$(($(each i | wc -l) + 1))
    z=$(awk -v s="$(of --subnet-id)" '$2 == s {print $1}' "$CLOUD/nets")
    put i-$n "$(of --instance-type) $z pending $(tagged "$all")"
    cp "\${f#file://}" "$is/i-$n.text"
    sed -nE 's/.*Key=wolf-house-hours,Value=([0-9a-z]+)\\}.*/\\1/p' <<<"$all" >"$is/i-$n.hours"
    [ -z "$(of --client-token)" ] || printf '%s\\ni-%s\\n' "$order" "$n" >"$word"
    [ ! -e "$CLOUD/beside" ] || mv "$CLOUD/beside" "$is/i-9"
    [ -z "$lost" ] || { echo 'Read timeout on endpoint URL: "https://ec2.ap-south-1.amazonaws.com/"' >&2; exit 255; }
    echo i-$n ;;
  'ec2 describe-instances')
    group=$(sed -nE 's/.*Name=instance.group-id,Values=([a-z0-9-]+).*/\\1/p' <<<"$all")
    states=$(sed -nE 's/.*Name=instance-state-name,Values=([a-z,-]+).*/\\1/p' <<<"$all") id=$(of --instance-ids)
    each i | while read -r i k z s t; do
      [ -z "$id" ] || [ "$i" = "$id" ] || continue
      [ -z "$mine" ] || [ "$t" = "$mine" ] || continue
      [ -z "$group" ] || [ -e "$is/$i.in-$group" ] || continue
      [[ "$all" != *Name=tag-key,Values=wolf-house* ]] || [ -n "$t" ] || continue
      # (what it was is told once, and by the next question it has gone on)
      case $s in pending) n=running; [ ! -e "$CLOUD/dies" ] || n=terminated ;; stopping) n=stopped ;; shutting-down) n=terminated ;; *) n=$s ;; esac
      [ "$n" = "$s" ] || put "$i" "$k $z $n $t"
      [ -n "$id" ] || [[ ",$states," == *",$s,"* ]] || continue
      case $query in
        *PublicIpAddress*) awk -v i="$i" '$2 == i {print $1}' "$is"/eipalloc-* ;;
        *InstanceType*) printf '%s\\t%s\\t%s\\t%s\\t%s\\t%s\\n' "$i" "$k" "$z" "$s" "$(cat "$is/$i.born" 2>/dev/null || echo 2026-12-25T10:00:00+00:00)" "$(cat "$is/$i.hours" 2>/dev/null || echo None)" ;;
        *InstanceId,LaunchTime*) printf '%s\\t%s\\t%s\\t%s\\n' "$i" "$(cat "$is/$i.born" 2>/dev/null || echo 2026-12-25T10:00:00+00:00)" "$(cat "$is/$i.hours" 2>/dev/null || echo None)" "$t" ;;
        *LaunchTime*) printf '%s\\t%s\\n' "$(cat "$is/$i.born" 2>/dev/null || echo 2026-12-25T10:00:00+00:00)" "$i" ;;
        *wolf-house*) echo "$t" ;;
        *StateReason*) if [ "$s" = terminated ]; then printf '%s\\t%s\\n' "$s" "$(cat "$is/$i.why" 2>/dev/null || echo 'Client.VolumeLimitExceeded: Volume limit exceeded')"; else printf '%s\\tNone\\n' "$s"; fi ;;
        *) echo "$i" ;;
      esac
    done ;;
  'ec2 describe-instance-attribute') want UserData.Value; base64 -w 0 "$is/$(of --instance-id).text" ;;
  'ec2 get-console-output') printf '[   12.3] systemd[1]: \\342\\227\\217 Started.\\r\\nhouse: 4 Docker, its packages\\r\\n' ;;
  'ec2 describe-volumes') cat "$is/volume" 2>/dev/null ;;
  'ec2 terminate-instances') for i in "\${args[@]}"; do case $i in i-*) read -r k z s t <"$is/$i"; put "$i" "$k $z shutting-down $t" ;; esac; done ;;
  'ec2 reboot-instances') rm -f "$CLOUD/hangs" ;;
  'ec2 stop-instances') rm -f "$CLOUD/hangs"; for i in "\${args[@]}"; do case $i in i-*) read -r k z s t <"$is/$i"; [ "$s" = stopped ] || put "$i" "$k $z stopping $t" ;; esac; done ;;
  'ec2 start-instances') m=$(of --instance-ids); read -r k z s t <"$is/$m"; [ "$s" = stopped ] || no IncorrectInstanceState 'not stopped'; put "$m" "$k $z pending $t" ;;
  *) echo "what is $service $op?" >&2; exit 252 ;;
esac
exit 0
`;
const CURL = `#!/bin/bash
[ ! -e "$CLOUD/slow" ] || sleep 1
while [ $# -gt 1 ]; do [ "$1" != -o ] || o=$2; shift; done
case $1 in http://203.0.113.7/) [ -e "$CLOUD/renamed" ]; exit ;; esac
[ ! -e "$CLOUD/renamed" ] || exit 60
case $1 in */house/idle) [ ! -e "$CLOUD/plays" ] || exit 22; said=idle ;; *) said='{"state":"x"}' ;; esac
[ ! -e "$CLOUD/hangs" ] && grep -q ' i-' "$CLOUD"/is/eipalloc-1 2>/dev/null && grep -q ' running ' "$CLOUD"/is/i-* && echo "$said" >"$o"
`;
const NETS = 'ap-south-1c\tsubnet-c\nap-south-1a\tsubnet-a\nap-south-1b\tsubnet-b\n';
const FREE = 'FREE\tACTIVE\t100.0\t2027-06-25T06:25:00+00:00\n';
// (the day that these tests think it is: 181 days before the plan ends)
const NOW = Date.UTC(2026, 11, 26, 6, 25) / 1000;
const every = (...kinds) => kinds.flatMap((k) => ['a', 'b', 'c'].map((z) => `${k} subnet-${z}\n`)).join('');

/** An account: its plan, its network, what is full, what it refuses. */
function account({ plan = FREE, vpc = true, nets = NETS, zones = 'ap-south-1a\nap-south-1b\nap-south-1c\n', full = '', notfree = '', quota = '5.0\n', no = [] } = {}) {
  const T = folder();
  for (const d of ['is', 'bin']) mkdirSync(join(T, d));
  for (const [k, v] of Object.entries({ plan, nets, zones, full, notfree, quota, now: `${NOW}\n`, no: no.map((l) => `${l}\n`).join(''), calls: '' })) writeFileSync(join(T, k), v);
  if (vpc) writeFileSync(join(T, 'is/vpc-1'), 'x\n');
  for (const [k, v] of Object.entries({ aws: AWS, curl: CURL, date: '#!/bin/bash\n[ "$*" != "-u +%Y%m%d%H" ] || { echo 2026122510; exit; }\n[ "$*" != "-u +%s" ] || [ ! -e "$CLOUD/now" ] || { cat "$CLOUD/now"; exit; }\nexec /usr/bin/date "$@"\n' })) {
    writeFileSync(join(T, 'bin', k), v);
    chmodSync(join(T, 'bin', k), 0o755);
  }
  return {
    T,
    is: () => readdirSync(join(T, 'is')).filter((f) => !f.includes('.') && !readFileSync(join(T, 'is', f), 'utf8').includes(' terminated ')).sort(),
    read: (f) => readFileSync(join(T, 'is', f), 'utf8'),
    set: (f, text) => writeFileSync(join(T, f), text),
    /** The line in that shell: { code, said, last, calls }. */
    paste(line, more = {}) {
      writeFileSync(join(T, 'calls'), '');
      const r = spawnSync('bash', ['-c', line], {
        encoding: 'utf8', timeout: 600000,
        env: { PATH: `${join(T, 'bin')}:/usr/bin:/bin`, CLOUD: T, HOME: T, TMPDIR: T, PAUSE: '0', TRIES: '3', GIT_CONFIG_COUNT: '2', GIT_CONFIG_KEY_0: `url.file://${repository().dir}.insteadOf`, GIT_CONFIG_VALUE_0: REPO, GIT_CONFIG_KEY_1: 'safe.directory', GIT_CONFIG_VALUE_1: '*', ...more },
      });
      const said = `${r.stdout}${r.stderr}`;
      const calls = readFileSync(join(T, 'calls'), 'utf8').trim().split('\n').filter(Boolean);
      if (process.env.AWS_CALLS) appendFileSync(process.env.AWS_CALLS, `${calls.join('\n')}\n`); // (for the real program's own reader: HOUSE.txt, WHAT IS PROVEN)
      return { code: r.status, said, last: r.stdout.trim().split('\n').at(-1), calls };
    },
  };
}
/** The line that the owner gets (HOUSE.txt, AWS). */
const line = (what = `up --api ${API}`, commit = COMMIT) => `cd; rm -rf wolf; git init -q wolf; cd wolf; git remote add origin ${REPO}; git fetch -q --depth 1 --filter=blob:none origin ${commit}; git checkout -q FETCH_HEAD LoneWolfArena/server/house; bash LoneWolfArena/server/house/aws.sh ${what}\n`;
const makes = (r) => r.calls.map((c) => c.split(' ')[1]).filter((c) => !/^(get|describe)-/.test(c));

test('one paste makes all of it, in the order in which each part has what it needs; the same line again makes nothing', () => {
  const a = account();
  const r = a.paste(line());
  assert.equal(r.code, 0, r.said);
  assert.equal(r.last, `HOUSE a1 ${HOST} c7i-flex.large ap-south-1a ready`);
  assert.deepEqual(makes(r), ['create-security-group', 'authorize-security-group-ingress', 'authorize-security-group-ingress', 'allocate-address', 'run-instances', 'associate-address']);
  const run = r.calls.find((c) => c.includes('run-instances')).replaceAll('\\', '');
  for (const flag of ['--image-id ami-0123456789abcdef0', '--instance-type c7i-flex.large', '--count 1', '--subnet-id subnet-a', '--security-group-ids sg-1', '--no-associate-public-ip-address',
    '--instance-initiated-shutdown-behavior stop', '{Key=wolf-house-hours,Value=6}', 'DeviceName=/dev/sda1,Ebs={VolumeSize=10,VolumeType=gp3,Encrypted=true,DeleteOnTermination=true}', '--metadata-options HttpTokens=required,HttpPutResponseHopLimit=1,HttpEndpoint=enabled',
    'ResourceType=instance,Tags=[{Key=wolf-house,Value=a1}', 'ResourceType=volume,Tags=[{Key=wolf-house,Value=a1}', 'ResourceType=network-interface,Tags=[{Key=wolf-house,Value=a1}']) assert.ok(run.includes(flag), `${flag}\n${run}`);
  assert.ok(!/profile|key-name|spot/i.test(run), 'no right in the account, and no key');
  assert.equal(a.read('sg-1.in'), '80\n443\n', 'nothing else comes in');
  // the machine's text is the one that house.mjs text writes for the same machine, and short enough
  const text = textOf({ name: 'a1', host: HOST, api: API, repo: REPO, commit: COMMIT, free: 100, hours: 6, operator: OPERATOR });
  assert.equal(a.read('i-1.text'), text);
  assert.ok(Buffer.byteLength(text) <= 16384);
  assert.match(r.said, /at Rs 93 a dollar and with 18 % GST: machine Rs 6,793, address Rs 401, disk Rs 100, together about Rs 7,293 a month \(Rs 10\.0 an hour\)\. At AWS: 66 US dollars a month before tax/);
  assert.match(r.said, /The credit is enough for about 45 days/);

  const again = a.paste(line());
  assert.equal(again.code, 0, again.said);
  assert.equal(again.last, r.last);
  assert.deepEqual(makes(again), []);
});

test('it calls nothing but its own list, always in Mumbai, and never what ends the Free plan', () => {
  const a = account({ vpc: false });
  const seen = [line(), line(), ...['look', 'again', 'off', 'guard', 'look', 'again', 'away'].map((w) => line(w))].flatMap((l) => {
    const r = a.paste(l);
    assert.equal(r.code, 0, r.said);
    return r.calls;
  });
  const list = /^(sts get-caller-identity|ssm get-parameter|service-quotas get-service-quota|ec2 (describe-(instances|vpcs|subnets|security-groups|security-group-rules|instance-type-offerings|addresses|volumes|instance-attribute|images)|get-console-output|(create|delete)-security-group|create-default-vpc|authorize-security-group-ingress|(allocate|associate|release)-address|(run|start|stop|reboot|terminate)-instances)) .*--region ap-south-1 --output text ?$/;
  for (const c of seen) if (!c.startsWith('freetier get-account-plan-state --region us-east-1 --output text ')) assert.match(c, list);
  assert.deepEqual(a.is(), ['vpc-1'], 'away leaves nothing that costs money');
  // and in all of the script no other service is named: no organization, no support plan, no bill, no user, no key
  const text = ['aws.sh', 'cloud.sh'].map((f) => readFileSync(new URL(`../${f}`, import.meta.url), 'utf8')).join('').replace(/^ *#.*$/gm, '');
  assert.deepEqual([...new Set([...text.matchAll(/(?:^|[ (])(?:A|aws) ([a-z][a-z0-9-]+) (?:"\$@|[a-z]+-[a-z])/gm)].map((m) => m[1]))].sort(), ['ec2', 'freetier', 'service-quotas', 'ssm', 'sts']);
});

test('the best machine that the plan allows and that Mumbai has: one kind after the other, zone by zone', () => {
  for (const [what, more, last] of [
    ['', { full: 'c7i-flex.large subnet-a\n' }, 'c7i-flex.large ap-south-1b'],
    ['', { zones: 'ap-south-1c\n' }, 'c7i-flex.large ap-south-1c'],
    ['', { no: ['run-instances|c7i-flex.large --count 1 --subnet-id subnet-a|always|Unsupported|Your requested instance type is not supported in your requested Availability Zone (ap-south-1a).'], zones: '' }, 'c7i-flex.large ap-south-1b'],
    ['', { full: every('c7i-flex.large') }, 'm7i-flex.large ap-south-1a'],
    ['', { notfree: 'c7i-flex.large\nm7i-flex.large\n' }, 't3.small ap-south-1a'],
    ['', { no: ['describe-instance-type-offerings||always|UnauthorizedOperation|no'] }, 'c7i-flex.large ap-south-1a'],
    [' --size small', {}, 't3.small ap-south-1a'],
    [' --size tiny', {}, 't3.micro ap-south-1a'],
  ]) {
    const r = account(more).paste(line(`up --api ${API}${what}`));
    assert.equal(r.code, 0, r.said);
    assert.equal(r.last, `HOUSE a1 ${HOST} ${last} ready`);
  }
});

test('no machine to be had: it says which were asked for and why not, and nothing stays that costs money', () => {
  const a = account({ full: every('c7i-flex.large', 't3.small'), notfree: 'm7i-flex.large\n' });
  const r = a.paste(line());
  assert.equal(r.code, 1);
  assert.match(r.last, /^HOUSE a1 - - - STOPPED at: 6 of 7: the machine: Mumbai has none for this account now \(c7i-flex\.large no room, m7i-flex\.large not on this plan, t3\.small no room\)\. AWS says: We currently do not have/);
  assert.match(r.said, /\nNothing is left that costs money\. It is not your fault\. Paste the same line again in an hour\.\n/);
  assert.deepEqual(a.is(), ['sg-1', 'vpc-1']);
  // (an address that was there before is not this line's to take away)
  a.set('is/eipalloc-1', '203.0.113.7 None a1\n');
  assert.match(a.paste(line()).said, /\nThe address stays, and costs a little every hour\./);
  assert.ok(a.is().includes('eipalloc-1'));
  const none = account({ notfree: 'c7i-flex.large\nm7i-flex.large\nt3.small\n' }).paste(line());
  assert.match(none.said, /It is not your fault\. Send the line\.\n/);
});

const WORDS = [
  ['PendingVerification', 'Your account is currently being verified.', 'AWS is still checking the new account', /wait 4 hours/],
  ['OptInRequired', 'You are not subscribed to this service.', 'AWS has not switched the machines on for this account yet', /that the card was not accepted\? Do that first\.[^\n]*Wait 4 hours/],
  ['Blocked', 'This account is currently blocked.', 'AWS has blocked the account', /Paste nothing more/],
  ['VcpuLimitExceeded', 'You have requested more vCPU capacity than your current vCPU limit of 1 allows.', 'AWS lets this account use too few processors', /Send the line/],
  ['InvalidParameterCombination', 'The parameter x cannot be used with y.', 'AWS does not take our order as it is', /Send the line/],
  ['UnauthorizedOperation', 'You are not authorized to perform this operation. User: arn:aws:sts::123456789012:assumed-role/Owner/first.last@example.com is not authorized to perform: ec2:RunInstances. Encoded authorization failure message: AbC-dEf_123', 'this login may not do this', /mail address that opened the account/],
  ['AuthFailure', 'AWS was not able to validate the provided access credentials', 'AWS does not accept this login, or the account is not ready for machines yet', /that the card was not accepted\? Do that first\.[^\n]*log in[^\n]*wait 4 hours/],
  ['RequestLimitExceeded', 'Request limit exceeded.', 'AWS was asked too often in a short time', /Wait 10 minutes/],
  ['ExpiredToken', 'The security token included in the request is expired', 'the login of this shell is over', /Load the page anew/],
  ['RequestExpired', 'Request has expired.', 'the login of this shell is over', /Load the page anew/],
  ['ServiceUnavailable', 'The service is unavailable.', 'AWS does not answer now', /Wait 10 minutes/],
  ['SomethingNew', 'Nobody has seen this in 1234-5678-9012, first.last@example.com, ASIAABCDEFGHIJKLMNOP.', 'AWS refuses it, and I do not know this answer', /Send the line/],
];
test('each refusal is one plain sentence and what to do, the provider\'s word for the chat, and nothing left that costs', () => {
  for (const [word, message, means, now] of WORDS) {
    const a = account({ no: [`run-instances||always|${word}|${message}`] });
    const r = a.paste(line());
    assert.equal(r.code, 1, r.said);
    assert.ok(r.last.startsWith(`HOUSE a1 - - - STOPPED at: 6 of 7: the machine: ${word}: ${means}. AWS says: `), r.last);
    assert.ok(r.said.includes(`\nIt stops here: ${means}\n`), r.said);
    assert.match(r.said, now);
    assert.match(r.said, /\nNothing is left that costs money\.\n/);
    assert.deepEqual(a.is(), ['sg-1', 'vpc-1']);
    for (const secret of ['123456789012', '1234-5678-9012', 'example.com', 'arn:', 'AbC-dEf', 'ASIA']) assert.ok(!r.said.includes(secret), `${secret}\n${r.said}`);
    assert.equal(makes(r).filter((c) => c === 'run-instances').length, 1, 'another try does not mend it');
  }
});

test('a refusal at any other step says so in the same way, and no address stays behind', () => {
  for (const [op, at, is] of [
    ['get-caller-identity', '1 of 7: your account', ['vpc-1']], ['describe-instances', '1 of 7: your account', ['vpc-1']], ['describe-addresses', '1 of 7: your account', ['vpc-1']],
    ['describe-vpcs', '2 of 7: the network that AWS has ready in Mumbai', ['vpc-1']], ['describe-subnets', '2 of 7: the network that AWS has ready in Mumbai', ['vpc-1']],
    ['create-security-group', '3 of 7: only the game comes in', ['vpc-1']], ['authorize-security-group-ingress', '3 of 7: only the game comes in', ['sg-1', 'vpc-1']],
    ['allocate-address', '5 of 7: an address that stays', ['sg-1', 'vpc-1']],
  ]) {
    const a = account({ no: [`${op}||always|PendingVerification|Your account is currently being verified.`] });
    const r = a.paste(line());
    assert.equal(r.code, 1, r.said);
    assert.equal(r.last, `HOUSE a1 - - - STOPPED at: ${at}: PendingVerification: AWS is still checking the new account. AWS says: Your account is currently being verified.`);
    assert.deepEqual(a.is(), is);
  }
  // what the program says without having reached AWS
  for (const [raw, word] of [
    ['Unable to locate credentials. You can configure credentials by running "aws configure".', 'NoCredentials: the login of this shell is over'],
    ['Error when retrieving credentials from container-role: Error retrieving metadata: Received non 200 response 500', 'NoCredentials: the login of this shell is over'],
    ['Could not connect to the endpoint URL: "https://sts.ap-south-1.amazonaws.com/"', 'NoAnswer: AWS does not answer now'],
    ['Failed to connect to proxy URL: "http://127.0.0.1:9"', 'NoAnswer: AWS does not answer now'],
  ]) assert.ok(account({ no: [`get-caller-identity||always|raw|${raw}`] }).paste(line()).last.includes(`: ${word}. AWS says: `));
});

test('the plan: free goes on; paid, and one that AWS does not tell, stop before anything is made, unless --paid', () => {
  const paid = account({ plan: 'PAID\tACTIVE\t80.5\tNone\n' });
  const r = paid.paste(line());
  assert.equal(r.code, 1);
  assert.equal(r.last, 'HOUSE a1 - - - STOPPED at: 1 of 7: your account: this account is on the PAID plan: AWS can charge money for a machine');
  assert.deepEqual(makes(r), []);
  const yes = paid.paste(line(`up --api ${API} --paid`));
  assert.equal(yes.last, `HOUSE a1 ${HOST} c7i-flex.large ap-south-1a ready (PAID plan)`);
  assert.doesNotMatch(yes.said, /The Free plan/);
  for (const more of [{ no: ['get-account-plan-state||always|AccessDeniedException|no'] }, { plan: 'None\tNone\tNone\tNone\n' }]) {
    const a = account(more);
    const no = a.paste(line());
    assert.equal(no.last, 'HOUSE a1 - - - STOPPED at: 1 of 7: your account: AWS does not say which plan this account has, and on a PAID one a machine costs money');
    assert.match(no.said, /Nothing was made\. Send the line\. With --paid at the end of the line it goes on all the same\./);
    assert.deepEqual(makes(no), []);
    const u = a.paste(line(`up --api ${API} --paid`));
    assert.equal(u.last, `HOUSE a1 ${HOST} c7i-flex.large ap-south-1a ready (the plan is not known)`);
    assert.match(u.said, /AWS does not say which plan the account has\./);
    assert.doesNotMatch(u.said, /The Free plan/);
  }
  const over = account({ plan: 'FREE\tEXPIRED\t0.0\t2027-06-25T06:25:00+00:00\n' }).paste(line());
  assert.match(over.last, /the Free plan of this account is over$/);
  // (a Free plan without credit: AWS closes the account when something costs. Not told how much: it stops too)
  for (const left of ['0.0', '0', '0.99']) {
    const empty = account({ plan: `FREE\tACTIVE\t${left}\t2027-06-25T06:25:00+00:00\n` }).paste(line());
    assert.equal(empty.code, 1);
    assert.equal(empty.last, 'HOUSE a1 - - - STOPPED at: 1 of 7: your account: the Free plan of this account has no credit left: with a machine AWS would close the account');
    assert.match(empty.said, /\nNothing was made\. Send the line\.\n/);
    assert.deepEqual(makes(empty), []);
  }
  const dumb = account({ plan: 'FREE\tACTIVE\tNone\tNone\n' });
  assert.match(dumb.paste(line()).last, /AWS does not say how much credit is left, and without credit it would close the account$/);
  assert.match(dumb.paste(line(`up --api ${API} --paid`)).last, / ready$/);
  for (const left of ['1.0', '100.0']) assert.match(account({ plan: `FREE\tACTIVE\t${left}\t2027-06-25T06:25:00+00:00\n` }).paste(line()).last, / ready$/, left);
});

test('a rule of the provider for the whole account is told as that, and not as a wrong login', () => {
  const rule = 'You are not authorized to perform this operation. User: arn:aws:iam::0:root is not authorized to perform: ec2:RunInstances with an explicit deny in a service control policy';
  const r = account({ no: [`run-instances||always|UnauthorizedOperation|${rule}`] }).paste(line());
  assert.equal(r.code, 1);
  assert.match(r.said, /It stops here: a rule that AWS has set for this account forbids it: this Region, or this service\nIt is not your fault, and waiting does not help\./);
  assert.doesNotMatch(r.said, /Did you log in with the mail address/);
  assert.match(account({ no: ['run-instances||always|UnauthorizedOperation|You are not authorized to perform this operation.'] }).paste(line()).said, /It stops here: this login may not do this\nDid you log in/);
});

test('a network that is missing is made, after a line that says so; one without a place for a machine ends it', () => {
  const a = account({ vpc: false });
  const r = a.paste(line());
  assert.equal(r.code, 0, r.said);
  assert.match(r.said, /I let AWS make it: it costs nothing/);
  assert.equal(makes(r)[0], 'create-default-vpc');
  const no = account({ vpc: false, no: ['create-default-vpc||always|OperationNotPermitted|not now'] }).paste(line());
  assert.match(no.last, /STOPPED at: 2 of 7: .*: OperationNotPermitted: /);
  assert.match(account({ nets: '' }).paste(line()).last, /has no part where a machine can stand$/);
});

test('a new account without the list of pictures: the newest one of the same maker is taken', () => {
  const r = account({ no: ['get-parameter||always|AccessDeniedException|no'] }).paste(line());
  assert.equal(r.code, 0, r.said);
  assert.ok(r.calls.find((c) => c.includes('run-instances')).includes('--image-id ami-0ccc '));
});

test('an answer that is lost: it does not say that nothing is left, and the same line finds the machine', () => {
  const a = account({ no: ['run-instances||once|lost|'] });
  const r = a.paste(line());
  assert.equal(r.code, 1);
  assert.match(r.last, /NoAnswer: AWS does not answer now/);
  assert.match(r.said, /A machine may have been made all the same, and then it costs\. The same line again finds it\./);
  assert.deepEqual(a.is(), ['eipalloc-1', 'i-1', 'sg-1', 'vpc-1']);
  const again = a.paste(line());
  assert.equal(again.last, `HOUSE a1 ${HOST} c7i-flex.large ap-south-1a ready`);
  assert.deepEqual(makes(again), ['associate-address'], 'and it only gets its address');
});

test('two windows make one machine: the same order has the same word, and the second one gives its address back', () => {
  const word = (r) => /--client-token (\S+)/.exec(r.calls.find((c) => c.includes('run-instances')))[1];
  const first = word(account().paste(line()));
  assert.equal(first, word(account().paste(line())));
  assert.ok(first.length <= 64);
  // the other window's order came first, and its machine is seen a moment later
  const a = account({ no: ['run-instances||always|IdempotentParameterMismatch|The parameters do not match'] });
  a.set('later', 'c7i-flex.large ap-south-1a running a1\n');
  const hidden = a.paste(line());
  assert.match(hidden.last, /IdempotentParameterMismatch: another window is making this machine just now/, hidden.said);
  assert.ok(!a.is().includes('eipalloc-1'));
  // an old order with this word, and nothing of it is there: once more without it
  const old = account({ no: ['run-instances|--client-token|always|IdempotentParameterMismatch|The parameters do not match'] }).paste(line());
  assert.equal(old.last, `HOUSE a1 ${HOST} c7i-flex.large ap-south-1a ready`, old.said);
});

test('a machine that ends at once, and an address that does not go on it', () => {
  const a = account();
  a.set('dies', '');
  const r = a.paste(line());
  assert.equal(r.code, 1);
  assert.match(r.last, /AWS made the machine, and it did not start: Client\.VolumeLimitExceeded: Volume limit exceeded$/);
  assert.deepEqual(a.is(), ['sg-1', 'vpc-1']);
  const b = account({ no: ['associate-address||once|InternalError|An internal error has occurred'] });
  const half = b.paste(line());
  assert.equal(half.code, 1);
  assert.match(half.said, /The machine and its address are there, and cost\. The same line again goes on/);
  assert.match(b.paste(line('look')).last, /running, but its address is not on it: up puts it there$/);
  b.set('is/i-1', 'c7i-flex.large ap-south-1a pending a1\n'); // (the first window was closed at once)
  const whole = b.paste(line());
  assert.equal(whole.last, `HOUSE a1 ${HOST} c7i-flex.large ap-south-1a ready`);
  assert.deepEqual(makes(whole), ['associate-address']);
});

test('look only looks: how it is, its address, the plan, what it costs; also in another language and time', () => {
  const a = account();
  const none = a.paste(line('look'));
  assert.equal(none.last, 'HOUSE a1 - - - STOPPED at: How the machine is: there is no machine');
  a.paste(line());
  const r = a.paste(line('look'), { LC_ALL: 'de_DE.UTF-8', LANG: 'hi_IN', TZ: 'Pacific/Kiritimati' });
  assert.equal(r.code, 0, r.said);
  assert.equal(r.last, `HOUSE a1 ${HOST} c7i-flex.large ap-south-1a ready`);
  assert.deepEqual(makes(r), []);
  for (const part of [/It is running, a c7i-flex\.large in ap-south-1a\. Its address: 203\.0\.113\.7/, /The Free plan: what is used comes out of the credit, and normally no bill comes\. \(AWS may charge all the same if /, /\nCredit left: enough for about Rs 10,974 of use, with GST \(100\.0 US dollars\)\. The plan ends on 2027-06-25/, /together about Rs 7,293 a month/, /AWS closes the account/]) assert.match(r.said, part);
  a.set('hangs', '');
  assert.equal(a.paste(line('look')).last, `HOUSE a1 ${HOST} c7i-flex.large ap-south-1a running, its box does not answer, it says: 4 Docker, its packages`);
  // an address that is left alone is told, for it costs
  const left = account();
  left.set('is/eipalloc-1', '203.0.113.7 None a1\n');
  assert.match(left.paste(line('look')).last, /there is no machine, but its address is left, and costs a little every hour$/);
});

test('again: a machine that hangs is started anew, one that is off is switched on, and it keeps its address', () => {
  const a = account();
  assert.match(a.paste(line('again')).last, /there is no machine$/);
  a.paste(line());
  a.set('hangs', '');
  const r = a.paste(line('again'));
  assert.equal(r.last, `HOUSE a1 ${HOST} c7i-flex.large ap-south-1a ready`, r.said);
  assert.deepEqual(makes(r), ['stop-instances', 'start-instances']);
  for (const [was, what] of [['stopped', 'again'], ['stopping', 'again'], ['stopped', `up --api ${API}`]]) {
    a.set('is/i-1', `c7i-flex.large ap-south-1a ${was} a1\n`);
    const on = a.paste(line(what));
    assert.deepEqual([on.last, makes(on)], [r.last, ['start-instances']], on.said);
  }
  a.set('is/i-1', 'c7i-flex.large ap-south-1a stopped a1\n');
  a.set('no', 'start-instances||always|InsufficientInstanceCapacity|no capacity\n');
  assert.match(a.paste(line('again')).last, /InsufficientInstanceCapacity: AWS has no free machine of this kind in Mumbai now/);
});

test('away takes only what carries our name, asks AWS whether it is gone, and never says so when it does not know', () => {
  const a = account();
  a.paste(line());
  a.set('is/i-7', 't3.micro ap-south-1a running b1\n');
  a.set('is/i-8', 't3.micro ap-south-1a running \n');
  a.set('is/eipalloc-7', '203.0.113.8 None \n');
  a.set('is/sg-7', 'default \n');
  // (the group is let go when no machine is there: only ours counts here)
  a.set('bin/aws', readFileSync(join(a.T, 'bin/aws'), 'utf8').replace('! each i | grep -vq terminated ||', '! each i | grep " a1$" | grep -vq terminated ||'));
  const r = a.paste(line('away'));
  assert.equal(r.code, 0, r.said);
  assert.equal(r.last, 'HOUSE a1 - - - AWAY, nothing of it is left. STILL THERE, and costs: b1', 'one with another name costs too');
  assert.doesNotMatch(r.said, /nothing (of ours )?costs/i);
  assert.deepEqual(makes(r), ['terminate-instances', 'release-address', 'delete-security-group']);
  assert.deepEqual(a.is(), ['eipalloc-7', 'i-7', 'i-8', 'sg-7', 'vpc-1']);
  assert.equal(a.paste(line('away')).last, r.last, 'and twice does no harm');
  const alone = account();
  alone.paste(line());
  assert.equal(alone.paste(line('away')).last, 'HOUSE a1 - - - AWAY, nothing of ours is left, nothing of ours costs');
  for (const [no, last, said] of [
    ['terminate-instances||always|OperationNotPermitted|protected', /OperationNotPermitted/, /The machine stays, and costs/],
    ['release-address||always|RequestLimitExceeded|slow', /RequestLimitExceeded/, /The address stays, and costs/],
    ['delete-security-group||always|DependencyViolation|in use', /DependencyViolation: something in the account still uses the group of rules/, /It costs nothing/],
    ['describe-instances||always|ExpiredToken|over', /ExpiredToken/, /log in/],
    ['describe-volumes||always|UnauthorizedOperation|no', /UnauthorizedOperation/, /this login/],
  ]) {
    const b = account();
    b.paste(line());
    b.set('no', `${no}\n`);
    const x = b.paste(line('away'));
    assert.equal(x.code, 1);
    assert.match(x.last, last);
    assert.match(x.said, said);
    assert.doesNotMatch(x.said, /nothing (of ours )?costs/i);
  }
  const disk = account();
  disk.set('is/volume', 'vol-1\n');
  assert.match(disk.paste(line('away')).last, /a disk is not gone yet, and may cost$/);
});

test('a machine that is not up yet is no fault: the line says so, how far it is, and what it says is for the chat', () => {
  const a = account();
  a.set('hangs', '');
  const r = a.paste(line());
  assert.equal(r.code, 0, r.said);
  assert.equal(r.last, `HOUSE a1 ${HOST} c7i-flex.large ap-south-1a NOT READY YET, it says: 4 Docker, its packages`);
});

test('a machine whose address is gone is not mended by a guess, and a name of our own is kept', () => {
  const a = account();
  assert.equal(a.paste(line(`up --api ${API} --host match.example.in --name b2`)).last, 'HOUSE b2 match.example.in c7i-flex.large ap-south-1a ready');
  assert.equal(a.paste(line(`up --api ${API} --name b2`)).last, 'HOUSE b2 match.example.in c7i-flex.large ap-south-1a ready');
  const b = account();
  b.set('is/i-1', 'c7i-flex.large ap-south-1a running a1\n');
  b.set('is/i-1.text', `HOST=${HOST}\n`);
  assert.match(b.paste(line()).last, /the machine is there, but its address is gone$/);
});

test('no machine without the line\'s parts, the operator\'s keys, and the shell of AWS', () => {
  for (const wrong of ['', 'up', `up --api ${API} --size huge`, `up --api ${API} --host x;id`.replace(';', '\\;'), `up --api ${API} --name A`, 'look --name', 'down', 'up --api http://api.example.in']) {
    const r = account().paste(line(wrong));
    assert.equal(r.code, 2, wrong);
    assert.deepEqual(r.calls, []);
    assert.match(r.said, /The line did not arrive whole\. Nothing was made\. Paste it once more, only once, and then press Enter\.\n/);
    assert.match(r.said, /aws\.sh up --api <https address>/);
    assert.match(r.last, /^HOUSE - - - - STOPPED at: the start: the line did not arrive whole: /);
  }
  const a = account();
  const r = a.paste(line(undefined, repository().first));
  assert.equal(r.code, 1);
  assert.match(r.last, /no keys of the operator/);
  assert.deepEqual(r.calls, []);
  rmSync(join(a.T, 'bin/aws'));
  assert.match(a.paste(line()).last, /this is not the shell of AWS$/);
});

test('a machine that was ended by hand: the same line makes a new one, whatever AWS still knows of the old order', () => {
  const ended = (more) => {
    const a = account();
    assert.equal(a.paste(line()).code, 0);
    a.set('is/i-1', 'c7i-flex.large ap-south-1a terminated a1\n');
    a.set('is/i-1.why', 'Client.UserInitiatedShutdown: User initiated shutdown\n');
    a.set('is/eipalloc-1', '203.0.113.7 None a1\n');
    a.set('no', more);
    return a.paste(line());
  };
  const orders = (r) => makes(r).filter((c) => c === 'run-instances').length;
  for (const [more, times] of [
    ['', 1], // the ended one is still shown: another word
    ['describe-instances|shutting-down,terminated|always|empty|\n', 2], // it is not: AWS answers with the old machine
    ['run-instances|--client-token|always|IdempotentInstanceTerminated|The request uses the same client token as a previous request for which the instance has been terminated\n', 2],
  ]) {
    const r = ended(more);
    assert.equal(r.last, `HOUSE a1 ${HOST} c7i-flex.large ap-south-1a ready`, r.said);
    assert.equal(orders(r), times);
  }
});

test('two windows, two zones: the later machine goes back, with its address; the older one stays', () => {
  const a = account();
  a.set('beside', 'c7i-flex.large ap-south-1b running a1\n');
  a.set('is/i-9.born', '2026-12-25T09:59:58+00:00\n');
  const later = a.paste(line());
  assert.equal(later.code, 1);
  assert.equal(later.last, 'HOUSE a1 - - - STOPPED at: 6 of 7: the machine: another window has made this machine just now', later.said);
  assert.deepEqual(makes(later).slice(-2), ['terminate-instances', 'release-address']);
  assert.deepEqual(a.is().filter((f) => /^(i|eip)/.test(f) && !a.read(f).includes('shutting-down')), ['i-9']);
  const b = account();
  b.set('beside', 'c7i-flex.large ap-south-1b running a1\n');
  b.set('is/i-9.born', '2026-12-25T10:00:03+00:00\n');
  const older = b.paste(line());
  assert.equal(older.last, `HOUSE a1 ${HOST} c7i-flex.large ap-south-1a ready (another window has made one too: look in 10 minutes)`, older.said);
  assert.ok(!makes(older).includes('terminate-instances'));
});

test('more than one machine or address is said, and counted in the money; the one with the address is the one', () => {
  const a = account();
  a.paste(line());
  a.set('is/i-0', 't3.small ap-south-1b running a1\n');
  a.set('is/eipalloc-0', '203.0.113.9 None a1\n');
  for (const what of ['look', 'again', undefined]) {
    const r = a.paste(line(what));
    assert.equal(r.last, `HOUSE a1 ${HOST} c7i-flex.large ap-south-1a ready (2 MACHINES, each costs: away takes all back) (2 ADDRESSES, each costs)`, r.said);
    assert.match(r.said, /2 machines are there, and not one: each of them costs/);
    assert.ok(!makes(r).includes('associate-address'), 'and the address stays where it is');
    if (what !== 'again') assert.match(r.said, /2 machines Rs 8,587, 2 addresses Rs 801, disk Rs 200, together about Rs 9,588 a month \(Rs 13\.1 an hour\)\. At AWS: 87 US dollars/);
  }
  assert.match(a.paste(line('away')).last, /AWAY, nothing of ours is left, nothing of ours costs$/);
});

test('it waits by the clock, and says its last line before the shell is closed', () => {
  const a = account();
  a.set('hangs', '');
  a.set('slow', '');
  const start = Date.now();
  const r = a.paste(line(), { TRIES: '1000', UNTIL_SECOND: '6' });
  assert.ok(Date.now() - start < 60000);
  assert.match(r.last, /ready|NOT READY YET, it says: 4 Docker/i);
  assert.match(r.last, /NOT READY YET/);
  assert.match(readFileSync(new URL('../aws.sh', import.meta.url), 'utf8'), /SECONDS < \$\{UNTIL_SECOND:-900\}/);
});

test('what was just made and is not seen everywhere yet is asked for again', () => {
  const a = account({ vpc: false, no: ['describe-subnets||once|empty|', 'authorize-security-group-ingress|--port 80|once|InvalidGroup.NotFound|The security group does not exist',
    'run-instances||once|InvalidGroup.NotFound|The security group does not exist', 'associate-address||once|InvalidAllocationID.NotFound|The allocation ID does not exist'] });
  const r = a.paste(line());
  assert.equal(r.last, `HOUSE a1 ${HOST} c7i-flex.large ap-south-1a ready`, r.said);
  const never = account({ no: ['run-instances||always|InvalidGroup.NotFound|The security group does not exist'] });
  const n = never.paste(line());
  assert.match(n.last, /InvalidGroup\.NotFound: AWS does not see yet what it has just made/);
  assert.match(n.said, /Wait 5 minutes\. Then paste the same line again\./);
  assert.deepEqual(never.is(), ['sg-1', 'vpc-1']);
  const blind = account({ vpc: false, nets: '' }).paste(line());
  assert.match(blind.last, /the new network is not to be seen yet$/);
  assert.match(blind.said, /Only the network was made: it costs nothing\. Wait 5 minutes/);
  assert.doesNotMatch(blind.said, /Nothing was made/);
});

test('away: a machine that somebody else has put in our group is told, and what may be left is told when AWS stops answering', () => {
  const a = account();
  a.paste(line());
  a.set('is/i-7', 'c7i-flex.large ap-south-1a running \n');
  a.set('is/i-7.in-sg-1', '');
  const r = a.paste(line('away'));
  assert.equal(r.code, 1);
  assert.match(r.last, /a machine still uses our group, and costs: i-7$/, r.said);
  assert.doesNotMatch(r.said, /costs nothing|nothing (of ours )?costs/i);
  assert.ok(a.is().includes('i-7'), 'and it is not taken away');
  const b = account();
  b.paste(line());
  b.set('no', 'describe-addresses||always|RequestLimitExceeded|slow\n');
  assert.match(b.paste(line('away')).said, /\nThe machine is gone\. Its address may still be there, and costs a little\. Paste the same line again\.\n/);
});

test('an address whose answer is lost is found, and else it is said that it may be there', () => {
  const a = account({ no: ['allocate-address||once|lost|'] });
  const r = a.paste(line());
  assert.equal(r.last, `HOUSE a1 ${HOST} c7i-flex.large ap-south-1a ready`, r.said);
  assert.equal(makes(r).filter((c) => c === 'allocate-address').length, 1);
  const b = account({ no: ['allocate-address||always|raw|Read timeout on endpoint URL: "https://ec2.ap-south-1.amazonaws.com/"'] }).paste(line());
  assert.match(b.last, /NoAnswer: AWS does not answer now/);
  assert.match(b.said, /\nAn address may have been made, and then it costs a little\. The same line again finds it; the line with away takes it back\.\n/);
  const busy = account({ no: ['allocate-address||once|RequestLimitExceeded|slow'] }).paste(line());
  assert.equal(busy.last, r.last);
});

test('a PAID plan: a machine that is off is not switched on without --paid, and again says the plan too', () => {
  const a = account();
  a.paste(line());
  a.set('plan', 'PAID\tACTIVE\t80.5\tNone\n');
  for (const what of [`up --api ${API}`, 'again']) {
    a.set('is/i-1', 'c7i-flex.large ap-south-1a stopped a1\n');
    const no = a.paste(line(what));
    assert.equal(no.code, 1);
    assert.match(no.last, /this account is on the PAID plan: AWS can charge money for a machine$/);
    assert.deepEqual(makes(no), []);
    const yes = a.paste(line(`${what} --paid`));
    assert.equal(yes.last, `HOUSE a1 ${HOST} c7i-flex.large ap-south-1a ready (PAID plan)`, yes.said);
    assert.deepEqual(makes(yes), ['start-instances']);
  }
  // (nor one that is off, on a Free plan whose credit is gone)
  a.set('plan', 'FREE\tACTIVE\t0.0\t2027-06-25T06:25:00+00:00\n');
  a.set('is/i-1', 'c7i-flex.large ap-south-1a stopped a1\n');
  const gone = a.paste(line());
  assert.match(gone.last, /has no credit left: with a machine AWS would close the account$/);
  assert.match(gone.said, /It is off, and stays off\. Its address and its disk cost a little\. Send the line\./);
  assert.deepEqual(makes(gone), []);
  a.set('plan', 'PAID\tACTIVE\t80.5\tNone\n');
  a.set('is/i-1', 'c7i-flex.large ap-south-1a running a1\n');
  assert.match(a.paste(line('again --paid')).last, /ready \(PAID plan\)$/);
  // (a service that is only busy is asked again, for PAID must not slip through)
  const busy = account({ plan: 'PAID\tACTIVE\t80.5\tNone\n', no: ['get-account-plan-state||once|ThrottlingException|slow'] }).paste(line());
  assert.match(busy.last, /PAID plan/);
  assert.deepEqual(makes(busy), []);
  assert.match(account({ plan: 'None\tNone\tNone\tNone\n' }).paste(line()).said, /On a PAID plan a machine costs money\. This page says which one it is: https:\/\/console\.aws\.amazon\.com\/billing\/home\n/);
});

test('a t3 kind never costs more than its price: it is told so to AWS, and slower work is said', () => {
  const r = account().paste(line(`up --api ${API} --size small`));
  assert.match(r.calls.find((c) => c.includes('run-instances')), / --credit-specification CpuCredits=standard /);
  assert.match(r.said, /together about Rs 2,295 a month/);
  assert.match(r.said, /after hard work it goes on slowly, and it never costs more for it\./);
  assert.match(r.said, /The credit is enough for about 145 days day and night\./);
  const best = account().paste(line());
  assert.match(best.said, /From a start until its clock switches it off: about Rs 60 \(0\.55 US dollars\)\./);
  assert.doesNotMatch(best.said, /hard work/);
  assert.ok(!best.calls.some((c) => c.includes('credit-specification')), 'AWS takes the word for this kind alone');
});

test('a group that was there before: a port that somebody opened is said', () => {
  const a = account();
  a.set('is/sg-1', 'house-a1 a1\n');
  a.set('is/sg-1.in', '22\n');
  const r = a.paste(line());
  assert.equal(r.last, `HOUSE a1 ${HOST} c7i-flex.large ap-south-1a ready (the group has more open: tcp 22-22)`, r.said);
  assert.doesNotMatch(r.said, /No other one/);
  assert.doesNotMatch(account({ no: ['describe-security-group-rules||always|UnauthorizedOperation|no'] }).paste(line()).said, /No other one/);
});

test('the login that ends in the middle, the words after many tries, and Ctrl+C: always a line that says it', () => {
  const a = account({ no: ['describe-instances|--instance-ids|always|ExpiredToken|The security token included in the request is expired'] });
  const r = a.paste(line());
  assert.match(r.last, /ExpiredToken: the login of this shell is over/);
  assert.match(r.said, /A machine may be there too\. The same line again goes on/);
  const many = account({ no: ['run-instances||always|raw|aws: [ERROR]: An error occurred (InsufficientInstanceCapacity) when calling the RunInstances operation (reached max retries: 4): We currently do not have sufficient capacity'] }).paste(line());
  assert.match(many.last, /AWS says: We currently do not have sufficient capacity/);
  const c = account({ no: ['get-console-output||always|slow|5'] });
  c.set('hangs', '');
  const key = c.paste(`(${line().trim().replace('; bash ', '; exec bash ')}) & p=$!; for i in $(seq 300); do grep -q get-console "$CLOUD/calls" && break; sleep 0.1; done; kill -TERM $p; wait $p\n`);
  assert.equal(key.code, 130, key.said);
  assert.equal(key.last, `HOUSE a1 ${HOST} c7i-flex.large ap-south-1a STOPPED by a key at: 7 of 7: the machine sets itself up (5 to 15 minutes)`);
  assert.match(key.said, /What is there by now stays, and may cost\./);
  // (while a call runs whose own words go nowhere, and at once, not only at the next step)
  for (const signal of ['INT', 'HUP']) {
    const b = account();
    b.paste(line());
    b.set('is/i-1', `${C7} stopped a1\n`);
    b.set('no', `start-instances||always|key|${signal}\n`);
    const cut = b.paste(`setsid -w bash -c '${line('again').trim()}'\n`);
    assert.equal(cut.last, `HOUSE a1 ${HOST} ${C7} STOPPED by a key at: The machine is started anew`, cut.said);
    assert.match(cut.said, /What is there by now stays, and may cost\./);
  }
  // (and while the machine itself is ordered: a loop reads the list of the zones there, and the last words are not for that list)
  for (const signal of ['INT', 'HUP']) {
    const cut = account({ no: [`run-instances||always|key|${signal}`] }).paste(`setsid -w bash -c '${line().trim()}'\n`);
    assert.equal(cut.last, `HOUSE a1 ${HOST} - - STOPPED by a key at: 6 of 7: the machine`, `${signal}: ${cut.said}`);
    assert.match(cut.said, /What is there by now stays, and may cost\./);
  }
});

const C7 = 'c7i-flex.large ap-south-1a';
const PLAYED = /somebody plays on it now, or a result still waits there/;

test('its own clock: six hours without a word, as many as are said, and none only for the one that players use', () => {
  for (const [what, hours, tag, said] of [['', '6', '6', /It switches itself off at \d\d \w{3} \d\d:\d\d Indian time \(\d\d:\d\d UTC\), 6 hours after its start\./], [' --hours 3', '3', '3', /3 hours after its start\./], [' --no-clock', '', 'none', /IT HAS NO CLOCK: it runs, and costs, until somebody switches it off\./]]) {
    const a = account();
    const r = a.paste(line(`up --api ${API}${what}`));
    assert.equal(r.code, 0, r.said);
    assert.match(r.said, said);
    assert.ok(a.read('i-1.text').includes(`\nHOURS=${hours}\n`));
    assert.equal(a.read('i-1.hours'), `${tag}\n`);
    const run = r.calls.find((c) => c.includes('run-instances')).replaceAll('\\', '');
    assert.ok(run.includes('--instance-initiated-shutdown-behavior stop'), 'off, and not away');
    assert.match(a.paste(line('look')).said, tag === 'none' ? said : /The word again gives it \d hours more/);
  }
  for (const wrong of [' --hours 0', ' --hours 73', ' --hours', ' --hours 3 --no-clock']) assert.equal(account().paste(line(`up --api ${API}${wrong}`)).code, 2, wrong);
});

test('the match server is that of the commit in app.txt, and of no other place; one that is not there costs nothing', () => {
  const { again, first } = repository();
  const told = (text) => again((dir) => writeFileSync(join(dir, 'house/app.txt'), text));
  try {
    const at = told(`# which\ncommit ${first}\n`);
    const a = account();
    const r = a.paste(line(undefined, at));
    assert.equal(r.code, 0, r.said);
    assert.ok(a.read('i-1.text').includes(`\nCOMMIT=${first}\n`), 'the app\'s, and not the one of the line');
    assert.match(r.said, new RegExp(`The match server is that of commit ${first.slice(0, 12)}\\. Its box opens with the operator's key `));
    const b = account();
    assert.equal(b.paste(line(`up --api ${API} --commit ${COMMIT}`, at)).code, 0);
    assert.ok(b.read('i-1.text').includes(`\nCOMMIT=${COMMIT}\n`));
    for (const [text, says] of [[`commit ${'f'.repeat(40)}\n`, /has no match server for a machine at commit ffffffffffff$/], ['commit main\n', /app\.txt does not say which commit/]]) {
      const no = account().paste(line(undefined, told(text)));
      assert.equal(no.code, 1);
      assert.match(no.last, says);
      assert.deepEqual(no.calls, []);
    }
    const own = told('commit this\n'), c = account();
    assert.equal(c.paste(line(undefined, own)).code, 0);
    assert.ok(c.read('i-1.text').includes(`\nCOMMIT=${own}\n`));
  } finally {
    again((dir) => rmSync(join(dir, 'house/app.txt'), { force: true }));
  }
});

test('off: only when nobody plays, or with --now; twice is no harm, and again switches it on with its address', () => {
  const a = account();
  assert.match(a.paste(line('off')).last, /there is no machine$/);
  a.paste(line());
  a.set('plays', '');
  const no = a.paste(line('off'));
  assert.equal(no.code, 1);
  assert.match(no.last, PLAYED);
  assert.match(no.said, /It runs on, and costs\. Wait until the match is over\. With --now /);
  assert.deepEqual(makes(no), []);
  assert.deepEqual(makes(a.paste(line('off --now'))), ['stop-instances']);
  a.set('is/i-1', `${C7} running a1\n`);
  rmSync(join(a.T, 'plays'));
  const r = a.paste(line('off'));
  assert.equal(r.code, 0, r.said);
  assert.equal(r.last, `HOUSE a1 ${HOST} ${C7} OFF. Its address, its keys and its disk stay, and cost a little: the word again switches it on, away ends the cost`);
  assert.deepEqual(makes(r), ['stop-instances']);
  assert.match(r.said, /Switched off, address and disk still cost: about Rs 16\.5 a day, Rs 501 a month \(4\.6 US dollars\)\. Only away ends that\./);
  assert.match(r.said, /The credit would last longer than the plan: AWS closes the account on 2027-06-25\./, 'and not 666 days');
  assert.match(a.read('i-1'), / stopped /);
  const twice = a.paste(line('off'));
  assert.deepEqual([twice.last, makes(twice)], [r.last, []]);
  assert.match(a.paste(line('look')).last, /stopped: the word again switches it on$/);
  const on = a.paste(line('again'));
  assert.equal(on.last, `HOUSE a1 ${HOST} ${C7} ready`);
  assert.deepEqual(makes(on), ['start-instances']);
  // (a machine where nothing answers holds no match; one that answers under another name is not known)
  a.set('hangs', '');
  assert.deepEqual(makes(a.paste(line('off'))), ['stop-instances']);
  a.paste(line('again'));
  a.set('renamed', '');
  assert.match(a.paste(line('off')).last, /something answers there, and does not say whether anybody plays/);
  // two of them, and one that does not go off
  const b = account();
  b.paste(line());
  b.set('is/i-0', 't3.small ap-south-1b running a1\n');
  assert.equal(b.paste(line('off')).code, 0);
  assert.match(b.read('i-0') + b.read('i-1'), /stopped a1\n.* stopped a1\n/);
  b.set('is/i-1', `${C7} running a1\n`);
  b.set('no', 'stop-instances||always|OperationNotPermitted|no\n');
  assert.match(b.paste(line('off')).said, /\nThe machine runs on, and costs\.\n/);
});

test('again on a machine that runs: off and on, so that its clock begins anew; not while somebody plays', () => {
  const a = account();
  a.paste(line());
  const r = a.paste(line('again'));
  assert.equal(r.last, `HOUSE a1 ${HOST} ${C7} ready`, r.said);
  assert.deepEqual(makes(r), ['stop-instances', 'start-instances']);
  a.set('plays', '');
  const no = a.paste(line('again'));
  assert.match(no.last, PLAYED);
  assert.deepEqual(makes(no), []);
  assert.deepEqual(makes(a.paste(line('again --now'))), ['stop-instances', 'start-instances']);
  rmSync(join(a.T, 'plays'));
  // more hours cost more: asked like a new machine
  a.set('plan', 'PAID\tACTIVE\t80.5\tNone\n');
  const paid = a.paste(line('again'));
  assert.match(paid.said, /It runs on until its clock switches it off\./);
  assert.deepEqual(makes(paid), []);
  // the one without a clock is only restarted
  const b = account();
  b.paste(line(`up --api ${API} --no-clock`));
  assert.deepEqual(makes(b.paste(line('again'))), ['reboot-instances']);
});

test('away: not while somebody plays, unless --now', () => {
  const a = account();
  a.paste(line());
  a.set('plays', '');
  const no = a.paste(line('away'));
  assert.equal(no.code, 1);
  assert.match(no.last, PLAYED);
  assert.match(no.said, /Nothing was taken back, and it goes on costing\./);
  assert.deepEqual(makes(no), []);
  assert.equal(a.paste(line('away --now')).last, 'HOUSE a1 - - - AWAY, nothing of ours is left, nothing of ours costs');
  const b = account();
  b.paste(line());
  b.set('plays', '');
  b.set('is/i-1', `${C7} stopped a1\n`);
  assert.match(b.paste(line('away')).last, /AWAY, nothing of ours is left/, 'nobody plays on one that is off');
});

test('the guard: a machine that is on an hour after its clock is switched off, whoever plays; every other one stays', () => {
  const a = account();
  const at = (iso) => Math.floor(Date.parse(iso) / 1000);
  assert.equal(a.paste(line('guard')).last, 'HOUSE all - - - GUARD: on: nothing');
  a.paste(line());
  a.set('plays', '');
  a.set('is/i-2', `${C7} running b1\n`);
  a.set('is/i-2.hours', 'none\n');
  a.set('is/i-3', `${C7} running c1\n`);
  a.set('is/i-4', `${C7} running d1\n`);
  a.set('is/i-4.hours', '9\n');
  a.set('is/i-5', `${C7} running \n`);
  a.set('is/i-6', `${C7} stopped e1\n`);
  a.set('now', `${at('2026-12-25T16:59:00Z')}\n`); // (all were started at 10:00, and six hours are over)
  const wait = a.paste(line('guard'));
  assert.equal(wait.last, 'HOUSE all - - - GUARD: on: a1 (until 25 Dec 21:30 Indian time (16:00 UTC)) b1 (no clock) c1 (until 25 Dec 21:30 Indian time (16:00 UTC)) d1 (until 26 Dec 00:30 Indian time (19:00 UTC))', wait.said);
  assert.deepEqual(makes(wait), []);
  a.set('now', `${at('2026-12-25T17:00:01Z')}\n`);
  const r = a.paste(line('guard'));
  assert.equal(r.code, 0);
  assert.equal(r.last, 'HOUSE all - - - GUARD: switched off, for it was past its clock: a1 c1. on: b1 (no clock) d1 (until 26 Dec 00:30 Indian time (19:00 UTC))', r.said);
  assert.match(r.calls.find((c) => c.includes('stop-instances')), /--instance-ids i-1 i-3 /);
  a.set('is/i-1', `${C7} running a1\n`);
  a.set('no', 'stop-instances||always|RequestLimitExceeded|slow\n');
  const no = a.paste(line('guard'));
  assert.equal(no.code, 1);
  assert.match(no.said, /It runs on, and costs\./);
});

test('too few processors: known before anything is made, and said; not known is no reason to stop', () => {
  const few = account({ quota: '1.0\n' });
  const r = few.paste(line());
  assert.equal(r.code, 1);
  assert.match(r.last, /AWS lets this account use 1 processor thread\(s\), and a machine of ours needs 2$/);
  assert.match(r.said, /Nothing was made\./);
  assert.deepEqual(makes(r), []);
  assert.match(account().paste(line()).said, /Processor threads that this account may use: 5\. /);
  const silent = account({ no: ['get-service-quota||always|AccessDeniedException|no'] }).paste(line());
  assert.equal(silent.code, 0, silent.said);
  assert.match(silent.said, /AWS does not say how many processors this account may use/);
});
