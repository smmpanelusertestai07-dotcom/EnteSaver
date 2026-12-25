// SUPPORT in the panel (README.txt SUPPORT; admin/src/support.js, home.js, users.js remove): the
// lists of tickets; one ticket with its talk, its player and what it is about; ANSWER and CLOSE, each
// one line of the audit log without the words, never sent twice and never over what another admin or
// the player wrote meanwhile; HOME's line; a player's tickets go with his account.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { after, before, describe, test } from 'node:test';
import { AUTO_CLOSE_D, KEEP_D, SUPPORT_TABLES, TOPICS, cleanWords, sweepSupport } from '../../src/support.js';
import {
  MIN, Player, T0, audit, buyCoins, challenge, clock, fakePay, get, give, hello, makeKeys, players, post, q, q1, setCfg, startWith, wallet,
} from '../../test/helpers.mjs';
import { ANSWER_MAX, OTHERS_SHOWN, READY, TALK_SHOWN } from '../src/support.js';
import { Browser, adminEnv, loggedIn, logRows, newOp } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(60);
});
after(() => clock.restore());

const HOUR = 60 * MIN;
const DAY = 24 * HOUR;

const fresh = (cfg = {}) => {
  clock.set(T0);
  return adminEnv({}, { signup_bonus: 0, withdraw_min_bought: 0, support: true, ...cfg });
};
const WORDS = 'My coins are not there yet.';
const write = async (env, p, o = {}) => {
  const r = await post(env, p, '/v1/support/send', { topic: 'payment', words: WORDS, ver: 40, device: 'Test phone', ...o });
  assert.equal(r.status, 200, JSON.stringify(r.body));
  return r.body.id;
};
const tickets = (env) => q(env, 'SELECT id, pid FROM support_tickets ORDER BY id').map((t) => [t.id, t.pid]);
const talks = (env) => q(env, 'SELECT DISTINCT ticket FROM support_msgs ORDER BY ticket').map((m) => m.ticket);
const row = (env, id) => q1(env, 'SELECT * FROM support_tickets WHERE id = ?', id);
const mine = async (env, p) => (await get(env, p, '/v1/support')).body.tickets;
const unread = async (env, p) => (await get(env, p, '/v1/lobby')).body.support.unread;
const said = (r) => [r.status, r.body.err ?? 'ok'];
const count = (env, t) => q1(env, `SELECT COUNT(*) AS n FROM ${t}`).n;
// the page's own steps: open a ticket, then answer or close what it showed
const open = async (b, id) => {
  const r = await b.get('ticket', { id });
  assert.equal(r.status, 200, JSON.stringify(r.body));
  return r.body;
};
const reply = (b, id, seen, o = {}) => b.post('support/answer', { id, seen, text: 'We are looking into it.', close: false, op: newOp(), ...o });
const shut = (b, id, seen, o = {}) => b.post('support/close', { id, seen, op: newOp(), ...o });

// A ticket straight into the tables (for the lists and what only time makes).
function addTicket(env, pid, o = {}) {
  const at = o.at ?? Date.now();
  const id = Number(env.DB.db
    .prepare('INSERT INTO support_tickets (pid, topic, ref, state, at, upd, since, unread, ver, device, closed_by) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)')
    .run(pid, o.topic ?? 'bug', o.ref ?? '', o.state ?? 'open', at, at, at, o.unread ?? 0, 40, 'Test phone', o.closed_by ?? '').lastInsertRowid);
  const say = env.DB.db.prepare('INSERT INTO support_msgs (ticket, who, admin, at, words) VALUES (?, ?, ?, ?, ?)');
  say.run(id, 'me', '', at, o.words ?? `Words of ticket ${id}`);
  if (o.state && o.state !== 'open') say.run(id, 'team', 'owner', at, `The answer in ticket ${id}`);
  return id;
}

test('every call needs a login, the two changes also the header of the page', async () => {
  const env = fresh();
  const [p] = await players(env, 1);
  const id = await write(env, p);
  const b = new Browser(env);
  const calls = [
    ['GET', 'support'], ['GET', `ticket?id=${id}`], ['POST', 'support/answer', { id, seen: 1, text: 'x', close: false, op: newOp() }], ['POST', 'support/close', { id, seen: 1, op: newOp() }],
  ];
  for (const [m, name, body] of calls) assert.deepEqual(said(await b.api(m, name, body)), [401, 'auth'], name);
  const o = await loggedIn(env);
  for (const [m, name, body] of calls.slice(2)) assert.equal((await o.api(m, name, body, { drop: ['x-wa-admin'] })).status, 403, name);
  assert.deepEqual([row(env, id).state, count(env, 'support_msgs'), logRows(env, 'support_answer').length], ['open', 1, 0]);
});

