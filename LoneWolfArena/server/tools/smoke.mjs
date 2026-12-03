#!/usr/bin/env node
// Wolf Arena server smoke test:  node tools/smoke.mjs [base_url]
// (default https://wa-api.wolfarena.workers.dev; a local `wrangler dev`: http://127.0.0.1:8787)
//
// Makes two brand-new test accounts (fresh RSA-2048 keys, kept only in memory: they touch no real
// player) and plays one PAID CUSTOM challenge through the live API the way two phones would:
// status, hello x2, create (fee 10), invite + the other lobby sees it, join, start (A team 0,
// B team 1), beats, both report team 0 -> A takes the pot. Then a second challenge is joined,
// left, joined again and cancelled: everybody refunded. Prints PASS / FAIL per step and the final
// balances; exits 1 when a step failed. Needs the Worker in test mode (start coins). Each run makes
// two accounts, and one IP may make NEW_ACCOUNTS_PER_IP (20) a day.
import { createHash, generateKeyPairSync, sign } from 'node:crypto';

const BASE = (process.argv[2] || 'https://wa-api.wolfarena.workers.dev').replace(/\/+$/, '');
const sha256 = (s) => createHash('sha256').update(s).digest('hex');

let failures = 0;
function step(name, ok, detail = '') {
  console.log(`${ok ? 'PASS' : 'FAIL'}  ${name}${detail ? `  (${detail})` : ''}`);
  if (!ok) failures++;
  return ok;
}
const show = (r) => (r.ok ? '' : `HTTP ${r.status} ${r.err || ''}`.trim());

// One test player, signing like the game (RSASSA-PKCS1-v1_5 / SHA-256 over the signed text).
class Phone {
  constructor(name) {
    const k = generateKeyPairSync('rsa', {
      modulusLength: 2048,
      publicKeyEncoding: { type: 'spki', format: 'pem' },
      privateKeyEncoding: { type: 'pkcs8', format: 'pem' },
    });
    this.name = name;
    this.pk = k.publicKey;
    this.sk = k.privateKey;
    this.id = sha256(this.pk).slice(0, 32);
    this.last = 0;
  }

  async send(method, path, body) {
    const text = body === undefined ? '' : JSON.stringify(body);
    const ts = Math.max(Date.now(), this.last + 1);
    this.last = ts;
    const signed = `WA1\n${method}\n${path}\n${ts}\n${sha256(method === 'GET' ? '' : text)}`;
    const headers = {
      'x-wa-id': this.id,
      'x-wa-ts': String(ts),
      'x-wa-sig': sign('sha256', Buffer.from(signed, 'utf8'), this.sk).toString('base64'),
    };
    if (method !== 'GET') headers['content-type'] = 'application/json';
    try {
      const res = await fetch(BASE + path, { method, headers, body: method === 'GET' ? undefined : text, signal: AbortSignal.timeout(15000) });
      const json = await res.json().catch(() => ({ ok: false, err: 'not json' }));
      return { status: res.status, ...json };
    } catch (e) {
      return { status: 0, ok: false, err: `no answer: ${e.message}` };
    }
  }

  // like the client: 409 "ts" -> once more with max(now, last + 1); 401 "hello" -> hello, once more
  async call(method, path, body) {
    let r = await this.send(method, path, body);
    if (r.status === 409 && r.err === 'ts') {
      this.last = Math.max(this.last, Number(r.last) || 0);
      r = await this.send(method, path, body);
    } else if (r.status === 401 && r.err === 'hello' && path !== '/v1/hello') {
      await this.hello();
      r = await this.send(method, path, body);
    }
    return r;
  }

  hello() {
    return this.call('POST', '/v1/hello', { pk: this.pk, name: this.name, ver: 'smoke' });
  }
}

