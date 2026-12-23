// The machine in Mumbai in one paste (../google.sh, ../house.mjs paste): the line itself runs here, git really fetches the
// kit from a repository beside it, and the provider's program is a stand-in that keeps what exists in a folder, refuses
// what the real one refuses (a network that is in use, a machine that is protected) and writes every call down.
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { chmodSync, existsSync, mkdirSync, readFileSync, readdirSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { test } from 'node:test';
import { run } from '../house.mjs';
import { newPair } from '../seal.mjs';
import { textOf } from '../start.mjs';
import { API, REPO, folder, repository } from './machine.mjs';

const OPERATOR = `seal ${newPair('seal').pub}\nsign ${newPair('sign').pub}\n`;
const COMMIT = repository().again((dir) => writeFileSync(join(dir, 'house/operator.txt'), OPERATOR));

const GCLOUD = `#!/bin/bash
echo "$*" >>"$CLOUD/calls"
no() { echo "ERROR: (gcloud.$1) $2" >&2; exit 1; }
has() { [ -e "$CLOUD/is/$1" ] || no "$1" "The resource was not found"; }
name= net= sub= addr= tier=PREMIUM nic= z= m= text= proj=
for a in "$@"; do case $a in
  --network=*) net=\${a#*=} ;; --subnet=*) sub=\${a#*=} ;; --address=*) addr=\${a#*=} ;; --network-tier=*) tier=\${a#*=} ;; --zone=*) z=\${a#*=} ;; --machine-type=*) m=\${a#*=} ;; --metadata-from-file=user-data=*) text=\${a#*=user-data=} ;; --project=*) proj=\${a#*=} ;;
  --network-interface=*) for x in $(tr , ' ' <<<"\${a#*=}"); do case $x in subnet=*) sub=\${x#*=} ;; address=*) addr=\${x#*=} ;; network-tier=*) tier=\${x#*=} ;; nic-type=*) nic=\${x#*=} ;; *) no instances "what is $x?" ;; esac; done ;;
esac; done
case "$*" in
  'config get-value project'*) cat "$CLOUD/current" 2>/dev/null; exit ;;
  'projects list '*) cat "$CLOUD/projects"; exit ;;
  'billing projects describe '*) [ ! -e "$CLOUD/mute" ] || no billing.projects.describe 'API [cloudbilling.googleapis.com] not enabled on project [1]' ;;&
  'billing projects describe '*billingEnabled*) grep -qx -- "$4" "$CLOUD/paid" && echo True || echo False; exit ;;
  'billing projects describe '*) echo billingAccounts/000000-000000-000000; exit ;;
  'billing accounts describe '*) echo INR; exit ;;
  'billing budgets list '*) cat "$CLOUD/is/budget" 2>/dev/null; exit 0 ;;
  'billing budgets create '*) [ ! -e "$CLOUD/trial" ] || no billing.budgets.create 'FAILED_PRECONDITION: Precondition check failed.'; echo billingAccounts/000000-000000-000000/budgets/1 >"$CLOUD/is/budget"; exit ;;
esac
grep -qx -- "$proj" "$CLOUD/paid" || no services 'Billing must be enabled for activation of service'
[ "$1" != services ] || { : >"$CLOUD/is/on"; exit; }
[ -e "$CLOUD/is/on" ] || no compute 'Compute Engine API has not been used in this project before or it is disabled'
shift
[ "$1" != networks ] || [ "$2" != subnets ] || shift
kind=$1 verb=$2 name=$3
f=$kind-$name
case $verb in
  describe)
    case $kind in regions) cat "$CLOUD/region"; exit ;; project-info) cat "$CLOUD/project"; exit ;; esac
    has "$f"
    case "$*" in *'value(address)'*) echo 203.0.113.7 ;; *user-data*) cat "$CLOUD/is/$f.text" ;; *) echo "$name" ;; esac ;;
  list) for x in "$CLOUD"/is/instances-*; do case $x in *'*' | *.text) ;; *) case "$*" in *"name=\${x##*-} "* | *"labels.house:"*) cat "$x" ;; esac ;; esac; done ;;
  get-serial-port-output) printf '[   12.3] systemd[1]: Started.\\r\\nhouse: 4 Docker, its packages\\r\\n' ;;
  create)
    [ ! -e "$CLOUD/is/$f" ] || no "$f" 'already exists'
    [ -z "$net" ] || has "networks-$net"
    if [ $kind = instances ]; then
      has "subnets-$sub"; has "addresses-$addr"; has firewall-rules-house-web
      [ "$tier" = "$(cat "$CLOUD/is/addresses-$addr")" ] || no instances 'The network tier of the specified IP address does not match the network tier of the access config'
      [[ $m != c3d-* ]] || [ "$nic" = GVNIC ] || no instances 'Invalid value for field resource.networkInterfaces[0].nicType: this machine type needs GVNIC'
      ! grep -qx -- "$m" "$CLOUD/refused" 2>/dev/null || no instances "Required 'compute.instances.create' permission for 'projects/$proj/zones/$z/instances/g1' was not given to first.last@example.com in project 123456789012"
      ! grep -qx -- "$m $z" "$CLOUD/full" 2>/dev/null || no instances 'ZONE_RESOURCE_POOL_EXHAUSTED: The zone does not have enough resources available to fulfill the request'
      ! grep -qx -- "$m" "$CLOUD/toomuch" 2>/dev/null || no instances "Quota 'CPUS' exceeded. Limit: 2.0 in region asia-south1."
      echo "$z $m RUNNING $name" >"$CLOUD/is/$f"
      cp "$text" "$CLOUD/is/$f.text"
      : >"$CLOUD/is/protected-$name"
    elif [ $kind = addresses ]; then echo "$tier" >"$CLOUD/is/$f"
    else : >"$CLOUD/is/$f"; fi ;;
  update) rm -f "$CLOUD/is/protected-$name" ;;
  delete)
    has "$f"
    [ $kind != instances ] || [ ! -e "$CLOUD/is/protected-$name" ] || no instances 'Resource cannot be deleted if it is protected against deletion'
    [ $kind != addresses ] || [ ! -e "$CLOUD/is/instances-$name" ] || no addresses 'is already being used by'
    [ $kind != networks ] || { [ ! -e "$CLOUD/is/subnets-$name" ] && [ ! -e "$CLOUD/is/firewall-rules-$name-web" ]; } || no networks 'is already being used by'
    rm -f "$CLOUD/is/$f" "$CLOUD/is/$f.text" ;;
  start | reset)
    has "$f"
    read -r was rest <<<"$(awk '{print $3, $1, $2, $4}' "$CLOUD/is/$f")"
    [ $verb = start ] || [ "$was" = RUNNING ] || no instances 'The resource is not ready'
    awk '{$3 = "RUNNING"; print}' "$CLOUD/is/$f" >"$CLOUD/is/$f.n" && mv "$CLOUD/is/$f.n" "$CLOUD/is/$f"
    rm -f "$CLOUD/hangs" ;;
  *) no "$kind" "what is $verb?" ;;
esac
`;
/** An account: which projects it has, which of them have a bill, what it may use. */
function account({ projects = ['my-project-1'], paid = ['my-project-1'], current = '', region = 'CPUS 24.0 0.0\nT2D_CPUS 8.0 0.0\nC2D_CPUS 8.0 0.0\n', project = 'CPUS_ALL_REGIONS 12.0 0.0\n', full = '', toomuch = '', refused = '', box = true } = {}) {
  const T = folder();
  mkdirSync(join(T, 'is'));
  mkdirSync(join(T, 'bin'));
  for (const [k, v] of Object.entries({ projects: `${projects.join('\n')}\n`, paid: `${paid.join('\n')}\n`, current, region, project, full, toomuch, refused, calls: '' })) writeFileSync(join(T, k), v);
  const curl = `#!/bin/bash\n${box ? 'while [ $# -gt 1 ]; do [ "$1" != -o ] || o=$2; shift; done; [ -e "$CLOUD/is/instances-g1" ] && [ ! -e "$CLOUD/hangs" ] && echo \'{"state":"x"}\' >"$o"' : 'exit 35'}\n`;
  for (const [k, v] of Object.entries({ gcloud: GCLOUD, curl })) {
    writeFileSync(join(T, 'bin', k), v);
    chmodSync(join(T, 'bin', k), 0o755);
  }
  return {
    T,
    is: () => readdirSync(join(T, 'is')).sort(),
    text: () => readFileSync(join(T, 'is/instances-g1.text'), 'utf8'),
    there: (f) => existsSync(join(T, 'is', f)),
    set: (f, text) => writeFileSync(join(T, f), text),
    /** The line in that shell: { code, said, last, calls }. */
    paste(line) {
      writeFileSync(join(T, 'calls'), '');
      const r = spawnSync('bash', ['-c', line], {
        encoding: 'utf8', timeout: 600000,
        env: { PATH: `${join(T, 'bin')}:/usr/bin:/bin`, CLOUD: T, HOME: T, TMPDIR: T, PAUSE: '0', TRIES: '3', GIT_CONFIG_COUNT: '2', GIT_CONFIG_KEY_0: `url.file://${repository().dir}.insteadOf`, GIT_CONFIG_VALUE_0: REPO, GIT_CONFIG_KEY_1: 'safe.directory', GIT_CONFIG_VALUE_1: '*' },
      });
      const said = `${r.stdout}${r.stderr}`;
      return { code: r.status, said, last: r.stdout.trim().split('\n').at(-1), calls: readFileSync(join(T, 'calls'), 'utf8').trim().split('\n') };
    },
  };
}
/** The line as house.mjs writes it. */
async function lineOf(...more) {
  let line = '';
  const said = [];
  const code = await run(['paste', '--api', API, '--commit', COMMIT, '--repo', REPO, ...more], { out: (t) => { line += t; }, say: (t) => said.push(t), note: (t) => said.push(t), git: (args) => spawnSync('git', ['-C', repository().dir, ...args], { encoding: 'utf8' }).stdout });
  return { code, line, said: said.join('\n') };
}
const makes = (r) => r.calls.filter((c) => / (create|enable|delete|update|start|reset) /.test(c)).map((c) => c.split(' ').filter((w) => !w.startsWith('--')).join(' '));

test('one paste makes all of it, in the order in which each part has what it needs, and its last line has nothing secret', async () => {
  const { line } = await lineOf();
  assert.ok(line.length < 480 && line.trim().split('\n').length === 1, `${line.length}`);
  const a = account();
  const r = a.paste(line);
  assert.equal(r.code, 0, r.said);
  assert.equal(r.last, 'HOUSE g1 203-0-113-7.sslip.io t2d-standard-8 asia-south1-a ready');
  assert.deepEqual(makes(r), [
    'services enable compute.googleapis.com billingbudgets.googleapis.com cloudbilling.googleapis.com', 'compute networks create house', 'compute networks subnets create house', 'compute firewall-rules create house-web',
    'compute addresses create g1', 'compute instances create g1', 'billing budgets create',
  ]);
  const call = (what) => r.calls.find((c) => c.includes(what));
  for (const flag of ['--allow=tcp:80,tcp:443', '--direction=INGRESS', '--network=house', '--target-tags=house']) assert.ok(call('firewall-rules create').includes(flag), flag);
  for (const flag of ['--zone=asia-south1-a', '--machine-type=t2d-standard-8', '--image-family=ubuntu-2404-lts-amd64', '--image-project=ubuntu-os-cloud', '--boot-disk-size=20GB', '--subnet=house', '--address=g1', '--network-tier=PREMIUM', '--no-service-account', '--no-scopes',
    '--metadata=block-project-ssh-keys=TRUE,serial-port-enable=FALSE', '--deletion-protection', '--restart-on-failure', '--tags=house']) assert.ok(call('instances create').includes(` ${flag}`), flag);
  assert.ok(call('addresses create').includes(' --network-tier=PREMIUM '), 'the good level of the network from the first minute: an address cannot change it');
  assert.ok(call('budgets create').includes('--budget-amount=20000INR ') && call('budgets create').includes('--credit-types-treatment=exclude-all-credits'));
  // the machine's text is the one that house.mjs text writes for the same machine
  assert.equal(a.text(), textOf({ name: 'g1', host: '203-0-113-7.sslip.io', api: API, repo: REPO, commit: COMMIT, free: 0, operator: OPERATOR }));

  // the same line again: nothing is made twice, and it says the same
  const again = a.paste(line);
  assert.equal(again.code, 0, again.said);
  assert.equal(again.last, r.last);
  assert.deepEqual(makes(again), []);
});

test('it calls nothing but its own list, always for the one project, and never the account\'s own matters', async () => {
  const { line } = await lineOf('--cores', '4', '--host', 'match.example.in');
  const a = account({ projects: ['old-one', 'my-project-1'], current: 'old-one' });
  const seen = [line, line, ...['look', 'again', 'away'].map((what) => line.replace(/google\.sh up .*$/m, `google.sh ${what}`))].flatMap((l) => a.paste(l).calls);
  const list = /^(config get-value project|projects list|billing (projects|accounts) describe|billing budgets (list|create)|services enable|compute (regions|project-info|networks|networks subnets|firewall-rules|addresses|instances) describe|compute instances (list|create|update|reset|delete|get-serial-port-output)|compute (networks|networks subnets|firewall-rules|addresses) (create|delete))( |$)/;
  for (const c of seen) {
    assert.match(c, list);
    if (/^(compute|services) /.test(c)) assert.match(c, / --project=my-project-1 --quiet$/, c);
    if (c.includes('old-one')) assert.match(c, /^billing projects describe old-one /, 'of another project it asks only whether it has a bill');
  }
  assert.ok(seen.some((c) => c.includes('--machine-type=t2d-standard-4')) && !seen.some((c) => c.includes('t2d-standard-8')), 'as many cores as asked for');
  assert.deepEqual(a.is(), ['budget', 'on'], 'and away leaves nothing that costs money');
});

test('the best machine that the account and the zones allow: eight whole cores, two other kinds with eight threads, then four and two', async () => {
  const { line } = await lineOf();
  const everywhere = (...kinds) => kinds.flatMap((k) => ['a', 'b', 'c'].map((z) => `${k} asia-south1-${z}\n`)).join('');
  for (const [more, last] of [
    [{ project: 'CPUS_ALL_REGIONS 5.0 0.0\n' }, /t2d-standard-4 asia-south1-a ready$/],
    [{ full: 't2d-standard-8 asia-south1-a\nt2d-standard-8 asia-south1-b\n' }, /t2d-standard-8 asia-south1-c ready$/],
    // (a limit that is not in the list of the region, as c3d's, is found out by asking)
    [{ region: 'T2D_CPUS 8.0 5.0\nC2D_CPUS 8.0 0.0\n' }, /c3d-highcpu-8 asia-south1-a ready$/],
    [{ region: 'T2D_CPUS 8.0 5.0\nC2D_CPUS 2.0 0.0\n', toomuch: 'c3d-highcpu-8\n' }, /t2d-standard-2 asia-south1-a ready$/],
    [{ full: everywhere('t2d-standard-8') }, /c3d-highcpu-8 asia-south1-a ready$/],
    [{ full: everywhere('t2d-standard-8', 'c3d-highcpu-8') }, /c2d-highcpu-8 asia-south1-a ready$/],
    [{ full: everywhere('t2d-standard-8'), refused: 'c3d-highcpu-8\nc2d-highcpu-8\n' }, /t2d-standard-4 asia-south1-a ready$/],
    [{ toomuch: 't2d-standard-8\nc3d-highcpu-8\nc2d-highcpu-8\nt2d-standard-4\n' }, /t2d-standard-2 asia-south1-a ready$/],
  ]) {
    const r = account(more).paste(line);
    assert.equal(r.code, 0, r.said);
    assert.match(r.last, last);
  }
});

test('no machine to be had: it says which were asked for and why not, and nothing stays that costs money', async () => {
  const { line } = await lineOf();
  const none = account({ project: 'CPUS_ALL_REGIONS 1.0 0.0\n' });
  const r = none.paste(line);
  assert.equal(r.code, 1);
  assert.match(r.last, /^HOUSE g1 - - - STOPPED at: 3 of 8: .*too few cores \(Mumbai 8, all 1\)$/);
  assert.deepEqual(none.is(), ['on'], 'nothing was made');
  const full = account({ region: 'T2D_CPUS 4.0 0.0\nC2D_CPUS 0.0 0.0\n', toomuch: 'c3d-highcpu-8\n', full: ['a', 'b', 'c'].flatMap((z) => [4, 2].map((n) => `t2d-standard-${n} asia-south1-${z}\n`)).join('') });
  const all = full.paste(line);
  assert.equal(all.code, 1);
  assert.match(all.last, /^HOUSE g1 - - - STOPPED at: 6 of 8: the machine: Mumbai has none now \(c3d-highcpu-8 a limit, t2d-standard-4 no room, t2d-standard-2 no room\): ZONE_RESOURCE_POOL_EXHAUSTED/);
  assert.deepEqual(full.is(), ['firewall-rules-house-web', 'networks-house', 'on', 'subnets-house']);
  assert.match(all.said, /\nNothing is left that costs money\. Paste the same line again in an hour\.\n/);
  // (one that was there before, for a name that leads to it, say, is not this line's to take away)
  full.set('is/addresses-g1', 'PREMIUM\n');
  assert.match(full.paste(line).said, /\nThe address stays, and costs a little every hour\. Paste the same line again in an hour\.\n/);
  assert.ok(full.there('addresses-g1'));
});

test('a refusal goes into the line for the chat without the owner\'s mail address, project and number', async () => {
  const { line } = await lineOf();
  const a = account({ refused: 't2d-standard-8\n' });
  const r = a.paste(line);
  assert.equal(r.code, 1);
  assert.match(r.last, /^HOUSE g1 - - - STOPPED at: 6 of 8: the machine: Required 'compute\.instances\.create' permission for 'projects\/<project>\/zones\/asia-south1-a\/instances\/g1' was not given to <mail> in project <number>/);
  assert.ok(!a.there('addresses-g1'), 'an address without a machine costs money');
});

test('which project: the only one with a bill, else it does not guess', async () => {
  const { line } = await lineOf();
  const closed = account({ paid: [] });
  const r = closed.paste(line);
  assert.equal(r.code, 1);
  assert.match(r.last, /^HOUSE g1 - - - STOPPED at: 1 of 8: your project: no project of this account has a bill yet/);
  assert.deepEqual(makes(r), []);
  const two = account({ projects: ['one-project', 'two-project'], paid: ['one-project', 'two-project'] });
  assert.match(two.paste(line).last, /STOPPED at: 1 of 8: .*2 projects with a bill/);
  const asked = two.paste(line.replace(/\n$/, ' --project two-project\n'));
  assert.match(asked.last, / ready$/);
  assert.ok(asked.calls.filter((c) => c.startsWith('compute')).every((c) => c.includes('--project=two-project')));
});

test('which project: a question about its bill that is refused is no "no", and the next step finds it out', async () => {
  const { line } = await lineOf();
  const mute = (o) => {
    const a = account(o);
    a.set('mute', '');
    return a;
  };
  // the only one there is; and of several the one that the shell is in
  assert.match(mute().paste(line).last, / ready$/);
  const two = { projects: ['one-project', 'two-project'], paid: ['two-project'] };
  const here = mute({ ...two, current: 'two-project' }).paste(line);
  assert.match(here.last, / ready$/, here.said);
  assert.ok(here.calls.filter((c) => /^(compute|services)/.test(c)).every((c) => c.includes('--project=two-project')));
  assert.match(mute(two).paste(line.replace(/\n$/, ' --project two-project\n')).last, / ready$/);
  // else it does not guess here either
  const which = mute(two).paste(line);
  assert.match(which.last, /STOPPED at: 1 of 8: .*2 projects that may have a bill/);
  assert.match(which.said, /They are: one-project two-project/);
  // and one without a bill is refused by the provider itself, before anything is made
  const none = mute({ paid: [] });
  const r = none.paste(line);
  assert.equal(r.code, 1);
  assert.match(r.last, /^HOUSE g1 - - - STOPPED at: 2 of 8: .*: it is refused: Billing must be enabled/);
  assert.deepEqual(none.is(), []);
});

test('a machine that is not up yet is no fault: the line says so, how far it is, and what it says is for the chat', async () => {
  const { line } = await lineOf();
  const r = account({ box: false }).paste(line);
  assert.equal(r.code, 0, r.said);
  assert.equal(r.last, 'HOUSE g1 203-0-113-7.sslip.io t2d-standard-8 asia-south1-a NOT READY YET, it says: 4 Docker, its packages');
});

test('an account that may not have a budget: the machine stands all the same, and the line for the chat says that no mail will warn', async () => {
  const { line } = await lineOf();
  const a = account();
  a.set('trial', '');
  const r = a.paste(line);
  assert.equal(r.code, 0, r.said);
  assert.equal(r.last, 'HOUSE g1 203-0-113-7.sslip.io t2d-standard-8 asia-south1-a ready (no budget could be made)');
});

test('again: a machine that hangs is switched off and on, keeps its place and its address, and it is said when it answers', async () => {
  const { line } = await lineOf();
  const again = line.replace(/google\.sh up .*$/m, 'google.sh again');
  const a = account();
  assert.match(a.paste(again).last, /^HOUSE g1 - - - STOPPED at: The machine is switched off and on: there is no machine$/);
  a.paste(line);
  const was = a.is();
  a.set('hangs', '');
  assert.match(a.paste(line.replace(/google\.sh up .*$/m, 'google.sh look')).last, /^HOUSE g1 203-0-113-7\.sslip\.io t2d-standard-8 asia-south1-a RUNNING, its box does not answer, it says: /);
  const r = a.paste(again);
  assert.equal(r.code, 0, r.said);
  assert.equal(r.last, 'HOUSE g1 203-0-113-7.sslip.io t2d-standard-8 asia-south1-a ready');
  assert.deepEqual(makes(r), ['compute instances reset g1']);
  // one that is off is switched on
  a.set('is/instances-g1', 'asia-south1-a t2d-standard-8 TERMINATED g1\n');
  const off = a.paste(again);
  assert.deepEqual([off.last, makes(off)], [r.last, ['compute instances start g1']]);
  assert.deepEqual(a.is(), was);
  // and no machine that is somebody else's
  a.set('is/instances-g1', 'asia-south1-a e2-micro RUNNING \n');
  assert.deepEqual(makes(a.paste(again)), []);
});

test('away takes only what the line has made', async () => {
  const { line } = await lineOf();
  const away = line.replace(/google\.sh up .*$/m, 'google.sh away');
  const a = account();
  a.set('is/on', '');
  a.set('is/instances-g1', 'asia-south1-a e2-micro RUNNING \n');
  const r = a.paste(away);
  assert.equal(r.code, 1);
  assert.match(r.last, /a machine called g1 that this line has not made$/);
  assert.deepEqual(makes(r), []);
  const empty = account();
  empty.set('is/on', '');
  assert.match(empty.paste(away).last, /AWAY, nothing of it is left that costs money$/);
});

test('no line without its parts, and none for a commit without the operator\'s keys', async () => {
  for (const wrong of [['--cores', '3'], ['--host', 'x;id'], ['--name', 'G']]) assert.equal((await lineOf(...wrong)).code, 2, wrong.join(' '));
  let said = '';
  const code = await run(['paste', '--api', API, '--commit', repository().first, '--repo', REPO], { out: () => assert.fail('no line'), note: (t) => { said += t; }, git: () => '' });
  assert.equal(code, 1);
  assert.match(said, /has no house\/operator\.txt/);
  // and should such a commit get there all the same, the script itself stops before it asks for anything
  const { line } = await lineOf();
  const a = account();
  const r = a.paste(line.replaceAll(COMMIT, repository().first));
  assert.equal(r.code, 1);
  assert.match(r.last, /no keys of the operator/);
  assert.deepEqual(makes(r), []);
});
