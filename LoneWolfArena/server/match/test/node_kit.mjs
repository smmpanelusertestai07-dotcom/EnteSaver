// What the tests of the Node host share (over_once, place and machine.test.mjs; node_host.test.mjs
// has its own): the test keys, tickets and room configs, a phone over a real WebSocket, a stand-in
// for wa-api, wa-api's signed asks, and one host in this process. Everything waits for a state with a
// generous end, never for a fixed time.
import assert from 'node:assert/strict';
import { createServer } from 'node:http';
import { connect } from 'node:net';
import { NODE, NodeHost } from '../src/node/server.js';
import { NodeStore } from '../src/node/store.js';
import { C as CT, MODE, PROTO, S, decodeServer, encodeClient } from '../src/core/codec.js';
import { NUMBERS_V } from '../src/core/gen/weapons.js';
import { MM } from '../src/core/matchmaker.js';
import { LIMITS } from '../src/core/room.js';
import { checkSigned, signHeaders } from '../src/host/sign.js';
import { signTicket } from '../src/host/ticket.js';

export const TICKET_KEY = 'test-only-ticket-key-0123456789abcdef';
export const SERVER_KEY = 'test-only-server-key-0123456789abcdef';
export const WAIT_MS = 90000;             // how long until() waits for a state (a busy machine is slow)
// (and slow it may be: nobody who waits is forgotten, no phone is late; those limits have their own tests)
MM.STALE_MS = LIMITS.HELLO_MS = LIMITS.IDLE_MS = LIMITS.HOLD_MS = LIMITS.VOID_MS = 1e9;

export const acc = (i) => i.toString(16).padStart(32, '0');
export const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

/** Waits until cond() holds (what: said when it never does; a function: asked then). */
export async function until(cond, what, ms = WAIT_MS) {
  const end = Date.now() + ms;
  while (!cond() && Date.now() < end) await sleep(5);
  assert.ok(cond(), typeof what === 'function' ? what() : what);
}

/** A room's config as the matchmaker makes it: n players on two sides (accounts first, first + 1, ...). */
export const config = (id, n = 2, first = 1, mode = n <= 2 ? MODE.SOLO : n <= 4 ? MODE.DUO : MODE.SQUAD) => ({
  id, mode, map: 1, teams: 2, maxPlayers: n, numbers: NUMBERS_V, rules: null,
  players: Array.from({ length: n }, (_, i) => ({ slot: i, team: i % 2, account: acc(first + i) })),
});

/** A ticket for account i, as wa-api signs it (o: other claims; at: when it was signed). */
export const ticket = (room, i, slot, o = {}, at = Date.now()) => signTicket(TICKET_KEY, {
  room, account: acc(i), slot, team: slot % 2, mode: MODE.SOLO, name: `P${i}`, outfit: 'night', ...o,
}, at);

/**
 * wa-api as a host sees it: a local server that checks the signature and answers status(report);
 * got: {path, signed, report, status: what it answered}.
 */
export async function fakeApi(status = () => 200) {
  const got = [];
  const server = createServer(async (req, res) => {
    const parts = [];
    for await (const c of req) parts.push(c);
    const body = new Uint8Array(Buffer.concat(parts));
    const signed = await checkSigned(SERVER_KEY, req.headers, req.method, req.url, body, Date.now());
    const r = { path: req.url, signed, report: JSON.parse(Buffer.from(body).toString()) };
    got.push(r);
    r.status = status(r);
    res.writeHead(r.status, { 'content-type': 'application/json' });
    res.end('{"ok":true}');
  });
  await new Promise((r) => server.listen(0, '127.0.0.1', r));
  return {
    got,
    url: `http://127.0.0.1:${server.address().port}`,
    close: () => new Promise((r) => {
      server.close(r);
      server.closeAllConnections();
    }),
  };
}

/** Today's one process on a port of this machine (its store in a file, or in memory). */
export async function startHost({ file = ':memory:', post = null, limits = NODE, now, ...more } = {}) {
  const logged = [];
  const log = (line) => logged.push(line);
  const store = new NodeStore({ file, post, key: SERVER_KEY, log, now });
  const host = new NodeHost({ ticketKey: TICKET_KEY, serverKey: SERVER_KEY, store, log, limits, ...more });
  host.restore();
  const { port } = await host.listen(0, '127.0.0.1');
  return { host, store, port, logged, url: `http://127.0.0.1:${port}`, ws: (room) => `ws://127.0.0.1:${port}/v1/match/${room}` };
}

