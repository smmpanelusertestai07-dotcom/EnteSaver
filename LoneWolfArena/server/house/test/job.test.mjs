// The agent's hand at AWS (../job.sh), and the job "house" that calls it: GitHub's slip, AWS's login and aws.sh are
// stand-ins; what the log shows is read as anybody can read it. At the end the workflow's own words.
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { chmodSync, cpSync, existsSync, mkdirSync, readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { newPair, open } from '../seal.mjs';
import { folder } from './machine.mjs';

const KIT = fileURLToPath(new URL('..', import.meta.url));
const PAIR = newPair('seal');
const ACCOUNT = '123456789012';
const SLIP = `x.${Buffer.from(JSON.stringify({ sub: 'repo:Owner@55/Repo@77:ref:refs/heads/main' })).toString('base64url')}.y`;
const WHERE = 'https://github.test/slip?x=1';
const BOX = '{"v":1,"name":"a1","state":"sealed already"}';

const AWS = `#!/bin/bash
printf '%s\\n' "$*" >>"$J/aws"
[ ! -e "$J/refuse" ] || { echo 'aws: [ERROR]: An error occurred (AccessDenied) when calling the AssumeRoleWithWebIdentity operation: arn:aws:iam::${ACCOUNT}:role/house-agent' >&2; exit 254; }
cp "\${@: -1:1}" "$J/x" 2>/dev/null
for a in "$@"; do case $a in file://*) cp "\${a#file://}" "$J/slip.seen" ;; esac; done
printf 'ASIAEXAMPLE\\tsecret/part\\tsession+part\\n'
`;
const CURL = `#!/bin/bash
printf '%s\\n' "$*" >>"$J/curl"
for a in "$@"; do case $a in @*) cp "\${a#@}" "$J/header" ;; http*) url=$a ;; esac; [ "$last" != -o ] || o=$a; last=$a; done
case $url in
  ${WHERE.replace('?', '\\?')}*) [ ! -e "$J/noslip" ] || exit 22; echo '{"value":"${SLIP}"}' >"$o" ;;
  http://203-0-113-7.sslip.io/house/box) echo '${BOX}' >"$o" ;;
  *) exit 22 ;;
esac
`;
// (what aws.sh says, with all in it that must not be read outside)
const DOES = `#!/bin/bash
printf '%s\\n' "$*" >"$J/did"
echo "$AWS_ACCESS_KEY_ID $AWS_SECRET_ACCESS_KEY $AWS_SESSION_TOKEN" >"$J/login"
env >"$J/env"
cat "$J/says"
exit "$(cat "$J/code" 2>/dev/null || echo 0)"
`;
const LAST = 'HOUSE a1 203-0-113-7.sslip.io t3.small ap-south-1a ready';
const SAYS = `1 of 7: your account\n2 of 7: ::stop-commands::y\nThe Free plan: what is used comes out of the credit.\nCredit left: enough for about Rs 10,875 of use, with GST (99.1 US dollars). \nIt is running. Its address: 203.0.113.7\nport 80 at 203.0.113.7, once more 198.51.100.20, on 2027-06-25\n::stop-commands::x\n##[group]\nFor ${ACCOUNT}\n==== SEND THIS LINE TO THE CHAT ====\n${LAST}\n`;

function job({ order = 'look\n', app = 'commit this\napi https://api.example.in\n', says = SAYS, code = '0', files = [] } = {}) {
  const J = folder();
  for (const d of ['bin', 'kit']) mkdirSync(join(J, d));
  for (const f of ['job.sh', 'seal.mjs']) cpSync(join(KIT, f), join(J, 'kit', f));
  for (const [f, text] of Object.entries({ 'kit/order.txt': `# words\n\n${order}`, 'kit/app.txt': app, 'kit/operator.txt': `seal ${PAIR.pub}\nsign ${PAIR.pub}\n`, 'kit/aws.sh': DOES, 'bin/aws': AWS, 'bin/curl': CURL, says, code, ...Object.fromEntries(files.map((f) => [f, ''])) })) {
    writeFileSync(join(J, f), text);
    if (f.startsWith('bin/')) chmodSync(join(J, f), 0o755);
  }
  return {
    J,
    read: (f) => (existsSync(join(J, f)) ? readFileSync(join(J, f), 'utf8').trim() : null),
    run(word, env = {}) {
      const r = spawnSync('bash', [join(J, 'kit/job.sh'), ...(word === undefined ? [] : [word])], { encoding: 'utf8', timeout: 60000,
        env: { PATH: `${join(J, 'bin')}:${process.execPath.replace(/\/node$/, '')}:/usr/bin:/bin`, TMPDIR: J, J, HOUSE_ACCOUNT: ACCOUNT, ACTIONS_ID_TOKEN_REQUEST_URL: WHERE, ACTIONS_ID_TOKEN_REQUEST_TOKEN: 'ask-token', GITHUB_RUN_ID: '9', ...env } });
      const log = `${r.stdout}${r.stderr}`;
      // what a reader sees: GitHub takes the masks' own lines out
      return { code: r.status, log, seen: log.split('\n').filter((l) => !l.startsWith('::add-mask::')).join('\n'), masks: [...log.matchAll(/^::add-mask::(.*)$/gm)].map((m) => m[1]), left: readdirSync(J).filter((f) => f.startsWith('tmp.')) };
    },
  };
}
const opened = (text) => open(PAIR.key, 'the line of the job', text).toString().trim();

test('an order: GitHub\'s slip for AWS, a login of one hour, aws.sh; what the agent has to know goes out sealed', () => {
  const j = job();
  const r = j.run();
  assert.equal(r.code, 0, r.log);
  assert.equal(j.read('did'), 'look');
  assert.match(j.read('curl').split('\n')[0], /slip\?x=1&audience=sts\.amazonaws\.com$/);
  assert.equal(j.read('header'), 'Authorization: bearer ask-token');
  assert.ok(!j.read('curl').includes('ask-token'), 'not in the list of processes');
  assert.match(j.read('aws'), new RegExp(`^sts assume-role-with-web-identity --role-arn arn:aws:iam::${ACCOUNT}:role/house-agent --role-session-name house-9 --web-identity-token file://\\S+ --duration-seconds 3600 `));
  assert.equal(j.read('slip.seen'), SLIP);
  assert.equal(j.read('login'), 'ASIAEXAMPLE secret/part session+part');
  assert.ok(!j.read('env').includes('ask-token'), 'aws.sh cannot ask for another slip');
  const [, line] = /^SEALED (\S+)$/m.exec(r.seen), [, box] = /^THE BOX SEALED (\S+)$/m.exec(r.seen);
  assert.deepEqual([opened(line), opened(box)], [SAYS.trim(), BOX]);
  assert.match(r.seen, /\nDONE: look\n$/);
  assert.deepEqual(r.left, [], 'nothing stays on the disk');
});

test('the log is public: no address, no number, no plan and no credit, no key, no slip, and no line that GitHub would take for an order to itself', () => {
  const r = job().run();
  for (const secret of ['203.0.113.7', '203-0-113-7', '198.51.100.20', ACCOUNT, 'ASIAEXAMPLE', 'secret/part', 'session+part', SLIP, 'ask-token']) assert.ok(!r.seen.includes(secret), secret);
  assert.equal(r.seen.replace(/SEALED \S+/g, 'SEALED'), 'The order is: look.\nAWS has given a login of one hour.\n  1 of 7: your account\n\nSEALED\nTHE BOX SEALED\nDONE: look\n');
  for (const secret of [ACCOUNT, '1234-5678-9012', '203.0.113.7', '198.51.100.20', '203-0-113-7', 'ASIAEXAMPLE', 'secret/part', 'session+part', SLIP]) {
    assert.ok(r.masks.includes(secret), secret);
    assert.ok(r.log.indexOf(secret) === r.log.indexOf(`::add-mask::${secret}`) + 12, `${secret}: masked before anything else`);
  }
});

test('each word does its own thing, and no other word does anything', () => {
  for (const [word, did] of [['up', 'up --api https://api.example.in'], ['up-small', 'up --api https://api.example.in --size small'], ['up-tiny 7', 'up --api https://api.example.in --size tiny'], ['look 20261226', 'look'],
    ['again', 'again'], ['off', 'off'], ['away', 'away'], ['guard', 'guard'], ['again-now', 'again --now'], ['off-now', 'off --now'], ['away-now', 'away --now']]) {
    const j = job({ order: `${word}\nlook\n` });
    const r = j.run();
    assert.equal(r.code, 0, r.log);
    assert.equal(j.read('did'), did);
    assert.equal(j.run(word).code, 0, 'the same by hand');
  }
  for (const word of ['up --paid', 'up-huge', 'look; id', '$(id)', 'UP', 'up-now', 'nothing-now', 'look x', '-x', 'up 1 2']) {
    const j = job({ order: `${word}\n` });
    for (const r of [j.run(), j.run(word)]) assert.equal(r.code, 1, word);
    assert.deepEqual([j.read('did'), j.read('aws')], [null, null], word);
  }
  // an old run that is started once more would bring its old order, scripts and app.txt back
  for (const word of ['away-now', 'up', 'look']) {
    const j = job({ order: `${word}\n` });
    for (const r of [j.run(undefined, { GITHUB_RUN_ATTEMPT: '2' }), j.run(word, { GITHUB_RUN_ATTEMPT: '3' })]) {
      assert.equal(r.code, 1, r.log);
      assert.match(r.seen, /NOT DONE: this is an old run[^\n]*Give the word anew/);
    }
    assert.equal(j.read('aws'), null);
    assert.equal(j.run(undefined, { GITHUB_RUN_ATTEMPT: '1' }).code, 0);
  }
  assert.equal(job().run('guard', { GITHUB_RUN_ATTEMPT: '2' }).code, 0, 'the look at the clock harms nobody');
  assert.equal(job({ order: 'nothing\n' }).run(undefined, { GITHUB_RUN_ATTEMPT: '2' }).code, 0);
  const none = job({ order: 'nothing\n' });
  assert.equal(none.run().code, 0);
  assert.equal(none.read('aws'), null);
  assert.equal(job({ order: '' }).run().code, 1);
});

test('the address of another world is a secret, and stays one', () => {
  const j = job({ order: 'up\n', says: `${SAYS}API=https://world.example.net\n` });
  const r = j.run(undefined, { HOUSE_API: 'https://world.example.net' });
  assert.equal(j.read('did'), 'up --api https://world.example.net');
  assert.ok(!r.seen.includes('world.example.net'));
  assert.ok(r.masks.includes('world.example.net'));
  assert.equal(job({ order: 'up\n', app: 'commit this\n' }).run().code, 1);
});

test('before the owner has set it up: an order says what is missing, and the look once an hour is no fault', () => {
  for (const [word, HOUSE_ACCOUNT, code] of [['guard', '', 0], ['look', '', 1], ['look', '12345678901', 1], ['look', '1234567890123', 1]]) {
    const j = job();
    const r = j.run(word, { HOUSE_ACCOUNT });
    assert.equal(r.code, code, r.log);
    assert.match(r.seen, /login\.sh/);
    assert.equal(j.read('aws'), null);
  }
  assert.equal(job().run('look', { HOUSE_ACCOUNT: `READY ${ACCOUNT}\n` }).code, 0, 'the whole last line may have been pasted');
});

test('no slip, no login, a machine that is not there, an end that nobody told', () => {
  const none = job();
  assert.match(none.run('look', { ACTIONS_ID_TOKEN_REQUEST_URL: '' }).seen, /GitHub gives this job no slip/);
  assert.match(job({ files: ['noslip'] }).run().seen, /GitHub gives no slip now/);
  const no = job({ files: ['refuse'] }).run();
  assert.equal(no.code, 1);
  assert.match(no.seen, /AWS gives no login: AccessDenied\. This job is, in GitHub's words: repo:Owner@55\/Repo@77:ref:refs\/heads\/main\n/);
  assert.ok(!no.seen.includes(ACCOUNT));
  const gone = 'It stops here: there is no machine\n\nHOUSE a1 - - - STOPPED at: How the machine is: there is no machine\n';
  for (const [word, code] of [['look', 0], ['off', 0], ['again', 1]]) assert.equal(job({ says: gone, code: '1' }).run(word).code, code, word);
  const r = job({ says: 'HOUSE a1 203-0-113-7.sslip.io t3.small ap-south-1a STOPPED at: x: somebody plays\n', code: '1' }).run('off');
  assert.equal(r.code, 1);
  assert.match(opened(/^SEALED (\S+)$/m.exec(r.seen)[1]), /somebody plays$/);
  assert.ok(!r.seen.includes('somebody'));
  assert.match(job({ says: 'killed\n', code: '137' }).run().seen, /aws\.sh has not said how it ended/);
});

test('what the kit publishes: an order that is one, and an app.txt that a machine can be made from', () => {
  assert.match(readFileSync(join(KIT, 'order.txt'), 'utf8').split('\n').filter((l) => l && !l.startsWith('#')).join('|'), /^(nothing|up|up-small|up-tiny|look|again|off|away)(-now)?( \d{1,12})?$/);
  const app = readFileSync(join(KIT, 'app.txt'), 'utf8');
  assert.match(app, /^commit (this|[0-9a-f]{40})$/m);
  assert.match(app, /^api https:\/\/[a-z0-9.-]+$/m);
});

// ---- the job "house" in the workflow: read as text, its conditions asked as GitHub asks them
const FLOW = readFileSync(new URL('../../../../.github/workflows/lonewolf-arena.yml', import.meta.url), 'utf8');
const JOBS = Object.fromEntries(FLOW.split('\njobs:\n')[1].split(/^ {2}(?=\w+:$)/m).slice(1).map((t) => [/^\w+/.exec(t)[0], t.replace(/^ *#.*\n/gm, '')]));
/** Which jobs run for an event. A job without a word like !cancelled() is left out with the one it waits for. */
function runs(event, { ref = 'refs/heads/main', inputs = {}, order = 'no' } = {}) {
  const ran = {};
  for (const name of ['changes', ...Object.keys(JOBS).filter((j) => j !== 'changes')]) {
    const [, folded, one] = /^ {4}if: (?:>-\n((?: {6}.*\n)+)|(.*)\n)/m.exec(JOBS[name]) ?? [];
    const words = (one ?? folded).replace(/\s+/g, ' ');
    const outputs = ran.changes ? { order, godot: String(order !== 'only'), world: String(order !== 'only') } : {};
    const says = new Function('github', 'inputs', 'needs', 'cancelled', `return (${words});`)({ event_name: event, ref }, { rehearsal: '', house: '', ...inputs }, { changes: { outputs } }, () => false);
    ran[name] = Boolean(says) && (name === 'changes' || !/^ {4}needs: changes$/m.test(JOBS[name]) || ran.changes || /cancelled\(\)/.test(words));
  }
  return Object.keys(ran).filter((n) => ran[n]).sort();
}

test('the job runs for a word by hand, an order on main and once an hour, only on main, and no other job runs with it', () => {
  const usual = ['android', 'changes', 'server', 'unity_free', 'world'];
  assert.deepEqual(runs('schedule'), ['house']);
  assert.deepEqual(runs('workflow_dispatch', { inputs: { house: 'look' } }), ['house']);
  assert.deepEqual(runs('workflow_dispatch', { inputs: { house: 'look' }, ref: 'refs/heads/other' }), [], 'nothing from another branch');
  assert.deepEqual(runs('push', { order: 'only' }), ['changes', 'house']);
  assert.deepEqual(runs('push', { order: 'yes' }), [...usual, 'house'].sort());
  assert.deepEqual(runs('push'), usual);
  for (const order of ['no', 'yes']) assert.deepEqual(runs('pull_request', { ref: 'refs/pull/7/merge', order }), usual, 'a pull request gives no order');
  assert.deepEqual(runs('pull_request', { ref: 'refs/pull/7/merge', order: 'only' }), ['changes']);
  assert.deepEqual(runs('workflow_dispatch'), usual);
  assert.deepEqual(runs('workflow_dispatch', { inputs: { rehearsal: 'no' } }), ['match_host']);
});

test('only this job may ask for a slip and knows the secrets; one at a time; no action but the checkout', () => {
  for (const [name, text] of Object.entries(JOBS)) if (name !== 'house') assert.doesNotMatch(text, /id-token|\bsecrets\b/, name);
  assert.doesNotMatch(FLOW.split('\njobs:\n')[0], /id-token|\bsecrets\b/);
  const job = JOBS.house;
  assert.match(job, /\n {4}permissions:\n {6}contents: read\n {6}id-token: write\n {4}concurrency:\n {6}group: lonewolf-arena-house\n {6}cancel-in-progress: false\n {6}queue: max\n/);
  assert.deepEqual([...job.matchAll(/uses: (\S+)@/g)].map((m) => m[1]), ['actions/checkout']);
  assert.doesNotMatch(job, /environment:/, 'with one GitHub names the job in another way, and AWS would not know it');
  assert.doesNotMatch(job.split('run: ').at(-1), /\$\{\{/, 'nothing is written into the command');
  assert.match(FLOW, /\n {2}schedule:\n {4}- cron: "\d+ \* \* \* \*"\n/);
  // the words to choose from are those that job.sh knows
  const [, options] = /\n {6}house:\n[^]*?options: (\[.*\])/.exec(FLOW);
  for (const word of JSON.parse(options).filter(Boolean)) assert.equal(job_sh(word), 0, word);
});
const job_sh = (word) => job().run(word).code;

test('which change is an order (the real step, with a stand-in for gh)', () => {
  const text = JOBS.changes.split('        id: order\n')[1].split('run: |\n')[1].replace(/^ {10}/gm, '');
  const ORDER = 'LoneWolfArena/server/house/order.txt';
  for (const [event, files, order, asked] of [
    ['push', [ORDER], 'only', 'repos/o/r/compare/aa...bb'], ['push', [ORDER, 'LoneWolfArena/x.gd'], 'yes', 'compare'], ['push', ['LoneWolfArena/server/house/orders/a1.txt'], 'no', 'compare'], ['push', [`${ORDER}.old`], 'no', 'compare'],
    ['push', null, 'no', 'compare'], ['pull_request', [ORDER], 'only', 'repos/o/r/pulls/7/files'],
  ]) {
    const d = folder();
    writeFileSync(join(d, 'gh'), files ? `#!/bin/bash\necho "$*" >${d}/asked\ncat <<'E'\n${files.join('\n')}\nE\n` : `#!/bin/bash\necho "$*" >${d}/asked\nexit 1\n`);
    chmodSync(join(d, 'gh'), 0o755);
    const r = spawnSync('bash', ['--noprofile', '--norc', '-eo', 'pipefail', '-c', text], { encoding: 'utf8', env: { PATH: `${d}:/usr/bin:/bin`, EVENT: event, PR: '7', BEFORE: 'aa', GITHUB_SHA: 'bb', GITHUB_REPOSITORY: 'o/r', GITHUB_OUTPUT: join(d, 'out') } });
    assert.equal(r.status, 0, r.stderr);
    assert.equal(readFileSync(join(d, 'out'), 'utf8'), `order=${order}\n`);
    assert.ok(readFileSync(join(d, 'asked'), 'utf8').includes(asked));
  }
});
