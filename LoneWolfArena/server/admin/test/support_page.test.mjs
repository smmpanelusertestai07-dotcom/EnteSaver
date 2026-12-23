// The pages SUPPORT and TICKET as an admin has them in front of him (page.mjs: ui/panel.js in the
// document stand-in against the Worker's own API): what the players write is shown as text; the
// menus and HOME say how many wait; a ticket shows its talk, its player and what it is about in plain
// words; a ready answer is put into the box to be changed; SEND ANSWER, SEND AND CLOSE and CLOSE ask
// once more, are done once, and never over an answer or a message the page did not show.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { after, before, describe, test } from 'node:test';
import { CLAIM_WAIT } from '../../src/config.js';
import { SUPPORT_TABLES, TOPICS } from '../../src/support.js';
import {
  MIN, Player, T0, audit, buyCoins, challenge, clock, fakePay, get, give, hello, makeKeys, players, post, q, q1, startWith,
} from '../../test/helpers.mjs';
import { ANSWER_MAX, READY } from '../src/support.js';
import { adminEnv, loggedIn, logRows, newOp } from './helpers.mjs';
import { openPage } from './page.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(60);
});
after(() => clock.restore());

const HOUR = 60 * MIN;
const DAY = 24 * HOUR;
const MARKUP = '<img src=x onerror=alert(1)>';
const js = readFileSync(new URL('../ui/panel.js', import.meta.url), 'utf8');
const css = readFileSync(new URL('../ui/panel.css', import.meta.url), 'utf8');

const fresh = (cfg = {}) => {
  clock.set(T0);
  return adminEnv({}, { signup_bonus: 0, withdraw_min_bought: 0, support: true, ...cfg });
};
const write = async (env, p, o = {}) => {
  const r = await post(env, p, '/v1/support/send', { topic: 'payment', words: 'My coins are not there yet.', ver: 40, device: 'Test phone', ...o });
  assert.equal(r.status, 200, JSON.stringify(r.body));
  return r.body.id;
};
const mine = async (env, p) => (await get(env, p, '/v1/support')).body.tickets;
const answers = (env) => q(env, "SELECT ticket, words FROM support_msgs WHERE who = 'team' ORDER BY n").map((m) => [m.ticket, m.words]);
const stateOf = (env, id) => q1(env, 'SELECT state FROM support_tickets WHERE id = ?', id).state;
// every element `sub` inside the first one `sel`
const inside = (page, sel, sub) => [...page.doc.querySelector(sel).querySelectorAll(sub)];
// the box for the answer, what the admin types into it, and the ready answer he picks
const box = (page) => page.doc.querySelector('textarea');
const type = (page, text) => {
  box(page).value = text;
  box(page).dispatchEvent({ type: 'input' });
};
const ready = (page) => page.doc.querySelector('select');
const pick = (page, title) => {
  const s = ready(page);
  s.value = READY.find((r) => r.title === title).key;
  s.dispatchEvent({ type: 'change' });
};
const refresh = async (page) => {
  inside(page, '.bar', 'button').find((x) => x.getAttribute('aria-label') === 'Refresh this page').click();
  await page.settle();
};
// the menus' number next to SUPPORT ('' while it is hidden)
const inMenu = (page) => {
  const c = inside(page, '.side', 'a').find((a) => a.getAttribute('href') === '#/support').querySelector('.count');
  return c.hidden ? '' : c.textContent;
};
const bubbles = (page) => [...page.doc.querySelectorAll('.say')].map((x) => [x.classList.contains('say-team') ? 'team' : 'player', x.querySelector('.say-words').textContent]);
const links = (page, el = page.doc.documentElement) => [...el.querySelectorAll('a')].map((a) => a.getAttribute('href'));
const cardOf = (page, title) => [...page.doc.querySelectorAll('.card')].find((c) => page.text(c).startsWith(title));

