// The aim measures of one match (design/MATCH_SERVER.txt, ANTI-CHEAT c), taken from the room's
// own data: what each player saw (INTEREST), where its look was on every tick (its INPUTs), and
// what each of its gun shots met (combat.js). Four counts a player, kept with typed arrays and no
// allocation on a tick:
//   R reaction  encounters (an enemy coming into sight after 1 s out of it, the aim more than
//               10 degrees off its body), the ones with a gun hit within 1 s, and of those the
//               ones whose hit's view time was under 150 ms after the earliest tick it can have
//               come into sight (so a coarse sight check only ever makes a reaction longer)
//   S snap      gun hits on a standing enemy, and the ones whose shot came on the tick of, or the
//               tick after, a one-tick look turn of more than 15 degrees that ended within 1.5
//               degrees of that enemy's head or chest from more than 10 degrees off its body, with
//               the look still (under 5 degrees in all over the 6 ticks before): a thumb's swipe
//               speeds up over several ticks, a phone at a low frame rate jumps every frame but
//               never from a still look onto the target
// R and S read only ticks with the phone's own input: on a tick whose input was missing the room
// held the last one (TIMING), so a stalled phone's look stands still and then jumps, and a shot
// there is the room's held trigger, not the player's decision. Nor do they read the second after the
// room itself stood still (stood): a player turned onto his enemy meanwhile, and is on him at once.
//   H heads     the same hits, and the ones with a head part that was not the drag headshot
//   A range     gun shots aimed within 3 degrees of a standing enemy in sight more than 40 m away,
//               and the ones that hit one of those enemies
// anticheat.js turns the counts into the match's flags and the account's scores.
import * as C from './combat.js';
import { PHASE } from './codec.js';

const DEG = Math.PI / 180;

export const MEASURE = {
  ENC_GAP: 60,               // ticks out of sight before an encounter (1 s)
  ENC_OFF: 10 * DEG,         // ... and the aim this far off the enemy's body
  REACT_WINDOW: 60,          // the first hit within 1 s of the encounter
  FAST: 9,                   // ticks: a reaction under 150 ms
  SNAP_TURN: 15 * DEG,       // a one-tick turn of more than this
  SNAP_ON: 1.5 * DEG,        // ... that ends this close to the head or the chest
  SNAP_OFF: 10 * DEG,        // ... from more than this off the body
  SNAP_STILL: 5 * DEG,       // ... with the look turning less than this in all
  STILL_TICKS: 6,            //     over these ticks before the turn
  RANGE_M: 40,
  RANGE_CONE: 3 * DEG,
  BODY_R: 0.45,              // m: half a body's width ("off it" is off this much of it)
};

const RING = 16;             // ticks of looks kept (>= the sight check's period + STILL_TICKS + 2)
// counts per slot, in this order (the result row's measures)
const ENC = 0, R_N = 1, R_FAST = 2, S_N = 3, S_SNAP = 4, H_N = 5, H_FREE = 6, A_N = 7, A_HIT = 8, K = 9;

export class Measures {
  /**
   * match: the Match; maxPlayers: its slots; back: ticks between two sight checks of one pair
   * (the room's snap_every x check_every); seenUntil: the room's per pair "sent until" ticks
   * (viewer x maxPlayers + target), linger: the ticks a pair stays sent after a clear line;
   * inputOf(slot): the input the room stepped for that slot on this tick (none: no phone input).
   * measure: the numbers (MEASURE, or the host's ROOM_LIMITS over it: limits.js).
   */
  constructor(match, maxPlayers, back, seenUntil, linger, inputOf = null, measure = MEASURE) {
    const N = maxPlayers;
    this.M = measure ?? MEASURE;
    this.match = match;
    this.inputOf = inputOf;                            // slot -> the input stepped now ({held}), or null
    this.N = N;
    this.back = Math.max(1, back);
    this.seenUntil = seenUntil;
    this.linger = linger;
    this.yaw = new Float64Array(N * RING);
    this.pitch = new Float64Array(N * RING);
    this.at = new Float64Array(N * RING).fill(-1);
    this.held = new Uint8Array(N * RING);              // 1: no input of the phone's on that tick
    this.enc = new Float64Array(N * N).fill(-1);       // an open encounter's start (view time), else -1
    this.lastHit = new Float64Array(N * N).fill(-1e9); // the tick of the viewer's last gun hit on the target
    this.quiet = -1;                                   // R and S read nothing up to this tick (stood)
    this.c = new Int32Array(N * K);
  }

  /** The room stood still after tick n: what a player saw and turned to meanwhile it knows nothing of. */
  stood(n) {
    this.quiet = n + this.M.REACT_WINDOW;
  }

  /** After the step of tick n: every fighter's look on it, and whether the phone gave it. */
  look(n) {
    for (const f of this.match.fighters) {
      if (!f) continue;
      const i = f.slot * RING + (n % RING);
      this.yaw[i] = f.m.yaw;
      this.pitch[i] = f.pitch;
      this.at[i] = n;
      this.held[i] = this._heldNow(f.slot) ? 1 : 0;
    }
  }

