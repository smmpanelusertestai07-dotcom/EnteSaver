// tests only: LoneWolfArena/Unity/Goldens/Support/local_support.mjs. THE SERVER'S HALF OF INBOX AND SUPPORT, run on this
// machine for the Unity client's own tests (and by hand, for the page in the Editor):
//   - wa-api (LoneWolfArena/server/src: the Worker's own fetch, every route as deployed) over node:http, with the database the
//     server's own tests use (server/test/helpers.mjs: every migration on node:sqlite, in memory, test mode) and its runtime
//     settings "notes" and "support" switched on, and
//   - the admin panel over the same database (LoneWolfArena/server/admin/src: its Worker, a team member logged in as its own
//     tests do it), which answers and closes the players' questions as the team does.
// It listens on 127.0.0.1 only. The panel is not reached from outside this process, and nothing here talks to anything but
// 127.0.0.1: no live server, no npm package (node 22's own modules), a stand-in for the payment gateway. Imports the server's
// code by relative path, as Goldens/Match/local_match.mjs does.
//
//   node LoneWolfArena/Unity/Goldens/Support/local_support.mjs [<port>]      (0, the default: a port the system picks)
//
// prints one line once it listens, then runs until its stdin closes (the test that started it ends) or SIGINT/SIGTERM:
//   local_support: api http://127.0.0.1:<port>
//
// Besides wa-api's own routes, the tests' calls (under /local/, which wa-api does not have), each POST with a JSON body:
//   /local/answer {id, text, close?}   the team's answer to a question, as the panel sends it (its page opened first): the
//                                      panel's own answer comes back
//   /local/close {id}                  the team closes it without a word
//   /local/ticket {id}                 what the panel shows of it: the topic, the talk, what it is about, the game's version and
//                                      the phone
//   /local/cast {title, body, go?}     a message to everybody (the panel's NOTIFY), showing for a day
//   /local/paid {oid}                  the payment stand-in says from now on that this order was paid
//   /local/coins {account, coins}      coins for an account the game's own hello made, as a paid order leaves them
//   /local/set {<setting>: <value>}    runtime settings, as the panel stores them (support, notes, ...)
//   /local/clean {words: [..]}         each text as the server keeps it (cleanWords): {clean: [..]}
//   /local/support {}                  says that this is the server listening here (a run that finds another one leaves its test out)
import { createServer } from 'node:http';
import { Browser, SECRET, loggedIn, newOp } from '../../../server/admin/test/helpers.mjs';
import worker from '../../../server/src/index.js';
import { cleanWords } from '../../../server/src/support.js';
import { bought, fakePay, makeEnv, setCfg } from '../../../server/test/helpers.mjs';

const LOCAL = '127.0.0.1';
const BODY_MAX = 256 * 1024;
const DAY = 24 * 3600 * 1000;
const NEW_ACCOUNTS_PER_IP = 1000;    // every test phone comes from 127.0.0.1: the server's own 20 a day end before a whole run does
const MAX_ACCOUNTS = 1000;

const port = Number(process.argv[2] ?? 0);
if (!Number.isInteger(port) || port < 0 || port > 65535) throw new Error(`local_support: not a port: ${process.argv[2]}`);

const pay = fakePay();               // (from here on no request of this process leaves it: the stand-in refuses any other address)
const env = makeEnv(
  { ADMIN_PATH: SECRET, TRANZUPI_KEY: 'k-test', API_LIMITS: JSON.stringify({ NEW_ACCOUNTS_PER_IP }), MAX_ACCOUNTS },
  { signup_bonus: 0, withdraw_min_bought: 0, notes: true, support: true },
);
const team = await loggedIn(env, 'team');
if (!(team instanceof Browser)) throw new Error('local_support: the panel has no team member');

