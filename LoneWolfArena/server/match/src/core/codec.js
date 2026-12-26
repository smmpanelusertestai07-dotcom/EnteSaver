// Protocol v1 of the match server (design/MATCH_SERVER.txt is the spec): every message both ways,
// encoded and decoded from one table of layouts, so the room, the tests, the vectors and the load
// test share the same bytes. Fields are the wire's integers (an f32 field is a number that went
// through Math.fround); the helpers at the end turn game values into them and back.
//
// decodeClient / decodeServer throw a ProtoError: MALFORMED (a length or a count that is not the
// layout's), UNKNOWN_TYPE, BAD_VERSION (a HELLO or WELCOME of another protocol). A layout is exact:
// nothing may be missing and nothing may follow it.

export const PROTO = 1;

export const C = { HELLO: 0x01, INPUT: 0x02, PING: 0x03, PONG: 0x04, PICK: 0x05, READY: 0x06, LEAVE: 0x07, TAKE: 0x08, DROP: 0x09 };
export const S = {
  WELCOME: 0x81,
  SNAPSHOT: 0x82,
  ROSTER: 0x83,
  PING: 0x84,
  PONG: 0x85,
  ROUND: 0x86,
  KICK: 0x87,
  ERROR: 0x88,
  RESULT: 0x89,
  BAY: 0x8a,                  // the big map's match alone (core/bay/told.js): who is left, the water as far as it is told
  THINGS: 0x8b,               // ... and what lies round a phone's fighter
  SHOP: 0x8c,                 // a room with a counter alone (core/shop.js): the counter of the reader's own team
};

// INPUT buttons (one tick's u16).
export const BTN = {
  FIRE: 1 << 0,
  ADS: 1 << 1,
  JUMP: 1 << 2,
  SPRINT: 1 << 3,
  RELOAD: 1 << 4,
  HEAL: 1 << 5,
  THROW: 1 << 6,
  WALL: 1 << 7,
  REVIVE: 1 << 8,
  ASSIST: 1 << 9,
};
// The buttons that are presses (on one tick per press: kept when their tick comes late).
export const BTN_PRESSES = BTN.JUMP | BTN.RELOAD | BTN.HEAL | BTN.THROW | BTN.WALL;
export const BTN_KNOWN = 0x3ff;

export const KICK = {
  BAD_VERSION: 1,
  BAD_NUMBERS: 2,
  BAD_TICKET: 3,
  TICKET_EXPIRED: 4,
  TICKET_USED: 5,
  ROOM_FULL: 6,
  ROOM_CLOSED: 7,
  NO_HELLO: 8,
  BAD_MESSAGE: 9,
  TOO_BIG: 10,
  FLOOD: 11,
  REPLACED: 12,
  IDLE: 13,
  RESTARTED: 14,
  LEFT: 15,
  IMPOSSIBLE: 16,
  SLOW_LINE: 17,              // a paid room's join whose round trip the room measured over the cap (ROUND TRIPS)
};
export const ERR = { MALFORMED: 1, UNKNOWN_TYPE: 2, NOT_NOW: 3, BAD_PICK: 4 };
export const SHOP_FLAG = { HELMET: 1, HELMET_PAID: 2, BAGS: 4, FRAG: 8, KITS: 16, LAID: 32, READY: 64, LEFT: 128 };
export const PHASE = { LOBBY: 0, PREP: 1, FIGHT: 2, BREAK: 3, END: 4, VOID: 5 };
export const MODE = { SOLO: 1, DUO: 2, SQUAD: 3, BR: 4 };
export const EV = {
  SHOT: 1,
  HIT: 2,
  HURT: 3,
  DOWN: 4,
  REVIVED: 5,
  FRAG: 6,
  BOOM: 7,
  WALL: 8,
  WALL_HP: 9,
  WALL_GONE: 10,
  NOISE: 11,
};

// RECOIL: the share of each recoil kick the phone keeps in its own aim (the room adds the rest to
// the shot). A contract with the online phone, not a game number: the Godot game's own player.gd
// RECOIL_KEEP is its offline feel and may differ.
export const RECOIL_KEEP = 0.2;

export const MAX_INPUT_TICKS = 8;
export const MAX_TICKET = 1024;
export const MAX_NAME = 24;
export const MAX_CLIENT_BYTES = 96; // every client message but HELLO
export const MAX_HELLO_BYTES = 6 + MAX_TICKET;
export const NO_SEQ = 0xffffffff;
export const NONE = 255;

