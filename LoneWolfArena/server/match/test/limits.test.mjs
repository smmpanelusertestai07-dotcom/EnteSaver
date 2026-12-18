// THE HIDDEN NUMBERS (core/limits.js ROOM_LIMITS, core/anticheat.js AC_RULES): each key optional; a
// key missing, of the wrong type or out of its range keeps the code's own value and is named (never
// its value) in the one log line; both hosts hand the parsed numbers to their rooms.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { LIMITS } from '../src/core/room.js';
import { MEASURE } from '../src/core/measures.js';
import { ROOM_DEFAULTS, roomLimits, roomLimitsOf } from '../src/core/limits.js';
import { AC_DEFAULTS, BAN, FLAG, SCORE, acRules, acRulesOf, breakerTrips, flagsOf, scoreMatch } from '../src/core/anticheat.js';
import { configOf } from '../src/node/server.js';
import { makeRoomObject } from '../src/cf/room_do.js';
import { Base, FakeCtx } from './cf_fakes.mjs';

const DEG = Math.PI / 180;

test('ROOM_LIMITS missing or unreadable: the code\'s own numbers (unreadable is named "json")', () => {
  for (const t of [undefined, null, '']) assert.equal(roomLimitsOf(t), ROOM_DEFAULTS);
  assert.deepEqual({ ...ROOM_DEFAULTS.room }, Object.fromEntries(['BUCKET_RATE', 'BUCKET_DEPTH', 'FLOOD', 'WINDOW_S', 'BAD_TICKS', 'BAD_VALUES'].map((k) => [k, LIMITS[k]])));
  assert.deepEqual({ ...ROOM_DEFAULTS.measure }, { ...MEASURE });
  for (const t of ['{', '[1]', '7', 'null', JSON.stringify({ FLOOD: 100, pad: 'x'.repeat(5000) }), 42]) {
    const l = roomLimitsOf(t);
    assert.deepEqual([{ ...l.room }, { ...l.measure }, [...l.ignored]], [{ ...ROOM_DEFAULTS.room }, { ...MEASURE }, ['json']], String(t).slice(0, 20));
  }
});

test('ROOM_LIMITS: every key in its range is used (angles in degrees); out of range, a fraction where a whole number goes, or unknown: named and the code\'s value kept', () => {
  const l = roomLimitsOf(JSON.stringify({
    BUCKET_RATE: 72.5, BUCKET_DEPTH: 500, FLOOD: 90, WINDOW_S: 12, BAD_TICKS: 200, BAD_VALUES: 12,
    MEASURE: { ENC_GAP: 50, ENC_OFF: 12, REACT_WINDOW: 70, FAST: 8, SNAP_TURN: 18, SNAP_ON: 1.2, SNAP_OFF: 11, SNAP_STILL: 4, STILL_TICKS: 5, RANGE_M: 45, RANGE_CONE: 2.5, BODY_R: 0.4 },
  }));
  assert.deepEqual({ ...l.room }, { BUCKET_RATE: 72.5, BUCKET_DEPTH: 500, FLOOD: 90, WINDOW_S: 12, BAD_TICKS: 200, BAD_VALUES: 12 });
  const m = l.measure;
  assert.deepEqual([m.ENC_GAP, m.REACT_WINDOW, m.FAST, m.STILL_TICKS, m.RANGE_M, m.BODY_R], [50, 70, 8, 5, 45, 0.4]);
  for (const [k, deg] of [['ENC_OFF', 12], ['SNAP_TURN', 18], ['SNAP_ON', 1.2], ['SNAP_OFF', 11], ['SNAP_STILL', 4], ['RANGE_CONE', 2.5]]) {
    assert.ok(Math.abs(m[k] - deg * DEG) < 1e-12, k);
  }
  assert.deepEqual([...l.ignored], []);
  // the edges of the honest band: a bucket an honest phone's 10 s burst still fits, never a 0
  const bad = roomLimitsOf(JSON.stringify({
    BUCKET_RATE: 39, BUCKET_DEPTH: 339, FLOOD: 0, WINDOW_S: 4.5, BAD_TICKS: '240', BAD_VALUES: 4, SPEED: 3,
    MEASURE: { FAST: 13, STILL_TICKS: 13, SNAP_ON: 6, BODY_R: -1, ENC_GAP: null, NEW: 1 },
  }));
  assert.deepEqual({ ...bad.room }, { ...ROOM_DEFAULTS.room });
  assert.deepEqual({ ...bad.measure }, { ...MEASURE });
  assert.deepEqual([...bad.ignored], [
    'BUCKET_RATE', 'BUCKET_DEPTH', 'FLOOD', 'WINDOW_S', 'BAD_TICKS', 'BAD_VALUES',
    'MEASURE.ENC_GAP', 'MEASURE.FAST', 'MEASURE.SNAP_ON', 'MEASURE.STILL_TICKS', 'MEASURE.BODY_R', 'MEASURE.NEW', 'SPEED',
  ]);
  assert.deepEqual([...roomLimitsOf(JSON.stringify({ MEASURE: 5 })).ignored], ['MEASURE']);
  // one key alone: the rest stays
  const one = roomLimitsOf(JSON.stringify({ BAD_VALUES: 20 }));
  assert.deepEqual({ ...one.room }, { ...ROOM_DEFAULTS.room, BAD_VALUES: 20 });
});

