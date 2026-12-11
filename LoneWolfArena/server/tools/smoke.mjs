#!/usr/bin/env node
// Wolf Arena server smoke test:
//   node tools/smoke.mjs http://127.0.0.1:8787            a local `wrangler dev` (npx wrangler dev --local)
//   node tools/smoke.mjs https://<the API's address> --live   the deployed Worker
//   ... --relay ws://127.0.0.1:8788/mqtt                   also the relay (wss://<its address>/mqtt)
//
// Makes two brand-new test accounts (fresh RSA-2048 keys, kept only in memory: they touch no real
// player) and walks the API the way two phones would: status (the runtime settings), hello x2 (the
// welcome bonus), a gift and the same gift again (moved once), a challenge joined, left, joined
// again and cancelled (every fee back), a PAID CUSTOM 1 v 1 that A wins (the fee from DEPOSIT, the
// prize to WINNING), the withdrawal checks (a player who bought nothing: 402 "buy" while the
// setting withdraw_min_bought is on), restore save / find / forget, both players' coin
// history, a buy of a pack that does not exist. With --relay, the same two accounts then sign in to
// the relay: login, the subscription rules, a retained card, a message from B to A, a card B may
// not write, and a password signed by the wrong key. Prints PASS / FAIL / SKIP per step and the
// final balances; exits 1 when a step failed.
//
// What a run leaves on the server: two accounts (they count against max_accounts and against the
// IP's NEW_ACCOUNTS_PER_IP for the day, and each got the welcome bonus), one challenge played and
// one cancelled. Coins move only between its own two accounts. It makes no withdrawal request (it
// stops before one could succeed), no payment order and keeps no restore blob; on the relay it
// subscribes to nothing but its own two accounts' topics and deletes its card again. A server
// address that is not this machine needs --live, so that the deployed game is never used by mistake.
import { createHash, generateKeyPairSync, randomBytes, sign } from 'node:crypto';

const LOCAL = new Set(['127.0.0.1', 'localhost', '[::1]', '0.0.0.0']);

function usage(why) {
  console.log(
    `${why}\n\nusage: node tools/smoke.mjs <API address> [--live] [--relay <relay address>]\n` +
      '  e.g. node tools/smoke.mjs http://127.0.0.1:8787 --relay ws://127.0.0.1:8788/mqtt  (wrangler dev)\n' +
      '  An address that is not this machine also needs --live: a run makes two accounts there.',
  );
  process.exit(2);
}

const args = process.argv.slice(2);
let live = false;
let BASE = '';
let RELAY = '';
for (let i = 0; i < args.length; i++) {
  if (args[i] === '--live') live = true;
  else if (args[i] === '--relay') RELAY = args[++i] || usage('--relay needs the relay\'s address');
  else if (!BASE && !args[i].startsWith('--')) BASE = args[i].replace(/\/+$/, '');
  else usage(`what is ${args[i]}?`);
}
for (const [what, url, schemes] of [
  ['API', BASE, ['http:', 'https:']],
  ['relay', RELAY, ['ws:', 'wss:']],
]) {
  if (what === 'relay' && !url) continue;
  let u = null;
  try {
    u = new URL(url);
  } catch {
    usage(url ? `not an address: ${url}` : 'which server? (there is no default)');
  }
  if (!schemes.includes(u.protocol)) usage(`the ${what}'s address starts with ${schemes.join(' or ')}`);
  if (!LOCAL.has(u.hostname) && !live) usage(`${u.hostname} is not this machine: add --live to run against it (it makes two accounts there).`);
}

const sha256 = (s) => createHash('sha256').update(s).digest('hex');

let failures = 0;
function step(name, ok, detail = '') {
  console.log(`${ok ? 'PASS' : 'FAIL'}  ${name}${detail ? `  (${detail})` : ''}`);
  if (!ok) failures++;
  return ok;
}
const skip = (name, why) => console.log(`SKIP  ${name}  (${why})`);
const show = (r) => (r.ok ? '' : `HTTP ${r.status} ${r.err || ''}${r.msg ? ` "${r.msg}"` : ''}`.trim());
const wallet = (r) => `${r.coins} coins, ${r.win_coins} winning`;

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

  async send(method, path, body, signed = true) {
    const text = body === undefined ? '' : JSON.stringify(body);
    const headers = {};
    if (signed) {
      const ts = Math.max(Date.now(), this.last + 1);
      this.last = ts;
      const t = `WA1\n${method}\n${path}\n${ts}\n${sha256(method === 'GET' ? '' : text)}`;
      headers['x-wa-id'] = this.id;
      headers['x-wa-ts'] = String(ts);
      headers['x-wa-sig'] = sign('sha256', Buffer.from(t, 'utf8'), this.sk).toString('base64');
    }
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

  me() {
    return this.call('GET', '/v1/me');
  }
}

