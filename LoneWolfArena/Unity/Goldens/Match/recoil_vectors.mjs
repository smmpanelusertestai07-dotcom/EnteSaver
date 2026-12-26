// Unity port, tests only: LoneWolfArena/Unity/Goldens/Match/recoil_vectors.mjs. THE ROOM'S RECOIL on the phone's own
// shots (design/MATCH_SERVER.txt RECOIL): what the match server's own code (server/match/src/core: rules.js, combat.js
// applyRecoil and decayRecoil), read only and imported by relative path as predict_vectors.mjs does, added to a phone's
// aim while it fired, for the phone to predict from the input ticks it sent (Net.Protocol/Match/MatchPrediction.cs:
// Tests/Net.Protocol/Match/MatchRecoilGoldenTests.cs). The sideways kick is the room's own random number: YOUR STATE
// alone brings it.
//
//   node LoneWolfArena/Unity/Goldens/Match/recoil_vectors.mjs > LoneWolfArena/Unity/Goldens/Match/recoil_vectors.json
//
// THE FILE. runs[]: a DUEL room of one gun each: {gun, welcome: {you, map, speed, jump}, first_seq, ticks, snapshots}:
//   ticks       every input tick phone 0 sent from that one's ack_seq on, seq first_seq + i: [mx, my, yaw, pitch, buttons, hand, stance] (wire)
//   snapshots   every SNAPSHOT it read from the first of the fight on: [tick, phase, ack_seq, queue, then YOUR STATE's
//               wire fields in me_fields' order]
// Phone 0 holds FIRE through bursts and pauses of many lengths, standing, crouched and lying, from the hip and through
// the sight, walking and still, with the sidearm drawn now and then, its look high over the other phone (no shot hits:
// the round goes on), from the middle of the map, where a lying body turns freely to the aim (the script puts it there as
// the fight starts: in the spawn room the walls hold a lying body, which then fires nothing until it faces the aim, and
// no YOUR STATE says how it lies: MatchPrediction.LiesAway) and stays near it; phone 1 stands still. No randomness but
// the room's own (its seed) and the inputs' (a seeded generator): the same file every run.
import { C as CT, S, BTN, PHASE } from '../../../server/match/src/core/codec.js';
import * as C from '../../../server/match/src/core/combat.js';
import { makeRoom, join, play } from '../../../server/match/test/room_harness.mjs';

const ME_FIELDS = ['x', 'y', 'z', 'vx', 'vy', 'vz', 'fnx', 'fny', 'fnz', 'stance', 'flags', 'stanceLock',
  'sinceShot', 'hand', 'gun', 'gunMag', 'gunReserve', 'sideMag', 'sideReserve', 'cooldown', 'reload', 'heal',
  'revive', 'partner', 'extra', 'hp', 'medkits', 'burst', 'recoilPitch', 'recoilYaw'];

/** A seeded generator of numbers in [0, 1) (mulberry32). */
function rng(seed) {
  let a = seed >>> 0;
  return () => {
    a = (a + 0x6d2b79f5) >>> 0;
    let t = a;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

function shooter(room, r) {
  let first = null, fire = false, until = 0, stance = 0, ads = false, mx = 0, my = 0, side = false, placed = false;
  return (ph, seq) => {
    first ??= ph;
    if (ph !== first) return { mx: 0, my: 0, yaw: 0, pitch: 0, buttons: 0, stance: 0, hand: C.GUN };
    if (!placed && room.match.phase === PHASE.FIGHT) {
      const b = room.match.fighters[ph.welcome.you].m.body;
      b.x = 0; b.z = 0;
      placed = true;
    }
    if (seq >= until) {
      // FIRE held for 1 tick to 2.5 s, let go for 1 tick to 1 s
      fire = !fire;
      until = seq + 1 + Math.floor(r() * r() * (fire ? 150 : 60));
      if (!fire && r() < 0.35) stance = (stance + 1 + Math.floor(r() * 2)) % 3;
      if (r() < 0.4) ads = !ads;
      const dir = r() * 2 * Math.PI, push = r() < 0.5 ? r() : 0;
      mx = Math.sin(dir) * push; my = Math.cos(dir) * push;
      const m = room.match.fighters[ph.welcome.you].m, off = Math.hypot(m.body.x, m.body.z);
      if (push > 0 && off > 1) {                // back toward the middle
        const wx = -m.body.x / off * push, wz = -m.body.z / off * push, c = Math.cos(m.yaw), s = Math.sin(m.yaw);
        mx = c * wx - s * wz; my = -(s * wx + c * wz);
      }
      if (!fire && r() < 0.15) side = !side;
    }
    const buttons = (fire ? BTN.FIRE : 0) | (ads ? BTN.ADS : 0);
    return { mx, my, yaw: 0.4 * Math.sin(seq / 200), pitch: 1.0, buttons, stance, hand: side ? C.SIDE : C.GUN };
  };
}

function run(gun, seed, seconds) {
  const { host, room } = makeRoom({ perTeam: 1, rules: { rounds: 3, zone: false, gun: 'fixed', gun_id: gun } });
  const phones = join(room, 2), ph = phones[0];
  const sent = new Map();
  const input = ph.input.bind(ph);
  ph.input = (seq, ticks, view) => {
    ticks.forEach((t, k) => sent.set(seq + k, t));
    input(seq, ticks, view);
  };
  phones.forEach((p) => p.send({ type: CT.READY, ready: 1 }));
  play(host, room, phones, seconds * 60, shooter(room, rng(seed)));
  const all = ph.all(S.SNAPSHOT);
  const snaps = all.slice(all.findIndex((s) => s.phase === PHASE.FIGHT));
  const firstSeq = snaps[0].ackSeq, lastSeq = Math.max(...sent.keys());
  const ticks = [];
  for (let seq = firstSeq; seq <= lastSeq; seq++) {
    const t = sent.get(seq);
    ticks.push(t ? [t.mx, t.my, t.yaw, t.pitch, t.buttons, t.hand, t.stance] : null);
  }
  const most = Math.max(...snaps.map((s) => s.me.recoilPitch)) / 100, shots = snaps.filter((s) => s.me.sinceShot < 34).length;
  process.stderr.write(`${gun}: ${snaps.length} snapshots, ${ticks.length} ticks, ${shots} with a shot in them, the recoil up to ${most} degrees\n`);
  return {
    gun,
    welcome: { you: ph.welcome.you, map: ph.welcome.map, speed: ph.welcome.speed, jump: ph.welcome.jump },
    first_seq: firstSeq,
    ticks,
    snapshots: snaps.map((s) => [s.tick, s.phase, s.ackSeq, s.queue, ...ME_FIELDS.map((f) => s.me[f])]),
  };
}

const out = {
  what: 'the recoil the room adds to a phone\'s aim, from the phone\'s own input ticks (design RECOIL)',
  made: 'node LoneWolfArena/Unity/Goldens/Match/recoil_vectors.mjs (server/match: test/room_harness.mjs, src/core/rules.js, combat.js)',
  me_fields: ME_FIELDS,
  runs: [run('groza', 31, 40), run('m1917', 32, 40), run('sg', 33, 40), run('sniper', 34, 40)],
};
process.stdout.write(JSON.stringify(out).replace(/\],\[/g, '],\n[') + '\n');
