// The door of the Cloudflare host: what has to be set before it takes part in a match at all (whyOff), whose address
// leads to a room's object (roomOf), and what a phone hears that no object takes (kicked).
//
// This host plays only with three things, and says match_off to every ask of wa-api's while one of them is missing:
//   MATCH_SERVER_KEY_CF   its own key (host/sign.js HOST_KEY): wa-api's asks, its reports and the room passes. The key
//                         both hosts could share (MATCH_SERVER_KEY) is not read here.
//   MATCH_TICKET_KEY      the tickets' key: without it no player could be let in
//   room_pass             the owner's runtime setting, on: with it wa-api writes the room's pass into the phone's url
// A room's address is /v1/match/<room id>_<pass>, whatever the setting says: a phone that has one comes back to its
// match with it. Nothing else names a room's object.
import { S, encodeServer } from '../core/codec.js';
import { HOST_KEY, roomOfPassed } from '../host/sign.js';
import { hmacKey } from '../host/ticket.js';
import { close, hear, send, stray } from './line.js';

/** A room id: what the matchmaker hands out (TICKETS), 1 to 64 of A-Z a-z 0-9 _ -. */
export const ROOM_ID = /^[A-Za-z0-9_-]{1,64}$/;

/** This host's own key (undefined: not set). */
export const ownKey = (env) => env?.[HOST_KEY.cf];

// The owner's runtime setting room_pass, as wa-api reads it (src/settings.js: the row of the game's
// table config, JSON; only true is on, no row or any other value is off), read here at most once
// every PASS_TTL per isolate. When the read fails the value known before stays; with none, it counts
// as on, and the next read comes PASS_RETRY later.
export const PASS_TTL = 30000;
export const PASS_RETRY = 5000;
const passes = new WeakMap(); // the Worker's env (one an isolate) -> {at, on}

/** Whether wa-api writes the pass into a room's url now (room_pass on, or not known). */
export async function passAsked(env, now = Date.now()) {
  if (!env || !env.DB) return true;
  const hit = passes.get(env);
  if (hit && now >= hit.at && now - hit.at < PASS_TTL) return hit.on;
  let on;
  let at = now;
  try {
    const row = await env.DB.prepare("SELECT v FROM config WHERE k = 'room_pass'").first();
    let v;
    try {
      v = typeof row?.v === 'string' ? JSON.parse(row.v) : undefined;
    } catch {
      v = undefined; // not JSON: off, as wa-api's default
    }
    on = v === true;
  } catch {
    on = hit ? hit.on : true;
    at = now - PASS_TTL + PASS_RETRY;
  }
  passes.set(env, { at, on });
  return on;
}

const told = new WeakMap(); // env -> when the log was told last that this host is off

/** What this host is missing (''; nothing: it plays). The log hears of it at most once every PASS_TTL. */
export async function whyOff(env, now = Date.now()) {
  let why = '';
  if (!(await hmacKey(ownKey(env)))) why = HOST_KEY.cf;
  else if (!(await hmacKey(env.MATCH_TICKET_KEY))) why = 'MATCH_TICKET_KEY';
  else if (!(await passAsked(env, now))) why = 'the setting room_pass';
  if (why && env && !(Math.abs(now - told.get(env)) < PASS_TTL)) {
    told.set(env, now);
    console.error(`wa-match: off, for want of ${why}`);
  }
  return why;
}

/** The room a url's last part names: "<room id>_<pass>" with the room's right pass; null for anything else. */
export const roomOf = (env, part) => (ROOM_ID.test(part) ? roomOfPassed(ownKey(env), part) : null);

/** What a room's object says instead of taking a line: the KICK's reason, for the Worker to tell the phone (kicked). */
export const KICK_HEADER = 'x-wa-kick';
export const refusal = (reason) => new Response(null, { status: 410, headers: { [KICK_HEADER]: String(reason) } });

/** The Worker's own answer to a phone: a line that says KICK and is closed. No object has a part in it. */
export function kicked(reason) {
  const pair = new WebSocketPair();
  const ws = pair[1];
  const line = { strays: 0 };
  hear(ws, { message: (msg) => stray(line, msg), closed: () => close(ws, 1000), error: () => {} });
  send(ws, encodeServer({ type: S.KICK, reason }));
  close(ws, 4000 + reason);
  return new Response(null, { status: 101, webSocket: pair[0] });
}

/**
 * The answer to a request that offers permessage-deflate (the game does not): the line without it, every message as it
 * was sent. The runtime agrees to such an offer by itself, unless the 101 names an extension: "none" is none that it
 * knows, so it agrees to nothing and sends no such header.
 */
export function unpacked(req, answer) {
  if (answer.status !== 101 || !req.headers.get('sec-websocket-extensions')) return answer;
  const headers = new Headers(answer.headers);
  headers.set('sec-websocket-extensions', 'none');
  return new Response(null, { status: 101, webSocket: answer.webSocket, headers });
}
