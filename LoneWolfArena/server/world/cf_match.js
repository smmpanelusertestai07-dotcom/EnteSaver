// wolf-world-match: the match server as it is (../match/src/cf/index.js), its rooms and its matchmaker
// counted for the world's day (cf_day.js). Two things are added. The matchmaker asks the day before it makes
// a room, and nobody waits for a match that the day has no room for: he hears "full", as from a machine
// that has no room (the game says SERVER IS FULL). And only a seat's own address leads to a room's object.
import match, { MatchRoomObject as PlainRoom, MatchmakerObject as PlainMaker } from '../match/src/cf/index.js';
import { passAsked } from '../match/src/cf/room_do.js';
import { KICK, MODE, S, encodeServer } from '../match/src/core/codec.js';
import { hostKey, roomOfPassed } from '../match/src/host/sign.js';
import { counted } from './cf_count.js';
import { dayOf, nothing } from './cf_day.js';

const ROOM = /^\/v1\/match\/([^/]+)$/;

/**
 * A room's address needs no gate: it comes with a seat, and with it the room's pass (the setting room_pass,
 * which is on in this world). Without the pass this Worker answers what a room that is not there says; a
 * room's object is for the players of its match only.
 */
export default {
  async fetch(req, env) {
    const name = ROOM.exec(new URL(req.url).pathname)?.[1];
    if (!name || await roomOfPassed(hostKey(env, 'cf'), name) !== null || !await passAsked(env)) return match.fetch(req, env);
    const [his, ours] = Object.values(new WebSocketPair());
    ours.accept();
    ours.send(encodeServer({ type: S.KICK, reason: KICK.ROOM_CLOSED }));
    ours.close(4000 + KICK.ROOM_CLOSED, '');
    return new Response(null, { status: 101, webSocket: his });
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

export class MatchmakerObject extends counted(PlainMaker) {
  constructor(ctx, env) {
    super(ctx, env);
    this.refused = new Set();             // accounts whose match the day refused and who do not know it yet
  }

  ask(v) {
    return this.event({ objects: 1 }, async () => {
      const out = await super.ask(v);
      if (!out.wait) return out;
      if (!this.meter.said) await this.tell();
      const most = this.meter.said?.most ?? 0;
      const size = v.code ? 2 : SIZE[v.mode] ?? 2;
      if (!this.refused.delete(v.account) && size <= most) return out;
      await super.ask({ account: v.account, leave: true });
      return { ok: false, err: 'full' };
    });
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
