// THE MATCH SERVER AT CLOUDFLARE HAS ROOM. It holds only so many rooms at once and makes only so many a day (the owner's
// settings match_cf_rooms and match_cf_day), for every room costs money there; past that a search hears "full". How many
// go on now only it knows, and it tells that only to who has its key, which this Worker must not have. So this counts the
// matches that ended: today's, and how many of the last hour went on at the same moment. Both are a little less than the
// truth, by the matches that have not ended yet; so the warning comes early. A machine of our own has no such numbers.
import { AGENT, bad, off, ok } from '../say.js';
import { minutes } from '../look.js';
import { DAY, IST_OFFSET, MINUTE } from '../../../src/config.js';
import { istDay } from '../../../src/util.js';
import { hostOf, settings } from './match.js';

/** What the match server itself takes when the owner set nothing (match/src/cf). */
const ROOMS = 50;
const A_DAY = 1000;
const NEAR = 0.8;
const LONGEST = 500;                              // matches of the last hour looked at, at most

const whole = (v, or) => (Number.isInteger(v) && v >= 0 ? v : or);

/** The most matches at one moment: list of [from, to]. */
export function atOnce(list) {
  const turns = list.flatMap(([from, to]) => [[from, 1], [to, -1]]).sort((a, b) => a[0] - b[0] || a[1] - b[1]);
  let n = 0;
  let most = 0;
  for (const [, d] of turns) most = Math.max(most, (n += d));
  return most;
}

export default {
  id: 'matchfull',
  every: 15,
  after: ['match'],
  says: {
    day: ['The match server made nearly all the matches it may make today: {today} of {day}.', 'When they are used up, nobody finds an online match until midnight.', 'Nothing: the agent raises the number.'],
    rooms: ['The match server is nearly full: {most} matches at once, of {rooms}.', 'When it is full, players wait for a match.', 'Nothing: the agent raises the number.'],
  },
  over: 'The match server has room again.',
  async look(cx) {
    const set = await settings(cx);
    if (hostOf(cx, set)?.name !== 'cf') return off('no_limit');
    // (today's are counted once each: how many there were up to a moment is kept, and the next look goes on from there)
    const was = cx.kept('matchfull');
    const from = Math.max(istDay(cx.now) * DAY - IST_OFFSET, was.to ?? 0);
    const to = Math.max(from, cx.now - MINUTE);
    const [[d], [late], ended] = await cx.money.ask(
      [`SELECT COUNT(*) AS n FROM match_results WHERE at >= ?1 AND at < ?2 AND host = 'cf'`, from, to],
      [`SELECT COUNT(*) AS n FROM match_results WHERE at >= ?1 AND host = 'cf'`, to],
      [`SELECT at, json_extract(row, '$.endTick') AS steps FROM match_results WHERE at >= ?1 AND host = 'cf' ORDER BY at DESC LIMIT ${LONGEST}`, cx.now - minutes(60)],
    );
    const counted = d.n + (from === was.to ? was.n : 0);
    const seen = {
      today: counted + late.n, day: whole(set.match_cf_day, A_DAY), rooms: whole(set.match_cf_rooms, ROOMS),
      most: atOnce(ended.map((r) => [r.at - ((r.steps ?? 0) * 1000) / 60, r.at])),
    };
    const keep = { to, n: counted };
    if (seen.day === 0 || seen.rooms === 0) return { ...off('closed', seen), keep };    // (0: the owner lets no new match in)
    if (seen.today >= seen.day * NEAR) return { ...bad('day', seen), keep };
    return { ...(seen.most >= seen.rooms * NEAR ? bad('rooms', seen) : ok(seen)), keep };
  },
};
