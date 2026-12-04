// Wolf Arena server (LoneWolfArena/design/SERVER.txt): one Cloudflare Worker + one D1 database.
// fetch: the JSON API under /v1; scheduled: the sweep (wrangler.toml [triggers]).
import { hello, lobby, me, recover, status } from './accounts.js';
import { testCoins, withdraw } from './team.js';
import { WEBHOOK_PATHS, buy, buyState, done, sweepOrders, tx, webhook } from './pay.js';
import { beat, cancel, create, getOne, invite, join, leave, openList, result, start } from './challenges.js';
import { HttpError, fail, readBody } from './http.js';
import { sweep } from './settle.js';
import { EMPTY_SHA256, sha256Hex } from './util.js';

const ROUTES = new Map([
  ['/v1/status', ['GET', status]],
  ['/v1/hello', ['POST', hello]],
  ['/v1/me', ['GET', me]],
  ['/v1/lobby', ['GET', lobby]],
  ['/v1/t/open', ['GET', openList]],
  ['/v1/t/create', ['POST', create]],
  ['/v1/recover', ['POST', recover]],
  ['/v1/buy', ['POST', buy]],
  ['/v1/pay/done', ['GET', done]],
  ['/v1/tx', ['GET', tx]],
  ['/v1/testcoins', ['POST', testCoins]],
  ['/v1/withdraw', ['POST', withdraw]],
]);

const ACTIONS = { join, leave, cancel, invite, start, beat, result };
const TID_PATH = /^\/v1\/t\/([0-9a-f]{16})(?:\/(join|leave|cancel|invite|start|beat|result))?$/;

function routeOf(path) {
  const r = ROUTES.get(path);
  if (r) return r;
  const m = TID_PATH.exec(path);
  const b = /^\/v1\/buy\/(WA[0-9A-F]{24})$/.exec(path);
  if (b) return ['GET', (cx) => buyState(cx, b[1])];
  if (!m) return null;
  const [, tid, action] = m;
  return action ? ['POST', (cx) => ACTIONS[action](cx, tid)] : ['GET', (cx) => getOne(cx, tid)];
}

const NO_BODY = new Uint8Array(0);

async function handle(req, env, now) {
  const url = new URL(req.url);
  const route = routeOf(url.pathname);
  if (!route) throw new HttpError(404, 'route');
  const [method, fn] = route;
  if (req.method !== method) throw new HttpError(405, 'method');
  const raw = method === 'GET' ? NO_BODY : await readBody(req);
  const cx = {
    req,
    env,
    url,
    now,
    method,
    pathq: url.pathname + url.search, // what the client signed: the path with its query string
    raw,
    bodyHash: raw.length === 0 ? EMPTY_SHA256 : await sha256Hex(raw),
  };
  return fn(cx);
}

export default {
  async fetch(req, env) {
    const now = Date.now();
    try {
      if (WEBHOOK_PATHS.has(new URL(req.url).pathname)) return await webhook(req, env, now);
      return await handle(req, env, now);
    } catch (e) {
      if (e instanceof HttpError) return fail(e.status, e.code, e.extra, now);
      // (never logs a request: no key, signature or recovery code reaches the log)
      console.error('wa-api: internal error:', e && e.message ? e.message : String(e));
      return fail(500, 'server', null, now);
    }
  },

  async scheduled(controller, env) {
    const paid = await sweepOrders(env, Date.now()).catch(() => 0);
    if (paid) console.log(`wa-api sweep: ${paid} late payments credited`);
    const r = await sweep(env, Date.now());
    if (r.due || r.pruned) console.log(`wa-api sweep: ${r.settled}/${r.due} settled, ${r.failed} failed, ${r.pruned} ip rows pruned`);
  },
};
