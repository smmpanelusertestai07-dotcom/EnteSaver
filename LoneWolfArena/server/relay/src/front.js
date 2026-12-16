// The relay's HTTP side (index.js's fetch, in a module of its own so Node can test it): GET /status,
// /mqtt with a WebSocket upgrade (to the hub), nothing else. Every answer of the relay but the
// WebSocket's 101 says nosniff (the hub's 503s too). A hub that does not answer: 503 (the game tries
// again later, as for any failed connection) and one line in the log, without the request.
export const NOSNIFF = Object.freeze({ 'x-content-type-options': 'nosniff' });

export async function front(req, env) {
  const url = new URL(req.url);
  if (url.pathname === '/status') return new Response('{"ok":true}', { headers: { 'content-type': 'application/json', ...NOSNIFF } });
  if (url.pathname !== '/mqtt') return new Response('not found', { status: 404, headers: NOSNIFF });
  if ((req.headers.get('upgrade') || '').toLowerCase() !== 'websocket') return new Response('websocket only', { status: 426, headers: NOSNIFF });
  try {
    const id = env.HUB.idFromName('hub');
    return await env.HUB.get(id, { locationHint: 'apac' }).fetch(req);
  } catch {
    console.error('wa-relay: the hub did not answer');
    return new Response('try later', { status: 503, headers: NOSNIFF });
  }
}
