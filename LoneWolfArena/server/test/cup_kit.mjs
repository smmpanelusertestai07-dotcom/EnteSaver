// A world for the cups' tests: wa-api with a match host behind it (the matchmaker as the Cloudflare host has it, its rooms
// only noted), players who sign up, come to the door and play, and the host's signed report of a match.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import worker from '../src/index.js';
import { PROTO } from '../match/src/core/codec.js';
import { NUMBERS_V } from '../match/src/core/gen/weapons.js';
import { handle } from '../match/src/cf/room_do.js';
import { makeMatchmakerObject } from '../match/src/cf/mm_do.js';
import { signedJson } from '../match/src/host/sign.js';
import { Base, FakeCtx } from '../match/test/cf_fakes.mjs';
import { CUP, callOff, holdPrize, loadCup, nextStep, payPrizes, pushCup, stepStatements, takeOut } from '../src/cups.js';
import { settings } from '../src/settings.js';
import { MIN, SEC, audit, clock, get, makeEnv, post, q, q1 } from './helpers.mjs';

export const TICKET_KEY = 'test-only-ticket-key-0123456789abcdef';
const HOST_KEY = 'test-only-cf-host-key-0123456789abcdef';
const CHECK_CUPS = readFileSync(new URL('../tools/check_cups.sql', import.meta.url), 'utf8');
let n = 0;