test('before migration 0022: the page says it is not set up, HOME says nothing, a change finds no ticket', async () => {
  const env = fresh({ support: false });
  for (const t of SUPPORT_TABLES) env.DB.db.exec(`DROP TABLE ${t}`);
  const b = await loggedIn(env);
  assert.deepEqual((await b.get('support')).body, { ok: true, off: true });
  assert.deepEqual((await b.get('ticket', { id: 1 })).body, { ok: true, off: true });
  const home = await b.get('home');
  assert.deepEqual([home.status, home.body.support], [200, null]);
  assert.deepEqual(said(await reply(b, 1, 1)), [404, 'none']);
  assert.deepEqual(said(await shut(b, 1, 1)), [404, 'none']);
});

describe('the lists', () => {
  test('WAITING: the one who waits longest first, also after a second message; ANSWERED and CLOSED: the newest first; how many there are', async () => {
    const env = fresh();
    const [a, c, d] = await players(env, 3);
    const first = await write(env, a, { topic: 'bug', words: 'The first one who wrote.' });
    clock.add(MIN);
    const second = await write(env, c, { topic: 'room', words: 'The second one who wrote.' });
    clock.add(MIN);
    const third = await write(env, d, { words: 'The third one who wrote.' });
    clock.add(MIN);
    await write(env, a, { id: first, words: 'And one more word of the first.' });
    const b = await loggedIn(env);
    let r = (await b.get('support')).body;
    assert.deepEqual([r.on, r.counts, r.next, r.list.map((t) => t.id)], [true, { waiting: 3, answered: 0 }, null, [first, second, third]]);
    assert.deepEqual(r.list[0], {
      id: first, pid: a.id, name: a.name, topic: 'bug', ref: '', state: 'open', at: T0, since: T0, unread: false, closed_by: '', who: 'me', text: 'And one more word of the first.', msgs: 2,
    });
    for (const id of [first, second]) {
      clock.add(MIN);
      assert.equal((await reply(b, id, (await open(b, id)).seen, { close: id === second })).status, 200);
    }
    clock.add(MIN);
    assert.equal((await reply(b, third, (await open(b, third)).seen, { text: 'It is there now. <b>Look</b>' })).status, 200);
    r = (await b.get('support', { view: 'answered' })).body;
    assert.deepEqual([r.counts, r.list.map((t) => [t.id, t.unread, t.who, t.closed_by])], [{ waiting: 0, answered: 2 }, [[third, true, 'team', ''], [first, true, 'team', '']]]);
    assert.equal(r.list[0].text, 'It is there now. <b>Look</b>');
    r = (await b.get('support', { view: 'closed' })).body;
    assert.deepEqual(r.list.map((t) => [t.id, t.closed_by, t.since]), [[second, 'owner', T0 + 5 * MIN]]);
    assert.deepEqual((await b.get('support')).body.list, []);
  });

  test('a topic; fifty at a time in both directions, also when many came in the same moment; a player who is gone has no name', async () => {
    const env = fresh();
    const [a] = await players(env, 1);
    const ids = Array.from({ length: 120 }, (_, i) => addTicket(env, i % 40 ? a.id : 'f'.repeat(32), { topic: i % 3 ? 'bug' : 'idea', at: T0 + Math.floor(i / 60) * MIN, words: '\u{1F525}'.repeat(300) }));
    const old = Array.from({ length: 60 }, (_, i) => addTicket(env, a.id, { state: 'closed', closed_by: i % 2 ? 'owner' : '', at: T0 - DAY + Math.floor(i / 30) }));
    const b = await loggedIn(env);
    const all = async (params) => {
      const got = [];
      let after = '';
      do {
        const r = await b.get('support', { ...params, ...(after ? { after } : {}) });
        assert.equal(r.status, 200, JSON.stringify(r.body));
        assert.ok(r.body.list.length <= 50);
        assert.equal(r.body.counts === null, after !== '', 'counted with the first page only');
        got.push(...r.body.list);
        after = r.body.next;
      } while (after);
      return got;
    };
    const waiting = await all({ view: 'waiting' });
    assert.deepEqual(waiting.map((t) => t.id), ids);
    assert.deepEqual([waiting[0].name, waiting[1].name], [null, a.name]);
    assert.equal(waiting[0].text, '\u{1F525}'.repeat(200), 'the start of the newest message');
    assert.deepEqual((await all({ topic: 'idea' })).map((t) => t.id), ids.filter((_, i) => i % 3 === 0));
    assert.deepEqual((await all({ view: 'closed' })).map((t) => t.id), old.reverse());
    assert.deepEqual((await all({ view: 'answered' })), []);
    for (const params of [{ view: 'open' }, { topic: 'spam' }, { after: 'x' }, { after: '5' }, { after: '5.abc' }]) assert.deepEqual(said(await b.get('support', params)), [400, 'bad'], JSON.stringify(params));
  });
});

