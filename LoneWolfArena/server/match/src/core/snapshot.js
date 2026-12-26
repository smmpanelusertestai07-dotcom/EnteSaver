// SNAPSHOT 0x82 (design/MATCH_SERVER.txt) as the room sends it: YOUR STATE and the others as a
// phone reads them (meOf, otherOf: the values), and a writer that puts a snapshot's bytes together
// straight from the room's state. They are the very bytes codec.js's encodeServer gives for the same
// message (test/snapshot.test.mjs holds the two together), without building it: at 100 players a
// room sends 2,000 snapshots a second with up to 99 others each, so every fighter's 14 bytes are
// made once per snapshot tick and copied into each snapshot that carries it.

import { Writer, EVENT_LAYOUTS, S, NONE, q } from './codec.js';
import * as C from './combat.js';

export const ME_SIZE = 74;
export const OTHER_SIZE = 14;
const FRAG_SIZE = 7;
const HEAD = 11;                                  // type, tick, ack_seq, queue, phase
const MAX_LIST = 255;
const SEEN_HI = 0x10;                             // others' flags bit 12 (seen), in the u16's high byte

const clamp = (v, lo, hi) => (v < lo ? lo : v > hi ? hi : v);
const u8 = (v) => clamp(Math.round(v), 0, 255);
const u16 = (v) => clamp(Math.round(v), 0, 65535);
const i16 = (v) => clamp(Math.round(v), -32768, 32767);

/** YOUR STATE (SNAPSHOT): the player's own fighter at full precision. */
export function meOf(m, f, fresh) {
  const mv = f.m, b = mv.body, w = f.weapon(), gun = f.weapons[C.GUN], side = f.weapons[C.SIDE];
  const floor = b.floor;
  let reviveDone = 0;
  if (f.reviving >= 0) reviveDone = f.reviveT;
  else if (f.revivedBy >= 0) reviveDone = m.fighters[f.revivedBy]?.reviveT ?? 0;
  const partner = f.reviving >= 0 ? f.reviving : f.revivedBy >= 0 ? f.revivedBy : NONE;
  return {
    x: b.x, y: b.y, z: b.z, vx: b.vx, vy: b.vy, vz: b.vz,
    fnx: floor ? q.n16(b.fnx) : 0, fny: floor ? q.n16(b.fny) : 0, fnz: floor ? q.n16(b.fnz) : 0,
    stance: mv.stance,
    flags: (floor ? 1 : 0) | (mv.sprinting ? 2 : 0) | (f.ads ? 4 : 0) | (f.alive ? 8 : 0) | (f.knocked ? 16 : 0)
      | (f.frozen ? 32 : 0) | (f.holdFire ? 64 : 0) | (f.awaitingPick ? 128 : 0),
    stanceLock: q.ms16(mv.stanceLock),
    sinceShot: q.ms16(m.time - f.lastShot),
    hp: q.hp10(f.alive && !f.knocked ? f.hp : 0), knockHp: q.hp10(f.knocked ? f.knockHp : 0),
    hand: f.current, gun: f.gunId,
    gunMag: u8(gun.ammo), gunReserve: gun.infinite() ? 65535 : Math.min(u16(gun.reserve), 65534),
    sideMag: u8(side.ammo), sideReserve: side.infinite() ? 65535 : Math.min(u16(side.reserve), 65534),
    // reload: 0 only when not reloading (a reload with under 0.5 ms left, a sum of ticks' rounding,
    // still ends on the next tick: 1)
    cooldown: q.ms16(w.cooldown), reload: w.reloading ? Math.max(q.ms16(w.reloadLeft), 1) : 0,
    bloom: u16(w.bloom * 1000), burst: u8(w.burst),
    medkits: u8(f.medkits), walls: u8(f.walls), frags: u8(f.frags),
    heal: q.ms16(C.healLeft(f)), throw: q.ms16(f.throwLeft), revive: q.ms16(reviveDone),
    recoilPitch: i16(f.recoilPitch * 100), recoilYaw: i16(f.recoilYaw * 100),
    zoneOut: q.ms16(f.outside), partner,
    extra: (f.moved || fresh ? 1 : 0) | (f.flickSpent ? 2 : 0),
    eye: u16(mv.eye * 1000),
  };
}