  _heldNow(slot) {
    if (!this.inputOf) return false;
    const inp = this.inputOf(slot);
    return !inp || inp.held;
  }

  /**
   * The room's sight check found a clear line from v to t on snapshot tick n (rig: v's rig now),
   * before it marks the pair seen: an encounter starts when t comes into v's sight after more than
   * 1 s out of it, v has not hit t within that second, and v's aim, at the earliest tick t can have
   * come into sight, is more than 10 degrees off t's body.
   */
  seen(v, t, n, rig) {
    const m = this.match;
    if (m.phase !== PHASE.FIGHT || v.team === t.team || !v.standing() || !t.standing()) return;
    const k = v.slot * this.N + t.slot;
    const until = this.seenUntil[k];
    if (until >= 0 && n - (until - this.linger) <= this.M.ENC_GAP) return;
    if (n - this.lastHit[k] <= this.M.ENC_GAP) return;
    const s0 = Math.max(n - this.back + 1, m.fightStart);
    if (!this._lookAt(v.slot, s0, _d)) return;
    C.poseAt(t, s0 < n ? s0 : -1, _pose);
    C.posePoint(_pose.x, _pose.y, _pose.z, _pose.yaw, C.POSES[_pose.stance].chest, _p, _pose.ax, _pose.az);
    if (offBody(_d, rig.ox, rig.oy, rig.oz, _p, this.M.BODY_R) <= this.M.ENC_OFF) return;
    this.enc[k] = s0;
    this.c[v.slot * K + ENC]++;
  }

  /**
   * A gun shot of f's on this tick (combat.js tryFire): rig its aim, dragged when the drag
   * headshot was honoured on it, tally what each fighter it met took (combat.js shotTally).
   */
  shot(f, rig, dragged, tally) {
    const m = this.match, n = m.tick, N = this.N, c = this.c, base = f.slot * K;
    const view = f.view >= 0 ? f.view : n;
    const own = n > this.quiet && !this._heldNow(f.slot);   // the phone's own trigger and look on this tick
    // A: the enemies in sight more than 40 m away that the shot was aimed at
    let aimed = 0, rangeHit = false;
    for (const o of m.fighters) {
      if (!o || o.team === f.team || !o.standing() || this.seenUntil[f.slot * N + o.slot] < n) continue;
      C.poseAt(o, view, _pose);
      C.posePoint(_pose.x, _pose.y, _pose.z, _pose.yaw, C.POSES[_pose.stance].chest, _p, _pose.ax, _pose.az);
      const dx = _p.x - rig.ox, dy = _p.y - rig.oy, dz = _p.z - rig.oz, l = Math.hypot(dx, dy, dz);
      if (l <= this.M.RANGE_M) continue;
      if (angle(rig.dx, rig.dy, rig.dz, dx / l, dy / l, dz / l) > this.M.RANGE_CONE) continue;
      aimed++;
      if (tookFrom(tally, o.slot)) rangeHit = true;
    }
    if (aimed > 0) {
      c[base + A_N]++;
      if (rangeHit) c[base + A_HIT]++;
    }
    for (let i = 0; i < tally.n; i++) {
      if (tally.head[i] <= 0 && tally.body[i] <= 0) continue;
      if (!tally.wasStanding[i]) continue;          // finishing a knocked enemy proves nothing
      const t = m.fighters[tally.victims[i]];
      const k = f.slot * N + t.slot;
      this.lastHit[k] = n;
      // R: the first hit of an open encounter (a held tick's shot waits for the phone's own)
      if (own && this.enc[k] >= 0) {
        const r = view - this.enc[k];
        if (r <= this.M.REACT_WINDOW) {
          c[base + R_N]++;
          if (r < this.M.FAST) c[base + R_FAST]++;
        }
        this.enc[k] = -1;
      }
      c[base + S_N]++;
      c[base + H_N]++;
      if (tally.head[i] > 0 && !dragged) c[base + H_FREE]++;
      if (own && this._snapped(f, t, rig, n, view)) c[base + S_SNAP]++;
    }
  }

  /** S: the turn of tick n or n - 1 (the look plus the kick it has now) as the rule says. */
  _snapped(f, t, rig, n, view) {
    C.poseAt(t, view, _pose);
    const pose = C.POSES[_pose.stance];
    C.posePoint(_pose.x, _pose.y, _pose.z, _pose.yaw, pose.chest, _p, _pose.ax, _pose.az);
    C.posePoint(_pose.x, _pose.y, _pose.z, _pose.yaw, pose.head, _h, _pose.ax, _pose.az);
    const ry = f.recoilYaw * DEG, rp = f.recoilPitch * DEG;
    for (let j = n; j >= n - 1; j--) {
      // (a held tick does not turn; the still window below holds the turn's start tick)
      if (!this._viewAt(f, j, n, ry, rp, _e) || !this._viewAt(f, j - 1, n, ry, rp, _s)) continue;
      if (angle(_s.x, _s.y, _s.z, _e.x, _e.y, _e.z) <= this.M.SNAP_TURN) continue;
      const on = Math.min(toPoint(_e, rig.ox, rig.oy, rig.oz, _h), toPoint(_e, rig.ox, rig.oy, rig.oz, _p));
      if (on >= this.M.SNAP_ON) continue;
      if (offBody(_s, rig.ox, rig.oy, rig.oz, _p, this.M.BODY_R) <= this.M.SNAP_OFF) continue;
      if (this._turned(f, j - 1, n) >= this.M.SNAP_STILL) continue;
      return true;
    }
    return false;
  }

