// The panel's CUPS (src/cups.js and the pages of ui/panel.js): make a cup, see it whole, and the owner's changes: called off
// with everything back, a player out, a prize held and let go. Each asks once more and is done once; the book is even.
import assert from 'node:assert/strict';
import { after, before, describe, test } from 'node:test';
import { MIN, SEC, T0, bought, clock, give, makeKeys, players, post, q, q1, setCfg, wallet } from '../../test/helpers.mjs';
import { byId, cupWorld } from '../../test/cup_kit.mjs';
import { CUP } from '../../src/cups.js';
import { SECRET, loggedIn, logRows, newOp } from './helpers.mjs';
import { openPage } from './page.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(20);
});
after(() => clock.restore());

const HOUR = 60 * MIN;
const world = async (t, cfg = {}) => {
  clock.set(T0);
  t.after(() => clock.set(T0));
  const w = cupWorld(cfg, { ADMIN_PATH: SECRET });
  w.b = await loggedIn(w.env);
  w.send = async (what, body, op = newOp()) => {
    const r = await w.b.post(`cups/${what}`, { op, ...body });
    return { status: r.status, ...r.body };
  };
  w.one = async (cid) => (await w.b.get('cup', { cid })).body;
  return w;
};
const form = (o = {}) => ({ name: 'NIGHT CUP', kind: 'knockout', start: Date.now() + 2 * HOUR, ends: 0, entry: 10, house: 10, least: 2, most: 4, ...o });

describe('the calls', () => {
  test('a new cup: checked, made once, in the audit log; the list, coming first; the page of an empty one', async (t) => {
    const w = await world(t);
    for (const [k, o] of [['name', { name: '' }], ['start', { start: Date.now() }], ['entry', { entry: 5 }], ['house', { house: 40 }], ['most', { most: 5 }], ['least', { least: 9 }]]) {
      const r = await w.send('make', form(o));
      assert.deepEqual([r.status, r.field], [400, k]);
    }
    const op = newOp();
    const r = await w.send('make', form(), op);
    assert.deepEqual([r.status, r.again], [200, false]);
    assert.deepEqual([(await w.send('make', form(), op)).again, (await w.send('make', form(), op)).cid], [true, r.cid]);
    assert.equal(q(w.env, 'SELECT cid FROM cups').length, 1);
    const [log] = logRows(w.env, 'cup_make');
    assert.deepEqual([log.target, log.user, log.detail.cup, log.detail.entry], [r.cid, 'owner', 'NIGHT CUP', 10]);
    const sooner = (await w.send('make', form({ kind: 'league', start: Date.now() + HOUR, ends: Date.now() + 2 * HOUR, entry: 0, most: 24 }))).cid;
    const list = (await w.b.get('cups')).body;
    assert.deepEqual([list.list.map((c) => c.cid), list.counts, list.on, list.paid_on, list.house, list.tables], [[sooner, r.cid], { live: 2, over: 0, asks: 0 }, true, true, 10, true]);
    const page = await w.one(r.cid);
    assert.deepEqual([page.cup.phase, page.players, page.games, page.table, page.tree], ['sign', [], [], null, null]);
    assert.deepEqual(page.book, { in: 0, back: 0, house: 0, prize: 0, held: 0, off: 0 });
    assert.deepEqual([(await w.b.get('cup', { cid: 'f'.repeat(16) })).status, (await w.b.get('cup', { cid: 'x' })).status, (await w.b.get('cups', { view: 'x' })).status], [404, 400, 400]);
  });

  test('before migration 0026 the page says so', async (t) => {
    const w = await world(t);
    for (const name of ['cups', 'cup_players', 'cup_games', 'cup_book']) w.env.DB.db.exec(`DROP TABLE ${name}`);
    assert.deepEqual([(await w.b.get('cups')).body.tables, (await w.b.get('cup', { cid: 'a'.repeat(16) })).body.err, (await w.send('make', form())).err], [false, 'cups_table', 'cups_table']);
  });

  test('nobody without a login: 401; the wrong state: 409, nothing changed', async (t) => {
    const w = await world(t);
    const cid = w.make({ entry: 10, least: 2, most: 4 });
    const [p] = await players(w.env, 1);
    give(w.env, p, 10, 0);
    await w.join(cid, p);
    assert.equal((await w.b.post('cups/off', { cid, state: 'run', reason: 'x', op: newOp() })).status, 409);
    assert.equal((await w.send('out', { cid, state: 'open', pid: 'f'.repeat(32), reason: 'x' })).status, 409);
    assert.equal((await w.send('hold', { cid, state: 'open', pid: p.id, on: true, reason: 'x' })).status, 409, 'a prize is held once the cup runs');
    assert.equal((await w.send('off', { cid, state: 'open', reason: '' })).status, 400);
    assert.equal(w.cup(cid).state, 'open');
    w.b.cookie = '';
    for (const what of ['make', 'off', 'out', 'hold']) assert.equal((await w.send(what, {})).status, 401);
    assert.deepEqual([(await w.b.get('cups')).status, (await w.b.get('cup', { cid })).status], [401, 401]);
    assert.equal(logRows(w.env, 'cup_off').length, 0);
    w.sound();
  });

  test('called off in the middle: everything back, once; a player out before the start and after it; a held prize, let go', async (t) => {
    const w = await world(t);
    const ps = await players(w.env, 5);
    const by = byId(ps);
    for (const p of ps) give(w.env, p, 4, 26);
    const cid = w.make({ entry: 10, least: 2, most: 4, start: T0 + 10 * MIN });
    await w.join(cid, ps[0], ps[1], ps[2], ps[3]);
    const op = newOp();
    const gone = await w.send('out', { cid, state: 'open', pid: ps[3].id, reason: 'asked to' }, op);
    assert.deepEqual([gone.status, gone.players.find((p) => p.pid === ps[3].id).st, wallet(w.env, ps[3])], [200, 'out', { coins: 30, win_coins: 26, deposit: 4 }]);
    assert.equal((await w.send('out', { cid, state: 'open', pid: ps[3].id, reason: 'asked to' }, op)).again, true);
    assert.deepEqual([logRows(w.env, 'cup_out')[0].target, logRows(w.env, 'cup_out')[0].detail.coins_back], [ps[3].id, 10]);
    clock.set(T0 + 10 * MIN);
    await w.push(cid, { draw: (n) => n - 1 });   // (the draw leaves their order: the first one is through, the other two play)
    const g = w.games(cid)[0];
    assert.deepEqual([g.a, g.b], [ps[1].id, ps[2].id]);
    const page = await w.one(cid);
    assert.deepEqual([page.cup.phase, page.tree.rounds.length, page.games.length, page.book.held, page.book.off], ['run', 2, 1, 30, 0]);
    assert.equal((await w.send('hold', { cid, state: 'run', pid: ps[0].id, on: true, reason: 'look first' })).status, 200);
    assert.equal((await w.send('hold', { cid, state: 'run', pid: ps[0].id, on: true, reason: 'look first' })).status, 409);
    // one of the match that is called is taken out: the other one goes on, and the final is called at once
    const out = await w.send('out', { cid, state: 'run', pid: g.a, reason: 'changed app' });
    assert.deepEqual([out.players.find((p) => p.pid === g.a).st, w.games(cid).length], ['out', 2]);
    const last = w.games(cid)[1];
    await w.play(last.gid, by, { winner: ps[0] });
    assert.equal(w.cup(cid).state, 'done');
    const free = await w.send('hold', { cid, state: 'done', pid: ps[0].id, on: false });
    assert.deepEqual([free.status, free.cup.state, free.book.held], [200, 'done', 30], 'let go: it waits for the press');
    const done = await w.send('pay', { cid, state: 'done', rev: free.cup.rev });
    assert.deepEqual([done.status, done.cup.state, done.book], [200, 'paid', { in: 40, back: 10, house: 3, prize: 27, held: 0, off: 0 }]);
    assert.equal(wallet(w.env, ps[0]).win_coins, 20 + 27);
    w.sound();
    const two = w.make({ entry: 10, least: 2, most: 4, start: Date.now() + 10 * MIN });
    const was = ps.map((p) => wallet(w.env, p));
    await w.join(two, ...ps);
    const off = await w.send('off', { cid: two, state: 'open', reason: 'no time' });
    assert.deepEqual([off.cup.state, off.cup.why, off.book], ['off', 'admin', { in: 50, back: 50, house: 0, prize: 0, held: 0, off: 0 }]);
    assert.deepEqual(ps.map((p) => wallet(w.env, p)), was);
    assert.equal((await w.send('off', { cid: two, state: 'off', reason: 'again' })).status, 409);
    assert.equal(logRows(w.env, 'cup_off')[0].detail.coins_back, 50);
    w.sound();
  });

  test('a player whose entry a cup holds is not deleted before the cup is over', async (t) => {
    const w = await world(t);
    const [p] = await players(w.env, 1);
    give(w.env, p, 10, 0);
    const cid = w.make({ entry: 10, least: 2, most: 4 });
    await w.join(cid, p);
    const name = q1(w.env, 'SELECT name FROM accounts WHERE id = ?', p.id).name;
    const del = () => w.b.post('user/delete', { id: p.id, reason: 'asked to', confirm: name, op: newOp() });
    const r = await del();
    assert.deepEqual([r.status, r.body.err], [409, 'busy']);
    assert.match(r.body.msg, /cup/);
    await w.send('off', { cid, state: 'open', reason: 'test' });
    assert.equal((await del()).status, 200);
  });
});

