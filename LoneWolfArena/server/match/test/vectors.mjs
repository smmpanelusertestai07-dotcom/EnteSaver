// The protocol's test vectors (test/vectors/protocol_v1.json), built from the codec itself: one
// example of every message both ways, the malformed ones the room must refuse, and the wire
// conversions. The Unity client checks its own codec against the file; codec.test.mjs checks the
// file is what this builds (so it cannot go stale). Rewrite it after a change:
//   node match/test/make_vectors.mjs        (from server/)
import { BTN, C, ERR, EV, KICK, MODE, NO_SEQ, PHASE, PROTO, S, encodeClient, encodeServer, q } from '../src/core/codec.js';
import { NUMBERS_V, WEAPON_IDS, KIT } from '../src/core/gen/weapons.js';

const f = Math.fround;

export const SAMPLES = [
  ['hello', 'c2s', { type: C.HELLO, proto: PROTO, numbers: NUMBERS_V, ticket: 'eyJyIjoiYWJjIn0.c2ln' }],
  [
    'input_2_ticks',
    'c2s',
    {
      type: C.INPUT,
      count: 2,
      seq: 1200,
      viewTick: 5321,
      viewFrac: 128,
      ticks: [
        { mx: 0, my: 127, yaw: q.yaw16(0.6), pitch: q.pitch16(-0.1), buttons: BTN.FIRE | BTN.SPRINT, hand: 0, stance: 0 },
        { mx: -64, my: 100, yaw: q.yaw16(0.61), pitch: q.pitch16(-0.09), buttons: BTN.FIRE | BTN.JUMP, hand: 0, stance: 0 },
      ],
    },
  ],
  [
    'input_4_ticks',
    'c2s',
    {
      type: C.INPUT,
      count: 4,
      seq: 0,
      viewTick: 0,
      viewFrac: 0,
      ticks: [
        { mx: 127, my: -127, yaw: 0, pitch: 32767, buttons: BTN.ADS, hand: 2, stance: 1 },
        { mx: 0, my: 0, yaw: 65535, pitch: -32767, buttons: BTN.RELOAD, hand: 2, stance: 1 },
        { mx: 0, my: 0, yaw: 16384, pitch: 0, buttons: BTN.HEAL | BTN.REVIVE, hand: 1, stance: 2 },
        { mx: 1, my: -1, yaw: 32768, pitch: 1, buttons: BTN.THROW | BTN.WALL | BTN.ASSIST, hand: 0, stance: 0 },
      ],
    },
  ],
  ['ping', 'c2s', { type: C.PING, time: 123456789 }],
  ['pong', 'c2s', { type: C.PONG, time: 4000000000 }],
  ['pick', 'c2s', { type: C.PICK, gun: 5 }],
  ['ready', 'c2s', { type: C.READY, ready: 1 }],
  ['leave', 'c2s', { type: C.LEAVE }],
  ['take', 'c2s', { type: C.TAKE, id: 517 }],
  ['drop', 'c2s', { type: C.DROP, what: 2 }],
  [
    'welcome',
    's2c',
    {
      type: S.WELCOME,
      proto: PROTO,
      numbers: NUMBERS_V,
      you: 1,
      team: 1,
      mode: MODE.SOLO,
      map: 1,
      tickHz: 60,
      snapEvery: 2,
      inputBatch: 2,
      maxPlayers: 2,
      tick: 600,
      nextSeq: 0,
      rounds: 5,
      ruleFlags: 0b111000,
      hp: 200,
      speed: 100,
      jump: 100,
      gunMode: 0,
      gun: 0,
    },
  ],
  [
    'snapshot',
    's2c',
    {
      type: S.SNAPSHOT,
      tick: 7202,
      ackSeq: 1199,
      queue: 2,
      phase: PHASE.FIGHT,
      me: {
        x: f(-23.25),
        y: f(0.000827),
        z: f(1.5),
        vx: f(4.6),
        vy: f(0),
        vz: f(-0.125),
        fnx: 0,
        fny: 32767,
        fnz: 0,
        stance: 0,
        flags: 0b1001,
        stanceLock: 0,
        sinceShot: 120,
        hp: 1835,
        knockHp: 0,
        hand: 0,
        gun: 0,
        gunMag: 27,
        gunReserve: 120,
        sideMag: 12,
        sideReserve: 24,
        cooldown: 33,
        reload: 0,
        bloom: 750,
        burst: 3,
        medkits: 2,
        walls: 2,
        frags: 1,
        heal: 0,
        throw: 0,
        revive: 0,
        recoilPitch: 31,
        recoilYaw: -4,
        zoneOut: 0,
        partner: 255,
        extra: 0,
        eye: 1467,
      },
      others: [
        {
          slot: 0,
          x: q.pos16(20.5),
          y: q.pos16(0),
          z: q.pos16(-3.25),
          yaw: q.yaw16(Math.PI / 2),
          pitch: q.pitch8(0.2),
          flags: 0b1000000010001,
          weapon: 0,
          hp: 140,
        },
      ],
      frags: [{ id: 3, x: q.pos16(1), y: q.pos16(2.5), z: q.pos16(-1) }],
      events: [
        { kind: EV.SHOT, shooter: 1, weapon: 0, x: q.pos16(20.5), y: q.pos16(1.4), z: q.pos16(-3.2), what: 3 },
        { kind: EV.HIT, victim: 0, zone: 0, damage: 770, flags: 0 },
        { kind: EV.HURT, cause: 0, dir: q.dir8(Math.PI), damage: 270, zone: 1, from: 0 },
        { kind: EV.DOWN, victim: 0, by: 1, weapon: 0, flags: 0b101 },
        { kind: EV.REVIVED, slot: 2, by: 3 },
        {
          kind: EV.FRAG,
          id: 3,
          thrower: 255,
          x: q.pos16(1),
          y: q.pos16(2.5),
          z: q.pos16(-1),
          vx: q.vel16(-8.5),
          vy: q.vel16(4),
          vz: q.vel16(14.75),
        },
        { kind: EV.BOOM, id: 2, x: q.pos16(-4), y: q.pos16(0.25), z: q.pos16(7) },
        { kind: EV.WALL, id: 1, team: 0, x: q.pos16(-20), y: 0, z: q.pos16(2), yaw: q.yaw16(-Math.PI / 2), hp: 600 },
        { kind: EV.WALL_HP, id: 1, hp: 350 },
        { kind: EV.WALL_GONE, id: 1 },
        { kind: EV.NOISE, what: 0, x: q.pos16(10), y: q.pos16(2), z: q.pos16(-6) },
      ],
    },
  ],
  [
    'snapshot_empty',
    's2c',
    {
      type: S.SNAPSHOT,
      tick: 0,
      ackSeq: NO_SEQ,
      queue: 0,
      phase: PHASE.LOBBY,
      me: {
        x: f(23),
        y: f(0),
        z: f(0),
        vx: 0,
        vy: 0,
        vz: 0,
        fnx: 0,
        fny: 0,
        fnz: 0,
        stance: 0,
        flags: 0b11001000,
        stanceLock: 0,
        sinceShot: 65535,
        hp: 2000,
        knockHp: 0,
        hand: 1,
        gun: 255,
        gunMag: 0,
        gunReserve: 0,
        sideMag: 12,
        sideReserve: 24,
        cooldown: 0,
        reload: 0,
        bloom: 0,
        burst: 0,
        medkits: 2,
        walls: 2,
        frags: 1,
        heal: 0,
        throw: 0,
        revive: 0,
        recoilPitch: 0,
        recoilYaw: 0,
        zoneOut: 0,
        partner: 255,
        extra: 1,
        eye: 1600,
      },
      others: [],
      frags: [],
      events: [],
    },
  ],
  [
    'roster',
    's2c',
    {
      type: S.ROSTER,
      players: [
        { slot: 0, team: 0, flags: 0b011, name: 'PLAYER ONE', outfit: 'default' },
        { slot: 1, team: 1, flags: 0b001, name: 'ÆSIR Ω', outfit: 'outfit_2' },
      ],
    },
  ],
  ['server_ping', 's2c', { type: S.PING, time: 987654 }],
  ['server_pong', 's2c', { type: S.PONG, time: 123456789, tick: 7200 }],
  [
    'round',
    's2c',
    {
      type: S.ROUND,
      phase: PHASE.PREP,
      round: 3,
      phaseStart: 9000,
      phaseEnd: 9900,
      scores: [1, 1],
      lastWinner: 0,
      flags: 0b11,
      gun: 255,
      picker: 1,
      pickMask: 0b111111111110,
      zoneFromX: 0,
      zoneFromZ: 0,
      zoneToX: q.pos16(-6.5),
      zoneToZ: q.pos16(4.25),
      zoneStartR: q.zoneR16(47),
      stage2: 90,
      fightStart: 0,
    },
  ],
  [
    'shop',
    's2c',
    {
      type: S.SHOP,
      flags: 1,
      gotRound: 2200,
      gotKills: 400,
      men: [
        { slot: 1, points: 2900, gun: 6, gunOld: 255, gunPaid: 2000, vest: 6, vestPaid: 600, flags: 0b01000101 },
        { slot: 3, points: 9000, gun: 255, gunOld: 255, gunPaid: 0, vest: 0, vestPaid: 0, flags: 0 },
      ],
    },
  ],
  ['kick', 's2c', { type: S.KICK, reason: KICK.FLOOD }],
  ['error', 's2c', { type: S.ERROR, code: 4, about: C.PICK }],
  [
    'result',
    's2c',
    {
      type: S.RESULT,
      winner: 1,
      reason: 0,
      tick: 40000,
      players: [
        { slot: 0, team: 0, kills: 3, deaths: 5, damage: 1543, headshots: 2, flags: 0 },
        { slot: 1, team: 1, kills: 5, deaths: 3, damage: 2010, headshots: 4, flags: 0 },
      ],
    },
  ],
  ['bay', 's2c', { type: S.BAY, alive: 17, place: 0, kills: 2, side: 6, vest: 1, helmet: 2, order: [3, 8, 5], places: [] }],
  ['bay_over', 's2c', { type: S.BAY, alive: 1, place: 3, kills: 0, side: 255, vest: 0, helmet: 0, order: [3, 8, 5, 6, 2, 0, 7, 4, 1], places: [3, 1, 0, 2] }],
  [
    'things',
    's2c',
    {
      type: S.THINGS,
      gone: [{ id: 5 }, { id: 639 }],
      here: [
        { id: 7, kind: 0, gun: 11, count: 5, x: -9600, y: 512, z: 12384 },
        { id: 300, kind: 2, gun: 255, count: 3, x: 1, y: 2, z: -3 },
      ],
    },
  ],
];

