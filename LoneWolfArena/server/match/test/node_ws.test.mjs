// The Node host's WebSocket server side (src/node/ws.js, RFC 6455) over a stand-in for the socket
// node:http upgraded: the handshake, a phone's masked frames (whole, in fragments, split across
// reads), ping and pong (at most MAX_PINGS_PER_S and MAX_PONGS_PER_S a second), the close handshake
// both ways (at most MAX_CLOSING bytes read after the host's close), every protocol error with its
// close code, the size limit and a phone that does not read.
import assert from 'node:assert/strict';
import { EventEmitter } from 'node:events';
import { test } from 'node:test';
import { ServerSocket, WS, acceptKey, checkUpgrade, switching } from '../src/node/ws.js';

/** The socket under the WebSocket: what the server wrote, ended, destroyed. */
class Wire extends EventEmitter {
  constructor() {
    super();
    this.out = [];
    this.destroyed = false;
    this.writableEnded = false;
    this.writableLength = 0;
  }

  setNoDelay() {}

  write(b) {
    if (this.destroyed || this.writableEnded) throw new Error('write on a socket that is done');
    this.out.push(Buffer.from(b));
    return true;
  }

  end() {
    this.writableEnded = true;
  }

  destroy() {
    if (this.destroyed) return;
    this.destroyed = true;
    this.emit('close');
  }

  /** The frames the server wrote: [{fin, op, payload}] (a server's frames are never masked). */
  frames() {
    const b = Buffer.concat(this.out);
    const out = [];
    for (let at = 0; at < b.length;) {
      assert.equal(b[at + 1] & 0x80, 0, 'not masked');
      let len = b[at + 1] & 0x7f, h = 2;
      if (len === 126) {
        len = b.readUInt16BE(at + 2);
        h = 4;
      } else if (len === 127) {
        len = Number(b.readBigUInt64BE(at + 2));
        h = 10;
      }
      out.push({ fin: (b[at] & 0x80) !== 0, op: b[at] & 0x0f, payload: b.subarray(at + h, at + h + len) });
      at += h + len;
    }
    return out;
  }

  /** The close frame's code the server sent (null: none). */
  closeCode() {
    const c = this.frames().find((f) => f.op === 0x8);
    return c ? (c.payload.length >= 2 ? c.payload.readUInt16BE(0) : 0) : null;
  }
}

/** A phone's frame: masked (unless said), FIN (unless said), the shortest length (unless said). */
function frame(op, payload = [], { fin = true, mask = true, rsv = 0, ext = null } = {}) {
  const p = Buffer.from(payload);
  const n = p.length;
  const e = ext ?? (n < 126 ? 0 : n < 65536 ? 2 : 8);
  const head = Buffer.alloc(2 + e);
  head[0] = (fin ? 0x80 : 0) | rsv | op;
  head[1] = (mask ? 0x80 : 0) | (e === 0 ? n : e === 2 ? 126 : 127);
  if (e === 2) head.writeUInt16BE(n, 2);
  if (e === 8) head.writeBigUInt64BE(BigInt(n), 2);
  if (!mask) return Buffer.concat([head, p]);
  const key = Buffer.from([0x12, 0x34, 0x56, 0x78]);
  const body = Buffer.from(p.map((x, i) => x ^ key[i & 3]));
  return Buffer.concat([head, key, body]);
}

const close = (code, reason = '') => {
  const p = Buffer.alloc(2 + Buffer.byteLength(reason));
  p.writeUInt16BE(code, 0);
  p.write(reason, 2);
  return frame(0x8, p);
};

/** A WebSocket over a Wire, recording what it hands on. */
function open(limits = WS) {
  const wire = new Wire();
  const got = [];
  let closed = 0;
  const ws = new ServerSocket(wire, { limits, onMessage: (data, text) => got.push({ data, text }), onClose: () => closed++ });
  ws.start(Buffer.alloc(0));
  return { wire, ws, got, closed: () => closed };
}