describe('the pages', () => {
  test('NEW CUP: the form asks once more, the cup stands in the list, its page opens', async (t) => {
    const w = await world(t);
    const page = await openPage(w.env, w.b, '#/cups');
    assert.ok(page.text().includes('NO CUP'));
    await page.press('NEW CUP');
    page.choose('knockout');
    page.type('NAME', '');
    await page.press('REVIEW');
    assert.ok(page.text(page.sheet()).includes('Write the name.'));
    page.type('NAME', 'NIGHT CUP');
    page.type('PLACES', '9');
    await page.press('REVIEW');
    assert.ok(page.text(page.sheet()).includes('4, 8 or 16 places'));
    page.type('PLACES', '8');
    await page.press('REVIEW');
    assert.equal(q(w.env, 'SELECT * FROM cups').length, 0, 'not before the YES');
    assert.ok(page.text(page.sheet()).includes('NIGHT CUP') && page.text(page.sheet()).includes('FREE'));
    await page.press('YES, MAKE THE CUP');
    const c = q1(w.env, 'SELECT * FROM cups');
    assert.deepEqual([c.name, c.kind, c.entry, c.least, c.most, c.ends], ['NIGHT CUP', 'knockout', 0, 4, 8, 0]);
    assert.equal(new Date(c.start + 330 * MIN).toISOString().slice(11, 16), '20:00', 'India time');
    const list = await openPage(w.env, w.b, '#/cups');
    assert.ok(list.text().includes('NIGHT CUP') && list.text().includes('0 of 8') && list.text().includes('SIGN-UP'));
    const one = await openPage(w.env, w.b, `#/cup/${c.cid}`);
    assert.ok(one.text().includes('Nobody has signed up yet.') && !one.text().includes('BOOK'), 'a free cup has no book');
    await one.press('REPEAT NEXT WEEK');
    await one.press('REVIEW');
    await one.press('YES, MAKE THE CUP');
    assert.deepEqual(q(w.env, 'SELECT start, name FROM cups ORDER BY start').map((x) => [x.start - c.start, x.name]), [[0, 'NIGHT CUP'], [7 * 24 * HOUR, 'NIGHT CUP']]);
  });

  test('NEW CUP, 4 against 4: chosen in the form once the owner has turned such cups on; the list and the page speak of teams, a row says whose team it is', async (t) => {
    const w = await world(t);
    const off = await openPage(w.env, w.b, '#/cups');
    await off.press('NEW CUP');
    assert.ok(!off.text(off.sheet()).includes('SIDES') && !off.text(off.sheet()).includes('team'), 'off: the form knows only 1 against 1');
    setCfg(w.env, 'cups_teams', true);
    const page = await openPage(w.env, w.b, '#/cups');
    await page.press('NEW CUP');
    page.choose('4');
    page.choose('knockout');
    page.type('NAME', 'TEAM CUP');
    page.type('LEAST', '2');
    page.type('PLACES', '8');
    await page.press('REVIEW');
    assert.match(page.text(page.sheet()), /4 AGAINST 4[^]*TEAMS\s*2 to 8/);
    await page.press('YES, MAKE THE CUP');
    const c = q1(w.env, 'SELECT * FROM cups');
    assert.deepEqual([c.name, c.team, c.least, c.most], ['TEAM CUP', 4, 2, 8]);
    const ps = await players(w.env, 5);
    await w.team(c.cid, ps.slice(0, 4));
    await w.join(c.cid, ps[4]);
    assert.match((await openPage(w.env, w.b, '#/cups')).text(), /TEAMS\s*1 of 8/);
    const one = await openPage(w.env, w.b, `#/cup/${c.cid}`);
    assert.match(one.text(), /SIDES\s*4 AGAINST 4/);
    assert.match(one.text(), /TEAMS\s*1 of 8, at least 2, 1 waiting/);
    assert.equal(one.text().split(`team of ${ps[0].name}`).length - 1, 4);
    assert.ok(one.text().includes(`team of ${ps[4].name}`));
  });

  test('the switches: off, the page says it; a cup with an entry while only free ones are on too', async (t) => {
    const w = await world(t, { cups: false, cups_paid: false });
    w.make({ entry: 10 });
    assert.ok((await openPage(w.env, w.b, '#/cups')).text().includes('CUPS ARE OFF IN THE GAME'));
    setCfg(w.env, 'cups', true);
    assert.ok((await openPage(w.env, w.b, '#/cups')).text().includes('CUPS WITH AN ENTRY ARE OFF'));
  });

  test('a cup under way: the book, the tree, the players; a held prize let go, a player out and CALL OFF from the page', async (t) => {
    const w = await world(t);
    const ps = await players(w.env, 4);
    const by = byId(ps);
    for (const p of ps) give(w.env, p, 50, 0);
    const cid = w.make({ entry: 10, least: 2, most: 4, start: T0 + 10 * MIN });
    await w.join(cid, ...ps);
    clock.set(T0 + 10 * MIN);
    await w.push(cid);
    let page = await openPage(w.env, w.b, `#/cup/${cid}`);
    for (const x of ['BOOK', 'HELD NOW 40', 'DIFFERENCE 0', 'SEMI-FINALS', 'FINAL', 'PLACE 3', 'MATCHES']) assert.ok(page.text().includes(x), `${x}: ${page.text().slice(0, 900)}`);
    const row = (p) => [...page.doc.querySelectorAll('.entry')].find((x) => page.text(x).startsWith(p.name) && page.names(x).includes('TAKE OUT'));
    await page.press('HOLD THE PRIZE', row(ps[0]));
    page.type('REASON', 'a report came in');
    await page.press('YES, HOLD IT');
    assert.equal(w.of(cid, ps[0]).hold, 1);
    while (await w.playAll(cid, by, (a, b) => (ps.indexOf(a) < ps.indexOf(b) ? 0 : 1))) await w.push(cid);
    page = await openPage(w.env, w.b, `#/cup/${cid}`);
    assert.ok(page.text().includes('PRIZES WAIT') && page.text().includes('waits for 36 DIAMONDS'));
    await page.press('LET THE PRIZE GO', row(ps[0]));
    await page.press('YES, LET IT GO');
    assert.deepEqual([w.cup(cid).state, wallet(w.env, ps[0]).win_coins], ['done', 0]);
    assert.ok(page.text().includes('PRIZES WAIT FOR YOUR YES'));
    await page.press('PAY PRIZES');
    await page.press('YES, PAY 36');
    assert.deepEqual([w.cup(cid).state, wallet(w.env, ps[0]).win_coins], ['paid', 36]);
    page = await openPage(w.env, w.b, `#/cup/${cid}`);
    assert.ok(!page.names().includes('CALL OFF'), 'over: nothing to call off');
    const two = w.make({ kind: 'league', entry: 10, least: 2, most: 8, start: Date.now() + 10 * MIN });
    await w.join(two, ...ps);
    page = await openPage(w.env, w.b, `#/cup/${two}`);
    await page.press('TAKE OUT', row(ps[1]));
    await page.press('YES, TAKE OUT');
    assert.ok(page.text(page.sheet()).includes('Write the reason.'));
    page.type('REASON', 'asked to');
    await page.press('YES, TAKE OUT');
    assert.equal(w.of(two, ps[1]).st, 'out');
    page = await openPage(w.env, w.b, `#/cup/${two}`);
    await page.press('CALL OFF');
    assert.ok(page.text(page.sheet()).includes('CALL OFF WITH EVERYTHING BACK'));
    assert.ok(page.text(page.sheet()).includes('30 COINS and DIAMONDS go back to 3 players'));
    page.type('REASON', 'rain');
    await page.press('YES, CALL IT OFF');
    assert.deepEqual([w.cup(two).state, page.toast()], ['off', 'Called off.']);
    page = await openPage(w.env, w.b, `#/cup/${two}`);
    assert.ok(page.text().includes('CALLED OFF') && page.text().includes('given back'));
    const log = await openPage(w.env, w.b, '#/log');
    for (const x of ['CUP CALLED OFF', 'TAKEN OUT OF A CUP', 'PRIZE HELD', 'PRIZE LET GO']) assert.ok(log.text().toUpperCase().includes(x), x);
    w.sound();
  });
});

