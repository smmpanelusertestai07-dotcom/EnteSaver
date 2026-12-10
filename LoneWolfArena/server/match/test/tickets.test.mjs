// Tickets (design/MATCH_SERVER.txt TICKETS): what wa-api signs (host/ticket.js) and how a room lets
// a socket in with one: the MAC, then the claims against the room itself (its id and mode, the slot
// it expects, the expiry on a first join, a nonce nobody else took). A forged, expired, replayed or
// misdirected ticket is refused with its own KICK and never bans (ANTI-CHEAT b).
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { MatchRoom, LIMITS } from '../src/core/room.js';
import { C as CT, S, KICK, MODE, PHASE } from '../src/core/codec.js';
import {
  signTicket, readTicket, claimsOf, ticketAdmit, b64url, unb64url, rosterName, outfitId, TICKET_TTL_S, MAX_TICKET,
} from '../src/host/ticket.js';
import { FakeHost, Phone, TICK_MS, play } from './room_harness.mjs';

const KEY = 'k'.repeat(40);
const OTHER = 'o'.repeat(40);
const acct = (s) => `${'0'.repeat(31)}${s.toString(16)}`;
const enc = new TextEncoder();

async function ticket(o = {}, now = Date.now(), key = KEY) {
  return signTicket(key, { room: 'r-1', account: acct(o.slot ?? 0), slot: 0, team: 0, mode: MODE.SOLO, name: 'Ana', outfit: 'night', ...o }, now);
}

test('a ticket: signed, read back with every claim; anything else about it is refused', async () => {
  const now = Date.UTC(2026, 11, 9, 12, 0, 0);
  const t = await ticket({ slot: 1, team: 1, name: 'Wolf €', nonce: 'abcdef0123456789' }, now);
  assert.ok(t.length < MAX_TICKET && /^[A-Za-z0-9_-]+\.[A-Za-z0-9_-]{43}$/.test(t), t);
  assert.deepEqual(await readTicket(KEY, t), {
    room: 'r-1', account: acct(1), slot: 1, team: 1, mode: MODE.SOLO, expires: Math.floor(now / 1000) + TICKET_TTL_S,
    nonce: 'abcdef0123456789', name: 'Wolf €', outfit: 'night',
  });
  // a random nonce each time
  const [a, b] = [await readTicket(KEY, await ticket({}, now)), await readTicket(KEY, await ticket({}, now))];
  assert.match(a.nonce, /^[0-9a-f]{16}$/);
  assert.notEqual(a.nonce, b.nonce);
  // forged: another key, a payload changed under the MAC, a MAC changed, cut, joined to another's
  const [body, mac] = t.split('.');
  const payload = JSON.parse(new TextDecoder().decode(unb64url(body)));
  const moved = b64url(enc.encode(JSON.stringify({ ...payload, s: 0 })));
  const flip = (s) => s.slice(0, -2) + (s.at(-2) === 'A' ? 'B' : 'A') + s.at(-1);
  const u = await ticket({}, now);
  for (const bad of [
    await ticket({ slot: 1, team: 1 }, now, OTHER), `${moved}.${mac}`, `${body}.${flip(mac)}`, body, `${body}.`, `.${mac}`,
    `${body}.${mac}.${mac}`, `${u.split('.')[0]}.${mac}`, `${body}=.${mac}`, `${body}.${mac}=`, '', 'x'.repeat(MAX_TICKET + 1), 42, null,
  ]) {
    assert.equal(await readTicket(KEY, bad), null, String(bad).slice(0, 40));
  }
  // no key, or one too short: nothing is signed and nothing is let in
  assert.equal(await signTicket('short', { room: 'r', account: acct(0), slot: 0, team: 0, mode: 1 }, now), null);
  assert.equal(await readTicket(undefined, t), null);
  assert.equal(await readTicket('k'.repeat(31), t), null);
  // base64url: one spelling only
  assert.deepEqual([...unb64url('QQ')], [65]);
  assert.equal(unb64url('QR'), null, 'stray bits in the last character');
  assert.equal(unb64url('Q'), null);
  assert.equal(unb64url('Q+'), null);
  assert.deepEqual([...unb64url('QUJD')], [65, 66, 67]);
});

test('claims: every field of its form, else the ticket is not one', () => {
  const ok = { r: 'r-1', p: acct(3), s: 3, t: 1, m: 3, x: 1800000000, n: '0123456789abcdef', nm: 'Ana', o: 'night' };
  assert.equal(claimsOf(ok).slot, 3);
  const bad = [
    { r: '' }, { r: 'a/b' }, { r: 'x'.repeat(65) }, { p: 'ABC' }, { p: acct(0xab).toUpperCase() }, { s: -1 }, { s: 255 }, { s: 1.5 },
    { t: '1' }, { m: 0 }, { m: 5 }, { x: -1 }, { x: 1.5 }, { n: '0123' }, { n: '0123456789ABCDEF' }, { nm: 'a\u0000b' },
    { nm: 'x'.repeat(25) }, { nm: 7 }, { o: 'café' }, { o: 'o'.repeat(25) },
  ];
  for (const b of bad) assert.equal(claimsOf({ ...ok, ...b }), null, JSON.stringify(b));
  for (const k of Object.keys(ok)) {
    const { [k]: _, ...rest } = ok;
    assert.equal(claimsOf(rest), null, `without ${k}`);
  }
  assert.equal(claimsOf([]), null);
  assert.equal(claimsOf('x'), null);
  assert.equal(rosterName(`a${'€'.repeat(10)}​`), `a${'€'.repeat(7)}`);
  assert.equal(outfitId('nig\u0007hté-01'), 'night-01');
});