test('the handshake: the accept key of RFC 6455 4.2.2; a request that is not one is refused', () => {
  assert.equal(acceptKey('dGhlIHNhbXBsZSBub25jZQ=='), 's3pPLMBiTxaQ9kYGzzhZRbK+xOo=');
  const req = (o = {}) => ({
    method: o.method ?? 'GET',
    headers: { upgrade: 'websocket', connection: 'keep-alive, Upgrade', 'sec-websocket-version': '13', 'sec-websocket-key': 'dGhlIHNhbXBsZSBub25jZQ==', ...o.headers },
  });
  assert.deepEqual(checkUpgrade(req()), { accept: 's3pPLMBiTxaQ9kYGzzhZRbK+xOo=' });
  assert.deepEqual(checkUpgrade(req({ headers: { upgrade: 'WebSocket', connection: 'upgrade' } })), { accept: 's3pPLMBiTxaQ9kYGzzhZRbK+xOo=' });
  assert.equal(checkUpgrade(req({ method: 'POST' })).status, 405);
  assert.equal(checkUpgrade(req({ headers: { upgrade: 'h2c' } })).status, 426);
  assert.equal(checkUpgrade(req({ headers: { connection: 'keep-alive' } })).status, 426);
  const v = checkUpgrade(req({ headers: { 'sec-websocket-version': '8' } }));
  assert.deepEqual([v.status, v.headers], [426, { 'sec-websocket-version': '13' }]);
  for (const key of [undefined, '', 'short==', 'dGhlIHNhbXBsZSBub25jZQ', 'dGhlIHNhbXBsZSBub25jZQ==, dGhlIHNhbXBsZSBub25jZQ==']) {
    assert.equal(checkUpgrade(req({ headers: { 'sec-websocket-key': key } })).status, 400, String(key));
  }
  assert.equal(switching('abc'), 'HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: abc\r\n\r\n');
});

test('messages: masked binary and text, whole or in fragments with a ping between, split across reads or several in one', () => {
  const { wire, ws, got } = open();
  wire.emit('data', frame(0x2, [1, 2, 3]));
  wire.emit('data', Buffer.concat([frame(0x2, [4], { fin: false }), frame(0x9, [7, 7]), frame(0x0, [5], { fin: false }), frame(0x0, [6])]));
  const text = frame(0x1, Buffer.from('héllo'));
  for (const byte of text) wire.emit('data', Buffer.from([byte]));     // a byte a read
  const big = frame(0x2, Buffer.alloc(300, 9));                         // a 16-bit length
  wire.emit('data', Buffer.concat([big.subarray(0, 3), Buffer.alloc(0)]));
  wire.emit('data', big.subarray(3));
  assert.deepEqual(got.map((m) => [m.text, m.text ? m.data : [...m.data].slice(0, 4)]), [
    [false, [1, 2, 3]], [false, [4, 5, 6]], [true, 'héllo'], [false, [9, 9, 9, 9]],
  ]);
  assert.ok(got.every((m) => m.text || (m.data instanceof Uint8Array && !Buffer.isBuffer(m.data))));
  assert.equal(got[3].data.length, 300);
  assert.deepEqual(wire.frames().map((f) => [f.op, [...f.payload]]), [[0xa, [7, 7]]], 'the ping answered with its bytes');
  for (const n of [2, 125, 126, 65535, 65536]) ws.send(new Uint8Array(n).fill(n & 0xff));
  const sent = wire.frames().slice(1);
  assert.deepEqual(sent.map((f) => [f.fin, f.op, f.payload.length, f.payload[0]]), [2, 125, 126, 65535, 65536].map((n) => [true, 2, n, n & 0xff]));
  assert.deepEqual(wire.out.slice(1).map((b) => b.length), [2 + 2, 2 + 125, 4 + 126, 4 + 65535, 10 + 65536], 'one write a frame, the shortest length');
});

test('protocol errors fail the connection with 1002 at once; nothing after them is read', () => {
  const cases = {
    'not masked': frame(0x2, [1], { mask: false }),
    'a reserved bit': frame(0x2, [1], { rsv: 0x40 }),
    'opcode 3': frame(0x3, [1]),
    'opcode 11': frame(0xb, []),
    'a ping in fragments': frame(0x9, [1], { fin: false }),
    'a ping of 126 bytes': frame(0x9, Buffer.alloc(126)),
    'a continuation first': frame(0x0, [1]),
    'a new message inside one': Buffer.concat([frame(0x2, [1], { fin: false }), frame(0x2, [2])]),
    'a 64-bit length with its top bit': Buffer.concat([Buffer.from([0x82, 0xff, 0x80, 0, 0, 0, 0, 0, 0, 1])]),
  };
  for (const [what, bytes] of Object.entries(cases)) {
    const { wire, got, closed } = open();
    wire.emit('data', Buffer.concat([bytes, frame(0x2, [9])]));
    assert.equal(wire.closeCode(), 1002, what);
    assert.deepEqual([got.length, closed(), wire.writableEnded], [0, 1, true], what);
    wire.emit('data', frame(0x2, [9]));
    assert.equal(got.length, 0, `${what}: nothing read after`);
  }
});

