// THE CALL. A trouble that is bad twice in a row is told to the owner: what is wrong, since when, how bad it is, and what
// there is to do. The same trouble at most once in six hours (a slow one more rarely: `again` of the check), and one line
// when it is over. An important one (`must` of the check) that was over and comes back is a new one as soon as it has lasted
// twenty minutes: else the last word the owner has would be that all is well. One that comes and goes faster is not.
// From 00:30 to 07:30 in India only money, login and the match server are told (`night` of the check); what is still wrong
// in the morning is told then.
//
// Way 1: a bot of Telegram, which costs nothing. CALL_BOT is its key and CALL_CHAT the number of the chat with the owner,
// both secrets of this Worker; without them nothing is sent, and everything else is as it is with them. Way 2: ok.js.
import { Words } from './words.js';
import { DAY, IST_OFFSET, MINUTE } from '../../src/config.js';

const SURE = 2;                                   // looks in a row, bad or good
const HOUR = 60 * MINUTE;
const AGAIN = 6;                                  // hours
const BACK = 20 * MINUTE;                         // an important one that comes back is told once it has lasted so long
const AT_ONCE = 4;                                // messages of one run; the others come with the next one
export const LONGEST = 80 * HOUR;                 // longer than any `again`: older troubles that are over are not needed
const BOT = /^\d+:[\w-]{30,}$/;
const CHAT = /^-?\d+$/;

/** Whether a check's rule (true, or a list of kinds) holds for a kind. */
export const holds = (rule, kind) => rule === true || (Array.isArray(rule) && rule.includes(kind));

/** 00:30 to 07:30 in India. */
export function isNight(now) {
  const m = Math.floor(((now + IST_OFFSET) % DAY) / MINUTE);
  return m >= 30 && m < 450;
}

/**
 * What becomes of the troubles after a run (rows: Map id -> row of the table checks; troubles: the rows of the table
 * troubles that go on or were over lately). Changes them, adds the new ones (without n), and returns what is to be told
 * now, the most important first: [{ t, bad: true | false }].
 */
export function judge(checks, rows, troubles, now) {
  const night = isNight(now);
  const isBad = (r) => r?.state === 'bad' && r.bad_n >= SURE;
  // a check that only falls with another one (slowness hides only slowness)
  const falls = (c, r) => (c.after ?? []).some((id) => {
    const p = rows.get(id);
    return p?.state === 'bad' && (p.kind !== 'slow' || r.kind === 'slow');
  });
  const tell = [];
  const ends = [];
  for (const c of checks) {
    const r = rows.get(c.id);
    if (!r) continue;
    const mine = troubles.filter((t) => t.id === c.id).sort((a, b) => a.n - b.n);          // (the oldest first)
    let open = mine.find((t) => !t.over);
    if (isBad(r) && open?.kind !== r.bad_kind) {
      // a new one; or the thing is still bad, in another way: then this one takes the place of the other
      const before = mine.filter((t) => t.heard);
      if (open) open.over = now;
      open = { id: c.id, kind: r.bad_kind, since: r.bad_since, told: Math.max(0, ...mine.filter((t) => t.kind === r.bad_kind).map((t) => t.told)), heard: before.length ? 1 : 0, over: 0 };
      for (const t of before) t.heard = 0;
      troubles.push(open);
    } else if (open && r.bad_n === 0 && r.ok_n >= SURE && r.state !== 'unknown') open.over = now;
    // (closed by the owner, or not there any more: over without a word, for nobody can say that it is well)
    if (r.state === 'off') for (const t of mine) if (t.over) t.heard = 0;

    if (night && !holds(c.night, open?.kind ?? mine.at(-1)?.kind)) continue;
    if (open && !open.over) {
      // (over: that was told, or in between it was only a lesser trouble of the same check)
      const wasOver = !open.heard || !holds(c.must, mine.filter((t) => t !== open).at(-1)?.kind);
      const back = holds(c.must, open.kind) && open.told < open.since && now - open.since >= BACK && wasOver;
      if (isBad(r) && !falls(c, r) && (back || now - open.told >= (c.again ?? AGAIN) * HOUR)) tell.push({ t: open, bad: true });
    } else {
      for (const t of mine) if (t.over && t.heard) ends.push({ t, bad: false });
    }
  }
  return [...tell, ...ends].slice(0, AT_ONCE);
}

/**
 * Tells what is to be told and keeps what became of the troubles. seen: what the first call of the run read ({ troubles,
 * hello: whether the owner heard the first word }).
 */
export async function call(env, cx, checks, rows, { troubles, hello }, now) {
  const own = env.WATCH;
  const before = new Map(troubles.map((t) => [t, JSON.stringify(t)]));
  const list = judge(checks, rows, troubles, now);
  const chat = String(cx.set.CALL_CHAT ?? '').trim();
  const bot = String(cx.set.CALL_BOT ?? '').trim();
  const there = BOT.test(bot) && CHAT.test(chat);
  const keep = [];
  if (there && (list.length || !hello)) {
    const words = new Words(checks, (await own.prepare('SELECT k, v FROM words').all()).results);
    let last = null;
    const send = async (text, silent = false) => {
      // (its address holds the key: it is never logged)
      last = await cx.ask('https://api.telegram.org', `/bot${bot}/sendMessage`, {
        method: 'POST', headers: { 'content-type': 'application/json' },
        body: JSON.stringify({ chat_id: chat, text, disable_notification: silent, link_preview_options: { is_disabled: true } }),
      });
      const took = last.status === 200 && last.json?.ok === true;
      if (!took) console.error(`wa-watch: the bot did not take a message (${last.status || 'no answer'}): the next run tries again`);
      return took;
    };
    if (!hello && await send(words.text('call.hello'))) keep.push(['hello', 1]);
    for (const { t, bad } of list) {
      const r = rows.get(t.id);
      if (!(await send(bad ? words.bad(t.id, t.kind, t.since, JSON.parse(r.n), now) : words.over(t.id, t.since, t.over), !bad))) break;
      Object.assign(t, bad ? { told: now, heard: 1 } : { heard: 0 });
    }
    keep.push(['call', { status: last.status }]);
  }
  const changes = troubles.filter((t) => before.get(t) !== JSON.stringify(t)).map((t) => (t.n
    ? own.prepare('UPDATE troubles SET told = ?2, heard = ?3, over = ?4 WHERE n = ?1').bind(t.n, t.told, t.heard, t.over)
    : own.prepare('INSERT INTO troubles (id, kind, since, told, heard, over) VALUES (?1, ?2, ?3, ?4, ?5, ?6)').bind(t.id, t.kind, t.since, t.told, t.heard, t.over)));
  return { changes, keep };
}
