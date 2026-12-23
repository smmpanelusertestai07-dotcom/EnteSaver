// Wolf Arena relay: the game's own MQTT-over-WebSocket relay (wss://wa-relay.../mqtt), in place of
// the free public brokers. One Durable Object (Hub, SQLite storage, WebSocket Hibernation) holds
// every connection, relays QoS 0 publishes to matching subscriptions and keeps retained messages
// for a limited time (src/hub.js: the login, the limits, the rules and the retention; src/mqtt.js:
// the packets and the topic rules; src/front.js: the HTTP answers; src/door.js: the sign-in that the
// request for a line brings). It reads the accounts and the runtime settings from the game's D1
// database (no migrations of its own). Its log has no IP, key, code or account id: a line when an
// account uses up its daily budget, when the secret RELAY_LIMITS cannot be read, when an alarm run
// fails, when the hub ends every line it has, when its storage does not answer, or when it does not.
//
// This main module exports only the fetch handler and the Durable Object class: workerd refuses to
// start a Worker whose main module exports anything else (a number, a helper), so the constants and
// helpers stay in hub.js, mqtt.js, front.js and door.js (../test/entry.test.mjs checks this).
import { DurableObject } from 'cloudflare:workers';
import { front } from './front.js';
import { makeHub } from './hub.js';

export default {
  async fetch(req, env) {
    return front(req, env);
  },
};

export class Hub extends makeHub(DurableObject) {}