export class ProtoError extends Error {
  constructor(code, why) {
    super(why);
    this.code = code; // 'MALFORMED' | 'UNKNOWN_TYPE' | 'BAD_VERSION'
  }
}

// ---------------------------------------------------------------- layouts
// [name, kind]: kind is a scalar ('u8' 'i8' 'u16' 'i16' 'u32' 'f32'), ['str8', max] (u8 length +
// UTF-8 bytes), ['str16', max] (u16 length + ASCII), ['list', layout, max] (u8 count + items),
// ['u8list', max] (u8 count + u8 values) or ['ticks', layout] (INPUT's count + its ticks).

const TICK = [
  ['mx', 'i8'],
  ['my', 'i8'],
  ['yaw', 'u16'],
  ['pitch', 'i16'],
  ['buttons', 'u16'],
  ['hand', 'u8'],
  ['stance', 'u8'],
];

const ME = [
  ['x', 'f32'],
  ['y', 'f32'],
  ['z', 'f32'],
  ['vx', 'f32'],
  ['vy', 'f32'],
  ['vz', 'f32'],
  ['fnx', 'i16'],
  ['fny', 'i16'],
  ['fnz', 'i16'],
  ['stance', 'u8'],
  ['flags', 'u8'],
  ['stanceLock', 'u16'],
  ['sinceShot', 'u16'],
  ['hp', 'u16'],
  ['knockHp', 'u16'],
  ['hand', 'u8'],
  ['gun', 'u8'],
  ['gunMag', 'u8'],
  ['gunReserve', 'u16'],
  ['sideMag', 'u8'],
  ['sideReserve', 'u16'],
  ['cooldown', 'u16'],
  ['reload', 'u16'],
  ['bloom', 'u16'],
  ['burst', 'u8'],
  ['medkits', 'u8'],
  ['walls', 'u8'],
  ['frags', 'u8'],
  ['heal', 'u16'],
  ['throw', 'u16'],
  ['revive', 'u16'],
  ['recoilPitch', 'i16'],
  ['recoilYaw', 'i16'],
  ['zoneOut', 'u16'],
  ['partner', 'u8'],
  ['extra', 'u8'],
  ['eye', 'u16'],
];

const OTHER = [
  ['slot', 'u8'],
  ['x', 'i16'],
  ['y', 'i16'],
  ['z', 'i16'],
  ['yaw', 'u16'],
  ['pitch', 'i8'],
  ['flags', 'u16'],
  ['weapon', 'u8'],
  ['hp', 'u8'],
];

const FRAG_POS = [
  ['id', 'u8'],
  ['x', 'i16'],
  ['y', 'i16'],
  ['z', 'i16'],
];

const POS = [
  ['x', 'i16'],
  ['y', 'i16'],
  ['z', 'i16'],
];

export const EVENT_LAYOUTS = {
  [EV.SHOT]: [['shooter', 'u8'], ['weapon', 'u8'], ...POS, ['what', 'u8']],
  [EV.HIT]: [
    ['victim', 'u8'],
    ['zone', 'u8'],
    ['damage', 'u16'],
    ['flags', 'u8'],
  ],
  [EV.HURT]: [
    ['cause', 'u8'],
    ['dir', 'u8'],
    ['damage', 'u16'],
    ['zone', 'u8'],
    ['from', 'u8'],
  ],
  [EV.DOWN]: [
    ['victim', 'u8'],
    ['by', 'u8'],
    ['weapon', 'u8'],
    ['flags', 'u8'],
  ],
  [EV.REVIVED]: [
    ['slot', 'u8'],
    ['by', 'u8'],
  ],
  [EV.FRAG]: [['id', 'u8'], ['thrower', 'u8'], ...POS, ['vx', 'i16'], ['vy', 'i16'], ['vz', 'i16']],
  [EV.BOOM]: [['id', 'u8'], ...POS],
  [EV.WALL]: [['id', 'u8'], ['team', 'u8'], ...POS, ['yaw', 'u16'], ['hp', 'u16']],
  [EV.WALL_HP]: [
    ['id', 'u8'],
    ['hp', 'u16'],
  ],
  [EV.WALL_GONE]: [['id', 'u8']],
  [EV.NOISE]: [['what', 'u8'], ...POS],
};

