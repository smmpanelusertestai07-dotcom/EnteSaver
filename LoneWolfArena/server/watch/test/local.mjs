// THE WATCH ON CLOUDFLARE'S OWN RUNTIME (workerd, by the miniflare that comes with wrangler), on this machine only and
// by hand: what a test with node:sqlite cannot show, that the real D1 takes every statement, and how many rows it says
// it read. Nothing here calls anything outside this machine.
//
//   node watch/test/local.mjs [players, 10000]      from the folder server (0: only the first part)
//
// First one run against the real wa-api, wa-pay and wa-relay beside it, and its two pages. Then a whole day of runs, midnight and the hourly
// sums among them, with so many players in the database and new rows every five minutes: calls and rows, the most in one
// run and in all. README.txt (WHAT IT COSTS) has these numbers.
import { readFileSync, readdirSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { Log, LogLevel, Miniflare, Response as Answer, convertV4MiniflareOptions } from 'miniflare';
import { CHECKS } from '../src/checks/all.js';

const SERVER = fileURLToPath(new URL('../../', import.meta.url));
const MIN = 60000;
const DAY = 1440 * MIN;
const IST = 330 * MIN;
const players = Number(process.argv[2] ?? 10000);
const WORD = 'made-up-word-of-a-local-try';
const KEY = 'made-up-key-of-a-local-try-0123456789';

/** A Worker's main module and every file of ours it imports. */
function modulesOf(main) {
  const seen = new Set();
  const todo = [resolve(SERVER, main)];
  while (todo.length) {
    const file = todo.pop();
    if (seen.has(file)) continue;
    seen.add(file);
    for (const m of readFileSync(file, 'utf8').matchAll(/^\s*(?:(?:import|export)\b[^'"`;]*?\bfrom|import)\s*'(\.[^']+)'/gm)) todo.push(resolve(dirname(file), m[1]));
  }
  return [...seen].map((path) => ({ type: 'ESModule', path }));
}
const toml = (f) => readFileSync(resolve(SERVER, f), 'utf8');
const worker = (name, dir, more) => ({
  name, modulesRoot: SERVER, modules: modulesOf(`${dir}src/index.js`), compatibilityDate: /^compatibility_date = "([^"]+)"/m.exec(toml(`${dir}wrangler.toml`))[1], ...more });

const APK = '/dl/game.apk';
const outside = ({ url, method, headers }) => {
  if (url === 'https://play.example/') return new Answer('<!doctype html>', { headers: { 'content-type': 'text/html' } });
  if (url === 'https://play.example/get') return new Answer(null, { status: 302, headers: { location: APK } });
  if (url === `https://play.example${APK}` && headers.get('range')) {
    const at = /\d+/.exec(headers.get('range'))[0];
    return new Answer('P', { status: 206, headers: { 'content-range': `bytes ${at}-${at}/150000000`, 'content-type': 'application/vnd.android.package-archive' } });
  }
  if (url === `https://play.example${APK}`) return new Answer(new Uint8Array([0x50, 0x4b, 3, 4]), { headers: { 'content-type': 'application/vnd.android.package-archive' } });
  if (url.startsWith('https://rdap.org/')) return Answer.json({ events: [{ eventAction: 'expiration', eventDate: '2027-12-01T00:00:00Z' }] });
  return new Answer(`nothing at ${method} ${url}`, { status: 404 });
};
const databases = { DB: 'game', DIAG: 'crashes', BACKUP: 'copies', WATCH: 'watch' };
const log = [];
const start = async (services) => {
  const mf = new Miniflare(convertV4MiniflareOptions({
    cf: false, host: '127.0.0.1', port: 0, log: new Log(LogLevel.NONE), logRequests: false,
    handleStructuredLogs: ({ level, message }) => { if (level !== 'log' && level !== 'info') log.push(`${level}: ${message}`); },
    workers: [
      worker('wa-watch', 'watch/', { d1Databases: databases, bindings: { SITE_URL: 'https://play.example', OK_WORD: WORD, NUMBERS_KEY: KEY }, outboundService: outside, ...services }),
      worker('wa-api', '', { d1Databases: { DB: 'game' }, bindings: { TEST_MODE: 'false', MAX_ACCOUNTS: '100000', IP_KEY: Buffer.alloc(32, 7).toString('base64') } }),
      worker('wa-pay', 'pay/', { d1Databases: { DB: 'game' } }),
      worker('wa-relay', 'relay/', { d1Databases: { DB: 'game' }, durableObjects: { HUB: { className: 'Hub', useSQLite: true } } }),
    ],
  }));
  await mf.ready;
  const db = Object.fromEntries(await Promise.all(Object.keys(databases).map(async (b) => [b, await mf.getD1Database(b, 'wa-watch')])));
  for (const [b, dirs] of [['DB', ['migrations/', 'pay/migrations/']], ['DIAG', ['diag/migrations/']], ['BACKUP', ['backup/migrations/']], ['WATCH', ['watch/migrations/']]]) {
    for (const dir of dirs) {
      for (const f of readdirSync(resolve(SERVER, dir)).filter((n) => /^\d{4}_.*\.sql$/.test(n)).sort()) await db[b].batch(statements(readFileSync(resolve(SERVER, dir, f), 'utf8')).map((s) => db[b].prepare(s)));
    }
  }
  return { mf, db, watch: await mf.getWorker('wa-watch') };
};
/** The statements of a migration (a trigger's body has semicolons of its own). */
function statements(sql) {
  const out = [];
  let one = '';
  for (const line of sql.split('\n')) {
    const code = line.replace(/--.*$/, '');
    if (!code.trim()) continue;
    one += `${code}\n`;
    if (!/;\s*$/.test(code) || (/\bCREATE TRIGGER\b/i.test(one) && !/\bEND;\s*$/i.test(one))) continue;
    out.push(one.trim().replace(/;$/, ''));
    one = '';
  }
  return out;
}
const only = async (p) => (await p).results;

// ---- one run with the real ones beside it ---------------------------------------------------------------------------
{
  const { mf, db, watch } = await start({ serviceBindings: { API: 'wa-api', PAY: 'wa-pay', RELAY: 'wa-relay' } });
  const t = performance.now();
  const r = await watch.scheduled({ scheduledTime: new Date(), cron: '*/5 * * * *' });
  const rows = await only(db.WATCH.prepare('SELECT id, state, kind, n, ms FROM checks ORDER BY id').all());
  console.log(`one run beside the real wa-api, wa-pay and wa-relay: ${r.outcome} in ${Math.round(performance.now() - t)} ms`);
  for (const x of rows) console.log(`  ${x.id.padEnd(12)} ${x.state} ${x.kind} ${x.n} ${x.ms === null ? '' : `${x.ms} ms`}`);
  const missing = CHECKS.map((c) => c.id).filter((id) => !rows.some((x) => x.id === id));
  console.log(`  not in the first run: ${missing.join(', ') || 'none'}`);
  const page = async (path, headers) => { const a = await watch.fetch(`https://wa-watch.example${path}`, { headers }); return [a.status, await a.text()]; };
  const [first, again] = [await page('/numbers', { 'x-watch-key': KEY }), await page('/numbers', { 'x-watch-key': KEY })];
  console.log(`  /ok/<word>: ${(await page(`/ok/${WORD}`)).join(' ').trim()}; /ok/another: ${(await page('/ok/another-word-of-a-try')).join(' ').trim()}; /: ${(await page('/'))[0]}`);
  console.log(`  /numbers: ${first[0]}, ${first[1].length} characters, ${Object.keys(JSON.parse(first[1]).checks).length} checks, the same answer again: ${first[1] === again[1]}; without the key ${(await page('/numbers'))[0]}`);
  await mf.dispose();
}

// ---- a day of runs --------------------------------------------------------------------------------------------------
if (players > 0) {
  const said = (body, status = 200) => async () => Answer.json(body, { status });
  const { mf, db, watch } = await start({ serviceBindings: {
    API: async (req) => (new URL(req.url).pathname === '/v1/status' ? Answer.json({ ok: true, cfg: { max_accounts: 100000 } }) : Answer.json({ ok: false, err: 'hello' }, { status: 401 })),
    PAY: said({ ok: true }), RELAY: said({ ok: true }), MATCH: said({ ok: false, err: 'sig' }, 401) } });
  const from = Math.floor((Date.now() + IST) / DAY) * DAY - IST + DAY - 60 * MIN;            // 23:00 in India
  const N = players;
  const fill = (sql, ...v) => db.DB.prepare(sql).bind(...v).run();
  const count = (n) => `WITH RECURSIVE i(x) AS (SELECT 1 UNION ALL SELECT x + 1 FROM i WHERE x < ${n})`;
  // (thirty days of players, each with twelve rows in the book; 2 matches a day for each player of the day; rooms, orders)
  await fill(`${count(N)} INSERT INTO accounts (id, pk, name, ver, coins, created, seen)
    SELECT printf('%032x', x), 'key ' || x, 'P' || x, '1', 120, ?1 - x * 30 * ${DAY} / ${N}, MIN(?1 - 1, ?1 - x * 30 * ${DAY} / ${N} + abs(random() % (20 * ${DAY}))) FROM i`, from);
  for (let n = 0; n < 12; n++) await fill(`INSERT INTO ledger (pid, d, kind, ref, at, bal) SELECT id, 10, 'bonus', '', created + ${n}, ${(n + 1) * 10} FROM accounts`);
  const row = (n) => `json_object('endTick', 14400, 'lateTicks', 0, 'players', json_array(${Array.from({ length: n }, (_, i) => `json_object('slot', ${i}, 'left', 0, 'k', 3, 'd', 2, 'aim', 'x')`).join(', ')}))`;
  const matches = (a, b, n) => fill(`${count(n)} INSERT INTO match_results (room, report, host, mode, reason, winner, players, row, op, at)
    SELECT 'q-' || ?1 || '-' || x, 'r-' || ?1 || '-' || x, 'cf', 1 + x % 3, 0, 0, 2, ${row(4)}, '', ?1 + x * (?2 - ?1) / ${n + 1} FROM i`, a, b);
  const daily = Math.max(300, Math.round(N / 5));
  for (let d = 7; d > 0; d--) await matches(from - d * DAY, from - (d - 1) * DAY, daily * 2);
  await fill(`${count(4000)} INSERT INTO challenges (tid, host, host_name, name, code, fee, size, total, created, state, started, deadline, pot)
    SELECT printf('%016x', x), 'h', 'H', 'N', '1', 10, 1, 2, ?1 - x * ${8 * MIN}, 'done', ?1 - x * ${8 * MIN}, ?1 - x * ${8 * MIN} + ${30 * MIN}, 20 FROM i`, from);
  await db.BACKUP.prepare(`INSERT INTO backup_runs (day, started, state) VALUES ('today', ?1, 'ok')`).bind(from).run();
  await fill(`${count(daily)} INSERT INTO ip_days (h, day, n) SELECT 'net ' || x, ?1, 1 + x % 3 FROM i`, Math.floor((from + IST) / DAY));

  let first = 0;
  let most = { rows: 0, calls: 0 };
  const all = { rows: 0, calls: 0, written: 0, asked: 0 };
  const hours = new Map();
  const t = performance.now();
  for (let now = from; now < from + DAY; now += 5 * MIN) {
    const n = Math.round(daily * 2 / 288);
    await matches(now - 5 * MIN, now, n);
    await fill(`INSERT INTO ledger (pid, d, kind, ref, at, bal) SELECT id, 0, 'bonus', '', ?1, 120 FROM accounts LIMIT ${n * 4}`, now - 1);
    await fill(`INSERT INTO ip_days (h, day, n) SELECT 'more ' || ?1 || '-' || rowid, ?2, 1 FROM accounts LIMIT ${Math.round(daily / 288)}`, now, Math.floor((now - 1 + IST) / DAY));
    await watch.scheduled({ scheduledTime: new Date(now), cron: '*/5 * * * *' });
    const [mark] = await only(db.WATCH.prepare(`SELECT v FROM marks WHERE k = 'run'`).all());
    const r = JSON.parse(mark.v);
    const h = new Date(now + IST).toISOString().slice(11, 13);
    hours.set(h, (hours.get(h) ?? 0) + r.rows);
    all.rows += r.rows; all.calls += r.calls; all.asked += r.asked;
    first ||= r.rows;
    if (now > from && r.rows > most.rows) most = { ...most, rows: r.rows, at: new Date(now + IST).toISOString().slice(11, 16) };
    if (r.calls + r.asked > most.calls) most = { ...most, calls: r.calls + r.asked };
  }
  console.log(`\na day with ${N} players (288 runs in ${Math.round((performance.now() - t) / 1000)} s):`);
  console.log(`  rows read: ${all.rows} (${(all.rows / 50000).toFixed(1)} % of the free plan's 5,000,000), ${first} of them in the very first run, else ${most.rows} at most, at ${most.at}`);
  console.log(`  calls: ${all.calls} to databases and ${all.asked} to addresses, most in one run ${most.calls} of 50`);
  console.log(`  rows by hour: ${[...hours].map(([h, n]) => `${h}: ${n}`).join(', ')}`);
  const bad = await only(db.WATCH.prepare(`SELECT id, state, kind, n FROM checks WHERE state != 'ok' ORDER BY id`).all());
  console.log(`  not ok at the end: ${bad.map((b) => `${b.id} ${b.state} ${b.kind}`).join(', ') || 'none'}`);
  const [night] = await only(db.WATCH.prepare(`SELECT v FROM marks WHERE k = 'night'`).all());
  console.log(`  the night count read ${JSON.parse(night.v).read} rows: ${(await only(db.WATCH.prepare('SELECT k, v, mark FROM nights ORDER BY k').all())).map((x) => `${x.k} ${x.v}${x.mark === 'ok' ? '' : ` ${x.mark}`}`).join(', ')}`);
  await mf.dispose();
}
for (const [line, n] of Map.groupBy(log, (x) => x)) console.log(`${n.length} x ${line.slice(0, 300)}`);