const roomCode = () => String(100000 + Math.floor(Math.random() * 900000));
const opToken = () => randomBytes(16).toString('hex');

async function main() {
  console.log(`Wolf Arena server smoke test against ${BASE}`);
  const st = await fetch(`${BASE}/v1/status`, { signal: AbortSignal.timeout(15000) })
    .then(async (r) => ({ status: r.status, ...(await r.json()) }))
    .catch((e) => ({ status: 0, ok: false, err: e.message }));
  const cfg = st.cfg || {};
  const keys = ['fees', 'packs', 'withdraw_amounts', 'features', 'maintenance', 'signup_bonus', 'gift_amounts', 'gift_daily_max', 'max_accounts'];
  if (!step('status with the runtime settings', st.ok && st.v === 1 && keys.every((k) => k in cfg) && st.fees?.join() === cfg.fees?.join(), show(st))) return;
  const off = Object.keys(cfg.features).filter((k) => !cfg.features[k]);
  console.log(
    `      test mode ${st.test_mode}, welcome bonus ${cfg.signup_bonus}, fees ${cfg.fees.join('/')}, withdrawals ${cfg.withdraw_amounts.join('/')}, ` +
      `gifts ${cfg.gift_amounts.join('/')} (${cfg.gift_daily_max} a day), max accounts ${cfg.max_accounts}, ` +
      `a withdrawal needs Rs ${cfg.withdraw_min_bought ?? 0} bought` +
      `${off.length ? `, switched off: ${off.join(', ')}` : ''}${cfg.maintenance ? `, MAINTENANCE: "${cfg.maintenance}"` : ''}`,
  );
  const open = (what) => !cfg.maintenance && cfg.features[what] !== false;
  const closedWhy = (what) => (cfg.maintenance ? 'maintenance is on' : `features.${what} is off`);

  // ---- two new players --------------------------------------------------------------------------
  const A = new Phone('SMOKE A');
  const B = new Phone('SMOKE B');
  console.log(`      test accounts: A ${A.id}  B ${B.id}`);
  const ha = await A.hello();
  const hb = await B.hello();
  const why = [ha, hb].some((r) => r.err === 'accounts')
    ? 'this IP made its new accounts for today (429 accounts)'
    : [ha, hb].some((r) => r.err === 'server_full')
      ? `the server has max_accounts (${cfg.max_accounts}) accounts (403 server_full)`
      : [ha, hb].some((r) => r.err === 'server')
        ? 'no new account (500 server): the Worker\'s log says why; "IP_KEY is not set": README DEPLOY step 3 (locally: RUN LOCALLY, .dev.vars)'
        : '';
  for (const [p, h] of [
    [A, ha],
    [B, hb],
  ]) {
    step(
      `hello ${p.name}: a new account, a recovery code, the welcome bonus`,
      h.ok && h.fresh === true && /^[A-Z]{4}-[A-Z]{4}-[A-Z]{4}$/.test(h.recovery || '') && h.bonus === cfg.signup_bonus && h.win_coins === 0 && h.coins >= h.bonus,
      why || (h.ok ? `${wallet(h)}, bonus ${h.bonus}` : show(h)),
    );
  }
  if (!ha.ok || !hb.ok) return;
  const a0 = ha.coins;
  const b0 = hb.coins;
  const again = await A.hello();
  step('hello again: not fresh, no code, no second bonus', again.ok && again.fresh === false && again.recovery === '' && again.bonus === 0 && again.coins === a0, show(again));

  // ---- a gift and the same gift again: moved once, DEPOSIT to DEPOSIT -----------------------------
  const g = cfg.gift_amounts[0];
  if (!open('gift')) skip('gifts', closedWhy('gift'));
  else if (a0 < g || b0 < g) skip('gifts', `the test accounts have ${a0} coins, the smallest gift is ${g}`);
  else {
    const op = opToken();
    const g1 = await A.call('POST', '/v1/gift', { to: B.id, amount: g, op });
    const g2 = await A.call('POST', '/v1/gift', { to: B.id, amount: g, op });
    step(`A gives B ${g}, then the same gift again (the same op): moved once`, g1.ok && g2.ok && g1.coins === a0 - g && g2.coins === a0 - g && g1.gift?.name === B.name, show(g1.ok ? g2 : g1));
    const mb = await B.me();
    step('B has it as DEPOSIT', mb.coins === b0 + g && mb.win_coins === 0, wallet(mb));
    const self = await A.call('POST', '/v1/gift', { to: A.id, amount: g, op: opToken() });
    step('a gift to oneself: 404 to', self.status === 404 && self.err === 'to', show(self));
    const odd = Math.max(...cfg.gift_amounts) + 1;
    const g3 = await A.call('POST', '/v1/gift', { to: B.id, amount: odd, op: opToken() });
    step(`a gift of ${odd} (not one of the amounts): 400 amount`, g3.status === 400 && g3.err === 'amount', show(g3));
    const back = await B.call('POST', '/v1/gift', { to: A.id, amount: g, op: opToken() });
    step(`B gives the ${g} back`, back.ok && back.coins === b0, show(back));
    const tb = await B.call('GET', '/v1/tx');
    const reasons = (tb.rows || []).map((r) => r.reason);
    step('B\'s coin history names both gifts', reasons.includes(`Gift from ${A.name}`) && reasons.includes(`Gift to ${A.name}`), reasons.join(' | '));
  }

  // ---- a challenge joined, left, joined again and cancelled: every fee back -----------------------
  const f2 = cfg.fees[0];
  if (!open('paid')) skip('challenges', closedWhy('paid'));
  else if (a0 < f2 || b0 < f2) skip('challenges', `the test accounts have ${a0} coins, the smallest fee is ${f2}`);
  else {
    const c2 = await B.call('POST', '/v1/t/create', { code: roomCode(), name: 'SMOKE REFUND', size: 1, fee: f2 });
    step(`B creates a challenge (fee ${f2}; the host pays at the start)`, c2.ok && c2.coins === b0, c2.ok ? `tid ${c2.tid}` : show(c2));
    if (c2.ok) {
      const t2 = c2.tid;
      const j2 = await A.call('POST', `/v1/t/${t2}/join`, {});
      step('A joins it (pays the fee)', j2.ok && j2.coins === a0 - f2, show(j2));
      const l2 = await A.call('POST', `/v1/t/${t2}/leave`, {});
      step('A leaves: the fee comes back', l2.ok && l2.coins === a0, show(l2));
      const j3 = await A.call('POST', `/v1/t/${t2}/join`, {});
      step('A joins again', j3.ok && j3.coins === a0 - f2, show(j3));
      const x = await B.call('POST', `/v1/t/${t2}/cancel`, {});
      step('B cancels', x.ok && x.coins === b0, show(x));
      const p2 = await A.call('GET', `/v1/t/${t2}`);
      const ma = await A.me();
      step('the challenge is refunded, A has every coin back', p2.ok && p2.t?.state === 'refunded' && p2.me?.st === 'refunded' && ma.coins === a0, `${p2.t?.state}, A ${wallet(ma)}`);
    }
  }

  // ---- a PAID CUSTOM 1 v 1 that A wins ----------------------------------------------------------
  const fee = cfg.fees.includes(10) ? 10 : cfg.fees[0];
  let played = false;
  if (!open('paid')) skip('a paid match', closedWhy('paid'));
  else if (a0 < fee || b0 < fee) skip('a paid match', `the test accounts have ${a0} coins, the fee is ${fee}`);
  else {
    const code = roomCode();
    const c = await A.call('POST', '/v1/t/create', { code, name: 'SMOKE TEST', size: 1, fee, rules: '', public: true, pw: false });
    if (step(`A creates a challenge (fee ${fee})`, c.ok && /^[0-9a-f]{16}$/.test(c.tid || '') && c.coins === a0, c.ok ? `tid ${c.tid}` : show(c))) {
      const tid = c.tid;
      const inv = await A.call('POST', `/v1/t/${tid}/invite`, {});
      step('A invites everybody', inv.ok, show(inv));
      const lb = await B.call('GET', '/v1/lobby?since=0');
      step('B\'s lobby shows the invite', lb.ok && (lb.invites || []).some((x) => x.tid === tid && x.fee === fee && x.host === A.id), show(lb));
      const list = await B.call('GET', '/v1/t/open');
      step('the open list has it', list.ok && (list.list || []).some((x) => x.tid === tid && x.code === code), show(list));
      const j = await B.call('POST', `/v1/t/${tid}/join`, {});
      step(`B joins (pays ${fee})`, j.ok && j.coins === b0 - fee, j.ok ? wallet(j) : show(j));
      const s = await A.call('POST', `/v1/t/${tid}/start`, { roster: [{ id: A.id, team: 0 }, { id: B.id, team: 1 }] });
      if (step(`A starts (pays ${fee}; A team 0, B team 1)`, s.ok && s.pot === 2 * fee && s.coins === a0 - fee, s.ok ? `pot ${s.pot}` : show(s))) {
        const ba = await A.call('POST', `/v1/t/${tid}/beat`, {});
        const bb = await B.call('POST', `/v1/t/${tid}/beat`, {});
        step('beats', ba.ok && bb.ok && ba.state === 'started' && bb.state === 'started', show(ba.ok ? bb : ba));
        const ra = await A.call('POST', `/v1/t/${tid}/result`, { win_team: 0 });
        step('A reports team 0 won', ra.ok && ra.settled === false, ra.ok ? 'waiting for B' : show(ra));
        const rb = await B.call('POST', `/v1/t/${tid}/result`, { win_team: 0 });
        step(
          'B reports team 0 won: settled, A takes the pot',
          rb.ok && rb.settled === true && rb.outcome?.win_team === 0 && rb.outcome?.prize_each === 2 * fee && rb.outcome?.winners?.[0] === A.id,
          rb.ok ? JSON.stringify(rb.outcome) : show(rb),
        );
        const page = await A.call('GET', `/v1/t/${tid}`);
        step(`the challenge page: done, A won ${2 * fee}`, page.ok && page.t?.state === 'done' && page.me?.st === 'won' && page.me?.prize === 2 * fee, show(page));
        const meA = await A.me();
        const meB = await B.me();
        step(
          'the prize is WINNING coins, the fees came from DEPOSIT',
          meA.coins === a0 + fee && meA.win_coins === 2 * fee && meB.coins === b0 - fee && meB.win_coins === 0,
          `A ${wallet(meA)}, B ${wallet(meB)}`,
        );
        const late = await B.call('POST', `/v1/t/${tid}/result`, { win_team: 1 });
        step('a late report changes nothing', late.ok && late.settled === true && late.coins === b0 - fee, show(late));
        played = true;
      }
    }
  }

  // ---- withdrawals: only listed amounts, only WINNING coins, only after a purchase of at least
  // withdraw_min_bought rupees (never made here: A buys nothing) --------------------------------
  if (!open('withdraw')) skip('withdrawals', closedWhy('withdraw'));
  else {
    const m = await A.me();
    const amount = cfg.withdraw_amounts[0];
    // (a server older than migration 0009 has neither number: no such rule there)
    const need = cfg.withdraw_min_bought ?? 0;
    const bought = m.bought ?? 0;
    if ('withdraw_min_bought' in cfg) step(`A's bought total in /v1/me: Rs ${m.bought}`, m.bought === 0, show(m));
    const odd = await A.call('POST', '/v1/withdraw', { upi: 'smoke.test@upi', amount: amount + 1 });
    step(`a withdrawal of ${amount + 1} (not one of the amounts): 400 bad`, odd.status === 400 && odd.err === 'bad', show(odd));
    if (m.win_coins >= amount && bought >= need) skip(`a withdrawal of ${amount}`, `A has ${m.win_coins} winning coins: it would make a real request`);
    else {
      const w = await A.call('POST', '/v1/withdraw', { upi: 'smoke.test@upi', amount });
      const want = bought < need ? 'buy' : m.coins >= amount ? 'win' : 'coins';
      const right = w.status === 402 && w.err === want && (want !== 'buy' || (w.need === need && w.bought === bought));
      step(`a withdrawal of ${amount} with ${m.win_coins} winning coins and Rs ${bought} bought: 402 ${want}`, right, show(w));
    }
  }

  // ---- restore after a reinstall: save, find (unsigned), forget ---------------------------------
  const dev = randomBytes(32).toString('hex');
  const blob = randomBytes(96).toString('base64');
  const sv = await A.call('POST', '/v1/restore/save', { dev, blob });
  step('restore save', sv.ok, show(sv));
  const fd = await A.send('POST', '/v1/restore/find', { dev }, false);
  step('restore find (unsigned): the blob and nothing else', fd.ok && fd.blob === blob && Object.keys(fd).sort().join() === 'blob,now,ok,status', show(fd));
  const fg = await A.call('POST', '/v1/restore/forget', {});
  const fd2 = await A.send('POST', '/v1/restore/find', { dev }, false);
  step('restore forget, then find: 404 none', fg.ok && fd2.status === 404 && fd2.err === 'none', show(fg.ok ? fd2 : fg));

  // ---- the coin history, a pack that does not exist ---------------------------------------------
  const ta = await A.call('GET', '/v1/tx');
  const rows = ta.rows || [];
  const named = (r) => typeof r.reason === 'string' && r.reason.length > 0;
  step(
    'A\'s coin history: every row has its reason',
    ta.ok && rows.length > 0 && rows.every(named) && (cfg.signup_bonus === 0 || rows.some((r) => r.reason === 'Welcome bonus')) && (!played || rows.some((r) => r.reason.startsWith('Prize won'))),
    rows.map((r) => `${r.reason} ${r.d > 0 ? '+' : ''}${r.d}`).reverse().join(' | '),
  );
  const buy = await A.call('POST', '/v1/buy', { pack: 'nosuchpack' });
  step('buy a pack that does not exist: refused, no order', [400, 501, 403, 503].includes(buy.status), show(buy));

  const endA = await A.me();
  const endB = await B.me();
  console.log(`      final: A ${wallet(endA)}, B ${wallet(endB)}`);
  if (RELAY) await relaySteps(A, B);
}

