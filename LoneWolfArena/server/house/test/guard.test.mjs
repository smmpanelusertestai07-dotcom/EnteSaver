// The limit in dollars (../guard.sh), which is NOT FOR NOW: what it would order, against a stand-in for aws. No more is
// known of it, and nothing may call it until somebody has looked at it again.
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { chmodSync, cpSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { folder } from './machine.mjs';

const KIT = fileURLToPath(new URL('..', import.meta.url));
const ACCOUNT = '123456789012';
const AWS = `#!/bin/bash
echo "$*" >>"$C/calls"
for a in "$@"; do case $a in file://*) cp "\${a#file://}" "$C/$(basename "$a").seen" ;; esac; done
no() { echo "aws: [ERROR]: An error occurred ($1) when calling the X operation: x" >&2; exit 254; }
case "$1 $2" in
  'sts get-caller-identity') printf '${ACCOUNT}\\t%s\\n' "$(cat "$C/who")" ;;
  'budgets describe-budget-actions-for-budget') [ -e "$C/old" ] && echo 'act-1 act-2' || no NotFoundException ;;
  'iam create-'*) [ ! -e "$C/old" ] || no EntityAlreadyExists ;;
  'ec2 describe-instances') cat "$C/machines" ;;
esac
`;
function run(words, { who = `arn:aws:iam::${ACCOUNT}:root`, machines = 'i-1\ti-2\n', old = false, mail = 'nobody@example.com\n' } = {}) {
  const C = folder();
  mkdirSync(join(C, 'bin'));
  for (const [f, text] of Object.entries({ 'bin/aws': AWS, who, machines, calls: '', ...(old ? { old: '' } : {}) })) writeFileSync(join(C, f), text);
  chmodSync(join(C, 'bin/aws'), 0o755);
  for (const f of ['guard.sh', 'cloud.sh']) cpSync(join(KIT, f), join(C, f));
  const r = spawnSync('bash', [join(C, 'guard.sh'), ...words], { encoding: 'utf8', input: mail, env: { PATH: `${join(C, 'bin')}:/usr/bin:/bin`, TMPDIR: C, C, PAUSE: '0' } });
  return { code: r.status, last: r.stdout.trim().split('\n').at(-1), calls: readFileSync(join(C, 'calls'), 'utf8').trim().split('\n'), seen: (f) => JSON.parse(readFileSync(join(C, `${f}.seen`), 'utf8')) };
}

test('make: 100 dollars, no credit in the count, mails at 50 and 90 %, and at 90 % the agent starts nothing and ours go off', () => {
  const r = run(['make']);
  assert.equal(r.last, 'LIMIT SET: 100 dollars a month; at 50 % a mail, at 90 % no new machine and 2 switched off');
  assert.deepEqual([r.seen('budget').BudgetLimit, r.seen('budget').CostTypes], [{ Amount: '100', Unit: 'USD' }, { IncludeCredit: false, IncludeRefund: false }]);
  assert.deepEqual(r.seen('mails').map((m) => [m.Notification.Threshold, m.Subscribers[0].Address]), [[50, 'nobody@example.com'], [90, 'nobody@example.com']]);
  assert.deepEqual(r.seen('stops').Statement.map((s) => s.Effect), ['Deny']);
  const actions = r.calls.filter((c) => c.includes('create-budget-action'));
  assert.match(actions[0], /APPLY_IAM_POLICY .*Roles=\[house-agent\]/);
  assert.match(actions[1], /RUN_SSM_DOCUMENTS .*ActionSubType=STOP_EC2_INSTANCES,Region=ap-south-1,InstanceIds=\[i-1,i-2\]/);
  // once more, with another number: the old one goes first, and what is there already is no fault
  const again = run(['make', '40'], { old: true, machines: '' });
  assert.equal(again.last, 'LIMIT SET: 40 dollars a month; at 50 % a mail, at 90 % no new machine. None is there now: paste it again after one is made');
  assert.ok(again.calls.findIndex((c) => c.includes('delete-budget ')) < again.calls.findIndex((c) => c.includes('create-budget ')));
  assert.equal(again.calls.filter((c) => c.includes('delete-budget-action')).length, 2);
});

test('away takes it back; anything else changes nothing', () => {
  assert.equal(run(['away'], { old: true }).last, 'LIMIT AWAY: there is no limit in dollars any more');
  for (const [words, more] of [[[]], [['make', '0']], [['make', '1;2']], [['make'], { who: `arn:aws:iam::${ACCOUNT}:user/x` }], [['make'], { mail: 'no\nno\nno\n' }]]) {
    const r = run(words, more);
    assert.equal(r.code, 1);
    assert.ok(!r.calls.some((c) => / (create|put|delete|attach|detach)-/.test(c)), `${words}`);
  }
});

test('nothing calls it', () => {
  for (const f of ['job.sh', 'aws.sh', 'login.sh', '../../../.github/workflows/lonewolf-arena.yml']) assert.ok(!readFileSync(join(KIT, f), 'utf8').includes('guard.sh'), f);
});
