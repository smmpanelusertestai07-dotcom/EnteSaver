// The hosts' reports to wa-api (src/host/report.js; design RESULTS): the report bodies and their
// ids, one signed send and what each answer means, and the outbox: kept until wa-api has a report,
// tried again after 30 s doubling up to every 6 hours, given up after 3 days, one flush at a time.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { OUTBOX, Outbox, REPORT_PATH, resultReport, sendReport, tamperReport } from '../src/host/report.js';
import { checkSigned } from '../src/host/sign.js';

const KEY = 'test-only-server-key-0123456789abcdef';

test('the reports: a result once per room, a tampering kick once per slot', () => {
  const row = { room: 'q-0123456789abcdef01234567', winner: 0, reason: 1, players: [] };
  assert.deepEqual(resultReport('cf', row), { id: 'q-0123456789abcdef01234567:r', host: 'cf', kind: 'result', row });
  assert.deepEqual(tamperReport('node', 'q-1', 'a'.repeat(32), 'FLOOD', 'FLOOD 160 messages', 3), {
    id: 'q-1:t:3', host: 'node', kind: 'tamper', room: 'q-1', account: 'a'.repeat(32), reason: 'FLOOD', evidence: 'FLOOD 160 messages',
  });
});

test('one send: signed with MATCH_SERVER_KEY; 200 done, 400 or 413 refused, anything else tried again', async () => {
  const seen = [];
  const answer = (status) => async (path, headers, body) => {
    seen.push({ path, headers, body });
    return new Response('{}', { status });
  };
  const report = resultReport('cf', { room: 'q-1', players: [] });
  assert.equal(await sendReport(answer(200), KEY, report, 5_000_000), 'done');
  const { path, headers, body } = seen[0];
  assert.equal(path, REPORT_PATH);
  assert.equal(await checkSigned(KEY, headers, 'POST', REPORT_PATH, body, 5_000_000), true);
  assert.equal(headers['content-type'], 'application/json');
  assert.deepEqual(JSON.parse(new TextDecoder().decode(body)), report);
  for (const [status, what] of [[400, 'refused'], [413, 'refused'], [401, 'retry'], [404, 'retry'], [500, 'retry'], [503, 'retry']]) {
    assert.equal(await sendReport(answer(status), KEY, report, 5_000_000), what, `${status}`);
  }
  const down = async () => {
    throw new TypeError('network down');
  };
  assert.equal(await sendReport(down, KEY, report, 5_000_000), 'retry');
  const n = seen.length;
  assert.equal(await sendReport(answer(200), undefined, report, 5_000_000), 'retry', 'no key: nothing sent');
  assert.equal(await sendReport(answer(200), 'short', report, 5_000_000), 'retry', 'a key too short: nothing sent');
  assert.equal(await sendReport(null, KEY, report, 5_000_000), 'retry', 'no way to wa-api');
  assert.equal(seen.length, n);
});

/** An outbox over a Map for its storage, with a clock and a wa-api that answers `status`. */
function box({ status = 200 } = {}) {
  const st = { now: 1_000_000, status, stored: new Map(), sent: [], logged: [] };
  st.box = new Outbox({
    post: async (path, headers, body) => {
      st.sent.push(JSON.parse(new TextDecoder().decode(body)).id);
      return new Response('{}', { status: st.status });
    },
    key: KEY,
    keep: (id, e) => st.stored.set(id, structuredClone(e)),
    drop: (id) => st.stored.delete(id),
    now: () => st.now,
    log: (line) => st.logged.push(line),
  });
  return st;
}

test('the outbox: kept until wa-api has it; tried again after 30 s, doubling up to 6 hours; given up after 3 days', async () => {
  const st = box({ status: 503 });
  const r = resultReport('cf', { room: 'q-1', players: [] });
  st.box.add(r);
  assert.deepEqual([...st.stored.keys()], ['q-1:r'], 'kept before it is sent');
  assert.equal(st.box.next(), st.now);
  await st.box.flush();
  assert.deepEqual(st.sent, ['q-1:r']);
  assert.deepEqual(st.stored.get('q-1:r'), { report: r, at: 1_000_000, tries: 1, next: 1_000_000 + 30000 });
  await st.box.flush();
  assert.equal(st.sent.length, 1, 'not due yet');
  // the waits: 30 s, 1, 2, 4 ... minutes, then every 6 hours
  const waits = [];
  for (let i = 0; i < 14; i++) {
    st.now = st.box.next();
    const before = st.now;
    await st.box.flush();
    waits.push(st.box.next() - before);
  }
  assert.deepEqual(waits.slice(0, 5), [60000, 120000, 240000, 480000, 960000]);
  assert.ok(waits.slice(5, 9).every((w, i) => w === Math.min(OUTBOX.FIRST_MS * 2 ** (i + 6), OUTBOX.MAX_MS)));
  assert.deepEqual(waits.slice(10), [OUTBOX.MAX_MS, OUTBOX.MAX_MS, OUTBOX.MAX_MS, OUTBOX.MAX_MS]);
  assert.deepEqual(st.logged, []);
  // 3 days after it was made: the last try, then given up (logged)
  st.now = 1_000_000 + OUTBOX.KEEP_MS;
  await st.box.flush();
  assert.equal(st.box.size, 0);
  assert.equal(st.stored.size, 0);
  assert.equal(st.box.next(), -1);
  assert.match(st.logged[0], /^wa-match: report q-1:r given up after 16 tries$/);
});

test('the outbox: a 200 drops a report, a 400 drops it with a log; a restarted host sends what it had kept', async () => {
  const st = box();
  st.box.add(resultReport('cf', { room: 'q-1', players: [] }));
  st.box.add(tamperReport('cf', 'q-1', 'a'.repeat(32), 'FLOOD', '', 0));
  await st.box.flush();
  assert.deepEqual(st.sent, ['q-1:r', 'q-1:t:0']);
  assert.equal(st.stored.size, 0);
  assert.deepEqual(st.logged, []);
  st.status = 400;
  st.box.add(resultReport('cf', { room: 'q-2', players: [] }));
  await st.box.flush();
  assert.equal(st.box.size, 0);
  assert.match(st.logged[0], /^wa-match: report q-2:r refused by wa-api after 1 tries$/);
  // a restart: the host's storage read back into a new outbox; what is not a report is ignored
  const old = box({ status: 503 });
  old.box.add(resultReport('cf', { room: 'q-3', players: [] }));
  await old.box.flush();
  const st2 = box();
  st2.now = old.now + 60000;
  for (const [id, e] of old.stored) st2.box.load(id, structuredClone(e));
  st2.box.load('junk', { nothing: 1 });
  assert.equal(st2.box.size, 1);
  await st2.box.flush();
  assert.deepEqual(st2.sent, ['q-3:r']);
  assert.equal(st2.box.size, 0);
});

test('the outbox: one flush at a time; a report added meanwhile goes in the same flush', async () => {
  const st = box();
  let release;
  const gate = new Promise((r) => { release = r; });
  const post = st.box.post;
  st.box.post = async (...a) => {
    await gate;
    return post(...a);
  };
  st.box.add(resultReport('cf', { room: 'q-1', players: [] }));
  const one = st.box.flush();
  const two = st.box.flush();
  assert.equal(one, two, 'the same flush');
  st.box.add(tamperReport('cf', 'q-1', 'a'.repeat(32), 'FLOOD', '', 1));
  release();
  await one;
  assert.deepEqual(st.sent, ['q-1:r', 'q-1:t:1'], 'each once');
  assert.equal(st.box.size, 0);
});
