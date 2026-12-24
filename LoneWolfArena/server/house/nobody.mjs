// NOBODY: the stand-in for wa-api on a machine that is not joined yet (HOUSE.txt). The match server hands in the
// result of every match; what the check plays there must not reach the live wa-api. So it is loaded before the
// match server (node --import), listens on a port of the container itself and takes every report as wa-api would:
//
//   MATCH_API_URL=http://127.0.0.1:8090 node --import ./house/nobody.mjs match/src/node/main.js
import { createServer } from 'node:http';

/** Listens on that port of 127.0.0.1; resolves to the server. */
export async function nobody(port) {
  const server = createServer((req, res) => {
    req.resume().on('end', () => res.writeHead(200, { 'content-type': 'application/json' }).end('{"ok":true,"applied":true}'));
  });
  await new Promise((ok, no) => server.once('error', no).listen(port, '127.0.0.1', ok));
  server.unref();                                  // (the match server alone keeps the process running)
  return server;
}

const at = /^http:\/\/127\.0\.0\.1:(\d{1,5})$/.exec(process.env.MATCH_API_URL ?? '');
if (at) await nobody(Number(at[1]));
