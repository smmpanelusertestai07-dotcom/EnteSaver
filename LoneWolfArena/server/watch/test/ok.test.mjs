// GET /ok/<word>: what an alarm outside asks.
import assert from 'node:assert/strict';
import { afterEach, beforeEach, describe, test } from 'node:test';
import { clock } from '../../test/helpers.mjs';
import { CHECKS } from '../src/checks/all.js';
import worker from '../src/index.js';
import { MIN, at, json, quiet, world } from './helpers.mjs';

const NOW = at(27, '19:05');
const WORD = 'a-long-made-up-word-0123';
beforeEach(() => clock.set(NOW));
afterEach(() => clock.restore());

const get = async (w, path = `/ok/${WORD}`, method = 'GET') => {
  const res = await worker.fetch(new Request(`https://wa-watch.example${path}`, { method }), w.env);
  return `${res.status} ${(await res.text()).trim()}`;
};
/** A world whose important checks have all looked and are well. */
async function well(set) {
  const w = world({ OK_WORD: WORD, ...set });
  await quiet(async () => { for (const m of [-10, -5, 0]) await w.run(NOW + m * MIN); });
  return w;
}

describe('the word', () => {
  test('200 when all important checks are well and fresh, the same for HEAD', async () => {
    const w = await well();
    assert.equal(await get(w), '200 ok');
    const res = await worker.fetch(new Request(`https://wa-watch.example/ok/${WORD}`, { method: 'HEAD' }), w.env);
    assert.equal(res.status, 200);
    assert.equal(res.headers.get('cache-control'), 'no-store');
  });
  test('a wrong word, none, a short one, another way of asking: 404, and the database is not asked', async () => {
    const w = await well();
    const asked = w.own.calls;
    for (const p of ['/ok', '/ok/', '/ok/nope', `/ok/${WORD}x`, `/ok/${WORD.slice(1)}`, `/ok/${WORD}/`, `/OK/${WORD}`, `/${WORD}`]) assert.equal(await get(w, p), '404 Not found', p);
    assert.equal(await get(w, undefined, 'POST'), '404 Not found');
    assert.equal(await get({ env: { ...w.env, OK_WORD: undefined } }), '404 Not found');
    assert.equal(await get({ env: { ...w.env, OK_WORD: 'short' } }, '/ok/short'), '404 Not found');
    assert.equal(await get({ env: { ...w.env, OK_WORD: undefined } }, '/ok/undefined'), '404 Not found');
    assert.equal(w.own.calls, asked);
  });
});

describe('503 and one word', () => {
  test('the first important check that is bad, or that cannot tell', async () => {
    const w = await well();
    w.answers.MATCH = () => json(503, { ok: false, err: 'match_off' });
    w.answers.RELAY = () => json(500, {});
    await w.run(NOW + 5 * MIN);
    clock.set(NOW + 6 * MIN);
    assert.equal(await get(w), '503 match');
    delete w.answers.MATCH;
    delete w.answers.RELAY;
    w.db.broken = new Error('D1_ERROR');
    const real = world();
    w.answers.API = (req) => real.env.API.fetch(req);
    await quiet(() => w.run(NOW + 10 * MIN));
    assert.equal(await get(w), '503 coins');
    w.db.broken = null;
    await w.run(NOW + 15 * MIN);
    await w.run(NOW + 20 * MIN);
    clock.set(NOW + 21 * MIN);
    assert.equal(await get(w), '200 ok');
  });
  test('nobody looked for twelve minutes: stale', async () => {
    const w = await well();
    clock.set(NOW + 12 * MIN);
    assert.equal(await get(w), '200 ok');
    clock.set(NOW + 12 * MIN + 1);
    assert.equal(await get(w), '503 stale');
    assert.equal(await get(world({ OK_WORD: WORD })), '503 stale', 'and before the first run');
  });
  test('a trouble that is not important does not ring: a backup, a name, accounts that are nearly used up', async () => {
    const w = await well();
    w.own.db.exec("UPDATE checks SET state = 'bad', kind = 'old' WHERE id IN ('backup', 'domain', 'tickets', 'crashes')");
    w.own.db.exec("UPDATE checks SET state = 'bad', kind = 'near' WHERE id = 'accounts'");
    assert.equal(await get(w), '200 ok');
    w.own.db.exec("UPDATE checks SET kind = 'full' WHERE id = 'accounts'");
    assert.equal(await get(w), '503 accounts');
  });
  test('its own database does not answer', () => quiet(async () => {
    const w = await well();
    w.own.prepare = () => { throw new Error('D1_ERROR'); };
    assert.equal(await get(w), '503 memory');
  }));
  test('the important ones are these', () => {
    assert.deepEqual(CHECKS.filter((c) => c.must).map((c) => c.id), ['api', 'login', 'match', 'relay', 'pay', 'site', 'file', 'ledger', 'coins', 'rooms', 'accounts']);
  });
});
