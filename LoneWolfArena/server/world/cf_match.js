// wolf-world-match: the match server as it is (../match/src/cf/index.js), its rooms and its matchmaker
// counted for the world's day (cf_day.js). Two things are added. The matchmaker asks the day before it makes
// a room, and nobody waits for a match that the day has no room for: he hears "full", as from a machine
// that has no room (the game says SERVER IS FULL). And only a seat's own address leads to a room's object.
import match, { MatchRoomObject as PlainRoom, MatchmakerObject as PlainMaker } from '../match/src/cf/index.js';
import { kicked, roomOf, unpacked } from '../match/src/cf/door.js';
import { KICK, MODE } from '../match/src/core/codec.js';
import { counted } from './cf_count.js';
import { dayOf, nothing } from './cf_day.js';

const ROOM = /^\/v1\/match\/([^/]+)$/;

/**
 * A room's address needs no gate: it comes with a seat, and with it the room's pass (the setting room_pass,
 * which is on in this world). Without the pass this Worker says what a room that is not there says (the match
 * server itself: 404); a room's object is for the players of its match only.
 */
export default {
  async fetch(req, env) {
    const name = ROOM.exec(new URL(req.url).pathname)?.[1];
    if (!name || await roomOf(env, name) !== null) return match.fetch(req, env);
    const away = unpacked(req, kicked(KICK.ROOM_CLOSED));
    away.headers.set('x-world-away', '1');                   // (so the front counts him with those it turned away)
    return away;
  },
};

/** A room is awake for as long as its match goes on. */
export class MatchRoomObject extends counted(PlainRoom, {
  match: ({ room }) => (room ? { id: room.id, over: room.finished } : null), calls: ['make'],
}) {
  // (the game calls this when the match is over; while the object is made again it is too early)
  settle() {
    super.settle();
    if (this.meter) this.look();
  }
}

const SIZE = { [MODE.SOLO]: 2, [MODE.DUO]: 4, [MODE.SQUAD]: 8 };

export class MatchmakerObject extends counted(PlainMaker, { calls: ['over'] }) {
  constructor(ctx, env) {
    super(ctx, env);
    this.refused = new Set();             // accounts whose match the day refused and who do not know it yet
  }

  // (tell: what is new of the searches goes beside the one answer he hears, as from the game's own: ../match/src/cf/mm_do.js ask)
  ask(v, last, tell) {
    return this.event({ objects: 1 }, async () => {
      const out = await super.ask(v, last);
      const full = out.wait && !(await this.hasRoom(v));
      if (full) await super.ask({ account: v.account, leave: true }, last);
      const answer = full ? { ok: false, err: 'full' } : out;
      const searches = tell ? this.mm.told() : null;
      return searches ? { ...answer, searches } : answer;
    });
  }

  /** Whether the day has room for the match he waits for, and did not refuse it when it was made. */
  async hasRoom(v) {
    if (!this.meter.said) await this.tell();
    const most = this.meter.said?.most ?? 0;
    const size = v.code ? 2 : SIZE[v.mode] ?? 2;
    return !this.refused.delete(v.account) && size <= most;
  }

  async makeRoom(config) {
    const day = dayOf(this.env);
    let yes = false;
    try {
      yes = await day.room(config.id, config.players.length);
    } catch (e) {
      console.error('the day did not answer:', String(e));
    }
    if (yes && await super.makeRoom(config)) return true;
    if (yes) await day.add(nothing(), { id: config.id, over: true }).catch(() => {});
    else for (const p of config.players) this.refused.add(p.account);
    return false;
  }
}
