// The call: when the owner is told, what the message says, the quiet hours, the bot, and the sentences.
import assert from 'node:assert/strict';
import { afterEach, describe, test } from 'node:test';
import { clock } from '../../test/helpers.mjs';
import { CHECKS } from '../src/checks/all.js';
import { holds, isNight } from '../src/call.js';
import { AGENT } from '../src/say.js';
import { Words, english, fill } from '../src/words.js';
import { list, load } from '../tools/words.mjs';
import { MIN, accounts, at, insertRow, json, match, quiet, rowsOf, world } from './helpers.mjs';

const NOW = at(27, '19:05');
afterEach(() => clock.restore());
const KEY = `${'1'.repeat(9)}:${'x'.repeat(35)}`;                       // (made up)
const URL = `https://api.telegram.org/bot${KEY}/sendMessage`;
const gone = () => { throw new TypeError('no answer'); };

/** A world with a bot that takes every message; w.told: the texts of the last runs, a silent one with "(silent) " before it. */
function called(set = {}) {
  const w = world({ CALL_BOT: KEY, CALL_CHAT: '4242', ...set });
  w.told = [];
  w.answers[URL] = (init) => {
    const m = JSON.parse(init.body);
    assert.equal(m.chat_id, '4242');
    w.told.push((m.disable_notification ? '(silent) ' : '') + m.text);
    return json(200, { ok: true });
  };
  w.own.db.exec("INSERT INTO marks (k, v, at) VALUES ('hello', '1', 0)");
  /** Runs from now on, every five minutes, for so many minutes: what was told. */
  w.go = async (from, minutes, ...ids) => {
    w.told.length = 0;
    for (let m = 0; m <= minutes; m += 5) await quiet(() => w.run(from + m * MIN, ...ids));
    return [...w.told];
  };
  return w;
}

