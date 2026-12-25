// Wolf Arena server (LoneWolfArena/design/SERVER.txt): one Cloudflare Worker + one D1 database.
// fetch: the JSON API under /v1; scheduled: the sweep (wrangler.toml [triggers]).
import { adult, hello, lobby, me, recover, status } from './accounts.js';
import { gift, giftLimits } from './gift.js';
import { cancelWithdrawal, sweepWithdrawals, withdraw } from './withdraw.js';
import { buy, buyState, done, sweepOrders, tx, webhook, webhookPath } from './pay.js';
import { beat, cancel, create, getOne, invite, join, kick, leave, openList, result, start } from './challenges.js';
import { RESTORE_BODY } from './config.js';
import { fillCalendar } from './calendar.js';
import { CUPS_PATH, CUP_PATH, cupCheck, cupJoin, cupLeave, cupList, cupOne, cupReady, cupStop, sweepCups } from './cups.js';
import { HttpError, fail, readBody } from './http.js';
import { NOTES_CRON, notesList, notesRead, sweepNotes } from './notify.js';
import { REPORT_MAX, REPORT_PATH, TICKET_MAX, TICKET_PATH, report, ticket } from './match.js';
import { REPORTS_BODY, REPORTS_PATH, REPORTS_SEND_PATH, myReports, sendReport, sweepReports } from './reports.js';
import { restoreFind, restoreForget, restoreSave } from './restore.js';
import { recoveryNew, recoverySaved } from './accounts.js';
import { cfgOf, isFallback } from './settings.js';
import { sweep } from './settle.js';
import { SUPPORT_BODY, SUPPORT_PATH, SUPPORT_READ_PATH, SUPPORT_SEND_PATH, supportList, supportRead, supportSend, sweepSupport } from './support.js';
import { EMPTY_SHA256, sha256Hex } from './util.js';

// A route: [method, handler, gate, body cap]. The gate is what the owner can close with the
// runtime settings (settings.js), checked before anything else of the call (before the body is
// read and the caller is checked):
//   'paid' | 'buy' | 'withdraw' | 'gift'
//                 closed while `maintenance` has a text (503 "maintenance" {msg}) and by its own
//                 switch features.<gate> = false (403 "off" {what});
//   'money'       closed by `maintenance` only.
// While this isolate could not read the settings at all (settings.js isFallback) each of them answers
// 503 "maintenance" {msg}: what the owner closed is never opened by a read that failed.
// Never closed: status, hello, adult, every read, a challenge's leave, kick and cancel (they give fees
// back), a withdrawal's cancel (it gives diamonds back), beat and result (a running match goes on to
// its end), an order's state (a payment made is always credited), the restore calls, the payment
// webhook, the cron and a match host's report. The one read that closes: GET /v1/gift/limits, with
// gifts ('gift'). A match ticket has no gate here, since a match under way needs it to its end: the
// call itself refuses a new match while `maintenance` has a text or the switch match_open is off
// (src/match.js ONLINE MATCHES CLOSED), and so do the calls that make, join, invite to or start a
// paid room of the Unity game (src/challenges.js).
const ROUTES = new Map([
  ['/v1/status', ['GET', status]],
  ['/v1/hello', ['POST', hello]],
  ['/v1/adult', ['POST', adult]],
  ['/v1/me', ['GET', me]],
  ['/v1/lobby', ['GET', lobby]],
  ['/v1/notes', ['GET', notesList]],
  ['/v1/notes/read', ['POST', notesRead]],
  ['/v1/t/open', ['GET', openList]],
  ['/v1/t/create', ['POST', create, 'paid']],
  ['/v1/recover', ['POST', recover, 'money']],
  ['/v1/recovery/new', ['POST', recoveryNew, 'money']],
  ['/v1/recovery/saved', ['POST', recoverySaved, 'money']],
  ['/v1/buy', ['POST', buy, 'buy']],
  ['/v1/pay/done', ['GET', done]],
  ['/v1/tx', ['GET', tx]],
  ['/v1/withdraw', ['POST', withdraw, 'withdraw']],
  ['/v1/withdraw/cancel', ['POST', cancelWithdrawal]],
  ['/v1/gift', ['POST', gift, 'gift']],
  ['/v1/gift/limits', ['GET', giftLimits, 'gift']],
  ['/v1/restore/save', ['POST', restoreSave, '', RESTORE_BODY]],
  ['/v1/restore/find', ['POST', restoreFind]],
  ['/v1/restore/forget', ['POST', restoreForget]],
  [TICKET_PATH, ['POST', ticket, '', TICKET_MAX]],
  [REPORT_PATH, ['POST', report, '', REPORT_MAX]],
  [REPORTS_SEND_PATH, ['POST', sendReport, '', REPORTS_BODY]],
  [REPORTS_PATH, ['GET', myReports]],
  // (never closed by `maintenance`: a player can ask for help then too; 404 "off" by its own setting)
  [SUPPORT_PATH, ['GET', supportList]],
  [SUPPORT_SEND_PATH, ['POST', supportSend, '', SUPPORT_BODY]],
  [SUPPORT_READ_PATH, ['POST', supportRead]],
  // (CUPS: 404 "off" by its own setting; a cup with an entry asks for the gate 'paid' itself, src/cups.js paidGate)
  [CUPS_PATH, ['GET', cupList]],
]);

