// A stand-in for Cloudflare's edge in front of a world on this machine, for the tests of ../cf_edge.mjs: TLS
// under one name, on HTTP/1.1 and HTTP/2, with a certificate made here and now; headers of its own on every
// answer; its own word for another host name, for a caller who does not say what he is, and on port 80. The
// name is a reserved one, and it is looked up here: nothing leaves this machine.
//
// faults: sockets (a socket without a User-Agent is turned away too), plain (port 80 passes everything on to
// the world), named (the certificate for no name is the world's own).
import { generateKeyPairSync, randomBytes, sign } from 'node:crypto';
import dns from 'node:dns';
import http from 'node:http';
import http2 from 'node:http2';
import tls from 'node:tls';

export const HOST = 'wolf-world-front.somebody.example';

/** A certificate for these names that signs itself, and its key. */
export function certificate(...names) {
  const der = (tag, ...parts) => {
    const body = Buffer.concat(parts.map((p) => Buffer.from(p)));
    const n = body.length;
    return Buffer.concat([Buffer.from(n < 128 ? [tag, n] : n < 256 ? [tag, 0x81, n] : [tag, 0x82, n >> 8, n & 255]), body]);
  };
  const oid = (hex) => der(0x06, Buffer.from(hex, 'hex'));
  const time = (days) => der(0x17, `${new Date(Date.now() + days * 86400000).toISOString().slice(2, 19).replace(/[-:T]/g, '')}Z`);
  const name = der(0x30, der(0x31, der(0x30, oid('550403'), der(0x0c, names[0]))));
  const how = der(0x30, oid('2a8648ce3d040302'));           // (ECDSA with SHA-256)
  const { publicKey, privateKey } = generateKeyPairSync('ec', { namedCurve: 'P-256' });
  const more = der(0xa3, der(0x30,
    der(0x30, oid('551d13'), der(0x04, der(0x30, der(0x01, [0xff])))),
    der(0x30, oid('551d11'), der(0x04, der(0x30, ...names.map((n) => der(0x82, n)))))));
  const tbs = der(0x30, der(0xa0, der(0x02, [2])), der(0x02, [1, ...randomBytes(7)]), how, name, der(0x30, time(-1), time(2)), name, publicKey.export({ type: 'spki', format: 'der' }), more);
  const all = der(0x30, tbs, how, der(0x03, [0], sign('sha256', tbs, privateKey)));
  return { key: privateKey.export({ type: 'pkcs8', format: 'pem' }), cert: `-----BEGIN CERTIFICATE-----\n${all.toString('base64').replace(/.{64}/g, '$&\n')}\n-----END CERTIFICATE-----\n` };
}

