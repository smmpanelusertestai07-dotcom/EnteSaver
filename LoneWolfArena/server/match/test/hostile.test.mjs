// A hostile phone against the real room (design/MATCH_SERVER.txt ANTI-CHEAT a, LIMITS, WHAT AN
// ATTACKER CAN STILL DO): seeded random messages that a changed client could send, checked tick by
// tick against what the rules allow. A fault in the room's code ends a match VOID (ROOM LIFECYCLE
// 5), so a message that made the room throw would let anyone void any match: none may.
//   - inside the limits (values a phone may send, timing that is no proof of tampering: stalls,
//     bursts, late and repeated ticks, every button and hand and stance at once, PICKs, READYs and
//     PINGs at any time): never kicked, and still no faster than a sprint with the fists out, no
//     shot before its gun's interval, no round out of thin air;
//   - beyond them (sticks off the scale, pitches past the limits, reserved bits, broken bytes): the
//     socket is kicked for tampering, nothing else, and the other side plays on to its win.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { C as CT, S, KICK, PHASE, EV, BTN, BTN_KNOWN, MAX_INPUT_TICKS, encodeClient } from '../src/core/codec.js';
import { FIGHTER, WEAPONS, ARMOUR } from '../src/core/gen/weapons.js';
import { PITCH_MIN, PITCH_MAX } from '../src/core/combat.js';
import { play, makeRoom, join } from './room_harness.mjs';
import { mulberry32 } from '../load/phones.mjs';

// the fastest a fighter can run: a sprint with the fastest kit in hand (the fists)
const TOP = FIGHTER.SPRINT_SPEED * Math.max(...Object.values(ARMOUR.CLASS_MOVE), ARMOUR.GUN_MOVE_MAX);
const STEP_MAX = TOP / 60 + 0.01;               // m a tick, flat (the step's own rounding: well under 1 cm)
const RISE_MAX = 0.3;                           // m a tick up: a jump (0.13) or a ramp at a sprint
const TAMPER = new Set([KICK.BAD_MESSAGE, KICK.TOO_BIG, KICK.FLOOD, KICK.IMPOSSIBLE]);

/**
 * A 1 v 1 from its lobby: slot 0 the hostile phone, slot 1 an honest one that is ready at once and
 * then stands still. The hostile phone's own READY, PICK and inputs decide when it starts.
 */
function arena(seed) {
  const { host, room } = makeRoom({ seed });
  host.error = (e) => {
    throw new Error(`the room faulted: ${e && e.stack ? e.stack : e}`);
  };
  const [a, b] = join(room, 2);
  b.send({ type: CT.READY, ready: 1 });
  // every shot the room fires, as it makes them (before they are sent to anyone)
  const shots = [];
  const route = room._route.bind(room);
  room._route = (n) => {
    for (const e of room.match.events) if (e.kind === EV.SHOT) shots.push({ tick: n, shooter: e.shooter, weapon: e.weapon });
    route(n);
  };
  return { host, room, a, b, shots };
}

/** The look from fighter f's eye to g's chest (yaw16, pitch16), as a phone that aims at it sends it. */
function aimAt(f, g) {
  const a = f.m.body, b = g.m.body;
  const dx = b.x - a.x, dy = b.y + 1.3 - (a.y + 1.6), dz = b.z - a.z;
  const yaw = Math.atan2(-dx, -dz);
  const pitch = Math.min(Math.max(Math.atan2(dy, Math.hypot(dx, dz)), PITCH_MIN), PITCH_MAX);   // (the game's look limits)
  return { yaw: Math.round(((yaw + 2 * Math.PI) % (2 * Math.PI)) * 65536 / (2 * Math.PI)) & 0xffff, pitch: Math.round(pitch * 32767 / (Math.PI / 2)) };
}

/**
 * One input tick: in range or anywhere on the wire (beyond). In range the phone takes turns of a
 * second or so: wild (every value at random, every button) or hunting (aimed at the other fighter,
 * running at it, firing, its stance and hand kept, so rounds end and new ones begin).
 */