// ---- the relay (SERVER.txt THE RELAY), with the packets the game builds (scripts/cloud.gd) ------
const ROOT = 'lonewolfarena/v1';
const enc = new TextEncoder();
const dec = new TextDecoder();
const str = (t) => {
  const b = enc.encode(t);
  return [b.length >> 8, b.length & 255, ...b];
};
function packet(head, body) {
  const len = [];
  let n = body.length;
  do {
    let b = n % 128;
    n = Math.floor(n / 128);
    if (n > 0) b |= 128;
    len.push(b);
  } while (n > 0);
  return Uint8Array.from([head, ...len, ...body]);
}
const CONNECT = (user, pass) => packet(0x10, [...str('MQTT'), 4, 0xc2, 0, 60, ...str('lw' + randomBytes(10).toString('hex')), ...str(user), ...str(pass)]);
const SUBSCRIBE = (pid, ...filters) => packet(0x82, [pid >> 8, pid & 255, ...filters.flatMap((f) => [...str(f), 0])]);
const UNSUBSCRIBE = (pid, ...filters) => packet(0xa2, [pid >> 8, pid & 255, ...filters.flatMap((f) => str(f))]);
const PUBLISH = (topic, text, retain = false) => packet(retain ? 0x31 : 0x30, [...str(topic), ...enc.encode(text)]);
const DISCONNECT = Uint8Array.from([0xe0, 0]);

