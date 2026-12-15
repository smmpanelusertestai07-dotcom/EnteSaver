// Wolf Arena payment webhook: a Cloudflare Worker ("wa-pay"), kept apart from the game API (../src)
// so a game deploy can never break it and the gateway's secret lives only here.
//
// URL: https://wa-pay.wolfarena.workers.dev/ntoaa/api/payment-webhook (also /api/payment-webhook)
//
// TRANZUPI (the gateway in use): every POST on those paths goes on, as it came (body, type,
// headers; a body of at most WEBHOOK_MAX bytes, else 413 and nothing goes on), to the game API (the
// service binding API = wa-api), which owns the orders and the coins:
// its word alone adds nothing there (the order must be ours, its verify_key must match, and
// TranzUPI's check-order-status decides; src/pay.js webhook). TranzUPI does not document its
// webhook's form, so a form, JSON or multipart body all go on (design/MONEY_AUTO.txt D15); wa-api
// logs a call it refuses, and its cron credits a payment whose webhook never came.
//
// THE WEBHOOK TOKEN (optional): the Worker secret TRANZUPI_HOOK_TOKEN, 32 to 128 of A-Z a-z 0-9 _ -,
// set to the same value on wa-pay and on wa-api. Once it is set, the webhook's address is
// <path>/<token> for either path above (TranzUPI's dashboard: this Worker's URL, a "/" and the
// token), and a call there goes on to wa-api on that same path, where wa-api takes it with the same
// token; the plain paths and any other token answer 404, and nothing goes on. A value of another
// form closes every webhook path (404, and one log line an isolate says so, never the value). The
// token is part of an address: no log line here prints a path.
//
// OTHER GATEWAYS (Razorpay, Cashfree: not connected): their calls, known by their signature
// headers, are only recorded in the D1 table pay_events (ids, amount, state), never the payer's
// email, phone, card or UPI id; nothing here adds coins. So is every call while wa-pay has no API
// binding. Signature check: set the Worker secret PAY_WEBHOOK_SECRET (Cloudflare dashboard >
// Workers & Pages > wa-pay > Settings > Variables and Secrets, type Secret) to the webhook secret
// entered in the gateway. From then on only signed calls are taken: Razorpay (X-Razorpay-Signature
// = hex HMAC-SHA256 of the body) and Cashfree (x-webhook-signature = base64 HMAC-SHA256 of
// x-webhook-timestamp + body). Without the secret, a call with their signature headers answers 404
// and nothing is kept; one without them while wa-pay has no API binding is kept marked unverified
// (200 a day).

const PATHS = new Set(["/ntoaa/api/payment-webhook", "/api/payment-webhook"]);
const MAX_BODY = 64 * 1024;
// A TranzUPI call's body at most (it posts a few short fields): wa-api keeps the same limit.
const WEBHOOK_MAX = 8192;
const UNVERIFIED_PER_DAY = 200;
const DAY_MS = 24 * 60 * 60 * 1000;

// A call of another gateway (recorded here) rather than TranzUPI's (sent on to wa-api).
const otherGateway = (request) => request.headers.has("x-razorpay-signature") || request.headers.has("x-webhook-signature");

const TOKEN_RE = /^[A-Za-z0-9_-]{32,128}$/;
const tokenSaid = new WeakSet(); // the bindings (one an isolate) the wrong form was logged for

// TRANZUPI_HOOK_TOKEN: null when it is not set, false when it is set but of the wrong form (logged
// once an isolate, never the value), else the token.
function hookToken(env) {
  const t = env.TRANZUPI_HOOK_TOKEN;
  if (t === undefined || t === null || (typeof t === "string" && t.trim() === "")) return null;
  if (typeof t === "string" && TOKEN_RE.test(t)) return t;
  const seen = env.DB !== null && typeof env.DB === "object" ? env.DB : env;
  if (!tokenSaid.has(seen)) {
    tokenSaid.add(seen);
    console.error("wa-pay: the webhook token has the wrong form (32 to 128 of A-Z a-z 0-9 _ -): every webhook path answers 404");
  }
  return false;
}

