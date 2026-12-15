// REPORT A PLAYER's automatic part (src/reportcheck.js): the REPORT_RULES secret as the server reads
// it. The numbers here are the tests' own, none of them the live ones (README.txt REPORTS).
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { FLAG } from '../match/src/core/anticheat.js';
import { DAY_MAX, parseRules, rulesOf } from '../src/reportcheck.js';
import { TEST_RULES } from './report_helpers.mjs';

const text = (o) => JSON.stringify(o);
const without = (k) => Object.fromEntries(Object.entries(TEST_RULES).filter(([x]) => x !== k));

test('REPORT_RULES missing, unreadable or without auto: nothing automatic; day_max read on its own', () => {
  for (const t of [undefined, '', 'not json', '[1]', 'null', '5', 'x'.repeat(6000)]) {
    assert.deepEqual({ ...rulesOf(t) }, { auto: false, shadow: true, day_max: DAY_MAX, bad: t === undefined || t === '' ? '' : 'json' }, String(t).slice(0, 20));
  }
  assert.deepEqual({ ...rulesOf(text({ day_max: 7 })) }, { auto: false, shadow: true, day_max: 7, bad: '' });
  assert.deepEqual({ ...rulesOf(text({ day_max: 0, auto: false })) }, { auto: false, shadow: true, day_max: 0, bad: '' }, '0: reports paused');
  for (const d of [-1, 1.5, '7', null, 2e6]) assert.equal(rulesOf(text({ day_max: d })).day_max, DAY_MAX, String(d));
  assert.deepEqual({ ...rulesOf(text({ ...TEST_RULES, auto: 'yes' })) }, { auto: false, shadow: true, day_max: 40, bad: 'auto' });
  assert.equal(rulesOf(text({ ...TEST_RULES, auto: false })).auto, false);
});

test('REPORT_RULES: every field checked; one missing or out of range turns everything off (by its name)', () => {
  const r = rulesOf(text(TEST_RULES));
  assert.equal(r.auto, true);
  assert.equal(r.bad, '');
  assert.deepEqual({ ...r, pool: { ...r.pool }, min_events: { ...r.min_events } }, { ...TEST_RULES, bad: '' });
  assert.equal(rulesOf(text(without('shadow'))).shadow, true, 'shadow missing: on');
  assert.equal(rulesOf(text(without('day_max'))).day_max, DAY_MAX);
  for (const k of Object.keys(TEST_RULES).filter((x) => !['auto', 'shadow', 'day_max'].includes(x))) {
    const off = rulesOf(text(without(k)));
    assert.deepEqual([off.auto, off.bad], [false, k], `${k} missing`);
  }
  for (const [k, v] of [
    ['shadow', 'no'], ['window_d', 0], ['window_d', 91], ['window_d', 1.5], ['trigger', 1], ['min_age_h', -1], ['min_matches', -1], ['rep_min', 1.5],
    ['rep_prior', [1]], ['rep_prior', [0, 0]], ['rep_prior', [-1, 2]], ['recheck_h', 1000], ['days', 15], ['last_n', 0], ['min_matches_t', 0],
    ['min_events', { r: 1, s: 1, h: 1 }], ['min_events', { r: -1, s: 1, h: 1, a: 1 }], ['pool', { R: [1, 2], S: [1, 2], H: [1, 2] }],
    ['pool', { R: [3, 2], S: [1, 2], H: [1, 2], A: [1, 2] }], ['pool', { R: [1, 0], S: [1, 2], H: [1, 2], A: [1, 2] }], ['ban_points', 0],
    ['clear_points', -1], ['leave', { last_n: 4, min: 5, clear_max: 0 }], ['leave', { last_n: 4, min: 2 }], ['reveal_h', '6'],
  ]) {
    const off = rulesOf(text({ ...TEST_RULES, [k]: v }));
    assert.deepEqual([off.auto, off.bad, off.day_max], [false, k, 40], `${k} ${JSON.stringify(v)}`);
  }
});

test('REPORT_RULES: a pooled flag is never looser than one match\'s flag (anticheat.js FLAG)', () => {
  const r = rulesOf(text({ ...TEST_RULES, min_events: { r: 0, s: 1, h: 99, a: 2 }, pool: { R: [1, 2], S: [1, 3], H: [99, 100], A: [0, 1] } }));
  assert.equal(r.auto, true);
  assert.deepEqual({ ...r.min_events }, { r: FLAG.R.n, s: FLAG.S.n, h: 99, a: FLAG.A.n });
  assert.deepEqual({ ...r.pool }, { R: FLAG.R.share, S: FLAG.S.share, H: [99, 100], A: FLAG.A.share });
});

test('parseRules: read once per text; an unusable secret logged once, by the field\'s name only', () => {
  const logged = [];
  const error = console.error;
  console.error = (...a) => logged.push(a.join(' '));
  try {
    const t = text({ ...TEST_RULES, days: 99, secret_note: 'x' });
    const a = parseRules(t);
    assert.equal(parseRules(t), a);
    assert.equal(a.auto, false);
    assert.deepEqual(logged, ['wa-api: REPORT_RULES is not used (days): every report waits for the owner']);
    assert.equal(parseRules(undefined).auto, false);
    assert.equal(logged.length, 1, 'no secret: nothing to log');
  } finally {
    console.error = error;
  }
});