// The relay's password: "<unix ms>.<base64 signature>" over the relay's signed text.
function relayPass(p, key = p.sk) {
  const ts = Date.now();
  const t = `WA1\nRELAY\n/mqtt\n${ts}\n${sha256('')}`;
  return `${ts}.${sign('sha256', Buffer.from(t, 'utf8'), key).toString('base64')}`;
}

// The packets of a byte buffer: PUBLISH as {type: 3, topic, text, retain}, others {type, body}.
function parse(buf) {
  const out = [];
  let i = 0;
  while (i + 2 <= buf.length) {
    let mult = 1;
    let len = 0;
    let j = i + 1;
    for (;;) {
      const b = buf[j++];
      len += (b & 127) * mult;
      mult *= 128;
      if (!(b & 128)) break;
    }
    const body = buf.subarray(j, j + len);
    const type = buf[i] >> 4;
    if (type === 3) {
      const n = (body[0] << 8) | body[1];
      out.push({ type, topic: dec.decode(body.subarray(2, 2 + n)), text: dec.decode(body.subarray(2 + n)), retain: (buf[i] & 1) === 1 });
    } else out.push({ type, body: [...body] });
    i = j + len;
  }
  return out;
}

class Socket {
  constructor() {
    this.got = [];
    this.closed = false;
    this.ws = new WebSocket(RELAY, ['mqtt']);
    this.ws.binaryType = 'arraybuffer';
    this.ws.onmessage = (e) => this.got.push(...parse(new Uint8Array(e.data)));
    this.ws.onclose = () => {
      this.closed = true;
    };
    this.open = new Promise((done) => {
      this.ws.onopen = () => done(true);
      this.ws.onerror = () => done(false);
    });
  }