test('a cup of teams: the list counts teams, a team goes by its first player, and one taken out takes his team with him', async (t) => {
  const w = await world(t);
  const ps = await players(w.env, 12);
  const by = byId(ps);
  for (const p of ps) give(w.env, p, 10, 0);
  assert.equal((await w.send('make', form({ team: 4 }))).field, 'team', 'not before the owner turned such cups on');
  setCfg(w.env, 'cups_teams', true);
  assert.equal((await w.send('make', form({ team: 3 }))).field, 'team');
  assert.equal(w.cup((await w.send('make', form({ team: 4 }))).cid).team, 4);
  const cid = w.make({ entry: 10, team: 4, least: 2, most: 4, start: T0 + 60 * MIN });
  for (const i of [0, 4, 8]) await w.team(cid, ps.slice(i, i + 4));
  const [row] = (await w.b.get('cups')).body.list;
  assert.deepEqual([row.team, row.n, row.waiting, row.m_in, row.held], [4, 3, 0, 120, 120]);
  clock.set(T0 + 45 * MIN);
  await w.check(cid, ...ps);
  clock.set(T0 + 60 * MIN);
  await w.push(cid, { draw: (n) => n - 1 });
  let page = await w.one(cid);
  assert.deepEqual([page.cup.team, page.cup.n, page.cup.players, page.players.map((p) => p.team)], [4, 3, 3, [0, 4, 8].flatMap((i) => Array(4).fill(ps[i].name))]);
  assert.deepEqual(page.games.map((g) => [g.a, g.a_name, g.b, g.b_name]), [[ps[4].id, ps[4].name, ps[8].id, ps[8].name]]);
  assert.ok(!w.players(cid).some((p) => JSON.stringify(page).includes(`"${p.side}"`)), 'the codes stay with the teams');
  assert.equal((await w.send('out', { cid, state: 'run', pid: ps[5].id, reason: 'unfair play' })).status, 200);
  page = await w.one(cid);
  assert.deepEqual(page.players.slice(4, 8).map((p) => [p.st, p.why, p.amt * p.held]), [['out', 'team', 10], ['out', 'admin', 10], ['out', 'team', 10], ['out', 'team', 10]]);
  await w.playAll(cid, by, () => 0);
  await w.push(cid);
  assert.deepEqual([w.cup(cid).state, w.book(cid)], ['paid', { in: 120, house: 12, prize: 108 }]);
  assert.deepEqual(ps.slice(0, 4).map((p) => wallet(w.env, p).coins), [27, 27, 27, 27]);
  w.sound();
});