const LOCAL_CALLS = {
  async answer({ id, text, close }) {
    const seen = await panel('ticket', id);
    return seen.status !== 200 ? seen : team.post('support/answer', { id, seen: seen.body.seen, text, close: close === true, op: newOp() });
  },
  async close({ id }) {
    const seen = await panel('ticket', id);
    return seen.status !== 200 ? seen : team.post('support/close', { id, seen: seen.body.seen, op: newOp() });
  },
  ticket: ({ id }) => panel('ticket', id),
  cast({ title, body, go }) {
    const now = Date.now();
    env.DB.db
      .prepare("INSERT INTO note_casts (kind, title, body, go, ver_min, ver_max, at, until_at, who, op, state) VALUES ('service', ?, ?, ?, 0, 0, ?, ?, 'team', ?, 'sending')")
      .run(title, body, go ?? 'inbox', now, now + DAY, newOp());
    return { status: 200, body: { ok: true, at: now } };
  },
  paid({ oid }) {
    pay.status[oid] = 'SUCCESS';
    return { status: 200, body: { ok: true } };
  },
  coins({ account, coins }) {
    if (!env.DB.db.prepare('SELECT 1 FROM accounts WHERE id = ?').get(account)) return { status: 404, body: { err: 'none' } };
    bought(env, { id: account }, coins);
    return { status: 200, body: { ok: true } };
  },
  set(values) {
    for (const [k, v] of Object.entries(values)) setCfg(env, k, v);
    return { status: 200, body: { ok: true } };
  },
  support: () => ({ status: 200, body: { ok: true } }),
  clean: ({ words }) => ({ status: 200, body: { ok: true, clean: words.map((w) => cleanWords(w, 0, Infinity)) } }),
};

const panel = (name, id) => team.get(name, { id });

function readBody(req) {
  return new Promise((resolve, reject) => {
    const parts = [];
    let n = 0;
    req.on('data', (d) => {
      n += d.length;
      if (n > BODY_MAX) reject(new Error('body too big'));
      else parts.push(d);
    });
    req.on('end', () => resolve(Buffer.concat(parts)));
    req.on('error', reject);
  });
}

// wa-api: the request as the Worker gets it (its path and query, headers, body), from the caller's own address
async function api(req, res, body) {
  const headers = new Headers();
  for (const [k, v] of Object.entries(req.headers)) if (typeof v === 'string') headers.set(k, v);
  if (!headers.has('cf-connecting-ip')) headers.set('cf-connecting-ip', LOCAL);
  const r = await worker.fetch(new Request(`http://wa.test${req.url}`, { method: req.method, headers, body: req.method === 'POST' ? body : undefined }), env);
  const out = Buffer.from(await r.arrayBuffer());
  res.writeHead(r.status, { 'content-type': r.headers.get('content-type') ?? 'application/json' });
  res.end(out);
}

const server = createServer(async (req, res) => {
  try {
    const body = await readBody(req);
    const call = /^\/local\/([a-z]+)$/.exec(req.url);
    if (!call) return await api(req, res, body);
    const run = req.method === 'POST' && Object.hasOwn(LOCAL_CALLS, call[1]) ? LOCAL_CALLS[call[1]] : null;
    const r = run ? await run(JSON.parse(body.toString('utf8'))) : { status: 404, body: { err: 'none' } };
    res.writeHead(r.status, { 'content-type': 'application/json' });
    return res.end(JSON.stringify(r.body));
  } catch (e) {
    process.stderr.write(`local_support: ${req.method} ${req.url}: ${e?.stack ?? e}\n`);
    if (!res.headersSent) res.writeHead(500, { 'content-type': 'application/json' });
    return res.end(JSON.stringify({ err: 'local' }));
  }
});

const stop = () => {
  server.closeAllConnections();
  server.close(() => process.exit(0));
};
process.on('SIGINT', stop);
process.on('SIGTERM', stop);
process.stdin.on('end', stop);
process.stdin.on('close', stop);
process.stdin.resume();

server.listen(port, LOCAL, () => process.stdout.write(`local_support: api http://${LOCAL}:${server.address().port}\n`));
