// GET /ok/<OK_WORD>, for an alarm outside of Cloudflare: 200 "ok" only while every important check (`must` of the check)
// is well and has looked lately; else 503 and one word: which check, or "stale" when nobody looked. So it also tells when
// this Worker itself has stopped, which no message of its own could. One bad look is enough here (it was asked twice).
import { holds } from './call.js';
import { answer } from './http.js';
import { MINUTE } from '../../src/config.js';

const LATE = 2 * MINUTE;                          // a run takes up to so long to write down what it saw

/** The word: '' when all is well. rows: Map id -> row of the table checks. */
export function wrong(checks, rows, now) {
  for (const c of checks) {
    if (!c.must) continue;
    const r = rows.get(c.id);
    if (!r || now - r.at > 2 * c.every * MINUTE + LATE) return 'stale';
    if (r.state === 'unknown' || (r.state === 'bad' && holds(c.must, r.kind))) return c.id;
  }
  return '';
}

export async function okPage(checks, env, now) {
  let word;
  try {
    const { results } = await env.WATCH.prepare('SELECT id, state, kind, at FROM checks').all();
    word = wrong(checks, new Map(results.map((r) => [r.id, r])), now);
  } catch (e) {
    console.error(`wa-watch: /ok: ${String(e?.message ?? e).slice(0, 200)}`);
    word = 'memory';                                                    // (its own database does not answer)
  }
  return answer(word ? 503 : 200, `${word || 'ok'}\n`);
}
