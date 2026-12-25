#!/usr/bin/env node
// THE CHECK of a test world at Cloudflare (CLOUDFLARE.txt): check.mjs as it is, with Cloudflare's own edge
// between it and the world.
//
//   node world/cf_edge.mjs <file with the world's address> [--wait <s>] [--seconds <s>] [--matches <n>] [--look]
//                         [--money test]
//
// Every address at workers.dev is answered by that edge, the live game's as well. What it does by itself is
// no part of this world, and check.mjs, which is made for a machine, would take it for a fault. So for this
// one host, and said each time it happens:
//
//   its headers     cf-ray, nel, report-to, alt-svc and the like, and server when it says cloudflare, are
//                   taken off an answer before the check looks at it, and so is how the edge cuts a body
//   another host    a request for another name than the world's never reaches the world, and what the edge
//                   says to it (or the certificate it shows) is its own
//   port 80         the world answers nothing there either; the edge may send the caller on to https itself
//   User-Agent      the edge may turn a caller away who sends none (Browser Integrity Check), and Node's
//                   plain requests send none: they get one here
//
// One thing more is looked at, because the test app's sockets send no User-Agent: that such a one gets in.
import { randomBytes } from 'node:crypto';
import { spawnSync } from 'node:child_process';
import { readFileSync } from 'node:fs';
import http from 'node:http';
import http2 from 'node:http2';
import https from 'node:https';
import { Readable } from 'node:stream';
import tls from 'node:tls';
import { fileURLToPath } from 'node:url';
import { addressOf, check } from './check.mjs';

const AGENT = 'Mozilla/5.0 (compatible; wolf-world-check)';
const OWN = ['cf-ray', 'cf-cache-status', 'nel', 'report-to', 'reporting-endpoints', 'alt-svc', 'server-timing', 'content-length', 'transfer-encoding'];

/**
 * Puts the edge's own doings between Node's requests to the host of w and whoever reads the answers. say:
 * a line for each of them, once. It gives the function that takes it away again.
 */
export function throughEdge(w, say) {
  const before = { https: https.request, http: http.request, h2: http2.connect, tls: tls.connect };
  const told = new Set();
  const note = (key, line) => {
    if (!told.has(key)) say(`NOTE  ${line}`);
    told.add(key);
  };
  const strip = (headers) => {
    const off = OWN.filter((k) => k in headers);
    if (headers.server === 'cloudflare') off.push('server');
    for (const k of off) delete headers[k];
    if (off.some((k) => /^(?:cf-|server$)/.test(k))) note('headers', 'the edge puts headers of its own on every answer (cf-ray, server: cloudflare and others): they are left out here');
  };
  const wrap = (own, plain) => (options, then) => {
    if (options?.host !== w.host) return own(options, then);
    const headers = { 'user-agent': AGENT, ...options.headers };
    const other = String(headers.host).replace(/:\d+$/, '') !== w.host;
    const req = own({ ...options, headers }, (res) => {
      strip(res.headers);
      if ((other || plain) && res.statusCode !== 200 && !(res.statusCode === 404 && Object.keys(res.headers).every((k) => k === 'date' || k === 'connection'))) {
        note(plain ? 'plain' : 'other', `${plain ? 'port 80' : 'another host name'}: the edge answers that by itself (HTTP ${res.statusCode}), and it never reaches the world`);
        // (what the world itself would have said, so that the check goes on with the rest)
        const { date, connection } = res.headers;
        res.resume();
        then(Object.assign(Readable.from([]), { statusCode: 404, headers: { date, connection } }));
        return;
      }
      then(res);
    });
    req.on('upgrade', (res) => strip(res.headers));
    return req;
  };
  https.request = wrap(before.https, false);
  http.request = wrap(before.http, w.tls);
  http2.connect = (url, options, ...more) => {
    const c = before.h2(url, options, ...more);
    const own = c.request.bind(c);
    c.request = (headers, ...rest) => {
      const r = own({ 'user-agent': AGENT, ...headers }, ...rest);
      r.on('response', strip);
      return r;
    };
    return c;
  };
  tls.connect = (options, ...more) => {
    const s = before.tls(options, ...more);
    if (options?.host !== w.host || options.servername === w.host || options.rejectUnauthorized !== false) return s;
    const own = s.getPeerCertificate.bind(s);
    s.getPeerCertificate = (...a) => {
      const cert = own(...a);
      const names = `${cert?.subject?.CN ?? ''}, ${cert?.subjectaltname ?? ''}`;
      if (!cert?.subject || names.includes(w.host) || names.includes(w.host.split('.').slice(1).join('.'))) return cert;
      note('certificate', 'to a caller who says another name or none the edge shows a certificate of its own: this world is not in it');
      return {};
    };
    return s;
  };
  return () => {
    [https.request, http.request, http2.connect, tls.connect] = [before.https, before.http, before.h2, before.tls];
  };
}