describe('a ticket', () => {
  test('its talk, its player with his wallets, his phone and his bans, his other tickets', async () => {
    const env = fresh({ support: true });
    const [p] = await players(env, 1);
    give(env, p, 40, 25);
    const id = await write(env, p, { topic: 'account', words: 'I lost my old phone.\nWhat now?', ver: 41, device: 'Some Phone 12' });
    clock.add(HOUR);
    const b = await loggedIn(env);
    const account = q1(env, 'SELECT ver FROM accounts WHERE id = ?', p.id);
    let t = await open(b, id);
    assert.deepEqual(t.ticket, {
      id, pid: p.id, topic: 'account', state: 'open', at: T0, since: T0, unread: 0, ver: 41, device: 'Some Phone 12', closed_by: '', closes_at: 0, deleted_at: 0,
    });
    assert.deepEqual(t.msgs, [{ n: 1, who: 'me', admin: '', at: T0, text: 'I lost my old phone.\nWhat now?' }]);
    assert.deepEqual([t.on, t.older, t.seen, t.about, t.others, t.waiting, t.next, t.max], [true, 0, 1, null, [], 1, 0, ANSWER_MAX]);
    assert.deepEqual(t.player, {
      id: p.id, name: p.name, ver: account.ver, created: T0, seen: T0, state: 'open', deposit: wallet(env, p).deposit, winning: 25, bought_inr: '0.00', moved_to: '', auto_ban: null, owner_ban: null,
    });
    // bans that hold, one that is over, one that was lifted; blocked
    const s = Math.floor(Date.now() / 1000);
    const auto = env.DB.db.prepare("INSERT INTO match_actions (report, account, at, reason, level, until, evidence, room, lifted) VALUES (?, ?, ?, 'AIM', 1, ?, 'x', '', ?)");
    const own = env.DB.db.prepare("INSERT INTO player_bans (account, at, until, reason, note, admin, op, lifted) VALUES (?, ?, ?, 'name', 'bad name', 'owner', ?, ?)");
    auto.run('r1', p.id, Date.now(), s - 10, 0);
    auto.run('r2', p.id, Date.now(), s + 900, 1);
    own.run(p.id, Date.now(), 0, 'o1', 1);
    assert.deepEqual([(await open(b, id)).player.auto_ban, (await open(b, id)).player.owner_ban], [null, null]);
    auto.run('r3', p.id, Date.now(), s + 500, 0);
    own.run(p.id, Date.now(), s + 100, 'o2', 0);
    own.run(p.id, Date.now(), 0, 'o3', 0);
    env.DB.db.prepare('UPDATE accounts SET closed = 1, blocked = 1 WHERE id = ?').run(p.id);
    t = await open(b, id);
    assert.deepEqual([t.player.state, t.player.auto_ban, t.player.owner_ban], ['blocked', s + 500, 0]);
    // an automatic one for good holds, whatever shorter one came after it (a restored account brings its bans along)
    auto.run('r4', p.id, Date.now(), 0, 0);
    auto.run('r5', p.id, Date.now(), s + 700, 0);
    assert.equal((await open(b, id)).player.auto_ban, 0);
    // his other tickets, the newest change first; a talk longer than the page shows
    const others = Array.from({ length: OTHERS_SHOWN + 2 }, (_, i) => addTicket(env, p.id, { state: 'closed', at: T0 - DAY + i }));
    for (let i = 0; i < TALK_SHOWN + 5; i++) env.DB.db.prepare("INSERT INTO support_msgs (ticket, who, at, words) VALUES (?, 'me', ?, ?)").run(id, T0 + i, `Line ${i}`);
    t = await open(b, id);
    assert.deepEqual(t.others.map((x) => x.id), others.slice(2).reverse());
    assert.deepEqual([t.msgs.length, t.older, t.msgs[0].text, t.msgs.at(-1).text, t.seen], [TALK_SHOWN, 6, 'Line 5', `Line ${TALK_SHOWN + 4}`, t.msgs.at(-1).n]);
    env.DB.db.prepare('DELETE FROM accounts WHERE id = ?').run(p.id);
    assert.equal((await open(b, id)).player, null);
    for (const x of ['', '0', '-1', '1.5', 'x', '99999999999999999999']) assert.deepEqual(said(await b.get('ticket', { id: x })), [400, 'bad'], x);
    assert.deepEqual(said(await b.get('ticket', { id: 999 })), [404, 'none']);
  });

  test('the order it is about, as it stands now', async () => {
    const env = fresh();
    const [p] = await players(env, 1);
    env.TRANZUPI_KEY = 'k-test';
    const gw = fakePay();
    try {
      const { oid } = await buyCoins(env, p, 'p10', gw);
      const id = await write(env, p, { ref: oid });
      const b = await loggedIn(env);
      const a = (await open(b, id)).about;
      assert.deepEqual([a.kind, a.ref, a.state, a.coins, a.inr, a.utr, a.paid_at], ['order', oid, 'pending', 10, a.inr, '', 0]);
      assert.ok(a.reason.length > 10 && a.inr);
      clock.add(10 * MIN);
      assert.equal((await open(b, id)).about.state, 'expired');
      gw.status[oid] = 'SUCCESS';
      assert.equal((await get(env, p, `/v1/buy/${oid}`)).body.state, 'paid');
      const paid = (await open(b, id)).about;
      assert.deepEqual([paid.state, paid.paid_at > 0, paid.utr], ['paid', true, `UTR${oid.slice(-6)}`]);
      audit(env);
      env.DB.db.prepare('DELETE FROM pay_orders').run();
      assert.deepEqual((await open(b, id)).about, { kind: 'order', ref: oid, gone: true });
    } finally {
      gw.restore();
    }
  });

  test('the withdrawal it is about: waiting, claimed, paid; never the whole UPI ID', async () => {
    const env = fresh();
    const [p] = await players(env, 1);
    give(env, p, 0, 200);
    const { wid } = (await post(env, p, '/v1/withdraw', { upi: 'me@ybl', amount: 100 })).body;
    const id = await write(env, p, { topic: 'withdraw', ref: wid });
    const b = await loggedIn(env);
    let r = await b.get('ticket', { id });
    assert.deepEqual([r.body.about.kind, r.body.about.ref, r.body.about.amount, r.body.about.state, r.body.about.result, r.body.about.claimed_at], ['withdrawal', wid, 100, 'requested', '', 0]);
    assert.ok(!r.text.includes('me@ybl'));
    assert.equal((await b.post('withdrawals/claim', { wid, op: newOp() })).status, 200);
    assert.deepEqual([(await open(b, id)).about.claimed_by], ['owner']);
    assert.equal((await b.post('withdrawals/answer', { wid, action: 'paid', note: 'bank ref 77', op: newOp() })).status, 200);
    r = await open(b, id);
    assert.deepEqual([r.about.state, r.about.result, r.about.note, r.about.by, r.about.done_at], ['paid', 'paid', 'bank ref 77', 'owner', T0]);
    env.DB.db.prepare('DELETE FROM withdrawals').run();
    assert.deepEqual((await open(b, id)).about, { kind: 'withdrawal', ref: wid, gone: true });
  });

  test('the room it is about and how he did in it, also after he moved to a new phone', async () => {
    const env = fresh();
    const [p, other] = [new Player('Host'), new Player('Guest')];
    const code = (await hello(env, p)).body.recovery;
    await hello(env, other);
    give(env, p, 50, 0);
    give(env, other, 50, 0);
    const tid = await challenge(env, p, [other], { fee: 10, name: 'EVENING ROOM' });
    const id = await write(env, p, { topic: 'room', ref: tid });
    const b = await loggedIn(env);
    assert.deepEqual((await open(b, id)).about, {
      kind: 'room', ref: tid, state: 'open', name: 'EVENING ROOM', code: '123456', fee: 10, size: 1, created: T0, ended: 0, why: '', st: 'paid', prize: 0,
    });
    await startWith(env, p, tid, [[p, 0], [other, 1]]);
    let a = (await open(b, id)).about;
    assert.deepEqual([a.state, a.st], ['running', 'in']);
    assert.equal((await b.post('rooms/refund', { tid, reason: 'it broke', op: newOp() })).status, 200);
    a = (await open(b, id)).about;
    assert.deepEqual([a.state, a.st, a.prize, a.ended], ['refunded', 'refunded', 0, T0]);
    assert.ok(a.why, 'why it ended without a winner');
    const now = new Player('New phone');
    await hello(env, now);
    assert.equal((await post(env, now, '/v1/recover', { code })).status, 200);
    const t = await open(b, id);
    assert.deepEqual([t.player.id, t.about.st], [now.id, 'refunded']);
    env.DB.db.prepare('DELETE FROM challenges').run();
    assert.deepEqual((await open(b, id)).about, { kind: 'room', ref: tid, gone: true });
  });

  test('ten ready answers: plain words that fit, those for its topic first, each once', async () => {
    assert.equal(READY.length, 10);
    assert.equal(new Set(READY.map((r) => r.key)).size, READY.length);
    for (const r of READY) {
      assert.equal(cleanWords(r.text, 1, ANSWER_MAX), r.text, r.key);
      assert.match(r.text, /^[\n -~]+$/, `${r.key}: plain letters`);
      assert.match(r.title, /^[A-Z0-9 ,]{3,40}$/, r.key);
      for (const t of r.topics) assert.ok(TOPICS.includes(t), `${r.key}: ${t}`);
    }
    const env = fresh();
    const [p] = await players(env, 1);
    const b = await loggedIn(env);
    for (const topic of TOPICS) {
      const { ready } = await open(b, addTicket(env, p.id, { topic }));
      const fits = READY.filter((r) => r.topics.includes(topic)).map((r) => r.key);
      assert.deepEqual(ready.slice(0, fits.length).map((r) => r.key), fits, topic);
      assert.deepEqual(ready.map((r) => r.key).sort(), READY.map((r) => r.key).sort(), topic);
      assert.deepEqual(Object.keys(ready[0]), ['key', 'title', 'text', 'note']);
    }
  });

  test('the ready answers promise what the Privacy Policy and the Terms of Use promise, and nothing else', () => {
    const of = (key) => READY.find((r) => r.key === key);
    const policy = readFileSync(new URL('../../../legal/privacy_en.txt', import.meta.url), 'utf8');
    const terms = readFileSync(new URL('../../../legal/terms_en.txt', import.meta.url), 'utf8');
    // one number of days for money, for an answer and for an account, in the texts and here
    for (const text of [policy, terms]) assert.match(text, /\b7 days\b/);
    assert.match(of('coins_wait').text, /you get the coins or your money back within 7 days\.$/);
    assert.match(of('wd_way').text, /so it can take up to 7 days\./);
    for (const r of READY) for (const [, n] of r.text.matchAll(/\b(\d+) days\b/g)) assert.equal(n, '7', r.key);
    // the game asks for the recovery code itself, in one place: nobody else ever does
    assert.match(of('recovery').text, /Never send your code to anyone, not even to us: whoever has it can take your coins\. Type it only into RESTORE COINS\.$/);
    // an account goes only after its diamonds are paid, its records stay, and the phone keeps its files until its own button
    assert.match(of('delete').text, /Withdraw them first: we delete it only after they are paid\./);
    assert.match(of('delete').text, /records of payments, coins, rooms, matches, bans and reports stay/);
    assert.match(of('delete').text, /After that tap DELETE MY DATA in SETTINGS, ACCOUNT: it clears your phone\.$/);
    assert.match(of('delete').note, /Pay a waiting withdrawal first/);
  });
});

