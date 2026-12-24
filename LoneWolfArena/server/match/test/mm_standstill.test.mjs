// The matchmaker on a machine that stands still for a moment (src/host/mm.js THE MACHINE STANDS STILL): the asks of that time
// lie unread, so those who wait keep their places, their time and their lobby; and who really stopped asking is dropped as ever.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { HostMatchmaker } from '../src/host/mm.js';
import { MODE, PROTO } from '../src/core/codec.js';
import { NUMBERS_V } from '../src/core/gen/weapons.js';

const acc = (i) => i.toString(16).padStart(32, '0');
const POLL = 2000;

/** A host whose timer says every second that it runs, and phones that ask every POLL ms; what comes while it stands is read after. */
class Desk {
  constructor() {
    this.t = 1_000_000;
    this.mm = new HostMatchmaker(async () => true, () => this.t);
    this.phones = [];                      // {next, ask, last: the last answer}
    this.said = 0;
  }

  phone(i, extra) {
    const p = { next: this.t, extra, i, last: null };
    this.phones.push(p);
    return p;
  }

  async _asks() {
    for (const p of this.phones) {
      while (p.next <= this.t) {
        p.last = await this.mm.ask({ account: acc(p.i), name: `p${p.i}`, outfit: 'o', q: `q${p.i}`, mode: MODE.SOLO, proto: PROTO, numbers: NUMBERS_V, ...p.extra });
        p.next += POLL;
      }
    }
  }

  async run(ms) {
    for (const end = this.t + ms; this.t < end; this.t += 100) {
      if (this.t - this.said >= 1000) {
        this.mm.running?.();
        this.said = this.t;
      }
      await this._asks();
    }
  }

  /** The machine stands still; which comes first after it, the timer or the asks that waited, is its own affair. */
  async stands(ms, timerFirst) {
    this.t += ms;
    if (timerFirst) {
      this.mm.running?.();
      this.said = this.t;
    }
    await this._asks();
  }
}

for (const timerFirst of [true, false]) {
  test(`the machine stands still: a lobby is still there for its friends, whichever comes first after it (${timerFirst ? 'the timer' : 'the asks'})`, async () => {
    for (const ms of [3000, 9000, 12000, 20000, 45000, 90000]) {
      const d = new Desk();
      const owner = d.phone(1, { code: 'new' });
      await d.run(200);
      const code = owner.last.code;
      owner.extra = { code };
      const friend = d.phone(2, { code, team: 1 });
      await d.run(5000);
      assert.equal(friend.last.members.length, 2);
      await d.stands(ms, timerFirst);
      await d.run(5000);
      assert.equal(owner.last.code, code, `${ms} ms: the owner's lobby`);
      assert.equal(friend.last.members?.length, 2, `${ms} ms: both are in it`);
      // who really goes is dropped as ever
      d.phones = [owner];
      await d.run(12500);
      assert.equal(owner.last.members.length, 1, `${ms} ms: the friend who left is gone`);
    }
  });
}

test('one who waits for a match and whose app is gone is never given as an opponent after the machine stood still', async () => {
  const d = new Desk();
  d.phone(1);
  await d.run(3000);
  d.phones = [];                             // gone
  await d.run(6000);
  await d.stands(12000, false);
  await d.run(6000);                         // (his 10 s are over by the time the machine ran)
  const other = d.phone(2);
  await d.run(5000);
  assert.equal(other.last.room, undefined, 'he waits for a real one');
});

test('the timer of a busy machine comes late: the clock never goes back, and a lobby keeps its members in the order they came', async () => {
  let t = 1_000_000;
  const mm = new HostMatchmaker(async () => true, () => t);
  const say = (i, extra) => mm.ask({ account: acc(i), name: `p${i}`, q: `q${i}`, mode: MODE.SOLO, proto: PROTO, numbers: NUMBERS_V, ...extra });
  mm.running();
  t += 2950;                                 // (late, and not yet so late that the machine must have stood still)
  const { code } = await say(1, { code: 'new' });
  t += 100;                                  // (now it is)
  const { members } = await say(2, { code, team: 1 });
  assert.deepEqual(members.map((m) => m.name), ['p1', 'p2']);
  // over an hour of timers that come when they can, with looks at the clock in between
  let last = mm._clock();
  for (let i = 0, end = t + 3_600_000; t < end; i++) {
    t += (i * 7919) % 1300;
    if (i % 4 === 0) mm.running();
    const now = mm._clock();
    assert.ok(now >= last, `${last - now} ms back`);
    last = now;
  }
  // and what a standstill takes from the clock is what it lasted, whatever was asked before it was noticed
  mm.running();
  const from = mm._clock();
  t += 2900;
  mm._clock();
  t += 60_000;
  mm.running();
  t += 2500;
  assert.equal(mm._clock() - from, 3500, 'one second of it, and what ran since');
});