describe('PAY PRIZES', () => {
  test('a cup with an entry waits for a person: one press pays all of it once; places that changed ask again', async (t) => {
    const w = await world(t);
    w.person = false;
    const ps = await players(w.env, 8);
    const by = byId(ps);
    for (const p of ps) give(w.env, p, 10, 0);
    const cid = w.make({ entry: 10, least: 4, most: 8, start: T0 + 10 * MIN });
    await w.join(cid, ...ps);
    clock.set(T0 + 10 * MIN);
    await w.push(cid);
    while (await w.playAll(cid, by, () => 0)) await w.push(cid);
    clock.add(5 * MIN);
    assert.deepEqual(await w.push(cid), [], 'nothing pays by itself, however long it takes');
    const seen = await w.one(cid);
    assert.deepEqual([seen.cup.state, seen.cup.yes, seen.players.reduce((n, p) => n + p.prize, 0), seen.book.held], ['done', 0, 72, 80]);
    w.sound();
    const of = (place) => w.players(cid).find((p) => p.place === place);
    const [first, second] = [of(1), of(2)];
    // who did not play fair is taken out: he is shown as such, his prize goes to the next, and the old page pays nobody
    assert.equal((await w.send('out', { cid, state: 'done', pid: first.pid, reason: 'unfair play' })).status, 200);
    const late = await w.send('pay', { cid, state: 'done', rev: seen.cup.rev });
    assert.deepEqual([late.status, late.err], [409, 'state']);
    assert.deepEqual([of(1).pid, of(1).prize, w.of(cid, by.get(first.pid)).st, w.of(cid, by.get(first.pid)).why, w.of(cid, by.get(first.pid)).prize], [second.pid, 47, 'out', 'admin', 0]);
    // a held prize holds all of it
    let now = await w.one(cid);
    assert.equal((await w.send('hold', { cid, state: 'done', pid: second.pid, on: true, reason: 'a look' })).status, 200);
    now = await w.one(cid);
    assert.equal((await w.send('pay', { cid, state: 'done', rev: now.cup.rev })).status, 409);
    assert.equal((await w.send('hold', { cid, state: 'done', pid: second.pid, on: false })).status, 200);
    now = await w.one(cid);
    assert.deepEqual([now.cup.state, wallet(w.env, by.get(second.pid)).coins], ['done', 0], 'let go, it still waits for the yes');
    const op = newOp();
    const both = await Promise.all([w.send('pay', { cid, state: 'done', rev: now.cup.rev }, op), w.send('pay', { cid, state: 'done', rev: now.cup.rev })]);
    assert.deepEqual(both.map((r) => r.status).sort(), [200, 409], 'two presses at once: one pays');
    const again = await w.send('pay', { cid, state: 'done', rev: now.cup.rev }, op);
    assert.ok([200, 409].includes(again.status));
    assert.deepEqual([w.cup(cid).state, wallet(w.env, by.get(second.pid)).coins, w.book(cid)], ['paid', 47, { in: 80, house: 8, prize: 72 }]);
    const logs = logRows(w.env, 'cup_pay');
    assert.deepEqual([logs.length, logs[0].target, logs[0].detail.prizes, logs[0].detail.players], [1, cid, 72, 2]);
    w.sound();
  });

  test('somebody banned after the page was loaded: that press pays nobody and is in no log, the page shows the new places, the next press pays them', async (t) => {
    const w = await world(t);
    w.person = false;
    const ps = await players(w.env, 8);
    const by = byId(ps);
    for (const p of ps) give(w.env, p, 10, 0);
    const cid = w.make({ entry: 10, least: 4, most: 8, start: T0 + 10 * MIN });
    await w.join(cid, ...ps);
    clock.set(T0 + 10 * MIN);
    await w.push(cid);
    while (await w.playAll(cid, by, () => 0)) await w.push(cid);
    const db = w.env.DB.db;
    const ban = (pid) => db.prepare("INSERT INTO player_bans (account, at, until, reason, admin, op) VALUES (?, ?, 0, 'cheat', 'owner', ?)").run(pid, Date.now(), newOp());
    const placed = () => [1, 2, 3].map((n) => w.players(cid).find((p) => p.place === n && p.st === 'in').pid);
    const [first, second, third] = placed();
    const now = () => [w.cup(cid).state, w.cup(cid).yes > 0, logRows(w.env, 'cup_pay').length, q(w.env, "SELECT pid FROM cup_book WHERE cid = ? AND kind = 'prize'", cid).length];
    // what comes in just before the batch of the change
    const before = (what) => {
      const batch = w.env.DB.batch;
      w.env.DB.batch = function (list) {
        const log = list.find((s) => s.sql.includes("'cup_pay'"));
        if (log) {
          w.env.DB.batch = batch;
          what(log.params);
        }
        return batch.call(this, list);
      };
    };
    const page = await openPage(w.env, w.b, `#/cup/${cid}`);
    const ops = () => page.calls.filter((c) => c.name === 'cups/pay').map((c) => c.body.op);

    // banned while he looks at the page. The answer of his press gets lost as well: once more it is the same change, and refused
    ban(first);
    let lose = true;
    page.lose = (name, method) => method === 'POST' && name === 'cups/pay' && lose && !(lose = false);
    await page.press('PAY PRIZES');
    await page.press('YES, PAY 72');
    assert.deepEqual([now(), w.of(cid, by.get(first)).st, placed()[0]], [['done', false, 0, 0], 'out', second]);
    await page.press('YES, PAY 72');
    assert.deepEqual([now(), page.toast().startsWith('The places have changed'), page.sheet()], [['done', false, 0, 0], true, null]);

    // banned between what is due and the change: refused too, and with the next press he is out
    await page.press('PAY PRIZES');
    assert.ok(page.text(page.sheet()).includes(by.get(second).name) && !page.text(page.sheet()).includes(by.get(first).name), 'the page shows the new places');
    before(() => ban(second));
    await page.press('YES, PAY 72');
    assert.deepEqual([now(), page.toast().startsWith('The places have changed')], [['done', false, 0, 0], true]);
    await page.press('PAY PRIZES');
    await page.press('YES, PAY 72');
    assert.deepEqual([now(), placed()[0]], [['done', false, 0, 0], third]);

    // an answer "done already" of a cup that is not paid does not pass for paid
    await page.press('PAY PRIZES');
    before(([op]) => db.prepare("INSERT INTO admin_log (at, user, action, target, detail, reason, op, tok) VALUES (1, 'owner', 'cup_pay', ?, '{}', '', ?, 'x')").run(cid, op));
    await page.press('YES, PAY 72');
    assert.deepEqual([w.cup(cid).state, page.toast()], ['done', 'Nobody is paid yet: look at the places, then press once more.']);
    db.exec("DELETE FROM admin_log WHERE tok = 'x'");

    // and now all of it at once
    await page.press('PAY PRIZES');
    await page.press('YES, PAY 72');
    assert.deepEqual([now(), page.toast(), wallet(w.env, by.get(third)).win_coins], [['paid', true, 1, 2], 'Paid.', 47]);
    assert.deepEqual([first, second].map((pid) => wallet(w.env, by.get(pid)).coins), [0, 0]);
    const sent = ops();
    assert.deepEqual([sent.length, sent[0] === sent[1], sent[2] === sent[3], new Set(sent).size], [6, true, true, 4], 'the same places: the same change; others: another one');
    w.sound();
  });

  test('who was taken out is not paid while the step that moves the others up fails: nobody is, until it did', async (t) => {
    const w = await world(t);
    w.person = false;
    const ps = await players(w.env, 4);
    const by = byId(ps);
    for (const p of ps) give(w.env, p, 10, 0);
    const cid = w.make({ entry: 10, least: 4, most: 4, start: T0 + 10 * MIN });
    await w.join(cid, ...ps);
    clock.set(T0 + 10 * MIN);
    await w.push(cid);
    while (await w.playAll(cid, by, () => 0)) await w.push(cid);
    const first = w.players(cid).find((p) => p.place === 1).pid;
    const batch = w.env.DB.batch;
    w.env.DB.batch = function (list) {
      if (list.some((s) => s.sql.includes('SET place = (SELECT'))) throw new Error('a step that fails');
      return batch.call(this, list);
    };
    t.mock.method(console, 'error', () => {});
    assert.equal((await w.send('out', { cid, state: 'done', pid: first, reason: 'unfair play' })).status, 200);
    const { rev } = w.cup(cid);
    const r = await w.send('pay', { cid, state: 'done', rev });
    assert.deepEqual([r.status, r.err, w.cup(cid).state, w.cup(cid).yes, logRows(w.env, 'cup_pay').length], [409, 'state', 'done', 0, 0]);
    w.env.DB.batch = batch;
    assert.equal((await w.send('pay', { cid, state: 'done', rev })).status, 409, 'these are other places than he saw');
    assert.equal((await w.send('pay', { cid, state: 'done', rev: w.cup(cid).rev })).status, 200);
    assert.deepEqual([w.cup(cid).state, wallet(w.env, by.get(first)).coins, w.book(cid)], ['paid', 0, { in: 40, house: 4, prize: 36 }]);
    w.sound();
  });

  test('the list says of each cup what came in, went back, was paid and is held, and which one waits for a yes', async (t) => {
    const w = await world(t);
    w.person = false;
    const ps = await players(w.env, 10);
    const by = byId(ps);
    for (const p of ps) give(w.env, p, 40, 0);
    const start = T0 + 10 * MIN;
    const [first, second, free] = [w.make({ name: 'FIRST CUP', entry: 10, least: 4, most: 8, start }), w.make({ name: 'SECOND CUP', entry: 20, least: 4, most: 8, start: start + MIN }), w.make({ name: 'FREE CUP', entry: 0, least: 2, most: 8, start: start + 2 * MIN })];
    await w.join(first, ...ps.slice(0, 9));
    await w.join(second, ...ps.slice(0, 3));
    await w.join(free, ...ps.slice(0, 2));
    assert.equal((await w.do(ps[8], first, 'leave')).status, 200);
    const money = async (view) => {
      const { list, counts } = (await w.b.get('cups', view ? { view } : {})).body;
      return [counts.asks, list.map((c) => [c.name, c.phase, c.m_in, c.m_back, c.m_prize, c.m_house, c.held])];
    };
    assert.deepEqual(await money(), [0, [['FIRST CUP', 'check', 90, 10, 0, 0, 80], ['SECOND CUP', 'check', 60, 0, 0, 0, 60], ['FREE CUP', 'check', 0, 0, 0, 0, 0]]]);
    clock.set(start + 2 * MIN);
    await w.push(second);
    for (const cid of [first, free]) {
      await w.push(cid);
      while (await w.playAll(cid, by, () => 0)) await w.push(cid);
    }
    assert.deepEqual(await money(), [1, [['FIRST CUP', 'done', 90, 10, 0, 0, 80]]]);
    const page = (await openPage(w.env, w.b, '#/cups')).text();
    for (const x of ['PRIZES WAIT FOR YOUR YES', '1 cup is played to the end', 'LOOK AT THE PLACES AND PAY', 'MONEY IN', 'HELD NOW']) assert.ok(page.includes(x), x);
    assert.equal((await w.send('pay', { cid: first, state: 'done', rev: w.cup(first).rev })).status, 200);
    assert.deepEqual(await money('over'), [0, [['FREE CUP', 'paid', 0, 0, 0, 0, 0], ['SECOND CUP', 'off', 60, 60, 0, 0, 0], ['FIRST CUP', 'paid', 90, 10, 72, 8, 0]]]);
    w.sound();
  });

  test('a free cup has nothing to pay and is over at once; a wrong number is refused', async (t) => {
    const w = await world(t);
    const ps = await players(w.env, 2);
    const by = byId(ps);
    const cid = w.make({ entry: 0, least: 2, most: 4, start: T0 + 10 * MIN });
    await w.join(cid, ...ps);
    clock.set(T0 + 10 * MIN);
    await w.push(cid);
    while (await w.playAll(cid, by, () => 0)) await w.push(cid);
    assert.equal(w.cup(cid).state, 'paid');
    assert.equal((await w.send('pay', { cid, state: 'done', rev: 'x' })).status, 400);
    assert.equal((await w.send('pay', { cid, state: 'paid', rev: w.cup(cid).rev })).status, 409);
    w.sound();
  });
});