/** Starts it. to(): the origin of the world behind it. -> {origin, port, httpPort, cert (its own, as text), stop} */
export async function edge({ to, faults = {} }) {
  const [own, its] = [certificate(HOST), certificate('sni.edge.example')];
  const before = { lookup: dns.lookup, ca: tls.getCACertificates('default') };
  tls.setDefaultCACertificates([...before.ca, own.cert]);
  dns.lookup = (name, o, then) => {
    if (name !== HOST) return before.lookup(name, o, then);
    const [opts, cb] = typeof o === 'function' ? [{}, o] : [o, then];
    return process.nextTick(() => (opts.all ? cb(null, [{ address: '127.0.0.1', family: 4 }]) : cb(null, '127.0.0.1', 4)));
  };
  let n = 0;
  const mine = (cut) => ({ 'cf-ray': `${(n++).toString(16).padStart(16, '0')}-BOM`, server: 'cloudflare', nel: '{"success_fraction":0}', 'report-to': '{"group":"cf-nel"}', 'alt-svc': 'h3=":443"; ma=86400', ...(cut ? { 'transfer-encoding': 'chunked' } : {}) });
  const says = (res, status, text, more = {}) => {
    res.writeHead(status, { ...mine(false), 'content-type': 'text/plain', 'content-length': text.length, ...more });
    res.end(text);
  };
  const headersFor = (req) => ({ ...Object.fromEntries(Object.entries(req.headers).filter(([k]) => !k.startsWith(':'))), host: new URL(to()).host, 'x-caller': '203.0.113.5' });
  const at = () => ({ host: '127.0.0.1', port: Number(new URL(to()).port) });
  const nameOf = (req) => String(req.headers.host ?? req.headers[':authority']).replace(/:\d+$/, '');
  const pass = (req, res) => {
    const up = http.request({ ...at(), path: req.url, method: req.method, headers: headersFor(req) }, (r) => {
      const two = req.httpVersionMajor === 2;
      const h = { ...r.headers };
      for (const k of ['connection', 'keep-alive', 'transfer-encoding']) delete h[k];
      // (over HTTP/1.1 an empty body goes out now with its length and now in pieces, as it comes)
      if (h['content-length'] === '0') delete h['content-length'];
      const cut = !two && !('content-length' in h) && req.method !== 'HEAD' && n % 2 === 0;
      res.writeHead(r.statusCode, { ...h, ...(cut || two || 'content-length' in h || req.method === 'HEAD' ? {} : { 'content-length': 0 }), ...mine(cut) });
      r.pipe(res);
    });
    up.on('error', () => says(res, 502, 'error code: 502'));
    req.pipe(up);
  };
  const front = http2.createSecureServer({
    ...(faults.named ? own : its), allowHTTP1: true,
    SNICallback: (name, cb) => cb(null, tls.createSecureContext(name === HOST ? own : its)),
  }, (req, res) => {
    if (nameOf(req) !== HOST) says(res, 403, 'error code: 1003');
    else if (!req.headers['user-agent']) says(res, 403, 'error code: 1010');
    else if (Number(req.headers['content-length'] ?? 0) > 60000) {
      // (the world says no before it has read all of it)
      const parts = [];
      req.on('data', (d) => parts.push(d)).on('end', () => {
        const up = http.request({ ...at(), path: req.url, method: req.method, headers: headersFor(req) }, (r) => {
          r.resume();
          res.writeHead(r.statusCode, mine(false));
          res.end();
        });
        up.on('error', () => says(res, 502, 'error code: 502'));
        up.end(Buffer.concat(parts));
      });
    } else pass(req, res);
  });
  const open = new Set();
  front.on('upgrade', (req, socket, head) => {
    socket.on('error', () => {});
    const back = (r) => socket.write(`HTTP/1.1 ${r.statusCode} ${r.statusMessage || 'OK'}\r\n${Object.entries({ ...r.headers, ...mine(false) }).map(([k, v]) => `${k}: ${v}\r\n`).join('')}\r\n`);
    if (faults.sockets && !req.headers['user-agent']) {
      back({ statusCode: 403, statusMessage: 'Forbidden', headers: { 'content-length': 0, connection: 'close' } });
      socket.end();
      return;
    }
    const up = http.request({ ...at(), path: req.url, method: req.method, headers: headersFor(req) }, (r) => {
      back(r);
      r.pipe(socket);
    });
    up.on('upgrade', (r, far, rest) => {
      back(r);
      for (const [a, b] of [[socket, far], [far, socket]]) {
        a.on('error', () => {});
        a.on('close', () => b.destroy());
      }
      if (rest.length) socket.write(rest);
      if (head.length) far.write(head);
      socket.pipe(far).pipe(socket);
    });
    up.on('error', () => socket.destroy());
    up.end();
  });
  const plain = http.createServer((req, res) => (faults.plain ? pass(req, res) : says(res, 301, '', { location: `https://${HOST}${req.url}` })));
  for (const s of [front, plain]) {
    s.on('connection', (c) => {
      open.add(c);
      c.on('close', () => open.delete(c));
    });
    await new Promise((ok) => s.listen(0, '127.0.0.1', ok));
  }
  const { port } = front.address();
  return {
    origin: `https://${HOST}:${port}`, port, httpPort: plain.address().port, cert: own.cert,
    stop: () => {
      dns.lookup = before.lookup;
      tls.setDefaultCACertificates(before.ca);
      front.close();
      plain.close();
      for (const c of open) c.destroy();
    },
  };
}
