// WHAT THE OWNER READS. The sentences stand with the checks, in English like everything here. The owner may read another
// language: then a row of the table words has the sentence in it, and what has no row is said in English. The names:
//
//   <check>.<kind>.what   what is wrong              <check>.over   the line when it is over
//   <check>.<kind>.how    how bad that is            agent          say.js AGENT, wherever it is the thing to do
//   <check>.<kind>.now    what there is to do        call.*         FRAME below
//
// {n}, {s}, ... in a sentence are numbers of the look (say.js): totals, never one player's.
import { AGENT } from './say.js';
import { DAY, IST_OFFSET, MINUTE } from '../../src/config.js';

export const FRAME = {
  'call.bad': 'BAD: {what}\nSince {when} ({long}).\n{how}\nNOW: {now}',
  'call.over': 'WELL AGAIN: {over}\nIt took {long}.',
  'call.minutes': '{n} minutes',
  'call.hours': '{n} hours',
  'call.days': '{n} days',
  'call.hello': 'The watch is awake. From now on it writes here when something is wrong with the game, and when it is over. There is nothing to do now.',
};

/** Every sentence there is, in English: Map name -> text. */
export function english(checks) {
  const all = new Map([['agent', AGENT], ...Object.entries(FRAME)]);
  for (const c of checks) {
    for (const [kind, list] of Object.entries(c.says)) ['what', 'how', 'now'].forEach((part, i) => all.set(`${c.id}.${kind}.${part}`, list[i]));
    all.set(`${c.id}.over`, c.over);
  }
  return all;
}

/** A number as it is written in India: 1,00,000. */
const written = (v) => (Number.isInteger(v) ? String(v).replace(/(\d)(?=(\d\d)+\d$)/g, '$1,') : String(v));

/** text with its {names} filled in from v; one that is not there is "?". */
export const fill = (text, v) => text.replace(/\{([a-z0-9]+)\}/g, (_, k) => (typeof v[k] === 'string' ? v[k] : Number.isFinite(v[k]) ? written(v[k]) : '?'));

/** What says it all: said (rows of the table words) over the English sentences. */
export class Words {
  constructor(checks, said = []) {
    this.said = new Map(said.map((r) => [r.k, r.v]));
    this.english = english(checks);
  }

  text(k) {
    const own = this.said.get(k);
    if (own) return own;
    const t = this.english.get(k) ?? '';
    return t === AGENT ? this.said.get('agent') ?? t : t;
  }

  /** How long that is: 25 minutes, 3 hours, 2 days. */
  long(ms) {
    const min = Math.max(1, Math.round(ms / MINUTE));
    const [unit, n] = min < 90 ? ['minutes', min] : min < 36 * 60 ? ['hours', Math.round(min / 60)] : ['days', Math.round(min / 1440)];
    return fill(this.text(`call.${unit}`), { n });
  }

  /** A moment by the clock in India: 21:05, on another day 26.12. 21:05. */
  when(ms, now) {
    const [d, t] = [new Date(ms + IST_OFFSET).toISOString(), new Date(now + IST_OFFSET).toISOString()];
    return `${d.slice(0, 10) === t.slice(0, 10) ? '' : `${d.slice(8, 10)}.${d.slice(5, 7)}. `}${d.slice(11, 16)}`;
  }

  bad(id, kind, since, n, now) {
    const part = (p) => fill(this.text(`${id}.${kind}.${p}`), n);
    return fill(this.text('call.bad'), { what: part('what'), how: part('how'), now: part('now'), when: this.when(since, now), long: this.long(now - since) });
  }

  over(id, since, over) {
    return fill(this.text('call.over'), { over: this.text(`${id}.over`), long: this.long(over - since) });
  }
}