test('a message over MAX_MESSAGE fails with 1009, whole or in fragments; one at the limit is read', () => {
  const at = open();
  at.wire.emit('data', frame(0x2, Buffer.alloc(WS.MAX_MESSAGE)));
  assert.deepEqual([at.got.length, at.got[0].data.length, at.wire.closeCode()], [1, WS.MAX_MESSAGE, null]);
  const over = open();
  over.wire.emit('data', frame(0x2, Buffer.alloc(WS.MAX_MESSAGE + 1)).subarray(0, 8));    // its length is enough
  assert.deepEqual([over.wire.closeCode(), over.closed()], [1009, 1]);
  const parts = open();
  parts.wire.emit('data', frame(0x2, Buffer.alloc(WS.MAX_MESSAGE - 10), { fin: false }));
  parts.wire.emit('data', frame(0x0, Buffer.alloc(11)));
  assert.deepEqual([parts.got.length, parts.wire.closeCode()], [0, 1009]);
  const huge = open();
  huge.wire.emit('data', Buffer.from([0x82, 0xff, 0, 0, 0, 1, 0, 0, 0, 0]));                 // 2^32 bytes
  assert.equal(huge.wire.closeCode(), 1009);
});

test('a message in more than MAX_FRAMES frames fails with 1009, empty ones counted; one in MAX_FRAMES is read', () => {
  const empty = frame(0x0, [], { fin: false });
  const at = open();
  at.wire.emit('data', Buffer.concat([frame(0x2, [1], { fin: false }), ...new Array(WS.MAX_FRAMES - 2).fill(empty), frame(0x0, [2])]));
  assert.deepEqual([at.got.length, [...at.got[0].data], at.wire.closeCode()], [1, [1, 2], null]);
  // a socket that sends a first frame and then nothing but empty continuations, in one read or a
  // frame a read: cut at the frame past MAX_FRAMES; no more than MAX_FRAMES frames are ever kept
  for (const oneRead of [true, false]) {
    const s = open();
    s.wire.emit('data', frame(0x2, [1], { fin: false }));
    let most = 0;
    const kept = () => (s.ws.frag ? s.ws.frag.parts.length : 0);
    if (oneRead) s.wire.emit('data', Buffer.concat(new Array(20000).fill(empty)));
    else {
      for (let i = 0; i < 20000 && s.ws.frag !== null; i++) {
        s.wire.emit('data', empty);
        most = Math.max(most, kept());
      }
    }
    assert.deepEqual([s.got.length, s.wire.closeCode(), s.closed(), kept()], [0, 1009, 1, 0], `one read: ${oneRead}`);
    assert.ok(most <= WS.MAX_FRAMES, `kept ${most} frames`);
    s.wire.emit('data', frame(0x2, [9]));
    assert.equal(s.got.length, 0, 'nothing read after');
  }
});

test('pings: at most MAX_PINGS_PER_S in a second are answered; one more fails the socket with 1008', () => {
  const realNow = Date.now;
  let t = 1_000_000;
  Date.now = () => t;
  try {
    const N = WS.MAX_PINGS_PER_S;
    assert.equal(N, 8);
    const pings = (n) => Buffer.concat(Array.from({ length: n }, (_, i) => frame(0x9, [i])));
    // N in one second: each answered with its bytes; N more in the next second too; messages go on
    const ok = open();
    ok.wire.emit('data', pings(N));
    assert.deepEqual(ok.wire.frames().map((f) => [f.op, [...f.payload]]), Array.from({ length: N }, (_, i) => [0xa, [i]]));
    t += 999;
    ok.wire.emit('data', frame(0x2, [1]));
    t += 1;
    ok.wire.emit('data', pings(N));
    ok.wire.emit('data', frame(0x2, [2]));
    assert.deepEqual([ok.wire.frames().length, ok.wire.closeCode(), ok.closed()], [2 * N, null, 0]);
    assert.deepEqual(ok.got.map((m) => [...m.data]), [[1], [2]]);
    // N + 1 in one read: N pongs, then the close (1008); nothing after it is read or answered
    const flood = open();
    flood.wire.emit('data', Buffer.concat([pings(N + 1), frame(0x2, [9]), frame(0x9, [])]));
    assert.deepEqual(flood.wire.frames().map((f) => f.op), [...new Array(N).fill(0xa), 0x8]);
    assert.deepEqual([flood.wire.closeCode(), flood.closed(), flood.wire.writableEnded, flood.got.length], [1008, 1, true, 0]);
    // the one more at the second's last ms, a ping a read
    const late = open();
    for (let i = 0; i < N; i++) late.wire.emit('data', frame(0x9, []));
    t += 999;
    late.wire.emit('data', frame(0x9, []));
    assert.deepEqual([late.wire.closeCode(), late.closed()], [1008, 1]);
    // the number from the limits given, MAX_PINGS_PER_S's default when they have none
    const two = open({ ...WS, MAX_PINGS_PER_S: 2 });
    two.wire.emit('data', pings(3));
    assert.deepEqual([two.wire.frames().map((f) => f.op), two.wire.closeCode()], [[0xa, 0xa, 0x8], 1008]);
    const { MAX_PINGS_PER_S, ...none } = WS;
    const dflt = open(none);
    dflt.wire.emit('data', pings(N));
    assert.equal(dflt.wire.closeCode(), null);
    dflt.wire.emit('data', frame(0x9, []));
    assert.equal(dflt.wire.closeCode(), 1008);
    // a pong from the phone is not a ping: never answered, never counted as one
    const pongs = open();
    pongs.wire.emit('data', Buffer.concat(Array.from({ length: 3 * N }, () => frame(0xa, []))));
    pongs.wire.emit('data', pings(N));
    assert.deepEqual([pongs.wire.frames().length, pongs.wire.closeCode()], [N, null]);
  } finally {
    Date.now = realNow;
  }
});

