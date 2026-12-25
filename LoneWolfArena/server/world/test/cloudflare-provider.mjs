// A stand-in for Cloudflare's API, for the tests of ../cloudflare.mjs: the calls that tool may make, with the
// names, forms, answers and refusals of the official reference (developers.cloudflare.com/api, and the pinned
// wrangler, which makes the same ones), on this machine and on a clock of the test's own. The database is a
// real SQLite, an upload is taken apart as Cloudflare does it, and what one Worker says of another has to be
// there. It writes down every call it gets, and `touched` has whatever was done to the live game in it.
//
// faults: rate (this many first calls get 429), denied (a pattern of calls answered 403, with words that hold
// what may not be said), odd (a pattern of calls answered with a page that is no JSON), fail (the call of this
// number that changes something is not done), cut (the same, but it is done and its answer is lost), workers
// and databases (that many others are there), names (nobody has picked a name at workers.dev), unsaid (a field
// the analytics do not know), untagged (the list of Workers leaves their marks out), slow (a call -> a promise
// it waits for first), played (the front of a world had requests today, though none is there any more), busy
// (requests of objects on the first of December), quiet (nobody ever asked an object), why (what the
// analytics say to a field they do not know).
import { randomUUID } from 'node:crypto';
import http from 'node:http';
import { DatabaseSync } from 'node:sqlite';
import { clockOf } from './provider.mjs';

export const ACCOUNT = '0123456789abcdef0123456789abcdef';
export const NAME = 'somebodys-name';
export const LIVE = Object.freeze(['wa-api', 'wa-relay', 'wa-pay', 'wa-admin', 'wa-dl', 'wa-qa', 'wa-backup', 'a-private-thing']);