const CLIENT = {
  [C.HELLO]: [
    ['proto', 'u8'],
    ['numbers', 'u16'],
    ['ticket', ['str16', MAX_TICKET]],
  ],
  [C.INPUT]: [
    ['count', 'u8'],
    ['seq', 'u32'],
    ['viewTick', 'u32'],
    ['viewFrac', 'u8'],
    ['ticks', ['ticks', TICK]],
  ],
  [C.PING]: [['time', 'u32']],
  [C.PONG]: [['time', 'u32']],
  [C.PICK]: [['gun', 'u8']],
  [C.READY]: [['ready', 'u8']],
  [C.LEAVE]: [],
  [C.TAKE]: [['id', 'u16']],
  [C.DROP]: [['what', 'u8']],
};

const SERVER = {
  [S.WELCOME]: [
    ['proto', 'u8'],
    ['numbers', 'u16'],
    ['you', 'u8'],
    ['team', 'u8'],
    ['mode', 'u8'],
    ['map', 'u8'],
    ['tickHz', 'u8'],
    ['snapEvery', 'u8'],
    ['inputBatch', 'u8'],
    ['maxPlayers', 'u8'],
    ['tick', 'u32'],
    ['nextSeq', 'u32'],
    ['rounds', 'u8'],
    ['ruleFlags', 'u8'],
    ['hp', 'u16'],
    ['speed', 'u8'],
    ['jump', 'u8'],
    ['gunMode', 'u8'],
    ['gun', 'u8'],
  ],
  [S.SNAPSHOT]: [
    ['tick', 'u32'],
    ['ackSeq', 'u32'],
    ['queue', 'u8'],
    ['phase', 'u8'],
    ['me', ['struct', ME]],
    ['others', ['list', OTHER, 255]],
    ['frags', ['list', FRAG_POS, 255]],
    ['events', ['events', 255]],
  ],
  [S.ROSTER]: [
    [
      'players',
      [
        'list',
        [
          ['slot', 'u8'],
          ['team', 'u8'],
          ['flags', 'u8'],
          ['name', ['str8', MAX_NAME]],
          ['outfit', ['str8', MAX_NAME]],
        ],
        255,
      ],
    ],
  ],
  [S.PING]: [['time', 'u32']],
  [S.PONG]: [
    ['time', 'u32'],
    ['tick', 'u32'],
  ],
  [S.ROUND]: [
    ['phase', 'u8'],
    ['round', 'u8'],
    ['phaseStart', 'u32'],
    ['phaseEnd', 'u32'],
    ['scores', ['u8list', 255]],
    ['lastWinner', 'u8'],
    ['flags', 'u8'],
    ['gun', 'u8'],
    ['picker', 'u8'],
    ['pickMask', 'u16'],
    ['zoneFromX', 'i16'],
    ['zoneFromZ', 'i16'],
    ['zoneToX', 'i16'],
    ['zoneToZ', 'i16'],
    ['zoneStartR', 'u16'],
    ['stage2', 'u16'],
    ['fightStart', 'u32'],
  ],
  [S.BAY]: [
    ['alive', 'u8'],
    ['place', 'u8'],                    // this phone's own: 0 while it is still in
    ['kills', 'u8'],
    ['side', 'u8'],                     // the gun in its second hand, 255: none (YOUR STATE has its rounds: sideMag, sideReserve)
    ['vest', 'u8'], ['helmet', 'u8'],   // what it wears: 0 none, level 1 or 2
    ['order', ['u8list', 9]],           // the places that went under or were told to go, in their order
    ['places', ['u8list', 255]],        // every slot's place, once the match is over
  ],
  [S.THINGS]: [
    ['gone', ['list', [['id', 'u16']], 255]],
    ['here', ['list', [['id', 'u16'], ['kind', 'u8'], ['gun', 'u8'], ['count', 'u8'], ...POS], 255]],
  ],
  [S.KICK]: [['reason', 'u8']],
  [S.ERROR]: [
    ['code', 'u8'],
    ['about', 'u8'],
  ],
  [S.SHOP]: [
    ['flags', 'u8'],                    // 1: the last round, everybody has the most
    ['gotRound', 'u16'],                // the reader's own: what the round before brought it, and its kills
    ['gotKills', 'u16'],
    [
      'men',
      [
        'list',
        [
          ['slot', 'u8'],
          ['points', 'u16'],
          ['gun', 'u8'],                // 255: none (the side arm)
          ['gunOld', 'u8'],             // the gun it came to the counter with
          ['gunPaid', 'u16'],           // paid here for the gun it has now
          ['vest', 'u8'],               // 0, 1 light, 2 full; + 4 x the one it came with
          ['vestPaid', 'u16'],
          ['flags', 'u8'],              // SHOP_FLAG
        ],
        255,
      ],
    ],
  ],
  [S.RESULT]: [
    ['winner', 'u8'],
    ['reason', 'u8'],
    ['tick', 'u32'],
    [
      'players',
      [
        'list',
        [
          ['slot', 'u8'],
          ['team', 'u8'],
          ['kills', 'u8'],
          ['deaths', 'u8'],
          ['damage', 'u16'],
          ['headshots', 'u8'],
          ['flags', 'u8'],
        ],
        255,
      ],
    ],
  ],
};