describe('when the owner is told', () => {
  test('of what is bad twice in a row: once, and once when it is over', async () => {
    const w = called();
    w.answers.RELAY = gone;
    assert.deepEqual(await w.go(NOW, 0, 'relay'), [], 'one bad look is not told');
    assert.deepEqual(await w.go(NOW + 5 * MIN, 0, 'relay'), [
      'BAD: The relay does not answer.\nSince 19:05 (5 minutes).\nFriends, chat and rooms with friends do not work.\nNOW: Nothing: the agent is on it.']);
    assert.deepEqual(await w.go(NOW + 10 * MIN, 60, 'relay'), [], 'and not again');
    delete w.answers.RELAY;
    assert.deepEqual(await w.go(NOW + 75 * MIN, 0, 'relay'), [], 'one good look is not told either');
    assert.deepEqual(await w.go(NOW + 80 * MIN, 0, 'relay'), ['(silent) WELL AGAIN: The relay answers again.\nIt took 80 minutes.']);
    assert.deepEqual(await w.go(NOW + 85 * MIN, 60, 'relay'), []);
  });
  test('once also when a run begins twice', async () => {
    const w = called();
    w.answers.RELAY = gone;
    for (const m of [0, 5, 10]) await quiet(() => Promise.all([w.run(NOW + m * MIN, 'relay'), w.run(NOW + m * MIN, 'relay')]));
    assert.equal(w.told.length, 1);
    delete w.answers.RELAY;
    assert.equal((await w.go(NOW + 15 * MIN, 30, 'relay')).length, 1, 'and once that it is over');
    assert.deepEqual(rowsOf(w.own, 'SELECT id, kind FROM troubles'), [{ id: 'relay', kind: 'down' }]);
  });
  test('one bad look now and then is never told', async () => {
    const w = called();
    let n = 0;
    const real = world();
    w.answers.RELAY = (req) => (Math.floor(n++ / 2) % 2 ? gone() : real.env.RELAY.fetch(req));
    assert.deepEqual(await w.go(NOW, 120, 'relay'), []);
  });
  test('again after six hours while it goes on, not sooner', async () => {
    const w = called();
    w.answers.PAY = gone;
    const first = await w.go(NOW, 6 * 60, 'pay');
    assert.equal(first.length, 1);
    const [again] = await w.go(NOW + 365 * MIN, 0, 'pay');
    assert.match(again, /^BAD: The pay page does not answer\.\nSince 27\.12\. 19:05 \(6 hours\)\./, 'at 01:10 of the next day');
  });
  test('one that was over and comes back: known already, for six hours', async () => {
    const w = called();
    const [created, asked] = [at(27, '05:00'), at(27, '06:00')];
    insertRow(w.db, 'pay_orders', { oid: 'WA1', pid: 'p', pack: 'p10', coins: 10, inr: '10.00', vkey: 'v', url: 'u', state: 'pending', created, expires: created, next_check: asked });
    const next = (t) => w.db.db.prepare('UPDATE pay_orders SET next_check = ?').run(t);
    assert.equal((await w.go(at(27, '08:00'), 60, 'payments')).length, 1);
    next(at(27, '20:00'));
    assert.equal((await w.go(at(27, '09:05'), 5, 'payments')).length, 1);
    next(asked);
    assert.deepEqual(await w.go(at(27, '09:15'), 285, 'payments'), []);
    assert.equal((await w.go(at(27, '14:05'), 0, 'payments')).length, 1, 'six hours after the first');
  });
  test('but an important one that comes back is a new one once it has lasted twenty minutes', async () => {
    const w = called();
    w.answers.PAY = gone;
    assert.equal((await w.go(NOW, 5, 'pay')).length, 1);
    delete w.answers.PAY;
    assert.match((await w.go(NOW + 10 * MIN, 5, 'pay')).join(), /^\(silent\) WELL AGAIN/);
    w.answers.PAY = gone;
    assert.deepEqual(await w.go(NOW + 60 * MIN, 15, 'pay'), [], 'the last word was that all is well: it may be a stumble');
    assert.deepEqual(await w.go(NOW + 80 * MIN, 5 * 60, 'pay'), ['BAD: The pay page does not answer.\nSince 20:05 (20 minutes).\nCoins that are paid for come late: the payment company cannot tell us of a payment.\nNOW: Nothing: the agent is on it.']);
  });
  test('what comes and goes every ten minutes is told once in six hours, important or not', async () => {
    const w = called();
    const told = [];
    for (let m = 0; m < 12 * 60; m += 20) {
      w.answers.PAY = gone;
      told.push(...await w.go(NOW + m * MIN, 5, 'pay'));
      delete w.answers.PAY;
      told.push(...await w.go(NOW + (m + 10) * MIN, 5, 'pay'));
    }
    assert.deepEqual(told.map((t) => t.split(':')[0]), ['BAD', '(silent) WELL AGAIN', 'BAD', '(silent) WELL AGAIN']);
  });
  test('the places for players are used up, there are a few more, and they are used up again: each time it is told', async () => {
    const w = called();
    const more = (n) => accounts(w, n, { created: NOW });
    const go = async (m, minutes) => {
      clock.set(NOW + m * MIN);                                        // (the accounts server keeps its settings for a moment)
      return (await w.go(NOW + m * MIN, minutes, 'accounts')).map((t) => t.split('\n')[0]);
    };
    const full = (n) => [`BAD: No new player can come in: all ${n} accounts are taken.`];
    w.set('max_accounts', 10);
    more(10);
    assert.deepEqual(await go(0, 30), full(10));
    w.set('max_accounts', 12);
    assert.deepEqual(await go(60, 30), ['BAD: 10 of 12 accounts are taken.']);
    more(2);
    assert.deepEqual(await go(120, 15), []);
    assert.deepEqual(await go(140, 60), full(12), 'before it was only near: the owner made room, and it is gone');
    w.set('max_accounts', 40);
    assert.deepEqual(await go(240, 30), ['(silent) WELL AGAIN: There is room for new players again.']);
    more(28);
    assert.deepEqual(await go(300, 60), full(40));
  });
  test('a slow trouble more rarely than every six hours', async () => {
    const w = called();
    w.db.db.exec("INSERT INTO withdrawals (wid, pid, upi, amount, state, created) VALUES ('W1', 'p', 'u', 100, 'requested', 1)");
    const told = await w.go(at(27, '08:00'), 24 * 60, 'withdrawals');
    assert.equal(told.length, 2, 'at 08:05 and at 20:05');
  });
  test('when it goes on in another way, that is told, and one line at the end', async () => {
    const w = called();
    const real = world();
    w.answers.RELAY = (req) => { w.time += 5000; return real.env.RELAY.fetch(req); };
    assert.match((await w.go(NOW, 5, 'relay'))[0], /^BAD: The relay takes 5 seconds/);
    w.answers.RELAY = gone;
    assert.match((await w.go(NOW + 10 * MIN, 5, 'relay')).join('\n'), /^BAD: The relay does not answer\.\nSince 19:15/);
    w.answers.RELAY = (req) => { w.time += 5000; return real.env.RELAY.fetch(req); };
    assert.deepEqual(await w.go(NOW + 20 * MIN, 5, 'relay'), [], 'slow again: known');
    delete w.answers.RELAY;
    assert.equal((await w.go(NOW + 30 * MIN, 30, 'relay')).length, 1);
    assert.deepEqual(rowsOf(w.own, 'SELECT kind, heard, over > 0 AS over FROM troubles'), [{ kind: 'slow', heard: 0, over: 1 }, { kind: 'down', heard: 0, over: 1 }, { kind: 'slow', heard: 0, over: 1 }]);
  });
  test('only the cause, not what falls with it', async () => {
    const w = called();
    w.answers.API = gone;
    assert.deepEqual((await w.go(NOW, 30, 'api', 'login', 'rooms', 'payments')).map((t) => t.split('\n')[0]), ['BAD: The accounts server does not answer.']);
    const real = world();
    w.answers.API = (req) => (req.url.endsWith('/v1/me') ? gone() : real.env.API.fetch(req));
    assert.deepEqual((await w.go(NOW + 35 * MIN, 5, 'api', 'login')).map((t) => t.split('\n')[0]), ['BAD: Players cannot log in.', '(silent) WELL AGAIN: The accounts server answers again.']);
    // (slow is no cause of a login that fails)
    const v = called();
    v.answers.API = (req) => { if (req.url.endsWith('/v1/me')) gone(); v.time += 4000; return real.env.API.fetch(req); };
    assert.equal((await v.go(NOW, 5, 'api', 'login')).length, 2);
  });
  test('"cannot tell" is not told and ends nothing', async () => {
    const w = called();
    w.db.db.exec("INSERT INTO challenges (tid, host, host_name, name, code, fee, size, total, state, created, deadline) VALUES ('t', 'h', 'H', 'N', '1', 10, 1, 2, 'open', 1, 2)");
    assert.equal((await w.go(NOW, 5, 'rooms')).length, 1);
    w.db.broken = new Error('D1_ERROR');
    assert.deepEqual(await w.go(NOW + 10 * MIN, 60, 'rooms'), []);
    w.db.broken = null;
    assert.deepEqual(await w.go(NOW + 75 * MIN, 5, 'rooms'), []);
    w.db.db.exec("UPDATE challenges SET state = 'refunded'");
    assert.equal((await w.go(NOW + 85 * MIN, 5, 'rooms')).length, 1);
  });
  test('what the owner closed, or what is not there any more, is not said to be well', async () => {
    const well = 'https://match.example/house/well';
    const file = 'https://play.example/get';
    for (const [id, breaks, ends] of [
      ['machine', (w) => { w.answers[well] = gone; }, (w) => { w.env.MATCH_NODE_URL = undefined; }],
      ['match', (w) => { w.answers.MATCH = gone; w.env.MATCH_NODE_URL = undefined; }, (w) => w.set('maintenance', 'Back at 9')],
      ['file', (w) => { w.answers[file] = gone; }, (w) => { w.answers[file] = () => new Response('', { status: 302, headers: { location: '/' } }); }],
      ['accounts', (w) => { w.set('max_accounts', 3); accounts(w, 3, { created: NOW }); }, (w) => w.set('max_accounts', 0)],
      ['matchfull', (w) => { w.set('match_cf_day', 3); for (let i = 0; i < 3; i++) match(w, NOW - 5 * MIN); }, (w) => w.set('match_cf_day', 0)],
    ]) {
      const w = called({ MATCH_NODE_URL: 'https://match.example' });
      const go = (m, minutes) => { clock.set(NOW + m * MIN); return w.go(NOW + m * MIN, minutes, id); };
      breaks(w);
      assert.equal((await go(0, 20)).length, 1, id);
      ends(w);
      assert.deepEqual(await go(25, 60), [], id);
      assert.deepEqual([w.row(id).state, rowsOf(w.own, 'SELECT heard, over > 0 AS over FROM troubles')], ['off', [{ heard: 0, over: 1 }]], id);
    }
  });
  test('at most four messages at once, the most important first', async () => {
    const w = called();
    for (const name of ['API', 'RELAY', 'PAY', 'MATCH', 'https://play.example/']) w.answers[name] = gone;
    const ids = ['api', 'login', 'match', 'relay', 'pay', 'site'];
    assert.deepEqual((await w.go(NOW, 5, ...ids)).map((t) => t.split('\n')[0]), [
      'BAD: The accounts server does not answer.', 'BAD: The match server does not answer.', 'BAD: The relay does not answer.', 'BAD: The pay page does not answer.']);
    assert.deepEqual((await w.go(NOW + 10 * MIN, 0, ...ids)).map((t) => t.split('\n')[0]), ['BAD: The website does not open.']);
  });
});