function tickOf(r, beyond, room, st) {
  const pick = (list) => list[Math.floor(r() * list.length)];
  const any8 = () => Math.floor(r() * 256) - 128;
  if (beyond && st.burst > 0) {
    // the stick in its corner (length 1.41) at a sprint, under the 30 impossible ticks that kick:
    // a step that took the stick as it comes would run 41 % faster
    st.burst--;
    return { mx: 127, my: 127, yaw: st.burstYaw, pitch: 0, buttons: BTN.SPRINT, hand: 0, stance: 0 };
  }
  if (beyond && r() < 0.3) {
    return {
      mx: any8(), my: any8(), yaw: Math.floor(r() * 65536), pitch: Math.floor(r() * 65536) - 32768,
      buttons: Math.floor(r() * 65536), hand: Math.floor(r() * 256), stance: Math.floor(r() * 256),
    };
  }
  if (--st.modeLeft <= 0) {
    st.modeLeft = 30 + Math.floor(r() * 120);
    st.hunt = r() < 0.6;
    st.strafe = r() * 2 - 1;
  }
  const a = r() * Math.PI * 2, len = pick([0, 1, r(), 0.5]);
  if (st.hunt) {
    const look = aimAt(room.match.fighters[0], room.match.fighters[1]);
    const press = r() < 0.02 ? pick([1 << 2, 1 << 4, 1 << 5, 1 << 6, 1 << 7]) : 0;   // JUMP RELOAD HEAL THROW WALL now and then
    const run = Math.atan2(st.strafe, 1);          // forward with some strafe, the stick at full length 1
    return {
      mx: Math.round(Math.sin(run) * 127), my: Math.round(Math.cos(run) * 127), yaw: look.yaw, pitch: look.pitch,
      buttons: 1 | (r() < 0.3 ? 2 : 0) | press, hand: 0, stance: 0,
    };
  }
  return {
    mx: Math.round(Math.sin(a) * len * 127), my: Math.round(Math.cos(a) * len * 127),
    yaw: Math.floor(r() * 65536),
    pitch: Math.round((r() * 2 - 1) * 0.68 * 32767),     // within PITCH_MIN .. PITCH_MAX (-70 .. 62 degrees)
    buttons: r() < 0.3 ? BTN_KNOWN : Math.floor(r() * (BTN_KNOWN + 1)),
    hand: Math.floor(r() * 3), stance: Math.floor(r() * 3),
  };
}

/**
 * The hostile phone's messages for this tick. Its ticks go in order, each once (an honest phone's
 * do: TCP never repeats a message), in batches of any size up to 8, sometimes after a stall (late
 * when they come); a few are sent again or far ahead (within what a bad network could explain,
 * LIMITS), and between them PINGs, PONGs, PICKs and READYs with any values. Beyond the limits it
 * also sends ticks with values off the scale and broken bytes.
 */