// Where TranzUPI's call on `path` goes on to in wa-api, or null when the path takes no webhook call
// now: without the token, either of PATHS (sent on to the first, as before); with it, only
// <PATH>/<token> (sent on to that same path); a token of the wrong form closes them all.
function hookOf(path, env) {
  const token = hookToken(env);
  if (token === null) return PATHS.has(path) ? "/ntoaa/api/payment-webhook" : null;
  if (token === false) return null;
  const cut = path.lastIndexOf("/");
  return cut > 0 && PATHS.has(path.slice(0, cut)) && sameToken(path.slice(cut + 1), token) ? path : null;
}

export default {
  async fetch(request, env) {
    const path = new URL(request.url).pathname.replace(/\/+$/, "") || "/";
    const to = hookOf(path, env);
    if (to !== null) {
      if (request.method === "POST" && env.API && !otherGateway(request)) return forward(request, env, to);
      if (request.method === "POST") return webhook(request, env);
      if (request.method === "GET" || request.method === "HEAD") {
        return json(200, { ok: true, service: "payment-webhook", use: "POST" });
      }
      return json(405, { ok: false, err: "method" });
    }
    if (path === "/") return json(200, { ok: true, service: "wa-pay" });
    return json(404, { ok: false, err: "path" });
  },
};

// A TranzUPI call goes on to wa-api with its method, its headers (its type, a multipart boundary
// too) and the bytes read here: at most WEBHOOK_MAX of them, else 413 and nothing goes on.
async function forward(request, env, path) {
  const bytes = await bodyWithin(request, WEBHOOK_MAX);
  if (bytes === null) return json(413, { ok: false, err: "big" });
  return env.API.fetch(new Request("https://wa-api" + path, { method: "POST", headers: request.headers, body: bytes }));
}

// A body's bytes, at most `max` of them: null when its Content-Length says more or it sends more
// (nothing more is read then).
async function bodyWithin(request, max) {
  const len = request.headers.get("content-length");
  if (len !== null && !(/^\d{1,9}$/.test(len) && Number(len) <= max)) return null;
  if (!request.body) return new Uint8Array(0);
  const reader = request.body.getReader();
  const parts = [];
  let n = 0;
  for (;;) {
    const { done, value } = await reader.read();
    if (done) break;
    n += value.byteLength;
    if (n > max) {
      try {
        await reader.cancel();
      } catch {
        // the body is dropped either way
      }
      return null;
    }
    parts.push(value);
  }
  const out = new Uint8Array(n);
  let at = 0;
  for (const p of parts) {
    out.set(p, at);
    at += p.byteLength;
  }
  return out;
}

async function webhook(request, env) {
  const secret = env.PAY_WEBHOOK_SECRET || "";
  // (another gateway's call is taken only when its signature can be checked)
  if (!secret && otherGateway(request)) return json(404, { ok: false, err: "path" });
  if (Number(request.headers.get("content-length") || 0) > MAX_BODY) return json(413, { ok: false, err: "big" });
  const raw = new Uint8Array(await request.arrayBuffer());
  if (raw.byteLength > MAX_BODY) return json(413, { ok: false, err: "big" });
  const header = (name) => (request.headers.get(name) || "").trim();

  let gateway = "unknown";
  let signed = false;
  if (header("x-razorpay-signature")) {
    gateway = "razorpay";
    if (secret) signed = same(hex(await hmac(secret, raw)), header("x-razorpay-signature").toLowerCase());
  } else if (header("x-webhook-signature")) {
    gateway = "cashfree";
    if (secret) {
      const mac = await hmac(secret, join(utf8(header("x-webhook-timestamp")), raw));
      signed = same(b64(mac), header("x-webhook-signature"));
    }
  }
  if (secret && !signed) return json(401, { ok: false, err: "sig" });

  try {
    const at = Date.now();
    if (!signed) {
      const row = await env.DB.prepare("SELECT COUNT(*) AS n FROM pay_events WHERE verified = 0 AND at > ?")
        .bind(at - DAY_MS)
        .first();
      if (Number(row?.n ?? 0) >= UNVERIFIED_PER_DAY) return json(200, { ok: true });
    }
    let body = null;
    try {
      body = JSON.parse(new TextDecoder().decode(raw));
    } catch {
      body = null;
    }
    const f = fields(gateway, body);
    const bodySha = hex(new Uint8Array(await crypto.subtle.digest("SHA-256", raw)));
    const eventId = clip(header("x-razorpay-event-id")) || bodySha;
    await env.DB.prepare(
      "INSERT OR IGNORE INTO pay_events (at, gateway, verified, event, event_id, pay_id, order_id, amount, " +
        "currency, status, player, body_sha) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)"
    )
      .bind(at, gateway, signed ? 1 : 0, f.event, eventId, f.payId, f.orderId, f.amount, f.currency, f.status, f.player, bodySha)
      .run();
    return json(200, { ok: true });
  } catch {
    return json(500, { ok: false, err: "db" }); // the gateway sends it again later
  }
}

