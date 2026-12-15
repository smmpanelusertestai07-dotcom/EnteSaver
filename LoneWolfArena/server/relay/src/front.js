// The relay's HTTP side (index.js's fetch, in a module of its own so Node can test it): GET /status,
// /mqtt with a WebSocket upgrade (to the hub), nothing else. Every answer of the relay but the
// WebSocket's 101 says nosniff (the hub's 503 too).
export const NOSNIFF = Object.freeze({ 'x-content-type-options': 'nosniff' });

export function front(req, env) {
  const url = new URL(req.url);
  if (url.pathname === '/status') return new Response('{"ok":true}', { headers: { 'content-type': 'application/json', ...NOSNIFF } });
  if (url.pathname !== '/mqtt') return new Response('not found', { status: 404, headers: NOSNIFF });
  if ((req.headers.get('upgrade') || '').toLowerCase() !== 'websocket') return new Response('websocket only', { status: 426, headers: NOSNIFF });
  const id = env.HUB.idFromName('hub');
  return env.HUB.get(id, { locationHint: 'apac' }).fetch(req);
}
