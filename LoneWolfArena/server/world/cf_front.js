// THE FRONT of the test world at Cloudflare (CLOUDFLARE.txt), the only one of its four Workers with an
// address. It lets in what Caddyfile lets in on a machine, and nothing more:
//
//   https://<host>/<gate>/v1/...       GET and POST       wolf-world-api, which sees /v1/...
//   wss://<host>/<gate>/mqtt           a WebSocket        wolf-world-relay, which sees /mqtt
//   wss://<host>/v1/match/<room>       a WebSocket        wolf-world-match (each needs a signed ticket)
//   anything else                      404 with an empty body, the same for all
//
// The other three have no address: they are reached through the service bindings API, RELAY and MATCH
// only. GATE is a secret of this Worker. One caller has a bound number of requests a minute, and gets 429 for
// the rest of it. It is also where the world's day is kept shut (cf_day.js): every request with a right way in
// is counted here, and once the world has had its part of the day each of them gets 503 with
// a plain word until the next one. That word holds "error code: 1027", Cloudflare's own number for a day
// that is used up, which the game reads as "SERVERS BUSY UNTIL 05:30 IST" (Unity: ServerApi.cs, daycap).
import { Callers, rowsOf } from './cf_count.js';
import { dayOf, nothing } from './cf_day.js';

export default {
  fetch: (req, env, ctx) => front(req, env, ctx),
};

const BODY_MAX = 64000;                    // bytes of one request (Caddyfile: 64KB)
const TELL_MS = 20000;                     // what an isolate counted is told the day so long after the first of it ...
const TELL_MOST = 100;                     // ... or when it is so many requests
const AGAIN_MS = 2000;                     // a day that did not answer is asked again after this
const HERE = new Set(['127.0.0.1', 'localhost']);
const GATE = /^[a-z0-9]{24,40}$/;

const none = (status) => new Response(null, { status });

// What a caller may not say about himself, and what only the inside says (Caddyfile.common, behind). The one
// header with his address that is believed is CF-Connecting-IP: Cloudflare writes it, whatever he sent.
const DROPPED = /^(?:forwarded|via|x-real-ip|true-client-ip|cf-connecting-ip(?:v6)?|cf-pseudo-ipv4|cf-ew-via|cdn-loop|x-forwarded-.*|x-world-.*|x-wa-line|mf-.*)$/;

async function front(req, env, ctx) {
  const side = sideOf(env);
  const ip = req.headers.get('cf-connecting-ip');           // (always there at Cloudflare: Cloudflare writes it)
  const slow = ip !== null && side.callers.tooMany(ip);
  const way = slow ? null : wayOf(req, env.GATE);
  if (!way) {
    // (in a sum of its own that closes nothing: else anybody could close the world for everybody. It would not keep
    // one such request away either. It is told with the others only, or it would cost the day a request itself)
    side.count({ turned: 1 });
    return slow ? tooMany() : none(404);
  }
  const room = way.to === 'MATCH';
  if (!room) side.count({ requests: 1 });
  const day = await side.verdict(ctx);
  if (!(room ? day.rooms : day.open)) return closed(day);
  let body = null;
  if (req.method === 'POST') {
    body = await readAtMost(req, BODY_MAX);
    if (!body) return none(413);
  }
  const headers = new Headers();
  for (const [k, v] of req.headers) if (!DROPPED.test(k)) headers.append(k, v);
  // (twice: whether the platform hands CF-Connecting-IP on from Worker to Worker as it is given, its pages do not say)
  for (const k of ip ? ['cf-connecting-ip', 'x-world-ip'] : []) headers.set(k, ip);
  const to = new URL(req.url);
  to.pathname = way.path;
  let res;
  try {
    res = await env[way.to].fetch(new Request(to, { method: req.method, headers, body, redirect: 'manual', ...(way.to === 'MATCH' && req.cf ? { cf: req.cf } : {}) }));
  } catch {
    return none(502);
  }
  // (a room's address has no gate: who has no seat in it is sent away by the match host, and is one of those as well)
  if (room) side.count(res.status === 101 && !res.headers.has('x-world-away') ? { requests: 1 } : { turned: 1 });
  if (way.to !== 'API') return res;
  side.count(rowsOf(res));
  const out = new Headers(res.headers);
  for (const k of ['x-world-rows', 'server', 'via', 'x-powered-by']) out.delete(k);
  return new Response(res.body, { status: res.status, headers: out });
}

