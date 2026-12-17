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

test("without PAY_WEBHOOK_SECRET another gateway's call is 404 and not stored", async () => {
  const API = fakeApi();
  const cashfree = JSON.stringify({ type: "PAYMENT_SUCCESS_WEBHOOK", data: { order: { order_id: "wa_order_3", order_tags: { player: PLAYER } } } });
  const calls = [
    () => post(razorpayBody, { "x-razorpay-signature": createHmac("sha256", "any").update(razorpayBody).digest("hex"), "x-razorpay-event-id": "evt_3" }),
    () => post(razorpayBody, { "x-razorpay-signature": "" }),
    () => post(cashfree, { "x-webhook-signature": createHmac("sha256", "any").update("1" + cashfree).digest("base64"), "x-webhook-timestamp": "1" }),
  ];
  for (const env of [{ DB: d1() }, { DB: d1(), API }]) {
    for (const call of calls) {
      const r = await worker.fetch(call(), env);
      assert.deepEqual([r.status, await r.json()], [404, { ok: false, err: "path" }]);
    }
    assert.equal(env.DB.rows().length, 0, "nothing kept");
  }
  assert.equal(API.seen.length, 0, "nor sent on");
  // a call without their headers, while wa-pay has no API binding, is still kept marked unverified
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
  // (a forged copy is not kept any more without the secret; one an older wa-pay kept stays)
  const forged = await worker.fetch(post(razorpayBody, { "x-razorpay-signature": "forged", "x-razorpay-event-id": "evt_9" }), { DB: db });
  assert.equal(forged.status, 404);
  assert.equal(db.rows().length, 0);
  await db
    .prepare("INSERT INTO pay_events (at, gateway, verified, event, event_id, body_sha) VALUES (1, 'razorpay', 0, 'payment.captured', 'evt_9', 'x')")
    .run();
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

// TranzUPI (the gateway in use) does not document its webhook's form: whatever it posts goes on to
// wa-api (the API binding) as it came; Razorpay and Cashfree calls (their signature headers) are
// still only recorded here (design/MONEY_AUTO.txt D15).
function fakeApi(answer = () => new Response("OK", { status: 200 })) {
  const seen = [];
  return {
    seen,
    async fetch(req) {
      const bytes = new Uint8Array(await req.arrayBuffer());
      seen.push({ url: req.url, method: req.method, type: req.headers.get("content-type") || "", body: new TextDecoder().decode(bytes), bytes });
      return answer(req);
    },
  };
}

test("TranzUPI: a form, JSON or multipart POST goes on to wa-api as it came, and wa-api's answer comes back", async () => {
  const API = fakeApi();
  const env = { DB: d1(), API };
  const form = "order_id=WA0123456789ABCDEF01234567&status=SUCCESS&verify_key=k";
  const asJson = JSON.stringify({ order_id: "WA0123456789ABCDEF01234567", status: "SUCCESS", verify_key: "k" });
  const parts = new FormData();
  parts.append("order_id", "WA0123456789ABCDEF01234567");
  parts.append("verify_key", "k");
  const multi = new Request(URL_MAIN, { method: "POST", body: parts });
  const multiType = multi.headers.get("content-type");
  const multiBody = await multi.clone().text();
  const calls = [
    post(form, { "content-type": "application/x-www-form-urlencoded" }),
    post(asJson),
    multi,
    post(asJson, {}, "https://wa-pay.example/api/payment-webhook/"),
    new Request(URL_MAIN, { method: "POST", body: form }), // (no type at all)
  ];
  for (const r of calls) assert.equal((await worker.fetch(r, env)).status, 200);
  assert.deepEqual(
    API.seen.map((s) => [s.url, s.method, s.body]),
    [
      ["https://wa-api/ntoaa/api/payment-webhook", "POST", form],
      ["https://wa-api/ntoaa/api/payment-webhook", "POST", asJson],
      ["https://wa-api/ntoaa/api/payment-webhook", "POST", multiBody],
      ["https://wa-api/ntoaa/api/payment-webhook", "POST", asJson],
      ["https://wa-api/ntoaa/api/payment-webhook", "POST", form],
    ],
  );
  assert.deepEqual(API.seen.slice(0, 3).map((s) => s.type), ["application/x-www-form-urlencoded", "application/json", multiType], "the type kept");
  assert.equal(env.DB.rows().length, 0, "nothing recorded here");
  // wa-api's answer is TranzUPI's: 503 (not confirmed yet) makes it send the webhook again
  const later = { DB: d1(), API: fakeApi(() => new Response("not confirmed yet", { status: 503 })) };
  const r = await worker.fetch(post(asJson), later);
  assert.deepEqual([r.status, await r.text()], [503, "not confirmed yet"]);
  // a GET only says the address is live; nothing goes on
  assert.equal((await worker.fetch(new Request(URL_MAIN), env)).status, 200);
  assert.equal(API.seen.length, 5);
});

test("Razorpay and Cashfree calls are recorded here, never sent on to wa-api", async () => {
  const API = fakeApi();
  const env = { DB: d1(), API, PAY_WEBHOOK_SECRET: "test-secret" };
  const sig = createHmac("sha256", "test-secret").update(razorpayBody).digest("hex");
  assert.equal((await worker.fetch(post(razorpayBody, { "x-razorpay-signature": sig, "x-razorpay-event-id": "evt_2" }), env)).status, 200);
  const body = JSON.stringify({ type: "PAYMENT_SUCCESS_WEBHOOK", data: { order: { order_id: "wa_order_2" } } });
  const ts = "1764700000000";
  const cf = createHmac("sha256", "test-secret").update(ts + body).digest("base64");
  assert.equal((await worker.fetch(post(body, { "x-webhook-signature": cf, "x-webhook-timestamp": ts }), env)).status, 200);
  assert.deepEqual(env.DB.rows().map((x) => [x.gateway, x.verified]), [["razorpay", 1], ["cashfree", 1]]);
  assert.equal(API.seen.length, 0);
});

// ---- the size of a TranzUPI call

const WEBHOOK_MAX = 8192;

test("a TranzUPI call over 8192 bytes is 413 and not forwarded", async () => {
  const API = fakeApi();
  const env = { DB: d1(), API };
  const big = "order_id=WA0123456789ABCDEF01234567&verify_key=k&pad=" + "x".repeat(WEBHOOK_MAX);
  // too big by its Content-Length, or by what it sends (no length given)
  for (const r of [post(big, { "content-type": "application/x-www-form-urlencoded", "content-length": String(big.length) }), post(big)]) {
    const res = await worker.fetch(r, env);
    assert.equal(res.status, 413);
    assert.deepEqual(await res.json(), { ok: false, err: "big" });
  }
  assert.equal(API.seen.length, 0, "nothing went on");
  assert.equal(env.DB.rows().length, 0, "nothing recorded here");
});

test("a TranzUPI call is forwarded with the same bytes", async () => {
  const API = fakeApi();
  const env = { DB: d1(), API };
  // any bytes (not UTF-8 text either), up to exactly the limit
  const odd = Uint8Array.from({ length: 300 }, (_, i) => (i * 37 + 11) % 256);
  const full = new TextEncoder().encode("order_id=WA0123456789ABCDEF01234567&pad=" + "y".repeat(WEBHOOK_MAX - 40));
  assert.equal(full.length, WEBHOOK_MAX);
  for (const body of [odd, full]) {
    const res = await worker.fetch(new Request(URL_MAIN, { method: "POST", body, headers: { "content-type": "application/octet-stream", "x-other": "1" } }), env);
    assert.equal(res.status, 200);
  }
  assert.deepEqual(API.seen.map((s) => [s.method, s.type]), [["POST", "application/octet-stream"], ["POST", "application/octet-stream"]]);
  assert.deepEqual(API.seen[0].bytes, odd);
  assert.deepEqual(API.seen[1].bytes, full);
});

test("a multipart call is forwarded with its content-type and boundary", async () => {
  const seen = [];
  const API = {
    async fetch(req) {
      const type = req.headers.get("content-type");
      const bytes = new Uint8Array(await req.clone().arrayBuffer());
      seen.push({ type, bytes, fields: Object.fromEntries(await req.formData()) });
      return new Response("OK");
    },
  };
  const parts = new FormData();
  parts.append("order_id", "WA0123456789ABCDEF01234567");
  parts.append("verify_key", "k");
  const call = new Request(URL_MAIN, { method: "POST", body: parts });
  const type = call.headers.get("content-type");
  assert.match(type, /^multipart\/form-data; boundary=/);
  const bytes = new Uint8Array(await call.clone().arrayBuffer());
  assert.equal((await worker.fetch(call, { DB: d1(), API })).status, 200);
  assert.equal(seen.length, 1);
  assert.equal(seen[0].type, type, "the same type and boundary");
  assert.deepEqual(seen[0].bytes, bytes);
  assert.deepEqual(seen[0].fields, { order_id: "WA0123456789ABCDEF01234567", verify_key: "k" }, "wa-api reads the same fields");
});

// ---- the webhook token (TRANZUPI_HOOK_TOKEN, the same value on wa-api)

const TOKEN = "Tk_" + "a1B2-c3D4".repeat(5); // 48 of A-Z a-z 0-9 _ -
const FORM_TYPE = { "content-type": "application/x-www-form-urlencoded" };
const FORM_BODY = "order_id=WA0123456789ABCDEF01234567&status=SUCCESS&verify_key=k";
const at = (path) => "https://wa-pay.example" + path;

test("with TRANZUPI_HOOK_TOKEN only the token path is forwarded, on the same path", async () => {
  const API = fakeApi();
  const env = { DB: d1(), API, TRANZUPI_HOOK_TOKEN: TOKEN };
  for (const p of [`/ntoaa/api/payment-webhook/${TOKEN}`, `/api/payment-webhook/${TOKEN}/`]) {
    assert.equal((await worker.fetch(post(FORM_BODY, FORM_TYPE, at(p)), env)).status, 200, p);
  }
  assert.deepEqual(
    API.seen.map((s) => [s.url, s.method, s.type, s.body]),
    [
      [`https://wa-api/ntoaa/api/payment-webhook/${TOKEN}`, "POST", FORM_TYPE["content-type"], FORM_BODY],
      [`https://wa-api/api/payment-webhook/${TOKEN}`, "POST", FORM_TYPE["content-type"], FORM_BODY],
    ],
  );
  // a GET there says the address is live; nothing goes on
  const r = await worker.fetch(new Request(at(`/ntoaa/api/payment-webhook/${TOKEN}`)), env);
  assert.deepEqual([r.status, await r.json()], [200, { ok: true, service: "payment-webhook", use: "POST" }]);
  assert.equal(API.seen.length, 2);
  assert.equal(env.DB.rows().length, 0);
});

test("no token or a wrong token is 404, nothing forwarded", async (t) => {
  const err = t.mock.method(console, "error", () => {});
  const API = fakeApi();
  const env = { DB: d1(), API, TRANZUPI_HOOK_TOKEN: TOKEN };
  const off = TOKEN.slice(0, -1) + (TOKEN.at(-1) === "a" ? "b" : "a"); // the same length, one character off
  const paths = [
    "/ntoaa/api/payment-webhook",
    "/api/payment-webhook/",
    `/ntoaa/api/payment-webhook/${off}`,
    `/api/payment-webhook/${TOKEN.slice(0, -1)}`,
    `/api/payment-webhook/${TOKEN}x`,
    `/ntoaa/api/payment-webhook/${TOKEN}/more`,
    `/ntoaa/api/payment-webhook/${TOKEN.toLowerCase()}`,
    `/${TOKEN}`,
    `/ntoaa/api/${TOKEN}`,
  ];
  for (const p of paths) {
    for (const r of [post(FORM_BODY, FORM_TYPE, at(p)), new Request(at(p))]) {
      const res = await worker.fetch(r, env);
      assert.deepEqual([res.status, await res.json()], [404, { ok: false, err: "path" }], `${r.method} ${p}`);
    }
  }
  assert.equal(API.seen.length, 0, "nothing went on");
  assert.equal(env.DB.rows().length, 0, "nothing recorded");
  assert.equal(err.mock.calls.length, 0, "no log line");
});

test("without the token the plain paths work as today", async () => {
  for (const token of [undefined, "", "  "]) {
    const API = fakeApi();
    const env = { DB: d1(), API, ...(token === undefined ? {} : { TRANZUPI_HOOK_TOKEN: token }) };
    for (const p of ["/ntoaa/api/payment-webhook", "/api/payment-webhook/"]) {
      assert.equal((await worker.fetch(post(FORM_BODY, FORM_TYPE, at(p)), env)).status, 200, p);
    }
    assert.deepEqual(API.seen.map((s) => s.url), ["https://wa-api/ntoaa/api/payment-webhook", "https://wa-api/ntoaa/api/payment-webhook"]);
    const r = await worker.fetch(post(FORM_BODY, FORM_TYPE, at(`/ntoaa/api/payment-webhook/${TOKEN}`)), env);
    assert.equal(r.status, 404, "a token path is no address without the token");
    assert.equal(API.seen.length, 2);
  }
});

test("a token of the wrong form closes the paths", async (t) => {
  const err = t.mock.method(console, "error", () => {});
  const wrong = ["short-token", TOKEN.slice(0, 31), TOKEN + "!", "x".repeat(129), ` ${TOKEN}`, TOKEN.replace("-", ".")];
  for (const [i, token] of wrong.entries()) {
    const API = fakeApi();
    const env = { DB: d1(), API, TRANZUPI_HOOK_TOKEN: token };
    for (const p of ["/ntoaa/api/payment-webhook", "/api/payment-webhook", `/ntoaa/api/payment-webhook/${encodeURIComponent(token)}`]) {
      for (const r of [post(FORM_BODY, FORM_TYPE, at(p)), new Request(at(p))]) {
        const res = await worker.fetch(r, env);
        assert.deepEqual([res.status, await res.json()], [404, { ok: false, err: "path" }], `${JSON.stringify(token)} ${r.method} ${p}`);
      }
    }
    assert.equal((await worker.fetch(new Request(at("/")), env)).status, 200, "the Worker itself answers");
    assert.equal(API.seen.length, 0, "nothing went on");
    assert.equal(err.mock.calls.length, i + 1, "one log line for each isolate (binding)");
    const line = err.mock.calls[i].arguments.join(" ");
    assert.match(line, /webhook token has the wrong form/);
    assert.ok(!line.includes(token.trim()) && !line.includes("/api/"), "never the value or a path");
  }
});