/** Another fighter as a phone draws it (SNAPSHOT others). */
export function otherOf(o, seen) {
  const mv = o.m, b = mv.body, w = o.weapon();
  const flags = mv.stance | (mv.sprinting ? 4 : 0) | (o.ads ? 8 : 0) | (b.floor ? 16 : 0)
    | (w.reloading ? (w.ammo > 0 ? 32 | 16384 : 32) : 0) | (o.healing ? 64 : 0) | (o.throwLeft > 0 ? 128 : 0)
    | (o.knocked ? 256 : 0) | (o.reviving >= 0 ? 512 : 0) | (!o.alive ? 1024 : 0) | (o.fired ? 2048 : 0)
    | (seen ? 4096 : 0) | (o.moved ? 8192 : 0);
  const hp = o.alive ? (o.knocked ? o.knockHp : o.hp) : 0;
  return {
    slot: o.slot, x: q.pos16(b.x), y: q.pos16(b.y), z: q.pos16(b.z), yaw: q.yaw16(mv.yaw), pitch: q.pitch8(o.pitch),
    flags, weapon: w.id, hp: Math.min(255, Math.ceil(Math.max(hp, 0))),
  };
}

function f32(dv, at, v, name) {
  if (typeof v !== 'number' || !Number.isFinite(v)) throw new TypeError(`${name}: not a finite number`);
  dv.setFloat32(at, v, true);
}

/** YOUR STATE's 74 bytes at `at` (codec.js's ME layout, field by field). */
function writeMe(dv, at, s) {
  f32(dv, at, s.x, 'x'); f32(dv, at + 4, s.y, 'y'); f32(dv, at + 8, s.z, 'z');
  f32(dv, at + 12, s.vx, 'vx'); f32(dv, at + 16, s.vy, 'vy'); f32(dv, at + 20, s.vz, 'vz');
  dv.setInt16(at + 24, s.fnx, true); dv.setInt16(at + 26, s.fny, true); dv.setInt16(at + 28, s.fnz, true);
  dv.setUint8(at + 30, s.stance); dv.setUint8(at + 31, s.flags);
  dv.setUint16(at + 32, s.stanceLock, true); dv.setUint16(at + 34, s.sinceShot, true);
  dv.setUint16(at + 36, s.hp, true); dv.setUint16(at + 38, s.knockHp, true);
  dv.setUint8(at + 40, s.hand); dv.setUint8(at + 41, s.gun); dv.setUint8(at + 42, s.gunMag);
  dv.setUint16(at + 43, s.gunReserve, true);
  dv.setUint8(at + 45, s.sideMag); dv.setUint16(at + 46, s.sideReserve, true);
  dv.setUint16(at + 48, s.cooldown, true); dv.setUint16(at + 50, s.reload, true); dv.setUint16(at + 52, s.bloom, true);
  dv.setUint8(at + 54, s.burst); dv.setUint8(at + 55, s.medkits); dv.setUint8(at + 56, s.walls); dv.setUint8(at + 57, s.frags);
  dv.setUint16(at + 58, s.heal, true); dv.setUint16(at + 60, s.throw, true); dv.setUint16(at + 62, s.revive, true);
  dv.setInt16(at + 64, s.recoilPitch, true); dv.setInt16(at + 66, s.recoilYaw, true);
  dv.setUint16(at + 68, s.zoneOut, true); dv.setUint8(at + 70, s.partner); dv.setUint8(at + 71, s.extra);
  dv.setUint16(at + 72, s.eye, true);
}