test('pongs: at most MAX_PONGS_PER_S in a second are read; one more fails the socket with 1008', () => {
  const realNow = Date.now;
  let t = 1_000_000;
  Date.now = () => t;
  try {
    const N = WS.MAX_PONGS_PER_S;
    assert.ok(N >= 20, 'far above a phone\'s keep-alive: seconds apart');
    const pongs = (n) => Buffer.concat(Array.from({ length: n }, () => frame(0xa, [])));
    // N in one second and N in the next: none answered, messages go on
    const ok = open();
    ok.wire.emit('data', pongs(N));
    t += 1000;
    ok.wire.emit('data', pongs(N));
    ok.wire.emit('data', frame(0x2, [2]));
    assert.deepEqual([ok.wire.frames().length, ok.closed(), ok.got.map((m) => [...m.data])], [0, 0, [[2]]]);
    // one more: closed, and nothing after it is read
    const flood = open();
    flood.wire.emit('data', Buffer.concat([pongs(N + 1), frame(0x2, [9])]));
    assert.deepEqual([flood.wire.frames().map((f) => f.op), flood.wire.closeCode(), flood.closed(), flood.got.length], [[0x8], 1008, 1, 0]);
    // the one more at the second's last ms; the number from the limits given, else its default
    const late = open({ ...WS, MAX_PONGS_PER_S: 2 });
    late.wire.emit('data', pongs(2));
    t += 999;
    late.wire.emit('data', pongs(1));
    assert.deepEqual([late.wire.closeCode(), late.closed()], [1008, 1]);
    const { MAX_PONGS_PER_S, ...none } = WS;
    const dflt = open(none);
    dflt.wire.emit('data', pongs(N));
    assert.equal(dflt.wire.closeCode(), null);
    dflt.wire.emit('data', pongs(1));
    assert.equal(dflt.wire.closeCode(), 1008);
  } finally {
    Date.now = realNow;
  }
});

test('a socket the host closes is read on for the phone\'s answer, for at most MAX_CLOSING bytes; more and it is cut', () => {
  // what a phone had on its way: its messages of the last 10 s, then its answer to the close
  const input = frame(0x2, new Array(31).fill(1));
  const a = open();
  a.ws.close(4013);
  for (let i = 0; i < 330; i++) a.wire.emit('data', input);
  assert.deepEqual([a.got.length, a.closed(), a.wire.destroyed], [0, 0, false]);
  a.wire.emit('data', close(4013));
  assert.deepEqual([a.closed(), a.wire.writableEnded, a.wire.destroyed], [1, true, false]);
  // up to the limit, in any pieces; then cut, and nothing of the rest is looked at
  for (const size of [6, 500, 4096]) {
    const b = open();
    b.ws.close(4007);
    const all = Buffer.concat(new Array(Math.ceil((WS.MAX_CLOSING + size) / 6)).fill(frame(0x2, [])));
    let sent = 0;
    for (; sent + size <= WS.MAX_CLOSING; sent += size) b.wire.emit('data', all.subarray(sent, sent + size));
    assert.deepEqual([b.wire.destroyed, b.closed()], [false, 0], `${size}`);
    b.wire.emit('data', all.subarray(sent, sent + size));
    assert.deepEqual([b.wire.destroyed, b.closed()], [true, 1], `${size}`);
    b.wire.emit('data', frame(0x2, [1]));
    assert.deepEqual([b.closed(), b.got.length], [1, 0]);
  }
  // one read far over the limit costs no more than the one before it: its frames are not walked
  const c = open();
  c.ws.close(4007);
  let looked = 0;
  const walk = c.ws._frame.bind(c.ws);
  c.ws._frame = (...x) => (looked++, walk(...x));
  c.wire.emit('data', Buffer.concat(new Array(10000).fill(frame(0x2, []))));
  assert.deepEqual([looked, c.wire.destroyed, c.closed()], [0, true, 1]);
});

