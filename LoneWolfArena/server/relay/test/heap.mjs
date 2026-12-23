// A hub in a process of its own, its heap held to what the runtime gives an isolate (limits.test.mjs
// starts it with node --max-old-space-size=128): one WebSocket message of each size in MiB named on
// the command line, in packets of two bytes, from a socket that has not signed in and from one that
// has. One line of JSON for each: whether that socket is closed, and what the other phone then hears
// of a message passed on.
import { ROOT } from '../src/mqtt.js';
import { SEC, T0, clock, makeEnv, makeKeys, players } from '../../test/helpers.mjs';
import { Client, PINGREQ, makeHubFor, publish, subscribePacket } from './fakes.mjs';

clock.set(T0);
await makeKeys(2);
const env = makeEnv();
const [a, b] = await players(env, 2, 'H');
const hub = await makeHubFor(env);
const other = new Client(hub);
await other.login(b);
await other.send(subscribePacket(1, `${ROOT}/lobby`));
for (const mib of process.argv.slice(2).map(Number)) {
  for (const signedIn of [false, true]) {
    clock.add(60 * SEC);
    const s = new Client(hub);
    if (signedIn) await s.login(a);
    await s.send(new Uint8Array(mib * 1024 * 1024).map((_, i) => PINGREQ[i % 2]));
    other.take();
    await other.send(publish(`${ROOT}/lobby`, 'still here'));
    console.log(JSON.stringify({ mib, signedIn, closed: s.closed, hears: other.publishes() }));
  }
}
clock.restore();
