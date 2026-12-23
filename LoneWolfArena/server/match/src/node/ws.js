// The Node host's WebSocket server side (RFC 6455), written on node:crypto with no dependency
// (design/MATCH_SERVER.txt, HOSTS AND STORAGE). Only what the match protocol needs: a phone's
// messages (masked, binary or text, maybe in fragments), ping and pong, the close handshake, and
// binary messages to the phone. No extension (permessage-deflate is declined by not answering it)
// and no subprotocol.
//
// Bounded per socket: a message of at most MAX_MESSAGE bytes in at most MAX_FRAMES frames is read
// (more closes it with 1009; the room's own limits are far below: LIMITS; a phone sends every
// message in one frame), at most MAX_PINGS_PER_S pings in any one second are answered and at most
// MAX_PONGS_PER_S pongs read (one more closes it with 1008: they cost time on the one thread every
// room runs on, and the room's message bucket never sees them; a phone's keep-alive pings or pongs
// are seconds apart), once the host closes it at most MAX_CLOSING bytes are still read (what was on
// its way and the phone's answer; more and it is cut), and at most MAX_BUFFERED bytes wait to go out
// to a phone that does not read (more and the socket is dropped; the phone comes back: RECONNECT).
import { createHash } from 'node:crypto';

export const WS = {
  MAX_MESSAGE: 4096,            // bytes of one message from a phone (all its fragments), at most
  MAX_FRAMES: 16,               // frames of one message (its first and its continuations), at most
  MAX_PINGS_PER_S: 8,           // pings answered in one second (from its first ping), at most
  MAX_PONGS_PER_S: 100,         // pongs read in one second (from its first pong), at most
  MAX_CLOSING: 16384,           // bytes read once the host has closed the socket, at most
  MAX_BUFFERED: 512 * 1024,     // bytes waiting to go out to one phone, at most
  CLOSE_MS: 3000,               // a closing socket is cut after this, answered or not
};

const GUID = '258EAFA5-E914-47DA-95CA-C5AB0DC85B11';
const OPEN = 0, CLOSING = 1, CLOSED = 2;
const utf8 = new TextDecoder('utf-8', { fatal: true });

/** Sec-WebSocket-Accept for a Sec-WebSocket-Key. */
export function acceptKey(key) {
  return createHash('sha1').update(key + GUID).digest('base64');
}

const tokens = (v) => String(v ?? '').toLowerCase().split(',').map((t) => t.trim());

/**
 * An upgrade request checked (node:http's IncomingMessage): {accept} to answer it, or the refusal
 * {status, headers, body}.
 */
export function checkUpgrade(req) {
  if (req.method !== 'GET') return { status: 405, headers: { allow: 'GET' }, body: 'GET only' };
  const h = req.headers;
  if (!tokens(h.upgrade).includes('websocket') || !tokens(h.connection).includes('upgrade')) {
    return { status: 426, headers: {}, body: 'websocket only' };
  }
  if (h['sec-websocket-version'] !== '13') return { status: 426, headers: { 'sec-websocket-version': '13' }, body: 'version 13 only' };
  const key = h['sec-websocket-key'];
  if (typeof key !== 'string' || !/^[A-Za-z0-9+/]{22}==$/.test(key)) return { status: 400, headers: {}, body: 'bad key' };   // 16 bytes
  return { accept: acceptKey(key) };
}

/** The 101 answer that makes the connection a WebSocket. */
export const switching = (accept) =>
  `HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: ${accept}\r\n\r\n`;

/** Counts frames by the second (from its first one). */
class PerSecond {
  constructor() {
    this.at = 0;                    // when the second's first one came (ms) ..
    this.n = 0;                     // .. and those since
  }

  /** One more: whether the second now has more than max. */
  over(max) {
    const t = Date.now();
    if (t - this.at >= 1000 || t < this.at) {
      this.at = t;
      this.n = 0;
    }
    return ++this.n > max;
  }
}

/** A close code a peer may send (RFC 6455 7.4, and 1012 to 1014 as registered since). */
const peerCode = (c) => (c >= 1000 && c <= 1014 && c !== 1004 && c !== 1005 && c !== 1006) || (c >= 3000 && c <= 4999);