/** Where a request goes: {to, path}, or null when it is none of the ways in. */
function wayOf(req, gate) {
  const url = new URL(req.url);
  if (url.protocol !== 'https:' && !HERE.has(url.hostname)) return null;
  if (/^\/v1\/match\/[A-Za-z0-9_-]{1,64}$/.test(url.pathname)) return socket(req) ? { to: 'MATCH', path: url.pathname } : null;
  const m = /^\/([a-z0-9]{24,40})(\/mqtt|\/v1\/.+)$/.exec(url.pathname);
  if (!m || !GATE.test(gate ?? '') || !same(m[1], gate)) return null;
  if (m[2] === '/mqtt') return socket(req) ? { to: 'RELAY', path: m[2] } : null;
  return req.method === 'GET' || req.method === 'POST' ? { to: 'API', path: m[2] } : null;
}

/** A whole WebSocket upgrade, however its two words are written (Connection: a proxy may keep that one to itself). */
function socket(req) {
  const h = (k) => req.headers.get(k) ?? '';
  return req.method === 'GET' && /\bupgrade\b|^$/i.test(h('connection')) && /^websocket$/i.test(h('upgrade')) && h('sec-websocket-version') === '13' && h('sec-websocket-key') !== '';
}

/** Whether two words are the same, in a time that does not say where they differ. */
function same(a, b) {
  let no = a.length ^ b.length;
  for (let i = 0; i < b.length; i++) no |= a.charCodeAt(i % a.length) ^ b.charCodeAt(i);
  return no === 0;
}

/** A request's body, or null when it is longer than that. */
async function readAtMost(req, max) {
  if (Number(req.headers.get('content-length') ?? 0) > max) return null;
  const parts = [];
  let n = 0;
  for await (const part of req.body ?? []) {
    n += part.length;
    if (n > max) return null;
    parts.push(part);
  }
  return new Blob(parts).arrayBuffer();
}

const OVER = 'closed: this test world has had its part of the day and opens again at 00:00 UTC (error code: 1027)\n';
const LOST = 'closed: this test world cannot count its requests just now, try again\n';
const closed = (day) => new Response(day.lost ? LOST : OVER, {
  status: 503, headers: { 'content-type': 'text/plain; charset=utf-8', 'cache-control': 'no-store', 'retry-after': String(Math.max(1, Math.ceil(day.ms / 1000))) },
});

/** Too many requests of one caller in this minute, in the words wa-api has for it. */
const tooMany = () => new Response(JSON.stringify({ ok: false, err: 'slow', now: Date.now() }), {
  status: 429, headers: { 'content-type': 'application/json; charset=utf-8', 'cache-control': 'no-store', 'retry-after': String(60 - Math.floor(Date.now() / 1000) % 60) },
});

// ------------------------------------------------------------ this isolate's side of the day

const SHUT = { open: false, rooms: false, most: 0, ms: AGAIN_MS, lost: true };
const sides = new WeakMap();               // the Worker's env (one an isolate) -> its Side
function sideOf(env) {
  if (!sides.has(env)) sides.set(env, new Side(env));
  return sides.get(env);
}

/** What the front counts: turned are the requests it sent away itself, for want of a right way in or because they were too many. */
const zero = () => ({ ...nothing(), turned: 0 });
/** What this isolate counted and has not told yet, and what the day said last. */
class Side {
  constructor(env) {
    this.env = env;
    this.callers = new Callers();
    this.n = zero();
    this.said = null;
    this.until = 0;                        // the verdict may be used until then
    this.next = 0;                         // somebody tells the day until then
  }

  count(n) {
    for (const k in n) this.n[k] += n[k] || 0;
  }

  /** Tells the day what there is; its verdict. One that does not answer has said nothing: what is counted stays. */
  async tell() {
    // (what still came while the day was over belongs to that day: the new one begins with this request)
    const ended = this.said && !this.said.rooms && !this.said.lost;
    const n = ended ? { ...zero(), requests: 1 } : this.n;
    this.n = zero();
    try {
      this.said = await dayOf(this.env).add(n);
      this.until = Date.now() + this.said.ms;
    } catch {
      this.count(n);
      if (Date.now() >= this.until) {
        this.said = SHUT;
        this.until = Date.now() + AGAIN_MS;
      }
    }
  }

  /** The same after the answer: at once when it is much, else in a while (a Worker may live on for 30 s after it). */
  later(ctx) {
    const over = () => this.said?.rooms === false && Date.now() < this.until;
    if (over()) return;
    if (this.n.requests >= TELL_MOST) {
      ctx.waitUntil(this.tell());
    } else if (Date.now() >= this.next) {
      this.next = Date.now() + TELL_MS;
      ctx.waitUntil(new Promise((ok) => setTimeout(ok, TELL_MS)).then(() => (this.n.requests > 0 && !over() ? this.tell() : null)));
    }
  }

  async verdict(ctx) {
    if (Date.now() < this.until) this.later(ctx);
    else await this.tell();
    return { ...this.said, ms: Math.max(0, this.until - Date.now()) };
  }
}
