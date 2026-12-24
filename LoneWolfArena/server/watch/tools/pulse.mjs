// THE PULSE: what the watch counted (GET /numbers), in twelve lines that a person can read: the last whole day against the
// day before and against the same weekday a week before, what is red now, what is missing.
//
//   WATCH_URL=https://<the watch's address>  WATCH_KEY=<its NUMBERS_KEY>  node watch/tools/pulse.mjs
//
// Both come from the environment and not as arguments, which a shell remembers and every program of the machine can see.
//
// "Means nothing": two days of the same game never have the same numbers. A count n moves by about the root of n by chance
// alone, so two of them, a and b, differ by up to 2 x the root of (a + b) in 19 of 20 cases though nothing has changed; a
// share p of n people by up to 2 x the root of p (1 - p) / n. That is the number in brackets, and a change that is smaller
// "means nothing". One that is larger can still be only a weekday, a holiday or a post of ours: it says that something was
// different, not what.
import { pathToFileURL } from 'node:url';

const MINUTE = 60000;
const DAY = 1440 * MINUTE;
const STILL = 12;                                 // minutes without a run: the watch itself stands still
const MODES = ['solo', 'duo', 'squad', 'battle royale'];
const SOURCES = 5;                                // so many by name

const num = (v) => Math.round(v).toLocaleString('en-US');
const one = (v) => v.toFixed(1);
const words = (day, o) => new Date(day * DAY).toLocaleDateString('en-GB', { timeZone: 'UTC', ...o }).replace(',', '');
const short = (day) => words(day, { weekday: 'short', day: 'numeric', month: 'short' });
const long = (ms) => (ms < 90 * MINUTE ? `${Math.max(1, Math.round(ms / MINUTE))} min` : ms < 2 * DAY ? `${Math.round(ms / (60 * MINUTE))} h` : `${Math.round(ms / DAY)} days`);
const line = (name, ...parts) => `${name.padEnd(16)}${parts.flat().filter(Boolean).join(' | ')}`;

// ---- a value of a day, and how far chance moves it: { v, band(the value of another day) } ----------------------------
const count = (n) => (n === null ? null : { v: n, band: (o) => 2 * Math.sqrt(n + o.v) });
/** x of m in a hundred. several: one of the m can count more than once (crashes for each player), so it moves like a count. */
const rate = (x, m, several = false) => (x === null || !m ? null : {
  v: (100 * x) / m, x, m,
  band(o) { const p = (x + o.x) / (m + o.m); return 200 * Math.sqrt(p * (several ? 1 : 1 - p) * (1 / m + 1 / o.m)); },
});

/** The twelve lines. n: what GET /numbers answered. */
export function pulse(n) {
  const day = Math.max(...Object.keys(n.nights).map(Number), 0) || n.day - 1;             // (the newest day that is counted)
  const of = (k, d = day) => n.nights[d]?.[k] ?? null;
  const sum = (d, ...keys) => { const there = keys.map((k) => of(k, d)).filter((v) => v !== null); return there.length ? there.reduce((a, b) => a + b, 0) : null; };
  const modes = (...names) => names.flatMap((k) => MODES.map((_, i) => `${k}.${i + 1}`));

  /** value(day) against the two other days; f writes it. */
  const against = (value, f) => [['day before', day - 1], ['week before', day - 7]].map(([name, d]) => {
    const [now, was] = [value(day), value(d)];
    if (!was) return `${name}: not counted`;
    const by = Math.abs(now.v - was.v);
    const band = now.band(was);
    return `${name} ${f(was.v)}: ${f(by) === f(0) ? 'the same' : `${now.v < was.v ? '-' : '+'}${f(by)}${by <= band ? ' means nothing' : ''} (${f(band)})`}`;
  });
  const counted = (name, value, more) => line(name, value(day) ? [num(value(day).v), ...against(value, num)] : 'not counted', more);
  const shared = (name, value, say, none = 'not counted', more = '') => line(name, value(day) ? [say(value(day)), ...against(value, one), more] : none);

  const later = [3, 7, 14, 30].map((k) => {
    const [x, m] = [of(`back${k}`), of(`of${k}`)];
    return `${k} days: ${x === null ? 'not counted' : m ? `${one((100 * x) / m)} % of ${num(m)}` : 'nobody'}`;
  });
  const played = sum(day, ...modes('matches'));
  const seated = MODES.map((_, i) => [of(`waited.${i + 1}`), sum(day, `searches.${i + 1}`) - sum(day, `given_up.${i + 1}`)]).filter(([s]) => s !== null);
  const waited = seated.reduce((t, [s, m]) => t + s * m, 0) / seated.reduce((t, [, m]) => t + m, 0);
  const from = Object.keys(n.nights[day] ?? {}).filter((k) => k.startsWith('visits.')).map((k) => k.slice(7)).map((s) => [s, of(`done.${s}`) ?? 0, of(`visits.${s}`) ?? 0]).sort((a, b) => b[2] - a[2]);
  const others = from.splice(SOURCES);
  if (others.length) from.push(['others', others.reduce((t, r) => t + r[1], 0), others.reduce((t, r) => t + r[2], 0)]);

  return [
    `${short(day)} ${words(day, { year: 'numeric' })} against ${short(day - 1)} and ${short(day - 7)}. In brackets: how far chance alone moves it; a smaller change means nothing.`,
    counted('players', (d) => count(of('players', d))),
    counted('new accounts', (d) => count(of('new', d))),
    shared('back next day', (d) => rate(of('back1', d), of('of1', d)), (r) => `${one(r.v)} % (${num(r.x)} of ${num(r.m)})`, of('of1') === 0 ? 'nobody began the day before' : undefined),
    line('back after', later.join(', ')),
    counted('matches', (d) => count(sum(d, ...modes('matches'))),
      played && `${MODES.map((m, i) => `${m} ${num(of(`matches.${i + 1}`) ?? 0)}`).join(', ')}; not played to the end ${one((100 * sum(day, ...modes('left', 'void'))) / played)} %`),
    shared('searches', (d) => rate(sum(d, ...modes('given_up')), sum(d, ...modes('searches'))), (r) => `${one(r.v)} % of ${num(r.m)} given up`,
      sum(day, ...modes('searches')) === 0 ? 'nobody searched' : undefined, waited >= 0 && `the others waited ${num(waited)} s`),
    shared('crashes', (d) => rate(of('crashes', d), of('players', d), true), (r) => `${one(r.v)} for 100 players (${num(r.x)}, ${num(of('crash_kinds') ?? 0)} kinds)`),
    counted('downloads', (d) => count(of('downloads_done', d)), from.length && `from ${from.map(([s, d, v]) => `${s} ${num(d)} of ${num(v)} visits`).join(', ')}`),
    line('rooms, tickets', of('rooms') === null ? 'rooms not counted' : `${num(of('rooms'))} rooms with an entry, ${num(of('rooms_sum'))} coins together, ${num(of('rooms_back'))} given back`,
      of('tickets') === null ? 'tickets not counted' : `${num(of('tickets'))} new tickets, ${num(of('messages') ?? 0)} messages`),
    line('RED NOW', red(n)),
    line('MISSING', missing(n, day, of) || 'nothing'),
  ];
}