test('text that is not UTF-8 fails with 1007', () => {
  const { wire, got } = open();
  wire.emit('data', frame(0x1, [0xc3, 0x28]));
  assert.deepEqual([got.length, wire.closeCode()], [0, 1007]);
});

test('the close handshake: the phone closes (answered with its code, then the end); bad close frames fail', () => {
  const a = open();
  a.wire.emit('data', close(1000, 'bye'));
  assert.deepEqual(a.wire.frames().map((f) => [f.op, [...f.payload]]), [[0x8, [0x03, 0xe8]]]);
  assert.deepEqual([a.wire.writableEnded, a.closed()], [true, 1]);
  a.ws.send(Uint8Array.from([1]));
  a.ws.close(1000);
  assert.equal(a.wire.frames().length, 1, 'nothing after');
  const empty = open();
  empty.wire.emit('data', frame(0x8, []));
  assert.deepEqual(empty.wire.frames().map((f) => [f.op, f.payload.length]), [[0x8, 0]], 'no code: answered with none');
  for (const [what, bytes, code] of [
    ['one byte', frame(0x8, [3]), 1002], ['1005', close(1005), 1002], ['999', close(999), 1002], ['1016', close(1016), 1002],
    ['5000', close(5000), 1002], ['1015', close(1015), 1002], ['1004', close(1004), 1002], ['a reason that is not UTF-8', Buffer.concat([frame(0x8, [0x03, 0xe8, 0xff])]), 1007],
  ]) {
    const x = open();
    x.wire.emit('data', bytes);
    assert.equal(x.wire.closeCode(), code, what);
  }
  for (const ok of [1001, 1012, 1014, 3000, 4999]) {
    const x = open();
    x.wire.emit('data', close(ok));
    assert.equal(x.wire.closeCode(), ok, String(ok));
  }
  const ended = open();
  ended.wire.emit('end');                                   // the phone went without a close frame
  assert.deepEqual([ended.wire.writableEnded, ended.closed()], [true, 1]);
});

test('the host closes: its code, the phone\'s answer awaited, cut after CLOSE_MS; onClose once', async () => {
  const limits = { ...WS, CLOSE_MS: 20 };
  const a = open(limits);
  a.ws.close(4003);
  a.ws.close(1000);
  a.ws.send(Uint8Array.from([1]));
  assert.deepEqual(a.wire.frames().map((f) => f.op), [0x8], 'one close frame, nothing after it');
  assert.equal(a.wire.closeCode(), 4003);
  a.wire.emit('data', frame(0x2, [1]));
  assert.equal(a.got.length, 0, 'messages after its close are not read');
  a.wire.emit('data', frame(0x9, [1]));
  assert.equal(a.wire.frames().length, 1, 'nor pings answered');
  assert.equal(a.closed(), 0);
  a.wire.emit('data', close(4003));
  assert.deepEqual([a.wire.frames().length, a.wire.writableEnded, a.closed()], [1, true, 1], 'answered: the end');
  const b = open(limits);
  b.ws.close(1012);
  await new Promise((r) => setTimeout(r, 60));
  assert.deepEqual([b.wire.destroyed, b.closed()], [true, 1], 'no answer: cut');
  b.wire.emit('close');
  assert.equal(b.closed(), 1, 'once');
});

test('a phone that does not read is dropped once more than MAX_BUFFERED bytes wait', () => {
  const { wire, ws, closed } = open({ ...WS, MAX_BUFFERED: 1000 });
  ws.send(new Uint8Array(100));
  wire.writableLength = 1000;
  ws.send(new Uint8Array(100));
  assert.deepEqual([wire.destroyed, closed()], [false, 0], 'at the limit');
  wire.writableLength = 1001;
  ws.send(new Uint8Array(100));
  assert.deepEqual([wire.destroyed, closed()], [true, 1]);
  ws.send(new Uint8Array(100));
  assert.equal(wire.out.length, 3, 'nothing written after');
});

test('a socket gone before its start: closed at once', () => {
  const wire = new Wire();
  let closed = 0;
  const ws = new ServerSocket(wire, { onMessage: () => assert.fail('no message'), onClose: () => closed++ });
  wire.destroyed = true;
  ws.start(frame(0x2, [1]));
  assert.equal(closed, 1);
});
