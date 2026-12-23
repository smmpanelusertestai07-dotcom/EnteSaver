// The Node host's one command (design/MATCH_SERVER.txt, HOSTS AND STORAGE), on any Linux VM or
// container with Node.js 22.13 or later, from server/match/:
//
//   MATCH_TICKET_KEY=... MATCH_SERVER_KEY_NODE=... MATCH_API_URL=https://<wa-api> node src/node/main.js
//
// (and PORT, MATCH_HOST, MATCH_DB: server.js configOf). With MATCH_PROCS the rooms lie in so many
// processes, one a core (machine.js); without it this one process is all. SIGTERM or SIGINT stops it
// cleanly: every room saved, every phone told to come back (1012); the next start makes the rooms
// again.
//
// machine.js is read at the start either way, and does nothing until it is asked: what the match
// server imports is held to a list (../../../relay/test/no_money_writes.test.mjs), so nothing here is
// imported only while it runs.
import { startMachine } from './machine.js';
import { configOf, startNodeHost } from './server.js';

const host = process.env.MATCH_PROCS ? await startMachine(process.env) : await startNodeHost(configOf(process.env));
for (const signal of ['SIGTERM', 'SIGINT']) {
  process.once(signal, async () => {
    await host.stop();
    process.exit(0);
  });
}
