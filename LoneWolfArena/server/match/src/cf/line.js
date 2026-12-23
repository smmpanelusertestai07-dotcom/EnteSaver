// The phones' lines of a room's object (room_do.js), from the moment it takes one until that line is gone.
//
// A line that this host has closed is over: nothing of what still comes from it is read. It is counted, though: a phone
// answers a close within a round trip, and what it had under way by then is borne (STRAYS messages, a long one counted
// once more for each STRAY_PART). Past that the listener throws, and with that the runtime ends this one line; the
// match and every other line go on. For this the object takes its lines with accept(), each with its own listeners (an
// object that plays is awake anyway: its clock runs), and what is still there after the match goes with the object
// itself (room_do.js end).

/** Messages borne from a closed line: a phone that was cut off for ten seconds sends about that many at once. */
export const STRAYS = 400;
export const STRAY_PART = 16384;

/** The lines a room keeps that are not gone yet, those it has closed with them: from one address, and in all. */
export const PLACE_LINES = 100;
export const ROOM_LINES = 500;

export function send(ws, bytes) {
  try {
    ws.send(bytes);
  } catch {
    // closed already
  }
}

export function close(ws, code, reason = '') {
  try {
    ws.close(code, reason);
  } catch {
    // closed already
  }
}

/** Listens to a line from here on: its messages as ArrayBuffers (a text frame as a string), then its end. */
export function hear(ws, { message, closed, error }) {
  ws.binaryType = 'arraybuffer';
  ws.accept();
  ws.addEventListener('message', (e) => message(e.data));
  ws.addEventListener('close', (e) => closed(e.code, e.reason, e.wasClean));
  ws.addEventListener('error', (e) => error(e.error));
}

/** Counts a message of a line that is over ({strays}); one too many throws, which ends the line (above). */
export function stray(line, msg) {
  line.strays += 1 + Math.floor((typeof msg === 'string' ? msg.length : msg.byteLength) / STRAY_PART);
  if (line.strays > STRAYS) throw new Error('wa-match: a closed line that went on is ended');
}

/**
 * Where a line comes from, as a number (FNV-1a; 0: not known): its address, an IPv6 one by its first 48 bits. In memory
 * only, and never written down.
 */
export function placeOf(ip) {
  const text = typeof ip !== 'string' ? '' : ip.includes(':') ? ip.split(':').slice(0, 3).join(':') : ip;
  let h = 0x811c9dc5;
  for (let i = 0; i < text.length; i++) h = Math.imul(h ^ text.charCodeAt(i), 0x01000193);
  return text === '' ? 0 : h >>> 0 || 1;
}

/** The lines of one object that are not gone yet. */
export class Lines {
  constructor() {
    this.all = new Map();                           // socket -> {place, colo, rtt, over (closed by this host), strays}
    this.places = new Map();                        // place -> how many of them
  }

  get size() {
    return this.all.size;
  }

  get(ws) {
    return this.all.get(ws);
  }

  /** Whether no more lines are taken from there. */
  full(place) {
    return this.all.size >= ROOM_LINES || (this.places.get(place) ?? 0) >= PLACE_LINES;
  }

  /** One more; line: what the Worker saw of it (net.js lineOf). */
  add(ws, place, { colo, rtt }) {
    this.all.set(ws, { place, colo, rtt, over: false, strays: 0 });
    this.places.set(place, (this.places.get(place) ?? 0) + 1);
  }

  /** This host closes it. */
  shut(ws, code, reason) {
    const line = this.all.get(ws);
    if (line) line.over = true;
    close(ws, code, reason);
  }

  /** Whether a message is read: one of a line that is over is not, only counted (stray). */
  reads(ws, msg) {
    const line = this.all.get(ws);
    if (!line) return false;
    if (!line.over) return true;
    stray(line, msg);
    return false;
  }

  /** It is gone. */
  gone(ws) {
    const line = this.all.get(ws);
    if (!line) return;
    this.all.delete(ws);
    const n = this.places.get(line.place) - 1;
    if (n > 0) this.places.set(line.place, n);
    else this.places.delete(line.place);
  }
}