  /** How far f's look turned in all over the STILL_TICKS ticks up to tick j (any held tick: unknown). */
  _turned(f, j, n) {
    let sum = 0;
    if (!this._viewAt(f, j - this.M.STILL_TICKS, n, 0, 0, _a)) return Infinity;
    for (let i = j - this.M.STILL_TICKS + 1; i <= j; i++) {
      if (!this._viewAt(f, i, n, 0, 0, _b) || this._heldAt(f.slot, i, n)) return Infinity;
      sum += angle(_a.x, _a.y, _a.z, _b.x, _b.y, _b.z);
      _a.x = _b.x; _a.y = _b.y; _a.z = _b.z;
    }
    return sum;
  }

  /** f's look on tick j (n: now, read from the fighter) turned by the kick ry / rp: into out. */
  _viewAt(f, j, n, ry, rp, out) {
    if (j === n) return dirOf(f.m.yaw + ry, f.pitch + rp, out);
    const i = f.slot * RING + (((j % RING) + RING) % RING);
    if (this.at[i] !== j) return false;
    return dirOf(this.yaw[i] + ry, this.pitch[i] + rp, out);
  }

  _heldAt(slot, j, n) {
    if (j === n) return this._heldNow(slot);
    return this.held[slot * RING + (((j % RING) + RING) % RING)] === 1;
  }

  _lookAt(slot, j, out) {
    const i = slot * RING + (((j % RING) + RING) % RING);
    if (this.at[i] !== j) return false;
    return dirOf(this.yaw[i], this.pitch[i], out);
  }

  /** The counts of slot (the result row's measures). */
  of(slot) {
    const c = this.c, b = slot * K;
    return {
      enc: c[b + ENC], r: [c[b + R_N], c[b + R_FAST]], s: [c[b + S_N], c[b + S_SNAP]],
      h: [c[b + H_N], c[b + H_FREE]], a: [c[b + A_N], c[b + A_HIT]],
    };
  }

  /** What a restarted room needs back (PERSISTENCE): the counts (open encounters are dropped). */
  save() {
    return Array.from(this.c);
  }

  load(counts) {
    if (!Array.isArray(counts) || counts.length !== this.c.length) return;
    for (let i = 0; i < counts.length; i++) this.c[i] = counts[i] | 0;
  }
}

const _pose = { x: 0, y: 0, z: 0, yaw: 0, stance: 0, ax: 0, az: 0 };
const _p = { x: 0, y: 0, z: 0 };
const _h = { x: 0, y: 0, z: 0 };
const _d = { x: 0, y: 0, z: 0 };
const _e = { x: 0, y: 0, z: 0 };
const _s = { x: 0, y: 0, z: 0 };
const _a = { x: 0, y: 0, z: 0 };
const _b = { x: 0, y: 0, z: 0 };

/** The unit look of a yaw and a pitch (rules.js _look): into out; true. */
function dirOf(yaw, pitch, out) {
  const cp = Math.cos(pitch);
  out.x = -Math.sin(yaw) * cp; out.y = Math.sin(pitch); out.z = -Math.cos(yaw) * cp;
  return true;
}

function angle(ax, ay, az, bx, by, bz) {
  const d = ax * bx + ay * by + az * bz;
  return Math.acos(d > 1 ? 1 : d < -1 ? -1 : d);
}

/** The angle between the unit direction d from o and the point p. */
function toPoint(d, ox, oy, oz, p) {
  const dx = p.x - ox, dy = p.y - oy, dz = p.z - oz, l = Math.hypot(dx, dy, dz);
  if (l < 1e-6) return 0;
  return angle(d.x, d.y, d.z, dx / l, dy / l, dz / l);
}

/** How far the direction d from o is off a body whose chest is p (less half its width). */
function offBody(d, ox, oy, oz, p, bodyR) {
  const l = Math.hypot(p.x - ox, p.y - oy, p.z - oz);
  return toPoint(d, ox, oy, oz, p) - Math.atan2(bodyR, Math.max(l, 1e-6));
}

function tookFrom(tally, slot) {
  for (let i = 0; i < tally.n; i++) {
    if (tally.victims[i] === slot && (tally.head[i] > 0 || tally.body[i] > 0)) return true;
  }
  return false;
}
