// The match server's way to wa-api in the test world (../loopback.mjs).
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { createServer } from 'node:http';
import { loopback } from '../loopback.mjs';

const listen = (s) => new Promise((ok) => s.listen(0, '127.0.0.1', () => ok(s.address().port)));

test('a call to the port of 127.0.0.1 reaches the other program whole, and its answer comes back', async (t) => {
  const big = Buffer.alloc(300000, 'x');
  const api = createServer(async (req, res) => {
    let n = 0;
    for await (const c of req) n += c.length;
    res.writeHead(200, { 'x-path': req.url });
    res.end(`${req.method} ${n}`);
  });
  const port = await listen(api);
  const near = await loopback(`0:localhost:${port}`);
  t.after(() => {
    near.close();
    api.close();
    api.closeAllConnections();
  });
  const base = `http://127.0.0.1:${near.address().port}`;
  const res = await fetch(`${base}/v1/match/report`, { method: 'POST', body: big });
  assert.deepEqual([res.status, res.headers.get('x-path'), await res.text()], [200, '/v1/match/report', 'POST 300000']);
});

test('with the other program away a call fails at once, and works again once it is back', async (t) => {
  const probe = createServer();
  const port = await listen(probe);
  await new Promise((ok) => probe.close(ok));
  const near = await loopback(`0:127.0.0.1:${port}`);
  const base = `http://127.0.0.1:${near.address().port}`;
  await assert.rejects(fetch(base, { signal: AbortSignal.timeout(5000) }), (e) => e.name !== 'TimeoutError');
  const api = createServer((req, res) => res.end('back'));
  await new Promise((ok) => api.listen(port, '127.0.0.1', ok));
  t.after(() => {
    near.close();
    api.close();
    api.closeAllConnections();
  });
  assert.equal(await (await fetch(base)).text(), 'back');
});

test('a setting of another form is refused', async () => {
  for (const bad of ['', '8787', 'x:world:1', '8787:world', '8787:wor ld:1']) await assert.rejects(loopback(bad), /LOOPBACK/, bad);
});
