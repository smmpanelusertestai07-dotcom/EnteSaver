// The parent of machine.test.mjs in a process of its own: what src/node/main.js does with
// MATCH_PROCS, with what only code can give it (argv: JSON {limits, numbers, program}), and a word to the
// test: {port} once it listens; to each message the processes' pids and which one has which room; to
// {fault: true} an error in it that nobody catches.
import { MM } from '../src/core/matchmaker.js';
import { startMachine } from '../src/node/machine.js';

MM.STALE_MS = 1e9;                       // (as in node_kit.mjs: who waits is not forgotten, however slow this computer is)

const machine = await startMachine(process.env, JSON.parse(process.argv[2] ?? '{}'));
for (const signal of ['SIGTERM', 'SIGINT']) {
  process.once(signal, async () => {
    await machine.stop();
    process.exit(0);
  });
}
const tell = (m) => process.connected && process.send(m);
process.on('message', (m) => (m.fault ? setImmediate(() => { throw new Error('a fault of the test'); }) : tell({
  pids: machine.procs.map((p) => p.child?.pid ?? 0),
  rooms: Object.fromEntries([...machine.where].map(([id, p]) => [id, p.n])),
})));
tell({ port: machine.server.address().port });
