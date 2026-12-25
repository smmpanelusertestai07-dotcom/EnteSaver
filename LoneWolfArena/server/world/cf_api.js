// wolf-world-api: wa-api as it is (../src/index.js) in the test world at Cloudflare. Around it only what
// this place needs: the caller's address as the front saw it, the rows of the database counted and handed
// back with each answer (x-world-rows, which goes no further than the front), and the object that is the
// world's day and its clock (cf_day.js), which runs wa-api's sweep in place of cron triggers. In a world with
// money for a test the robot operator (cf_operator.js) works beside it; without that switch it does nothing.
import { DurableObject } from 'cloudflare:workers';
import api from '../src/index.js';
import { countedDb } from './cf_count.js';
import { cronDue, makeDay } from './cf_day.js';
import { afterCall, beforeCall, operate, overdue } from './cf_operator.js';

const sides = new WeakMap();
/** wa-api's own env, the same one each time (it keeps what it read by it), and what its database cost so far. */
function sideOf(env) {
  let side = sides.get(env);
  if (!side) {
    side = { dbRead: 0, dbWritten: 0 };
    side.env = { ...env, DB: countedDb(env.DB, (n) => {
      side.dbRead += n.dbRead;
      side.dbWritten += n.dbWritten;
    }) };
    sides.set(env, side);
  }
  return side;
}
function take(side) {
  const { dbRead, dbWritten } = side;
  side.dbRead = side.dbWritten = 0;
  return { dbRead, dbWritten };
}

export default {
  async fetch(req, env) {
    const side = sideOf(env);
    const ip = req.headers.get('x-world-ip');
    if (ip) {
      const headers = new Headers(req.headers);
      headers.set('cf-connecting-ip', ip);
      headers.delete('x-world-ip');
      req = new Request(req, { headers });
    }
    await beforeCall(req, side.env);
    const res = await api.fetch(req, side.env);
    await afterCall(req, side.env);
    const out = new Response(res.body, res);
    const { dbRead, dbWritten } = take(side);
    out.headers.set('x-world-rows', `${dbRead},${dbWritten}`);
    return out;
  },
};

export class Day extends makeDay(DurableObject, {
  sweep: async (date, env) => {
    const side = sideOf(env);
    await overdue(side.env);                 // (before wa-api's own sweep, which would begin those cups)
    for (const cron of JSON.parse(env.WORLD_CRONS)) {
      if (cronDue(cron, date)) await api.scheduled({ cron, scheduledTime: date.getTime() }, side.env);
    }
    await operate(side.env);
    return take(side);
  },
}) {}