test("the topics are the server's, in its order; the pages are in the menus", () => {
  const table = /\n {2}const TOPIC_TEXT = \{\n([\s\S]*?)\n {2}\};/.exec(js)[1];
  assert.deepEqual([...table.matchAll(/^ {4}(\w+): '[^'\n]+',$/gm)].map((m) => m[1]), TOPICS);
  assert.match(js, /\n {4}\['withdrawals', 'WITHDRAWALS', 'withdraw'\],\n {4}\['support', 'SUPPORT', 'chat'\],\n/, 'the side bar');
  assert.match(js, /\n {2}const MORE = \[\n {4}\['support', 'SUPPORT', 'chat', '[^'\n]+'\],\n/, 'the first of MORE');
});

describe('SUPPORT', () => {
  test('who waits longest is first, his words are text; the menu and the tabs say how many; ANSWERED and CLOSED', async () => {
    const env = fresh();
    const [first, second] = [new Player(MARKUP.slice(0, 16)), new Player('Second')];
    await hello(env, first);
    await hello(env, second);
    const id = await write(env, first, { words: `${MARKUP}\nWhere are my coins?` });
    clock.add(30 * HOUR);
    const other = await write(env, second, { topic: 'idea', words: 'A map with a river, please.' });
    clock.add(HOUR);
    const b = await loggedIn(env);
    let page = await openPage(env, b, '#/support');
    const rows = () => [...page.doc.querySelectorAll('a.row')];
    assert.deepEqual(rows().map((r) => r.getAttribute('href')), [`#/ticket/${id}`, `#/ticket/${other}`]);
    assert.match(page.text(rows()[0]), /^< <img src=x onerr PAYMENT #1 31 h <img src=x onerror=alert\(1\)> Where are my coins\? Waiting since /);
    assert.deepEqual(rows().map((r) => r.querySelector('.badge').className), ['badge b-bad', 'badge b-warm'], 'red after a day');
    assert.equal(inMenu(page), '2');
    assert.match(page.text(page.doc.querySelector('.seg')), /^WAITING 2 ANSWERED 0 CLOSED$/);
    assert.deepEqual(inside(page, '.chips', 'a').map((a) => a.getAttribute('href')).slice(0, 3), ['#/support', '#/support?topic=payment', '#/support?topic=withdraw']);

    page = await openPage(env, b, '#/support?topic=idea');
    assert.deepEqual(rows().map((r) => r.getAttribute('href')), [`#/ticket/${other}`]);
    assert.ok(links(page, page.doc.querySelector('.seg')).includes('#/support?view=answered&topic=idea'), 'the topic stays with the next tab');
    page = await openPage(env, b, '#/support?topic=room');
    assert.ok(page.texts().includes('NONE ABOUT THIS'));

    const seen = (await b.get('ticket', { id })).body.seen;
    assert.equal((await b.post('support/answer', { id, seen, text: 'They are there now.', close: false, op: newOp() })).status, 200);
    page = await openPage(env, b, '#/support?view=answered');
    assert.match(page.text(rows()[0]), /PAYMENT #1 NOT READ YET They are there now\. Answered .+, 2 messages$/);
    assert.equal(inMenu(page), '1');
    const seen2 = (await b.get('ticket', { id: other })).body.seen;
    assert.equal((await b.post('support/close', { id: other, seen: seen2, op: newOp() })).status, 200);
    page = await openPage(env, b, '#/support?view=closed');
    assert.match(page.text(rows()[0]), /IDEA #2 A map with a river, please\. Closed by owner \d/);
    page = await openPage(env, b, '#/support');
    assert.ok(page.texts().includes('NOBODY IS WAITING'));
    assert.equal(inMenu(page), '', 'no number when nobody waits');
  });

  test('a long list: fifty at a time, and LOAD MORE brings the rest of the same tab and topic', async () => {
    const env = fresh();
    const [p] = await players(env, 1);
    const put = env.DB.db.prepare('INSERT INTO support_tickets (pid, topic, at, upd, since) VALUES (?, ?, ?, ?, ?)');
    const say = env.DB.db.prepare("INSERT INTO support_msgs (ticket, who, at, words) VALUES (?, 'me', ?, 'Where are my coins?')");
    for (let i = 0; i < 54; i++) {
      const at = T0 - i * MIN;
      say.run(put.run(p.id, i % 18 ? 'payment' : 'idea', at, at, at).lastInsertRowid, at);
    }
    const page = await openPage(env, await loggedIn(env), '#/support?topic=payment');
    const shown = () => [...page.doc.querySelectorAll('a.row')].map((r) => Number(r.getAttribute('href').split('/').at(-1)));
    const all = q(env, "SELECT id FROM support_tickets WHERE topic = 'payment' ORDER BY since").map((t) => t.id);
    assert.equal(all.length, 51);
    assert.deepEqual(shown(), all.slice(0, 50));
    inside(page, '.more', 'button').find((x) => x.textContent === 'LOAD MORE').click();
    await page.settle();
    assert.deepEqual(shown(), all, 'the longest wait first, the last one at the end, no other topic');
    assert.ok(page.texts().includes('All 51 shown.'));
    assert.match(page.text(page.doc.querySelector('.seg')), /^WAITING 54 /, 'the tab counts every topic');
  });

  test('HOME and the phone\'s MORE say how many wait', async () => {
    const env = fresh();
    const [a, c] = await players(env, 2);
    await write(env, a);
    clock.add(3 * HOUR);
    await write(env, c);
    const b = await loggedIn(env);
    let page = await openPage(env, b, '#/home');
    const act = [...page.doc.querySelectorAll('a.act')].find((x) => page.text(x).startsWith('SUPPORT TICKETS WAITING'));
    assert.ok(act, 'a line of its own');
    assert.equal(act.getAttribute('href'), '#/support');
    assert.match(page.text(act), /^SUPPORT TICKETS WAITING 2 The first since /);
    const [more] = inside(page, '.tabbar', 'button');
    assert.equal(page.text(more), 'MORE 2');
    more.click();
    await page.settle();
    assert.match(page.text([...page.sheet().querySelectorAll('a')].find((x) => page.text(x).startsWith('SUPPORT'))), /^SUPPORT What players write to you 2$/);
    // nobody waits: HOME says so with the rest; before migration 0022 it says nothing of it
    env.DB.db.exec("UPDATE support_tickets SET state = 'answered'");
    page = await openPage(env, b, '#/home');
    assert.ok(page.texts().includes('No withdrawals waiting, no payments to refund, nobody waits in SUPPORT.'), page.texts().join(' | '));
    for (const t of SUPPORT_TABLES) env.DB.db.exec(`DROP TABLE ${t}`);
    page = await openPage(env, b, '#/home');
    assert.ok(page.texts().includes('No withdrawals waiting, no payments to refund.'));
    assert.equal(inMenu(page), '');
  });

  test('before migration 0022, and while the setting is off, both pages say so', async () => {
    const env = fresh();
    const [p] = await players(env, 1);
    const id = await write(env, p);
    env.DB.db.exec("UPDATE config SET v = 'false' WHERE k = 'support'");
    clock.add(MIN);
    const b = await loggedIn(env);
    for (const hash of ['#/support', `#/ticket/${id}`]) {
      const page = await openPage(env, b, hash);
      assert.ok(page.texts().includes('SUPPORT IS OFF IN THE GAME'), hash);
      assert.ok(links(page).includes('#/settings?key=support'), hash);
    }
    for (const t of SUPPORT_TABLES) env.DB.db.exec(`DROP TABLE ${t}`);
    for (const hash of ['#/support', `#/ticket/${id}`]) {
      const page = await openPage(env, b, hash);
      assert.ok(page.texts().includes('SUPPORT IS NOT SET UP'), hash);
      assert.equal(box(page), null, hash);
    }
  });
});

describe('TICKET: the talk, the player, what it is about', () => {
  test('the talk as it went, whose words they are, not read yet; the player with his phone and his wallets', async () => {
    const env = fresh();
    const [p] = await players(env, 1);
    give(env, p, 40, 25);
    const id = await write(env, p, { topic: 'bug', words: `The door is stuck.\n${MARKUP}`, ver: 41, device: 'Some Phone 12' });
    const b = await loggedIn(env);
    clock.add(MIN);
    const { seen } = (await b.get('ticket', { id })).body;
    assert.equal((await b.post('support/answer', { id, seen, text: 'On which map?', close: false, op: newOp() })).status, 200);
    const page = await openPage(env, b, `#/ticket/${id}`);
    assert.deepEqual(bubbles(page), [['player', `The door is stuck.\n${MARKUP}`], ['team', 'On which map?']]);
    const [his, ours] = [...page.doc.querySelectorAll('.say')].map((x) => page.text(x.querySelector('.meta')));
    assert.ok(his.startsWith(p.name) && !his.includes('not read yet'), his);
    assert.match(ours, /^owner .* not read yet$/);
    const talk = page.text(cardOf(page, 'BUG'));
    assert.match(talk, new RegExp(`^BUG ANSWERED Ticket #${id} of ${p.name} Closes by itself on .+ if the player writes no more\\. `));
    const all = page.text();
    for (const t of ['PHONE Some Phone 12', 'GAME code 41', 'BANS None now', 'SPENT ON COINS ₹0', 'DIAMONDS 25']) assert.ok(all.includes(t), t);
    assert.ok(links(page).includes(`#/user/${p.id}`), 'his PLAYER page');
    assert.ok(!all.includes('WHAT IT IS ABOUT'), 'a bug is about no order');
    // the player reads it: the mark goes
    assert.equal((await post(env, p, '/v1/support/read', { id })).status, 200);
    await refresh(page);
    assert.ok(!page.text().includes('not read yet'));
    for (const [hash, says] of [['#/ticket/x', 'That is not the number of a ticket.'], ['#/ticket/999', 'No such ticket. A ticket goes with its account, and 90 days after it was closed.']]) {
      const bad = await openPage(env, b, hash);
      assert.ok(bad.texts().includes(says), `${hash}: ${bad.texts().join(' | ')}`);
    }
  });

  test('his words stay in their own box, in the list and in the talk, however high a font stacks their accents', () => {
    for (const name of ['say-line', 'say-words']) {
      const rule = new RegExp(`\\n\\.${name} \\{([^}]*)\\}`).exec(css);
      assert.match(rule?.[1] ?? '', /\boverflow: hidden;/, name);
    }
  });

  test('the order: its state in words and the way to it; none picked: the way to all of his', async () => {
    const env = fresh();
    const [p] = await players(env, 1);
    env.TRANZUPI_KEY = 'k-test';
    const gw = fakePay();
    try {
      const { oid } = await buyCoins(env, p, 'p10', gw);
      const id = await write(env, p, { ref: oid });
      const none = await write(env, p, { words: 'I paid twice, I think.' });
      const b = await loggedIn(env);
      let page = await openPage(env, b, `#/ticket/${id}`);
      assert.match(page.text(cardOf(page, 'THE COIN ORDER')), /^THE COIN ORDER ₹10 PENDING The player reads: “.{10,}” COINS 10 coins MADE .+ OPEN THE ORDER$/);
      assert.ok(links(page).includes(`#/tx?tab=orders&q=${oid}`));
      gw.status[oid] = 'SUCCESS';
      assert.equal((await get(env, p, `/v1/buy/${oid}`)).body.state, 'paid');
      page = await openPage(env, b, `#/ticket/${id}`);
      assert.match(page.text(cardOf(page, 'THE COIN ORDER')), new RegExp(`^THE COIN ORDER ₹10 PAID .* MADE .+ PAID .+ UTR UTR${oid.slice(-6)} OPEN THE ORDER$`));
      page = await openPage(env, b, `#/ticket/${none}`);
      const about = cardOf(page, 'WHAT IT IS ABOUT');
      assert.match(page.text(about), /picked no certain one in the game\. THEIR COIN ORDERS$/);
      assert.deepEqual(links(page, about), [`#/user/${p.id}`]);
      // his other tickets, each a link
      assert.ok(links(page).includes(`#/ticket/${id}`));
      audit(env);
      env.DB.db.prepare('DELETE FROM pay_orders').run();
      page = await openPage(env, b, `#/ticket/${id}`);
      assert.match(page.text(cardOf(page, 'WHAT IT IS ABOUT')), new RegExp(`${oid} is not there any more\\.$`));
    } finally {
      gw.restore();
    }
  });

  test('the withdrawal: it waits, someone is paying it, how it ended', async () => {
    const env = fresh();
    const [p] = await players(env, 1);
    give(env, p, 0, 200);
    const { wid } = (await post(env, p, '/v1/withdraw', { upi: 'me@ybl', amount: 100 })).body;
    const id = await write(env, p, { topic: 'withdraw', ref: wid });
    const b = await loggedIn(env);
    const card = async () => {
      const page = await openPage(env, b, `#/ticket/${id}`);
      const c = cardOf(page, 'THE WITHDRAWAL');
      return [page.text(c), links(page, c)];
    };
    let [says, to] = await card();
    assert.match(says, /^THE WITHDRAWAL ₹100 WAITING Nobody pays it yet\..* DIAMONDS 100 diamonds ASKED .+ OPEN WITHDRAWALS$/);
    assert.deepEqual(to, ['#/withdrawals']);
    assert.equal((await b.post('withdrawals/claim', { wid, op: newOp() })).status, 200);
    assert.match((await card())[0], /WAITING owner is paying it \(since /);
    clock.add(CLAIM_WAIT);
    await b.login(); // (a session ends after two hours without a request)
    assert.match((await card())[0], /WAITING Nobody pays it yet\./, 'a claim holds for its time only, as on WITHDRAWALS');
    assert.equal((await b.post('withdrawals/answer', { wid, action: 'rejected', note: 'wrong name', op: newOp() })).status, 200);
    [says, to] = await card();
    assert.match(says, /^THE WITHDRAWAL ₹100 REJECTED .*wrong name/);
    assert.deepEqual(to, [`#/tx?ref=${wid}`]);
  });

  test('the room: how it stands, how he did in it, why it ended without a winner', async () => {
    const env = fresh();
    const [p, other] = await players(env, 2);
    give(env, p, 50, 0);
    give(env, other, 50, 0);
    const tid = await challenge(env, p, [other], { fee: 10, name: 'EVENING ROOM' });
    const id = await write(env, p, { topic: 'room', ref: tid });
    const b = await loggedIn(env);
    const card = async () => {
      const page = await openPage(env, b, `#/ticket/${id}`);
      const c = cardOf(page, 'THE PAID ROOM');
      return [page.text(c), links(page, c)];
    };
    let [says, to] = await card();
    assert.match(says, /^THE PAID ROOM EVENING ROOM OPEN This player: joined\. FEE 10, 1 v 1 CODE 123456 MADE /);
    assert.deepEqual(to, [`#/tx?ref=${tid}`, '#/rooms?state=open']);
    await startWith(env, p, tid, [[p, 0], [other, 1]]);
    assert.match((await card())[0], /RUNNING This player: playing\./);
    assert.equal((await b.post('rooms/refund', { tid, reason: 'it broke', op: newOp() })).status, 200);
    [says, to] = await card();
    assert.match(says, /REFUNDED This player: refunded\. No winner: [A-Za-z ]+/);
    assert.deepEqual(to, [`#/tx?ref=${tid}`]);
  });

  test('who cannot read an answer: blocked, moved, deleted; his bans', async () => {
    const env = fresh();
    const [p] = await players(env, 1);
    const id = await write(env, p);
    const b = await loggedIn(env);
    env.DB.db.prepare("INSERT INTO player_bans (account, at, until, reason, note, admin, op, lifted) VALUES (?, ?, 0, 'name', 'bad name', 'owner', 'o1', 0)").run(p.id, T0);
    env.DB.db.prepare('UPDATE accounts SET closed = 1, blocked = 1 WHERE id = ?').run(p.id);
    let page = await openPage(env, b, `#/ticket/${id}`);
    assert.ok(page.texts().includes('A blocked player cannot open SUPPORT in the game: they read no answer until you UNBLOCK them.'));
    assert.match(page.text(), /BANS Banned for good/);
    assert.ok(links(page).includes(`#/report/${p.id}`));
    const to = 'ab'.repeat(16);
    env.DB.db.prepare('UPDATE accounts SET blocked = 0, moved_to = ? WHERE id = ?').run(to, p.id);
    page = await openPage(env, b, `#/ticket/${id}`);
    assert.ok(page.texts().includes('MOVED TO A NEW PHONE'));
    assert.ok(links(page).includes(`#/user/${to}`));
    env.DB.db.prepare('DELETE FROM accounts WHERE id = ?').run(p.id);
    page = await openPage(env, b, `#/ticket/${id}`);
    assert.ok(page.texts().includes('This account is not there any more: nobody reads an answer.'));
    assert.ok(page.text().includes(`deleted player ${p.id.slice(0, 8)}`));
  });
});

describe('TICKET: the answer', () => {
  const setup = async (o) => {
    const env = fresh();
    const [p, other] = await players(env, 2);
    const id = await write(env, p, o);
    clock.add(HOUR);
    const b = await loggedIn(env);
    return { env, p, other, id, b, page: await openPage(env, b, `#/ticket/${id}`) };
  };

  test('a ready answer goes into the box to be changed; below words of his own; what to do first is said', async () => {
    const { env, page } = await setup();
    const first = READY.filter((r) => r.topics.includes('payment'));
    assert.deepEqual([...ready(page).querySelectorAll('option')].map((x) => x.textContent).slice(0, 3), ['PICK ONE, THEN CHANGE IT', ...first.map((r) => r.title)]);
    pick(page, 'COINS NOT THERE YET');
    assert.equal(box(page).value, READY[0].text);
    assert.equal(ready(page).value, '', 'ready for the next pick');
    pick(page, 'WRONG UPI ID OR NAME');
    const upi = READY.find((r) => r.key === 'wd_upi');
    assert.equal(box(page).value, upi.text, 'in place of the one nobody changed');
    assert.ok(page.texts().includes(upi.note));
    type(page, 'Hello Priya.');
    pick(page, 'BUG NOTED, THANK YOU');
    assert.equal(box(page).value, `Hello Priya.\n\n${READY.find((r) => r.key === 'bug').text}`);
    assert.ok(!page.texts().includes(upi.note), 'the note of the other one is gone');
    assert.ok(page.texts().includes(`${[...box(page).value].length} of ${ANSWER_MAX}`));
    assert.deepEqual(answers(env), [], 'nothing is sent by itself');
  });

  test('SEND ANSWER: the words as he will read them, YES once; the page shows it and the menu counts it off', async () => {
    const { env, p, id, page } = await setup();
    assert.equal(inMenu(page), '1');
    await page.press('SEND ANSWER');
    assert.ok(!page.sheet() && page.texts().includes('Write the answer first, or pick a ready one.'));
    type(page, `  Your coins are there now.\n\n${MARKUP}  `);
    await page.press('SEND ANSWER');
    assert.equal(page.sheet().querySelector('.say-words').textContent, `Your coins are there now.\n\n${MARKUP}`);
    assert.match(page.text(page.sheet()), /The ticket stays open for a reply\./);
    assert.deepEqual(answers(env), [], 'not before YES');
    await page.press('YES, SEND');
    assert.ok(!page.sheet());
    assert.equal(page.toast(), 'Sent: the player reads it in the game.');
    assert.deepEqual(answers(env), [[id, `Your coins are there now.\n\n${MARKUP}`]]);
    assert.deepEqual(bubbles(page).map((x) => x[0]), ['player', 'team']);
    assert.deepEqual([box(page).value, inMenu(page), stateOf(env, id)], ['', '', 'answered']);
    assert.deepEqual((await mine(env, p))[0].msgs.map((m) => m.who), ['me', 'team']);
    assert.deepEqual(page.doc.sinks, []);
  });

  test('SEND AND CLOSE and CLOSE: a closed ticket has no box any more; the next one that waits is one press away', async () => {
    const { env, other, id, b, page } = await setup();
    const second = await write(env, other, { topic: 'idea', words: 'A map with a river, please.' });
    await refresh(page);
    assert.ok(links(page).includes(`#/ticket/${second}`), 'NEXT TICKET THAT WAITS');
    type(page, 'Done. Have fun.');
    await page.press('SEND AND CLOSE');
    assert.match(page.text(page.sheet()), /The ticket is closed with it\./);
    await page.press('YES, SEND AND CLOSE');
    assert.equal(page.toast(), 'Sent, and the ticket is closed.');
    assert.deepEqual([stateOf(env, id), answers(env), box(page)], ['closed', [[id, 'Done. Have fun.']], null]);
    assert.match(page.text(), /Closed: nobody writes in it any more\. The player can write a new one\. Deleted on /);
    const two = await openPage(env, b, `#/ticket/${second}`);
    type(two, 'half an answer');
    await two.press('CLOSE');
    assert.match(two.text(two.sheet()), /The player gets no answer: they only see that it is closed\./);
    assert.equal(two.sheet().querySelector('.say-words'), null);
    await two.press('YES, CLOSE');
    assert.equal(two.toast(), 'Closed.');
    assert.deepEqual([stateOf(env, second), answers(env).length], ['closed', 1]);
    assert.ok(!two.text().includes('NEXT TICKET THAT WAITS'), 'nobody waits any more');
  });

  test('another admin answered, or the player wrote, meanwhile: nothing goes out, the page shows it, the typed words stay', async () => {
    const { env, p, id, page } = await setup();
    const c = await loggedIn(env, 'helper');
    type(page, 'My own answer.');
    await page.press('SEND ANSWER');
    const { seen } = (await c.get('ticket', { id })).body;
    assert.equal((await c.post('support/answer', { id, seen, text: 'The answer of the helper.', close: false, op: newOp() })).status, 200);
    await page.press('YES, SEND');
    assert.ok(!page.sheet());
    assert.equal(page.toast(), 'Nothing was sent: helper answered meanwhile. Read that answer first.');
    assert.deepEqual(bubbles(page).at(-1), ['team', 'The answer of the helper.']);
    assert.equal(box(page).value, 'My own answer.');
    await write(env, p, { id, words: 'One more thing.' });
    await page.press('SEND ANSWER');
    await page.press('YES, SEND');
    assert.equal(page.toast(), 'Nothing was sent: the player wrote again meanwhile. Read it first.');
    assert.deepEqual([bubbles(page).at(-1), box(page).value, answers(env).length], [['player', 'One more thing.'], 'My own answer.', 1]);
    // read now: the same words go out
    await page.press('SEND ANSWER');
    await page.press('YES, SEND');
    assert.deepEqual(answers(env).at(-1), [id, 'My own answer.']);
    assert.equal(box(page).value, '');
  });

  test('the answer of the server gets lost: YES again, or later from the page, sends nothing twice', async () => {
    const { env, p, id, page } = await setup();
    let lost = 0;
    page.lose = (name) => name === 'support/answer' && lost++ < 1;
    type(page, 'It is there now.');
    await page.press('SEND ANSWER');
    await page.press('YES, SEND');
    assert.match(page.text(page.sheet()), /press YES, SEND again: nothing is done twice\./);
    await page.press('YES, SEND');
    assert.ok(!page.sheet());
    assert.equal(page.toast(), 'Done already: nothing was sent twice.');
    assert.deepEqual([answers(env), box(page).value], [[[id, 'It is there now.']], '']);
    // lost, and the sheet closed: the page is loaded again and shows it, the box is empty
    lost = 0;
    type(page, 'And one more word.');
    await page.press('SEND ANSWER');
    await page.press('YES, SEND');
    await page.press('CANCEL');
    assert.deepEqual([bubbles(page).at(-1), box(page).value], [['team', 'And one more word.'], '']);
    assert.equal(logRows(env, 'support_answer').length, 2);
    // he writes again, and the same words fit once more: that is a new answer
    await write(env, p, { id, words: 'I do not see it.' });
    await refresh(page);
    type(page, 'And one more word.');
    await page.press('SEND ANSWER');
    await page.press('YES, SEND');
    assert.equal(page.toast(), 'Sent: the player reads it in the game.');
    assert.deepEqual([answers(env).map((x) => x[1]), stateOf(env, id)], [['It is there now.', 'And one more word.', 'And one more word.'], 'answered']);
  });

  test('typed words stay over REFRESH; too many are not sent', async () => {
    const { env, page } = await setup();
    type(page, 'Half an ans');
    await refresh(page);
    assert.equal(box(page).value, 'Half an ans');
    type(page, 'x'.repeat(ANSWER_MAX + 1));
    await page.press('SEND ANSWER');
    assert.ok(!page.sheet() && page.texts().includes('801 characters are too many: at most 800.'));
    // (a browser cuts what is pasted at the box's own limit: a long text must reach the counter with its end)
    type(page, `${'x'.repeat(ANSWER_MAX)} and this is its end.`.slice(0, box(page).maxLength));
    await page.press('SEND ANSWER');
    assert.ok(!page.sheet() && page.texts().includes('821 characters are too many: at most 800.'), 'no answer goes out without its end');
    assert.ok(box(page).maxLength >= '\u{1F525}'.repeat(ANSWER_MAX).length, 'as many emoji as letters');
    type(page, '\u{1F525}'.repeat(ANSWER_MAX));
    await page.press('SEND ANSWER');
    await page.press('YES, SEND');
    assert.equal(answers(env)[0][1], '\u{1F525}'.repeat(ANSWER_MAX), 'characters are counted as the server counts them');
  });

  test('AUDIT LOG: which ticket, a link to it, what about; never the words', async () => {
    const { env, p, id, b, page } = await setup({ topic: 'privacy' });
    type(page, 'We delete it tomorrow.');
    await page.press('SEND ANSWER');
    await page.press('YES, SEND');
    await page.press('CLOSE');
    assert.match(page.text(page.sheet()), /The player sees that it is closed\. For anything more they write a new one\./);
    await page.press('YES, CLOSE');
    const log = await openPage(env, b, '#/log');
    const [closed, sent] = [...log.doc.querySelectorAll('.logrow')].map((r) => log.text(r));
    assert.match(closed, new RegExp(`Support ticket CLOSED .*${p.name}.* Ticket #${id} About DATA & PRIVACY Had an answer yes`, 'i'));
    assert.match(sent, new RegExp(`Support ticket ANSWERED .*${p.name}.* Ticket #${id} About DATA & PRIVACY`, 'i'));
    assert.ok(links(log).includes(`#/ticket/${id}`));
    assert.ok(!log.text().includes('tomorrow'));
  });
});