export async function cloudflare({ clock = clockOf(), faults = {}, bearer = 'the-word-of-nobody', live } = {}) {
  const calls = [];
  const touched = [];
  const scripts = new Map();                          // name -> {tags, at, upload (null: not of this test), address}
  const bases = new Map();                            // id -> {name, db, at}
  let changes = 0;
  const iso = () => new Date(clock.at).toISOString();
  const base = (id, name) => {
    const db = new DatabaseSync(':memory:');
    db.function('strftime', (form, when) => {
      if (form !== '%s' || when !== 'now') throw new Error('the stand-in knows this clock only');
      return String(Math.floor(clock.at / 1000));
    });
    bases.set(id, { name, db, at: iso() });
    return id;
  };
  for (const name of [...LIVE, ...Array.from({ length: Math.max(0, (faults.workers ?? 0) - LIVE.length) }, (_, i) => `other-${i}`)]) {
    scripts.set(name, { tags: [], at: '2026-11-01T10:00:00Z', upload: null, address: { enabled: true, previews_enabled: false } });
  }
  base(live, 'wolf-arena');
  bases.get(live).db.exec('CREATE TABLE accounts (id TEXT); INSERT INTO accounts VALUES (\'somebody real\')');
  for (let i = 1; i < (faults.databases ?? 1); i++) base(randomUUID(), `another-${i}`);

  const ok = (result, more = {}) => ({ status: 200, body: { success: true, errors: [], messages: [], result, ...more } });
  const no = (status, code, message) => ({ status, body: { success: false, errors: [{ code, message }], messages: [], result: null } });

  /** An upload as Cloudflare looks at it: its settings with the kept ones filled in, or what is wrong. */
  const upload = (name, { metadata: m, modules }) => {
    const was = scripts.get(name)?.upload;
    if (typeof modules[m.main_module] !== 'string') return no(400, 10021, `No such module "${m.main_module}".`);
    if (!(m.tags ?? []).every((t) => typeof t === 'string') || (m.tags ?? []).length > 8) return no(400, 10026, 'bad tags');
    const classes = Object.keys(m.exports ?? {});
    const bindings = [];
    for (const b of m.bindings) {
      if (b.type === 'inherit') {
        const kept = was?.metadata.bindings.find((x) => x.name === b.name);
        if (!kept) return no(400, 10057, `binding ${b.name} of type inherit could not be resolved`);
        bindings.push(kept);
        continue;
      }
      if (b.type === 'd1' && !bases.has(b.id)) return no(400, 10021, 'binding DB of type d1 must have a valid `id` specified');
      if (b.type === 'service' && !scripts.has(b.service)) return no(400, 10143, `Could not resolve service binding '${b.name}'. Target Worker '${b.service}' not found.`);
      if (b.type === 'durable_object_namespace') {
        const there = b.script_name === undefined || b.script_name === name ? classes : Object.keys(scripts.get(b.script_name)?.upload?.metadata.exports ?? {});
        if (!there.includes(b.class_name)) return no(400, 10061, `Cannot create binding for class '${b.class_name}' because it is not currently configured to implement Durable Objects.`);
      }
      bindings.push(b);
    }
    if (name === 'wolf-world-front') seen.day = iso().slice(0, 10);
    // (what is new gets a preview address by itself: the tool has to take it away)
    scripts.set(name, {
      tags: m.tags ?? [], at: iso(), upload: { metadata: { ...m, bindings }, modules }, address: scripts.get(name)?.address ?? { enabled: false, previews_enabled: true },
    });
    return ok({ id: name, etag: 'x', startup_time_ms: 12, tags: m.tags });
  };

  const query = (id, sql) => {
    const { db } = bases.get(id);
    try {
      if (/^SELECT |RETURNING v$/.test(sql)) return ok([{ results: db.prepare(sql).all(), success: true, meta: { rows_read: 1, rows_written: 0 } }]);
      db.exec('BEGIN');
      db.exec(sql);
      db.exec('COMMIT');
      return ok([{ results: [], success: true, meta: { rows_read: 1, rows_written: 1 } }]);
    } catch (e) {
      if (db.isTransaction) db.exec('ROLLBACK');
      return no(400, 7500, `${e.message}: SQLITE_ERROR`);
    }
  };

  // what the account used today and before, as the analytics give it (a Worker that is deleted stays in them)
  const seen = { day: '' };
  const counts = () => {
    const date = iso().slice(0, 10);
    const world = seen.day === date || faults.played ? [[{ requests: 900 }, { scriptName: 'wolf-world-front' }], [{ requests: 700 }, { scriptName: 'wolf-world-api' }]] : [];
    return {
      workersInvocationsAdaptive: [[{ requests: 21000 }, { scriptName: 'wa-api' }], ...world],
      durableObjectsInvocationsAdaptiveGroups: faults.quiet ? [] : [[{ requests: 52000 }, { date }], [{ requests: faults.busy ?? 50000 }, { date: '2026-12-01' }]],
      durableObjectsPeriodicGroups: [[{ duration: 193.4, activeTime: 1.5e9, rowsRead: 1200, rowsWritten: 340 }, { date }]],
      d1AnalyticsAdaptiveGroups: [[{ rowsRead: 410000, rowsWritten: 5100 }, { date }]],
    };
  };
  const analytics = (text) => {
    const [, dataset, from] = /\{ (\w+)\(limit: 1000, filter: \{date(?:time)?_geq: "(\d{4}-\d\d-\d\d)/.exec(text);
    if (!text.includes(`accountTag: "${ACCOUNT}"`)) return { status: 200, body: { data: null, errors: [{ message: 'not authorized for that account' }] } };
    if (faults.unsaid?.test(text)) return { status: 200, body: { data: null, errors: [{ message: faults.why ?? `unknown field "${faults.unsaid.exec(text)[0]}"` }] } };
    const all = counts()[dataset].filter(([, d]) => !d.date || d.date >= from).map(([sum, dimensions]) => ({ sum, dimensions }));
    return { status: 200, body: { data: { viewer: { accounts: [{ [dataset]: all }] } }, errors: null } };
  };

  const answer = (method, path, search, body) => {
    if (method === 'GET' && path === '/accounts') return ok([{ id: ACCOUNT, name: 'Somebody@example.com\'s Account', type: 'standard' }]);
    if (method === 'POST' && path === '/graphql') return analytics(body.query);
    if (!path.startsWith(`/accounts/${ACCOUNT}/`)) return no(403, 10000, 'Authentication error');
    const rest = path.slice(`/accounts/${ACCOUNT}`.length);
    const page = Number(new URLSearchParams(search).get('page') ?? 1);
    if (method === 'GET' && rest === '/workers/scripts') {
      return ok([...scripts].map(([id, s]) => ({ id, etag: 'x', created_on: s.at, modified_on: s.at, usage_model: 'standard', ...(faults.untagged ? {} : { tags: s.tags.length ? s.tags : null }) })));
    }
    if (method === 'GET' && rest === '/workers/subdomain') return faults.names ? no(404, 10007, 'workers.api.error.subdomain_not_found') : ok({ subdomain: NAME });
    if (rest === '/d1/database') {
      if (method === 'GET') return ok([...bases].slice(100 * (page - 1), 100 * page).map(([uuid, b]) => ({ uuid, name: b.name, version: 'production', created_at: b.at, file_size: 123456, num_tables: 3 })), { result_info: { page, per_page: 100, total_count: bases.size } });
      if ([...bases.values()].some((b) => b.name === body.name)) return no(400, 7502, 'Database with name already exists');
      if (bases.size >= 10) return no(400, 7406, 'You have reached the maximum number of databases for your account');
      return ok({ uuid: base(randomUUID(), body.name), name: body.name, created_in_region: 'APAC' });
    }
    const b = /^\/d1\/database\/([^/]+)(\/query)?$/.exec(rest);
    if (b) {
      if (!bases.has(b[1])) return no(404, 7404, 'The database could not be found');
      if (b[2]) return query(b[1], body.sql);
      bases.delete(b[1]);
      return ok(null);
    }
    const s = /^\/workers\/scripts\/([^/]+)(\/subdomain|\/script-settings|\/secrets)?$/.exec(rest);
    if (s && method === 'PUT') return scripts.size >= 100 && !scripts.has(s[1]) ? no(403, 10037, 'You have exceeded the limit of 100 Workers on your account.') : upload(s[1], body);
    if (s) {
      const it = scripts.get(s[1]);
      if (!it) return no(404, 10007, 'This Worker does not exist on your account.');
      if (s[2] === '/script-settings') return ok({ logpush: false, tags: it.tags, observability: { enabled: false } });
      // (the names of its secrets, and never what they are)
      if (s[2] === '/secrets') return ok((it.upload?.metadata.bindings ?? []).filter((b) => b.type === 'secret_text').map(({ name, type }) => ({ name, type })));
      if (s[2] === '/subdomain') {
        if (method === 'POST') it.address = { enabled: body.enabled, previews_enabled: body.previews_enabled ?? it.address.previews_enabled };
        return ok({ ...it.address });
      }
      if (method === 'DELETE') {
        scripts.delete(s[1]);
        return ok(null);
      }
    }
    return no(404, 7000, 'No route for that URI');
  };

  const server = http.createServer(async (req, res) => {
    const parts = [];
    for await (const part of req) parts.push(part);
    const raw = Buffer.concat(parts);
    const u = new URL(req.url, 'http://127.0.0.1');
    const type = req.headers['content-type'] ?? '';
    let body;
    if (type.startsWith('multipart/form-data')) {
      const form = await new Response(raw, { headers: { 'content-type': type } }).formData();
      const modules = {};
      for (const [k, v] of form) {
        if (typeof v === 'string') continue;
        if (v.type !== 'application/javascript+module') throw new Error(`a module of the type ${v.type}`);
        modules[k] = await v.text();
      }
      body = { metadata: JSON.parse(form.get('metadata')), modules };
    } else if (raw.length) body = JSON.parse(raw);
    const reads = req.method === 'GET' || u.pathname === '/graphql' || /^SELECT /.test(body?.sql ?? '');
    const call = { method: req.method, path: u.pathname, query: u.search, authorization: req.headers.authorization, body, reads };
    calls.push(call);
    if (!reads && (LIVE.some((n) => u.pathname.includes(`/${n}`)) || u.pathname.includes(live) || raw.includes(live))) touched.push(call);
    await faults.slow?.(call);
    const say = ({ status, body: b, headers = {} }) => {
      res.writeHead(status, { 'content-type': 'application/json', ...headers });
      res.end(JSON.stringify(b));
    };
    if (faults.rate > 0) {
      faults.rate -= 1;
      return say({ ...no(429, 971, 'Please wait and consider throttling your request speed'), headers: { 'retry-after': '11' } });
    }
    if (req.headers.authorization !== `Bearer ${bearer}`) return say(no(401, 10000, 'Authentication error'));
    const name = `${req.method} ${u.pathname}`;
    if (faults.odd?.test(name)) {
      res.writeHead(200, { 'content-type': 'text/html' });
      return res.end('<html>Please sign in to this network</html>');
    }
    if (faults.denied?.test(name)) return say(no(403, 10000, `Authentication error: somebody@example.com may not do this in account ${ACCOUNT} (${NAME}), https://wa-api.${NAME}.workers.dev, database ${live}`));
    if (!reads) changes++;
    if (!reads && faults.fail === changes) return say(no(500, 10013, 'workers.api.error.unknown'));
    const said = answer(req.method, u.pathname, u.search, body);
    if (!reads && faults.cut === changes) return req.socket.destroy();
    return say(said);
  });
  await new Promise((r) => server.listen(0, '127.0.0.1', r));
  return {
    api: `http://127.0.0.1:${server.address().port}`, clock, calls, touched, scripts, bases, faults, bearer, live,
    count: () => changes,
    /** The world's own things by their name: {parts, base (its SQLite, or null)}. */
    world: () => ({ parts: Object.fromEntries([...scripts].filter(([n]) => n.startsWith('wolf-world-'))), base: [...bases.values()].find((x) => x.name === 'wolf-world')?.db ?? null }),
    /** What was sent that changes something, in short. */
    changes: () => calls.filter((c) => !c.reads).map((c) => `${c.method} ${c.path.replace(`/accounts/${ACCOUNT}`, '').replace(/\/d1\/database\/[^/]+/, '/d1/database/ID')}`),
    stop: () => {
      server.closeAllConnections();
      server.close();
    },
  };
}
