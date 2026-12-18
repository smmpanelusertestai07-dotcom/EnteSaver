// The game's server for the Unity client's money tests [sp-e2e]: wa-api exactly as it is
// (../../../server/src/index.js, never changed here) under wrangler dev --local, with its D1 on this
// machine (every migration, then seed.sql) and TranzUPI faked in this file, so a test can buy coins,
// pay or fail the order, withdraw, gift and read the ledger without anything leaving the machine.
// Started by local_money.sh (which also makes the D1 and the two Worker keys a run needs).
//
// THE FAKE GATEWAY. wa-api reaches TranzUPI with fetch (src/pay.js: PAY_BASE + /api/create-order,
// the order's payment page for its QR, /api/check-order-status). Here fetch answers those itself,
// the way the server's own tests fake them (server/test/helpers.mjs fakePay): an order is PENDING
// until a test says otherwise with POST /local/pay. Every other outbound fetch is refused, so the
// local server can never call a live service (no match host is configured either: POST
// /v1/match/ticket answers 503 "match_off" as on a server without one).
//
// THE TEST ROUTE (local runs only; wa-api has no /local path):
//   POST /local/pay {oid, status}: the fake gateway's word on that order from now on, status
//   "SUCCESS" | "FAILURE" | "PENDING" -> 200 {oid, status, amount}; 404 {err: "none"} for an order
//   the gateway never made, 400 {err: "bad"} for anything else. The server credits a SUCCESS the
//   next time it asks (GET /v1/buy/<oid>, the cron), as it does with the real gateway.
import api from '../../../server/src/index.js';

const PAY = 'https://tranzupi.com';
const PAGE_TOKEN = 'LOCAL7';
// the payment page's QR as the server reads it (src/pay.js buy): an empty SVG
const QR_PAGE = '<img id="qr-image" src="data:image/svg+xml;base64,PHN2Zz48L3N2Zz4=" alt=""><script>var ttl = 180;</script>';
const STATUSES = new Set(['SUCCESS', 'FAILURE', 'PENDING']);

const orders = new Map(); // oid -> {amount, status}: the orders the fake gateway made

function fieldsOf(init) {
  const b = init && init.body;
  return new URLSearchParams(typeof b === 'string' || b instanceof URLSearchParams ? String(b) : '');
}

async function fakeFetch(input, init = {}) {
  const u = String(input instanceof Request ? input.url : input);
  const f = fieldsOf(input instanceof Request ? { body: await input.text() } : init);
  if (u === `${PAY}/api/create-order`) {
    const oid = f.get('order_id') || '';
    orders.set(oid, { amount: f.get('amount') || '', status: 'PENDING' });
    return Response.json({ status: true, result: { orderId: oid, payment_url: `${PAY}/pay/${PAGE_TOKEN}` } });
  }
  if (u === `${PAY}/pay/${PAGE_TOKEN}`) return new Response(QR_PAGE, { headers: { 'content-type': 'text/html' } });
  if (u === `${PAY}/api/check-order-status`) {
    const oid = f.get('order_id') || '';
    const o = orders.get(oid);
    if (!o) return Response.json({ status: false, message: 'order not found' });
    return Response.json({ status: 'COMPLETED', result: { orderId: oid, status: o.status, amount: o.amount, utr: `UTR${oid.slice(-6)}` } });
  }
  throw new Error(`local_money: no outbound fetch from a local run (${new URL(u).host})`);
}

globalThis.fetch = fakeFetch;

const answer = (code, body) => Response.json(body, { status: code });

async function pay(req) {
  let b;
  try {
    b = await req.json();
  } catch {
    return answer(400, { err: 'bad' });
  }
  const oid = b && typeof b.oid === 'string' ? b.oid : '';
  const status = b && typeof b.status === 'string' ? b.status : '';
  if (!/^WA[0-9A-F]{24}$/.test(oid) || !STATUSES.has(status)) return answer(400, { err: 'bad' });
  const o = orders.get(oid);
  if (!o) return answer(404, { err: 'none' });
  o.status = status;
  return answer(200, { oid, status, amount: o.amount });
}

export default {
  async fetch(req, env, ctx) {
    const url = new URL(req.url);
    if (url.pathname === '/local/pay' && req.method === 'POST') return pay(req);
    return api.fetch(req, env, ctx);
  },
  async scheduled(controller, env, ctx) {
    return api.scheduled(controller, env, ctx);
  },
};