describe('the quiet hours', () => {
  test('from 00:30 to 07:30 in India', () => {
    assert.deepEqual(['00:29', '00:30', '03:00', '07:29', '07:30', '12:00', '23:59'].map((t) => isNight(at(28, t))), [false, true, true, true, false, false, false]);
  });
  test('what can wait is told at 07:30 if it is still wrong then, and not at all if it is over', async () => {
    const w = called();
    w.answers.RELAY = gone;
    w.answers['https://play.example/'] = gone;
    assert.deepEqual(await w.go(at(28, '00:30'), 3 * 60, 'relay', 'site'), []);
    delete w.answers.RELAY;
    assert.deepEqual(await w.go(at(28, '03:35'), 230, 'relay', 'site'), []);
    const [m, ...more] = await w.go(at(28, '07:30'), 0, 'relay', 'site');
    assert.match(m, /^BAD: The website does not open\.\nSince 00:30 \(7 hours\)\./);
    assert.deepEqual(more, []);
  });
  test('what was told before is said to be over in the morning; if it came back, it is not', async () => {
    const w = called();
    w.answers.RELAY = gone;
    w.answers['https://play.example/'] = gone;
    assert.equal((await w.go(at(28, '00:15'), 10, 'relay', 'site')).length, 2);
    delete w.answers.RELAY;
    delete w.answers['https://play.example/'];
    assert.deepEqual(await w.go(at(28, '00:30'), 60, 'relay', 'site'), []);
    w.answers['https://play.example/'] = gone;
    assert.deepEqual(await w.go(at(28, '01:35'), 6 * 60 - 10, 'relay', 'site'), []);
    const morning = await w.go(at(28, '07:30'), 10, 'relay', 'site');
    assert.deepEqual(morning.map((t) => t.split('\n')[0]), ['BAD: The website does not open.', '(silent) WELL AGAIN: The relay answers again.']);
  });
  test('money, login and the match server are told at night too', async () => {
    for (const id of ['api', 'login', 'match', 'ledger', 'coins', 'payments', 'rooms', 'pay']) assert.equal(CHECKS.find((c) => c.id === id).night, true, id);
    for (const id of ['relay', 'site', 'file', 'withdrawals', 'crashes', 'tickets', 'backup', 'domain', 'requests', 'searches', 'matchlate']) assert.ok(!CHECKS.find((c) => c.id === id).night, id);
    assert.ok(holds(CHECKS.find((c) => c.id === 'accounts').night, 'full') && !holds(CHECKS.find((c) => c.id === 'accounts').night, 'near'));
    const w = called();
    w.answers.MATCH = gone;
    assert.match((await w.go(at(28, '02:00'), 5, 'match'))[0], /^BAD: The match server does not answer/);
    delete w.answers.MATCH;
    assert.match((await w.go(at(28, '02:10'), 5, 'match'))[0], /^\(silent\) WELL AGAIN/);
  });
});

