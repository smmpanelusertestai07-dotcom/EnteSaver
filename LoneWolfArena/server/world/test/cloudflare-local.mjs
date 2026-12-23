// The test world as cloudflare.mjs uploads it, really running on this machine: each Worker from its upload
// and nothing else (its one module, its compatibility date, its bindings), in workerd, with the database
// made by the tool's own statements. Whatever a Worker calls outside is refused and written down. In front
// of it stands what Cloudflare's edge does to a request's headers. Nothing here leaves this machine.
import { Log, LogLevel, Miniflare, Response, convertV4MiniflareOptions } from 'miniflare';
import { freePort } from './front.mjs';

// What Cloudflare's edge does to the headers before a Worker sees them (developers.cloudflare.com,
// fundamentals/reference/http-headers): the caller's own address in CF-Connecting-IP and X-Real-IP whatever
// he wrote there, and added to the end of X-Forwarded-For. x-caller: who the test says is calling.
export const EDGE = `export default {
  fetch(req, env) {
    const h = new Headers(req.headers);
    const ip = h.get('x-caller') ?? '127.0.0.1';
    const before = h.get('x-forwarded-for');
    h.delete('x-caller');
    h.set('cf-connecting-ip', ip);
    h.set('x-real-ip', ip);
    h.set('x-forwarded-for', before ? before + ', ' + ip : ip);
    h.set('x-forwarded-proto', 'https');
    return env.FRONT.fetch(new Request(req, { headers: h, redirect: 'manual' }));
  },
};`;

// the tests' own way to the world's day (cf_day.js)
const DOOR = `export default {
  async fetch(req, env) {
    const { what, args } = await req.json();
    return Response.json((await env.DAY.get(env.DAY.idFromName('day'))[what](...args)) ?? null);
  },
};`;

/** One upload ({metadata, modules: name -> text}) as Miniflare takes a Worker. */
export function workerOf(name, uploads, vars = {}) {
  const { metadata, modules } = uploads[name];
  const main = metadata.main_module;
  const w = {
    name, modulesRoot: '/', compatibilityDate: metadata.compatibility_date, bindings: {}, serviceBindings: {}, durableObjects: {}, d1Databases: {},
    modules: [main, ...Object.keys(modules).filter((m) => m !== main)].map((m) => ({ type: 'ESModule', path: `/${m}`, contents: modules[m] })),
  };
  for (const b of metadata.bindings) {
    if (b.type === 'plain_text' || b.type === 'secret_text') w.bindings[b.name] = vars[b.name] ?? b.text;
    else if (b.type === 'service') w.serviceBindings[b.name] = b.service;
    else if (b.type === 'd1') w.d1Databases[b.name] = b.id;
    else if (b.type === 'durable_object_namespace') {
      const at = b.script_name ?? name;
      const { storage, type } = uploads[at].metadata.exports[b.class_name];
      if (type !== 'durable-object' || storage !== 'sqlite') throw new Error(`${at}: ${b.class_name} is not one with SQLite storage`);
      w.durableObjects[b.name] = { className: b.class_name, useSQLite: true, ...(at === name ? {} : { scriptName: at }) };
    } else throw new Error(`a binding this runner does not know: ${b.type}`);
  }
  return w;
}

/**
 * Starts the uploads (name -> upload; the front is front). fill(db): makes the database. vars: values in
 * place of the uploads' own (MATCH_CF_URL becomes this world's own address, or as: what stands in front of
 * it). -> {url, day, db, outside, said, stop}.
 */
export async function runUploads(uploads, { front, database, gate, fill, vars = {}, as = '' }) {
  const port = await freePort();
  const origin = `http://127.0.0.1:${port}`;
  const outside = [];
  const said = [];
  const common = { cf: false, host: '127.0.0.1', port: 0, log: new Log(LogLevel.NONE), logRequests: false, handleStructuredLogs: ({ level, message }) => said.push(`${level}: ${message}`) };
  const none = (req) => {
    outside.push(`${req.method} ${req.url}`);
    return new Response(null, { status: 403 });
  };
  const own = (name, contents, more) => ({ name, modules: [{ type: 'ESModule', path: `${name}.js`, contents }], compatibilityDate: uploads[front].metadata.compatibility_date, ...more });
  const mf = new Miniflare(convertV4MiniflareOptions({
    ...common,
    workers: [
      own('edge', EDGE, { serviceBindings: { FRONT: front }, unsafeDirectSockets: [{ host: '127.0.0.1', port }] }),
      own('door', DOOR, { durableObjects: { DAY: { className: 'Day', scriptName: 'wolf-world-api' } }, d1Databases: { DB: database } }),
      ...Object.keys(uploads).map((name) => ({ ...workerOf(name, uploads, { ...vars, MATCH_CF_URL: as || origin }), outboundService: none })),
    ],
  }));
  try {
    await mf.ready;
    const db = () => mf.getD1Database('DB', 'door');
    await fill(await db());
    const day = async (what, ...args) => (await (await mf.getWorker('door')).fetch('http://door/', { method: 'POST', body: JSON.stringify({ what, args }) })).json();
    return { origin, url: `${origin}/${gate}`, day, db, outside, said, mf, stop: () => mf.dispose() };
  } catch (e) {
    await mf.dispose();
    throw e;
  }
}