test('the log line names the keys not used, never a value, once per secret', () => {
  const lines = [];
  const text = JSON.stringify({ FLOOD: 77777777, BAD_VALUES: 12 });
  roomLimits(text, (x) => lines.push(x));
  roomLimits(text, (x) => lines.push(x));
  assert.deepEqual(lines, ['wa-match: ROOM_LIMITS: FLOOD not used (the code\'s own values instead)']);
  assert.equal(roomLimits(text).room.BAD_VALUES, 12);
});

test('both hosts give their rooms the secret: the Cloudflare room object from env.ROOM_LIMITS, the Node host from its environment', () => {
  const text = JSON.stringify({ BAD_TICKS: 120, MEASURE: { FAST: 7 } });
  const Obj = makeRoomObject(Base, { admit: async () => null });
  const host = new Obj(new FakeCtx(), { ROOM_LIMITS: text }).host();
  assert.deepEqual([host.limits.room.BAD_TICKS, host.limits.measure.FAST], [120, 7]);
  assert.equal(new Obj(new FakeCtx(), {}).host().limits, ROOM_DEFAULTS);
  const cfg = configOf({ ROOM_LIMITS: JSON.stringify({ BAD_TICKS: 7, FLOOD: 99 }) });
  assert.deepEqual([cfg.roomLimits.room.BAD_TICKS, cfg.roomLimits.room.FLOOD], [LIMITS.BAD_TICKS, 99]);
  assert.ok(cfg.warnings.includes('ROOM_LIMITS: BAD_TICKS not used (the code\'s own values instead)'));
  assert.ok(!cfg.warnings.join(' ').includes('99'), 'never a value');
  assert.equal(configOf({}).roomLimits, ROOM_DEFAULTS);
});

test('AC_RULES missing or unreadable: the code\'s own FLAG, SCORE and breaker', () => {
  for (const t of [undefined, '']) assert.equal(acRulesOf(t), AC_DEFAULTS);
  assert.equal(AC_DEFAULTS.FLAG, FLAG);
  assert.equal(AC_DEFAULTS.SCORE, SCORE);
  assert.deepEqual({ ...AC_DEFAULTS.BREAKER }, { ACCOUNTS: BAN.ACCOUNTS, ANY_ACCOUNTS: BAN.ANY_ACCOUNTS, WINDOW_S: BAN.WINDOW_S, OFF_S: BAN.OFF_S, MIN_AGE_D: BAN.MIN_AGE_D, MIN_MATCHES: BAN.MIN_MATCHES });
  for (const t of ['nope', '[]', '"x"']) assert.deepEqual([...acRulesOf(t).ignored], ['json']);
});

