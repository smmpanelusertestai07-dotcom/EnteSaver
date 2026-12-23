// THE WATCH SEES. A check that cannot tell is no trouble by itself, but one that has not been able to tell for a long
// time means that nobody looks: this one says so. It looks last, at what the others answered in this run.
import { AGENT, bad, ok } from '../say.js';
import { minutes } from '../look.js';
import { DAY } from '../../../src/config.js';

const LONG = 30;                                  // minutes; a check that is not one of the most important: a day

export default {
  id: 'eyes',
  every: 5,
  last: true,
  again: 24,
  says: {
    blind: ['The watch cannot see {n} things it should see.', 'What it cannot see it cannot call you for. The game itself may be well.', AGENT],
  },
  over: 'The watch sees everything again.',
  async look(cx) {
    const long = (r) => (cx.must.has(r.id) ? minutes(LONG) : DAY);
    const dark = [...cx.rows.values()].filter((r) => r.dark > 0 && cx.now - r.dark >= long(r)).length;
    return dark > 0 ? bad('blind', { n: dark }) : ok();
  },
};
