// The relay's HTTP side (index.js's fetch, in a module of its own so Node can test it): GET /status,
// /mqtt with a WebSocket upgrade (to the hub, once door.js let it in), nothing else. Every answer of
// the relay but the WebSocket's 101 says nosniff (the hub's own too). A hub or a database that does
// not answer: 503 (the game tries again later, as for any failed connection); for the hub one line in
// the log, without the request.
// A line has no permessage-deflate: neither game asks for it, and a message comes as it was sent.
import { refusal } from './door.js';

export const NOSNIFF = Object.freeze({ 'x-content-type-options': 'nosniff' });

export async function front(req, env) {
  const url = new URL(req.url);
  if (url.pathname === '/status') return new Response('{"ok":true}', { headers: { 'content-type': 'application/json', ...NOSNIFF } });
  if (url.pathname !== '/mqtt') return new Response('not found', { status: 404, headers: NOSNIFF });
  if ((req.headers.get('upgrade') || '').toLowerCase() !== 'websocket') return new Response('websocket only', { status: 426, headers: NOSNIFF });
  const no = await refusal(req, env, Date.now());
  if (no) return new Response(no === 403 ? 'no' : 'try later', { status: no, headers: NOSNIFF });
  try {
    const id = env.HUB.idFromName('hub');
    return unpacked(req, await env.HUB.get(id, { locationHint: 'apac' }).fetch(req));
  } catch {
    console.error('wa-relay: the hub did not answer');
    return new Response('try later', { status: 503, headers: NOSNIFF });
  }
}

// The hub's answer as it is, and to a request that offers permessage-deflate a line without it. The
// runtime agrees to such an offer by itself, unless the 101 names an extension: "none" is none that it
// knows, so it agrees to nothing and sends no such header.
function unpacked(req, answer) {
  if (answer.status !== 101 || !req.headers.get('sec-websocket-extensions')) return answer;
  const headers = new Headers(answer.headers);
  headers.set('sec-websocket-extensions', 'none');
  return new Response(null, { status: 101, webSocket: answer.webSocket, headers });
}