async function main() {
  console.log(`Wolf Arena server smoke test against ${BASE}`);
  const st = await fetch(`${BASE}/v1/status`, { signal: AbortSignal.timeout(15000) })
    .then(async (r) => ({ status: r.status, ...(await r.json()) }))
    .catch((e) => ({ status: 0, ok: false, err: e.message }));
  if (!step('status', st.ok && st.v === 1 && Array.isArray(st.fees) && st.fees.includes(10), st.ok ? `v${st.v}, test_mode ${st.test_mode}` : show(st))) return;
  if (!step('test mode is on (test accounts get start coins)', st.test_mode === true, st.test_mode ? '' : 'TEST_MODE is not "true": the challenge steps cannot pay a fee')) return;

  const A = new Phone('SMOKE A');
  const B = new Phone('SMOKE B');
  console.log(`      test accounts: A ${A.id}  B ${B.id}`);
  const ha = await A.hello();
  const hb = await B.hello();
  const limited = [ha, hb].some((r) => r.err === 'accounts') ? 'this IP made its new accounts for today (429 accounts)' : '';
  step('hello A (new account, recovery code)', ha.ok && ha.fresh === true && /^[A-Z]{4}-[A-Z]{4}-[A-Z]{4}$/.test(ha.recovery || ''), limited || show(ha));
  step('hello B (new account, recovery code)', hb.ok && hb.fresh === true && /^[A-Z]{4}-[A-Z]{4}-[A-Z]{4}$/.test(hb.recovery || ''), limited || show(hb));
  if (!ha.ok || !hb.ok) return;
  const a0 = ha.coins;
  const b0 = hb.coins;
  step('start coins', a0 >= 20 && b0 >= 20, `A ${a0}, B ${b0}`);
  const again = await A.hello();
  step('hello again (not fresh, no code)', again.ok && again.fresh === false && again.recovery === '', show(again));

  // ---- 1: a paid 1 v 1 that A wins -------------------------------------------------------------
  const code = String(100000 + Math.floor(Math.random() * 900000));
  const c = await A.call('POST', '/v1/t/create', { code, name: 'SMOKE TEST', size: 1, fee: 10, rules: '', public: true, pw: false });
  if (!step('A creates a challenge (fee 10)', c.ok && /^[0-9a-f]{16}$/.test(c.tid || '') && c.coins === a0 - 10, c.ok ? `tid ${c.tid}, A ${c.coins}` : show(c))) return;
  const tid = c.tid;
  const inv = await A.call('POST', `/v1/t/${tid}/invite`, {});
  step('A invites everybody', inv.ok, show(inv));
  const lb = await B.call('GET', '/v1/lobby?since=0');
  step('B\'s lobby shows the invite', lb.ok && (lb.invites || []).some((x) => x.tid === tid && x.fee === 10 && x.host === A.id), show(lb));
  const open = await B.call('GET', '/v1/t/open');
  step('the open list has it', open.ok && (open.list || []).some((x) => x.tid === tid && x.code === code), show(open));
  const j = await B.call('POST', `/v1/t/${tid}/join`, {});
  step('B joins (pays 10)', j.ok && j.coins === b0 - 10, j.ok ? `B ${j.coins}` : show(j));
  const s = await A.call('POST', `/v1/t/${tid}/start`, { roster: [{ id: A.id, team: 0 }, { id: B.id, team: 1 }] });
  if (!step('A starts (A team 0, B team 1)', s.ok && s.pot === 20, s.ok ? `pot ${s.pot}` : show(s))) return;
  const ba = await A.call('POST', `/v1/t/${tid}/beat`, {});
  const bb = await B.call('POST', `/v1/t/${tid}/beat`, {});
  step('beats', ba.ok && bb.ok && ba.state === 'started' && bb.state === 'started', show(ba.ok ? bb : ba));
  const ra = await A.call('POST', `/v1/t/${tid}/result`, { win_team: 0 });
  step('A reports team 0 won', ra.ok && ra.settled === false, ra.ok ? 'waiting for B' : show(ra));
  const rb = await B.call('POST', `/v1/t/${tid}/result`, { win_team: 0 });
  step(
    'B reports team 0 won: settled, A takes the pot',
    rb.ok && rb.settled === true && rb.outcome?.win_team === 0 && rb.outcome?.prize_each === 20 && rb.outcome?.winners?.[0] === A.id,
    rb.ok ? JSON.stringify(rb.outcome) : show(rb),
  );
  const page = await A.call('GET', `/v1/t/${tid}`);
  step('the challenge page: done, A won 20', page.ok && page.t?.state === 'done' && page.me?.st === 'won' && page.me?.prize === 20, show(page));
  const meA = await A.call('GET', '/v1/me');
  const meB = await B.call('GET', '/v1/me');
  step('balances after the win', meA.coins === a0 + 10 && meB.coins === b0 - 10, `A ${meA.coins} (${a0} + 10), B ${meB.coins} (${b0} - 10)`);
  const late = await B.call('POST', `/v1/t/${tid}/result`, { win_team: 1 });
  step('a late report changes nothing', late.ok && late.settled === true && late.coins === b0 - 10, show(late));

  // ---- 2: a challenge that is cancelled: everybody's fee back ----------------------------------
  const c2 = await B.call('POST', '/v1/t/create', { code: String(100000 + Math.floor(Math.random() * 900000)), name: 'SMOKE REFUND', size: 1, fee: 5 });
  step('B creates a second challenge (fee 5)', c2.ok && c2.coins === b0 - 15, c2.ok ? `tid ${c2.tid}` : show(c2));
  if (c2.ok) {
    const t2 = c2.tid;
    const j2 = await A.call('POST', `/v1/t/${t2}/join`, {});
    step('A joins it', j2.ok && j2.coins === a0 + 5, show(j2));
    const l2 = await A.call('POST', `/v1/t/${t2}/leave`, {});
    step('A leaves: its fee comes back', l2.ok && l2.coins === a0 + 10, show(l2));
    const j3 = await A.call('POST', `/v1/t/${t2}/join`, {});
    step('A joins again', j3.ok && j3.coins === a0 + 5, show(j3));
    const x = await B.call('POST', `/v1/t/${t2}/cancel`, {});
    step('B cancels: refunded', x.ok && x.coins === b0 - 10, show(x));
    const p2 = await A.call('GET', `/v1/t/${t2}`);
    step('the challenge is refunded, A refunded', p2.ok && p2.t?.state === 'refunded' && p2.me?.st === 'refunded', show(p2));
  }
  const endA = await A.call('GET', '/v1/me');
  const endB = await B.call('GET', '/v1/me');
  step('final balances', endA.coins === a0 + 10 && endB.coins === b0 - 10, `A ${endA.coins}, B ${endB.coins}`);
  step('ledgers', (endA.ledger || []).length > 0 && (endB.ledger || []).length > 0,
    `A: ${(endA.ledger || []).map((l) => `${l.kind} ${l.d > 0 ? '+' : ''}${l.d}`).reverse().join(', ')} | B: ${(endB.ledger || []).map((l) => `${l.kind} ${l.d > 0 ? '+' : ''}${l.d}`).reverse().join(', ')}`);
  const buy = await A.call('POST', '/v1/buy', { pack: 100 });
  step('buy: 501 soon', buy.status === 501 && buy.err === 'soon', show(buy));
}

await main();
console.log(failures ? `\n${failures} step(s) FAILED` : '\nALL STEPS PASSED');
process.exit(failures ? 1 : 0);