test('HOLD whose answer got lost, LET IT GO, HOLD once more with the same words: the prize is held', async (t) => {
  const w = await world(t);
  const ps = await players(w.env, 2);
  for (const p of ps) give(w.env, p, 10, 0);
  const cid = w.make({ entry: 10, least: 2, most: 4, start: T0 + 10 * MIN });
  await w.join(cid, ...ps);
  clock.set(T0 + 10 * MIN);
  await w.push(cid);
  const page = await openPage(w.env, w.b, `#/cup/${cid}`);
  const row = () => [...page.doc.querySelectorAll('.entry')].find((x) => page.text(x).startsWith(ps[0].name) && page.names(x).includes('TAKE OUT'));
  const hold = async () => {
    await page.press('HOLD THE PRIZE', row());
    page.type('REASON', 'checking');
    await page.press('YES, HOLD IT');
    return w.of(cid, ps[0]).hold;
  };
  let lose = true;
  page.lose = (name, method) => method === 'POST' && name === 'cups/hold' && lose && !(lose = false);
  assert.equal(await hold(), 1, 'done on the server; the page heard nothing');
  await page.press('CANCEL');
  await page.press('LET THE PRIZE GO', row());
  await page.press('YES, LET IT GO');
  assert.equal(w.of(cid, ps[0]).hold, 0);
  assert.equal(await hold(), 1, 'a new hold');
});