describe('ANSWER and CLOSE', () => {
  const setup = async (o) => {
    const env = fresh();
    const [p, other] = await players(env, 2);
    const id = await write(env, p, o);
    clock.add(HOUR);
    return { env, p, other, id, b: await loggedIn(env) };
  };

  test('SEND ANSWER: the player reads it, from THE TEAM; one line in the log that says which ticket, never the words', async () => {
    const { env, p, id, b } = await setup();
    const words = 'We found it.\n\nYour coins are <b>there</b> now & "thank you".';
    const r = await reply(b, id, (await open(b, id)).seen, { text: `  ${words}  ` });
    assert.deepEqual(r.body, { ok: true, again: false, state: 'answered' });
    const [t] = await mine(env, p);
    assert.deepEqual([t.state, t.unread, t.upd, t.msgs], ['answered', true, T0 + HOUR, [{ who: 'me', at: T0, words: WORDS }, { who: 'team', at: T0 + HOUR, words }]]);
    assert.equal(await unread(env, p), 1);
    assert.ok(!(await get(env, p, '/v1/support')).body.tickets.some((x) => JSON.stringify(x).includes('owner')));
    const [l] = logRows(env, 'support_answer');
    assert.deepEqual([l.user, l.target, l.detail, l.reason, l.at], ['owner', p.id, { name: p.name, ticket: id, topic: 'payment', closed: null }, '', T0 + HOUR]);
    assert.ok(!JSON.stringify(q(env, 'SELECT * FROM admin_log')).includes('found it'));
    const now = await open(b, id);
    assert.deepEqual([now.ticket.state, now.ticket.unread, now.ticket.closes_at, now.msgs[1].admin, now.waiting], ['answered', 1, T0 + HOUR + AUTO_CLOSE_D * DAY, 'owner', 0]);
    // a second answer in a row, wanted: the page showed the first one
    clock.add(MIN);
    assert.equal((await reply(b, id, now.seen, { text: 'One more thing.' })).status, 200);
    assert.deepEqual([await unread(env, p), row(env, id).since], [2, T0 + HOUR + MIN]);
    audit(env);
  });

  test('SEND AND CLOSE: the answer and the closing are one step; CLOSE: without a word, he has nothing to read', async () => {
    const { env, p, other, id, b } = await setup();
    assert.deepEqual((await reply(b, id, (await open(b, id)).seen, { close: true })).body, { ok: true, again: false, state: 'closed' });
    let t = await open(b, id);
    assert.deepEqual([t.ticket.state, t.ticket.closed_by, t.ticket.closes_at, t.ticket.deleted_at], ['closed', 'owner', 0, T0 + HOUR + KEEP_D * DAY]);
    assert.deepEqual([(await mine(env, p))[0].state, await unread(env, p)], ['closed', 1]);
    assert.equal(logRows(env, 'support_answer')[0].detail.closed, true);
    const second = await write(env, other, { topic: 'idea', words: 'A map with a river, please.' });
    assert.deepEqual((await shut(b, second, (await open(b, second)).seen)).body, { ok: true, again: false, state: 'closed' });
    t = await open(b, second);
    assert.deepEqual([t.ticket.state, t.ticket.closed_by, t.msgs.length], ['closed', 'owner', 1]);
    assert.deepEqual([(await mine(env, other))[0].state, await unread(env, other)], ['closed', 0]);
    const [l] = logRows(env, 'support_close');
    assert.deepEqual([l.target, l.detail], [other.id, { name: other.name, ticket: second, topic: 'idea', answered: false }]);
    assert.deepEqual(said(await post(env, other, '/v1/support/send', { id: second, words: 'But I have more to say.' })), [409, 'support_closed']);
  });

  test('the same press twice sends one answer; its op is good for nothing else', async () => {
    const { env, other, id, b } = await setup();
    const { seen } = await open(b, id);
    const op = newOp();
    const both = await Promise.all([reply(b, id, seen, { op }), reply(b, id, seen, { op })]);
    assert.deepEqual(both.map((r) => [r.status, r.body.state]), [[200, 'answered'], [200, 'answered']]);
    assert.deepEqual(both.map((r) => r.body.again).sort(), [false, true]);
    assert.equal((await reply(b, id, seen, { op })).body.again, true);
    assert.deepEqual([count(env, 'support_msgs'), logRows(env, 'support_answer').length, row(env, id).unread], [2, 1, 1]);
    const second = await write(env, other);
    assert.deepEqual(said(await reply(b, second, (await open(b, second)).seen, { op })), [409, 'op']);
    assert.deepEqual(said(await shut(b, id, seen, { op })), [409, 'op']);
    assert.deepEqual([row(env, second).state, row(env, id).state], ['open', 'answered']);
  });

  test('two admins at once: one answer goes out, the other one is told whose it was and reads it first', async () => {
    const { env, p, id, b } = await setup();
    const c = await loggedIn(env, 'helper');
    const { seen } = await open(b, id);
    const both = await Promise.all([reply(b, id, seen, { text: 'The answer of the one.' }), reply(c, id, seen, { text: 'The answer of the other.' })]);
    assert.deepEqual(both.map((r) => r.status).sort(), [200, 409]);
    const late = both.find((r) => r.status === 409).body;
    const first = both[0].status === 200 ? 'owner' : 'helper';
    assert.deepEqual([late.err, late.by], ['state', first]);
    assert.match(late.msg, new RegExp(`Nothing was sent: ${first} answered meanwhile`));
    assert.deepEqual([count(env, 'support_msgs'), (await mine(env, p))[0].msgs.length, logRows(env, 'support_answer').length], [2, 2, 1]);
    assert.deepEqual(said(await shut(c, id, seen)), [409, 'state'], 'a close is not over an answer nobody read either');
    const now = await open(c, id);
    assert.equal((await shut(c, id, now.seen)).status, 200);
    const again = await reply(b, id, now.seen);
    assert.deepEqual([...said(again), again.body.by], [409, 'state', 'helper']);
    assert.match(again.body.msg, /closed already \(by helper\)/);
  });

  test('the player wrote again meanwhile: that is read first', async () => {
    const { env, p, id, b } = await setup();
    const { seen } = await open(b, id);
    await write(env, p, { id, words: 'Wait, they are there now!' });
    for (const r of [await reply(b, id, seen), await shut(b, id, seen)]) {
      assert.deepEqual([...said(r), r.body.by], [409, 'state', '']);
      assert.match(r.body.msg, /the player wrote again meanwhile/);
    }
    assert.deepEqual([row(env, id).state, count(env, 'support_msgs'), logRows(env, 'support_answer').length + logRows(env, 'support_close').length], ['open', 2, 0]);
    assert.equal((await reply(b, id, (await open(b, id)).seen)).status, 200);
  });

  test('a ticket that closed by itself, or that is gone', async () => {
    const { env, id, b } = await setup();
    await reply(b, id, (await open(b, id)).seen);
    const { seen } = await open(b, id);
    clock.add(AUTO_CLOSE_D * DAY + MIN);
    assert.equal((await sweepSupport(env, Date.now())).closed, 1);
    const b2 = await loggedIn(env, 'owner', { make: false });
    const r = await reply(b2, id, seen);
    assert.deepEqual([...said(r), r.body.by, r.body.msg], [409, 'state', '', 'Nothing was sent: this ticket is closed already.']);
    env.DB.db.exec('DELETE FROM support_msgs; DELETE FROM support_tickets');
    assert.deepEqual(said(await reply(b2, id, seen)), [404, 'none']);
    assert.deepEqual(said(await shut(b2, id, seen)), [404, 'none']);
  });

  test(`the words: 1 to ${ANSWER_MAX} characters of any script, cleaned; what is wrong is refused with its field`, async () => {
    const { env, p, id, b } = await setup();
    const { seen } = await open(b, id);
    for (const [o, field] of [
      [{ text: '' }, 'text'], [{ text: ' \n \u200b ' }, 'text'], [{ text: 'x'.repeat(ANSWER_MAX + 1) }, 'text'], [{ text: 7 }, 'text'], [{ text: undefined }, 'text'],
      [{ close: 1 }, 'close'], [{ close: undefined }, 'close'], [{ seen: 0 }, 'seen'], [{ seen: '1' }, 'seen'], [{ id: 0 }, 'id'], [{ id: String(id) }, 'id'], [{ op: 'x' }, 'op'],
    ]) {
      const r = await reply(b, id, seen, o);
      assert.deepEqual([...said(r), r.body.field], [400, 'bad', field], JSON.stringify(o));
    }
    assert.deepEqual([...said(await shut(b, id, 'x'))], [400, 'bad']);
    assert.equal(count(env, 'support_msgs'), 1);
    const long = '\u0928'.repeat(ANSWER_MAX);
    assert.equal((await reply(b, id, seen, { text: `${long}\u202e` })).status, 200);
    assert.equal((await mine(env, p))[0].msgs[1].words, long);
  });

  test('HOME: how many wait and since when; a ticket names the next one that waits', async () => {
    const { env, p, other, id, b } = await setup();
    const second = await write(env, other);
    clock.add(MIN);
    const third = await write(env, other, { topic: 'idea', words: 'A second thing of mine.' });
    assert.deepEqual([(await open(b, id)).next, (await open(b, second)).next, (await open(b, third)).next], [second, id, id]);
    await shut(b, third, (await open(b, third)).seen);
    await write(env, p, { id, words: 'I wait since an hour ago.' });
    assert.deepEqual((await b.get('home')).body.support, { n: 2, since: T0 });
    await reply(b, id, (await open(b, id)).seen);
    assert.deepEqual((await b.get('home')).body.support, { n: 1, since: T0 + HOUR });
    assert.deepEqual([(await open(b, id)).next, (await open(b, second)).next], [second, 0]);
    const [last] = q(env, "SELECT id FROM support_tickets WHERE state = 'open'");
    await shut(b, last.id, (await open(b, last.id)).seen);
    assert.deepEqual((await b.get('home')).body.support, { n: 0, since: 0 });
  });
});

