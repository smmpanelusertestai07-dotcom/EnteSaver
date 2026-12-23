// The two kinds of processes of the load test for a machine with several cores (many.mjs, which starts
// them, says what each word does):
//
//   node many_parts.mjs server   the real match server (src/node/machine.js) with its settings from the
//                                environment, as src/node/main.js starts it. Only the limits for one address
//                                are out of the way: here all phones have the same one. ROOM_PROGRAM: another
//                                program for its room processes (empty_rooms.mjs; the tests have one too)
//   node many_parts.mjs phones   honest phones (phones.mjs), whole rooms of them, on one core
//
// Each of them ends when many.mjs is gone, however that ended.
import { rmSync } from 'node:fs';
import { dirname } from 'node:path';
import { PHASE } from '../src/core/codec.js';
import { Phone } from './phones.mjs';

const say = (m) => process.connected && process.send(m);

async function server() {
  let machine = null;
  const end = async () => {
    await machine?.stop();
    rmSync(dirname(process.env.MATCH_DB), { recursive: true, force: true });     // (many.mjs made it for this one run)
    process.exit(0);
  };
  process.once('disconnect', end);
  const { startMachine } = await import('../src/node/machine.js');
  const { NODE, json, pathOf } = await import('../src/node/server.js');
  const many = 1e6;
  machine = await startMachine(process.env, {
    limits: { ...NODE, PER_ADDRESS: many, RATE: many, BURST: many, SOCKETS: many },
    ...(process.env.ROOM_PROGRAM ? { program: process.env.ROOM_PROGRAM } : {}),
  });
  // (while the phones come through the front, this process has the port the front asks: a request that
  // came that way hears how far the test is, one from this machine what the server says of itself)
  let told = null;
  const [own] = machine.server.listeners('request');
  machine.server.removeListener('request', own);
  machine.server.on('request', (req, res) => {
    if (told && req.headers['x-forwarded-for'] && pathOf(req.url) === '/state') json(res, 200, told);
    else own(req, res);
  });
  process.on('message', (m) => {
    if (m.t === 'told') ({ told } = m);
    else if (m.t === 'pids') say({ t: 'pids', pids: [process.pid, ...machine.procs.map((p) => p.child?.pid ?? 0)] });
    else if (m.t === 'stop') end();
  });
  say({ t: 'up', port: machine.server.address().port });
}

function phones() {
  const rooms = new Map();                    // room id -> { phones, ready: those that said READY, done: those that are out, fight }
  let since = performance.eventLoopUtilization();
  let cut = 0;                                // phones that lost their match before its end

  const over = (id, r, why = '') => {
    if (rooms.get(id) !== r) return;
    rooms.delete(id);
    say({ t: 'over', id, why });
    for (const p of r.phones) p.close();
  };
  const orders = {
    async open({ id, url, seats, seed }) {
      const r = { phones: seats.map(([slot, ticket]) => new Phone({ url, ticket, slot, seed: seed + slot, spots: 1 })), ready: new Set(), done: new Set(), fight: false };
      rooms.set(id, r);
      try {
        await Promise.all(r.phones.map((p) => p.open()));
        for (const p of r.phones) p.hello();
      } catch (e) {
        cut += r.phones.length;
        over(id, r, e.message);
      }
    },
    // (they leave as players do, so the room is over at once)
    close({ ids }) {
      for (const id of ids) {
        const r = rooms.get(id);
        rooms.delete(id);
        for (const p of r?.phones ?? []) if (p.ws) p.leave();
        setTimeout(() => r?.phones.forEach((p) => p.close()), 1000);
      }
    },
    mark() {
      since = performance.eventLoopUtilization();
      cut = 0;
    },
    read() {
      say({ t: 'read', cut, busy: 100 * performance.eventLoopUtilization(since).utilization });
    },
    stop: () => process.exit(0),
  };
  process.on('message', (m) => orders[m.t](m));
  process.on('disconnect', () => process.exit(0));

  setInterval(() => {
    const t = performance.now();
    for (const r of rooms.values()) for (const p of r.phones) p.pump(t);
  }, 4);
  setInterval(() => {
    for (const [id, r] of rooms) {
      let how = '';
      for (const p of r.phones) {
        if (p.welcome && !r.ready.has(p)) {
          r.ready.add(p);
          p.ready();
        }
        if (p.phase === PHASE.FIGHT && !r.fight) {
          r.fight = true;
          say({ t: 'fight', id });
        }
        if (r.done.has(p) || (!p.result && p.kick === null && p.code === null)) continue;
        r.done.add(p);
        if (p.result) continue;
        cut++;
        how = `kick ${p.kick}, closed with ${p.code}`;
      }
      if (r.done.size === r.phones.length) over(id, r, how);
    }
  }, 100);
  say({ t: 'up' });
}

await { server, phones }[process.argv[2]]();