/** Why no message reaches the owner though there is a bot ('': they do, or there is none). */
function mute({ set, marks }) {
  if (!set.includes('CALL_BOT') || !set.includes('CALL_CHAT') || (marks.hello && (marks.call?.status ?? 200) === 200)) return '';
  return marks.call ? `the bot’s last message was not taken (${marks.call.status || 'no answer'})` : 'the bot never wrote a word: CALL_BOT or CALL_CHAT is not whole';
}

/** What is bad now, and what was within the last day. */
function red(n) {
  const run = n.marks.run?.at ?? 0;
  const knows = new Set(n.troubles.filter((t) => t.over === 0 && t.heard).map((t) => t.id));
  const now = Object.entries(n.checks).filter(([, c]) => c.state === 'bad').map(([id, c]) => `${id} ${c.kind} for ${long(n.at - c.bad_since)}${knows.has(id) ? ' (the owner knows)' : ''}`);
  if (mute(n)) now.unshift(`THE OWNER IS NOT REACHED: ${mute(n)}`);
  if (n.at - run > STILL * MINUTE) now.unshift(run ? `THE WATCH ITSELF STANDS STILL for ${long(n.at - run)}` : 'THE WATCH HAS NEVER RUN');
  const over = n.troubles.filter((t) => t.over > n.at - DAY).map((t) => `${t.id} ${t.kind} (${long(t.over - t.since)})`);
  return [now.join(', ') || `nothing (${Object.keys(n.checks).length} checks, the last run ${long(n.at - run)} ago)`, over.length && `over since yesterday: ${over.join(', ')}`].filter(Boolean).join('; ');
}

/** What nobody counted, cannot see or has not set. */
function missing(n, day, of) {
  const marked = (m) => Object.entries(n.marked[day] ?? {}).filter(([, v]) => v === m).map(([k]) => k).join(', ');
  const gaps = [];
  for (let d = Math.max(n.marks.night?.first ?? day, day - 7); d < day; d++) if (of('players', d) === null) gaps.push(short(d));
  const dark = Object.entries(n.checks).filter(([, c]) => c.dark > 0).map(([id]) => id);
  const unset = ['CALL_BOT', 'CALL_CHAT', 'OK_WORD', 'SITE_URL'].filter((k) => !n.set.includes(k));
  return [
    day < n.day - 1 && `${short(n.day - 1)} is not counted`,
    marked('missing') && `cannot be counted any more: ${marked('missing')}`,
    marked('late') && `counted late, a little too high: ${marked('late')}`,
    !Object.keys(n.nights[day] ?? {}).some((k) => /^searches(?:\.|$)/.test(k)) && 'searches: nobody counts them yet',
    gaps.length && `who came back on ${gaps.join(', ')}`,
    dark.length && `the watch cannot see: ${dark.join(', ')}`,
    unset.length && `not set: ${unset.join(', ')}`,
  ].filter(Boolean).join('; ');
}

async function main() {
  const { WATCH_URL: url = '', WATCH_KEY: key = '' } = process.env;
  const here = /^http:\/\/(?:127\.0\.0\.1|localhost)(?::\d+)?\/?$/.test(url);
  if (!here && !/^https:\/\/[a-z0-9.-]+\/?$/i.test(url)) throw new Error('WATCH_URL has to be the https address of the watch, without a path');
  if (!key) throw new Error('WATCH_KEY is not set: it is the secret NUMBERS_KEY of the watch');
  const res = await fetch(`${url.replace(/\/$/, '')}/numbers`, { headers: { 'x-watch-key': key }, redirect: 'error', signal: AbortSignal.timeout(20000) });
  if (res.status === 404) throw new Error('404: another key than the watch has, or none is set there');
  if (!res.ok) throw new Error(`the watch answers ${res.status}`);
  console.log(pulse(await res.json()).join('\n'));
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  main().catch((e) => {
    console.error(`pulse: ${e.message}`);
    process.exitCode = 1;
  });
}