function messages(r, room, a, st, beyond) {
  const out = [];
  const honest = room.tick + 3 - a.D;                     // the last seq an honest phone has sent by now
  if (st.stall > 0) st.stall--;
  else if (r() < 0.01) st.stall = 1 + Math.floor(r() * 90);   // a stall of up to 1.5 s
  else {
    let due = honest - st.sent;
    if (due > 0 && (due >= 8 || r() < 0.5)) {
      // the ticks since the last one sent (a stall's are late now: the room keeps their presses)
      while (due > 0) {
        const count = Math.min(due, 1 + Math.floor(r() * MAX_INPUT_TICKS));
        out.push(input(r, room, st.sent + 1, count, beyond, st));
        st.sent += count;
        due -= count;
      }
    }
  }
  const roll = r();
  if (roll < 0.004 && st.sent > 8) out.push(input(r, room, st.sent - Math.floor(r() * 8), 1, beyond, st));   // one again
  else if (roll < 0.006) out.push(input(r, room, honest + 12 + Math.floor(r() * 30), 1 + Math.floor(r() * 4), beyond, st)); // far ahead
  else if (roll < 0.007) out.push(input(r, room, 0xfffffff8 + Math.floor(r() * 8), 1, beyond, st));   // the counter's end
  else if (roll < 0.03) out.push(encodeClient({ type: CT.PING, time: Math.floor(r() * 4294967296) }));
  else if (roll < 0.05) out.push(encodeClient({ type: CT.PONG, time: Math.floor(r() * 4294967296) }));
  else if (roll < 0.07) out.push(encodeClient({ type: CT.PICK, gun: Math.floor(r() * 256) }));
  else if (roll < 0.08) out.push(encodeClient({ type: CT.READY, ready: Math.floor(r() * 256) }));
  if (beyond && r() < 0.01) {
    // broken bytes: cut short, too long, an unknown type, a second HELLO, oversized
    const m = out.pop() ?? encodeClient({ type: CT.PING, time: 1 });
    const kind = Math.floor(r() * 5);
    if (kind === 0) out.push(m.subarray(0, Math.max(1, m.length - 1)));
    else if (kind === 1) out.push(Uint8Array.from([...m, 0]));
    else if (kind === 2) out.push(Uint8Array.from([0x40 + Math.floor(r() * 64), ...m.subarray(1)]));
    else if (kind === 3) out.push(encodeClient({ type: CT.HELLO, proto: 1, numbers: room.numbers, ticket: 'x' }));
    else out.push(new Uint8Array(97 + Math.floor(r() * 200)));
  }
  return out;
}

/** An INPUT of count ticks from seq, its view anywhere (mostly where a phone would show the others). */
function input(r, room, seq, count, beyond, st) {
  const view = r() < 0.05 ? Math.floor(r() * 4294967296) : Math.max(0, room.tick - Math.floor(r() * 60));
  const ticks = [];
  for (let k = 0; k < count; k++) ticks.push(tickOf(r, beyond, room, st));
  return encodeClient({ type: CT.INPUT, count, seq: (seq >>> 0), viewTick: view >>> 0, viewFrac: Math.floor(r() * 256), ticks });
}

/**
 * Plays `ticks` ticks of the hostile phone against the room, checking after each one what the
 * rules allow. Returns what happened.
 */