  async send(b) {
    if (!(await this.open) || this.closed) return false;
    this.ws.send(b);
    return true;
  }

  // The packets that came, once there are n of them or ms passed (then a short wait for strays).
  async take(n = 1, ms = 5000) {
    const t0 = Date.now();
    while (this.got.length < n && !this.closed && Date.now() - t0 < ms) await new Promise((r) => setTimeout(r, 20));
    await new Promise((r) => setTimeout(r, 300));
    const g = this.got;
    this.got = [];
    return g;
  }

  close() {
    try {
      if (!this.closed) this.ws.send(DISCONNECT);
      this.ws.close();
    } catch {
      /* gone */
    }
  }
}

const same = (a, b) => JSON.stringify(a) === JSON.stringify(b);
const pub = (p) => (p.type === 3 ? `${p.retain ? '*' : ''}${p.topic.slice(ROOT.length + 1)}=${p.text}` : `type ${p.type} ${p.body.join(',')}`);

async function relaySteps(A, B) {
  console.log(`      the relay: ${RELAY}`);
  const card = `${ROOT}/p/${A.id}`;
  const a = new Socket();
  const up = (await a.send(CONNECT(A.id, relayPass(A)))) === true;
  if (!step('the relay answers', up, up ? '' : 'no WebSocket')) return;
  step('A signs in: CONNACK 0', same(await a.take(1), [{ type: 2, body: [0, 0] }]));
  await a.send(SUBSCRIBE(1, `${ROOT}/u/${A.id}`, `${ROOT}/u/${B.id}`, card, `${ROOT}/#`));
  const sa = await a.take(1);
  step('A subscribes: its own u/ and its card granted, B\'s u/ and the whole tree refused (0x80)', same(sa, [{ type: 9, body: [0, 1, 0, 0x80, 0, 0x80] }]), sa.map(pub).join(' '));
  await a.send(PUBLISH(card, 'SMOKE CARD', true));
  const echo = await a.take(1);
  step('A\'s retained card comes to its own subscription', same(echo.map(pub), ['p/' + A.id + '=SMOKE CARD']), echo.map(pub).join(' '));
  const b = new Socket();
  await b.send(CONNECT(B.id, relayPass(B)));
  step('B signs in: CONNACK 0', same(await b.take(1), [{ type: 2, body: [0, 0] }]));
  await b.send(SUBSCRIBE(2, card));
  const sb = await b.take(2);
  step('B subscribes to A\'s card: the stored copy, flagged retained', same(sb.map(pub), ['type 9 0,2,0', `*p/${A.id}=SMOKE CARD`]), sb.map(pub).join(' '));
  await b.send(PUBLISH(`${ROOT}/u/${A.id}`, 'SMOKE HELLO'));
  await b.send(PUBLISH(card, 'NOT A\'S CARD', true));
  const toA = await a.take(1);
  step('B\'s message reaches A; a card of A that B writes does not', same(toA.map(pub), [`u/${A.id}=SMOKE HELLO`]), toA.map(pub).join(' '));
  await a.send(PUBLISH(card, '', true)); // A deletes its card
  await a.take(1);
  await b.take(1, 500);
  await b.send(UNSUBSCRIBE(3, card));
  await b.take(1);
  await b.send(SUBSCRIBE(4, card));
  const again = await b.take(2, 1500);
  step('A deletes its card: a new subscription finds nothing stored', same(again.map(pub), ['type 9 0,4,0']), again.map(pub).join(' '));
  const c = new Socket();
  await c.send(CONNECT(B.id, relayPass(B, A.sk)));
  const refused = await c.take(1);
  // The relay closes right after CONNACK 5, but over a real network the close handshake can take
  // a few seconds to arrive (about 2.2 s measured against the deployed relay): wait up to 8 s.
  for (let waited = 0; !c.closed && waited < 8000; waited += 100) await new Promise((r) => setTimeout(r, 100));
  step('a password signed by another account\'s key: CONNACK 5, closed', same(refused, [{ type: 2, body: [0, 5] }]) && c.closed, `${refused.map(pub).join(' ')}${c.closed ? ', closed' : ', still open'}`);
  for (const x of [a, b, c]) x.close();
}

await main();
console.log(failures ? `\n${failures} step(s) FAILED` : '\nALL STEPS PASSED');
process.exit(failures ? 1 : 0);
