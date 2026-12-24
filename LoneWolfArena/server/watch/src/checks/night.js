// THE NIGHT COUNT RAN (night.js): by one o'clock the numbers of the day before are there. It looks into the watch's own
// memory. A number that nobody can count any more is no trouble that somebody could end: GET /numbers shows it as missing.
import { AGENT, bad, blind, ok } from '../say.js';
import { minutes } from '../look.js';
import { istDay } from '../../../src/util.js';
import { DAY, IST_OFFSET } from '../../../src/config.js';

export default {
  id: 'night',
  every: 60,
  again: 24,
  says: {
    missing: ['The numbers of last night are not counted.', 'Players notice nothing. But who came back can only be counted at night: later it is lost for good.', AGENT],
  },
  over: 'The numbers of the night are counted again.',
  async look(cx) {
    const [[m]] = await cx.own.ask([`SELECT v FROM marks WHERE k = 'night'`]);
    if (!m) return blind('not_yet');
    const { players, rest } = JSON.parse(m.v);
    // (between midnight and one the day before yesterday is enough)
    const last = istDay(cx.now) - ((cx.now + IST_OFFSET) % DAY < minutes(60) ? 2 : 1);
    const behind = last - Math.min(players, rest);
    return behind > 0 ? bad('missing', { days: behind }) : ok({ days: 0 });
  },
};