/**
 * One WebSocket over a socket node:http upgraded. onMessage(data, text): a whole message (a
 * Uint8Array, or the string of a text one); onClose(): once, when the socket is done (closed by
 * either side, failed or cut). After the 101 answer, the host calls start(head) with the bytes
 * that came with the request.
 */
export class ServerSocket {
  constructor(socket, { onMessage, onClose, limits = WS }) {
    this.socket = socket;
    this.onMessage = onMessage;
    this.onClose = onClose;
    this.limits = limits;
    this.state = OPEN;
    this.done = false;
    this.buf = null;                // bytes come in and not read yet
    this.frag = null;               // a message in fragments: {text, parts (its frames), len}
    this.pings = new PerSecond();
    this.pongs = new PerSecond();
    this.closing = 0;               // bytes come in since the host closed it
    this.timer = null;
    socket.setNoDelay(true);
    socket.on('data', (d) => this._data(d));
    socket.on('end', () => this._end());
    socket.on('error', () => {});   // ('close' follows)
    socket.on('close', () => {
      clearTimeout(this.timer);
      this._gone();
    });
  }

  start(head) {
    if (this.socket.destroyed) return this._gone();       // gone before it started
    if (head && head.length) this._data(head);
  }

  /** A binary message to the phone (dropped once closing). */
  send(bytes) {
    if (this.state === OPEN) this._write(0x2, bytes);
  }

  /** Closes with this code (the close handshake; cut after CLOSE_MS). */
  close(code = 1000) {
    if (this.state !== OPEN) return;
    this.state = CLOSING;
    const p = Buffer.allocUnsafe(2);
    p.writeUInt16BE(code, 0);
    this._write(0x8, p);
    this._cutLater();
  }

  _write(op, payload) {
    const s = this.socket;
    if (s.destroyed || s.writableEnded) return;
    const n = payload.length;
    const h = n < 126 ? 2 : n < 65536 ? 4 : 10;
    const out = Buffer.allocUnsafe(h + n);
    out[0] = 0x80 | op;
    if (h === 2) out[1] = n;
    else if (h === 4) {
      out[1] = 126;
      out.writeUInt16BE(n, 2);
    } else {
      out[1] = 127;
      out.writeUInt32BE(0, 2);
      out.writeUInt32BE(n, 6);
    }
    out.set(payload, h);
    s.write(out);
    if (s.writableLength > this.limits.MAX_BUFFERED) s.destroy();     // a phone that does not read
  }

  _cutLater() {
    if (this.timer) return;
    this.timer = setTimeout(() => this.socket.destroy(), this.limits.CLOSE_MS);
    this.timer.unref?.();
  }

  /** Fails the connection (RFC 6455 7.1.7): a close frame with the code, and the end. */
  _fail(code) {
    if (this.state === OPEN) {
      this.state = CLOSING;
      const p = Buffer.allocUnsafe(2);
      p.writeUInt16BE(code, 0);
      this._write(0x8, p);
    }
    this._finish();
  }

  /** Reads no more; the TCP connection ends (the server ends first: RFC 6455 7.1.1). */
  _finish() {
    this.state = CLOSED;
    this.buf = null;
    this.frag = null;
    if (!this.socket.destroyed) this.socket.end();
    this._cutLater();
    this._gone();
  }

  _end() {
    if (this.state !== CLOSED) this._finish();     // the peer ended without a close frame
  }

  _gone() {
    if (this.done) return;
    this.done = true;
    this.state = CLOSED;
    this.onClose();
  }

  _data(chunk) {
    if (this.state === CLOSED) return;
    if (this.state === CLOSING && (this.closing += chunk.length) > (this.limits.MAX_CLOSING ?? WS.MAX_CLOSING)) {
      this.socket.destroy();                            // ('close' follows)
      return;
    }
    const b = this.buf ? Buffer.concat([this.buf, chunk]) : chunk;
    let at = 0;
    for (;;) {
      const used = this._frame(b, at);
      if (used <= 0) break;
      at += used;
      if (this.state === CLOSED) return;
    }
    if (this.state === CLOSED) return;
    if (at >= b.length) this.buf = null;
    else this.buf = b === chunk ? Buffer.from(b.subarray(at)) : b.subarray(at);   // (a chunk is copied: never hold all of it)
  }

