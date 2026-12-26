// The Cloudflare host's matchmaker (design/MATCH_SERVER.txt, MATCHMAKING): one Durable Object
// (MatchmakerObject, the one named "mm") around host/mm.js. wa-api's asks reach it through
// the Worker's POST /v1/mm, signed with this host's own key MATCH_SERVER_KEY_CF (host/sign.js), and
// only while this host has all it plays with (door.js whyOff; else match_off); before it
// answers the ask that filled a room, it makes that room on the room's own object (make(config),
// env.ROOM), so a phone never gets a seat in a room that does not exist yet.
//
// Who waits is in its memory only: when the object restarts (a deploy, a move), the waiting phones ask
// again and wait anew, and custom codes not started yet are gone (the owner makes a new one). The rooms
// that go on are in its storage (guard.js: how many there may be), each with its seats. For it also
// sleeps, and forgets, once nobody has asked it anything for 10 s, which is nearly always so while few
// play: a player whose app was closed in his match asks for his seat again and gets the same one. A paid
// room is made again on its next ask, which its object ignores (it keeps its first make).
//
// The variable DUEL_GUN (host/mm.js duelGunOf) is read as the object starts; with a word it does not
// know the object does not start: no ask is answered, and each one's error says which words there are.
// So is MATCH_MAPS (openMapsOf), the maps the host of a custom room may pick.
import { checkSigned } from '../host/sign.js';
import { HostMatchmaker, MAX_ASK, MM_PATH, bayStartOf, duelGunOf, openMapsOf } from '../host/mm.js';
import { ownKey, whyOff } from './door.js';
import { COUNT_PATH, Guard } from './guard.js';
import { ALL_ASIA, ELSEWHERE, NEAR_INDIA, Place, SOUTH_EAST, atMm } from './place.js';
import { Shelf } from './shelf.js';
import { SEARCHES } from '../host/searches.js';

export { MAX_ASK, MM_PATH };
const decoder = new TextDecoder('utf-8', { fatal: true });

/** At most max bytes of a request's body (null when there are more). */
export async function readCapped(req, max) {
  const len = Number(req.headers.get('content-length') ?? 0);
  if (!Number.isFinite(len) || len > max) return null;
  if (!req.body) return new Uint8Array(0);
  const reader = req.body.getReader();
  const parts = [];
  let n = 0;
  for (;;) {
    const { done, value } = await reader.read();
    if (done) break;
    n += value.length;
    if (n > max) {
      await reader.cancel().catch(() => {});
      return null;
    }
    parts.push(value);
  }
  const out = new Uint8Array(n);
  let at = 0;
  for (const p of parts) {
    out.set(p, at);
    at += p.length;
  }
  return out;
}

const json = (value, status = 200, more = {}) => new Response(JSON.stringify(value), { status, headers: { 'content-type': 'application/json', ...more } });

/** The Worker's POST /v1/mm: a signed ask, handed to the matchmaker's object (match_off while this host does not play). */
export async function handleMm(req, env) {
  if (req.method !== 'POST') return new Response('POST only', { status: 405, headers: { allow: 'POST' } });
  if (await whyOff(env)) return json({ ok: false, err: 'match_off' }, 503);
  const body = await readCapped(req, MAX_ASK);
  if (!body) return json({ ok: false, err: 'big' }, 413);
  if (!(await checkSigned(ownKey(env), req.headers, 'POST', MM_PATH, body, Date.now()))) return json({ ok: false, err: 'sig' }, 401);
  let v;
  try {
    v = JSON.parse(decoder.decode(body));
  } catch {
    return json({ ok: false, err: 'bad' }, 400);
  }
  const { searches, ...out } = await atMm(env, (mm, last) => mm.ask(v, last, true));
  return json(out, out.ok === false && out.err === 'bad' ? 400 : 200, searches && { [SEARCHES]: JSON.stringify(searches) });
}

/**
 * GET /v1/mm/count, signed as wa-api's asks are: how many rooms go on and how many each day had (guard.js say), who
 * waits, where the matchmaker stands ("city": place.js), and what is missing while this host does not play ("off":
 * door.js whyOff). It changes nothing.
 */