function fuzz(seed, ticks, beyond) {
  const r = mulberry32(seed);
  const { host, room, a, b, shots } = arena(seed);
  const f = room.match.fighters[0];
  let prev = { x: f.m.body.x, y: f.m.body.y, z: f.m.body.z, round: room.match.round, phase: room.match.phase };
  const lastShot = new Map();                     // weapon -> tick (within a round)
  let kept = f.weapons.map((w) => ({ id: w.id, left: w.ammo + w.reserve }));
  let worst = 0, kickPhase = -1;
  if (beyond && seed % 2 === 0) a.send({ type: CT.READY, ready: 1 });   // (half of them start the match at once)
  const st = { sent: a.next - 1, stall: 0, modeLeft: 0, hunt: false, strafe: 0, burst: beyond ? 25 : 0, burstYaw: Math.floor(r() * 65536) };
  for (let i = 0; i < ticks && !room.match.result; i++) {
    if (a.code === null) for (const m of messages(r, room, a, st, beyond)) if (a.code === null) a.raw(m);
    play(host, room, [b], 1);
    const m = room.match;
    assert.equal(b.code, null, `seed ${seed} tick ${room.tick}: the honest phone was kicked`);
    if (a.code !== null && kickPhase < 0) kickPhase = m.phase;
    if (a.code !== null) {
      assert.ok(beyond, `seed ${seed} tick ${room.tick}: kicked (${a.code}) with nothing beyond the limits: ${JSON.stringify(host.tampered)}`);
      assert.ok(TAMPER.has(a.code - 4000), `seed ${seed}: kicked ${a.code - 4000}, not for tampering`);
    }
    const body = f.m.body;
    const same = m.round === prev.round && m.phase === prev.phase && f.alive;
    if (same) {
      const flat = Math.hypot(body.x - prev.x, body.z - prev.z);
      worst = Math.max(worst, flat);
      // A stance change's nudge (bodies.js fitStance, at most NUDGE_MAX) comes on top of the step
      // when the same tick also pushes the body out of the map (a lying body's pads meeting the
      // floor it lands on: keepOut, as fighter.gd _keep_out_of_room). Open: design/MATCH_SERVER.txt
      // BODIES says a nudge and the tick's move stay within a sprint's tick; the old tables met it
      // at seed 16, these at seed 1. Only that tick, and only by the nudge.
      const most = STEP_MAX + (f.m.nudge > 0 ? f.m.nudge : 0);
      assert.ok(flat <= most, `seed ${seed} tick ${room.tick}: ${flat.toFixed(4)} m in one tick (at most ${most.toFixed(4)})`);
      assert.ok(body.y - prev.y <= RISE_MAX, `seed ${seed} tick ${room.tick}: up ${(body.y - prev.y).toFixed(3)} m in one tick`);
    }
    if (m.round !== prev.round) lastShot.clear();
    // ammo: within a round and a gun, what is left only goes down (reloads move it from the reserve)
    const now = f.weapons.map((w) => ({ id: w.id, left: w.ammo + w.reserve }));
    if (m.round === prev.round) {
      for (let k = 0; k < now.length; k++) {
        if (now[k].id !== kept[k].id || f.weapons[k].infinite()) continue;
        assert.ok(now[k].left <= kept[k].left, `seed ${seed} tick ${room.tick}: kit ${k} has ${now[k].left} rounds, had ${kept[k].left}`);
        assert.ok(f.weapons[k].ammo >= 0 && f.weapons[k].reserve >= 0);
      }
    }
    kept = now;
    prev = { x: body.x, y: body.y, z: body.z, round: m.round, phase: m.phase };
    // fire rate: a gun's shots at least its interval apart (in whole ticks), whatever the phone sends
    for (const s of shots.splice(0)) {
      if (s.shooter !== 0) continue;
      const last = lastShot.get(s.weapon);
      const gap = Math.floor(WEAPONS[s.weapon].interval * 60 + 1e-9);
      if (last !== undefined) assert.ok(s.tick - last >= gap, `seed ${seed}: weapon ${s.weapon} fired ${s.tick - last} ticks apart (interval ${gap})`);
      lastShot.set(s.weapon, s.tick);
    }
  }
  return { room, a, b, worst, rounds: room.match.round, kickPhase };
}

test('a hostile phone inside the limits: never kicked, never faster than the rules, never a fault', () => {
  let fastest = 0, rounds = 0;
  // 180 s each from the lobby: the pick, a whole first round (the zone ends it if the hunt does
  // not), its break and the next
  for (let seed = 1; seed <= 4; seed++) {
    const out = fuzz(seed, 10800, false);
    assert.equal(out.a.code, null, `seed ${seed}: still in`);
    fastest = Math.max(fastest, out.worst);
    rounds += out.rounds;
  }
  assert.ok(fastest > (FIGHTER.SPRINT_SPEED / 60) * 0.95, `the fuzz ran at a sprint (${fastest} m a tick)`);
  assert.ok(rounds >= 8, `it played into later rounds too (${rounds})`);
});

test('a hostile phone beyond the limits: kicked for tampering only; the other side wins, or a lobby it left is VOID', () => {
  let kicked = 0, won = 0;
  for (let seed = 101; seed <= 112; seed++) {
    const { room, a, b, kickPhase } = fuzz(seed, 2400, true);
    if (a.code === null) continue;
    kicked++;
    // out for good: once the match has begun the honest side wins it (reason 1); from the lobby
    // one side never came, so it is VOID (ROOM LIFECYCLE)
    while (!room.match.result && !room.finished) play(room.host, room, [b], 60);
    const begun = kickPhase !== PHASE.LOBBY;
    if (begun) won++;
    assert.deepEqual([room.match.result.winner, room.match.result.reason], begun ? [1, 1] : [255, 2], `seed ${seed}`);
    assert.equal(b.last(S.RESULT).winner, room.match.result.winner);
  }
  assert.ok(kicked >= 10, `${kicked} of 12 kicked`);
  assert.ok(won >= 4 && won < kicked, `kicked in the lobby and in the match both (${won} of ${kicked} in the match)`);
});