const SIZE = { u8: 1, i8: 1, u16: 2, i16: 2, u32: 4, f32: 4 };
const RANGE = {
  u8: [0, 0xff],
  i8: [-0x80, 0x7f],
  u16: [0, 0xffff],
  i16: [-0x8000, 0x7fff],
  u32: [0, 0xffffffff],
};

export const ME_BYTES = ME.reduce((n, [, k]) => n + SIZE[k], 0);
export const OTHER_BYTES = OTHER.reduce((n, [, k]) => n + SIZE[k], 0);
export const TICK_BYTES = TICK.reduce((n, [, k]) => n + SIZE[k], 0);

const utf8 = new TextEncoder();
const fromUtf8 = new TextDecoder('utf-8', { fatal: true });

// ---------------------------------------------------------------- writing

// One growing scratch buffer per writer: a message is built in it and copied out once.
export class Writer {
  constructor(size = 4096) {
    this.buf = new ArrayBuffer(size);
    this.dv = new DataView(this.buf);
    this.u8 = new Uint8Array(this.buf);
    this.at = 0;
  }

  need(n) {
    if (this.at + n <= this.buf.byteLength) return;
    let size = this.buf.byteLength * 2;
    while (size < this.at + n) size *= 2;
    const next = new ArrayBuffer(size);
    new Uint8Array(next).set(this.u8.subarray(0, this.at));
    this.buf = next;
    this.dv = new DataView(next);
    this.u8 = new Uint8Array(next);
  }

  scalar(kind, v, name) {
    if (kind === 'f32') {
      if (typeof v !== 'number' || !Number.isFinite(v)) throw new TypeError(`${name}: not a finite number`);
      this.need(4);
      this.dv.setFloat32(this.at, v, true);
      this.at += 4;
      return;
    }
    const r = RANGE[kind];
    if (!Number.isInteger(v) || v < r[0] || v > r[1]) throw new TypeError(`${name}: ${v} is not a ${kind}`);
    this.need(SIZE[kind]);
    switch (kind) {
      case 'u8':
        this.dv.setUint8(this.at, v);
        break;
      case 'i8':
        this.dv.setInt8(this.at, v);
        break;
      case 'u16':
        this.dv.setUint16(this.at, v, true);
        break;
      case 'i16':
        this.dv.setInt16(this.at, v, true);
        break;
      case 'u32':
        this.dv.setUint32(this.at, v, true);
        break;
    }
    this.at += SIZE[kind];
  }

  bytes(b) {
    this.need(b.length);
    this.u8.set(b, this.at);
    this.at += b.length;
  }

  done() {
    return this.u8.slice(0, this.at);
  }
}

