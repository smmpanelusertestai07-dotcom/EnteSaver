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
// is/vpc-1. no: "<operation>|<a part of the call>|once or always|<word>|<message>", the refusals it is told to give.
const AWS = `#!/bin/bash
printf '%q ' "$@" >>"$CLOUD/calls"; echo >>"$CLOUD/calls"
service=$1 op=$2 all="$*" is=$CLOUD/is
no() { printf '\\naws: [ERROR]: An error occurred (%s) when calling the %s operation: %s\\n' "$1" "$op" "$2" >&2; exit 254; }
while IFS='|' read -r o part often word message; do
  [ "$o" = "$op" ] && [[ "$all" == *"$part"* ]] || continue
  [ "$often" != once ] || { grep -vxF -- "$o|$part|$often|$word|$message" "$CLOUD/no" >"$CLOUD/no.n"; mv "$CLOUD/no.n" "$CLOUD/no"; }
  case $word in
    lost) lost=1 ;;
    raw) echo "$message" >&2; exit 255 ;;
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
  'ec2 delete-security-group')
    ! each i | grep -vq terminated || no DependencyViolation 'resource sg-1 has a dependent object'
    rm -f "$is/$(of --group-id)" "$is/$(of --group-id).in" ;;
  'ec2 describe-addresses')
    each eipalloc | awk -v t="$mine" -v q="$query" '$4 == t {if (q ~ /PublicIp/) print $1 "\\t" $2 "\\t" $3; else print $1}' ;;
  'ec2 allocate-address') put eipalloc-1 "203.0.113.7 None $(tagged "$all")"; printf 'eipalloc-1\\t203.0.113.7\\n' ;;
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
    f=$(of --user-data); n=$(($(each i | wc -l) + 1))
    z=$(awk -v s="$(of --subnet-id)" '$2 == s {print $1}' "$CLOUD/nets")
    put i-$n "$(of --instance-type) $z pending $(tagged "$all")"
    cp "\${f#file://}" "$is/i-$n.text"
    [ -z "$lost" ] || { echo 'Read timeout on endpoint URL: "https://ec2.ap-south-1.amazonaws.com/"' >&2; exit 255; }
    echo i-$n ;;
  'ec2 describe-instances')
    states=$(sed -nE 's/.*Name=instance-state-name,Values=([a-z,-]+).*/\\1/p' <<<"$all") id=$(of --instance-ids)
    each i | while read -r i k z s t; do
      [ -z "$id" ] || [ "$i" = "$id" ] || continue
      [ -z "$mine" ] || [ "$t" = "$mine" ] || continue
      # (what it was is told once, and by the next question it has gone on)
      case $s in pending) n=running; [ ! -e "$CLOUD/dies" ] || n=terminated ;; stopping) n=stopped ;; shutting-down) n=terminated ;; *) n=$s ;; esac
      [ "$n" = "$s" ] || put "$i" "$k $z $n $t"
      [ -n "$id" ] || [[ ",$states," == *",$s,"* ]] || continue
      case $query in
        *InstanceType*) printf '%s\\t%s\\t%s\\t%s\\n' "$i" "$k" "$z" "$s" ;;
        *StateReason*) if [ "$s" = terminated ]; then printf '%s\\tClient.VolumeLimitExceeded: Volume limit exceeded\\n' "$s"; else printf '%s\\tNone\\n' "$s"; fi ;;
        *) echo "$i" ;;
      esac
    done ;;
  'ec2 describe-instance-attribute') want UserData.Value; base64 -w 0 "$is/$(of --instance-id).text" ;;
  'ec2 get-console-output') printf '[   12.3] systemd[1]: \\342\\227\\217 Started.\\r\\nhouse: 4 Docker, its packages\\r\\n' ;;
  'ec2 describe-volumes') cat "$is/volume" 2>/dev/null ;;
  'ec2 terminate-instances') for i in "\${args[@]}"; do case $i in i-*) read -r k z s t <"$is/$i"; put "$i" "$k $z shutting-down $t" ;; esac; done ;;
  'ec2 reboot-instances') rm -f "$CLOUD/hangs" ;;
  'ec2 start-instances') m=$(of --instance-ids); read -r k z s t <"$is/$m"; [ "$s" = stopped ] || no IncorrectInstanceState 'not stopped'; put "$m" "$k $z pending $t" ;;
  *) echo "what is $service $op?" >&2; exit 252 ;;
esac
exit 0
`;
const CURL = `#!/bin/bash
while [ $# -gt 1 ]; do [ "$1" != -o ] || o=$2; shift; done
[ ! -e "$CLOUD/hangs" ] && grep -q ' i-' "$CLOUD"/is/eipalloc-1 2>/dev/null && grep -q ' running ' "$CLOUD"/is/i-* && echo '{"state":"x"}' >"$o"
`;
const NETS = 'ap-south-1c\tsubnet-c\nap-south-1a\tsubnet-a\nap-south-1b\tsubnet-b\n';
const FREE = 'FREE\tACTIVE\t100.0\t2027-06-25T06:25:00+00:00\n';
const every = (...kinds) => kinds.flatMap((k) => ['a', 'b', 'c'].map((z) => `${k} subnet-${z}\n`)).join('');

