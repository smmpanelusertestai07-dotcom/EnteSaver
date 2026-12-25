// THE ROBOT OPERATOR of the test world with money for a test (CLOUDFLARE.txt, WITH MONEY FOR A TEST). Nobody
// sits at a panel there, so this does what the owner would press in it, with the panel's own code
// (../admin/src/cups.js and withdrawals.js), each press with a name of its own, so that two at once do it once:
//
//   the cups          the next three are always on the list: a 1 against 1 knock-out for 2 to 8 players every ten
//                     minutes, one free, the next with an entry of ten test coins, by turns
//                     A cup whose start went by while nobody was here is called off, and every entry is back
//   the prizes        a cup with an entry whose places stand is paid at once (the owner's PAY PRIZES)
//   the withdrawals   one that waits a minute is answered REJECT: nothing is ever paid out there, and the diamonds
//                     are back
//
// cf_api.js calls it after each of the clock's minutes, before the list of the cups, and after a match's report.
// In a world without that switch (WORLD_MONEY) it does nothing at all.
import { makeCup, offCup, payCup } from '../admin/src/cups.js';
import { answer } from '../admin/src/withdrawals.js';
import { CUPS_PATH, sweepCups } from '../src/cups.js';
import { settings } from '../src/settings.js';

const MINUTE = 60000;
/** What it does, in numbers and words. */
export const ROBOT = Object.freeze({
  every: MINUTE,                          // it works once in this time at most, whoever calls
  ahead: 3,                               // cups that are still to begin, at most
  apart: 10 * MINUTE,                     // from one start to the next
  first: 10 * MINUTE,                     // the first one begins so long from now at least (the game's own rule: cupOf)
  entry: 10, least: 2, most: 8,
  gone: 3 * MINUTE,                       // a cup that has not begun so long after its start had nobody there
  names: { free: 'FREE TEST CUP', entry: 'TEST CUP: 10 COINS' },
  waits: MINUTE,                          // a withdrawal waits so long at least
  answers: 10,                            // withdrawals in one go
  note: 'TEST WORLD: NOTHING IS PAID OUT. YOUR DIAMONDS ARE BACK',
  empty: 'TEST WORLD: NOBODY WAS HERE AT ITS START. EVERY ENTRY IS BACK',
});
const LATE = 5000;                        // (a clock that comes a little early is not turned away)
const DAYS_SHOWN = 2 * 86400000;          // (as long as the game shows a cup that is over: src/cups.js SHOWN_MS)

export const robotIn = (env) => env.WORLD_MONEY === 'test';

const last = new WeakMap();               // database -> when this isolate last looked
/** Whether it is its turn: once in ROBOT.every, over all the isolates (one row in the tool's own table). */
async function turn(env, now) {
  if (now - (last.get(env.DB) ?? -Infinity) < ROBOT.every - LATE) return false;
  last.set(env.DB, now);
  const r = await env.DB.prepare(`INSERT INTO world_kit (k, v) VALUES ('robot', ?1) ON CONFLICT (k) DO UPDATE SET v = excluded.v
    WHERE CAST(world_kit.v AS INTEGER) <= ?2 RETURNING v`).bind(String(now), now - ROBOT.every + LATE).all();
  return r.results.length > 0;
}

const press = (env, now, body) => ({ env, now, body, session: { user: 'world' } });
/** One part of its work: when it fails, the others go on (what is said names no player and no coin). */
async function part(what, work) {
  try {
    await work();
  } catch (e) {
    console.error(`the robot: ${what} failed:`, e && e.message ? e.message : String(e));
  }
}

/**
 * The cups whose start went by while nobody was here (the world's clock stands still then: cf_day.js): called off, and
 * every entry is back. This comes before the game's own sweep and before a phone's look at a cup, because either would
 * begin such a cup hours late, and whoever came back first would win it alone.
 */