function writeFields(w, layout, msg) {
  for (const [name, kind] of layout) {
    const v = msg[name];
    if (typeof kind === 'string') {
      w.scalar(kind, v, name);
      continue;
    }
    switch (kind[0]) {
      case 'struct':
        if (v === null || typeof v !== 'object') throw new TypeError(`${name}: not an object`);
        writeFields(w, kind[1], v);
        break;
      case 'str8': {
        const b = utf8.encode(String(v));
        if (b.length > kind[1]) throw new TypeError(`${name}: longer than ${kind[1]} bytes`);
        w.scalar('u8', b.length, name);
        w.bytes(b);
        break;
      }
      case 'str16': {
        const s = String(v);
        if (!/^[\x20-\x7e]*$/.test(s)) throw new TypeError(`${name}: not printable ASCII`);
        if (s.length < 1 || s.length > kind[1]) throw new TypeError(`${name}: length ${s.length}`);
        w.scalar('u16', s.length, name);
        w.bytes(utf8.encode(s));
        break;
      }
      case 'list':
        if (!Array.isArray(v) || v.length > kind[2]) throw new TypeError(`${name}: not a list of <= ${kind[2]}`);
        w.scalar('u8', v.length, name);
        for (const item of v) writeFields(w, kind[1], item);
        break;
      case 'u8list':
        if (!Array.isArray(v) || v.length > kind[1]) throw new TypeError(`${name}: not a list of <= ${kind[1]}`);
        w.scalar('u8', v.length, name);
        for (const x of v) w.scalar('u8', x, name);
        break;
      case 'events':
        if (!Array.isArray(v) || v.length > kind[1]) throw new TypeError(`${name}: not a list of <= ${kind[1]}`);
        w.scalar('u8', v.length, name);
        for (const e of v) {
          const l = EVENT_LAYOUTS[e.kind];
          if (!l) throw new TypeError(`event kind ${e.kind}`);
          w.scalar('u8', e.kind, 'kind');
          writeFields(w, l, e);
        }
        break;
      case 'ticks':
        if (!Array.isArray(v) || v.length < 1 || v.length > MAX_INPUT_TICKS || v.length !== msg.count) {
          throw new TypeError(`${name}: 1..${MAX_INPUT_TICKS} ticks, as many as count`);
        }
        for (const t of v) writeFields(w, kind[1], t);
        break;
      default:
        throw new TypeError(`layout kind ${kind[0]}`);
    }
  }
}

function encodeWith(table, msg, w) {
  const layout = table[msg.type];
  if (!layout) throw new TypeError(`unknown message type ${msg.type}`);
  w.at = 0;
  w.scalar('u8', msg.type, 'type');
  writeFields(w, layout, msg);
  return w.done();
}

const shared = new Writer(1024);

export function encodeClient(msg, w = shared) {
  if (msg.type === C.INPUT && msg.count === undefined) msg = { ...msg, count: msg.ticks.length };
  return encodeWith(CLIENT, msg, w);
}

export function encodeServer(msg, w = shared) {
  return encodeWith(SERVER, msg, w);
}

// ---------------------------------------------------------------- reading

class Reader {
  constructor(bytes) {
    this.u8 = bytes;
    this.dv = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
    this.at = 0;
  }

  take(n) {
    if (this.at + n > this.u8.length) throw new ProtoError('MALFORMED', 'message too short');
    const at = this.at;
    this.at += n;
    return at;
  }

  scalar(kind) {
    const at = this.take(SIZE[kind]);
    switch (kind) {
      case 'u8':
        return this.dv.getUint8(at);
      case 'i8':
        return this.dv.getInt8(at);
      case 'u16':
        return this.dv.getUint16(at, true);
      case 'i16':
        return this.dv.getInt16(at, true);
      case 'u32':
        return this.dv.getUint32(at, true);
      case 'f32':
        return this.dv.getFloat32(at, true);
    }
    throw new TypeError(kind);
  }
}

