// The load test's phones (load/load.mjs, design/MATCH_SERVER.txt LOAD TEST): honest phones over
// real WebSockets, each a seeded random player that walks, turns and fires at the protocol's own
// rates (TIMING): input_batch ticks per INPUT, sent with the lead of a phone right next to the
// server, a PONG for each PING, a PING every 2 s. Everything they send and get is counted; a
// SNAPSHOT is read only as far as its tick (the rest is what a phone draws).
import { BTN, C as CT, MAX_INPUT_TICKS, MODE, PHASE, PROTO, S, decodeServer, encodeClient, q } from '../src/core/codec.js';
import { NUMBERS_V } from '../src/core/gen/weapons.js';

export const TICK_MS = 1000 / 60;
const OFFS = 30;                                  // snapshots the phone's clock looks back over
const TAU = Math.PI * 2;
const NO_GUN = 255;

/** A small seeded random source (the same seed plays the same inputs). */
export function mulberry32(seed) {
  let a = seed | 0;
  return () => {
    a = (a + 0x6d2b79f5) | 0;
    let t = Math.imul(a ^ (a >>> 15), 1 | a);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

/** A WebSocket frame's bytes around a payload of n (a phone's frames carry a 4-byte mask). */
export const frameUp = (n) => n + (n < 126 ? 6 : n < 65536 ? 8 : 14);
export const frameDown = (n) => n + (n < 126 ? 2 : n < 65536 ? 4 : 10);

/** What a phone counts; the load test starts a window by zeroing it. */
function counts() {
  return { up: 0, upBytes: 0, upFrames: 0, down: 0, downBytes: 0, downFrames: 0, snaps: 0, missed: 0, qLate: 0, qEarly: 0, qEmpty: 0 };
}

export class Phone {
  /**
   * url: the room's ws:// address; ticket: its signed ticket; seed: the random player's; batch:
   * ticks per INPUT (0: WELCOME's input_batch); spots: how many snapshot arrival times the window
   * keeps at most.
   */
  constructor({ url, ticket, slot, seed, batch = 0, spots = 4096 }) {
    this.url = url;
    this.ticket = ticket;
    this.slot = slot;
    this.batch = batch;
    this.rand = mulberry32(seed);
    this.ws = null;
    this.welcome = null;
    this.D = 0;
    this.b = 2;
    this.phase = -1;
    this.round = null;
    this.kick = null;
    this.result = null;
    this.code = null;
    this.errors = 0;
    // the room's clock as this phone sees it: tick = (now - off) x 60 / 1000, off the least
    // (arrival - tick x 1000 / 60) of its last OFFS snapshots, so one late snapshot does not hold
    // it back (a phone keeps a smoothed clock: TIMING); set again when the room says early
    this.offs = new Float64Array(OFFS);
    this.nOffs = 0;
    this.off = 0;
    this.lastSnap = -1;
    this.sentSeq = 0;
    this.pingAt = 0;
    this.c = counts();
    // the window's snapshots: when each came (ms) and its tick
    this.at = new Float64Array(spots);
    this.tk = new Float64Array(spots);
    this.nSpots = 0;
    this.keepSpots = false;
    // the random player
    this.yaw = this.rand() * TAU;
    this.pitch = 0;
    this.mx = 0;
    this.my = 0;
    this.turn = 0;
    this.pitchTo = 0;
    this.sprint = false;
    this.ads = false;
    this.changeIn = 0;
    this.fireLeft = 0;
  }

  /** Opens the socket; resolves once it is open (rejects when it cannot). */
  open() {
    return new Promise((resolve, reject) => {
      const ws = new WebSocket(this.url);
      ws.binaryType = 'arraybuffer';
      this.ws = ws;
      ws.onopen = () => resolve();
      ws.onerror = () => reject(new Error(`no socket for slot ${this.slot}`));
      ws.onmessage = (e) => this._got(new Uint8Array(e.data), performance.now());
      ws.onclose = (e) => {
        this.code = e.code;
      };
    });
  }

  get live() {
    return this.welcome !== null && this.code === null && this.ws.readyState === 1;
  }

  send(msg) {
    if (this.ws.readyState !== 1) return;
    const bytes = encodeClient(msg);
    this.ws.send(bytes);
    this.c.up++;
    this.c.upBytes += bytes.length;
    this.c.upFrames += frameUp(bytes.length);
  }

  hello() {
    this.send({ type: CT.HELLO, proto: PROTO, numbers: NUMBERS_V, ticket: this.ticket });
  }

  ready() {
    this.send({ type: CT.READY, ready: 1 });
  }

  leave() {
    this.send({ type: CT.LEAVE });
  }

  close() {
    try {
      this.ws.close(1000);
    } catch {
      // gone already
    }
  }

  /** A new window: the counts from zero, the snapshot arrivals kept (or not). */
  window(keep) {
    this.c = counts();
    this.nSpots = 0;
    this.keepSpots = keep;
  }

  /**
   * The window's snapshots as this phone got them, added to seen ({late, gaps, shift}: lists):
   * late, how much later each came than the best of the second before it (what a phone's buffer
   * sees: arrival - tick x 1000 / 60, against its lowest in the 60 ticks before); gaps, the ms
   * between two snapshots; shift, how far the room's clock fell back against this phone's over
   * the window (ms: a stall the room skips moves its clock by the skipped ticks, TIMING; the best
   * of the last second against the best of the first). Measured against the best of the whole
   * window instead, every snapshot after a skip would look late.
   */
  arrivals(seen) {
    const n = this.nSpots, at = this.at, tk = this.tk;
    if (n === 0) return;
    const off = (i) => at[i] - tk[i] * TICK_MS;
    for (let i = 0; i < n; i++) {
      let best = off(i);
      for (let k = i - 1; k >= 0 && tk[k] >= tk[i] - 60; k--) best = Math.min(best, off(k));
      seen.late.push(off(i) - best);
      if (i > 0) seen.gaps.push(at[i] - at[i - 1]);
    }
    const bestIn = (from, to) => {
      let best = Infinity;
      for (let i = 0; i < n; i++) if (tk[i] >= from && tk[i] <= to) best = Math.min(best, off(i));
      return best;
    };
    seen.shift.push(bestIn(tk[n - 1] - 60, tk[n - 1]) - bestIn(tk[0], tk[0] + 60));
  }

  _got(bytes, now) {
    this.c.down++;
    this.c.downBytes += bytes.length;
    this.c.downFrames += frameDown(bytes.length);
    const type = bytes[0];
    if (type === S.SNAPSHOT) {
      const tick = bytes[1] + bytes[2] * 0x100 + bytes[3] * 0x10000 + bytes[4] * 0x1000000;
      this.c.snaps++;
      if (this.lastSnap >= 0 && tick - this.lastSnap > this.welcome.snapEvery) {
        this.c.missed += (tick - this.lastSnap) / this.welcome.snapEvery - 1;
      }
      this.lastSnap = tick;
      this.phase = bytes[10];
      // byte 9: this phone's ticks the room holds (0: the next tick's input is not there yet),
      // and whether some came late or early since the last snapshot
      if (bytes[9] & 0x20) this.c.qLate++;
      if (bytes[9] & 0x40) this.c.qEarly++;
      if ((bytes[9] & 0x1f) === 0) this.c.qEmpty++;
      this._clock(now - tick * TICK_MS, (bytes[9] & 0x40) !== 0);
      if (this.keepSpots && this.nSpots < this.at.length) {
        this.at[this.nSpots] = now;
        this.tk[this.nSpots++] = tick;
      }
      return;
    }
    const m = decodeServer(bytes);
    switch (m.type) {
      case S.WELCOME:
        this.welcome = m;
        this.D = m.tick + 1 - m.nextSeq;
        this.b = this.batch || m.inputBatch;
        this._clock(now - m.tick * TICK_MS, true);
        this.sentSeq = m.nextSeq - 1;
        this.pingAt = now + (this.slot % 120) * TICK_MS;     // the phones' PINGs spread over 2 s
        break;
      case S.PING:
        this.send({ type: CT.PONG, time: m.time });
        break;
      case S.ROUND:
        this.round = m;
        this.phase = m.phase;
        // 1 v 1: the picker picks the first gun it may in a pick round's PREP
        if (m.phase === PHASE.PREP && this.welcome?.mode === MODE.SOLO && m.picker === this.welcome.you && m.gun === NO_GUN) {
          const gun = Math.max(0, Math.clz32(1) - Math.clz32(m.pickMask & -m.pickMask));
          if (m.pickMask) this.send({ type: CT.PICK, gun });
        }
        break;
      case S.KICK:
        this.kick = m.reason;
        break;
      case S.RESULT:
        this.result = m;
        break;
      case S.ERROR:
        this.errors++;
        break;
      default:
        break;
    }
  }

  /** A snapshot's (or WELCOME's) offset: the clock's from the earliest of the last OFFS; anew when reset. */
  _clock(off, reset) {
    if (reset) this.nOffs = 0;
    this.offs[this.nOffs++ % OFFS] = off;
    let best = Infinity;
    for (let i = Math.min(this.nOffs, OFFS) - 1; i >= 0; i--) if (this.offs[i] < best) best = this.offs[i];
    this.off = best;
  }

  /**
   * The phone's 60 Hz clock (the load test calls it about every 1/60 s): when its turn in the batch
   * has come, the INPUT of the ticks up to the room's tick now + its lead (input_batch + 2: the
   * queue the room holds stays between 2 and input_batch + 2 ticks); a PING every 2 s. After a
   * stall the missed ticks are not sent (TIMING).
   */
  pump(now) {
    if (!this.live) return;
    if (now >= this.pingAt) {
      this.pingAt = now + 2000;
      this.send({ type: CT.PING, time: Math.floor(now) >>> 0 });
    }
    const T = Math.floor((now - this.off) / TICK_MS);
    const b = this.b;
    const target = T + b + 2 - this.D;           // the last seq the room should hold by now
    const due = target - this.sentSeq;
    if (due < b || (due < 2 * b && (T + this.slot) % b !== 0)) return;   // the phones' INPUTs spread over b ticks
    let first = this.sentSeq + 1;
    if (target - first + 1 > MAX_INPUT_TICKS) first = target - b + 1;
    const ticks = [];
    for (let s = first; s <= target; s++) ticks.push(this._tick());
    const view = Math.max(0, this.lastSnap - 2 * this.welcome.snapEvery);
    this.send({ type: CT.INPUT, count: ticks.length, seq: first >>> 0, viewTick: view >>> 0, viewFrac: 0, ticks });
    this.sentSeq = target;
  }

  /** One tick of the random player: walks a while one way, turns, aims a little up or down, fires in bursts. */
  _tick() {
    const r = this.rand;
    if (--this.changeIn <= 0) {
      this.changeIn = 30 + Math.floor(r() * 90);
      const a = r() * TAU, len = r() < 0.2 ? 0 : 0.5 + r() * 0.5;
      this.mx = Math.sin(a) * len;
      this.my = Math.cos(a) * len;
      this.turn = ((r() - 0.5) * 4) / 60;          // up to 2 radians a second
      this.pitchTo = (r() - 0.5) * 0.6;
      this.sprint = r() < 0.3;
      this.ads = r() < 0.3;
    }
    this.yaw += this.turn;
    this.pitch += (this.pitchTo - this.pitch) * 0.1;
    let buttons = 0;
    if (this.phase === PHASE.FIGHT) {
      if (this.fireLeft > 0) this.fireLeft--;
      else if (r() < 0.02) this.fireLeft = 10 + Math.floor(r() * 50);
      if (this.fireLeft > 0) buttons |= BTN.FIRE;
      if (this.ads) buttons |= BTN.ADS;
      if (r() < 0.004) buttons |= BTN.JUMP;
      if (r() < 0.002) buttons |= BTN.RELOAD;
    }
    if (this.sprint && !(buttons & BTN.FIRE)) buttons |= BTN.SPRINT;
    return {
      mx: q.stick8(this.mx), my: q.stick8(this.my), yaw: q.yaw16(this.yaw), pitch: q.pitch16(this.pitch),
      buttons, hand: 0, stance: 0,
    };
  }
}
