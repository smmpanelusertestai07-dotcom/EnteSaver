// The box: what a machine says of itself, sealed (../keeper.mjs), and what its operator makes of it (../state.mjs, ../house.mjs).
import assert from 'node:assert/strict';
import { createServer } from 'node:http';
import { existsSync, mkdirSync, readFileSync, statSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { after, test } from 'node:test';
import { run } from '../house.mjs';
import { Keeper } from '../keeper.mjs';
import { newPair, open, seal, verify } from '../seal.mjs';
import { factsOf, look } from '../state.mjs';
import { folder } from './machine.mjs';

const OP = { v: 1, seal: newPair('seal'), sign: newPair('sign') };
const OWN = newPair('seal');
const KEYS = `MATCH_TICKET_KEY=${'a1'.repeat(32)}\nMATCH_SERVER_KEY_NODE=${'b2'.repeat(32)}\nOWN=${OWN.pub}\n`;
const NOW = Date.UTC(2026, 11, 27, 6, 30, 0);
const AT = NOW / 1000;
const HOST = `name g1
host match.example.in
at ${AT - 20}
commit ${'c'.repeat(40)}
joined yes
step done ${'c'.repeat(40)}
boot ${AT - 90000}
part match healthy 0 2026-12-26T05:30:00.123456789Z false
part front healthy 0 2026-12-26T05:30:01.123456789Z false
part keeper healthy 0 2026-12-26T05:30:01.123456789Z false
cores 8 2.10 2.00 1.90
memory 32000 27000 1023 0
disk 19 31
clock -0.000001234 Normal
cert 71
sent 2026-12 321 200
fire set
own ${OWN.pub}
`;
const proc = (more = {}) => ({ n: 0, commit: 'c'.repeat(12), ver: 'x', state: 'on', rooms: 3, players: 6, busy: 12.5, late: 0.1, worst: 9, skipped: 0, mb: 90, outbox: 0, up_s: 90000, deaths: 0, ...more });
const MATCH = { v: 1, commit: 'c'.repeat(12), up_s: 90000, full_at: 80, procs: [proc(), proc({ n: 1, rooms: 1, players: 2 })] };
const state = (more = {}, line = [/^$/, '']) => ({ v: 1, name: 'g1', at: AT - 5, host: HOST.replace(...line), match: MATCH, why: '', most: { players: 40, at: AT - 3600, since: AT - 80000 }, check: `${AT - 90000} good ${'c'.repeat(40)}\nok          all\nGOOD        all of it\n`, load: '', words: '', ...more });
const level = (s, what) => look(s, NOW).filter(([, w]) => w === what).map(([l]) => l).join();

const servers = [];
after(() => servers.forEach((s) => s.close()));
async function web(handler) {
  const s = createServer(handler);
  servers.push(s);
  await new Promise((r) => s.listen(0, '127.0.0.1', r));
  return `http://127.0.0.1:${s.address().port}`;
}
/** A keeper with its folders, and a match server that says what it is told. */
async function keeper(said = { is: MATCH }) {
  const dir = folder();
  const dirs = Object.fromEntries(['facts', 'seen', 'box'].map((d) => [d, join(dir, d)]));
  Object.values(dirs).forEach((d) => mkdirSync(d));
  writeFileSync(join(dirs.facts, 'host'), HOST);
  const url = await web((_, res) => (said.is ? res.end(JSON.stringify(said.is)) : res.writeHead(500).end()));
  let now = NOW;
  const k = new Keeper({ name: 'g1', to: OP.seal.pub, url, dirs, now: () => now });
  return { k, dirs, said, pass: (ms) => { now += ms; }, box: () => JSON.parse(readFileSync(join(dirs.box, 'box'), 'utf8')), text: (d, n) => readFileSync(join(dirs[d], n), 'utf8') };
}

test('the keeper: a box that everybody may fetch and only the operator opens, new every half minute', async () => {
  const h = await keeper();
  writeFileSync(join(h.dirs.facts, 'words'), 'the last line\n');
  await h.k.once();
  const b = h.box();
  assert.deepEqual([b.v, b.name, b.at, b.keys], [1, 'g1', AT, null]);
  const text = h.text('box', 'box');
  for (const open_ of ['match.example.in', 'the last line', 'players', 'healthy']) assert.ok(!text.includes(open_), `${open_} is not to be read in it`);
  const s = JSON.parse(open(OP.seal.key, 'state of g1', b.state));
  assert.deepEqual([s.match, s.host, s.words, s.most.players], [MATCH, HOST, 'the last line\n', 8]);
  assert.throws(() => open(newPair('seal').key, 'state of g1', b.state));
  assert.throws(() => open(OP.seal.key, 'state of g2', b.state), 'nor does the box of another machine pass for this one');
  assert.equal(h.text('seen', 'match'), `${AT} 4 8 0\n`);
  assert.equal(h.text('box', 'well'), 'well\n');
  // five seconds later only the count is new; half a minute later all of it
  h.pass(5000);
  await h.k.once();
  assert.equal(h.text('seen', 'match'), `${AT + 5} 4 8 0\n`);
  assert.equal(h.box().at, AT);
  h.pass(26000);
  await h.k.once();
  assert.equal(h.box().at, AT + 31);
  // the keys, as soon as they are there, and gone as soon as they are gone
  writeFileSync(join(h.dirs.facts, 'keys'), `${seal(OP.seal.pub, 'keys of g1', KEYS)}\n`);
  h.pass(5000);
  await h.k.once();
  assert.equal(open(OP.seal.key, 'keys of g1', h.box().keys).toString(), KEYS);
  writeFileSync(join(h.dirs.facts, 'keys'), '');
  h.pass(5000);
  await h.k.once();
  assert.equal(h.box().keys, null);
});

test('the keeper: a match server that says nothing is said, and well is gone; the load test\'s table goes on', async () => {
  const h = await keeper();
  await h.k.once();
  h.said.is = null;
  h.pass(40000);
  await h.k.once();
  assert.ok(!existsSync(join(h.dirs.box, 'well')));
  assert.equal(JSON.parse(open(OP.seal.key, 'state of g1', h.box().state)).why, 'HTTP 500');
  assert.equal(h.text('seen', 'match'), `${AT} 4 8 0\n`, 'the last word it gave, with its time');
  h.said.is = { v: 1, load: { began: 1, at: 'solo 40', done: true, failed: '', lines: ['mode N rooms', 'solo 6 90'], result: {} } };
  await h.k.once();
  assert.equal(h.text('seen', 'load'), `${AT + 40} done solo 40\nmode N rooms\nsolo 6 90\n`);
});

test('the keeper: when the machine\'s clock is put back, the box is new at once, and not when the old time comes again', async () => {
  const h = await keeper();
  await h.k.once();
  h.pass(-86400000);
  await h.k.once();
  assert.equal(h.box().at, AT - 86400);
});

test('what is well, what is to be known, and what is wrong', () => {
  assert.deepEqual(look(state(), NOW).filter(([l]) => l !== 'ok'), []);
  const cases = [
    ['age', 'bad', { at: AT - 400 }], ['minute', 'bad', {}, [`at ${AT - 20}`, `at ${AT - 900}`]], ['setup', 'bad', {}, [/^step .*$/m, 'step FAILED at: 8 the images']], ['setup', 'look', {}, [/^step .*$/m, 'step 8 the images']],
    ['joined', 'look', {}, ['joined yes', 'joined no']], ['match', 'bad', {}, ['match healthy', 'match unhealthy']], ['front', 'bad', {}, ['front healthy', 'front missing']], ['match', 'look', {}, ['match healthy 0', 'match healthy 3']],
    ['matches', 'bad', { match: null, why: 'ECONNREFUSED' }], ['matches', 'bad', { match: { ...MATCH, procs: [proc({ state: 'start' })] } }], ['pace', 'look', { match: { ...MATCH, procs: [proc({ late: 1.5 })] } }], ['pace', 'bad', { match: { ...MATCH, procs: [proc(), proc({ late: 7 })] } }],
    ['deaths', 'look', { match: { ...MATCH, procs: [proc({ deaths: 1 })] } }], ['reports', 'look', { match: { ...MATCH, procs: [proc({ outbox: 6 })] } }], ['reports', 'bad', { match: { ...MATCH, procs: [proc({ outbox: 60 })] } }],
    ['memory', 'look', {}, ['32000 27000', '32000 5000']], ['memory', 'bad', {}, ['32000 27000', '32000 1000']], ['disk', 'look', {}, ['disk 19 31', 'disk 19 80']], ['disk', 'bad', {}, ['disk 19 31', 'disk 19 95']],
    ['clock', 'bad', {}, ['-0.000001234 Normal', '-12.5 Normal']], ['clock', 'bad', {}, ['-0.000001234 Normal', '0.0 Not synchronised']], ['certificate', 'look', {}, ['cert 71', 'cert 9']], ['certificate', 'bad', {}, ['cert 71', 'cert 3']], ['certificate', 'bad', {}, ['cert 71', 'cert -']],
    ['sent', 'look', {}, ['321 200', '1700 200']], ['firewall', 'look', {}, ['fire set', 'fire not whole: iptables -A']], ['keys', 'look', { host: `${HOST}keys ${AT - 60}\n` }], ['own match', 'look', { check: `${AT} bad x\nNOT OK      a\nNOT GOOD    1 of it` }], ['own match', 'look', { check: '' }],
    ['order', 'look', { host: `${HOST}order 1 ${AT - 60} failed run x: it is ill\n` }], ['order', 'ok', { host: `${HOST}order 1 ${AT - 60} done restart\n` }], ['order', 'look', { host: `${HOST}refused ${AT - 60} it is for another machine\n` }],
  ];
  for (const [what, how, more, line] of cases) assert.equal(level(state(more, line), what), how, `${what}: ${line?.[1] ?? JSON.stringify(more).slice(0, 80)}`);
  // every process closed for new rooms, though nobody plays: whoever asks now hears "full". Not so while matches run, or in its first minute
  const shut = (more) => state({ match: { ...MATCH, procs: [proc({ state: 'late', late: 0.9, ...more }), proc({ state: 'late', late: 0, rooms: 0, players: 0 })] } });
  assert.deepEqual([{ rooms: 0, players: 0 }, {}, { rooms: 0, players: 0, up_s: 40 }, { rooms: 0, players: 0, state: 'on' }].map((more) => level(shut(more), 'pace')), ['bad', 'look', 'look', 'look']);
  assert.match(look(shut({ rooms: 0, players: 0 }), NOW).find(([, w]) => w === 'pace')[2], /no new match.*order restart/i);
  const says = (more) => look(state({ match: { ...MATCH, ...more } }), NOW).find(([, w]) => w === 'matches')[2];
  assert.deepEqual([{ duel_gun: 'deal' }, { duel_gun: 'pick' }, {}].map((more) => /the server deals the gun/.test(says(more))), [true, false, false]);
  // (the last day before a leap second, the clock's program says so instead of Normal: the time is right all the same)
  assert.equal(level(state({}, ['-0.000001234 Normal', '-0.000001234 Insert second']), 'clock'), 'ok');
  assert.match(look(state({}, ['-0.000001234 Normal', '0.000000000 Not synchronised']), NOW).find(([, w]) => w === 'clock')[2], /not synchronised/i);
  // not joined, the machine's own match is what counts; and one that an order has stopped is not ill
  const no = HOST.replace('joined yes', 'joined no');
  assert.equal(level(state({ host: no, check: `${AT} bad x\nNOT OK      a\nNOT GOOD    1 of it` }), 'own match'), 'bad');
  const stopped = state({ host: `${HOST.replace('match healthy', 'match exited')}order 5 ${AT - 60} done stop\n`, match: null, why: 'ENOTFOUND' });
  assert.deepEqual([level(stopped, 'match'), level(stopped, 'matches')], ['look', 'look']);
  assert.deepEqual(factsOf('part a b\npart c d\nat 5\n').part, [['a', 'b'], ['c', 'd']]);
});

/** The operator's tool, with its files in a folder of their own. */
async function tool(argv, { at } = {}) {
  const dir = tool.dir ??= folder();
  const key = join(dir, 'op.json');
  if (!existsSync(key)) writeFileSync(key, JSON.stringify(OP));
  const said = [];
  const code = await run([...argv, '--keys', key, '--folder', dir, ...(at ? ['--at', at] : [])], { say: (l) => said.push(l), note: (l) => said.push(l), out: (t) => said.push(t), now: () => NOW });
  return { code, said: said.join('\n'), dir };
}

test('box: the keys go into files that only their owner reads, and are never said', async () => {
  const h = await keeper();
  writeFileSync(join(h.dirs.facts, 'keys'), seal(OP.seal.pub, 'keys of g1', KEYS));
  await h.k.once();
  const at = await web((_, res) => res.end(h.text('box', 'box')));
  const r = await tool(['box', 'match.example.in'], { at });
  assert.equal(r.code, 0, r.said);
  for (const secret of ['a1a1a1', 'b2b2b2', OP.seal.key]) assert.ok(!r.said.includes(secret));
  assert.match(r.said, /npx wrangler secret bulk \S+house-g1\.secrets\.json/);
  // (first the match with the keys, then join, then wa-api: so no player is ever sent to a machine that does not hear him)
  const at_ = ['check.mjs match.example.in --keys', 'order g1 join', 'wrangler secret bulk', 'MATCH_NODE_URL = "https://match.example.in"', 'keys-gone'].map((w) => r.said.indexOf(w));
  assert.ok(at_[0] > 0 && at_.every((x, i) => i === 0 || x > at_[i - 1]), at_.join());
  for (const [f, want] of [['house-g1.json', { v: 1, name: 'g1', host: 'match.example.in', ticket: 'a1'.repeat(32), server: 'b2'.repeat(32), own: OWN.pub }], ['house-g1.secrets.json', { MATCH_TICKET_KEY_NODE: 'a1'.repeat(32), MATCH_SERVER_KEY_NODE: 'b2'.repeat(32) }]]) {
    assert.deepEqual(JSON.parse(readFileSync(join(r.dir, f), 'utf8')), want);
    assert.equal(statSync(join(r.dir, f)).mode & 0o777, 0o600);
  }
  writeFileSync(join(h.dirs.facts, 'keys'), '');
  h.pass(5000);
  await h.k.once();
  const gone = await tool(['box', 'match.example.in'], { at });
  assert.equal(gone.code, 1);
  assert.match(gone.said, /not in the box any more/);
});

test('state: plain words, and it ends with 1 when something is wrong', async () => {
  const h = await keeper();
  await h.k.once();
  const at = await web((_, res) => res.end(h.text('box', 'box')));
  const good = await tool(['state', 'match.example.in'], { at });
  assert.equal(good.code, 0, good.said);
  assert.match(good.said, /4 rooms, 8 players in 2 processes/);
  assert.match(good.said, /WELL {8}nothing is wrong$/);
  h.said.is = null;
  h.pass(31000);
  await h.k.once();
  const bad = await tool(['state', 'match.example.in'], { at });
  assert.equal(bad.code, 1);
  assert.match(bad.said, /WRONG matches/);
  const none = await tool(['state', 'match.example.in'], { at: await web((_, res) => res.writeHead(404).end()) });
  assert.equal(none.code, 1);
  assert.match(none.said, /answers 404 for its box/);
  const other = await tool(['state', 'match.example.in'], { at: await web((_, res) => res.end('<html>')) });
  assert.match(other.said, /that is not the box of a match host/);
});

test('a box that somebody saved from a browser opens as well', async () => {
  const h = await keeper();
  await h.k.once();
  const { dir } = await tool(['nothing']);
  writeFileSync(join(dir, 'saved'), `\n${h.text('box', 'box')}\n`);
  const r = await tool(['state', 'match.example.in'], { at: join(dir, 'saved') });
  assert.equal(r.code, 0, r.said);
  assert.match(r.said, /4 rooms, 8 players in 2 processes/);
  // it came through a chat: some time went by, and the chat has broken it into lines. It is read as of its own time
  h.pass(-1200000);
  await h.k.once();
  writeFileSync(join(dir, 'saved'), h.text('box', 'box').replace(/.{70}/g, '$&\n'));
  const later = await tool(['state', 'match.example.in'], { at: join(dir, 'saved') });
  assert.equal(later.code, 0, later.said);
  assert.match(later.said, /\n LOOK age +so it was at 2026-12-27 06:10 UTC, 20 min ago\. Was the page opened more than three minutes after that\?/);
  assert.match((await tool(['state', 'match.example.in'], { at: await web((_, res) => res.end(h.text('box', 'box'))) })).said, /\nWRONG age +this is 20 min old: the machine has stopped saying how it is\n/);
  writeFileSync(join(dir, 'saved'), 'half of');
  assert.match((await tool(['state', 'match.example.in'], { at: join(dir, 'saved') })).said, /that is not the box of a match host/);
  assert.match((await tool(['state', 'match.example.in'], { at: join(dir, 'nowhere') })).said, /the saved box is not there/);
});

test('order: eight lines, signed; limits are sealed for the one machine, and none of them shows', async () => {
  const { dir } = await tool(['nothing']);
  writeFileSync(join(dir, 'house-g1.json'), JSON.stringify({ v: 1, name: 'g1', own: OWN.pub }));
  writeFileSync(join(dir, 'values'), '# hidden\nMATCH_FULL_AT=75\nROOM_LIMITS={"BUCKET_RATE": 71, "MEASURE": {"A": 1.5}}\nDUEL_GUN=deal\n');
  const out = join(dir, 'g1.txt');
  const r = await tool(['order', 'g1', 'limits', '--values', join(dir, 'values'), '--out', out]);
  assert.equal(r.code, 0, r.said);
  const text = readFileSync(out, 'utf8');
  const lines = text.split('\n');
  assert.deepEqual(lines.slice(0, 6), ['house 1', `number ${AT}`, 'machine g1', `from ${AT - 120}`, `until ${AT + 86400}`, 'when quiet']);
  assert.equal(open(OWN.key, 'limits of g1', lines[6].split(' ')[2]).toString(), 'MATCH_FULL_AT=75\nROOM_LIMITS=\'{"BUCKET_RATE":71,"MEASURE":{"A":1.5}}\'\nDUEL_GUN=deal\n');
  assert.ok(verify(OP.sign.pub, text.slice(0, text.indexOf('signed')), lines[7].slice(7)));
  assert.ok(!`${text}${r.said}`.includes('BUCKET'));
  for (const wrong of ['MATCH_FULL_AT=20', 'ROOM_LIMITS={"a":"$(id)"}', 'ROOM_LIMITS={', 'MATCH_PROCS=2', 'DUEL_GUN=x', 'DUEL_GUN=']) {
    writeFileSync(join(dir, 'values'), `${wrong}\n`);
    assert.equal((await tool(['order', 'g1', 'limits', '--values', join(dir, 'values'), '--out', out])).code, 1, wrong);
  }
  for (const wrong of [['order', 'g1', 'reboot'], ['order', 'g1', 'run', 'main'], ['order', 'g1'], ['order', 'G1', 'restart'], ['order', 'g1', 'restart', '--hours', '9999']]) assert.equal((await tool([...wrong, '--out', out])).code, 2, wrong.join(' '));
  assert.equal(readFileSync(out, 'utf8'), text, 'and a wrong one is not written');
});

test('keys: a new operator, never over an old one', async () => {
  const dir = folder();
  const files = [join(dir, 'a/op.json'), join(dir, 'operator.txt')];
  const r = await tool(['keys', ...files]);
  assert.equal(r.code, 0, r.said);
  const k = JSON.parse(readFileSync(files[0], 'utf8'));
  assert.equal(statSync(files[0]).mode & 0o777, 0o600);
  const open_ = readFileSync(files[1], 'utf8');
  assert.ok(open_.includes(`\nseal ${k.seal.pub}\nsign ${k.sign.pub}\n`) && !open_.includes(k.seal.key) && !open_.includes(k.sign.key) && !r.said.includes(k.seal.key));
  assert.equal((await tool(['keys', ...files])).code, 1);
});

test('nobody plays: said by a file of its own as long as it is so, for whoever wants to switch the machine off', async () => {
  const h = await keeper();
  const idle = async () => {
    await h.k.once();
    return existsSync(join(h.dirs.box, 'idle'));
  };
  assert.equal(await idle(), false, 'eight players');
  h.said.is = { ...MATCH, procs: [proc({ rooms: 0, players: 0 })] };
  assert.equal(await idle(), true);
  h.said.is = { ...MATCH, procs: [proc({ rooms: 0, players: 0 }), proc({ rooms: 0, players: 0, outbox: 1 })] };
  assert.equal(await idle(), false, 'a result still waits for wa-api');
  h.said.is = { v: 1, load: { began: 1, at: 'solo 40', done: false, failed: '', lines: [] } };
  assert.equal(await idle(), false, 'the load test runs');
  h.said.is = null;
  h.pass(120000);
  assert.equal(await idle(), false, 'it only does not answer');
  // (a match server that an order has stopped is not there: a minute later that counts)
  h.k.url = await web(() => {});
  await new Promise((r) => servers.at(-1).close(r));
  assert.equal(await idle(), false);
  h.pass(61000);
  assert.equal(await idle(), true);
});

test('its own clock is in the state, and a machine without one says nothing of it', () => {
  assert.equal(level(state(), 'its clock'), '');
  assert.equal(level(state({}, [/$/, `ends ${AT + 4 * 3600}\n`]), 'its clock'), 'ok');
  assert.equal(level(state({}, [/$/, `ends ${AT + 1800}\n`]), 'its clock'), 'look');
});

test('mine: whether the private file here belongs to operator.txt; line: what the job has sealed', async () => {
  const dir = folder(), file = join(dir, 'k.json'), pub = join(dir, 'o.txt');
  const said = [];
  const does = (...a) => run([...a, '--keys', file], { say: (l) => said.push(l), note: (l) => said.push(l), out: (l) => said.push(l) });
  writeFileSync(file, JSON.stringify(OP));
  writeFileSync(pub, `seal ${OP.seal.pub}\nsign ${OP.sign.pub}\n`);
  assert.equal(await does('mine', '--operator', pub), 0);
  assert.match(said.pop(), new RegExp(`^MINE +${OP.seal.pub.slice(0, 8).replace(/[+/]/g, '\\$&')}: `));
  for (const wrong of [`seal ${newPair('seal').pub}\nsign ${OP.sign.pub}\n`, `seal ${OP.seal.pub}\nsign ${newPair('sign').pub}\n`, '']) {
    writeFileSync(pub, wrong);
    assert.equal(await does('mine', '--operator', pub), 1);
    assert.match(said.pop(), /is NOT the other half of operator\.txt/);
  }
  assert.equal(await does('line', seal(OP.seal.pub, 'the line of the job', 'HOUSE a1 203-0-113-7.sslip.io ready\n')), 0);
  assert.equal(said.pop(), 'HOUSE a1 203-0-113-7.sslip.io ready\n');
  assert.equal(await does('line'), 2);
});