/** An OTHER record's 14 bytes at `at` (codec.js's OTHER layout). */
function writeOther(dv, at, r) {
  dv.setUint8(at, r.slot);
  dv.setInt16(at + 1, r.x, true); dv.setInt16(at + 3, r.y, true); dv.setInt16(at + 5, r.z, true);
  dv.setUint16(at + 7, r.yaw, true); dv.setInt8(at + 9, r.pitch);
  dv.setUint16(at + 10, r.flags, true);
  dv.setUint8(at + 12, r.weapon); dv.setUint8(at + 13, r.hp);
}

/**
 * The room's snapshot writer. prepare(match) once per snapshot tick (every fighter's record, the
 * frags in the air), then for each phone: begin, me, other (in slot order), end with the events.
 */
export class SnapshotWriter {
  constructor(maxPlayers) {
    this.rec = new Uint8Array(Math.max(1, maxPlayers) * OTHER_SIZE);
    this.recDv = new DataView(this.rec.buffer);
    this.frag = new Uint8Array(MAX_LIST * FRAG_SIZE);
    this.fragDv = new DataView(this.frag.buffer);
    this.fragCount = 0;
    this.w = new Writer(4096);
    this.countAt = 0;
    this.count = 0;
  }

  /** Every fighter's record as others see it (seen clear) and the frags in the air, now. */
  prepare(match) {
    for (const o of match.fighters) if (o) writeOther(this.recDv, o.slot * OTHER_SIZE, otherOf(o, false));
    this.frags(match);
  }

  /** The frags in the air that the snapshots written from now on carry: all, or those `told` says yes to. */
  frags(match, told = null) {
    let k = 0;
    const dv = this.fragDv;
    for (const g of match.frags) {
      if (!g.on || k >= MAX_LIST || (told && !told(g))) continue;
      const at = k * FRAG_SIZE;
      dv.setUint8(at, g.id);
      dv.setInt16(at + 1, q.pos16(g.x), true); dv.setInt16(at + 3, q.pos16(g.y), true); dv.setInt16(at + 5, q.pos16(g.z), true);
      k++;
    }
    this.fragCount = k;
  }

  /** The head and YOUR STATE; then other() for each other sent, then end(). */
  begin(tick, ackSeq, queue, phase, me) {
    const w = this.w;
    w.at = 0;
    w.need(HEAD + ME_SIZE + 1);
    const dv = w.dv;
    dv.setUint8(0, S.SNAPSHOT);
    dv.setUint32(1, tick, true);
    dv.setUint32(5, ackSeq, true);
    dv.setUint8(9, queue);
    dv.setUint8(10, phase);
    writeMe(dv, HEAD, me);
    this.countAt = HEAD + ME_SIZE;
    this.count = 0;
    w.at = this.countAt + 1;
  }

  /** The record of the fighter in `slot` (prepared), with its seen bit. */
  other(slot, seen) {
    if (this.count >= MAX_LIST) return;
    const w = this.w;
    w.need(OTHER_SIZE);
    const from = slot * OTHER_SIZE;
    w.u8.set(this.rec.subarray(from, from + OTHER_SIZE), w.at);
    if (seen) w.u8[w.at + 11] |= SEEN_HI;
    w.at += OTHER_SIZE;
    this.count++;
  }

  /** The frags and the events (at most 255, each as EVENT_LAYOUTS has it): the snapshot's bytes. */
  end(events) {
    const w = this.w;
    w.u8[this.countAt] = this.count;
    w.need(2 + this.fragCount * FRAG_SIZE);
    w.u8[w.at++] = this.fragCount;
    w.u8.set(this.frag.subarray(0, this.fragCount * FRAG_SIZE), w.at);
    w.at += this.fragCount * FRAG_SIZE;
    const n = Math.min(events.length, MAX_LIST);
    w.u8[w.at++] = n;
    for (let i = 0; i < n; i++) {
      const e = events[i];
      const layout = EVENT_LAYOUTS[e.kind];
      if (!layout) throw new TypeError(`event kind ${e.kind}`);
      w.scalar('u8', e.kind, 'kind');
      for (const [name, kind] of layout) w.scalar(kind, e[name], name);
    }
    return w.done();
  }
}
