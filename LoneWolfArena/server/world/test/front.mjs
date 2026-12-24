// A stand-in for the front (Caddy, ../Caddyfile) in the tests that run without Docker: the same ways
// in and nothing more, in Node, without TLS. faults (a test of the check itself): what this front
// does wrong on purpose; tickets: so many calls for one get through, then the match server is full;
// full: so many calls for one hear that it is full, and then it is not any more; lost: so many POSTs get
// through and their line is shut before the answer; known: a hello says that the account was there before.
import http from 'node:http';
import net from 'node:net';

/**
 * A port for a program that has to be told its port before it starts. It is below the range the
 * system hands out by itself (32768 and up), so that nothing else on this machine gets it in between.
 */
export async function freePort() {
  for (;;) {
    const port = 20000 + Math.floor(Math.random() * 12000);
    const s = net.createServer();
    const free = await new Promise((ok) => s.once('error', () => ok(false)).listen(port, '127.0.0.1', () => ok(true)));
    if (!free) continue;
    await new Promise((ok) => s.close(ok));
    return port;
  }
}

export async function standIn({ gate, faults = {} }) {
  const to = { api: '', relay: '', match: '', state: '' };   // the programs behind it, set once they run (state: another one than match for what it says of its processes)
  const at = (url) => ({ host: new URL(url).hostname, port: Number(new URL(url).port) });
  const none = (res) => {
    res.writeHead(404, { 'content-length': faults.body ? 2 : 0, ...(faults.server ? { server: 'stand-in' } : {}) });
    res.end(faults.body ? 'no' : undefined);
  };
  const server = http.createServer((req, res) => {
    const open = faults.open ? /^(?:\/[a-z0-9]*)?(\/v1\/.*)$/ : new RegExp(`^/${gate}(/v1/.*)$`);
    const m = open.exec(req.url);
    const host = `127.0.0.1:${server.address().port}`;
    // (what the match server says of its processes: the snippet "gated" of ../Caddyfile.common)
    const state = req.method === 'GET' && req.url === `/${gate}/match` && to.match !== '';
    if ((!m && !state) || (req.method !== 'GET' && req.method !== 'POST') || req.headers.host !== host) {
      none(res);
      return;
    }
    if (Number(req.headers['content-length'] ?? 0) > 64000) {
      res.writeHead(413, { 'content-length': 0, connection: 'close' }).end();
      return;
    }
    if (m?.[1] === '/v1/match/ticket' && ((faults.tickets !== undefined && --faults.tickets < 0) || faults.full-- > 0)) {
      res.writeHead(503, { 'content-type': 'application/json' }).end('{"ok":false,"err":"full"}');
      return;
    }
    if (faults.known && m?.[1] === '/v1/hello') {
      res.writeHead(200, { 'content-type': 'application/json' }).end('{"ok":true,"fresh":false}');
      return;
    }
    const up = http.request({ ...at(state ? to.state || to.match : to.api), path: state ? '/state' : m[1], method: req.method, headers: { ...req.headers, 'cf-connecting-ip': '203.0.113.9' } }, (r) => {
      if (req.method === 'POST' && faults.lost-- > 0) {
        r.resume();
        req.socket.destroy();
        return;
      }
      res.writeHead(r.statusCode, r.headers);
      r.pipe(res);
    });
    // (the program behind is not there: "quiet" in ../Caddyfile.common)
    up.on('error', () => (res.headersSent ? res.destroy() : res.writeHead(502, { 'content-length': 0 }).end()));
    req.pipe(up);
  });
  server.on('upgrade', (req, socket, head) => {
    socket.on('error', () => {});
    const relay = req.url === `/${gate}/mqtt`;
    if ((!relay && !/^\/v1\/match\/[A-Za-z0-9_-]{1,64}$/.test(req.url)) || req.headers['sec-websocket-version'] !== '13') {
      socket.end('HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\n\r\n');
      return;
    }
    const far = net.connect(at(relay ? to.relay : to.match), () => {
      const lines = Object.entries(req.headers).map(([k, v]) => `${k}: ${v}`);
      far.write(`GET ${relay ? '/mqtt' : req.url} HTTP/1.1\r\n${lines.join('\r\n')}\r\nx-forwarded-for: 203.0.113.9\r\n\r\n`);
      if (head.length) far.write(head);
      socket.pipe(far).pipe(socket);
    });
    far.on('error', () => socket.destroy());
    far.on('close', () => socket.destroy());
    socket.on('close', () => far.destroy());
  });
  await new Promise((ok) => server.listen(0, '127.0.0.1', ok));
  const origin = `http://127.0.0.1:${server.address().port}`;
  const stop = () => {
    server.close();
    server.closeAllConnections();
  };
  return { origin, url: `${origin}/${gate}`, to, stop };
}
