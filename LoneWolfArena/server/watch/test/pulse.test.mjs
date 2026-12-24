// tools/pulse.mjs: twelve lines from what GET /numbers says, with numbers made up here; and the program itself, asked
// against a small server on this machine.
import assert from 'node:assert/strict';
import { execFile } from 'node:child_process';
import http from 'node:http';
import { afterEach, describe, test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { clock } from '../../test/helpers.mjs';
import { numbersPage } from '../src/numbers.js';
import { pulse } from '../tools/pulse.mjs';
import { HOUR, MIN, accounts, at, dayOf, match, quiet, searches, world } from './helpers.mjs';

afterEach(() => clock.restore());

const NOW = at(28, '08:37');
const D = dayOf(at(27));
const night = (o = {}) => ({
  accounts: 5000, new: 300, players: 1000, after: 0, of1: 400, back1: 100, of3: 200, back3: 30, of7: 150, back7: 12, of14: 0, back14: 0, of30: 0, back30: 0,
  'matches.1': 1000, 'ended.1': 950, 'left.1': 40, 'void.1': 10, 'matches.2': 200, 'ended.2': 200, 'left.2': 0, 'void.2': 0, 'matches.3': 0, 'left.3': 0, 'void.3': 0, 'matches.4': 50, 'left.4': 0, 'void.4': 0,
  crashes: 12, crash_kinds: 5, downloads: 450, downloads_done: 400, 'visits.ig': 800, 'downloads.ig': 220, 'done.ig': 200, 'visits.direct': 90, 'downloads.direct': 60, 'done.direct': 50,
  rooms: 40, rooms_sum: 1200, rooms_back: 2, tickets: 5, messages: 9, 'searches.1': 400, 'given_up.1': 40, 'waited.1': 10, 'searches.4': 100, 'given_up.4': 60, 'waited.4': 55, ...o,
});
const check = (o = {}) => ({ state: 'ok', kind: '', at: NOW - MIN, since: 0, bad_since: 0, dark: 0, ms: null, n: {}, ...o });
const MARKS = { run: { at: NOW - 2 * MIN }, night: { first: D }, hello: 1, call: { status: 200 } };
const said = (o = {}) => ({
  ok: true, at: NOW, day: D + 1, nights: { [D]: night(), [D - 1]: night(), [D - 7]: night() }, marked: {}, checks: { api: check(), match: check() }, troubles: [], speeds: [],
  marks: MARKS, set: ['SITE_URL', 'MATCH', 'CALL_BOT', 'CALL_CHAT', 'OK_WORD'], ...o,
});
/** The line that begins with name, without the name. */
const line = (n, name) => pulse(n).find((l) => l.startsWith(name)).slice(16);

describe('twelve lines', () => {
  test('a whole day', () => {
    assert.deepEqual(pulse(said({ nights: { [D]: night({ players: 1234, 'done.ig': 210 }), [D - 1]: night({ players: 1200, new: 200, back1: 60 }), [D - 7]: night({ crashes: 40 }) } })), [
      'Sun 27 Dec 2026 against Sat 26 Dec and Sun 20 Dec. In brackets: how far chance alone moves it; a smaller change means nothing.',
      'players         1,234 | day before 1,200: +34 means nothing (99) | week before 1,000: +234 (95)',
      'new accounts    300 | day before 200: +100 (45) | week before 300: the same',
      'back next day   25.0 % (100 of 400) | day before 15.0: +10.0 (5.7) | week before 25.0: the same',
      'back after      3 days: 15.0 % of 200, 7 days: 8.0 % of 150, 14 days: nobody, 30 days: nobody',
      'matches         1,250 | day before 1,250: the same | week before 1,250: the same | solo 1,000, duo 200, squad 0, battle royale 50; not played to the end 4.0 %',
      'searches        20.0 % of 500 given up | day before 20.0: the same | week before 20.0: the same | the others waited 15 s',
      'crashes         1.0 for 100 players (12, 5 kinds) | day before 1.0: the same | week before 4.0: -3.0 (1.3)',
      'downloads       400 | day before 400: the same | week before 400: the same | from ig 210 of 800 visits, direct 50 of 90 visits',
      'rooms, tickets  40 rooms with an entry, 1,200 coins together, 2 given back | 5 new tickets, 9 messages',
      'RED NOW         nothing (2 checks, the last run 2 min ago)',
      'MISSING         nothing',
    ]);
  });
  test('twelve and no more, also before the first run and with nothing counted', () => {
    const empty = pulse(said({ nights: {}, checks: {}, marks: {}, set: [] }));
    assert.equal(empty.length, 12);
    assert.match(empty[1], /^players {9}not counted$/);
    assert.match(empty[10], /THE WATCH HAS NEVER RUN/);
    assert.match(empty[11], /not set: CALL_BOT, CALL_CHAT, OK_WORD, SITE_URL/);
    assert.ok(empty.every((l) => !/undefined|NaN|null|Infinity/.test(l)));
  });
  test('the first day has nothing to be measured against', () => {
    const n = said({ nights: { [D]: night({ of1: 0, back1: 0 }) } });
    assert.equal(line(n, 'players'), '1,000 | day before: not counted | week before: not counted');
    assert.equal(line(n, 'back next day'), 'nobody began the day before');
    assert.equal(line(n, 'MISSING'), 'nothing', 'before the first day nothing is missing');
  });
});

describe('from the watch to the lines', () => {
  test('what the page /numbers says after a night', () => quiet(async () => {
    const w = world();
    w.db.db.exec('DROP TABLE IF EXISTS search_slots');
    accounts(w, 8, { created: at(26, '20:00'), seen: at(26, '21:00') });
    accounts(w, 2, { created: at(26, '20:00'), seen: at(27, '21:00') });
    accounts(w, 3, { created: at(27, '20:00') });
    match(w, at(27, '21:00'));
    match(w, at(27, '21:05'), { mode: 2, reason: 1 });
    for (const t of [at(27, '18:00'), at(28, '00:00'), at(28, '00:35'), at(28, '08:35')]) { clock.set(t); await w.run(t); }
    const lines = pulse(await (await numbersPage(w.env, NOW)).json());
    assert.equal(lines.length, 12);
    assert.match(lines[0], /^Sun 27 Dec 2026 against Sat 26 Dec and Sun 20 Dec\./);
    assert.equal(lines[1], 'players         5 | day before: not counted | week before: not counted');
    assert.equal(lines[3], 'back next day   20.0 % (2 of 10) | day before: not counted | week before: not counted');
    assert.equal(lines[5], 'matches         2 | day before: not counted | week before: not counted | solo 1, duo 1, squad 0, battle royale 0; not played to the end 50.0 %');
    assert.match(lines[10], /^RED NOW {9}backup none for 2 min$/, 'this world has no weekly copy');
    assert.equal(lines[6], 'searches        not counted');
    assert.equal(lines[11], 'MISSING         searches: nobody counts them yet; not set: CALL_BOT, CALL_CHAT, OK_WORD');
  }));
  test('a night on which the searches are counted and there was none', () => quiet(async () => {
    const w = world();
    searches(w);
    for (const t of [at(27, '18:00'), at(28, '00:00'), at(28, '00:35'), at(28, '08:35')]) { clock.set(t); await w.run(t); }
    const lines = pulse(await (await numbersPage(w.env, NOW)).json());
    assert.equal(lines[6], 'searches        nobody searched');
    assert.equal(lines[11], 'MISSING         not set: CALL_BOT, CALL_CHAT, OK_WORD');
  }));
});

describe('what chance alone does', () => {
  const verdict = (now, was) => /day before [\d,.]+: (.*?) \|/.exec(line(said({ nights: { [D]: night(now), [D - 1]: night(was) } }), 'players'))[1];
  test('a count: twice the root of both together', () => {
    assert.equal(verdict({ players: 50 }, { players: 50 }), 'the same');
    assert.equal(verdict({ players: 60 }, { players: 40 }), '+20 means nothing (20)');
    assert.equal(verdict({ players: 61 }, { players: 39 }), '+22 (20)');
    assert.equal(verdict({ players: 39 }, { players: 61 }), '-22 (20)');
    assert.equal(verdict({ players: 5000 }, { players: 5250 }), '-250 (202)');
    assert.equal(verdict({ players: 0 }, { players: 0 }), 'the same');
    assert.equal(verdict({ players: 0 }, { players: 3 }), '-3 means nothing (3)');
  });
  test('a share: the few who began that day decide how much it means', () => {
    const back = (now, was) => /day before [\d.]+: (.*?) \|/.exec(line(said({ nights: { [D]: night(now), [D - 1]: night(was) } }), 'back next day'))[1];
    assert.equal(back({ of1: 40, back1: 12 }, { of1: 40, back1: 8 }), '+10.0 means nothing (19.4)');
    assert.equal(back({ of1: 1250, back1: 375 }, { of1: 1250, back1: 312 }), '+5.0 (3.6)');
  });
  test('two made-up days of the same game differ by more than that in 1 of 20 cases', () => {
    // (a day's count as chance makes it: 4,000 who may come, each with a chance of 1 in 10)
    let seed = 7;
    const dice = () => { seed = (seed * 16807) % 2147483647; return seed / 2147483647; };
    const day = () => { let c = 0; for (let i = 0; i < 4000; i++) if (dice() < 0.1) c++; return c; };
    let far = 0;
    for (let i = 0; i < 400; i++) if (!/means nothing|the same/.test(verdict({ players: day() }, { players: day() }))) far++;
    assert.ok(far >= 4 && far <= 32, `${far} of 400`);
  });
});

describe('what is red and what is missing', () => {
  test('troubles now and since yesterday, and the watch itself when it stands still', () => {
    const n = said({
      checks: { api: check(), match: check({ state: 'bad', kind: 'down', bad_since: NOW - 3 * HOUR }), payments: check({ state: 'bad', kind: 'stuck', bad_since: NOW - 10 * MIN }), relay: check({ state: 'unknown', dark: NOW - HOUR }) },
      troubles: [
        { id: 'match', kind: 'down', since: NOW - 3 * HOUR, told: NOW - 2.9 * HOUR, heard: 1, over: 0 }, { id: 'payments', kind: 'stuck', since: NOW - 10 * MIN, told: 0, heard: 0, over: 0 },
        { id: 'site', kind: 'slow', since: NOW - 6 * HOUR, told: 0, heard: 0, over: NOW - 5.5 * HOUR }, { id: 'pay', kind: 'down', since: NOW - 60 * HOUR, told: 0, heard: 0, over: NOW - 50 * HOUR }],
    });
    assert.equal(line(n, 'RED NOW'), 'match down for 3 h (the owner knows), payments stuck for 10 min; over since yesterday: site slow (30 min)');
    assert.equal(line(n, 'MISSING'), 'the watch cannot see: relay');
    assert.match(line(said({ marks: { ...MARKS, run: { at: NOW - 13 * MIN } } }), 'RED NOW'), /^THE WATCH ITSELF STANDS STILL for 13 min$/);
  });
  test('a bot that does not reach the owner', () => {
    const red = (o, set) => line(said({ marks: { ...MARKS, ...o }, ...(set && { set }) }), 'RED NOW');
    assert.match(red({}), /^nothing/);
    assert.equal(red({ call: { status: 403 } }), 'THE OWNER IS NOT REACHED: the bot’s last message was not taken (403)');
    assert.equal(red({ hello: undefined, call: { status: 0 } }), 'THE OWNER IS NOT REACHED: the bot’s last message was not taken (no answer)');
    assert.equal(red({ hello: undefined, call: undefined }), 'THE OWNER IS NOT REACHED: the bot never wrote a word: CALL_BOT or CALL_CHAT is not whole');
    assert.match(red({ hello: undefined, call: undefined }, ['CALL_BOT', 'OK_WORD']), /^nothing/, 'no bot at all: that is in the line MISSING');
  });
  test('numbers that are gone, late, not counted yet; days that nobody counted; settings that are not there', () => {
    const gone = Object.fromEntries(Object.keys(night()).filter((k) => /^(?:players|after|back\d+)$/.test(k)).map((k) => [k, null]));
    const { 'searches.1': a, 'given_up.1': b, 'waited.1': c, 'searches.4': d, 'given_up.4': e, 'waited.4': f, ...rest } = night(gone);
    const n = said({
      nights: { [D]: rest, [D - 1]: night(), [D - 3]: night() }, marked: { [D]: Object.fromEntries(Object.keys(gone).map((k) => [k, 'missing'])) },
      marks: { run: { at: NOW - 2 * MIN }, night: { first: D - 3 } }, set: ['SITE_URL', 'OK_WORD'],
    });
    assert.equal(line(n, 'players'), 'not counted');
    assert.equal(line(n, 'back after'), '3 days: not counted, 7 days: not counted, 14 days: not counted, 30 days: not counted');
    assert.equal(line(n, 'crashes'), 'not counted', 'for so many players nobody knows');
    assert.equal(line(n, 'MISSING'), 'cannot be counted any more: players, after, back1, back3, back7, back14, back30; searches: nobody counts them yet; who came back on Fri 25 Dec; not set: CALL_BOT, CALL_CHAT');
    const silent = said({ nights: { [D]: { ...rest, players: 1, searches: null, given_up: null, waited: null } }, marked: { [D]: { searches: 'missing', given_up: 'missing', waited: 'missing' } } });
    assert.equal(line(silent, 'MISSING'), 'cannot be counted any more: searches, given_up, waited', 'somebody counts them, but did not answer');
    const late = said({ marked: { [D]: { players: 'late', back1: 'late' } }, day: D + 2 });
    assert.equal(line(late, 'MISSING'), 'Mon 28 Dec is not counted; counted late, a little too high: players, back1');
  });
  test('of many sources the five with most visits by name', () => {
    const many = Object.fromEntries(Array.from({ length: 8 }, (_, i) => [[`visits.yt${i}`, 100 - i], [`done.yt${i}`, 1]]).flat());
    const { 'visits.ig': a, 'visits.direct': b, ...rest } = night(many);
    assert.match(line(said({ nights: { [D]: rest } }), 'downloads'), /from yt0 1 of 100 visits, yt1 1 of 99 visits, yt2 1 of 98 visits, yt3 1 of 97 visits, yt4 1 of 96 visits, others 3 of 282 visits$/);
  });
});

describe('the program', () => {
  const KEY = 'made-up-key-of-a-test-'.padEnd(40, '0');
  const TOOL = fileURLToPath(new URL('../tools/pulse.mjs', import.meta.url));
  const start = (env) => new Promise((done) => {
    execFile(process.execPath, [TOOL], { env: { PATH: process.env.PATH, ...env } }, (e, out, err) => done({ code: e?.code ?? 0, out, err }));
  });
  test('asks with its key in the header and prints the lines; says in one line why it could not', async () => {
    const server = http.createServer((req, res) => {
      const right = req.url === '/numbers' && req.headers['x-watch-key'] === KEY;
      res.writeHead(right ? 200 : 404, { 'content-type': 'application/json' }).end(right ? JSON.stringify(said()) : 'Not found\n');
    });
    await new Promise((go) => { server.listen(0, '127.0.0.1', go); });
    const url = `http://127.0.0.1:${server.address().port}`;
    try {
      const good = await start({ WATCH_URL: url, WATCH_KEY: KEY });
      assert.deepEqual([good.code, good.err, good.out.trim().split('\n').length], [0, '', 12]);
      const other = await start({ WATCH_URL: url, WATCH_KEY: `${KEY}1` });
      assert.deepEqual([other.code, other.out, other.err], [1, '', 'pulse: 404: another key than the watch has, or none is set there\n']);
      for (const [env, why] of [[{ WATCH_URL: url }, /WATCH_KEY is not set/], [{ WATCH_KEY: KEY }, /WATCH_URL has to be/], [{ WATCH_URL: 'http://watch.example', WATCH_KEY: KEY }, /https/]]) {
        const r = await start(env);
        assert.equal(r.code, 1);
        assert.match(r.err, why);
        assert.ok(!r.err.includes(KEY));
      }
    } finally {
      server.close();
    }
  });
});
