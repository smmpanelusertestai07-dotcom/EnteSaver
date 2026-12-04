// Wolf Arena relay: the game's own MQTT-over-WebSocket relay (wss://wa-relay.../mqtt), in place of
// the free public brokers. One Durable Object (Hub, SQLite storage, WebSocket Hibernation) holds
// every connection, relays QoS 0 publishes to matching subscriptions and keeps retained messages
// for a limited time (src/hub.js: the login, the limits, the rules and the retention; src/mqtt.js:
// the packets and the topic rules). It reads the accounts and the runtime settings from the game's
// D1 database (no migrations of its own). Nothing is logged.
import { DurableObject } from 'cloudflare:workers';
import { makeHub } from './hub.js';

export {
  CHECK_CHUNK,
  CLOCK_SLACK,
  CONNECT_WAIT,
  KEEP_MAX,
  MAX_CONNS,
  MAX_CONNS_PER_ID,
  MAX_PAYLOAD,
  MAX_RETAINED,
  MAX_RETAINED_PAYLOAD,
  MAX_RETAINED_PER_ID,
  MAX_SUBS,
  PRUNE_EVERY,
  RATE_PER_S,
  relayText,
} from './hub.js';
export { ROOT, packet } from './mqtt.js';

export default {
  async fetch(req, env) {
    const url = new URL(req.url);
    if (url.pathname === '/status') return new Response('{"ok":true}', { headers: { 'content-type': 'application/json' } });
    if (url.pathname !== '/mqtt') return new Response('not found', { status: 404 });
    if ((req.headers.get('upgrade') || '').toLowerCase() !== 'websocket') return new Response('websocket only', { status: 426 });
    const id = env.HUB.idFromName('hub');
    return env.HUB.get(id, { locationHint: 'apac' }).fetch(req);
  },
};

export class Hub extends makeHub(DurableObject) {}