/** Whether a socket gets in that says no User-Agent, as the test app's do (a match nobody plays: it is taken and told so). */
function bareSocket(w) {
  return new Promise((resolve) => {
    const req = (w.tls ? https : http).request({
      host: w.host, port: w.port, path: '/v1/match/nobody', agent: false, timeout: 15000, servername: w.tls ? w.host : undefined,
      headers: { host: w.port === (w.tls ? 443 : 80) ? w.host : `${w.host}:${w.port}`, connection: 'Upgrade', upgrade: 'websocket', 'sec-websocket-version': '13', 'sec-websocket-key': randomBytes(16).toString('base64') },
    }, (res) => {
      res.resume();
      resolve(res.statusCode);
    });
    req.on('upgrade', (res, socket) => {
      socket.destroy();
      resolve(res.statusCode);
    });
    req.on('timeout', () => req.destroy(new Error('no answer')));
    req.on('error', (e) => resolve(e.code ?? e.message));
    req.end();
  });
}

/** The check of a world at Cloudflare: what check() of check.mjs gives. */
export async function checkEdge(w, { say = console.log, proxied = false, ...o } = {}) {
  const off = throughEdge(w, say);
  let r;
  try {
    r = await check(w, { ...o, say, proxied });
  } finally {
    off();
  }
  if (!proxied && !r.failed.includes('the world answers')) {
    const got = await bareSocket(w);
    const name = 'a socket that sends no User-Agent gets in, as the app\'s';
    say(`${got === 101 ? 'PASS' : 'FAIL'}  ${name}${got === 101 ? '' : `  (${typeof got === 'number' ? `HTTP ${got}` : got})`}`);
    if (got !== 101) r.failed.push(name);
    r.ok = r.ok && got === 101;
  }
  if (proxied) say('NOTE  a socket cannot be tried from here: that the relay and a match work, two phones show, or this check on another computer');
  return r;
}

async function main() {
  const o = {};
  let file = '';
  const usage = (why) => {
    console.log(`${why}\nusage: node world/cf_edge.mjs <file with the world's address> [--wait <s>] [--seconds <s>] [--matches <n>] [--look] [--money test]`);
    process.exit(2);
  };
  const args = process.argv.slice(2);
  for (let i = 0; i < args.length; i++) {
    if (['--wait', '--seconds', '--matches'].includes(args[i])) {
      const v = args[++i];
      if (!/^\d{1,4}$/.test(v ?? '') || (args[i - 1] !== '--wait' && Number(v) === 0)) usage(`${args[i - 1]} needs a whole number`);
      o[args[i - 1].slice(2)] = Number(v);
    } else if (args[i] === '--look') o.look = true;
    else if (args[i] === '--money') o.money = args[++i] === 'test' || usage('--money is test (without the word: money is off)');
    else if (args[i].startsWith('--') || file) usage(`what is ${args[i].startsWith('--') ? args[i] : 'the second file'}?`);
    else file = args[i];
  }
  if (!file) usage('which world?');
  if (/^(https?|wss?):/.test(file)) usage('the address stays out of the command: put it into a file');
  const w = addressOf(readFileSync(file, 'utf8'));
  const proxied = w.tls && Boolean(process.env.HTTPS_PROXY ?? process.env.https_proxy);
  if (proxied && process.env.NODE_USE_ENV_PROXY !== '1') {
    const r = spawnSync(process.execPath, ['--disable-warning=UNDICI-EHPA', ...process.argv.slice(1)], { stdio: 'inherit', env: { ...process.env, NODE_USE_ENV_PROXY: '1' } });
    process.exit(r.status ?? 1);
  }
  const t = Date.now();
  const r = await checkEdge(w, { ...o, proxied });
  console.log(`${r.ok ? 'THE WORLD IS GOOD' : `NOT GOOD: ${r.failed.join('; ') || 'it does not answer'}`}${r.left.length ? ` (not looked at here: ${r.left.join('; ')})` : ''} in ${Math.round((Date.now() - t) / 1000)} s`);
  process.exit(r.ok ? 0 : 1);
}

if (process.argv[1] && fileURLToPath(import.meta.url) === process.argv[1]) await main();
