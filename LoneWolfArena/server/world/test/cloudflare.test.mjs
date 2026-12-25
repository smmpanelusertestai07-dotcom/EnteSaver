// The tool that puts the test world into a Cloudflare account (../cloudflare.mjs) against a stand-in for its
// API (cloudflare-provider.mjs): no network, no waiting, no account. The live game is in the same account, so
// what the tool may not do comes first: every other name, id, setting and statement is refused before it is
// sent. Then its ways: up, cut off at every step and sent again, two at once, update, down.
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { mkdirSync, mkdtempSync, readFileSync, readdirSync, rmSync, statSync, symlinkSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { test } from 'node:test';
import { MARK, NEEDS, PARTS, idsIn, migrationsOf, nameOf, newKeys, settingsOf } from '../cf_build.mjs';
import { ALLOWANCE, matchCost, nothing } from '../cf_day.js';
import { addressOf } from '../check.mjs';
import { ROOM, SQL, callsOf, checkOutside, clientFor, filesFrom, free, hold, run, wrongOf } from '../cloudflare.mjs';
import { NEW_ACCOUNTS, NO_MONEY, SERVER } from '../world.mjs';
import { ACCOUNT, LIVE, NAME, cloudflare } from './cloudflare-provider.mjs';

const live = idsIn(SERVER)[0];
const DB = '00000000-0000-4000-8000-000000000001';
const COMMIT = 'c0ffee'.padEnd(40, '0');
const NEXT = 'beef'.padEnd(40, '0');
const HOST = `wolf-world-front.${NAME}.workers.dev`;
const MIGRATIONS = migrationsOf(SERVER).map(([, sql]) => sql);
const git = (args) => {
  if (args[0] === 'rev-parse') return { 'main^{commit}': COMMIT, 'next^{commit}': NEXT, 'mine^{commit}': 'abc'.padEnd(40, '0'), 'old^{commit}': 'def'.padEnd(40, '0') }[args.at(-1)] ?? '';
  if (args[0] === 'branch') return args.at(-1).startsWith('abc') ? '' : '  origin/main\n';
  if (args[0] === 'show') return args[1].startsWith('def') ? '' : 'a front';
  throw new Error(`git ${args}`);
};
// (what a Worker is made of does not matter here: cloudflare_world.test.mjs has the real ones, and so has the last test)
const EXPORTS = { api: ['Day', 'default'], match: ['MatchRoomObject', 'MatchmakerObject', 'default'], relay: ['Hub', 'default'], front: ['default'] };
const bundles = () => Object.fromEntries(PARTS.map((p) => [p, { file: `cf_${p}.js`, files: [`cf_${p}.js`], text: `// ${p}\n${'x'.repeat(2000)}`, inputs: [`world/cf_${p}.js`], exports: EXPORTS[p], imports: [] }]));

async function desk(t, options = {}, { outside = () => true, env, build = async () => ({ server: SERVER, bundles: bundles() }), kept } = {}) {
  const p = await cloudflare({ live, ...options });
  const dir = mkdtempSync(join(tmpdir(), 'wolf-world-tool-'));
  t.after(() => {
    p.stop();
    rmSync(dir, { recursive: true, force: true });
  });
  const file = join(dir, 'world.json');
  if (kept) writeFileSync(file, JSON.stringify(kept));
  const asked = [];
  const readKept = (f) => {
    try {
      return JSON.parse(readFileSync(f, 'utf8'));
    } catch {
      return null;
    }
  };
  const gates = new Set(kept?.gate ? [kept.gate] : []);
  const tool = async (...argv) => {
    const at = argv.includes('--file') ? [] : ['--file', file];
    const lines = [];
    const code = await run([...argv, ...at], {
      api: p.api, env: env ?? { CLOUDFLARE_API_TOKEN: p.bearer }, say: (l) => lines.push(l), sleep: p.clock.sleep, now: p.clock.now, git, build,
      outside: async (f, o) => {
        asked.push({ url: addressOf(readFileSync(f, 'utf8')).url, look: o.look === true });
        return outside();
      },
    });
    const text = lines.join('\n');
    const now = readKept(argv.includes('--file') ? argv[argv.indexOf('--file') + 1] : file);
    if (now?.gate) gates.add(now.gate);
    // what is never said, whatever happened: the token, the account, a name there, a gate, a key, an id, a mail address
    const secrets = Object.values(p.world().parts).flatMap((s) => s.upload?.metadata.bindings.filter((b) => b.type === 'secret_text').map((b) => b.text) ?? []);
    for (const s of [p.bearer, ACCOUNT, NAME, live, ...gates, ...secrets, 'a-private-thing', '@example.com', ...p.bases.keys()]) assert.ok(!text.includes(s), text);
    assert.deepEqual(p.touched, [], 'the live game');
    return { code, text, kept: now };
  };
  return { ...p, tool, asked, file, dir };
}
const up = async (t, options, more) => {
  const d = await desk(t, options, more);
  const r = await d.tool('up', 'main', '--go');
  assert.equal(r.code, 0, r.text);
  d.calls.length = 0;
  return { ...d, first: r };
};
/** Everything of the world as it should be after an up of this commit. */
function whole(d, commit = COMMIT) {
  const { parts, base } = d.world();
  assert.deepEqual(Object.keys(parts).sort(), ['wolf-world-api', 'wolf-world-front', 'wolf-world-match', 'wolf-world-relay']);
  const of = (part) => parts[nameOf(part)];
  const said = (part) => Object.fromEntries(of(part).upload.metadata.bindings.map((b) => [b.name, b]));
  const marks = (what) => PARTS.map((p) => of(p).tags.find((x) => x.startsWith(`${what}-`))).filter(Boolean);
  for (const p of PARTS) {
    assert.deepEqual(of(p).address, { enabled: p === 'front', previews_enabled: false }, p);
    assert.equal(of(p).tags[0], MARK);
  }
  assert.deepEqual([...new Set(marks('commit'))], [`commit-${commit}`]);
  assert.equal(new Set(marks('run')).size, 1, 'all four of one run');
  assert.equal(new Set(marks('keys')).size, 1);
  // each names the others, and all of them the one database of the world
  assert.equal(said('api').MATCH.service, 'wolf-world-match');
  const [id] = [...d.bases].find(([, b]) => b.name === 'wolf-world');
  for (const p of ['api', 'match', 'relay']) assert.equal(said(p).DB.id, id);
  assert.equal(said('api').MATCH_TICKET_KEY.text, said('match').MATCH_TICKET_KEY.text);
  assert.equal(said('api').MATCH_SERVER_KEY_CF.text, said('match').MATCH_SERVER_KEY_CF.text);
  assert.equal(said('api').MATCH_CF_URL.text, `https://${HOST}`);
  assert.deepEqual(base.prepare('SELECT name FROM d1_migrations ORDER BY id').all().map((r) => r.name), migrationsOf(SERVER).map(([n]) => n));
  assert.equal(base.prepare("SELECT v FROM config WHERE k = 'features'").get().v, JSON.stringify(NO_MONEY));
  assert.equal(base.prepare("SELECT v FROM config WHERE k = 'room_pass'").get().v, 'true', 'no stranger near a room');
  assert.equal(base.prepare("SELECT COUNT(*) AS n FROM world_kit WHERE k = 'run'").get().n, 0, 'nobody holds it any more');
  const kept = JSON.parse(readFileSync(d.file, 'utf8'));
  assert.equal(said('front').GATE.text, kept.gate);
  assert.equal(kept.url, `https://${HOST}/${kept.gate}`);
  return { said, id, kept, gate: kept.gate, keys: said('api').MATCH_TICKET_KEY.text };
}

// ------------------------------------------------------------ what may leave

const nowhere = (o, more = {}) => clientFor({
  api: 'http://127.0.0.1:9', calls: callsOf(o), token: 'x', never: () => idsIn(SERVER), sleep: async () => {}, ...more,
});
const KNOWN = { account: ACCOUNT, db: DB, migrations: MIGRATIONS };
const refused = (send, method, path, body, why = /refused here, nothing was sent/) => assert.throws(() => send.fits(method, path, body), why, `${method} ${path} ${JSON.stringify(body)?.slice(0, 200)}`);
const at = (rest) => `/accounts/${ACCOUNT}${rest}`;
const NEW = '?excludeScript=true&bindings_inherit=strict';
const uploadFor = (part, more = {}) => ({
  metadata: settingsOf(part, {
    server: SERVER, database: DB, origin: `https://${HOST}`, gate: 'g'.repeat(32), keys: newKeys(), share: 40, messages: 1, note: 'the test world, commit c0ffee000000',
    marks: [`commit-${COMMIT}`, `run-${'0'.repeat(16)}`, ...(part === 'front' ? [`gate-${'0'.repeat(16)}`] : part === 'relay' ? [] : [`keys-${'0'.repeat(16)}`])], ...more,
  }), module: 'x'.repeat(2000),
});

test('the list: four Workers of fixed names and one database, and nothing else of the account', () => {
  const send = nowhere(KNOWN);
  for (const part of PARTS) assert.equal(send.fits('PUT', at(`/workers/scripts/${nameOf(part)}${NEW}`), uploadFor(part)), undefined, 'the good one is let through');
  for (const name of [...LIVE, 'wolf-world', 'wolf-world-', 'wolf-world-api2', 'wolf-world-x', 'WOLF-WORLD-API', 'wolf-world-api/../wa-api', 'wolf-world-api%2f..%2fwa-api', 'x-wolf-world-api']) {
    refused(send, 'PUT', at(`/workers/scripts/${name}${NEW}`), uploadFor('api'));
    refused(send, 'DELETE', at(`/workers/scripts/${name}?force=true`));
    refused(send, 'POST', at(`/workers/scripts/${name}/subdomain`), { enabled: false, previews_enabled: false });
    refused(send, 'GET', at(`/workers/scripts/${name}/script-settings`));
  }
  const other = '00000000-0000-4000-8000-000000000002';
  for (const id of [live, other, '', '..', DATABASES]) {
    refused(send, 'POST', at(`/d1/database/${id}/query`), { sql: SQL.tables });
    refused(send, 'DELETE', at(`/d1/database/${id}`));
  }
  for (const [method, path, body] of [
    ['GET', '/accounts'], ['GET', '/accounts?per_page=50'], ['GET', at('')], ['PUT', at(''), { name: 'x' }], ['GET', at('/members')], ['GET', '/user'], ['GET', '/user/tokens'], ['POST', '/user/tokens', {}], ['GET', '/zones'], ['DELETE', '/zones/x'],
    ['GET', at('/billing/profile')], ['GET', at('/subscriptions')], ['PUT', at('/workers/subdomain'), { subdomain: 'x' }], ['DELETE', at('/workers/subdomain')], ['GET', at('/storage/kv/namespaces')], ['GET', at('/r2/buckets')], ['DELETE', at('/r2/buckets/x')],
    ['PUT', at('/workers/scripts/wolf-world-api/schedules'), [{ cron: '* * * * *' }]], ['PUT', at('/workers/scripts/wolf-world-api/secrets'), { name: 'x', text: 'y', type: 'secret_text' }], ['POST', at('/workers/scripts/wolf-world-api/tails'), {}],
    ['GET', at('/workers/scripts/wolf-world-api')], ['GET', at('/workers/scripts/wolf-world-api/content')], ['PATCH', at('/workers/scripts/wolf-world-api/settings'), {}], ['PUT', at('/workers/domains'), {}], ['GET', at('/workers/durable_objects/namespaces')],
    ['POST', at(`/d1/database/${DB}/export`), {}], ['POST', at(`/d1/database/${DB}/import`), {}], ['POST', at(`/d1/database/${DB}/time_travel/restore`), {}], ['POST', at(`/d1/database/${DB}/raw`), { sql: SQL.tables }], ['PATCH', at(`/d1/database/${DB}`), {}],
    ['DELETE', at('/workers/scripts/wolf-world-api')], ['DELETE', at('/workers/scripts/wolf-world-api?force=true&x=1')], ['DELETE', at('/d1/database')], ['PUT', at('/workers/scripts/wolf-world-api'), uploadFor('api')],
    ['GET', `/accounts/${'f'.repeat(32)}/workers/scripts`], ['DELETE', `/accounts/${'f'.repeat(32)}/workers/scripts/wolf-world-api?force=true`], ['GET', `//world.example${at('/workers/scripts')}`], ['get', at('/workers/scripts')], ['GET', at('/workers/scripts\n')],
    ['GET', at('/workers/scripts'), {}], ['POST', at('/d1/database'), { name: 'wolf-arena', primary_location_hint: 'apac' }], ['POST', at('/d1/database'), { name: 'wolf-world' }], ['POST', at('/d1/database'), { name: 'wolf-world', primary_location_hint: 'apac', jurisdiction: 'eu' }],
  ]) refused(send, method, path, body);
  // the three inner Workers can not be given an address, nobody a preview address
  for (const part of ['api', 'relay', 'match']) refused(send, 'POST', at(`/workers/scripts/${nameOf(part)}/subdomain`), { enabled: true, previews_enabled: false });
  for (const part of PARTS) refused(send, 'POST', at(`/workers/scripts/${nameOf(part)}/subdomain`), { enabled: false, previews_enabled: true });
  assert.equal(send.fits('POST', at('/workers/scripts/wolf-world-front/subdomain'), { enabled: true, previews_enabled: false }), undefined);
  // a database of this name that is not known to be the tool's own is asked for its tables, and nothing more is done to it
  const strange = nowhere({ ...KNOWN, mine: false });
  assert.equal(strange.fits('POST', at(`/d1/database/${DB}/query`), { sql: SQL.tables }), undefined);
  refused(strange, 'DELETE', at(`/d1/database/${DB}`));
  for (const sql of [SQL.setup, SQL.counts, SQL.moneyOff, MIGRATIONS[0], hold('0123456789abcdef')]) refused(strange, 'POST', at(`/d1/database/${DB}/query`), { sql });
  refused(strange, 'PUT', at(`/workers/scripts/wolf-world-api${NEW}`), uploadFor('api'));
  // before the account and the world's own database are known, nothing of them can be changed at all
  assert.deepEqual(callsOf(), [['GET', /^\/accounts\?per_page=50$/]]);
  const early = callsOf({ account: ACCOUNT });
  assert.ok(!early.some(([method, path]) => method === 'PUT' || path.source.includes('query') || (method === 'DELETE' && path.source.includes('d1'))));
});
const DATABASES = 'wolf-arena';

test('what a Worker may be: its own module, its own database, its own three neighbours, and no other setting', () => {
  const send = nowhere(KNOWN);
  const put = (part, change) => {
    const body = structuredClone(uploadFor(part));
    change(body.metadata, body);
    refused(send, 'PUT', at(`/workers/scripts/${nameOf(part)}${NEW}`), body);
  };
  const binding = (part, name, change) => put(part, (m) => Object.assign(m.bindings.find((b) => b.name === name), change));
  const more = (part, b) => put(part, (m) => m.bindings.push(b));
  binding('api', 'DB', { id: '00000000-0000-4000-8000-000000000002' });
  binding('api', 'DB', { id: live });
  binding('match', 'DB', { database_id: DB });
  for (const to of LIVE) {
    binding('api', 'MATCH', { service: to });
    binding('front', 'API', { service: to });
    binding('relay', 'DAY', { script_name: to });
    more('front', { type: 'service', name: 'MORE', service: to });
  }
  binding('match', 'API', { service: 'wolf-world-match' });
  binding('match', 'API', { environment: 'production' });
  binding('match', 'API', { entrypoint: 'x' });
  binding('relay', 'HUB', { namespace_id: 'f'.repeat(32) });
  binding('match', 'ROOM', { class_name: 'Hub' });
  binding('match', 'DAY', { script_name: undefined });
  binding('front', 'GATE', { text: 'short' });
  binding('api', 'MATCH_TICKET_KEY', { text: 'hello' });
  binding('api', 'MATCH_TICKET_KEY', { type: 'plain_text', name: 'match_ticket_key' });
  for (const b of [
    { type: 'kv_namespace', name: 'KV', namespace_id: 'f'.repeat(32) }, { type: 'r2_bucket', name: 'R2', bucket_name: 'x' }, { type: 'queue', name: 'Q', queue_name: 'x' }, { type: 'secrets_store_secret', name: 'S', store_id: 'x', secret_name: 'y' },
    { type: 'dispatch_namespace', name: 'D', namespace: 'x' }, { type: 'version_metadata', name: 'V' }, { type: 'secret_text', name: 'PAY_KEY', text: 'x' }, { type: 'inherit', name: 'PAY_KEY' }, { type: 'inherit', name: 'IP_KEY', old_name: 'X' },
    { type: 'd1', name: 'MORE', id: DB }, { type: 'd1', name: 'DB', id: DB }, { type: 'send_email', name: 'MAIL' }, { type: 'browser', name: 'B' }, { type: 'plain_text', name: 'lower', text: 'x' }, { type: 'plain_text', name: 'LONG', text: 'x'.repeat(5001) }, null,
  ]) more('api', b);
  more('front', { type: 'd1', name: 'DB', id: DB });
  more('front', { type: 'plain_text', name: 'X', text: 'y' });
  for (const change of [
    (m) => (m.logpush = true), (m) => (m.tail_consumers = [{ service: 'wa-diag' }]), (m) => (m.placement = { mode: 'smart' }), (m) => (m.migrations = { new_tag: 'v1' }), (m) => (m.usage_model = 'unbound'), (m) => (m.limits = { cpu_ms: 300000 }),
    (m) => (m.observability = { enabled: true }), (m) => (m.compatibility_flags = ['nodejs_compat']), (m) => (m.compatibility_date = 'today'), (m) => (m.main_module = 'cf_front.js'), (m) => (m.keep_bindings = ['d1']), (m) => (m.assets = {}),
    (m) => (m.exports.Day.storage = 'legacy-kv'), (m) => (m.exports.Day = { type: 'durable-object', state: 'transferred', transferred_to: 'wa-relay' }), (m) => (m.exports.Hub = { type: 'durable-object', storage: 'sqlite' }), (m) => delete m.exports,
    (m) => (m.tags = []), (m) => (m.tags[0] = 'mine'), (m) => m.tags.push('more'), (m) => (m.annotations = { 'workers/message': 'something else' }), (m) => (m.bindings = {}), (m, b) => (b.module = 'x'), (m, b) => (b.module = 'x'.repeat(3e6)), (m, b) => (b.more = 'x'),
  ]) put('api', change);
  put('match', (m) => (m.tags[3] = `gate-${'0'.repeat(16)}`));
  assert.deepEqual(uploadFor('match').metadata.code_update_strategy, { mode: 'deferred', max_delay: 3600 }, 'an update waits for its matches, as at the live one');
  for (const s of [{ mode: 'immediate' }, { mode: 'deferred' }, { mode: 'deferred', max_delay: 86401 }, { mode: 'deferred', max_delay: '60' }, { mode: 'deferred', max_delay: 60, more: 1 }]) put('match', (m) => (m.code_update_strategy = s));
  put('api', (m) => (m.code_update_strategy = { mode: 'deferred', max_delay: 60 }));
  // who says the gun of a quick 1 V 1: a word for the match server, one of two
  const gun = (text) => ({ type: 'plain_text', name: 'DUEL_GUN', text });
  for (const word of ['pick', 'deal']) {
    const body = uploadFor('match', { gun: word });
    assert.deepEqual(body.metadata.bindings.find((b) => b.name === 'DUEL_GUN'), gun(word));
    assert.equal(send.fits('PUT', at(`/workers/scripts/wolf-world-match${NEW}`), body), undefined, word);
  }
  for (const b of [gun('strong'), gun(''), { ...gun('deal'), name: 'ROOM_LIMITS' }]) more('match', b);
  for (const part of ['relay', 'front']) more(part, gun('deal'));
  // the halls a custom room may have: both of them, and nothing but numbers with commas
  const maps = (text) => ({ type: 'plain_text', name: 'MATCH_MAPS', text });
  for (const o of [{}, { gun: 'deal' }]) assert.deepEqual(uploadFor('match', o).metadata.bindings.find((b) => b.name === 'MATCH_MAPS'), maps('1,2'));
  for (const text of ['', '0', '1,', ',2', '1;2', 'two', '1000', '1, 2']) put('match', (m) => (m.bindings.find((b) => b.name === 'MATCH_MAPS').text = text));
  for (const part of ['relay', 'front']) more(part, maps('1,2'));
  // one part's settings are not another's
  for (const [a, b] of [['api', 'match'], ['match', 'api'], ['relay', 'front'], ['front', 'relay']]) refused(send, 'PUT', at(`/workers/scripts/${nameOf(a)}${NEW}`), uploadFor(b));
});

test('an id of the live game is refused by name, wherever it stands, and a secret where it does not belong', () => {
  assert.match(live, /^[0-9a-f-]{36}$/);
  const send = nowhere({ ...KNOWN, db: live });             // (even when somebody had taken it for the world's own)
  const why = /with an id of the live game in it/;
  for (const id of [live, live.toUpperCase()]) {
    refused(send, 'POST', at(`/d1/database/${id}/query`), { sql: SQL.tables }, why);
    refused(send, 'DELETE', at(`/d1/database/${id}`), undefined, why);
    refused(send, 'PUT', at(`/workers/scripts/wolf-world-api${NEW}`), uploadFor('api', { database: id }), why);
    refused(send, 'PUT', at(`/workers/scripts/wolf-world-front${NEW}`), { ...uploadFor('front'), module: `${'x'.repeat(2000)} ${id}` }, why);
    refused(send, 'POST', at(`/d1/database/${DB}/query`), { sql: `SELECT '${id}'` }, why);
    refused(send, 'POST', '/graphql', { query: id }, why);
  }
  const keys = newKeys();
  const leaks = (text) => (Object.values(keys).some((k) => text.includes(k)) ? '<key>' : '');
  const kept = nowhere(KNOWN, { leaks });
  const good = uploadFor('api', { keys });
  assert.equal(kept.fits('PUT', at(`/workers/scripts/wolf-world-api${NEW}`), good), undefined, 'in a secret it belongs');
  refused(kept, 'PUT', at(`/workers/scripts/wolf-world-api${NEW}`), { ...good, module: `${'x'.repeat(2000)}${keys.IP_KEY}` }, /with <key> in it/);
  const open = structuredClone(good);
  open.metadata.bindings.find((b) => b.name === 'TEST_MODE').text = keys.MATCH_TICKET_KEY;
  refused(kept, 'PUT', at(`/workers/scripts/wolf-world-api${NEW}`), open, /with <key> in it/);
});

test('the statements: the tool\'s own and the commit\'s migrations, letter by letter', () => {
  const send = nowhere(KNOWN);
  const query = (sql) => ['POST', at(`/d1/database/${DB}/query`), { sql }];
  for (const sql of [...Object.values(SQL), ...MIGRATIONS, hold('0123456789abcdef'), free('0123456789abcdef')]) assert.equal(send.fits(...query(sql)), undefined);
  for (const sql of [
    'DROP TABLE accounts', 'DELETE FROM accounts', `${SQL.tables};`, `${SQL.tables}; DROP TABLE accounts`, ` ${SQL.tables}`, SQL.money.replace('config', 'accounts'), `${MIGRATIONS[0]} `, `${MIGRATIONS[0]}; DROP TABLE accounts`, 'ATTACH DATABASE \'x\' AS y', 'PRAGMA table_list', '', null, 7,
    hold('0123456789ABCDEF'), hold('0'), hold('\'; DROP TABLE accounts; --'), `${free('0123456789abcdef')}; DROP TABLE accounts`, SQL.moneyOff.replace('false', 'true'),
  ]) refused(send, ...query(sql));
  refused(send, 'POST', at(`/d1/database/${DB}/query`), { sql: SQL.tables, params: ['x'] });
  refused(send, 'POST', at(`/d1/database/${DB}/query`), { batch: [{ sql: SQL.tables }] });
  assert.equal(new Set(Object.values(SQL)).size, Object.keys(SQL).length);
});

test('what is refused is not sent, and a token goes to Cloudflare only', async () => {
  let sent = 0;
  const own = globalThis.fetch;
  globalThis.fetch = async () => {
    sent++;
    throw new Error('it left');
  };
  try {
    const send = nowhere(KNOWN);
    await assert.rejects(send('DELETE', at('/workers/scripts/wa-api?force=true')), /refused here, nothing was sent: DELETE \/accounts\/<account>\/workers\/scripts\/wa-api is not one of the calls/);
    await assert.rejects(send('DELETE', at(`/d1/database/${live}`)), /refused here/);
    assert.equal(sent, 0);
    await assert.rejects(send('DELETE', at('/workers/scripts/wolf-world-api?force=true')), /no answer \(Error\) \(it may have been done all the same/);
    assert.equal(sent, 1, 'and what changes something is sent once');
    await assert.rejects(run(['status'], { api: 'https://world.example' }), /goes to Cloudflare only/);
  } finally {
    globalThis.fetch = own;
  }
});

// ------------------------------------------------------------ plan and up

test('plan says every step and sends nothing that changes anything', async (t) => {
  const d = await desk(t);
  for (const argv of [['plan', 'main'], ['up', 'main'], ['plan', 'main', '--go']]) {
    const r = await d.tool(...argv);
    assert.equal(r.code, 0, r.text);
    assert.deepEqual(d.changes(), []);
    assert.equal(r.kept, null, 'nothing is kept either');
    const sends = r.text.split('\n').filter((l) => l.startsWith('WOULD SEND')).map((l) => l.replace(/^WOULD SEND +/, ''));
    const put = (p) => [`PUT /accounts/<account>/workers/scripts/wolf-world-${p}`];
    const shut = (p) => [`POST /accounts/<account>/workers/scripts/wolf-world-${p}/subdomain`];
    const query = 'POST /accounts/<account>/d1/database/<id>/query';
    assert.deepEqual(sends, ['POST /accounts/<account>/d1/database', query, query, query, query, ...put('api'), ...shut('api'), ...put('match'), ...shut('match'), ...put('api'), ...shut('api'), ...put('relay'), ...shut('relay'), ...put('front'), ...shut('front')]);
    assert.match(r.text, /8 other Workers and 1 other databases; with the world 12 of 100 and 2 of 10\. It takes no cron trigger/);
    assert.match(r.text, new RegExp(` ${MIGRATIONS.length} migrations in their order`));
    assert.match(r.text, /money off/);
    assert.match(r.text, /nothing was sent that changes anything \(--go sends it\)$/);
  }
});

test('up: the database and money off first, the front last, and only the front has an address', async (t) => {
  const d = await desk(t);
  const r = await d.tool('up', 'main', '--go');
  assert.equal(r.code, 0, r.text);
  const w = whole(d);
  const changes = d.changes().filter((c, i, all) => c !== all[i - 1]);
  const script = (p, what = '') => `/workers/scripts/wolf-world-${p}${what}`;
  assert.deepEqual(changes, [
    'POST /d1/database', 'POST /d1/database/ID/query', `PUT ${script('api')}`, `POST ${script('api', '/subdomain')}`, 'POST /d1/database/ID/query', `PUT ${script('match')}`, `POST ${script('match', '/subdomain')}`, 'POST /d1/database/ID/query', `PUT ${script('api')}`,
    'POST /d1/database/ID/query', `PUT ${script('relay')}`, `POST ${script('relay', '/subdomain')}`, 'POST /d1/database/ID/query', `PUT ${script('front')}`, `POST ${script('front', '/subdomain')}`, 'POST /d1/database/ID/query',
  ]);
  for (const sql of [SQL.moneyOff, SQL.ownDoors]) {
    const n = d.calls.findIndex((c) => c.body?.sql === sql);
    assert.ok(n > 0 && n < d.calls.findIndex((c) => c.method === 'PUT'), 'money is off, and strangers are kept from the rooms, before anything can answer');
  }
  assert.ok(d.calls.every((c) => c.authorization === `Bearer ${d.bearer}`));
  assert.match(r.text, /\nTHE WORLD IS UP\. Its address is in /);
  assert.deepEqual(d.asked, [{ url: w.kept.url, look: false }]);
  assert.match(w.gate, /^[a-z0-9]{32}$/);
  assert.deepEqual({ ...w.kept, gate: '', url: '' }, { provider: 'cloudflare', gate: '', host: HOST, url: '', commit: COMMIT, share: 40, messages: 1, good: COMMIT });
  assert.equal(statSync(d.file).mode & 0o777, 0o600);
  assert.ok(!readFileSync(d.file, 'utf8').includes(w.keys), 'the keys are kept nowhere but there');
  assert.deepEqual([w.said('api').WORLD_SHARE.text, w.said('api').WORLD_MESSAGES.text, w.said('api').TEST_MODE.text, w.said('api').MAX_ACCOUNTS.text], ['40', '1', 'false', String(NEW_ACCOUNTS)]);
});

test('the same up again changes no address, no key and no account, and goes up to the end again', async (t) => {
  const d = await up(t);
  const was = whole(d);
  d.world().base.exec("INSERT INTO accounts (id, pk, name, created) VALUES ('a', 'b', 'c', 1)");
  const r = await d.tool('up', 'main', '--go');
  assert.equal(r.code, 0, r.text);
  const is = whole(d);
  assert.deepEqual([is.gate, is.keys, is.id], [was.gate, was.keys, was.id]);
  assert.equal(d.world().base.prepare('SELECT COUNT(*) AS n FROM accounts').get().n, 1);
  assert.equal(d.changes().filter((c) => c.startsWith('PUT')).length, 4, 'each of the four once');
  for (const c of d.calls.filter((x) => x.method === 'PUT')) assert.ok(!c.body.metadata.bindings.some((b) => b.type === 'secret_text'), 'no secret is sent again');
});

test('up cut off at any step leaves nothing wrong: the same command again makes the world whole', async (t) => {
  const probe = await up(t);
  const steps = probe.count();
  assert.equal(steps, MIGRATIONS.length + 20);
  // (of the migrations, which are steps 4 and on, the first two and the last)
  for (const n of Array.from({ length: steps }, (_, i) => i + 1).filter((k) => k < 6 || k > MIGRATIONS.length + 2)) {
    for (const how of ['fail', 'cut']) {
      const d = await desk(t, { faults: { [how]: n } });
      const first = await d.tool('up', 'main', '--go');
      // (the last step gives the lock back: when that is lost, the world is up all the same)
      assert.equal(first.code, n === steps ? 0 : 1, `${how} ${n}: ${first.text}`);
      if (n < steps) {
        assert.match(first.text, /\nSTOPPED {5}(?:POST|PUT|DELETE) \/accounts\/<account>\//, `${how} ${n}`);
        assert.doesNotMatch(first.text, /THE WORLD IS UP/);
        assert.equal(d.asked.length, 0);
        const front = d.world().parts['wolf-world-front'];
        assert.ok(!front || d.world().base.prepare("SELECT v FROM config WHERE k = 'features'").get().v === JSON.stringify(NO_MONEY));
      }
      // (a run that was cut off with the lock in its hand is waited for: at most three minutes)
      let again = await d.tool('up', 'main', '--go');
      if (again.code !== 0) {
        assert.match(again.text, /another run of this tool is at work, or was cut off less than 3 minutes ago/, `${how} ${n}`);
        d.clock.at += 181000;
        again = await d.tool('up', 'main', '--go');
      }
      assert.equal(again.code, 0, `${how} ${n}: ${again.text}`);
      whole(d);
      d.stop();
    }
  }
});

test('two at once, on one computer or on two: one of them makes the world, the other one says so and changes nothing of it', async (t) => {
  for (let i = 0; i < 8; i++) {
    const d = await desk(t);
    const other = i % 2 ? d.file : join(d.dir, 'other.json');
    const both = await Promise.all([d.tool('up', 'main', '--go'), d.tool('up', 'main', '--go', '--file', other)]);
    const [won, lost] = both[0].code === 0 ? both : [both[1], both[0]];
    assert.equal(won.code, 0, won.text);
    assert.equal(lost.code, 1, lost.text);
    assert.match(lost.text, /another run of this tool is at work/);
    if (both[0].code !== 0 && other !== d.file) writeFileSync(d.file, readFileSync(other));
    const { gate } = whole(d);
    // a file with another gate does not break the world either
    writeFileSync(other, JSON.stringify({ ...won.kept, gate: 'z'.repeat(32) }));
    const again = await d.tool('up', 'main', '--go', '--file', other);
    assert.equal(again.code, 1);
    assert.match(again.text, /the file here has another address than the world in the account/);
    writeFileSync(d.file, JSON.stringify(won.kept));
    assert.equal(whole(d).gate, gate);
  }
});

test('a second up that was slower finds what the first one made, and keeps its address and its keys', async (t) => {
  for (const same of [true, false]) {
    // (the slow one has looked at the account before the first one began, and is through with its bundles after it)
    let first = null;
    let turn = 0;
    const d = await desk(t, {}, { build: async () => {
      if (++turn === 1) first = await d.tool('up', 'main', '--go');
      return { server: SERVER, bundles: bundles() };
    } });
    const slow = await d.tool('up', 'next', '--go', ...(same ? [] : ['--file', join(d.dir, 'other.json')]));
    assert.equal(first.code, 0, first.text);
    if (same) {
      assert.equal(slow.code, 0, slow.text);
      const is = whole(d, NEXT);
      assert.equal(is.gate, first.kept.gate);
      assert.equal(d.calls.filter((c) => c.method === 'PUT' && c.path.endsWith('-api') && c.body.metadata.bindings.some((b) => b.type === 'secret_text')).length, 1, 'keys are made once');
    } else {
      // (on another computer it can not know the address: it says so, and the world stays as it was)
      assert.equal(slow.code, 1);
      assert.match(slow.text, /the file with the world's address is not here/);
      whole(d);
    }
  }
});

test('an up whose check took long does not write over what came after it', async (t) => {
  let then = null;
  const d = await desk(t, {}, { outside: () => true });
  const outside = [];
  const late = async () => {
    if (outside.push(1) === 1) then = await d.tool('up', 'next', '--new-gate', '--go');
    return true;
  };
  const r = await run(['up', 'main', '--go', '--file', d.file], {
    api: d.api, env: { CLOUDFLARE_API_TOKEN: d.bearer }, say: () => {}, sleep: d.clock.sleep, now: d.clock.now, git, build: async () => ({ server: SERVER, bundles: bundles() }), outside: late,
  });
  assert.equal(r, 0);
  assert.equal(then.code, 0, then.text);
  const is = whole(d, NEXT);
  assert.deepEqual([is.kept.gate, is.kept.good], [then.kept.gate, NEXT]);
});

test('a run that was taken over stops, and does not call the world up', async (t) => {
  const d = await desk(t);
  let puts = 0;
  d.faults.slow = async (call) => {
    if (call.method !== 'PUT' || ++puts !== 3) return;
    d.clock.at += 200000;                                   // (this one sleeps for so long that it counts as gone)
    d.world().base.exec(hold('f'.repeat(16)));
  };
  const r = await d.tool('up', 'main', '--go');
  assert.equal(r.code, 1);
  assert.match(r.text, /another run of this tool has taken over: this one stops here/);
  assert.equal(d.world().base.prepare("SELECT v FROM world_kit WHERE k = 'run'").get().v.slice(0, 16), 'f'.repeat(16), 'the other one still holds it');
});

test('something of this name that the tool did not make is left alone', async (t) => {
  const d = await desk(t);
  d.scripts.set('wolf-world-relay', { tags: ['somebody'], at: '2026-01-01', upload: null, address: { enabled: true, previews_enabled: true } });
  for (const argv of [['up', 'main', '--go'], ['update', 'main', '--go'], ['health']]) {
    const r = await d.tool(...argv);
    assert.equal(r.code, 1);
    assert.match(r.text, /the Worker wolf-world-relay: something of this name is there that this tool did not make\. It is left alone/);
  }
  assert.match((await d.tool('down', '--go')).text, /LEFT ALONE {2}the Worker wolf-world-relay/);
  assert.deepEqual(d.changes(), []);
  const e = await desk(t);
  const id = [...e.bases.keys()].at(-1).replace(/^./, (c) => (c === 'a' ? 'b' : 'a'));
  e.bases.set(id, { ...[...e.bases.values()][0], name: 'wolf-world' });
  assert.match((await e.tool('up', 'main', '--go')).text, /the database wolf-world: something of this name is there/);
  assert.match((await e.tool('down', '--go')).text, /LEFT ALONE {2}the database wolf-world/);
  assert.deepEqual(e.changes(), []);
  assert.ok(e.bases.has(id));
});

test('no room, no name at workers.dev, two accounts, a list without marks', async (t) => {
  const full = await desk(t, { faults: { workers: 97 } });
  assert.match((await full.tool('up', 'main', '--go')).text, /no room: the account has 97 other Workers, a free one may have 100, and the world wants 4/);
  const many = await desk(t, { faults: { databases: 10 } });
  assert.match((await many.tool('up', 'main', '--go')).text, /no room: the account has 10 other databases, a free one may have 10/);
  const fits = await desk(t, { faults: { workers: 96, databases: 9 } });
  assert.equal((await fits.tool('up', 'main', '--go')).code, 0);
  const none = await desk(t, { faults: { names: true } });
  assert.match((await none.tool('up', 'main', '--go')).text, /STOPPED {5}this account has no name at workers\.dev yet: the owner gives it one/);
  for (const d of [full, many, none]) assert.deepEqual(d.changes(), []);
  const bare = await desk(t, { faults: { untagged: true } });
  assert.equal((await bare.tool('up', 'main', '--go')).code, 0, 'then each is asked for its own');
  assert.equal((await bare.tool('update', 'next', '--go')).code, 0);
  whole(bare, NEXT);
  const wrong = await desk(t, {}, { env: { CLOUDFLARE_ACCOUNT_ID: 'f'.repeat(32) } });
  assert.match((await wrong.tool('status')).text, /the token is not taken, or has not the right for this/);
  const odd = await desk(t, {}, { env: { CLOUDFLARE_ACCOUNT_ID: '../../user' } });
  assert.match((await odd.tool('status')).text, /the account's id is not one/);
  assert.deepEqual(odd.calls, []);
});

test('a commit that is not pushed, or from before this way, does not go there, and neither does a wrong bundle', async (t) => {
  const d = await desk(t);
  assert.match((await d.tool('up', 'mine', '--go')).text, /only what is pushed goes into the account\. Push it/);
  assert.match((await d.tool('up', 'old', '--go')).text, /that commit has no world\/cf_front\.js/);
  assert.match((await d.tool('up', 'nothing', '--go')).text, /git knows no commit "nothing"/);
  assert.equal((await d.tool('up', '--go')).code, 2);
  assert.deepEqual(d.calls, []);
  for (const [change, why] of [
    [(b) => (b.api.text += live), /the bundle of wolf-world-api is not what it should be: an id or a key is written in it/],
    [(b) => b.match.inputs.push('admin/src/index.js'), /wolf-world-match .* modules that do not belong there: admin/],
    [(b) => (b.front.exports = ['default', 'x']), /wolf-world-front .* gives the runtime/],
  ]) {
    const all = bundles();
    change(all);
    const e = await desk(t, {}, { build: async () => ({ server: SERVER, bundles: all }) });
    const r = await e.tool('up', 'main', '--go');
    assert.equal(r.code, 1);
    assert.match(r.text, why);
    assert.deepEqual(e.changes(), []);
  }
  const broken = await desk(t, {}, { build: async () => {
    throw new Error('wrangler could not bundle wolf-world-api:\nX [ERROR] no such file');
  } });
  assert.match((await broken.tool('up', 'main', '--go')).text, /STOPPED {5}wrangler could not bundle/);
});

test('a database that says money is on after it was switched off gets no Worker', async (t) => {
  // (a commit whose migrations keep it on, whatever is written there)
  const d = await up(t);
  d.world().base.exec(`CREATE TRIGGER on_again AFTER UPDATE ON config BEGIN UPDATE config SET v = '{"buy":true}' WHERE k = 'features'; END`);
  const r = await d.tool('update', 'next', '--go');
  assert.equal(r.code, 1);
  assert.match(r.text, /the database does not say that money is off: nothing more is put there/);
  assert.deepEqual(d.changes().filter((c) => c.startsWith('PUT')), []);
});

test('a world that does not answer well is not called up, and the last good commit is named', async (t) => {
  let good = true;
  const d = await up(t, {}, { outside: () => good });
  good = false;
  const r = await d.tool('update', 'next', '--go');
  assert.equal(r.code, 1);
  assert.match(r.text, /STOPPED {5}the world is not good: see above.*update c0ffee000000 --go brings back what ran before/);
  assert.doesNotMatch(r.text, /THE WORLD IS UP/);
  assert.deepEqual([r.kept.commit, r.kept.good], [NEXT, COMMIT]);
});

test('a commit with a link among its files is refused: what it leads to is on this computer, and would be sent', (t) => {
  const root = mkdtempSync(join(tmpdir(), 'wolf-world-repo-'));
  t.after(() => rmSync(root, { recursive: true, force: true }));
  const server = join(root, 'LoneWolfArena', 'server');
  // (a git without the settings of whoever runs this: his hooks, his ignored files, his signing)
  const env = { ...process.env, GIT_CONFIG_GLOBAL: '/dev/null', GIT_CONFIG_SYSTEM: '/dev/null' };
  const own = (...a) => {
    const r = spawnSync('git', ['-C', root, '-c', 'user.name=x', '-c', 'user.email=x@x.invalid', ...a], { encoding: 'utf8', env });
    assert.equal(r.status, 0, r.stderr);
    return r.stdout.trim();
  };
  const commit = () => {
    own('add', '.');
    own('commit', '-q', '-m', 'x');
    return own('rev-parse', 'HEAD');
  };
  own('init', '-q');
  for (const f of NEEDS) {
    const file = join(server, /\.(?:json|toml)$/.test(f) ? f : `${f}/a.js`);
    mkdirSync(dirname(file), { recursive: true });
    writeFileSync(file, 'x');
  }
  const out = (name) => {
    const dir = join(root, 'out', name);
    mkdirSync(dir, { recursive: true });
    return dir;
  };
  writeFileSync(join(root, '.gitignore'), 'out\n');
  const good = commit();
  assert.equal(readFileSync(join(filesFrom(good, out('good'), root), 'migrations', 'a.js'), 'utf8'), 'x');
  for (const [i, [name, to]] of [['migrations/0001_x.sql', '/etc/hostname'], ['src/more', '..'], ['world/cf_api.js', '../../../secret.js']].entries()) {
    symlinkSync(to, join(server, name));
    const bad = commit();
    assert.throws(() => filesFrom(bad, out(`bad${i}`), root), (e) => e.message.includes(`LoneWolfArena/server/${name}`) && /is no file of its own/.test(e.message), name);
    assert.deepEqual(readdirSync(out(`bad${i}`)), [], 'nothing of it is unpacked');
    rmSync(join(server, name));
  }
});

// ------------------------------------------------------------ update

test('update keeps the address, the database and the keys, and sends none of them', async (t) => {
  const d = await up(t);
  const was = whole(d);
  const r = await d.tool('update', 'next', '--go');
  assert.equal(r.code, 0, r.text);
  const is = whole(d, NEXT);
  assert.deepEqual([is.gate, is.keys, is.id, is.kept.url], [was.gate, was.keys, was.id, was.kept.url]);
  const sent = JSON.stringify(d.calls.map((c) => c.body));
  for (const s of [was.gate, was.keys]) assert.ok(!sent.includes(s));
  assert.ok(!d.changes().some((c) => c === 'POST /d1/database' || c.endsWith('/subdomain')));
});

test('update: the part of the day and how messages count are kept, and changed only when that is said', async (t) => {
  const d = await up(t);
  const said = () => ['WORLD_SHARE', 'WORLD_MESSAGES'].map((k) => whole(d, d.commit).said('api')[k].text);
  assert.equal((await d.tool('up', 'main', '--share', '25', '--go')).code, 0);
  assert.deepEqual(said(), ['25', '1']);
  assert.equal((await d.tool('update', 'main', '--messages', '20', '--go')).code, 0);
  assert.deepEqual(said(), ['25', '20']);
  assert.equal((await d.tool('update', 'main', '--go')).code, 0);
  assert.deepEqual(said(), ['25', '20']);
  assert.equal((await d.tool('update', 'main', '--messages', '1', '--go')).code, 0);
  assert.deepEqual(said(), ['25', '1']);
  for (const argv of [['--share', '41'], ['--share', '0'], ['--share', '-1'], ['--share', '1e1'], ['--share', ''], ['--messages', '10'], ['--messages', '020']]) assert.equal((await d.tool('update', 'main', ...argv, '--go')).code, 2, argv.join(' '));
  assert.equal((await d.tool('down', '--share', '20', '--go')).code, 2);
});

test('--gun: the server deals the gun of a quick 1 V 1 for as long as it is asked for; the scripted players are started elsewhere', async (t) => {
  const d = await up(t);
  const gun = () => whole(d, d.commit).said('match').DUEL_GUN?.text;
  assert.equal(gun(), undefined);
  const r = await d.tool('update', 'main', '--gun', 'deal', '--go');
  assert.equal(r.code, 0, r.text);
  assert.equal(gun(), 'deal');
  assert.match(r.text, /^THE GUN {5}of a quick 1 V 1: the server deals it/m);
  assert.equal((await d.tool('update', 'main', '--go')).code, 0);
  assert.equal(gun(), undefined);
  d.calls.length = 0;
  for (const argv of [['up', 'main', '--gun', 'strong'], ['up', 'main', '--gun'], ['status', '--gun', 'deal']]) assert.equal((await d.tool(...argv)).code, 2, argv.join(' '));
  const no = await d.tool('update', 'main', '--fill', '--go');
  assert.equal(no.code, 2);
  assert.match(no.text, /--fill is for a machine.*match\/load\/fill\.mjs.*CLOUDFLARE\.txt/);
  assert.deepEqual(d.calls, []);
});

test('update wants a whole world and its file; a lost file is a new gate, said so', async (t) => {
  const d = await desk(t);
  assert.match((await d.tool('update', 'main', '--go')).text, /there is no world in this account: up <commit>/);
  assert.equal((await d.tool('up', 'main', '--go')).code, 0);
  const was = whole(d);
  const lost = join(d.dir, 'lost.json');
  assert.match((await d.tool('update', 'main', '--go', '--file', lost)).text, /the file with this world's address is not here/);
  assert.match((await d.tool('up', 'main', '--go', '--file', lost)).text, /Cloudflare gives a secret back to nobody: up <commit> --new-gate --go/);
  assert.match((await d.tool('health', '--file', lost)).text, /up <commit> --new-gate --go/);
  assert.equal((await d.tool('update', 'main', '--new-gate', '--go')).code, 2);
  assert.equal((await d.tool('up', 'main', '--new-gate', '--go', '--file', lost)).code, 0);
  writeFileSync(d.file, readFileSync(lost));
  const is = whole(d);
  assert.notEqual(is.gate, was.gate);
  assert.deepEqual([is.keys, is.id], [was.keys, was.id]);
  d.scripts.delete('wolf-world-relay');
  assert.match((await d.tool('update', 'main', '--go')).text, /the world is not whole/);
  assert.equal((await d.tool('up', 'main', '--go')).code, 0);
  whole(d);
});

test('a kept file that somebody changed by hand is said, before anything is sent; down goes on all the same', async (t) => {
  const d = await up(t);
  const good = JSON.parse(readFileSync(d.file, 'utf8'));
  const day = '2026-12-22';
  for (const [more, what] of [
    [{ before: { day } }, 'before'], [{ before: 'today' }, 'before'], [{ before: { day, n: { messages: '40000' }, matches: 2 } }, 'before'], [{ before: { day, n: { ...nothing(), objects: -5 }, matches: 0 } }, 'before'],
    [{ before: { day: 'today', n: nothing(), matches: 0 } }, 'before'], [{ share: 90 }, 'share'], [{ share: 'much' }, 'share'], [{ share: 0 }, 'share'], [{ messages: 5 }, 'messages'], [{ commit: 7, good: 'main' }, 'commit, good'],
  ]) {
    writeFileSync(d.file, JSON.stringify({ ...good, ...more }));
    for (const argv of [['plan', 'main'], ['up', 'main', '--go'], ['update', 'main', '--go'], ['usage']]) {
      const r = await d.tool(...argv);
      assert.equal(r.code, 1, `${argv[0]} ${JSON.stringify(more)}`);
      assert.match(r.text, new RegExp(`^STOPPED {5}the file with the world's address is not as this tool wrote it: ${what}\\. Put that right`), argv[0]);
    }
  }
  assert.deepEqual(d.calls, []);
  // what was used of the day is not known from such a file: the world itself says it, or it is asked for again
  writeFileSync(d.file, JSON.stringify({ ...good, before: { day } }));
  assert.equal((await d.tool('health')).code, 0);
  let r = await d.tool('down', '--go');
  assert.deepEqual([r.code, r.kept.before, r.kept.gate], [0, undefined, good.gate], r.text);
  assert.match((await d.tool('up', 'main', '--go')).text, /a world was up in this account today already/);
  d.clock.at += 86400000;
  assert.equal((await d.tool('up', 'main', '--go')).code, 0);
  wrote(d);
  writeFileSync(d.file, JSON.stringify({ ...good, share: 90, before: { day } }));
  r = await d.tool('down', '--go');
  assert.deepEqual([r.code, r.kept.before.matches, r.kept.share], [0, 3, undefined], r.text);
});

test('keys that do not belong together, or are gone: both get new ones, or it says what helps', async (t) => {
  const d = await up(t);
  const was = whole(d);
  d.scripts.delete('wolf-world-match');
  assert.equal((await d.tool('up', 'main', '--go')).code, 0);
  assert.notEqual(whole(d).keys, was.keys);
  const api = d.scripts.get('wolf-world-api').upload.metadata;
  api.bindings = api.bindings.filter((b) => b.name !== 'IP_KEY');   // (somebody took it away in the dashboard)
  const r = await d.tool('up', 'main', '--go');
  assert.equal(r.code, 1);
  assert.match(r.text, /a key of the world is not there any more: down --go and up again/);
  assert.equal((await d.tool('down', '--go')).code, 0);
  assert.equal((await d.tool('up', 'main', '--go')).code, 0);
  whole(d);
});

// ------------------------------------------------------------ down

test('down takes away the four Workers and the database, the address first, and nothing else', async (t) => {
  const d = await up(t);
  // (somebody has things with nearly the same names, made by hand)
  const near = ['wolf-world', 'wolf-worlds', 'wolf-world-x', 'wolf-world-api-2', 'my-wolf-world-front'];
  for (const name of near) d.scripts.set(name, { tags: [], at: '2026-01-01', upload: null, address: { enabled: true, previews_enabled: true } });
  for (const [i, name] of ['wolf-worlds', 'wolf-world-2', 'WOLF-WORLD'].entries()) d.bases.set(`11111111-1111-4111-8111-11111111111${i}`, { ...d.bases.get(live), name });
  const before = [...LIVE, ...near];
  const bases = [...d.bases].filter(([, b]) => b.name !== 'wolf-world').map(([id]) => id);
  const dry = await d.tool('down');
  assert.equal(dry.code, 0);
  assert.deepEqual(d.changes(), []);
  assert.doesNotMatch(dry.text, /under way/);
  // (a match is played on it: whoever takes the world away should know)
  wrote(d);
  const now = /NOTE {8}1 match is under way: it ends with the world, and nobody wins it/;
  assert.match((await d.tool('down')).text, now);
  const r = await d.tool('down', '--go');
  assert.match(r.text, now);
  assert.equal(r.code, 0, r.text);
  assert.deepEqual(d.changes().filter((c) => c.startsWith('DELETE')), ['front', 'relay', 'match', 'api'].map((p) => `DELETE /workers/scripts/wolf-world-${p}`).concat('DELETE /d1/database/ID'));
  assert.deepEqual([...d.scripts.keys()], before);
  assert.deepEqual([...d.bases.keys()], bases);
  assert.match(r.text, /NOTHING OF THE WORLD IS IN THE ACCOUNT ANY MORE\nLEFT {8}13 other Workers and 4 other databases, which this tool never touched/);
  const again = await d.tool('down', '--go');
  assert.deepEqual([again.code, /there is nothing of the world in this account/.test(again.text)], [0, true]);
  // an up after it has the same address: the test app stays good
  const url = r.kept.url;
  assert.equal((await d.tool('up', 'main', '--go')).code, 0);
  for (const name of near) assert.ok(d.scripts.delete(name));
  assert.equal(whole(d).kept.url, url);
});

test('down cut off at any step: the same command again takes the rest away', async (t) => {
  for (const how of ['fail', 'cut']) {
    for (let k = 1; k <= 7; k++) {
      const d = await up(t);
      d.faults[how] = d.count() + k;
      const first = await d.tool('down', '--go');
      assert.equal(first.code, k <= 6 ? 1 : 0, `${how} ${k}: ${first.text}`);
      let again = await d.tool('down', '--go');
      if (again.code !== 0) {
        d.clock.at += 181000;
        again = await d.tool('down', '--go');
      }
      assert.equal(again.code, 0, `${how} ${k}: ${again.text}`);
      assert.deepEqual([d.world().base, Object.keys(d.world().parts), d.scripts.size], [null, [], LIVE.length]);
      d.stop();
    }
  }
});

test('down while an up runs, at any of its Workers, waits its turn, and so does an up while a down runs', async (t) => {
  for (let n = 1; n <= 5; n++) {
    const d = await desk(t);
    let puts = 0;
    let there = null;
    d.faults.slow = async (call) => {
      if (call.method === 'PUT' && ++puts === n) there = await d.tool('down', '--go');
    };
    const r = await d.tool('up', 'main', '--go');
    assert.equal(r.code, 0, r.text);
    assert.deepEqual([there.code, /another run of this tool is at work/.test(there.text)], [1, true], there.text);
    whole(d);
  }
  const d = await up(t);
  let there = null;
  d.faults.slow = async (call) => {
    if (call.method === 'DELETE' && !there) {
      there = 'soon';
      there = await d.tool('up', 'main', '--go');
    }
  };
  const r = await d.tool('down', '--go');
  assert.equal(r.code, 0, r.text);
  assert.deepEqual([there.code, /another run of this tool is at work/.test(there.text)], [1, true], there.text);
  assert.deepEqual([d.world().base, Object.keys(d.world().parts)], [null, []]);
});

// ------------------------------------------------------------ the day, which is one for the account

const share = Object.fromEntries(Object.entries(ALLOWANCE).map(([k, v]) => [k, v * 0.4]));
/** The day as the world writes it down (cf_day.js, write). */
const wrote = (d, more = {}) => {
  const day = new Date(d.clock.at).toISOString().slice(0, 10);
  d.world().base.prepare('INSERT OR REPLACE INTO world_days (day, v) VALUES (?, ?)').run(day, JSON.stringify({
    at: d.clock.at, n: { ...nothing(), requests: 1204, messages: 19000, objects: 90, ms: 340000 }, matches: 3, under: 1, sizes: [2], over: false, open: true, rooms: true, most: 2, ms: 60000, share, ratio: 1, ...more,
  }));
};

test('down and up again on the same day: the world has what is left of its part, not a new one', async (t) => {
  const d = await up(t);
  const other = join(d.dir, 'other.json');
  const beforeOf = () => JSON.parse(whole(d, JSON.parse(readFileSync(d.file, 'utf8')).commit).said('api').WORLD_BEFORE?.text ?? 'null');
  assert.equal(beforeOf(), null);
  wrote(d);
  let r = await d.tool('down', '--go');
  assert.equal(r.code, 0, r.text);
  assert.match(r.text, /and here the file with its address, which also remembers that$/);
  const one = matchCost(2);
  const used = { day: '2026-12-22', n: { ...nothing(), ...one, requests: 1204 + one.requests, messages: 19000 + one.messages, objects: 90 + one.objects, ms: 340000 + one.ms }, matches: 3 };
  assert.deepEqual(r.kept.before, used, 'the match under way counts as if it had been played to its end');
  // where that is not known, there is no world before the next day
  const changes = d.changes().length;
  const no = await d.tool('up', 'main', '--go', '--file', other);
  assert.equal(no.code, 1);
  assert.match(no.text, /a world was up in this account today already, and what it used of the day is in the file of the computer that took it down, not here: up from there, or after 00:00 UTC/);
  assert.equal(d.changes().length, changes);
  // where it is known, the new one starts with it, and so does one after that
  r = await d.tool('up', 'main', '--go');
  assert.equal(r.code, 0, r.text);
  assert.match(r.text, /NOTE {8}a world was up here today already: what it used of the day stays counted \(38,\d\d\d requests of objects\)/);
  assert.deepEqual(beforeOf(), used);
  assert.equal((await d.tool('update', 'next', '--go')).code, 0);
  assert.deepEqual(beforeOf(), used);
  assert.deepEqual((await d.tool('down', '--go')).kept.before, used, 'nobody played on it: what was used stays');
  assert.equal((await d.tool('up', 'main', '--go')).code, 0);
  assert.deepEqual(beforeOf(), used);
  // the next day is a new one, here and elsewhere
  d.clock.at += 86400000;
  assert.equal((await d.tool('update', 'main', '--go')).code, 0);
  assert.deepEqual([beforeOf(), JSON.parse(readFileSync(d.file, 'utf8')).before], [null, undefined]);
  assert.equal((await d.tool('down', '--go')).code, 0);
  d.clock.at += 86400000;
  assert.equal((await d.tool('up', 'main', '--go', '--file', other)).code, 0);
});

test('a down on a computer without the file says that the day is not remembered; an analytics that says nothing is a note', async (t) => {
  const d = await up(t);
  const other = join(d.dir, 'other.json');
  const r = await d.tool('down', '--go', '--file', other);
  assert.equal(r.code, 0, r.text);
  assert.match(r.text, /and here nothing: an up before then would not know it, so not before then$/);
  assert.equal(r.kept, null);
  assert.equal((await d.tool('up', 'main', '--go', '--file', other)).code, 1);
  d.faults.denied = /graphql/;
  const blind = await d.tool('up', 'main', '--go', '--file', other);
  assert.equal(blind.code, 0, blind.text);
  assert.equal(blind.text.match(/NOTE {8}whether a world was up here today already is not said \(POST \/graphql: the token is not taken/g).length, 1, blind.text);
});

test('an update says so when a match is under way, and when the world is closed for the day', async (t) => {
  let good = true;
  const d = await up(t, {}, { outside: () => good });
  wrote(d);
  let r = await d.tool('update', 'next', '--go');
  assert.equal(r.code, 0);
  assert.match(r.text, /NOTE {8}1 match is under way: the phones in it may lose their line for some seconds/);
  assert.doesNotMatch(r.text, /had its part of the day/);
  const closed = { over: true, open: false, most: 0, under: 0, sizes: [], n: { ...nothing(), messages: 40100 } };
  wrote(d, closed);
  good = false;
  for (const argv of [['update', 'main', '--go'], ['health']]) {
    r = await d.tool(...argv);
    assert.equal(r.code, 1);
    assert.match(r.text, /NOTE {8}the world had its part of the day: .* its check can not pass\. Then: health/, argv[0]);
    assert.doesNotMatch(r.text, /under way|brings back/);
  }
  // (counted twenty as one that is not much of it: the world opens again, and its check can pass)
  good = true;
  r = await d.tool('update', 'main', '--messages', '20', '--go');
  assert.deepEqual([r.code, /NOTE/.test(r.text)], [0, false], r.text);
  d.clock.at += 86400000;
  assert.doesNotMatch((await d.tool('health')).text, /had its part of the day/, 'that was yesterday');
});

test('when no match fits into the day any more, the check\'s own can not begin: that is said, and it is no reason to go back', async (t) => {
  let good = true;
  const d = await up(t, {}, { outside: () => good });
  const full = /NOTE {8}what is left of the world's part of the day is less than one match \([^\n]*\): the check gets no ticket for its own \("full"\)[^\n]*\n/;
  const played = { ...nothing(), messages: 38000, objects: 200 };
  // two matches were played: a third one does not fit
  wrote(d, { n: played, under: 0, sizes: [], most: 0 });
  good = false;
  let r = await d.tool('update', 'next', '--go');
  assert.equal(r.code, 1);
  assert.match(r.text, full);
  assert.match(r.text, /STOPPED {5}the check did not pass, and the note above may be all of the reason/);
  assert.doesNotMatch(r.text, /brings back|had its part/);
  assert.doesNotMatch((await d.tool('health')).text, full, 'health plays no match');
  // one was played and one is under way: the same
  wrote(d, { n: { ...nothing(), messages: 19000, objects: 200 }, under: 1, sizes: [2], most: 0 });
  assert.match((await d.tool('update', 'next', '--go')).text, full);
  // a smaller part, or twenty as one, are looked at as the world will have them
  wrote(d, { n: { ...nothing(), messages: 2000 }, under: 0, sizes: [], most: 2 });
  good = true;
  assert.doesNotMatch((await d.tool('update', 'next', '--go')).text, full);
  assert.match((await d.tool('update', 'next', '--share', '20', '--go')).text, full);
  assert.doesNotMatch((await d.tool('update', 'next', '--share', '20', '--messages', '20', '--go')).text, full);
  // and so does a world that is put up again on the same day
  wrote(d, { n: played, under: 0, sizes: [], most: 0 });
  assert.equal((await d.tool('down', '--go')).code, 0);
  assert.match((await d.tool('up', 'main', '--messages', '1', '--share', '40', '--go')).text, full);
});

// ------------------------------------------------------------ what it says

test('status: the parts, the database and the day', async (t) => {
  const d = await desk(t);
  assert.match((await d.tool('status')).text, /there is no world in this account/);
  assert.equal((await d.tool('up', 'main', '--go')).code, 0);
  let r = await d.tool('status');
  assert.equal(r.code, 0, r.text);
  assert.match(r.text, /wolf-world-front {3}commit c0ffee000000, since 2026-12-22 09:00 UTC, has the address/);
  assert.match(r.text, /wolf-world-relay {3}commit c0ffee000000, .*, no address of its own/);
  assert.match(r.text, /0 test accounts, 0 matches, 0\.1 MB\n {3}nobody has played yet\n {3}TODAY: 2 more matches of 1 v 1 fit, when nothing else is played \(until 00:00 UTC, 05:30 in India\)\nOK {10}the world is whole/);
  wrote(d, { at: Date.UTC(2026, 11, 22, 18, 5) });
  r = await d.tool('status');
  assert.match(r.text, /the day 2026-12-22, as it was at 18:05 UTC: open; 3 matches begun, 1 under way, one of 2 still fits/);
  assert.match(r.text, /requests of Workers {17}1,204 of 40,000\n/);
  assert.match(r.text, /requests of their objects {10}19,090 of 40,000\n/);
  assert.match(r.text, /GB-seconds of the objects {14}44 of 5,200\n/);
  assert.doesNotMatch(r.text, /turned away/);
  assert.match(r.text, /TODAY: no match of 1 v 1 fits any more \(/, 'one was played, and the one under way is counted to its end');
  wrote(d, { ratio: 20, turned: 1204 });
  assert.match((await d.tool('status')).text, /\n {6}\(besides, 1,204 requests were turned away at the front: [^\n]*They close nothing\)\n {3}TODAY: 36 more matches of 1 v 1 fit, when nothing else is played \(/, 'twenty messages as one');
  wrote(d, { under: 0, sizes: [], n: nothing() });
  assert.match((await d.tool('status')).text, /\n {3}TODAY: 2 more matches of 1 v 1 fit, /);
  wrote(d, { over: true, open: false, most: 0, under: 0, sizes: [], ratio: 20 });
  r = await d.tool('status');
  assert.match(r.text, /its part is used up, closed until 00:00 UTC; 3 matches begun, 0 under way\n/);
  assert.match(r.text, /TODAY: no match of 1 v 1 fits any more \(/);
  assert.match(r.text, /1,040 of 40,000[^]*\(20 messages at a socket counted as one request\)/);
  d.scripts.get('wolf-world-api').address.enabled = true;
  r = await d.tool('status');
  assert.deepEqual([r.code, /NOT WHOLE/.test(r.text)], [1, true], 'an inner one with an address is not as it should be');
  assert.deepEqual(d.changes().slice(-1), ['POST /d1/database/ID/query']);
});

test('usage: the whole account\'s day, what is not said there, and the busiest of the last month', async (t) => {
  const d = await up(t);
  const r = await d.tool('usage');
  assert.equal(r.code, 0, r.text);
  assert.match(r.text, /the whole account on 2026-12-22 \(UTC, until 05:30 in India\)/);
  assert.match(r.text, /requests of Workers {16}21,900 of 100,000\n/, 'without the calls from Worker to Worker of the world');
  assert.match(r.text, /requests of their objects {10}52,000 of 100,000 {3}MORE THAN HALF\n/);
  assert.match(r.text, /GB-seconds of the objects {13}193 of 13,000\n/);
  assert.match(r.text, /in it each message at an object's socket is one request\)/);
  assert.match(r.text, /rows read in databases {12}410,000 of 5,000,000\n/);
  assert.match(r.text, /\nOK {10}requests of objects on the busiest of the last 30 days: 52,000, on 2026-12-22/);
  assert.deepEqual(d.changes(), [], 'reads only');
  d.faults.unsaid = /duration/;
  const other = await d.tool('usage');
  assert.match(other.text, /GB-seconds of the objects {13}192 of 13,000\n/, 'the same from the time they were awake');
  d.faults.unsaid = /duration|activeTime|rowsWritten/;
  const less = await d.tool('usage');
  assert.equal(less.code, 0);
  assert.match(less.text, /GB-seconds of the objects {6}not said \(unknown field "duration"\)/);
  assert.match(less.text, /requests of their objects {10}52,000/);
  d.faults.unsaid = null;
  d.faults.denied = /graphql/;
  const none = await d.tool('usage');
  assert.equal(none.code, 1);
  assert.match(none.text, /not said \(POST \/graphql: the token is not taken, or has not the right for this/);
});

test('whether the live game\'s busiest day leaves room for this world is said before it goes there', async (t) => {
  const d = await desk(t);
  const line = async (...argv) => (await d.tool(...argv)).text.match(/^.*requests of objects on (?:the busiest|a busy).*$/gm);
  const had = (n, on = ', on 2026-12-01') => `requests of objects on the busiest of the last 30 days: ${n}${on} (with this world's own, if it was there)`;
  const room = `OK          ${had('52,000', ', on 2026-12-22')}; beside that the 40,000 of this world have room in the 100,000 of a day`;
  assert.deepEqual(await line('plan', 'main'), [room]);
  assert.deepEqual(await line('usage'), [room]);
  for (const [busy, says] of [
    [60000, 'OK          @; beside that the 40,000 of this world have room in the 100,000 of a day'],
    [60001, 'NOTE        @; beside that the 40,000 of this world have no room in the 100,000 of a day: --share 39 has'],
    [80100, 'NOTE        @; beside that the 40,000 of this world have no room in the 100,000 of a day: --share 19 has'],
    [81001, 'NOTE        @; beside that the 40,000 of this world have no room in the 100,000 of a day: not even one match a day has'],
    [99500, 'NOTE        @; beside that the 40,000 of this world have no room in the 100,000 of a day: not even one match a day has'],
    [141000, 'NOTE        @, which is more than the 100,000 of a free day. Did the live game\'s relay work on that day until 00:00 UTC? Then Cloudflare counts twenty messages as one (--messages 20). Did it stop? Then this world has no room here'],
  ]) {
    d.faults.busy = busy;
    assert.deepEqual(await line('plan', 'main'), [says.replace('@', had(busy.toLocaleString('en-US')))]);
  }
  // as the world will be: with a smaller part, or with twenty messages as one, which that count does not know
  d.faults.busy = 80000;
  assert.deepEqual(await line('plan', 'main', '--share', '20'), [`OK          ${had('80,000')}; beside that the 20,000 of this world have room in the 100,000 of a day`]);
  assert.deepEqual(await line('plan', 'main', '--messages', '20'), [`   ${had('80,000')}, each message counted as one`]);
  // up and update say it too, and go on: what is right is the owner's to say
  for (const argv of [['up', 'main', '--go', '--share', '20'], ['update', 'next', '--go']]) assert.match((await line(...argv))[0], /^OK .* the 20,000 of this world have room/);
  assert.match((await line('usage'))[0], /the 20,000 of this world have room/, 'the part that this world has');
  d.faults.quiet = true;
  assert.deepEqual(await line('usage', '--file', join(d.dir, 'other.json')), [`OK          ${had('0', '')}; beside that the 40,000 of this world have room in the 100,000 of a day`]);
  d.faults.denied = /graphql/;
  assert.match((await line('update', 'main', '--go'))[0], /^NOTE {8}how many requests of objects on a busy day the account has is not said \(POST \/graphql: .*\): the part of this world may be more than is left/);
});

test('a part of the day in which not one match has room is no world: it is refused before anything is asked', async (t) => {
  const d = await desk(t);
  for (const [argv, why] of [
    [['plan', 'main', '--share', '18'], /--share 18 holds not one match a day while every message is counted: it takes 19 at least/],
    [['up', 'main', '--go', '--share', '1', '--messages', '20'], /--share 1 holds not one match a day with twenty messages as one: it takes 2 at least/],
  ]) {
    const r = await d.tool(...argv);
    assert.equal(r.code, 2);
    assert.match(r.text, why);
  }
  assert.equal(d.calls.length, 0);
  assert.equal((await d.tool('up', 'main', '--go', '--share', '2', '--messages', '20')).code, 0);
  const back = await d.tool('update', 'main', '--go', '--messages', '1');
  assert.deepEqual([back.code, /--share 2 holds not one match a day/.test(back.text)], [2, true], 'what was said at the up counts as well');
  assert.equal((await d.tool('update', 'main', '--go', '--messages', '1', '--share', '19')).code, 0);
});

test('the check from outside is a program of its own, and no provider\'s token goes with it', (t) => {
  const dir = mkdtempSync(join(tmpdir(), 'wolf-world-tool-'));
  t.after(() => rmSync(dir, { recursive: true, force: true }));
  const file = join(dir, 'world.url');
  writeFileSync(file, 'no address');
  const lines = [];
  const env = {
    PATH: process.env.PATH, NODE_OPTIONS: '--import=data:text/javascript,console.log(Object.keys(process.env).sort().join())', HTTPS_PROXY: 'http://127.0.0.1:9',
    CLOUDFLARE_API_TOKEN: 'x', CLOUDFLARE_ACCOUNT_ID: 'x', CF_API_TOKEN: 'x', AZURE_CLIENT_SECRET: 'x', LINODE_TOKEN: 'x', HOSTINGER_API_TOKEN: 'x',
  };
  assert.equal(checkOutside(file, { env, say: (l) => lines.push(l), look: true }), false);
  assert.equal(lines[0], '   HTTPS_PROXY,NODE_OPTIONS,PATH');
  assert.match(lines.join('\n'), /the file does not hold a world's address/);
});

test('health looks from outside, without an account or a match', async (t) => {
  let good = true;
  const d = await up(t, {}, { outside: () => good });
  d.asked.length = 0;
  assert.equal((await d.tool('health')).code, 0);
  good = false;
  const r = await d.tool('health');
  assert.deepEqual([r.code, /NOT GOOD/.test(r.text), d.asked.map((a) => a.look), d.changes()], [1, true, [true, true], []]);
});

test('health with a file that was brought back alone, and with one that is about a world at another address', async (t) => {
  const d = await up(t);
  const kept = JSON.parse(readFileSync(d.file, 'utf8'));
  rmSync(d.file.replace('.json', '.url'));
  d.asked.length = 0;
  const r = await d.tool('health');
  assert.equal(r.code, 0, r.text);
  assert.deepEqual(d.asked, [{ url: kept.url, look: true }]);
  // (two accounts, each with a world, and one file: the one that is asked for is not the one that would answer)
  const host = 'wolf-world-front.another-name.workers.dev';
  writeFileSync(d.file, JSON.stringify({ ...kept, host, url: `https://${host}/${kept.gate}` }));
  const other = await d.tool('health');
  assert.equal(other.code, 1);
  assert.match(other.text, /the file here is about a world at another address than the one in this account/);
  assert.equal(d.asked.length, 1);
});

test('an error of Cloudflare is said without what is private in it, and in words that help', async (t) => {
  const d = await desk(t, { faults: { denied: /POST .*\/d1\/database$/ } });
  const r = await d.tool('up', 'main', '--go');
  assert.equal(r.code, 1);
  assert.match(r.text, /the token is not taken, or has not the right for this: Workers Scripts and D1 \(edit\)/);
  assert.match(r.text, /<mail> may not do this in account <account> \(<name>\), https:\/\/<name>\.workers\.dev, database <id>/);
  const kind = (status, code) => wrongOf(status, { errors: [{ code, message: 'x' }] }).kind;
  assert.deepEqual([kind(400, 7502), kind(400, 7406), kind(403, 10037), kind(409, 10035), kind(400, 10057), kind(403, 10000), kind(401, 1), kind(400, 10021), kind(429, 971)], ['there', 'room', 'room', 'twice', 'keys', 'right', 'right', 'other', 'busy']);
  assert.equal(wrongOf(500, null).text, 'Cloudflare says no, HTTP 500');
});

test('an error too long to be said whole ends between two words: no piece is left of an id, a name or a mail address', async (t) => {
  const own = `somebody@example.com in ${ACCOUNT} at https://wa-api.${NAME}.workers.dev/x with ${live}`;
  const words = new Set(['a', '...', ...own.split(' ')]);
  for (let n = 180; n <= 255; n++) {
    const { text } = wrongOf(400, { errors: [{ code: 1, message: `${'a '.repeat(n)}${own}` }] });
    assert.deepEqual(text.replace(/^.*?\(Cloudflare: /, '').replace(/\)$/, '').replace(' [1]', '').split(' ').filter((w) => !words.has(w)), [], text);
  }
  const d = await desk(t, { faults: { unsaid: /sum/ } });
  for (let n = 10; n <= 84; n += 2) {
    d.faults.why = `${'a '.repeat(n)}${own}`;
    const { text } = await d.tool('usage');
    assert.match(text, /not said \(a a a/);
    for (const s of ['somebody@example.com', ACCOUNT, NAME, live]) for (let i = 0; i + 5 <= s.length; i++) assert.ok(!text.includes(s.slice(i, i + 5)), `${s.slice(i, i + 5)}: ${text}`);
  }
});

test('a pause that is asked for is kept, a page that is no answer is not taken for one', async (t) => {
  const d = await desk(t, { faults: { rate: 2 } });
  const r = await d.tool('up', 'main', '--go');
  assert.equal(r.code, 0, r.text);
  assert.deepEqual(d.clock.slept, [11000, 11000]);
  const e = await desk(t, { faults: { odd: /workers\/scripts$/ } });
  assert.match((await e.tool('status')).text, /an answer that does not read \(no JSON\)\. Is it Cloudflare that answers here\?/);
});

test('the words: a wrong command, a file of another provider, one that does not read', async (t) => {
  const d = await desk(t);
  for (const argv of [[], ['nothing'], ['up', 'main', '--force'], ['status', '--show']]) {
    const r = await d.tool(...argv);
    assert.equal(r.code, 2, argv.join(' '));
    assert.match(r.text, /usage: node world\/cloudflare\.mjs plan \| up \| update \| status \| health \| usage \| down/);
  }
  const e = await desk(t, {}, { kept: { provider: 'linode', gate: 'g'.repeat(32), url: 'https://x.example/g' } });
  assert.match((await e.tool('up', 'main', '--go')).text, /the kept file is about a world at another provider/);
  const f = await desk(t);
  writeFileSync(f.file, 'nonsense');
  assert.match((await f.tool('up', 'main', '--go')).text, /does not read: it is left as it is/);
  for (const x of [d, e, f]) assert.deepEqual(x.calls, []);
  assert.deepEqual(ROOM, { workers: 100, databases: 10 });
});