const hex = (b) => Buffer.from(b).toString('hex');

// Messages the room (c2s) or the phone (s2c) must refuse, and with what.
function badOnes(good) {
  const out = [];
  for (const [name, dir, bytes] of good) {
    out.push({ name: `${name}_short`, dir, hex: hex(bytes.subarray(0, bytes.length - 1)), error: 'MALFORMED' });
    out.push({ name: `${name}_long`, dir, hex: hex(Buffer.concat([bytes, Buffer.from([0])])), error: 'MALFORMED' });
  }
  const raw = (name, dir, bytes, error) => out.push({ name, dir, hex: hex(Uint8Array.from(bytes)), error });
  raw('empty', 'c2s', [], 'MALFORMED');
  raw('unknown_type', 'c2s', [0x7f], 'UNKNOWN_TYPE');
  raw('server_type_from_client', 'c2s', [S.KICK, 1], 'UNKNOWN_TYPE');
  raw('unknown_type_s2c', 's2c', [0x9f, 0], 'UNKNOWN_TYPE');
  raw('bay_ten_places', 's2c', [S.BAY, 9, 0, 0, 255, 0, 0, 10, 0, 1, 2, 3, 4, 5, 6, 7, 8, 0, 0], 'MALFORMED');
  raw('hello_proto_2', 'c2s', [C.HELLO, 2, 2, 0, 1, 0, 0x41], 'BAD_VERSION');
  raw('hello_proto_0_short', 'c2s', [C.HELLO, 0], 'BAD_VERSION');
  raw('welcome_proto_2', 's2c', [S.WELCOME, 2, ...new Array(26).fill(0)], 'BAD_VERSION');
  raw('hello_empty_ticket', 'c2s', [C.HELLO, 1, 2, 0, 0, 0], 'MALFORMED');
  raw('hello_ticket_not_ascii', 'c2s', [C.HELLO, 1, 2, 0, 2, 0, 0x41, 0xc3], 'MALFORMED');
  const longTicket = [C.HELLO, 1, 2, 0, 0x01, 0x04, ...new Array(1025).fill(0x41)];
  raw('hello_ticket_1025', 'c2s', longTicket, 'MALFORMED');
  raw('input_count_0', 'c2s', [C.INPUT, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0], 'MALFORMED');
  raw('input_count_9', 'c2s', [C.INPUT, 9, ...new Array(9 + 90).fill(0)], 'MALFORMED');
  raw('roster_name_not_utf8', 's2c', [S.ROSTER, 1, 0, 0, 0, 1, 0xff, 0], 'MALFORMED');
  raw('roster_name_25_bytes', 's2c', [S.ROSTER, 1, 0, 0, 0, 25, ...new Array(25).fill(0x41), 0], 'MALFORMED');
  return out;
}