describe('DELETE of an account', () => {
  const del = (b, p, o = {}) => b.post('user/delete', { id: p.id, reason: 'asked to', confirm: p.id.slice(0, 8), op: newOp(), ...o });
  // the old phone's player writes, then moves to the new one with his recovery code: his tickets go
  // along at once, or, when SUPPORT was off that day, still wait at the account he left
  const moved = async (env, off) => {
    const [old, now] = [new Player('Old'), new Player('New')];
    const code = (await hello(env, old)).body.recovery;
    await hello(env, now);
    const id = await write(env, old);
    if (off) setCfg(env, 'support', false);
    assert.equal((await post(env, now, '/v1/recover', { code })).status, 200);
    setCfg(env, 'support', true);
    assert.deepEqual(tickets(env), [[id, off ? old.id : now.id]]);
    return { old, now, id };
  };

  test('takes his tickets and their words along, in the same step; nobody else\'s', async () => {
    const env = fresh();
    const [a, c] = await players(env, 2);
    await write(env, a);
    const kept = await write(env, c);
    await write(env, a, { topic: 'bug', words: 'Something else is wrong too.' });
    const b = await loggedIn(env);
    assert.equal((await del(b, a, { confirm: 'nobody' })).status, 400);
    assert.equal(tickets(env).length, 3, 'a refused delete takes nothing');
    assert.deepEqual((await del(b, a)).body, { ok: true, again: false, deleted: true });
    assert.deepEqual([tickets(env), talks(env)], [[[kept, c.id]], [kept]]);
  });

  for (const off of [false, true]) {
    const when = off ? ' while SUPPORT was off' : '';
    test(`also what he wrote on a phone before he moved here with his recovery code${when}`, async () => {
      const env = fresh();
      const { now } = await moved(env, off);
      const kept = await write(env, (await players(env, 1))[0]);
      await write(env, now, { topic: 'account', words: 'I am here with my new phone.' });
      const b = await loggedIn(env);
      assert.equal((await del(b, now)).status, 200);
      assert.deepEqual([tickets(env).map(([id]) => id), talks(env)], [[kept], [kept]]);
    });

    test(`of the account he moved away from${when}: his tickets go on to the one he uses now`, async () => {
      const env = fresh();
      const { old, now, id } = await moved(env, off);
      const b = await loggedIn(env);
      assert.equal((await del(b, old)).status, 200);
      assert.deepEqual([tickets(env), talks(env)], [[[id, now.id]], [id]]);
      assert.deepEqual((await get(env, now, '/v1/support')).body.tickets.map((t) => [t.id, t.state, t.msgs[0].words]), [[id, 'open', WORDS]]);
    });
  }

  test('works before migration 0022 as it did', async () => {
    const env = fresh({ support: false });
    const [a] = await players(env, 1);
    for (const t of SUPPORT_TABLES) env.DB.db.exec(`DROP TABLE ${t}`);
    const b = await loggedIn(env);
    assert.deepEqual((await del(b, a)).body, { ok: true, again: false, deleted: true });
  });
});
