// The load test's helper Worker (load/load.mjs runs it in workerd beside wa-match, on this machine
// only; it is never deployed): POST /make makes a room on its Durable Object as the matchmaker
// does (make(config), an RPC call), and POST /v1/match/report stands in for wa-api, the room's API
// binding: each report goes on to the load test (DRIVER) with its signature headers.
export default {
  async fetch(req, env) {
    const path = new URL(req.url).pathname;
    if (req.method === 'POST' && path === '/make') {
      const config = await req.json();
      const made = await env.ROOM.get(env.ROOM.idFromName(config.id)).make(config);
      return Response.json({ made });
    }
    if (req.method === 'POST' && path === '/v1/match/report') {
      const res = await env.DRIVER.fetch('http://driver/report', { method: 'POST', headers: req.headers, body: await req.arrayBuffer() });
      return new Response(await res.text(), { status: res.status });
    }
    return new Response('not found', { status: 404 });
  },
};
