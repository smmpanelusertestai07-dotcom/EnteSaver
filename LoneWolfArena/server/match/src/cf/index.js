// Wolf Arena match server on Cloudflare ("wa-match", design/MATCH_SERVER.txt): GET
// /v1/match/<room id>_<pass> with a WebSocket upgrade goes to that room's Durable Object
// (MatchRoomObject, around core/room.js: the referee); wa-api's signed POST /v1/mm to the
// matchmaker's (MatchmakerObject, around core/matchmaker.js); nothing else is public. What has to be
// set before this host plays: door.js.
//
// This main module exports only the fetch handler and the Durable Object class: workerd refuses to
// start a Worker whose main module exports anything else, so the rest stays in room_do.js
// (../../test/cf_host.test.mjs checks this).
import { DurableObject } from 'cloudflare:workers';
import { handle, makeRoomObject } from './room_do.js';
import { makeMatchmakerObject } from './mm_do.js';
import { placeNow } from './place.js';

export default {
  fetch: (req, env) => handle(req, env),
};

export class MatchRoomObject extends makeRoomObject(DurableObject) {}

export class MatchmakerObject extends makeMatchmakerObject(DurableObject, { where: () => placeNow() }) {}