describe('the bot', () => {
  test('without its key or the chat nothing is sent, and everything else is the same', async () => {
    for (const set of [{ CALL_BOT: undefined }, { CALL_CHAT: undefined }, { CALL_BOT: 'no key' }, { CALL_CHAT: 'me' }]) {
      const w = called(set);
      w.answers.RELAY = gone;
      assert.deepEqual(await w.go(NOW, 30, 'relay'), []);
      assert.ok(w.sent.every((s) => !s.url.includes('telegram')));
      assert.deepEqual(rowsOf(w.own, 'SELECT id, kind, told, heard, over FROM troubles'), [{ id: 'relay', kind: 'down', told: 0, heard: 0, over: 0 }]);
      Object.assign(w.env, { CALL_BOT: KEY, CALL_CHAT: '4242' });
      assert.equal((await w.go(NOW + 35 * MIN, 0, 'relay')).length, 1, 'told as soon as there is a bot');
    }
  });
  test('says once that it is there', async () => {
    const w = called();
    w.own.db.exec('DELETE FROM marks');
    const [hello, ...more] = await w.go(NOW, 20, 'relay');
    assert.match(hello, /^The watch is awake/);
    assert.deepEqual(more, []);
  });
  test('a message that was not taken is sent by the next run; the log never shows the key', async () => {
    const w = called();
    const taken = w.answers[URL];
    w.answers.RELAY = gone;
    w.answers.PAY = gone;
    w.answers[URL] = () => json(429, { ok: false, parameters: { retry_after: 5 } });
    await quiet(async (log) => {
      for (const m of [0, 5, 10]) await w.run(NOW + m * MIN, 'relay', 'pay');
      w.answers[URL] = gone;
      await w.run(NOW + 15 * MIN, 'relay', 'pay');
      assert.equal(log.length, 3, 'one try a run: where one message is not taken, the next one is not either');
      assert.ok(log.every((l) => l.includes('did not take a message') && !l.includes(KEY)), log.join('\n'));
    });
    assert.equal(rowsOf(w.own, "SELECT v FROM marks WHERE k = 'call'")[0].v, '{"status":0}');
    w.answers[URL] = taken;
    assert.equal((await w.go(NOW + 20 * MIN, 0, 'relay', 'pay')).length, 2);
    assert.equal(rowsOf(w.own, "SELECT v FROM marks WHERE k = 'call'")[0].v, '{"status":200}');
  });
  test('nothing about a person: a message has totals and our own words only', async () => {
    const w = called();
    w.db.db.exec(`INSERT INTO accounts (id, pk, name, ver, coins, created, seen) VALUES ('${'ab'.repeat(16)}', 'k', 'Secret Name', '1', 987654, 1, 1)`);
    w.db.db.exec("INSERT INTO withdrawals (wid, pid, upi, amount, state, created) VALUES ('W987', 'p', 'someone', 555, 'requested', 1)");
    const told = (await w.go(NOW, 10, 'ledger', 'withdrawals')).join('\n');
    assert.match(told, /^BAD: The players hold more coins/);
    assert.match(told, /1 withdrawals wait/);
    assert.doesNotMatch(told, /987|555|Secret|someone|abab/);
  });
});