const ACTIONS = {
  join: [join, 'paid'],
  leave: [leave],
  kick: [kick],
  cancel: [cancel],
  invite: [invite, 'paid'],
  start: [start, 'paid'],
  beat: [beat],
  // (a player who took a seat in the online referee's room of a paid challenge votes through that
  // room, and so does every player of a room of the Unity game: his phone's own result gets 409
  // "referee", src/challenges.js result, src/match.js votesInRoom)
  result: [result],
};
const TID_PATH = /^\/v1\/t\/([0-9a-f]{16})(?:\/(join|leave|kick|cancel|invite|start|beat|result))?$/;
const CUP_ACTIONS = { join: cupJoin, leave: cupLeave, check: cupCheck, ready: cupReady, stop: cupStop };
const OID_PATH = /^\/v1\/buy\/(WA[0-9A-F]{24})$/;

function routeOf(path) {
  const r = ROUTES.get(path);
  if (r) return r;
  const b = OID_PATH.exec(path);
  if (b) return ['GET', (cx) => buyState(cx, b[1])];
  const k = CUP_PATH.exec(path);
  if (k) return k[2] ? ['POST', (cx) => CUP_ACTIONS[k[2]](cx, k[1])] : ['GET', (cx) => cupOne(cx, k[1])];
  const m = TID_PATH.exec(path);
  if (!m) return null;
  const [, tid, action] = m;
  if (!action) return ['GET', (cx) => getOne(cx, tid)];
  const [fn, gate] = ACTIONS[action];
  return ['POST', (cx) => fn(cx, tid), gate];
}

// Refuses a call of a gated route that the settings close now.
async function closed(cx, gate) {
  const cfg = await cfgOf(cx);
  if (isFallback(cfg)) throw new HttpError(503, 'maintenance', { msg: 'Please try again in a minute.' });
  if (cfg.maintenance) throw new HttpError(503, 'maintenance', { msg: cfg.maintenance });
  if (gate !== 'money' && !cfg.features[gate]) throw new HttpError(403, 'off', { what: gate });
}

const NO_BODY = new Uint8Array(0);

async function handle(req, env, now) {
  const url = new URL(req.url);
  const route = routeOf(url.pathname);
  if (!route) throw new HttpError(404, 'route');
  const [method, fn, gate, cap] = route;
  if (req.method !== method) throw new HttpError(405, 'method');
  const cx = {
    req,
    env,
    url,
    now,
    method,
    pathq: url.pathname + url.search, // what the client signed: the path with its query string
    raw: NO_BODY,
    bodyHash: EMPTY_SHA256,
    cfg: null, // the runtime settings, once this call asked for them (settings.js cfgOf)
    gate, // the route's gate ('' none): auth.js authenticate applies the owner's account rules to it
  };
  if (gate) await closed(cx, gate);
  if (method !== 'GET') {
    cx.raw = await readBody(req, cap);
    if (cx.raw.length > 0) cx.bodyHash = await sha256Hex(cx.raw);
  }
  return fn(cx);
}

// A column or table this code reads that the database does not have yet (this Worker deployed
// before its migration; README DEPLOY migrates first): answered as maintenance, 503 "maintenance"
// {msg}, which the apps show and try again after, with one log line (its message only), not 500.
const NO_SCHEMA_RE = /no such (column|table)/;