test('AC_RULES: each key in its range is used, the rest named; a flag never under half its n or a share under 1/2; a single match never bans', () => {
  const r = acRulesOf(JSON.stringify({
    FLAG: { R: { n: 4, share: [11, 20] }, S: { n: 4, share: [2, 5] }, H: { share: [13, 20] }, A: 'x', Z: {} },
    SCORE: { DECAY: 0.75, LOW: 4, BAN: 6.5 },
    BREAKER: { ACCOUNTS: 15, ANY_ACCOUNTS: 49, MIN_AGE_D: 2, MIN_MATCHES: 3, WINDOW_S: 7200, OFF_S: 1 },
  }));
  assert.deepEqual(JSON.parse(JSON.stringify(r.FLAG)), {
    R: { n: 4, share: [11, 20] }, S: { n: 10, share: [1, 2] }, H: { n: 15, share: [13, 20] }, A: { n: 20, share: [17, 20] },
  });
  assert.deepEqual({ ...r.SCORE }, { DECAY: 0.75, LOW: 4, BAN: SCORE.BAN });
  assert.deepEqual({ ...r.BREAKER }, { ACCOUNTS: 15, ANY_ACCOUNTS: 100, WINDOW_S: 7200, OFF_S: 86400, MIN_AGE_D: 2, MIN_MATCHES: 3 });
  assert.deepEqual([...r.ignored], ['FLAG.S.n', 'FLAG.S.share', 'FLAG.A', 'FLAG.Z', 'SCORE.BAN', 'BREAKER.ANY_ACCOUNTS', 'BREAKER.OFF_S']);
  // the numbers at work: R at 6 of 11 encounters flags with the secret's [11, 20] and n 4, not with FLAG's
  assert.deepEqual(flagsOf({ r: [4, 3] }), { R: 0, S: 0, H: 0, A: 0 }, 'FLAG.R needs 5 events');
  assert.equal(flagsOf({ r: [4, 3] }, r.FLAG).R, 1);
  assert.equal(flagsOf({ r: [20, 11] }, r.FLAG).R, 1, '55 %');
  assert.equal(flagsOf({ r: [20, 10] }, r.FLAG).R, 0, '50 %');
  const s = scoreMatch({ t: 0, k: 0 }, { R: 1, S: 1, H: 0, A: 0 }, true, r.SCORE);
  assert.deepEqual([s.t, s.k, s.low, s.ban], [6, 6, true, false]);
  assert.equal(scoreMatch({ t: 0, k: 6 }, { R: 1, S: 1, H: 0, A: 0 }, true, r.SCORE).k, 0, '0.75 x 6 + 6 = 10.5: a ban, k from 0');
  const lines = [];
  acRules('{"SCORE": {"BAN": 1}}', (x) => lines.push(x));
  acRules('{"SCORE": {"BAN": 1}}', (x) => lines.push(x));
  assert.deepEqual(lines, ['AC_RULES: SCORE.BAN not used (the code\'s own values instead)']);
});

test('the breaker: more than ACCOUNTS established accounts, or more than ANY_ACCOUNTS of any age', () => {
  assert.equal(breakerTrips(20, 100), false);
  assert.equal(breakerTrips(21, 21), true);
  assert.equal(breakerTrips(0, 100), false);
  assert.equal(breakerTrips(0, 101), true);
  const b = { ...BAN, ACCOUNTS: 5, ANY_ACCOUNTS: 60 };
  assert.equal(breakerTrips(6, 6, b), true);
  assert.equal(breakerTrips(5, 60, b), false);
  assert.equal(breakerTrips(0, 61, b), true);
});