  /** Reads the frame at b[at]: the bytes it took, 0 when it is not all here yet, -1 when failed. */
  _frame(b, at) {
    const left = b.length - at;
    if (left < 2) return 0;
    const b0 = b[at], b1 = b[at + 1];
    const fin = (b0 & 0x80) !== 0, op = b0 & 0x0f;
    let len = b1 & 0x7f, h = 2;
    if (len === 126) {
      if (left < 4) return 0;
      len = b.readUInt16BE(at + 2);
      h = 4;
    } else if (len === 127) {
      if (left < 10) return 0;
      const hi = b.readUInt32BE(at + 2);
      if (hi >= 0x80000000) return this._fail(1002), -1;
      len = hi > 0 ? Infinity : b.readUInt32BE(at + 6);
      h = 10;
    }
    if ((b0 & 0x70) !== 0 || (b1 & 0x80) === 0) return this._fail(1002), -1;   // reserved bits; a phone's frame is masked
    const control = op >= 0x8;
    if (control ? !fin || len > 125 || op > 0xa : op > 0x2) return this._fail(1002), -1;
    if (!control) {
      if ((op === 0) !== (this.frag !== null)) return this._fail(1002), -1;    // a continuation only inside a message
      if ((this.frag ? this.frag.len : 0) + len > this.limits.MAX_MESSAGE) return this._fail(1009), -1;
      // its frames are counted too, empty ones as well: each is kept until the message is whole
      if (this.frag && this.frag.parts.length >= this.limits.MAX_FRAMES) return this._fail(1009), -1;
    }
    if (left < h + 4 + len) return 0;
    const m = at + h;
    const p = Buffer.allocUnsafe(len);
    for (let i = 0; i < len; i++) p[i] = b[m + 4 + i] ^ b[m + (i & 3)];
    const used = h + 4 + len;
    if (control) this._control(op, p);
    else if (this.state === OPEN) this._piece(op, fin, p);
    return used;
  }

  _piece(op, fin, p) {
    if (op !== 0) {
      if (fin) return this._message(op === 0x1, p);
      this.frag = { text: op === 0x1, parts: [p], len: p.length };
      return;
    }
    const f = this.frag;
    f.parts.push(p);
    f.len += p.length;
    if (!fin) return;
    this.frag = null;
    this._message(f.text, Buffer.concat(f.parts, f.len));
  }

  _message(text, p) {
    if (!text) return this.onMessage(new Uint8Array(p.buffer, p.byteOffset, p.length), false);
    let s;
    try {
      s = utf8.decode(p);
    } catch {
      return this._fail(1007);
    }
    this.onMessage(s, true);
  }

  _control(op, p) {
    if (op === 0x9) {
      if (this.state !== OPEN) return;
      // a ping: pong with its bytes, at most MAX_PINGS_PER_S in a second (a flood fails the socket)
      if (this.pings.over(this.limits.MAX_PINGS_PER_S ?? WS.MAX_PINGS_PER_S)) return this._fail(1008);
      this._write(0xa, p);
      return;
    }
    if (op === 0xa) {
      // a pong: nothing to do, but a flood of them fails the socket too
      if (this.pongs.over(this.limits.MAX_PONGS_PER_S ?? WS.MAX_PONGS_PER_S)) this._fail(1008);
      return;
    }
    // close: its code (if any) checked, answered with the same code, and the end
    if (p.length === 1) return this._fail(1002);
    if (p.length >= 2) {
      if (!peerCode(p.readUInt16BE(0))) return this._fail(1002);
      try {
        utf8.decode(p.subarray(2));
      } catch {
        return this._fail(1007);
      }
    }
    if (this.state === OPEN) {
      this.state = CLOSING;
      this._write(0x8, p.subarray(0, Math.min(2, p.length)));
    }
    this._finish();
  }
}