/** A 1 v 1 room "r-1" whose host checks real tickets (ticketAdmit with KEY); tickets are made on its clock. */
function realRoom({ mode = MODE.SOLO, perTeam = 1 } = {}) {
  const host = new FakeHost({ admit: ticketAdmit(KEY) });
  const players = [];
  for (let s = 0; s < perTeam * 2; s++) players.push({ slot: s, team: s % 2, account: acct(s) });
  const room = new MatchRoom(host, { id: 'r-1', mode, map: 1, teams: 2, maxPlayers: perTeam * 2, players });
  room.start();
  return { host, room };
}

/** A phone's HELLO with ticket t, waited for until the host's (WebCrypto) check has answered. */
async function joinWith(room, t) {
  const ph = new Phone(room);
  ph.hello(t);
  for (let i = 0; i < 2000 && ph.code === null && !ph.welcome; i++) await new Promise((r) => setTimeout(r, 1));
  assert.ok(ph.code !== null || ph.welcome, 'the ticket check answered');
  return ph;
}

test('the room lets a ticket in only for itself, its mode, the slot it expects; never a ban', async () => {
  const { host, room } = realRoom();
  const at = host.t;
  const kicks = {};
  for (const [why, o] of [
    ['another room', { room: 'r-2' }],
    ['another mode', { mode: MODE.DUO }],
    ['another team', { team: 1 }],
    ['another slot\'s account', { slot: 1, team: 1, account: acct(0) }],
    ['a slot the room does not have', { slot: 2 }],
  ]) {
    kicks[why] = (await joinWith(room, await ticket(o, at))).code;
  }
  for (const [why, code] of Object.entries(kicks)) assert.equal(code, 4000 + KICK.BAD_TICKET, why);
  assert.equal((await joinWith(room, await ticket({}, at, OTHER))).code, 4000 + KICK.BAD_TICKET, 'forged');
  assert.equal((await joinWith(room, 'not a ticket')).code, 4000 + KICK.BAD_TICKET);
  const a = await joinWith(room, await ticket({}, at));
  assert.equal(a.welcome.you, 0);
  const b = await joinWith(room, await ticket({ slot: 1, team: 1 }, at));
  assert.equal(b.welcome.you, 1);
  assert.deepEqual(host.tampered, []);
});

test('expiry: a first join needs a fresh ticket; a reconnect with the ticket it came in with does not', async () => {
  const { host, room } = realRoom();
  const t0 = host.t;
  const late = await ticket({}, t0 - (TICKET_TTL_S + 1) * 1000);
  assert.equal((await joinWith(room, late)).code, 4000 + KICK.TICKET_EXPIRED, 'expired on a first join');
  const edge = await ticket({}, t0 - TICKET_TTL_S * 1000);
  assert.equal((await joinWith(room, edge)).code, 4000 + KICK.TICKET_EXPIRED, 'expired at its second exactly');
  const soon = t0 - (TICKET_TTL_S - 10) * 1000;          // good for 10 s more
  const mine = await ticket({}, soon);
  const a = await joinWith(room, mine);
  const b = await joinWith(room, await ticket({ slot: 1, team: 1 }, t0));
  for (const p of [a, b]) p.send({ type: CT.READY, ready: 1 });
  play(host, room, [a, b], 60);
  assert.equal(room.match.phase, PHASE.PREP);
  const D = a.D;
  // a's connection drops; 20 s later its ticket has expired, but it is the one it came in with
  room.closed(a);
  play(host, room, [b], Math.ceil(20000 / TICK_MS));
  assert.ok(host.t > (Math.floor(soon / 1000) + TICKET_TTL_S) * 1000);
  const again = await joinWith(room, mine);
  assert.ok(again.open, 'the same ticket takes the held slot back');
  assert.equal(again.D, D);
  // another ticket of a's that the room never saw, expired: refused; a fresh one: in (the old socket replaced)
  const other = await ticket({ nonce: 'ffffffffffffffff' }, soon);
  assert.equal((await joinWith(room, other)).code, 4000 + KICK.TICKET_EXPIRED);
  const fresh = await joinWith(room, await ticket({}, host.t));
  assert.ok(fresh.open);
  assert.equal(again.code, 4000 + KICK.REPLACED);
  assert.deepEqual(host.tampered, []);
});