const QUANT = {
  yaw16: [0, 0.6, Math.PI, -Math.PI / 2, 2 * Math.PI - 1e-6, 7],
  pitch16: [0, 0.35, -0.5, Math.PI / 2, -2],
  pitch8: [0, 0.2, -1.2],
  pos16: [0, 0.3, -23.0, 511.99, -600],
  vel16: [0, 17.5, -4.2],
  stick8: [0, 0.4, -1, 1.5],
  n16: [0, 1, -0.7071068],
  ms16: [0, 0.2, 0.45, 70],
  hp10: [0, 199.95, 75.5],
  dir8: [0, Math.PI, -Math.PI / 4],
  zoneR16: [0.5, 47],
};

export function buildVectors() {
  const good = [];
  const messages = [];
  for (const [name, dir, msg] of SAMPLES) {
    const bytes = Buffer.from(dir === 'c2s' ? encodeClient(msg) : encodeServer(msg));
    good.push([name, dir, bytes]);
    messages.push({ name, dir, hex: hex(bytes), fields: msg });
  }
  const quant = {};
  for (const [fn, xs] of Object.entries(QUANT)) quant[fn] = xs.map((x) => [x, q[fn](x)]);
  return {
    proto: PROTO,
    note:
      'design/MATCH_SERVER.txt protocol v1. messages: hex = the exact bytes of fields (the wire integers; ' +
      'f32 fields are exact floats). bad: bytes the receiver must refuse with that error. quant: ' +
      '[game value, wire integer] for each conversion of the design (codec.js q). constants: the ' +
      'numbers version, the weapon index list (a weapon byte is its place here) and the codes by name.',
    constants: {
      numbers: NUMBERS_V,
      weapons: WEAPON_IDS,
      kit: { gun: KIT.GUN, fists: KIT.FISTS, side: KIT.SIDE },
      client_types: C, server_types: S, buttons: BTN, kick: KICK, error: ERR, phase: PHASE, mode: MODE, events: EV,
    },
    messages,
    bad: badOnes(good),
    quant,
  };
}
