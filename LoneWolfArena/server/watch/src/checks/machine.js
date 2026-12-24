// THE MATCH MACHINE, while there is one, says whether anything is wrong with it (server/house: its page /house/well is
// there only while memory, disk, clock, certificate, matches and reports are all well).
import { bad, inTime, off, ok } from '../say.js';
import { machineOf, mayRestart } from './match.js';

export default {
  id: 'machine',
  every: 5,
  asks: true,
  after: ['match'],
  again: 24,
  says: {
    unwell: ['The match machine says that something is wrong with it.', 'Matches still start. It can be its memory, its disk, its clock, its certificate or results it could not hand in.', 'Nothing: the agent asks the machine what it is.'],
    slow: ['The match machine takes {s} seconds to answer.', 'Matches still start, but it is busy.', 'Nothing: the agent is on it.'],
  },
  over: 'The match machine is well again.',
  async look(cx) {
    const at = machineOf(cx);
    if (!at) return off('no_machine');
    const r = await cx.twice(async () => {
      const a = await cx.ask(at, '/house/well');
      return a.status === 200 ? inTime(a) : bad('unwell');
    });
    return r.state === 'bad' && mayRestart(cx.now) ? ok({}, 'restart') : r;
  },
};