/** A phone over a real WebSocket (Node's own client): what it got, decoded; its close code. */
export class Phone {
  constructor(url) {
    this.got = [];
    this.code = null;
    this.ws = new WebSocket(url);
    this.ws.binaryType = 'arraybuffer';
    this.opened = new Promise((ok, no) => {
      this.ws.onopen = () => ok(true);
      this.ws.onerror = no;
    });
    this.opened.catch(() => {});
    this.ws.onmessage = (e) => {
      const m = decodeServer(new Uint8Array(e.data));
      this.got.push(m);
      if (m.type === S.PING) this.send({ type: CT.PONG, time: m.time });      // (as a phone does: it is not idle)
    };
    this.closed = new Promise((ok) => {
      this.ws.onclose = (e) => ok((this.code = e.code));
    });
  }

  send(msg) {
    this.ws.send(encodeClient(msg));
  }

  hello(t) {
    this.send({ type: CT.HELLO, proto: PROTO, numbers: NUMBERS_V, ticket: t });
  }

  last(type) {
    return this.got.filter((m) => m.type === type).at(-1);
  }

  /** Its WELCOME (null: it was sent away instead). */
  async welcome() {
    await until(() => this.last(S.WELCOME) || this.last(S.KICK) || this.code !== null, 'an answer to its HELLO');
    return this.last(S.WELCOME) ?? null;
  }
}

/** Accounts first, first + 1, ... in the slots 0, 1, ... of a room, welcomed (tickets made now unless given). */
export async function join(h, room, first, n = 2, tickets = null) {
  const t = tickets ?? await Promise.all(Array.from({ length: n }, (_, i) => ticket(room, first + i, i)));
  const phones = t.map(() => new Phone(h.ws(room)));
  await Promise.all(phones.map((p) => p.opened));
  phones.forEach((p, i) => p.hello(t[i]));
  for (const p of phones) assert.ok(await p.welcome(), 'welcomed');
  return { phones, tickets: t };
}

/** An HTTP request with raw bytes on its own connection: the status code of the answer. */
export function rawStatus(port, text) {
  return new Promise((resolve, reject) => {
    const s = connect(port, '127.0.0.1', () => s.write(text));
    let got = '';
    s.on('data', (d) => {
      got += d.toString('latin1');
      const m = /^HTTP\/1\.1 (\d{3})/.exec(got);
      if (m) {
        resolve(Number(m[1]));
        s.destroy();
      }
    });
    s.on('error', reject);
  });
}

export const upgradeReq = (path, extra = '') =>
  `GET ${path} HTTP/1.1\r\nHost: x\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Version: 13\r\nSec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==\r\n${extra}\r\n`;

/**
 * One of wa-api's signed asks (POST /v1/mm): {status, body}. Each on a connection of its own: one that
 * is used again may just be closed by the server, idle for its 5 s, on a machine that stood still.
 */
export async function ask(url, value, { key = SERVER_KEY, at = Date.now() } = {}) {
  const body = new TextEncoder().encode(JSON.stringify(value));
  const h = await signHeaders(key, 'POST', '/v1/mm', body, at);
  const res = await fetch(`${url}/v1/mm`, { method: 'POST', headers: { ...h, 'content-type': 'application/json', connection: 'close' }, body }).catch((e) => {
    throw new Error(`an ask without an answer: ${e.cause?.code ?? ''} ${e.cause?.message ?? e}`, { cause: e });
  });
  return { status: res.status, body: await res.json().catch(() => null) };
}

/** Account i's ask for a quick 1 v 1 (extra: other fields). */
export const askOf = (i, extra = {}) => ({ account: acc(i), name: `p${i}`, q: `q${i}`, mode: MODE.SOLO, proto: PROTO, numbers: NUMBERS_V, ...extra });

/** The k-th paid room's id as wa-api makes one. */
export const paidId = (k) => `t-${k.toString(16).padStart(16, '0')}-${(k * 7919).toString(16).padStart(16, '0')}`;

/** The paid part of an ask: accounts first and first + 1, one on each side. */
export const paidOf = (room, first) => ({ room, roster: [{ account: acc(first), team: 0 }, { account: acc(first + 1), team: 1 }], rules: null });
