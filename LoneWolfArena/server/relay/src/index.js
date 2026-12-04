// Wolf Arena relay: the game's own MQTT-over-WebSocket relay (wss://wa-relay.../mqtt), in place of
// the free public brokers. One Durable Object (Hub, SQLite storage, WebSocket Hibernation) holds
// every connection, relays QoS 0 publishes to matching subscriptions and keeps retained messages
// for a limited time (src/hub.js: the login, the limits, the rules and the retention; src/mqtt.js:
// the packets and the topic rules). It reads the accounts and the runtime settings from the game's
// D1 database (no migrations of its own). Nothing is logged.
//
// This main module exports only the fetch handler and the Durable Object class: workerd refuses to
// start a Worker whose main module exports anything else (a number, a helper), so the constants and
// helpers stay in hub.js and mqtt.js (../test/entry.test.mjs checks this).
import { DurableObject } from 'cloudflare:workers';
import { makeHub } from './hub.js';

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
