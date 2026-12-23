// THE DOOR (SERVER.txt THE RELAY): the request that opens a line to the relay brings the account's
// sign-in in three headers, the ones a signed call to the API has (../../src/auth.js; headers, never
// the address: addresses land in logs):
//   X-WA-Id: <account id>   X-WA-Ts: <unix ms>   X-WA-Sig: <base64 signature over relayText(ts)>
// It is the signature of the CONNECT that follows (its password is "<ts>.<signature>", hub.js login):
// the games make one and use it for both. The Worker checks it (front.js) before the hub is asked, so
// a line without a good one takes nothing of the hub.
//
// refusal() looks at the form and the time first, then reads the account's row (one row of D1), then
// checks the signature. One plain 403 for every no. A database that does not answer is no such no:
// 503, which a phone takes for a broken line and tries again.
//
// A request with none of the three (the games before the Unity one send none) is let in, and its line
// signs in by its CONNECT alone, unless the runtime setting relay_signed_door is on: then it gets the
// 403 too. A request with any of the three is always checked.
import { authHeaders, keyFor, verifySig } from '../../src/auth.js';
import { isFallback, settings } from '../../src/settings.js';

const EMPTY_SHA = 'e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855';

export const CLOCK_SLACK = 12 * 3600 * 1000; // phones with a wrong clock still get in
export const SIGN_IN = Object.freeze(['x-wa-id', 'x-wa-ts', 'x-wa-sig']); // the headers

// What a phone signs to get a line: once for the request and the CONNECT.
export const relayText = (ts) => `WA1\nRELAY\n/mqtt\n${ts}\n${EMPTY_SHA}`;

/** What a request for a line is refused with: 403, 503 (the database does not answer), 0: it is let in. */
export async function refusal(req, env, now) {
  if (!SIGN_IN.some((name) => req.headers.has(name))) {
    const s = await settings(env, now); // (read at most once every 30 s; it never fails)
    if (s.relay_signed_door === true) return 403;
    return isFallback(s) ? 503 : 0; // (not even the settings: nobody could sign in now)
  }
  let h;
  try {
    h = authHeaders(req);
  } catch {
    return 403;
  }
  if (Math.abs(h.ts - now) > CLOCK_SLACK) return 403;
  let a;
  try {
    a = await env.DB.prepare('SELECT pk FROM accounts WHERE id = ?1 AND closed = 0').bind(h.id).first();
  } catch {
    return 503;
  }
  const key = a && (await keyFor(h.id, a.pk));
  return key && (await verifySig(key, relayText(h.tsText), h.sig)) ? 0 : 403;
}

/** The account whose sign-in a request brought ('': none). For the hub: front.js let through only good ones. */
export const signedBy = (req) => req.headers.get('x-wa-id') || '';
