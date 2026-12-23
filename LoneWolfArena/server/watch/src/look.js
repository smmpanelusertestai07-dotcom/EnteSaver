// WHAT A CHECK WORKS WITH, and what becomes of its look. A check is a file of src/checks/:
//
//   { id, every (minutes), must, night, says: { kind: [what is wrong, how bad, what to do] }, over, async look(cx, was) }
//
//   must    GET /ok is green only while this check is (true, or the kinds of trouble it holds for)
//   night   its message is sent at night too (true, or the kinds; else it waits for 07:30 in India)
//   again   hours until the owner hears of the same trouble again (6)
//   after   the checks this one falls with: while one of them is bad, only that one is told
//   asks    it asks an address: how often that answered, and how fast, is kept for each day
//   last    it looks after all the others, at their rows
//
// It answers with say.js. It may throw, or not answer at all: then it cannot tell, and the others go on.
import { MISSING, NotThere, Reader } from './only_read.js';
import { blind, off } from './say.js';
import { MINUTE } from '../../src/config.js';

const ASK_MS = 8000;                              // an address that has not answered by then does not answer
const PAUSE_MS = 30000;                           // ... it is asked once more this long after, before it counts as bad
const LOOK_MS = 100000;                           // and a whole look ends by then
/** How this Worker calls itself. "bot": the website counts no visit and no download of one (site/src/app.js). */
export const AGENT_NAME = 'wa-watch (a bot of ours that looks whether all is well)';

class Late extends Error {}

/** p, or a Late after ms. */
export async function within(p, ms) {
  let t;
  try {
    return await Promise.race([p, new Promise((_, no) => { t = setTimeout(() => no(new Late('no answer in time')), ms); })]);
  } finally {
    clearTimeout(t);
  }
}

const parsed = (text) => {
  try {
    return JSON.parse(text);
  } catch {
    return null;
  }
};

/**
 * What the checks of one run share. now: the moment of the run (from outside); before: Map id -> the row of its last look
 * (state.js); o: what the tests set (fetch, clock, the times above).
 */
export function lookout(env, now, before = new Map(), o = {}) {
  const { DB, DIAG, BACKUP, WATCH, ...set } = env;          // (a check never sees a binding to a database)
  const { fetch: out = (url, init) => fetch(url, init), clock = Date.now, askMs = ASK_MS, pauseMs = PAUSE_MS, lookMs = LOOK_MS } = o;
  const once = new Map();
  const cx = {
    now,
    set,
    before,
    lookMs,
    calls: 0,                                               // requests sent
    money: new Reader('DB', DB, o.dbPauseMs),
    crashes: new Reader('DIAG', DIAG, o.dbPauseMs),
    copies: new Reader('BACKUP', BACKUP, o.dbPauseMs),
    own: new Reader('WATCH', WATCH, o.dbPauseMs),

    /** The numbers a check kept at its last look ({} when it never did). */
    kept: (id) => parsed(before.get(id)?.keep ?? '{}') ?? {},

    /** What fn gives, worked out once a run however many checks ask for it. */
    once(name, fn) {
      if (!once.has(name)) once.set(name, fn());
      return once.get(name);
    },

    /**
     * One request: { status (0: no answer in time), ms, json (null: none), location, type, size (of the whole, also when
     * only a part was asked for; 0: it does not say), first }. to: the name of a service binding, or an https address.
     * first: how many of its first bytes are wanted; the rest of an answer that is not JSON is not fetched.
     */
    async ask(to, path, { first = 0, ...init } = {}) {
      const mine = set[to];
      if (!mine && !to.startsWith('https://')) throw new NotThere(`${to} is not bound`);
      const url = `${mine ? 'https://wa-watch.internal' : to}${path}`;
      const from = clock();
      const a = { status: 0, ms: 0, json: null, location: '', type: '', size: 0, first: null };
      cx.calls++;
      try {
        const ask = { redirect: 'manual', ...init, headers: { 'user-agent': AGENT_NAME, ...init.headers }, signal: AbortSignal.timeout(askMs) };
        const res = await within(mine ? mine.fetch(new Request(url, ask)) : out(url, ask), askMs);
        a.ms = Math.max(0, clock() - from);
        a.status = res.status;
        a.location = res.headers.get('location') ?? '';
        a.type = res.headers.get('content-type') ?? '';
        a.size = Number(/\/(\d+)$/.exec(res.headers.get('content-range') ?? '')?.[1] ?? res.headers.get('content-length')) || 0;
        if (first && res.body) {
          const body = res.body.getReader();
          const { value } = await within(body.read(), askMs);
          a.first = value ? value.slice(0, first) : null;
          body.cancel().catch(() => {});
        } else if (/\bjson\b/.test(a.type)) a.json = parsed(await within(res.text(), askMs));
        else res.body?.cancel().catch(() => {});
      } catch {
        a.status = 0;                                       // (half an answer is none)
        a.ms = Math.max(0, clock() - from);
      }
      return a;
    },

    /** look(), and when that is bad once more a little later: a stumble of the net is no trouble. */
    async twice(look) {
      const r = await look();
      if (r.state !== 'bad') return r;
      await new Promise((go) => { setTimeout(go, pauseMs); });
      return look();
    },
  };
  return cx;
}

/** One check's look: always an answer, whatever it does. */
export async function lookAt(check, cx) {
  try {
    return await within(check.look(cx, cx.before.get(check.id)), cx.lookMs);
  } catch (e) {
    // a table or a database that is not there: not set up yet; for what must be there, it cannot tell
    if (e instanceof NotThere || MISSING.test(String(e?.message))) return check.must ? blind('not_there') : off('not_there');
    if (e instanceof Late) return blind('late');
    console.error(`wa-watch: ${check.id}: ${String(e?.message ?? e).slice(0, 200)}`);
    return blind('error');
  }
}

/** Minutes, for the checks that count in them. */
export const minutes = (n) => n * MINUTE;
