// A room process for machine.test.mjs: src/node/rooms.js as it is, with three things of its own.
// What it measures of this computer is put aside: every process counts as idle and on time, so that
// only its rooms decide where the next one goes, however busy the tests' computer is. Its rooms wait
// for ever for who does not come, is away or says nothing: a busy computer's phones are slow. And
// test.json beside its file, when there, has something for each process by its number (or "all"):
// {hold}, {die}, {bad: code}, {mute}: while the file "until" is there it does not start, ends at
// once, says that its file is bad, or never says that a room is made; {choke}: it ends at once when it
// is given a broken file to read; {make: path}: that file is there from now on, if only empty (as a
// process leaves it that ends just after it opened it); linger: NODE.LINGER_MS; retry: OUTBOX.FIRST_MS.
import { appendFileSync, existsSync, readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';

const db = process.env.MATCH_DB;
const file = join(dirname(db), 'test.json');
const all = existsSync(file) ? JSON.parse(readFileSync(file, 'utf8')) : {};
const o = { ...all.all, ...all[/\.([0-9]+)\.db$/.exec(db)?.[1] ?? 0] };
const still = () => process.connected && existsSync(o.until);
if (o.make) appendFileSync(o.make, '');
if ((o.die && still()) || (o.choke && process.argv[2])) process.exit(7);
if (o.bad && still()) await new Promise(() => process.send({ t: 'bad', code: o.bad }, () => process.exit(1)));
while (o.hold && still()) await new Promise((r) => setTimeout(r, 10));
if (o.mute) {
  const { send } = process;
  process.send = (m, ...more) => (m.t === 'made' && still()) || send.call(process, m, ...more);
}

const { LIMITS, PERSIST } = await import('../src/core/room.js');
const { Meter } = await import('../src/node/place.js');
const { NODE } = await import('../src/node/server.js');
const { OUTBOX } = await import('../src/host/report.js');
if (o.linger) NODE.LINGER_MS = o.linger;
if (o.retry) OUTBOX.FIRST_MS = o.retry;
LIMITS.HELLO_MS = LIMITS.IDLE_MS = LIMITS.HOLD_MS = LIMITS.VOID_MS = PERSIST.RESUME_MS = 1e9;
const second = Meter.prototype.second;
Meter.prototype.second = function idle(...a) {
  return { ...second.apply(this, a), busy: 0, late: 0, worst: 0, p99: 0, skipped: 0, own: 1 };
};
await import('../src/node/rooms.js');