function schemaMissing(e, now) {
  const msg = e && e.message ? e.message : String(e);
  if (!NO_SCHEMA_RE.test(msg)) return null;
  console.error('wa-api: the database has no such column or table yet (a migration to apply):', msg);
  return fail(503, 'maintenance', { msg: 'Please try again in a minute.' }, now);
}

export default {
  async fetch(req, env) {
    const now = Date.now();
    try {
      if (webhookPath(new URL(req.url).pathname, env)) return await webhook(req, env, now);
      return await handle(req, env, now);
    } catch (e) {
      if (e instanceof HttpError) return fail(e.status, e.code, e.extra, now);
      const later = schemaMissing(e, now);
      if (later) return later;
      // (never logs a request: no key, signature or recovery code reaches the log)
      console.error('wa-api: internal error:', e && e.message ? e.message : String(e));
      return fail(500, 'server', null, now);
    }
  },

  // The cron (design/MONEY_AUTO.txt E1, E2, W2): the rooms first, then the withdrawals whose time
  // ran out, then the coin orders, then once an hour the upkeep of the reports and of the tickets, each
  // part on its own, so neither a gateway that does not answer nor a failure in one part keeps the
  // others from running (whatever is left is done by the next run).
  async scheduled(controller, env) {
    // the notes cron (its own schedule, wrangler.toml): the INBOX's upkeep only (src/notify.js)
    if (controller?.cron === NOTES_CRON) {
      try {
        const n = await sweepNotes(env, Date.now());
        if (n.expired || n.deleted) console.log(`wa-api notes: ${n.expired} alerts given up, ${n.deleted} rows deleted${n.cleaned ? ', the day done' : ''}`);
      } catch (e) {
        console.error('wa-api notes: the cleanup failed:', e && e.message ? e.message : String(e));
      }
      return;
    }
    try {
      const r = await sweep(env, Date.now());
      if (r.due || r.pruned) console.log(`wa-api sweep: ${r.settled}/${r.due} settled, ${r.failed} failed, ${r.pruned} ip rows pruned`);
    } catch (e) {
      console.error('wa-api sweep: the rooms part failed:', e && e.message ? e.message : String(e));
    }
    try {
      const n = await fillCalendar(env, Date.now());
      if (n) console.log(`wa-api sweep: ${n} cups of the calendar made`);
    } catch (e) {
      console.error('wa-api sweep: the calendar failed:', e && e.message ? e.message : String(e));
    }
    try {
      const c = await sweepCups(env, Date.now());
      if (c.cups || c.failed) console.log(`wa-api sweep: ${c.cups} cups pushed, ${c.failed} failed`);
    } catch (e) {
      console.error('wa-api sweep: the cups part failed:', e && e.message ? e.message : String(e));
    }
    try {
      const w = await sweepWithdrawals(env, Date.now());
      if (w.due) console.log(`wa-api sweep: ${w.back}/${w.due} withdrawals returned, ${w.failed} failed`);
    } catch (e) {
      console.error('wa-api sweep: the withdrawals part failed:', e && e.message ? e.message : String(e));
    }
    try {
      const o = await sweepOrders(env, Date.now());
      if (o.asked) console.log(`wa-api sweep: ${o.asked} orders asked, ${o.paid} paid, ${o.closed} closed, ${o.missed} not answered`);
    } catch (e) {
      console.error('wa-api sweep: the orders part failed:', e && e.message ? e.message : String(e));
    }
    // the reports' upkeep (src/reports.js sweepReports): the run in the first 5 minutes of an hour
    // (a call without the cron's time, as the tests make, goes by the clock)
    if (new Date(controller?.scheduledTime ?? Date.now()).getUTCMinutes() < 5) {
      try {
        const p = await sweepReports(env, Date.now());
        if (p.deleted || p.closed || p.checks || p.days) {
          console.log(`wa-api sweep: reports ${p.deleted} deleted, ${p.closed} closed; ${p.checks} checks and ${p.days} day counters deleted`);
        }
      } catch (e) {
        console.error('wa-api sweep: the reports part failed:', e && e.message ? e.message : String(e));
      }
      // the tickets' upkeep, in the same run (src/support.js sweepSupport)
      try {
        const t = await sweepSupport(env, Date.now());
        if (t.closed || t.deleted || t.orphans) console.log(`wa-api sweep: tickets ${t.closed} closed, ${t.deleted} deleted, ${t.orphans} of no account deleted`);
      } catch (e) {
        console.error('wa-api sweep: the support part failed:', e && e.message ? e.message : String(e));
      }
    }
  },
};