describe('the sentences', () => {
  test('numbers as they are written in India, times by its clock', () => {
    assert.equal(fill('{n} of {cap}, {pct} %, {x}', { n: 80000, cap: 100000, pct: 3.3 }), '80,000 of 1,00,000, 3.3 %, ?');
    assert.equal(fill('{n}', { n: 12345678 }), '1,23,45,678');
    const w = new Words(CHECKS);
    assert.deepEqual([1, 5, 89, 90, 60 * 24, 60 * 35.4, 60 * 36, 60 * 24 * 9].map((m) => w.long(m * MIN)), ['1 minutes', '5 minutes', '89 minutes', '2 hours', '24 hours', '35 hours', '2 days', '9 days']);
    assert.deepEqual([w.when(at(27, '19:05'), NOW), w.when(at(26, '23:59'), NOW), w.when(at(27, '00:00'), NOW)], ['19:05', '26.12. 23:59', '00:00']);
  });
  test('in the owner’s language where there is a sentence, else in English', async () => {
    const w = called();
    const add = w.own.db.prepare('INSERT INTO words (k, v) VALUES (?, ?)');
    for (const [k, v] of [['relay.down.what', 'Le relais dort.'], ['agent', 'Rien.'], ['call.bad', '{what} / {when} / {long} / {how} / {now}'], ['call.minutes', '{n} min']]) add.run(k, v);
    w.answers.RELAY = gone;
    assert.deepEqual(await w.go(NOW, 5, 'relay'), ['Le relais dort. / 19:05 / 5 min / Friends, chat and rooms with friends do not work. / Rien.']);
  });
  test('every sentence is short, plain, and says what to do', () => {
    for (const [k, v] of english(CHECKS)) {
      assert.ok(v.length > 0 && v.length <= 190, k);
      assert.doesNotMatch(v, /https?:|@|undefined/, k);
      if (k.endsWith('.now') && v !== AGENT) assert.match(v, /^(?:Nothing|In the |Pay out no|Where you )/, k);
    }
  });
  test('the tool makes the rows of another language, and says what is not right', () => {
    const all = list();
    assert.deepEqual(load(all), { sql: load(all).sql, wrong: [], missing: [] });
    const w = world();
    w.own.db.exec(load(all).sql);
    assert.deepEqual(new Map(rowsOf(w.own, 'SELECT k, v FROM words').map((r) => [r.k, r.v])), english(CHECKS), 'every line comes through whole');
    const { wrong, missing, sql } = load("# a remark\nrelay.down.what = It's down\nrelay.down.wat = x\nrelay.down.what = y\nrelay.slow.what = {s} {n}\nnonsense\n");
    assert.deepEqual(wrong, ['line 3: there is no sentence relay.down.wat', 'line 4: relay.down.what is there twice', 'line 5: relay.slow.what has no number {n}', 'line 6: not "name = text"']);
    assert.equal(sql, '');
    assert.ok(missing.includes('relay.over'));
    assert.equal(load("relay.over = It's well\\nagain").sql, "DELETE FROM words;\nINSERT INTO words (k, v) VALUES ('relay.over', 'It''s well' || char(10) || 'again');\n");
  });
});
