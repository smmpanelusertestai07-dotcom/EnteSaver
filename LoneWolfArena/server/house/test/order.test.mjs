// Orders instead of a login (../machine/minute.sh, order.sh, night.sh): what counts as one, and what each does.
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { existsSync, readFileSync, rmSync, utimesSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { newPair, open, seal, sign } from '../seal.mjs';
import { orderOf } from '../start.mjs';
import { API, HOST, machine, repository, up } from './machine.mjs';

const SERVER = fileURLToPath(new URL('../..', import.meta.url));
const now = () => Math.floor(Date.now() / 1000);
let count = 0;
/** An order for g1 as the operator writes it; more: what is different. */
const order = (m, what, more = {}) => orderOf({ machine: 'g1', what, from: now() - 60, until: now() + 3600, number: now() + 10 + (count += 1), ...more }, m.operator.sign.key);
/** An order that is there (minute.sh has found it), done. The keeper has just looked: no match runs, unless a test says more. */
function give(m, text, env, seen = `${now()} 0 0 0\n`) {
  if (seen) m.write('seen/match', seen);
  m.write('order.next', text);
  const r = m.run('order', [], { WELL_S: '1', ...env });
  assert.equal(r.code, 0, r.said);
  return r;
}
/** What machine/lib.sh says to each of these files: '' for an order that counts. All of them in one program. */
function judged(m, texts) {
  texts.forEach((text, i) => writeFileSync(join(m.T, `o${i}`), text));
  const r = spawnSync('bash', ['-c', `. ${m.path('now/house/machine/lib.sh')}; for i in $(seq 0 ${texts.length - 1}); do ours "$T/o$i" || true; echo "$i:$WHY"; done`], { encoding: 'utf8', env: { PATH: '/usr/bin:/bin', ROOT: m.root, T: m.T } });
  assert.equal(r.status, 0, r.stderr);
  return r.stdout.trim().split('\n').map((l) => l.replace(/^\d+:/, ''));
}
const last = (m) => (m.has('orders.log') ? m.read('orders.log').trim().split('\n').at(-1).split(' ').slice(2).join(' ') : '');

test('only a whole order of the operator, for this machine, now, and newer than the last one, does anything', () => {
  const m = up();
  const good = order(m, 'restart');
  const foreign = { ...m, operator: { sign: newPair('sign') } };
  const line = (n, text) => good.split('\n').map((l, i) => (i === n ? text : l)).join('\n');
  const signedAs = (text) => `${text}signed ${sign(m.operator.sign.key, text)}\n`;
  const body = good.slice(0, good.indexOf('signed'));
  const form = 'it has not the form of an order', name = 'its signature is not the operator\'s';
  const wrong = [
    ['nothing at all', '', form], ['half of it', good.slice(0, 80), form], ['without its end', good.slice(0, -1), form], ['one line more', `${good}do stop\n`, form], ['signed by somebody else', order(foreign, 'restart'), name],
    ['another word under the same signature', line(6, 'do stop'), name], ['another number under the same signature', line(1, `number ${now() + 99999}`), name], ['for another machine', order(m, 'restart', { machine: 'g2' }), 'it is for another machine'],
    ['from tomorrow on', order(m, 'restart', { from: now() + 86400, until: now() + 90000 }), 'its time has not come'], ['until yesterday', order(m, 'restart', { from: now() - 90000, until: now() - 86400 }), 'its time is over'],
    ['older than the machine', order(m, 'restart', { number: now() - 86400 }), 'it is not newer than the last one'], ['a word nobody knows', signedAs(body.replace('do restart', 'do reboot')), form],
    ['a word and something behind it', signedAs(body.replace('do restart', 'do restart; id')), form], ['Windows line ends', good.replaceAll('\n', '\r\n'), form], ['a page that is not one', '<html><body>404</body></html>\n', form],
    ['too long', `${good}${'x'.repeat(5000)}`, form], ['the right one', good, ''],
  ];
  assert.deepEqual(judged(m, wrong.map(([, text]) => text)), wrong.map(([, , why]) => why), wrong.map(([what]) => what).join(', '));

  // through the address, as on a machine: a wrong one does nothing and is said, the right one is done once
  const minute = (text) => {
    m.set('order', text);
    const r = m.run('minute');
    assert.equal(r.code, 0, r.said);
    return r.calls.includes('systemctl start --no-block house-order.service');
  };
  assert.equal(minute(line(6, 'do stop')), false);
  assert.match(m.read('refused'), /^\d+ its signature is not the operator's\n$/);
  assert.equal(minute(good), true);
  assert.ok(!m.has('refused'), 'gone with the next good one');
  m.write('seen/match', `${now()} 0 0 0\n`);
  const r = m.run('order', [], { WELL_S: '1' });
  assert.equal(last(m), 'done restart');
  assert.ok(r.calls.some((c) => / restart -t 20$/.test(c)));
  assert.equal(minute(good), false, 'the same one again');
  assert.ok(!m.has('refused'), 'and that is nothing to speak of');
  assert.equal(minute(order(m, 'stop', { number: Number(/number (\d+)/.exec(good)[1]) })), false, 'one with the same number');
  assert.equal(last(m), 'done restart');
});

test('an order waits while a match runs; now does not; one that waits is replaced by a newer one or lapses', () => {
  const m = up();
  const r = give(m, order(m, 'restart', { until: now() + 2 }), { PAUSE: '0.4' }, `${now()} 3 6 0\n`);
  assert.equal(last(m), 'lapsed restart: no moment without matches came in its time');
  assert.ok(!r.calls.some((c) => /compose .* restart/.test(c)));
  assert.ok(!m.has('order.next'));
  give(m, order(m, 'restart', { when: 'now' }), { ROOMS: '3' }, `${now()} 3 6 0\n`);
  assert.equal(last(m), 'done restart');
  // an old word of the keeper is not taken for a quiet moment
  give(m, order(m, 'restart', { until: now() + 2 }), { PAUSE: '0.4' }, `${now() - 600} 0 0 0\n`);
  assert.match(last(m), /^lapsed restart/);
});

test('one that says now waits for the machine\'s own setup; what takes its place meanwhile is done as it says itself', () => {
  const m = up();
  m.set('other', order(m, 'stop', { until: now() + 25 }));
  writeFileSync(join(m.T, 'bin/flock'), '#!/bin/bash\n[ ! -e "$T/other" ] || mv "$T/other" "$ROOT/opt/house/order.next"\nexec /usr/bin/flock "$@"\n', { mode: 0o755 });
  const r = give(m, order(m, 'restart', { when: 'now' }), { ROOMS: '3', PAUSE: '0.4' }, `${now()} 3 6 0\n`);
  assert.match(last(m), /^lapsed stop/);
  assert.ok(!r.calls.some((c) => / stop -t 20 match$/.test(c)), 'a match runs, and it did not say now');
});

test('a moment without matches: only the keeper\'s word of this minute counts, whatever the clock did, and it is a word and no command', () => {
  const m = up();
  const words = [`${now()} 0 0 0`, `${now()} 3 6 0`, `${now() - 600} 0 0 0`, `${now() + 86400} 0 0 0`, 'x[$(echo>"$T/run.by.a.word")] 0 0 0', ''];
  words.forEach((w, i) => writeFileSync(join(m.T, `w${i}`), `${w}\n`));
  const all = `for i in $(seq 0 ${words.length - 1}); do cp "$T/w$i" "$W/seen/match"; if quiet; then echo yes; else echo no; fi; done`;
  const r = spawnSync('bash', ['-c', `. ${m.path('now/house/machine/lib.sh')}; ${all}`], { encoding: 'utf8', env: { PATH: `${m.T}/bin:/usr/bin:/bin`, ROOT: m.root, T: m.T } });
  assert.equal(r.stdout, 'yes\nno\nno\nno\nno\nno\n', r.stderr);
  assert.ok(!existsSync(join(m.T, 'run.by.a.word')));
});

test('a machine whose clock was a day ahead when it was made hears its orders as soon as the clock is right', () => {
  const m = up();
  const clock = (ahead) => writeFileSync(join(m.T, 'bin/date'), `#!/bin/bash\nif [ "$*" = +%s ]; then echo $(($(/usr/bin/date +%s) + ${ahead})); else exec /usr/bin/date "$@"; fi\n`, { mode: 0o755 });
  clock(86400);
  rmSync(m.path('number'));
  assert.equal(m.run('begin').code, 0);
  clock(0);
  assert.ok(Number(m.read('number')) > now() + 86000);
  const text = order(m, 'keys-gone', { number: now() + 100, until: now() + 60 });
  m.set('order', text);
  assert.ok(m.run('minute').calls.includes('systemctl start --no-block house-order.service'));
  m.write('seen/match', `${now()} 0 0 0\n`);
  assert.equal(m.run('order').code, 0);
  assert.equal(last(m), 'done keys-gone');
  // and what was done stays done, also when the operator's own clock is ahead
  assert.ok(!m.run('minute').calls.includes('systemctl start --no-block house-order.service'));
  // what the keeper wrote before the clock was put back says nothing about now
  m.write('box/well', 'well\n');
  utimesSync(m.path('box/well'), now() + 86400, now() + 86400);
  m.run('minute');
  assert.ok(!m.has('box/well'));
});

test('run: the new commit is fetched first, and is on; one that is not healthy goes, and what ran before is back', () => {
  const m = up();
  const { first, again } = repository();
  const next = again((dir) => writeFileSync(join(dir, 'match/new.txt'), 'new\n'));
  const r = give(m, order(m, `run ${next}`));
  assert.equal(last(m), `done run ${next}`);
  assert.equal(m.env('house.env').COMMIT, next);
  assert.ok(m.has('now/match/new.txt'));
  assert.match(m.env('run.env').WITH, new RegExp(next));
  assert.ok(r.calls.findIndex((c) => / up -d/.test(c)) >= 0 && !m.has('before'));

  const bad = again();
  m.set('sick', `${bad}\n`);
  give(m, order(m, `run ${bad}`));
  assert.equal(last(m), `failed run ${bad}: match is unhealthy. It is as it was before`);
  assert.equal(m.env('house.env').COMMIT, next);
  assert.match(m.read('now/match/new.txt'), /new/);
  assert.match(m.read('/run/house.state'), new RegExp(`^done ${next}`));
  m.set('sick', null);
  assert.ok(m.has(`at/${first}`), 'what ran once needs no fetching again');

  // a kit that does not read, or whose look once a minute does not work, never comes to run
  const broken = again((dir) => writeFileSync(join(dir, 'house/machine/order.sh'), 'if then\n'));
  give(m, order(m, `run ${broken}`));
  assert.equal(last(m), `failed run ${broken}: the kit of that commit does not read`);
  const blind = again((dir) => {
    writeFileSync(join(dir, 'house/machine/order.sh'), readFileSync(new URL('../machine/order.sh', import.meta.url)));
    writeFileSync(join(dir, 'house/machine/minute.sh'), 'exit 3\n');
  });
  give(m, order(m, `run ${blind}`));
  assert.equal(last(m), `failed run ${blind}: its look once a minute does not work. It is as it was before`);
  again((dir) => writeFileSync(join(dir, 'house/machine/minute.sh'), readFileSync(new URL('../machine/minute.sh', import.meta.url)))); // (whole again, for the tests that follow)
  give(m, order(m, 'run 0000000000000000000000000000000000000000'));
  assert.equal(last(m), 'failed run 0000000000000000000000000000000000000000: its files could not be fetched');
  assert.ok(!m.has('at/new'), 'and half of them do not stay');
  assert.equal(m.env('house.env').COMMIT, next);
});

test('the versions that stay on the machine: the three that ran last, and not the three that came last', () => {
  const m = up();
  const { first, again } = repository();
  utimesSync(m.path(`at/${first}`), now() - 9000, now() - 9000);
  const later = ['1', '2', '3'].map((c, i) => {
    m.write(`at/${c.repeat(40)}/a`, '');
    utimesSync(m.path(`at/${c.repeat(40)}`), now() - 5000 + i, now() - 5000 + i);
    return c.repeat(40);
  });
  give(m, order(m, `run ${first}`));
  const next = again();
  give(m, order(m, `run ${next}`));
  assert.equal(last(m), `done run ${next}`);
  assert.deepEqual([...later, first, next].map((c) => m.has(`at/${c}`)), [false, false, true, true, true], 'what ran before is among them');
});

test('a disk that is full in the middle of an order: what the machine is stays whole, it starts again, and no order is lost', () => {
  const ready = up();
  const was = ready.read('house.env'), will = `${was.replace(/^HOST=.*\n/m, '')}HOST=match.example.in\n`;
  // so many files still fit: its line in the state | its number | what is put away before the change | house.env itself
  for (const files of [1, 2, 3, 4]) {
    const m = files > 1 ? up() : ready;
    m.room(files);
    m.write('seen/match', `${now()} 0 0 0\n`);
    m.write('order.next', order(m, 'host match.example.in'));
    m.run('order', [], { WELL_S: '1' });
    m.room(null);
    assert.equal(m.read('house.env'), was, `${files} files`);
    assert.ok(!m.has('before') && !m.has('before.new'));
    const r = m.run('begin');
    assert.equal(r.code, 0, `${files} files: ${r.said}`);
    assert.match(m.read('/run/house.state'), /^done /);
    if (files > 1) continue;
    // before its number was written down nothing had happened: it is there still, and done now
    m.write('seen/match', `${now()} 0 0 0\n`);
    assert.equal(m.run('order', [], { WELL_S: '1' }).code, 0);
    assert.equal(last(m), 'done host match.example.in');
    assert.equal(m.read('house.env'), will);
  }
});

test('a machine that stops in the middle of a change comes back as it was before it', () => {
  const m = up();
  const was = m.read('house.env');
  m.write('before/house.env', was);
  m.write('before/limits.env', '');
  m.write('house.env', was.replace(/COMMIT=.*/, `COMMIT=${'9'.repeat(40)}`));
  const r = m.run('begin');
  assert.equal(r.code, 0, r.said);
  assert.equal(m.read('house.env'), was);
  assert.ok(!m.has('before'));
});

test('whose power goes in the middle of a change finds whole files: they are on the disk before they get their names', () => {
  const m = up();
  const next = repository().again();
  writeFileSync(join(m.T, 'bin/sync'), `#!/bin/bash\necho "sync $*, and there is: $(cd "$ROOT/opt/house" && ls -d at/${next} before 2>/dev/null | tr '\\n' ' ')" >>"$T/calls"\n`, { mode: 0o755 });
  const r = give(m, order(m, `run ${next}`));
  assert.equal(last(m), `done run ${next}`);
  assert.deepEqual(r.calls.filter((c) => c.startsWith('sync ')), ['sync -f /opt/house/at/new, and there is: ', `sync /opt/house/before.new/house.env /opt/house/before.new/limits.env, and there is: at/${next} `]);
});

test('join: only after a good match with itself; then the live wa-api is asked for nothing else and tests are over', () => {
  const m = up();
  m.set('check.bad', '');
  m.set('check.said', 'NOT GOOD    no socket\n');
  m.write('facts/check', '1 bad x\n');
  give(m, order(m, 'join'));
  assert.equal(last(m), 'failed join: the match that the machine plays with itself is not good');
  assert.equal(m.env('house.env').JOINED, 'no');
  m.set('check.bad', null);
  m.set('check.said', null);
  give(m, order(m, 'join'));
  assert.equal(last(m), 'done join');
  const run = m.env('run.env');
  assert.deepEqual([run.MATCH_API_URL, run.ASK, run.WITH], [API, '/v1/mm', '']);
  give(m, order(m, 'check'));
  assert.equal(last(m), 'failed check: players come here: no test match among them');
});

test('host: another name, and back when no certificate comes for it', () => {
  const m = up();
  give(m, order(m, 'host match.example.in'));
  assert.equal(m.env('house.env').HOST, 'match.example.in');
  m.set('door', '401');
  // (from now on the front does not answer under a new name)
  m.set('sick', `${m.env('house.env').COMMIT}\n`);
  give(m, order(m, 'host other.example.in'));
  assert.match(last(m), /^failed host other\.example\.in: match is unhealthy\. AND WHAT RAN BEFORE DOES NOT COME BACK/);
  assert.equal(m.env('house.env').HOST, 'match.example.in');
  assert.notEqual(HOST, 'match.example.in');
});

test('limits: only this machine can open them, only in their form, and none of them shows', () => {
  const m = up();
  const own = m.read('own.pub').trim();
  const values = "MATCH_FULL_AT=80\nROOM_LIMITS='{\"BUCKET_RATE\":71}'\nDUEL_GUN=deal\n";
  const r = give(m, order(m, `limits ${seal(own, 'limits of g1', values)}`));
  assert.equal(m.read('limits.env'), values);
  assert.equal(m.mode('limits.env'), '600');
  assert.match(last(m), /^done limits /);
  assert.ok(!`${r.said}${r.calls.join()}${m.read('orders.log')}${m.read('facts/host')}`.includes('BUCKET_RATE'));
  for (const [what, why] of [
    [seal(newPair('seal').pub, 'limits of g1', values), /they do not open/], [seal(own, 'limits of g2', values), /they do not open/], [seal(own, 'limits of g1', 'MATCH_FULL_AT=20\n'), /not the form/],
    [seal(own, 'limits of g1', "ROOM_LIMITS='{}' MATCH_API_URL=x\n"), /not the form/], [seal(own, 'limits of g1', 'ROOM_LIMITS=\'{"a":"$(id)"}\'\n'), /not the form/], [seal(own, 'limits of g1', 'MATCH_PROCS=9\n'), /not the form/],
    [seal(own, 'limits of g1', 'DUEL_GUN=dealt\n'), /not the form/],
  ]) {
    give(m, order(m, `limits ${what}`));
    assert.match(last(m), why);
    assert.equal(m.read('limits.env'), values);
  }
  give(m, order(m, `limits ${seal(own, 'limits of g1', '')}`));
  assert.equal(m.read('limits.env'), '', 'and back to the code\'s own');
  // and each of them is handed to the match server: without a word, it is as when nobody has set it
  const overlays = ['world/many.yaml', 'house/house.yaml'].map((f) => readFileSync(join(SERVER, f), 'utf8')).join('');
  for (const name of ['MATCH_FULL_AT', 'ROOM_LIMITS', 'DUEL_GUN']) assert.ok(overlays.includes(` ${name}: "\${${name}:-}"`), name);
  assert.ok(overlays.includes(' MATCH_MAPS: "1,2"'), 'both halls are open');
});

test('the keys leave the box after a day or by an order, and come back by another', () => {
  const m = up();
  give(m, order(m, 'keys-gone'));
  assert.ok(!m.has('facts/keys'));
  give(m, order(m, 'keys-again'));
  assert.match(open(m.operator.seal.key, 'keys of g1', m.read('facts/keys')).toString(), /^MATCH_TICKET_KEY=/);
  m.write('boxed', `${now() - 86401}\n`);
  m.run('minute');
  assert.ok(!m.has('facts/keys'));
  m.run('begin');
  assert.ok(!m.has('facts/keys'), 'a restart does not put them back');
});

test('once a minute: what has to go goes, and an order is heard, also when the machine cannot write down how it is', () => {
  const m = up();
  m.write('box/well', 'well\n');
  utimesSync(m.path('box/well'), now() - 200, now() - 200);
  m.write('box/idle', 'idle\n');
  utimesSync(m.path('box/idle'), now() - 90, now() - 90);
  m.write('boxed', `${now() - 86401}\n`);
  m.room(0);
  m.run('minute');
  m.room(null);
  assert.ok(!m.has('box/well'), 'whoever looks from outside hears of a full disk, too');
  assert.ok(!m.has('box/idle'), 'an old word that nobody plays is no word');
  assert.ok(!m.has('facts/keys'));
  // one of the things that it says of itself cannot be had
  rmSync(m.path('/proc/uptime'));
  m.set('order', order(m, 'restart'));
  assert.ok(m.run('minute').calls.includes('systemctl start --no-block house-order.service'));
  assert.notEqual(m.run('minute', ['facts']).code, 0, 'an order that changes the version still hears of it');
});

test('the last lines: of all that writes any, in the order of their times, without an address, the machine\'s name, an id or a ticket', () => {
  const m = up();
  const id = '0123456789abcdef', at = '2026-12-27T06:31:0', stack = `at file:///code/${'c'.repeat(40)}/LoneWolfArena/server/match/src/node/rooms.js:97:7`;
  m.set('logs/house-match-1', [
    `${at}2.123456789Z wa-match: report q-${id} refused by wa-api after 3 tries`,
    `${at}4.5Z wa-match: report t-12-${id} given up after 30 tries`,
    `${at}5.5Z wa-match: a socket failed: 203.0.113.9:51234 [2001:db8:1:2::7]:443 ${'aB3'.repeat(20)}.${'cD-4_'.repeat(9)} of ${'0a'.repeat(16)}`,
    `${at}6.5Z wa-match: a room failed: Error: no ${stack}`,
    '    a line without a time',
    '',
  ].join('\n'));
  m.set('logs/house-front-1', `${at}3.5Z {"level":"error","msg":"no certificate for ${HOST}"}\n`);
  m.set('journal', `${at}1+00:00 g1 setup.sh[812]: house: 9 the match server\n`);
  assert.equal(m.run('minute').code, 0);
  assert.deepEqual(m.read('facts/words').trim().split('\n'), [
    `${at}1 machine: house: 9 the match server`,
    `${at}2 match: wa-match: report <id> refused by wa-api after 3 tries`,
    `${at}3 front: {"level":"error","msg":"no certificate for <host>"}`,
    `${at}4 match: wa-match: report <id> given up after 30 tries`,
    `${at}5 match: wa-match: a socket failed: <address>:51234 [<address>]:443 <id>.<id> of <id>`,
    `${at}6 match: wa-match: a room failed: Error: no ${stack.replace('c'.repeat(40), '<id>')}`,
  ]);
});

test('load: many.mjs in the place of the match server, its table kept, and the match server is back', () => {
  const m = up();
  const r = give(m, order(m, 'load solo,squad'));
  assert.equal(last(m), 'done load solo,squad');
  assert.match(m.read('facts/load'), /^\d+ done over\nPASS {2}solo\n$/);
  const ups = r.calls.filter((c) => / up -d/.test(c));
  assert.match(ups[0], /house\/load\.yaml up -d match front$/);
  assert.match(ups.at(-1), /house\/house\.yaml up -d --remove-orphans$/);
  assert.ok(!r.calls.some((c) => /authority|^docker cp/.test(c)));
});

test('load in a rehearsal: its phones trust the authority that its front has made for itself', () => {
  const m = machine({ mail: 'local_certs' }).up();
  const r = give(m, order(m, 'load solo'));
  assert.equal(last(m), 'done load solo');
  assert.deepEqual(r.calls.filter((c) => /authority|^docker cp/.test(c)), ['docker cp house-front-1:/var/tmp/caddy/pki/authorities/local/root.crt /opt/house/at/own.crt', '(with the authority in /code/own.crt)']);
  assert.equal(m.mode('at/own.crt'), '644');
});

test('stop holds the match server and leaves the state; restart begins again', () => {
  const m = up();
  give(m, order(m, 'stop'));
  assert.equal(last(m), 'done stop');
  assert.match(m.run('begin').calls.filter((c) => / up -d/.test(c)).join(), /up -d --remove-orphans front keeper$/);
  give(m, order(m, 'restart'));
  assert.ok(!m.has('stopped'));
  assert.equal(last(m), 'done restart');
});

test('at night the machine starts again for an update, when no match runs and nothing else', () => {
  const m = up();
  const at = (hour) => writeFileSync(join(m.T, 'bin/date'), `#!/bin/bash\n[ "$*" = "-u +%H" ] && { echo ${hour}; exit; }\nexec /usr/bin/date "$@"\n`, { mode: 0o755 });
  const boots = () => m.run('night').calls.includes('systemctl reboot');
  m.write('seen/match', `${now()} 0 0 0\n`);
  at('22');
  assert.equal(boots(), false, 'no update asks for it');
  m.write('/run/reboot-required', '');
  assert.equal(boots(), true);
  at('12');
  assert.equal(boots(), false, 'not by day');
  at('23');
  m.write('seen/match', `${now()} 1 2 0\n`);
  assert.equal(boots(), false, 'not in a match');
});