describe('a question about a cup', () => {
  test('it keeps the cup he picked, and the panel shows it; a cup of others is left out; without the tables it goes through all the same', async (t) => {
    const w = await world(t, { support: true });
    const ps = await players(w.env, 4);
    const by = byId(ps);
    for (const p of ps) give(w.env, p, 20, 0);
    const cid = w.make({ entry: 20, least: 2, most: 4, start: T0 + 10 * MIN });
    await w.join(cid, ...ps.slice(0, 3));
    const ask = async (p, words, ref = cid) => {
      const r = await post(w.env, p, '/v1/support/send', { topic: 'room', words, ver: 40, device: 'Test phone', ref });
      assert.equal(r.status, 200, JSON.stringify(r.body));
      return r.body.id;
    };
    const refOf = (id) => q1(w.env, 'SELECT ref FROM support_tickets WHERE id = ?', id).ref;
    const id = await ask(ps[0], 'Where is my entry?');
    assert.deepEqual([refOf(id), refOf(await ask(ps[3], 'What about this cup?'))], [cid, '']);
    let a = (await w.b.get('ticket', { id })).body.about;
    assert.deepEqual([a.kind, a.ref, a.name, a.state, a.entry, a.st, a.place, a.prize], ['cup', cid, w.cup(cid).name, 'open', 20, 'in', 0, 0]);
    clock.set(T0 + 10 * MIN);
    await w.push(cid);
    while (await w.playAll(cid, by, (x, y) => (ps.indexOf(x) < ps.indexOf(y) ? 0 : 1))) await w.push(cid);
    a = (await w.b.get('ticket', { id })).body.about;
    assert.deepEqual([a.state, a.place, a.prize, a.ended > 0], ['paid', 1, 54, true]);
    const page = await openPage(w.env, w.b, `#/ticket/${id}`);
    assert.match(page.text(), new RegExp(`THE CUP ${w.cup(cid).name} OVER This player: in, place 1, prize 54\\. ENTRY 20 `));
    assert.ok([...page.doc.querySelectorAll('a')].some((x) => x.getAttribute('href') === `#/cup/${cid}`));
    for (const x of ['cup_book', 'cup_games', 'cup_players', 'cups']) w.env.DB.db.exec(`DROP TABLE ${x}`);
    clock.add(MIN);
    const late = await ask(ps[1], 'And where is mine, please?');
    assert.equal(refOf(late), '', 'the message is there, without the cup');
    assert.deepEqual((await w.b.get('ticket', { id })).body.about, { kind: 'room', ref: cid, gone: true });
  });
});