// The few fields worth keeping; personal data (email, phone, card, UPI id) is never read.
function fields(gateway, body) {
  const f = { event: "", payId: "", orderId: "", amount: 0, currency: "", status: "", player: "" };
  if (!body || typeof body !== "object") return f;
  if (gateway === "razorpay") {
    const pay = body.payload?.payment?.entity;
    const order = body.payload?.order?.entity;
    const main = pay || order || {};
    f.event = clip(body.event);
    f.payId = clip(pay?.id);
    f.orderId = clip(pay?.order_id || order?.id);
    f.amount = Number.isSafeInteger(main.amount) && main.amount >= 0 ? main.amount : 0; // paise
    f.currency = clip(main.currency);
    f.status = clip(main.status);
    f.player = playerId(main.notes?.player);
  } else if (gateway === "cashfree") {
    const data = body.data || {};
    f.event = clip(body.type);
    f.payId = clip(data.payment?.cf_payment_id);
    f.orderId = clip(data.order?.order_id);
    const rupees = Number(data.payment?.payment_amount ?? data.order?.order_amount);
    f.amount = Number.isFinite(rupees) && rupees >= 0 && rupees < 1e9 ? Math.round(rupees * 100) : 0;
    f.currency = clip(data.payment?.payment_currency || data.order?.order_currency);
    f.status = clip(data.payment?.payment_status);
    f.player = playerId(data.order?.order_tags?.player);
  } else {
    f.event = clip(body.event || body.type);
  }
  return f;
}

function clip(v) {
  if (typeof v !== "string" && typeof v !== "number") return "";
  return String(v).replace(/[^\x20-\x7e]/g, "").slice(0, 64);
}

function playerId(v) {
  return typeof v === "string" && /^[0-9a-f]{32}$/.test(v) ? v : "";
}

async function hmac(secret, data) {
  const key = await crypto.subtle.importKey("raw", utf8(secret), { name: "HMAC", hash: "SHA-256" }, false, ["sign"]);
  return new Uint8Array(await crypto.subtle.sign("HMAC", key, data));
}

function same(a, b) {
  if (a.length !== b.length) return false;
  let d = 0;
  for (let i = 0; i < a.length; i++) d |= a.charCodeAt(i) ^ b.charCodeAt(i);
  return d === 0;
}

// a === token, in a time that depends only on the token's length
function sameToken(a, token) {
  let d = a.length ^ token.length;
  for (let i = 0; i < token.length; i++) d |= a.charCodeAt(i) ^ token.charCodeAt(i);
  return d === 0;
}

function utf8(s) {
  return new TextEncoder().encode(s);
}

function join(a, b) {
  const out = new Uint8Array(a.length + b.length);
  out.set(a, 0);
  out.set(b, a.length);
  return out;
}

function hex(bytes) {
  return Array.from(bytes, (x) => x.toString(16).padStart(2, "0")).join("");
}

function b64(bytes) {
  return btoa(String.fromCharCode(...bytes));
}

function json(status, obj) {
  return new Response(JSON.stringify(obj), {
    status,
    headers: { "content-type": "application/json; charset=utf-8", "cache-control": "no-store" },
  });
}
