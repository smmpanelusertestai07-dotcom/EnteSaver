// A room on the big map with n phones, for its tests and its load (bay_room.test.mjs, load/bay_rooms.mjs), and a walker who
// goes along the map's own ways (the points and free lines the game's bots walk) and shoots at whom he sees.
import { readFileSync } from 'node:fs';
import { FakeHost, Phone, claims } from './room_harness.mjs';
import { BTN, MODE } from '../src/core/codec.js';
import { MatchRoom } from '../src/core/room.js';
import { BAY_MAP } from '../src/core/bay/map.js';
import { BYTES, readBay } from '../../../tools/match/bay_map.mjs';

export function bayRoom(n, { seed = 7, host = null } = {}) {
  const players = [], tickets = {};
  for (let s = 0; s < n; s++) {
    players.push({ slot: s, team: s, account: `acct-${s}` });
    tickets[`t${s}`] = claims(s, { mode: MODE.BR, team: s });
  }
  host ??= new FakeHost({ seed, tickets });
  host.tickets = tickets;
  const room = new MatchRoom(host, { id: 'room-1', mode: MODE.BR, map: BAY_MAP, teams: n, maxPlayers: n, players, rules: null });
  room.start();
  return { host, room };
}

/** n phones in, each ready. */
export function allIn(room, n) {
  return Array.from({ length: n }, (_, s) => {
    const ph = new Phone(room);
    ph.hello(`t${s}`);
    ph.send({ type: 6, ready: 1 });
    return ph;
  });
}

const map = readBay(readFileSync(BYTES)), to = map.ways.map(() => []);
for (const [a, b] of map.edges) { to[a].push(b); to[b].push(a); }

/** The points of the ways within r of the middle of the map: the village there. */
export const village = (r) => map.ways.filter((p) => Math.hypot(p[0], p[2]) < r);

/**
 * What a walker's phone sends each tick: from point to point of the ways, at a run; with fights: a burst at a man it sees; sky:
 * bursts into the sky; home: not farther than so many metres from the middle.
 */
export function walker(room, { fights = false, sky = false, home = 0 } = {}) {
  const mind = new Map();
  return (ph) => {
    const slot = ph.welcome.you, f = room.match.fighters[slot], b = f.m.body;
    let w = mind.get(slot);
    if (!w) {
      let best = 0;
      for (let i = 1; i < map.ways.length; i++) if (far(map.ways[i], b) < far(map.ways[best], b)) best = i;
      mind.set(slot, (w = { at: best, was: -1, t: 0, turn: slot * 7 }));
    }
    if (far(map.ways[w.at], b) < 0.7 || ++w.t > 400) {
      let on = to[w.at].filter((i) => i !== w.was);
      if (home && on.some((i) => Math.hypot(map.ways[i][0], map.ways[i][2]) < home)) on = on.filter((i) => Math.hypot(map.ways[i][0], map.ways[i][2]) < home);
      const next = on.length ? on[(w.turn = (w.turn * 31 + 17) % 1009) % on.length] : w.was;
      w.was = w.at; w.at = next < 0 ? w.at : next; w.t = 0;
    }
    const p = map.ways[w.at];
    let yaw = Math.atan2(-(p[0] - b.x), -(p[2] - b.z)), pitch = 0, buttons = BTN.SPRINT, mx = 0, my = 1;
    if (sky && f.gunId !== 255 && (room.tick + slot * 17) % 120 < 40) { buttons = BTN.FIRE; pitch = 0.9; }
    if (fights && f.gunId !== 255) {
      const seen = room.match.fighters.find((o) => o && o !== f && o.alive && room.sees(slot, o.slot) && far([o.m.body.x, 0, o.m.body.z], b) < 60);
      if (seen) {
        const o = seen.m.body, d = Math.sqrt(far([o.x, 0, o.z], b));
        yaw = Math.atan2(-(o.x - b.x), -(o.z - b.z)); pitch = Math.atan2(o.y - b.y - 0.2, Math.max(1, Math.hypot(o.x - b.x, o.z - b.z)));
        buttons = room.tick % 40 < 24 ? BTN.FIRE | BTN.ASSIST : 0; mx = 0.7; my = d > 5 ? 0.7 : -0.5;
      }
    }
    return { mx, my, yaw, pitch, buttons, hand: f.gunId === 255 ? 1 : 0 };
  };
}
const far = (p, b) => (p[0] - b.x) ** 2 + (p[2] - b.z) ** 2;