export async function overdue(env, now = Date.now()) {
  if (!robotIn(env)) return;
  await part('the cups nobody was here for', async () => {
    const { results } = await env.DB.prepare("SELECT cid, state FROM cups WHERE state IN ('open', 'set') AND start < ?1 ORDER BY start LIMIT 10").bind(now - ROBOT.gone).all();
    for (const { cid, state } of results) await part('a cup nobody was here for', () => offCup(press(env, now, { cid, state, reason: ROBOT.empty, op: `world-off-${cid}` })));
  });
}

async function cups(env, now) {
  const cfg = await settings(env, now);
  if (!cfg.cups) return;
  const { results } = await env.DB.prepare("SELECT start, entry FROM cups WHERE state IN ('open', 'set') AND start > ?1 ORDER BY start DESC").bind(now).all();
  let [before] = results;
  for (let n = results.length; n < ROBOT.ahead; n++) {
    const soonest = Math.ceil((now + ROBOT.first) / MINUTE) * MINUTE;
    const start = Math.max(soonest, before ? before.start + ROBOT.apart : 0);
    const entry = before && before.entry === 0 && cfg.cups_paid ? ROBOT.entry : 0;
    await makeCup(press(env, now, {
      name: entry ? ROBOT.names.entry : ROBOT.names.free, kind: 'knockout', start, ends: 0, entry, house: cfg.cup_house, least: ROBOT.least, most: ROBOT.most, op: `world-cup-${start}`,
    }));
    before = { start, entry };
  }
  // (a cup nobody came to is of no use to anybody: the game's own 48 hours of it are over at once, or the list, which
  // is no longer than 24, would show nothing else and not the one that was just won)
  if (results.length < ROBOT.ahead) {
    await env.DB.prepare(`UPDATE cups SET ended = 1 WHERE state = 'off' AND start > ?1 AND start <= ?2 AND ended > 1
      AND NOT EXISTS (SELECT 1 FROM cup_players p WHERE p.cid = cups.cid)`).bind(now - DAYS_SHOWN, now).run();
  }
}

/** The prizes of every cup with an entry whose places stand. */
export async function prizes(env, now) {
  if (!robotIn(env)) return;
  await part('the prizes', async () => {
    const { results } = await env.DB.prepare("SELECT cid, rev FROM cups WHERE state = 'done' AND entry > 0 AND yes = 0 ORDER BY start LIMIT 5").all();
    for (const { cid, rev } of results) await part('the prizes of a cup', () => payCup(press(env, now, { cid, state: 'done', rev, op: `world-pay-${cid}-${rev}` })));
  });
}

async function withdrawals(env, now) {
  const { results } = await env.DB.prepare("SELECT wid FROM withdrawals WHERE state = 'requested' AND created <= ?1 ORDER BY created LIMIT ?2").bind(now - ROBOT.waits, ROBOT.answers).all();
  for (const { wid } of results) await part('a withdrawal', () => answer(press(env, now, { wid, action: 'rejected', note: ROBOT.note, op: `world-back-${wid}` })));
}

/** All of its work, when it is its turn. */
export async function operate(env, now = Date.now()) {
  if (!robotIn(env)) return false;
  let mine = false;
  await part('its turn', async () => (mine = await turn(env, now)));
  if (!mine) return false;
  await part('the withdrawals', () => withdrawals(env, now));
  await overdue(env, now);
  await part('the steps of the cups', () => sweepCups(env, now));       // (the game's own sweep comes only every five minutes)
  await prizes(env, now);
  await part('new cups', () => cups(env, now));
  return true;
}

/** What it does around one call of a phone or of the match server: before the list of the cups, before one cup, and after a report. */
export function beforeCall(req, env) {
  if (!robotIn(env)) return null;
  const { pathname } = new URL(req.url);
  const list = req.method === 'GET' && pathname === CUPS_PATH;
  // (both make the next step of a cup themselves, and it may not be the robot's turn)
  return list || pathname.startsWith('/v1/cup/') ? overdue(env).then(() => (list ? operate(env) : null)) : null;
}
export const afterCall = (req, env) => (robotIn(env) && req.method === 'POST' && new URL(req.url).pathname === '/v1/match/report' ? prizes(env, Date.now()) : null);