/** An account: its plan, its network, what is full, what it refuses. */
function account({ plan = FREE, vpc = true, nets = NETS, zones = 'ap-south-1a\nap-south-1b\nap-south-1c\n', full = '', notfree = '', no = [] } = {}) {
  const T = folder();
  for (const d of ['is', 'bin']) mkdirSync(join(T, d));
  for (const [k, v] of Object.entries({ plan, nets, zones, full, notfree, no: no.map((l) => `${l}\n`).join(''), calls: '' })) writeFileSync(join(T, k), v);
  if (vpc) writeFileSync(join(T, 'is/vpc-1'), 'x\n');
  for (const [k, v] of Object.entries({ aws: AWS, curl: CURL })) {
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
const line = (what = `up --api ${API}`, commit = COMMIT) => `cd "$(mktemp -d)" && git init -q && git remote add origin ${REPO} && git fetch -q --depth 1 --filter=blob:none origin ${commit} && git checkout -q ${commit} -- LoneWolfArena/server/house && bash LoneWolfArena/server/house/aws.sh ${what}\n`;
const makes = (r) => r.calls.map((c) => c.split(' ')[1]).filter((c) => !/^(get|describe)-/.test(c));

test('one paste makes all of it, in the order in which each part has what it needs; the same line again makes nothing', () => {
  const a = account();
  const r = a.paste(line());
  assert.equal(r.code, 0, r.said);
  assert.equal(r.last, `HOUSE a1 ${HOST} c7i-flex.large ap-south-1a ready`);
  assert.deepEqual(makes(r), ['create-security-group', 'authorize-security-group-ingress', 'authorize-security-group-ingress', 'allocate-address', 'run-instances', 'associate-address']);
  const run = r.calls.find((c) => c.includes('run-instances')).replaceAll('\\', '');
  for (const flag of ['--image-id ami-0123456789abcdef0', '--instance-type c7i-flex.large', '--count 1', '--subnet-id subnet-a', '--security-group-ids sg-1', '--no-associate-public-ip-address',
    'DeviceName=/dev/sda1,Ebs={VolumeSize=10,VolumeType=gp3,Encrypted=true,DeleteOnTermination=true}', '--metadata-options HttpTokens=required,HttpPutResponseHopLimit=1,HttpEndpoint=enabled',
    'ResourceType=instance,Tags=[{Key=wolf-house,Value=a1}', 'ResourceType=volume,Tags=[{Key=wolf-house,Value=a1}', 'ResourceType=network-interface,Tags=[{Key=wolf-house,Value=a1}']) assert.ok(run.includes(flag), `${flag}\n${run}`);
  assert.ok(!/profile|key-name|spot/i.test(run), 'no right in the account, and no key');
  assert.equal(a.read('sg-1.in'), '80\n443\n', 'nothing else comes in');
  // the machine's text is the one that house.mjs text writes for the same machine, and short enough
  const text = textOf({ name: 'a1', host: HOST, api: API, repo: REPO, commit: COMMIT, free: 100, operator: OPERATOR });
  assert.equal(a.read('i-1.text'), text);
  assert.ok(Buffer.byteLength(text) <= 16384);
  assert.match(r.said, /machine 61\.90, address 3\.65, disk 0\.91, together about 66 US dollars a month/);
  assert.match(r.said, /The credit is enough for about 45 days/);

  const again = a.paste(line());
  assert.equal(again.code, 0, again.said);
  assert.equal(again.last, r.last);
  assert.deepEqual(makes(again), []);
});

test('it calls nothing but its own list, always in Mumbai, and never what ends the Free plan', () => {
  const a = account({ vpc: false });
  const seen = [line(), line(), ...['look', 'again', 'away'].map((w) => line(w))].flatMap((l) => {
    const r = a.paste(l);
    assert.equal(r.code, 0, r.said);
    return r.calls;
  });
  const list = /^(sts get-caller-identity|ssm get-parameter|ec2 (describe-(instances|vpcs|subnets|security-groups|instance-type-offerings|addresses|volumes|instance-attribute|images)|get-console-output|(create|delete)-security-group|create-default-vpc|authorize-security-group-ingress|(allocate|associate|release)-address|(run|start|reboot|terminate)-instances)) .*--region ap-south-1 --output text ?$/;
  for (const c of seen) if (!c.startsWith('freetier get-account-plan-state --region us-east-1 --output text ')) assert.match(c, list);
  assert.deepEqual(a.is(), ['vpc-1'], 'away leaves nothing that costs money');
  // and in all of the script no other service is named: no organization, no support plan, no bill, no user, no key
  const text = readFileSync(new URL('../aws.sh', import.meta.url), 'utf8').replace(/^ *#.*$/gm, '');
  assert.deepEqual([...new Set([...text.matchAll(/(?:^|[ (])(?:A|aws) ([a-z][a-z0-9-]+) (?:"\$@|[a-z]+-[a-z])/gm)].map((m) => m[1]))].sort(), ['ec2', 'freetier', 'ssm', 'sts']);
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
  ['OptInRequired', 'You are not subscribed to this service.', 'AWS has not switched the machines on for this account yet', /Wait 4 hours/],
  ['Blocked', 'This account is currently blocked.', 'AWS has blocked the account', /Paste nothing more/],
  ['VcpuLimitExceeded', 'You have requested more vCPU capacity than your current vCPU limit of 1 allows.', 'AWS lets this account use too few processors', /Send the line/],
  ['InvalidParameterCombination', 'The parameter x cannot be used with y.', 'AWS does not take our order as it is', /Send the line/],
  ['UnauthorizedOperation', 'You are not authorized to perform this operation. User: arn:aws:sts::123456789012:assumed-role/Owner/first.last@example.com is not authorized to perform: ec2:RunInstances. Encoded authorization failure message: AbC-dEf_123', 'this login may not do this', /mail address that opened the account/],
  ['AuthFailure', 'AWS was not able to validate the provided access credentials', 'AWS does not accept this login, or the account is not ready for machines yet', /log in/],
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

test('the plan: free goes on, paid stops before anything is made, unknown is said and not guessed', () => {
  const paid = account({ plan: 'PAID\tACTIVE\t80.5\tNone\n' });
  const r = paid.paste(line());
  assert.equal(r.code, 1);
  assert.equal(r.last, 'HOUSE a1 - - - STOPPED at: 1 of 7: your account: this account is on the PAID plan: AWS can charge money for a machine');
  assert.deepEqual(makes(r), []);
  const yes = paid.paste(line(`up --api ${API} --paid`));
  assert.equal(yes.last, `HOUSE a1 ${HOST} c7i-flex.large ap-south-1a ready (PAID plan)`);
  assert.doesNotMatch(yes.said, /nothing can be charged/);
  for (const more of [{ no: ['get-account-plan-state||always|AccessDeniedException|no'] }, { plan: 'None\tNone\tNone\tNone\n' }]) {
    const u = account(more).paste(line());
    assert.equal(u.last, `HOUSE a1 ${HOST} c7i-flex.large ap-south-1a ready (the plan is not known)`);
    assert.match(u.said, /AWS does not say which plan the account has\./);
    assert.doesNotMatch(u.said, /nothing can be charged/);
  }
  const over = account({ plan: 'FREE\tEXPIRED\t0.0\t2027-06-25T06:25:00+00:00\n' }).paste(line());
  assert.match(over.last, /the Free plan of this account is over$/);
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
  for (const part of [/It is running, a c7i-flex\.large in ap-south-1a\. Its address: 203\.0\.113\.7/, /The Free plan: nothing can be charged\. Credit left: 100\.0 US dollars\. It ends on 2027-06-25/, /together about 66 US dollars a month/, /AWS closes the account/]) assert.match(r.said, part);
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
  assert.deepEqual(makes(r), ['reboot-instances']);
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
  assert.equal(r.last, 'HOUSE a1 - - - AWAY, nothing is left, nothing costs');
  assert.deepEqual(makes(r), ['terminate-instances', 'release-address', 'delete-security-group']);
  assert.deepEqual(a.is(), ['eipalloc-7', 'i-7', 'i-8', 'sg-7', 'vpc-1']);
  assert.equal(a.paste(line('away')).last, r.last, 'and twice does no harm');
  for (const [no, last, said] of [
    ['terminate-instances||always|OperationNotPermitted|protected', /OperationNotPermitted/, /The machine stays, and costs/],
    ['release-address||always|RequestLimitExceeded|slow', /RequestLimitExceeded/, /The address stays, and costs/],
    ['delete-security-group||always|DependencyViolation|in use', /DependencyViolation/, /It costs nothing/],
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
    assert.doesNotMatch(x.said, /nothing costs/i);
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
    assert.match(r.said, /aws\.sh up --api <https address>/);
  }
  const a = account();
  const r = a.paste(line(undefined, repository().first));
  assert.equal(r.code, 1);
  assert.match(r.last, /no keys of the operator/);
  assert.deepEqual(r.calls, []);
  rmSync(join(a.T, 'bin/aws'));
  assert.match(a.paste(line()).last, /this is not the shell of AWS$/);
});
