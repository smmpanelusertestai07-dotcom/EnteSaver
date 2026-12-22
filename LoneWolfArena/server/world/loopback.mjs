// The match server's way to wa-api in the test world. The match server takes the address of wa-api
// (MATCH_API_URL) as https, or as a port of its own machine: http://127.0.0.1:<port>
// (match/src/node/server.js configOf). In the test world wa-api answers in the container beside
// it, on a network without a way in or out. So this file, loaded before the match server
// (node --import), listens on that port of 127.0.0.1 and passes every byte on:
//
//   LOOPBACK=<port>:<name>:<port> MATCH_API_URL=http://127.0.0.1:<port> node --import ./world/loopback.mjs match/src/node/main.js
//
// It reads nothing and logs nothing. While wa-api is away a connection just ends: the match server
// keeps its reports and sends them again (match/src/host/report.js).
import net from 'node:net';

/** Listens on 127.0.0.1 and passes each connection on, as "<port>:<name>:<port>" says; resolves to the server. */
export async function loopback(spec) {
  const m = /^(\d{1,5}):([A-Za-z0-9.-]+):(\d{1,5})$/.exec(spec ?? '');
  if (!m) throw new Error('loopback: LOOPBACK is <port>:<name>:<port>');
  const server = net.createServer({ noDelay: true }, (near) => {
    const far = net.connect({ host: m[2], port: Number(m[3]), noDelay: true });
    near.pipe(far).pipe(near);
    near.on('error', () => far.destroy());
    far.on('error', () => near.destroy());
    near.on('close', () => far.destroy());
    far.on('close', () => near.destroy());
  });
  await new Promise((ok, no) => server.once('error', no).listen(Number(m[1]), '127.0.0.1', ok));
  server.unref();                                  // (the match server alone keeps the process running)
  return server;
}

if (process.env.LOOPBACK) await loopback(process.env.LOOPBACK);
