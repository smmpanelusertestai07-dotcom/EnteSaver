// tests lane, tests only: LoneWolfArena/Unity/Goldens/Match/local_match_measured.mjs. THE LOCAL MATCH STACK
// (local_match.mjs beside it, run as it is) that also says how well this machine ran it, for the tests that play on it in
// real time (Tests/Net.Protocol/Match/MatchLocalStackTests): a machine too busy to run the room makes it step a phone's
// tick before it read it, and skip its own ticks after a long stall. No phone and no server of the game does wrong then,
// and only the room's process can say that it was so.
//
//   node LoneWolfArena/Unity/Goldens/Match/local_match_measured.mjs [<api port> [<match port>]]
//
// prints one line before local_match.mjs's own, "local_match_measured: http://127.0.0.1:<port>" (127.0.0.1 only, a port
// the system picks), where
//   GET /?room=<id>    {tick, skipped, held_ms, players}: the room's last tick; the ticks it skipped after stalls (room.js
//                      lateTicks); the longest this process was held up since the call before, in ms (node's own measure of
//                      its event loop, over the 5 ms between two looks); the players as local_match.mjs's /local/room shows
//                      them. 404 {err: 'none'}: no such room
import { createServer } from 'node:http';
import { monitorEventLoopDelay } from 'node:perf_hooks';
import { NodeHost } from '../../../server/match/src/node/server.js';

const LOCAL = '127.0.0.1';
const LOOK_MS = 5;

// (local_match.mjs keeps its host to itself: the one that listens here is it)
let host = null;
const listen = NodeHost.prototype.listen;
NodeHost.prototype.listen = function listenAndShow(...args) {
  host = this;
  return listen.apply(this, args);
};

const loop = monitorEventLoopDelay({ resolution: LOOK_MS });
loop.enable();

const server = createServer((req, res) => {
  const held = Math.max(0, loop.max / 1e6 - LOOK_MS);
  loop.reset();
  const room = host?.rooms.get(new URL(req.url, `http://${LOCAL}`).searchParams.get('room') ?? '');
  res.writeHead(room ? 200 : 404, { 'content-type': 'application/json' });
  res.end(JSON.stringify(!room ? { err: 'none' } : {
    tick: room.tick, skipped: room.lateTicks, held_ms: held,
    players: room.players.filter(Boolean).map((p) => ({
      slot: p.slot, account: p.account, joined: p.joined, left: p.left, here: p.conn !== null, counts: { ...p.counts },
    })),
  }));
});
await new Promise((ok, fail) => {
  server.once('error', fail);
  server.listen(0, LOCAL, ok);
});
console.log(`local_match_measured: http://${LOCAL}:${server.address().port}`);
await import('./local_match.mjs');
