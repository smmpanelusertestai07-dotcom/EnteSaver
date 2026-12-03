// node --disable-warning=ExperimentalWarning --test test/*.test.mjs   (from server/pay)
import test from "node:test";
import assert from "node:assert/strict";
import { createHmac } from "node:crypto";
import { readFileSync } from "node:fs";
import { DatabaseSync } from "node:sqlite";
import worker from "../src/index.js";

const URL_MAIN = "https://wa-pay.example/ntoaa/api/payment-webhook";
const PLAYER = "0123456789abcdef0123456789abcdef";

function d1() {
  const db = new DatabaseSync(":memory:");
  db.exec(readFileSync(new URL("../migrations/0001_pay_events.sql", import.meta.url), "utf8"));
  return {
    rows: () => db.prepare("SELECT * FROM pay_events ORDER BY id").all(),
    prepare(sql) {
      const st = db.prepare(sql);
      const make = (args) => ({
        bind: (...a) => make(a),
        first: async () => st.get(...args) ?? null,
        run: async () => ({ meta: { changes: Number(st.run(...args).changes) } }),
      });
      return make([]);
    },
  };
}

function post(body, headers = {}, url = URL_MAIN) {
  return new Request(url, { method: "POST", body, headers: { "content-type": "application/json", ...headers } });
}

const razorpayBody = JSON.stringify({
  entity: "event",
  event: "payment.captured",
  payload: {
    payment: {
      entity: {
        id: "pay_TEST123",
        order_id: "order_TEST9",
        amount: 50000,
        currency: "INR",
        status: "captured",
        email: "someone@example.com",
        contact: "+919999999999",
        vpa: "someone@upi",
        notes: { player: PLAYER },
      },
    },
  },
});

test("GET shows the webhook is live; other paths 404", async () => {
  const env = { DB: d1() };
  for (const p of ["/ntoaa/api/payment-webhook", "/ntoaa/api/payment-webhook/", "/api/payment-webhook"]) {
    const r = await worker.fetch(new Request("https://wa-pay.example" + p), env);
    assert.equal(r.status, 200);
    assert.deepEqual(await r.json(), { ok: true, service: "payment-webhook", use: "POST" });
  }
  assert.equal((await worker.fetch(new Request("https://wa-pay.example/other"), env)).status, 404);
  const put = await worker.fetch(new Request(URL_MAIN, { method: "PUT", body: "x" }), env);
  assert.equal(put.status, 405);
});

test("without a secret: a call is kept, marked unverified", async () => {
  const env = { DB: d1() };
  const r = await worker.fetch(post(JSON.stringify({ event: "ping" })), env);
  assert.equal(r.status, 200);
  const rows = env.DB.rows();
  assert.equal(rows.length, 1);
  assert.equal(rows[0].verified, 0);
  assert.equal(rows[0].gateway, "unknown");
  assert.equal(rows[0].event, "ping");
  assert.equal(rows[0].handled, 0);
});

test("Razorpay: a signed call is verified, read, kept once; no personal data kept", async () => {
  const env = { DB: d1(), PAY_WEBHOOK_SECRET: "test-secret" };
  const sig = createHmac("sha256", "test-secret").update(razorpayBody).digest("hex");
  const headers = { "x-razorpay-signature": sig, "x-razorpay-event-id": "evt_1" };
  assert.equal((await worker.fetch(post(razorpayBody, headers), env)).status, 200);
  assert.equal((await worker.fetch(post(razorpayBody, headers), env)).status, 200); // the gateway's retry
  const rows = env.DB.rows();
  assert.equal(rows.length, 1);
  const row = rows[0];
  assert.equal(row.verified, 1);
  assert.equal(row.gateway, "razorpay");
  assert.equal(row.event, "payment.captured");
  assert.equal(row.event_id, "evt_1");
  assert.equal(row.pay_id, "pay_TEST123");
  assert.equal(row.order_id, "order_TEST9");
  assert.equal(row.amount, 50000);
  assert.equal(row.currency, "INR");
  assert.equal(row.status, "captured");
  assert.equal(row.player, PLAYER);
  const all = JSON.stringify(row);
  for (const secretish of ["someone@example.com", "9999999999", "someone@upi"]) assert.ok(!all.includes(secretish));
});

test("Razorpay: a wrong signature is refused and nothing is kept", async () => {
  const env = { DB: d1(), PAY_WEBHOOK_SECRET: "test-secret" };
  const sig = createHmac("sha256", "other-secret").update(razorpayBody).digest("hex");
  const r = await worker.fetch(post(razorpayBody, { "x-razorpay-signature": sig }), env);
  assert.equal(r.status, 401);
  assert.equal(env.DB.rows().length, 0);
});

test("with a secret: an unsigned call is refused", async () => {
  const env = { DB: d1(), PAY_WEBHOOK_SECRET: "test-secret" };
  assert.equal((await worker.fetch(post(razorpayBody), env)).status, 401);
  assert.equal(env.DB.rows().length, 0);
});

test("Cashfree: timestamp + body signature, amount in rupees kept in paise", async () => {
  const env = { DB: d1(), PAY_WEBHOOK_SECRET: "cf-secret" };
  const body = JSON.stringify({
    type: "PAYMENT_SUCCESS_WEBHOOK",
    data: {
      order: { order_id: "wa_order_1", order_amount: 100.5, order_currency: "INR", order_tags: { player: PLAYER } },
      payment: { cf_payment_id: 5114910000001, payment_status: "SUCCESS", payment_amount: 100.5, payment_currency: "INR" },
      customer_details: { customer_email: "someone@example.com", customer_phone: "9999999999" },
    },
  });
  const ts = "1764700000000";
  const sig = createHmac("sha256", "cf-secret").update(ts + body).digest("base64");
  const r = await worker.fetch(post(body, { "x-webhook-signature": sig, "x-webhook-timestamp": ts }), env);
  assert.equal(r.status, 200);
  const [row] = env.DB.rows();
  assert.equal(row.verified, 1);
  assert.equal(row.gateway, "cashfree");
  assert.equal(row.amount, 10050);
  assert.equal(row.pay_id, "5114910000001");
  assert.equal(row.order_id, "wa_order_1");
  assert.equal(row.status, "SUCCESS");
  assert.equal(row.player, PLAYER);
  assert.ok(!JSON.stringify(row).includes("someone@example.com"));
  const bad = createHmac("sha256", "cf-secret").update("1" + body).digest("base64");
  assert.equal((await worker.fetch(post(body, { "x-webhook-signature": bad, "x-webhook-timestamp": ts }), env)).status, 401);
});

test("an unverified copy never blocks the signed event with the same id", async () => {
  const db = d1();
  await worker.fetch(post(razorpayBody, { "x-razorpay-signature": "forged", "x-razorpay-event-id": "evt_9" }), { DB: db });
  const sig = createHmac("sha256", "s").update(razorpayBody).digest("hex");
  const r = await worker.fetch(post(razorpayBody, { "x-razorpay-signature": sig, "x-razorpay-event-id": "evt_9" }), {
    DB: db,
    PAY_WEBHOOK_SECRET: "s",
  });
  assert.equal(r.status, 200);
  assert.deepEqual(db.rows().map((x) => x.verified), [0, 1]);
});

test("too big a body is refused; unverified calls stop being kept after 200 a day", async () => {
  const env = { DB: d1() };
  assert.equal((await worker.fetch(post("x".repeat(70000)), env)).status, 413);
  for (let i = 0; i < 205; i++) assert.equal((await worker.fetch(post(JSON.stringify({ event: "e" + i })), env)).status, 200);
  assert.equal(env.DB.rows().length, 200);
});