function readFields(r, layout, out) {
  for (const [name, kind] of layout) {
    if (typeof kind === 'string') {
      out[name] = r.scalar(kind);
      continue;
    }
    switch (kind[0]) {
      case 'struct':
        out[name] = readFields(r, kind[1], {});
        break;
      case 'str8': {
        const n = r.scalar('u8');
        if (n > kind[1]) throw new ProtoError('MALFORMED', `${name} too long`);
        const at = r.take(n);
        try {
          out[name] = fromUtf8.decode(r.u8.subarray(at, at + n));
        } catch {
          throw new ProtoError('MALFORMED', `${name} is not UTF-8`);
        }
        break;
      }
      case 'str16': {
        const n = r.scalar('u16');
        if (n < 1 || n > kind[1]) throw new ProtoError('MALFORMED', `${name} length ${n}`);
        const at = r.take(n);
        const b = r.u8.subarray(at, at + n);
        for (const c of b) if (c < 0x20 || c > 0x7e) throw new ProtoError('MALFORMED', `${name} is not ASCII`);
        out[name] = String.fromCharCode(...b);
        break;
      }
      case 'list': {
        const n = r.scalar('u8');
        const list = new Array(n);
        for (let i = 0; i < n; i++) list[i] = readFields(r, kind[1], {});
        out[name] = list;
        break;
      }
      case 'u8list': {
        const n = r.scalar('u8');
        if (n > kind[1]) throw new ProtoError('MALFORMED', `${name}: ${n} values`);
        const list = new Array(n);
        for (let i = 0; i < n; i++) list[i] = r.scalar('u8');
        out[name] = list;
        break;
      }
      case 'events': {
        const n = r.scalar('u8');
        const list = new Array(n);
        for (let i = 0; i < n; i++) {
          const kindByte = r.scalar('u8');
          const l = EVENT_LAYOUTS[kindByte];
          if (!l) throw new ProtoError('MALFORMED', `event kind ${kindByte}`);
          list[i] = readFields(r, l, { kind: kindByte });
        }
        out[name] = list;
        break;
      }
      case 'ticks': {
        const n = out.count;
        if (!(n >= 1 && n <= MAX_INPUT_TICKS)) throw new ProtoError('MALFORMED', `input count ${n}`);
        const list = new Array(n);
        for (let i = 0; i < n; i++) list[i] = readFields(r, kind[1], {});
        out[name] = list;
        break;
      }
      default:
        throw new TypeError(`layout kind ${kind[0]}`);
    }
  }
  return out;
}

function decodeWith(table, bytes, helloType) {
  if (!(bytes instanceof Uint8Array)) bytes = new Uint8Array(bytes);
  if (bytes.length < 1) throw new ProtoError('MALFORMED', 'empty message');
  const type = bytes[0];
  const layout = table[type];
  if (!layout) throw new ProtoError('UNKNOWN_TYPE', `type 0x${type.toString(16)}`);
  // The version byte comes first in HELLO / WELCOME in every version: another one is told apart
  // from a broken message.
  if (type === helloType && bytes.length >= 2 && bytes[1] !== PROTO) {
    throw new ProtoError('BAD_VERSION', `protocol ${bytes[1]}`);
  }
  const r = new Reader(bytes);
  r.at = 1;
  const msg = readFields(r, layout, { type });
  if (r.at !== bytes.length) throw new ProtoError('MALFORMED', `${bytes.length - r.at} bytes past the end`);
  return msg;
}

export function decodeClient(bytes) {
  return decodeWith(CLIENT, bytes, C.HELLO);
}

export function decodeServer(bytes) {
  return decodeWith(SERVER, bytes, S.WELCOME);
}

// ---------------------------------------------------------------- game values <-> wire

const TAU = Math.PI * 2;
const HALF_PI = Math.PI / 2;

const clampInt = (v, lo, hi) => Math.min(hi, Math.max(lo, Math.round(v)));

export const q = {
  yaw16: (rad) => {
    const t = (((rad % TAU) + TAU) % TAU) / TAU;
    return Math.round(t * 65536) & 0xffff;
  },
  yawOf16: (v) => (v * TAU) / 65536,
  pitch16: (rad) => clampInt((rad * 32767) / HALF_PI, -32767, 32767),
  pitchOf16: (v) => (v * HALF_PI) / 32767,
  pitch8: (rad) => clampInt((rad * 127) / HALF_PI, -127, 127),
  pitchOf8: (v) => (v * HALF_PI) / 127,
  pos16: (m) => clampInt(m * 64, -32768, 32767),
  posOf16: (v) => v / 64,
  vel16: (ms) => clampInt(ms * 64, -32768, 32767),
  stick8: (x) => clampInt(x * 127, -127, 127),
  stickOf8: (v) => Math.max(v, -127) / 127,
  n16: (c) => clampInt(c * 32767, -32767, 32767),
  nOf16: (v) => v / 32767,
  ms16: (s) => clampInt(s * 1000, 0, 65535),
  hp10: (hp) => clampInt(hp * 10, 0, 65535),
  dir8: (rad) => Math.round(((((rad % TAU) + TAU) % TAU) / TAU) * 256) & 0xff,
  zoneR16: (m) => clampInt(m * 16, 0, 65535),
};