describe('WITHDRAWALS: the review marks see the cups', () => {
  // He signs up with the others, everybody checks in, and the cup is played: `win(a, b)` as playAll has it; `absent`: they never come
  // to a match. The prizes are paid.
  const cup = async (w, ps, { win = () => 0, absent = [], draw = null, ...o } = {}) => {
    const by = byId(ps);
    const cid = w.make({ entry: 10, least: 2, most: 8, start: Date.now() + HOUR, ...o });
    if (o.team === 4) for (let i = 0; i < ps.length; i += 4) await w.team(cid, ps.slice(i, i + 4));
    else await w.join(cid, ...ps);
    clock.add(45 * MIN);
    await w.check(cid, ...ps);
    clock.set(w.cup(cid).start);
    await w.push(cid, draw ? { draw } : {});
    while (w.cup(cid).state === 'run') {
      const open = w.games(cid).filter((g) => g.state === 'call');
      assert.ok(open.length);
      clock.add(CUP.LATE_MS - 5 * SEC);
      for (const g of open.filter((x) => w.sides(x).some((side) => absent.includes(by.get(side[0]))))) {
        for (const pid of w.sides(g).flat()) if (!absent.includes(by.get(pid))) await w.door(by.get(pid), g.gid);
      }
      const here = open.filter((x) => !w.sides(x).some((side) => absent.includes(by.get(side[0]))));
      for (const g of here) for (const pid of w.sides(g).flat()) await w.door(by.get(pid), g.gid);
      clock.add(6 * SEC);   // (who is at the door when the three minutes are over has the match)
      for (const g of here) await w.report(g.gid, { win: win(...w.sides(g).map(([first]) => by.get(first))) });
      await w.push(cid);
    }
    assert.equal(w.cup(cid).state, 'paid', w.cup(cid).why);
    return cid;
  };
  const he = (p) => (a) => (a === p ? 0 : 1);
  const asks = async (w, p) => {
    give(w.env, p, 0, 100);
    const r = await post(w.env, p, '/v1/withdraw', { upi: 'winner@testbank', amount: 100 });
    assert.equal(r.status, 200, JSON.stringify(r.body));
    return async () => {
      let list = await w.b.get('withdrawals');
      if (list.status === 401) list = (await w.b.login(), await w.b.get('withdrawals'));   // (the cups took hours)
      return list.body.list.find((x) => x.wid === r.body.wid);
    };
  };

  test('who lost matches to him, what came from players who never bought, gifts from a loser; a gift from the others of a cup is none', async (t) => {
    const w = await world(t);
    const [p, x, y, z] = await players(w.env, 4);
    for (const one of [p, x, y, z]) bought(w.env, one, 100);
    q(w.env, 'UPDATE accounts SET bought_paise = 1000 WHERE id != ?', x.id);   // (x: his coins were bought by nobody)
    for (let i = 0; i < 2; i++) await cup(w, [p, x], { win: he(p) });
    const row = await asks(w, p);
    let r = await row();
    assert.deepEqual([r.won, r.won_free, r.loser, r.no_shows, r.marks], [36, 18, { pid: x.id, name: x.name, n: 2 }, 0, []], 'twice is not three times, and 18 coins are few');
    // four players: he meets two of the others; the pot has 40, a quarter of it from the one who never bought
    const four = await cup(w, [p, x, y, z], { win: he(p) });
    const beaten = w.games(four).filter((g) => [g.a, g.b].includes(p.id)).map((g) => (g.a === p.id ? g.b : g.a));
    assert.equal(beaten.length, 2);
    r = await row();
    const prize = w.of(four, p).prize;
    assert.deepEqual([r.won, r.won_free, r.loser.n], [36 + prize, 18 + Math.floor(prize / 4), beaten.includes(x.id) ? 3 : 2]);
    // a third match against him
    if (!beaten.includes(x.id)) await cup(w, [p, x], { win: he(p) });
    assert.deepEqual([(await row()).loser.n, (await row()).marks], [3, ['same_loser']]);
    // a gift: from one who lost to him, or from the one of that cup he never met
    const gift = async (from, op) => assert.equal((await post(w.env, from, '/v1/gift', { to: p.id, amount: 5, op })).status, 200);
    const never = [y, z].find((o) => !beaten.includes(o.id));
    if (never) await gift(never, 'cup_gift_1_0123456789');
    assert.equal((await row()).gifts_losers, 0);
    await gift([y, z].find((o) => beaten.includes(o.id)), 'cup_gift_2_0123456789');
    assert.deepEqual([(await row()).gifts_losers, (await row()).marks], [5, ['same_loser', 'gift_loser']]);
    w.env.COLLUSION_RULES = JSON.stringify({ same_loser: 0, gift_loser: 0, free_min: 1, free_pct: 30 });
    assert.deepEqual((await row()).marks, ['free_coins']);
    delete w.env.COLLUSION_RULES;
    // a month later nothing of it is left
    clock.add(31 * 24 * HOUR);
    r = await row();
    assert.deepEqual([r.won, r.won_free, r.loser, r.gifts_losers, r.no_shows, r.marks], [0, 0, null, 0, 0, []]);
    q(w.env, 'UPDATE accounts SET bought_paise = 0');   // (there was no order: the audit)
    w.sound();
  });

  test('a cup he won without one match played counts as nobody there; one he played a match in does not', async (t) => {
    const w = await world(t);
    const [p, x, y] = await players(w.env, 3);
    for (const one of [p, x, y]) give(w.env, one, 100, 0);
    const three = await cup(w, [y, p, x], { win: he(p), absent: [x], draw: (n) => n - 1 });   // (y has a free pass into the final)
    assert.deepEqual(w.games(three).map((g) => g.why), ['late', 'played']);
    const row = await asks(w, p);
    assert.deepEqual([(await row()).no_shows, (await row()).marks], [0, []]);
    await cup(w, [p, x], { absent: [x] });
    assert.deepEqual([(await row()).no_shows, (await row()).marks], [1, ['no_show']]);
    const page = await openPage(w.env, w.b, '#/withdrawals');
    assert.match(page.text(page.doc.querySelector('.wd')), /CHECK 1 win in 30 days with nobody of the other side in the match/);
    w.sound();
  });

  test('a cup of teams: each of the four who lost; a prize that went to the phone he restored his coins on; before the cups: as ever', async (t) => {
    const w = await world(t);
    const ps = await players(w.env, 9);
    for (const one of ps) give(w.env, one, 100, 0);
    const [p, , , , x] = ps;
    const phone = ps.pop();
    const cid = await cup(w, ps, { win: he(p), team: 4 });
    const row = await asks(w, p);
    let r = await row();
    assert.deepEqual([r.won, r.won_free, r.loser.n, ps.slice(4).map((o) => o.id).includes(r.loser.pid)], [w.of(cid, p).prize, Math.floor((w.of(cid, p).prize * 7) / 8), 1, true]);
    // his coins on another phone, in the middle of a cup: the prize goes there, and what he won there counts for that phone's request
    const by = byId(ps);
    const two = w.make({ entry: 10, least: 2, most: 4, start: Date.now() + 10 * MIN });
    await w.join(two, p, x);
    clock.set(w.cup(two).start);
    await w.push(two);
    await w.playAll(two, by, he(p));
    const code = (await post(w.env, p, '/v1/recovery/new', {})).body.recovery;
    assert.equal((await post(w.env, phone, '/v1/recover', { code })).status, 200);
    await w.push(two);
    assert.equal(w.cup(two).state, 'paid');
    r = await (await asks(w, phone))();
    assert.equal(r.won, 18);
    assert.ok(r.loser.n >= 1 && [x.id, ...ps.slice(5).map((o) => o.id)].includes(r.loser.pid));
    for (const name of ['cups', 'cup_players', 'cup_games', 'cup_book']) w.env.DB.db.exec(`DROP TABLE ${name}`);
    assert.deepEqual([(await w.b.get('withdrawals')).status, (await row()).loser, (await row()).no_shows], [200, null, 0]);
  });
});