export function cupWorld(cfg = {}, vars = {}) {
  // person: somebody looks at the places of a cup with an entry and presses PAY PRIZES as soon as they stand (false: he does not)
  const w = { made: [], down: false, person: true };
  const hostEnv = {
    MATCH_SERVER_KEY_CF: HOST_KEY, MATCH_TICKET_KEY: TICKET_KEY,
    ROOM: { idFromName: (name) => ({ name }), get: () => ({ make: async (config) => (w.made.push(config), true) }) },
  };
  const mm = new (makeMatchmakerObject(Base))(new FakeCtx(), hostEnv);
  hostEnv.MM = { idFromName: (name) => ({ name }), get: () => mm };
  const env = makeEnv({
    TEST_MODE: 'false',   // (no start coins: every coin of these tests is given by name)
    MATCH_TICKET_KEY: TICKET_KEY, MATCH_SERVER_KEY_CF: HOST_KEY, MATCH_CF_URL: 'https://wa-match.test',
    MATCH: { fetch: (r) => { if (w.down) throw new TypeError('connection refused'); return handle(r, hostEnv); } }, ...vars,
  }, { signup_bonus: 0, withdraw_min_bought: 0, cups: true, cups_paid: true, ...cfg });
  w.env = env;

  /** A cup as the panel makes it. */
  w.make = (o = {}) => {
    const cid = String(++n).padStart(16, 'c');
    const c = { name: 'NIGHT CUP', kind: 'knockout', start: Date.now() + 60 * MIN, ends: 0, entry: 0, house: 10, team: 1, least: 2, most: 8, ...o };
    if (c.kind === 'league' && !c.ends) c.ends = c.start + 105 * MIN;
    env.DB.db.prepare('INSERT INTO cups (cid, name, kind, start, ends, entry, house, least, most, made) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)')
      .run(cid, c.name, c.kind, c.start, c.ends, c.entry, c.house, c.least, c.most, Date.now());
    if (c.team !== 1) env.DB.db.prepare('UPDATE cups SET team = ? WHERE cid = ?').run(c.team, cid);
    return cid;
  };
  w.cup = (cid) => q1(env, 'SELECT * FROM cups WHERE cid = ?', cid);
  w.players = (cid) => q(env, 'SELECT * FROM cup_players WHERE cid = ? ORDER BY joined, pid', cid);
  w.of = (cid, p) => q1(env, 'SELECT * FROM cup_players WHERE cid = ? AND pid = ?', cid, p.id);
  w.games = (cid) => q(env, 'SELECT * FROM cup_games WHERE cid = ? ORDER BY round, spot, again', cid);
  w.book = (cid) => q(env, 'SELECT kind, SUM(amount) AS s, SUM(won) AS w, COUNT(*) AS n FROM cup_book WHERE cid = ? GROUP BY kind', cid)
    .reduce((o, r) => ({ ...o, [r.kind]: r.s }), {});

  const said = (r) => ({ status: r.status, ...r.body });
  w.page = async (p, cid) => said(await get(env, p, `/v1/cup/${cid}`));
  w.list = async (p) => said(await get(env, p, '/v1/cups'));
  w.do = async (p, cid, what, body = {}) => said(await post(env, p, `/v1/cup/${cid}/${what}`, body));
  w.join = async (cid, ...list) => {
    for (const p of list) {
      const r = await w.do(p, cid, 'join');
      assert.equal(r.status, 200, JSON.stringify(r));
      clock.add(10);
    }
  };
  w.check = async (cid, ...list) => {
    for (const p of list) assert.equal((await w.do(p, cid, 'check')).status, 200, p.name);
  };
  /** Four players make a team: the first gets its code, the others come with it. -> the code */
  w.team = async (cid, [first, ...friends]) => {
    await w.join(cid, first);
    const code = w.of(cid, first).side;
    for (const p of friends) {
      const r = await w.do(p, cid, 'join', { team: code });
      assert.equal(r.status, 200, JSON.stringify(r));
      clock.add(10);
    }
    return code;
  };
  /** Who plays for each side of a match: a player each, or the teams' players (at: only those with a seat in its room). */
  w.sides = (g) => [g.a, g.b].map((x) => {
    const team = w.players(g.cid).filter((p) => p.side === x && (!g.bound || p.here > g.bound - CUP.HERE_MS));
    return team.length ? team.map((p) => p.pid) : [x];
  });
  /** One player at the door of a match: {wait} or his seat. */
  w.door = async (p, gid) => said(await post(env, p, '/v1/match/ticket', { proto: PROTO, numbers: NUMBERS_V, q: `q-${p.name}`, tid: gid }));

  /** A room's row to wa-api, signed as the host signs it. o: {host, key} */
  w.hostSays = async (row, o = {}) => {
    const s = await signedJson(o.key ?? HOST_KEY, 'POST', '/v1/match/report', { id: `cup-rep-${String(++n).padStart(6, '0')}`, host: o.host ?? 'cf', kind: 'result', row }, Date.now());
    const res = await worker.fetch(new Request('http://wa.test/v1/match/report', { method: 'POST', headers: s.headers, body: s.body }), env);
    return { status: res.status, ...(await res.json()) };
  };
  /** The host's signed report of the room `gid` plays in. o: {win (0, 1, -1), kills: [a, b], scores, reason, joined, left, stayed, damage, host, key}: each a side's; empty: nobody ever came in */
  w.report = async (gid, o = {}) => {
    const g = q1(env, 'SELECT * FROM cup_games WHERE gid = ?', gid);
    const kills = o.kills ?? (o.win === 1 ? [2, 5] : o.win === 0 ? [5, 2] : [3, 3]);
    const row = {
      room: o.room ?? g.room, mode: 1, winner: o.win === 0 || o.win === 1 ? o.win : 255, reason: o.reason ?? 0, endTick: 9000, lateTicks: 0,
      ...(o.scores ? { scores: o.scores } : {}),
      ...(o.empty ? { empty: true } : {}),
      players: w.sides(g).flatMap((side, team) => side.map((account, i) => ({ account, team, first: i === 0 }))).map(({ account, team, first }, slot) => ({
        slot, team, kills: first ? kills[team] : 0, deaths: first ? kills[1 - team] : 0, damage: first ? o.damage?.[team] ?? kills[team] * 200 : 0, headshots: 0, flags: 0,
        account, joined: o.joined?.[team] ?? true, left: o.left?.[team] ?? false, ...(o.stayed ? { stayed: o.stayed[team] } : {}), counts: {}, measures: { enc: 0, r: [0, 0], s: [0, 0], h: [0, 0], a: [0, 0] },
      })),
    };
    return w.hostSays(row, o);
  };
  /** All the called matches of a cup side by side: the players at their doors, then the reports. win(a, b): 0 or 1. */
  w.playAll = async (cid, by, win, o = {}) => {
    const open = w.games(cid).filter((g) => g.state === 'call');
    for (const g of open) for (const pid of w.sides(g).flat()) await w.door(by.get(pid), g.gid);
    clock.add((o.long ?? 6) * MIN);
    for (const g of open) assert.equal((await w.report(g.gid, { win: win(...w.sides(g).map(([first]) => by.get(first))) })).applied, true);
    return open.length;
  };
  /** Both come to the door and the host reports: `o` as report, or win: the player who wins. */
  w.play = async (gid, by, o = {}) => {
    const g = q1(env, 'SELECT * FROM cup_games WHERE gid = ?', gid);
    const pair = [by.get(g.a), by.get(g.b)];
    assert.equal((await w.door(pair[0], gid)).wait, true);
    clock.add(2 * SEC);
    const seat = await w.door(pair[1], gid);
    assert.equal(seat.status, 200, JSON.stringify(seat));
    assert.equal((await w.door(pair[0], gid)).room, seat.room);
    clock.add((o.long ?? 6) * MIN);
    const r = await w.report(gid, { ...o, win: o.winner ? pair.indexOf(o.winner) : o.win });
    assert.equal(r.status, 200);
    return r;
  };

  /** All rows of the money and of the cups, without the random tokens. */
  w.dump = () => JSON.stringify([
    q(env, 'SELECT id, coins, win_coins FROM accounts ORDER BY id'),
    q(env, 'SELECT pid, d, w, kind, ref, bal FROM ledger ORDER BY n'),
    q(env, 'SELECT cid, state, why, rev, players, ended FROM cups ORDER BY cid'),
    q(env, 'SELECT * FROM cup_players ORDER BY cid, pid'),
    q(env, 'SELECT * FROM cup_games ORDER BY cid, round, spot, again'),
    q(env, 'SELECT cid, kind, pid, amount, won FROM cup_book ORDER BY n'),
    q(env, 'SELECT pid, kind, ref, num FROM notes ORDER BY n'),
  ]);
  /**
   * The cup pushed as two at once would do it, for every step that is due: both work out the same step from the same
   * snapshot; the second batch, and every older one again, changes nothing.
   */
  const old = [];
  w.push = async (cid, o = {}) => {
    const steps = [];
    const cfg = await settings(env, Date.now());
    for (;;) {
      const s = await loadCup(env, cid, Date.now());
      const step = nextStep(s, Date.now(), o);
      if (!step) {
        const waits = s.c.state === 'done' && s.c.entry > 0 && !s.c.yes && !s.players.some((p) => p.hold === 1 && p.st === 'in');
        if (!waits || !w.person || !(await w.owner(cid, 'pay', s.c.rev))) return steps;
        continue;
      }
      steps.push(step.do);
      const token = () => String(++n).padStart(32, 'f');
      const [one, two] = [0, 1].map(() => stepStatements(env.DB, s, step, token(), Date.now(), cfg));
      await env.DB.batch(one);
      const after = w.dump();
      for (const again of [two, ...old]) await env.DB.batch(again);
      assert.equal(w.dump(), after, `${step.do}: a second push at once changes nothing`);
      old.push(two);
      assert.ok(steps.length < 30, 'the steps come to an end');
    }
  };
  /** The owner's changes as the panel makes them: what(db, cid, state, .., op, token) after its audit row, all of it twice. */
  w.owner = async (cid, what, ...args) => {
    const [op, tok] = [`op-${++n}-owner`, String(++n).padStart(32, 'e')];
    const log = w.env.DB.prepare("INSERT INTO admin_log (at, user, action, target, detail, reason, op, tok) VALUES (?, 'owner', 'cup', ?, '{}', '', ?, ?)").bind(Date.now(), cid, op, tok);
    const list = () => ({ off: callOff, out: takeOut, hold: holdPrize, pay: payPrizes })[what](w.env.DB, cid, w.cup(cid).state, ...args, op, tok, Date.now());
    const once = list();
    const r = await w.env.DB.batch([log, ...once]);
    const after = w.dump();
    if (what === 'off') await w.env.DB.batch(list());
    assert.equal(w.dump(), after, `${what}: sent twice it is done once`);
    return r[1].meta.changes === 1;
  };
  /** A person looks at the places of a cup with an entry and presses PAY PRIZES; then the steps that are due. */
  w.pay = async (cid) => {
    assert.equal(w.cup(cid).state, 'done', 'the prizes wait for him');
    assert.equal(await w.owner(cid, 'pay', w.cup(cid).rev), true);
    return w.push(cid);
  };
  w.tick = (cid) => pushCup(env, cid, Date.now());
  /** Every coin is somewhere: the usual audit, and the cups' own check. */
  w.sound = () => {
    audit(env);
    const c = q1(env, CHECK_CUPS);
    assert.deepEqual([c.coins_off, c.books_off, c.ends_off, c.free_off], [0, 0, 0, 0], JSON.stringify(c));
    return c;
  };
  return w;
}

/** Players by their id. */
export const byId = (list) => new Map(list.map((p) => [p.id, p]));
