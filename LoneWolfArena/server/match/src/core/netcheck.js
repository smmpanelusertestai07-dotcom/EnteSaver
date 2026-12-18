// ROUND TRIPS (design/MATCH_SERVER.txt): the paid rooms' cap on a join's round trip and the
// room's measures its host may count. The cap is the owner's runtime setting paid_rtt_cap_ms
// (wa-api's src/settings.js), handed over by the host (host.rttCap); 0, the default, is off. With a
// cap, a paid room's first join of a slot is let in only once the room's own PINGs, of values from
// the host's random numbers (host.random32: a phone cannot answer one before it came), measured its
// round trip within the cap; else it gets KICK SLOW_LINE (room.js _lineHeld: one socket of a slot
// measured at a time). With a cap, the room's lobby waits for every slot to get in, so it never
// plays a paid match short of a seat it refused (room.js _seatsOut: else VOID at 60 s). The room
// hands its host each measure it makes (host.netSample: the socket, a KIND and the ms) and nothing
// else; what a host keeps of them is its own (the Cloudflare host's counts: cf/net.js).

export const NET = {
  PROBES: 3,                 // PINGs a capped join is measured with at most ...
  PROBE_GAP_MS: 200,         // ... one this often ...
  PROBE_MS: 3000,            // ... refused when no answer within the cap came this long after the first
  SETTLE_PONGS: 5,           // the room's measure of a socket is handed over at its 5th PONG (about 5 s in)
  CAP_MAX_MS: 1000,          // paid_rtt_cap_ms at most
};

/** What a measure is. */
export const KIND = Object.freeze({
  EDGE: 0,                   // Cloudflare's own TCP round trip to the phone at the WebSocket upgrade (the host's)
  ROOM: 1,                   // the room's measure from its PINGs (room.js p.rtt) at the socket's 5th PONG
  PROBE: 2,                  // a capped join's best answer (over the cap: refused)
});

/** A paid room's id: t-<tid>-<16 random hex>, as wa-api makes it (core/matchmaker.js PAID_ROOM). */
export const PAID_ROOM = /^t-[0-9a-f]{16}-[0-9a-f]{16}$/;

export const isPaidRoom = (id) => typeof id === 'string' && PAID_ROOM.test(id);

/** The cap a setting's value gives: a whole number of ms from 1 to CAP_MAX_MS, else 0 (off). */
export const capOf = (v) => (Number.isInteger(v) && v > 0 && v <= NET.CAP_MAX_MS ? v : 0);

/** The round trip (whole ms) of an answer at now to a PING sent at sentAt; null when it is not one. */
export function tripOf(now, sentAt) {
  const ms = Math.floor(now) - Math.floor(sentAt);
  return ms >= 0 && ms <= 30000 ? ms : null;
}