export async function handleCount(req, env) {
  if (req.method !== 'GET') return new Response('GET only', { status: 405, headers: { allow: 'GET' } });
  if (!ownKey(env)) return json({ ok: false, err: 'match_off' }, 503);
  if (!(await checkSigned(ownKey(env), req.headers, 'GET', COUNT_PATH, new Uint8Array(0), Date.now()))) return json({ ok: false, err: 'sig' }, 401);
  return json({ ok: true, off: await whyOff(env), ...(await atMm(env, (mm, last) => mm.count(last))) });
}

/**
 * The matchmaker's Durable Object class over the runtime's base class (the tests give a stand-in). where(): the city the
 * object stands in (place.js placeNow; null: nobody looks). Each call from outside says whether this is the last name
 * that a matchmaker has (place.js atMm); one that stands elsewhere, and is not the last, does nothing but say so.
 */
export function makeMatchmakerObject(Base, { where = null } = {}) {
  return class MatchmakerObject extends Base {
    constructor(ctx, env) {
      super(ctx, env);
      this.ctx = ctx;
      this.env = env;
      const shelf = new Shelf(ctx.storage);
      const kept = new Map(shelf.all());
      this.guard = new Guard(shelf, kept, env);
      this.place = new Place(shelf, kept.get('place'), where);
      const fits = () => this.guard.free();
      this.mm = new HostMatchmaker((config) => this.makeRoom(config), undefined, {
        fits, full: () => !fits(), back: true, duelGun: duelGunOf(env.DUEL_GUN), open: openMapsOf(env.MATCH_MAPS),
        bay: bayStartOf(env.BAY_START, openMapsOf(env.MATCH_MAPS)),
      });
      const { seats } = this.mm.mm;
      for (const [account, seat] of this.guard.seats.flatMap(Object.entries)) {
        seats.delete(account);                      // (the seat of his latest room counts: core/matchmaker.js _seat)
        seats.set(account, seat);
      }
    }

    /** The seats given in a room about to be made: {account: seat} (a paid room's follow from its roster: none). */
    seatsIn(config) {
      return Object.fromEntries(config.players.map((p) => [p.account, this.mm.mm.seats.get(p.account)]).filter(([, seat]) => seat?.room === config.id));
    }

    /**
     * One ask (the RPC of this Worker's POST /v1/mm, its signature checked): the answer. wa-api asks "leave" before it
     * starts a paid challenge too: "full" while its room could not be made (who only leaves has left all the same).
     * tell: with what is new of the searches, when it is time (host/searches.js).
     */
    async ask(v, last = false, tell = false) {
      if (await this.place.elsewhere() && !last) return ELSEWHERE;
      await this.guard.fresh();
      // (he waits, and there is no room more today: his search ends as a new one does, guard.js)
      const ends = this.guard.spent() && this.mm.mm.where.has(v?.account) && !(v.leave || v.code || v.paid);
      const out = await this.mm.ask(ends ? { account: v.account, leave: true } : v);
      const answer = ends || (out.left && !this.guard.free(true)) ? { ok: false, err: 'full' } : out;
      const searches = tell ? this.mm.told() : null;
      return searches ? { ...answer, searches } : answer;
    }

    /** Makes a room on its object, as near to India as there are any (tried twice); false when it could not. */
    async makeRoom(config) {
      const first = this.guard.take(config, this.seatsIn(config));
      let lost = false;                             // (a try that was not answered may have made it)
      for (const hint of [NEAR_INDIA.has(this.place.city) ? undefined : SOUTH_EAST, ALL_ASIA]) {
        try {
          const made = await this.env.ROOM.get(this.env.ROOM.idFromName(config.id), hint).make(config);
          if (first && made === false && !lost) this.guard.give(config);     // (it was there before: a paid one whose match is over)
          return true;
        } catch (e) {
          lost = true;
          console.error('wa-match: a room could not be made:', e && e.stack ? e.stack : String(e));
        }
      }
      if (first) this.guard.give(config);
      return false;
    }

    /** A room's object says that its match is over. */
    async over(id, last = false) {
      if (await this.place.elsewhere() && !last) return ELSEWHERE;
      this.guard.over(id);
      return null;
    }

    /** GET /v1/mm/count. */
    async count(last = false) {
      if (await this.place.elsewhere() && !last) return ELSEWHERE;
      await this.guard.fresh();
      return { ...this.guard.say(), waiting: this.mm.stats().waiting, city: this.place.city };
    }

    /** How many wait (for the logs and the load test). */
    stats() {
      return this.mm.stats();
    }
  };
}