test('a nonce is one player\'s: the same nonce on another slot\'s ticket is TICKET_USED', async () => {
  const { host, room } = realRoom();
  const a = await joinWith(room, await ticket({ nonce: '1111111111111111' }, host.t));
  assert.ok(a.open);
  const used = await joinWith(room, await ticket({ slot: 1, team: 1, nonce: '1111111111111111' }, host.t));
  assert.equal(used.code, 4000 + KICK.TICKET_USED);
  const b = await joinWith(room, await ticket({ slot: 1, team: 1 }, host.t));
  assert.ok(b.open);
  assert.deepEqual(host.tampered, []);
});

test('each slot keeps its own NONCES_PER_SLOT tickets: one that keeps asking for fresh ones never locks another out', async () => {
  // a 4 v 4; slot 0 comes in first with a ticket good for 5 s more, then with 10 x NONCES_PER_SLOT fresh ones
  const { host, room } = realRoom({ mode: MODE.SQUAD, perTeam: 4 });
  const sq = (o = {}) => ticket({ mode: MODE.SQUAD, ...o }, host.t);
  const first = await ticket({ mode: MODE.SQUAD }, host.t - (TICKET_TTL_S - 5) * 1000);
  assert.ok((await joinWith(room, first)).open);
  for (let i = 0; i < 10 * LIMITS.NONCES_PER_SLOT; i++) assert.ok((await joinWith(room, await sq())).open, `ticket ${i}`);
  assert.equal(room.players[0].nonces.length, LIMITS.NONCES_PER_SLOT, 'its own last ones only');
  assert.equal(room.nonces.size, LIMITS.NONCES_PER_SLOT);
  // every other slot's first ticket is let in
  const others = [];
  for (let s = 1; s < 8; s++) others.push(await joinWith(room, await sq({ slot: s, team: s % 2 })));
  assert.deepEqual(others.map((p) => p.welcome?.you), [1, 2, 3, 4, 5, 6, 7]);
  assert.equal(room.nonces.size, LIMITS.NONCES_PER_SLOT + 7);
  // slot 0's first ticket was replaced by its later ones: once expired it is refused like any expired one
  host.advance(6000);
  assert.equal((await joinWith(room, first)).code, 4000 + KICK.TICKET_EXPIRED);
  // the room's save keeps each slot's own (a restarted room lets in the same ones)
  assert.equal(host.saved.nonces.length, LIMITS.NONCES_PER_SLOT + 7);
  const again = MatchRoom.restore(new FakeHost({ admit: ticketAdmit(KEY), t: host.t }), host.saved);
  assert.deepEqual(again.players.map((p) => p.nonces), room.players.map((p) => p.nonces));
  assert.deepEqual(host.tampered, []);
});

test('proven tampering kicks, bans and puts the slot out of the match: its ticket cannot bring it back', async () => {
  const { host, room } = realRoom({ mode: MODE.DUO, perTeam: 2 });
  const tickets = [];
  for (let s = 0; s < 4; s++) tickets.push(await ticket({ slot: s, team: s % 2, mode: MODE.DUO }, host.t));
  const phones = [];
  for (const t of tickets) phones.push(await joinWith(room, t));
  for (const p of phones) p.send({ type: CT.READY, ready: 1 });
  play(host, room, phones, 30);
  phones[2].raw(Uint8Array.from([0x55]));
  assert.equal(phones[2].code, 4000 + KICK.BAD_MESSAGE);
  assert.equal(host.tampered.length, 1);
  assert.equal(host.tampered[0][0], acct(2));
  assert.equal(room.match.fighters[2].left, true, 'out for the rest of the match');
  const back = await joinWith(room, tickets[2]);
  assert.equal(back.code, 4000 + KICK.LEFT);
  play(host, room, [phones[0], phones[1], phones[3]], 30);
  assert.ok(phones[0].open && phones[1].open && phones[3].open, 'the others play on');
  assert.equal(phones[0].last(S.ROSTER).players[2].flags & 4, 4);
});

test('a slot banned in the lobby is not waited for: the rest start when they are ready', async () => {
  const { host, room } = realRoom({ mode: MODE.DUO, perTeam: 2 });
  const phones = [];
  for (let s = 0; s < 4; s++) phones.push(await joinWith(room, await ticket({ slot: s, team: s % 2, mode: MODE.DUO }, host.t)));
  phones[3].send({ type: CT.HELLO, proto: 1, numbers: 2, ticket: 'again' });
  assert.equal(phones[3].code, 4000 + KICK.BAD_MESSAGE);
  for (const p of phones.slice(0, 3)) p.send({ type: CT.READY, ready: 1 });
  assert.equal(room.match.phase, PHASE.PREP);
  play(host, room, phones.slice(0, 3), Math.ceil(LIMITS.HOLD_MS / TICK_MS));
  assert.ok(room.match.phase === PHASE.PREP || room.match.phase === PHASE.FIGHT);
});
