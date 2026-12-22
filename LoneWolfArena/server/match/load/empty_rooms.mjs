// A room process of machine.js that costs nothing (rooms.js says what the parent and a process tell each
// other): every room is made at once and is over at once. many.mjs --asks uses it, so that only the
// parent, which takes the asks and keeps the seats, is measured.
const say = (m) => process.connected && process.send(m);
const load = () => say({ t: 'load', busy: 0, late: 0, worst: 0, p99: 0, skipped: 0, sum: 0, own: 1, rooms: 0, players: 0, mb: 1, outbox: 0 });

process.on('message', (m) => {
  if (m.t === 'stop') process.exit(0);
  if (m.t !== 'make') return;
  say({ t: 'made', n: m.n, ok: true });
  say({ t: 'over', id: m.config.id });
  load();
});
process.on('disconnect', () => process.exit(0));
for (const signal of ['SIGTERM', 'SIGINT']) process.on(signal, () => {});      // (the parent has them, and says 'stop')
setInterval(load, 1000);
say({ t: 'ready', ipc: 1, ver: '', rooms: [], done: [], outbox: 0 });
