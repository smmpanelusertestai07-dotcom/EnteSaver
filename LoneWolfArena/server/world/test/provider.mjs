// A stand-in for the provider's API, for the tests of ../vps.mjs: the calls that tool may make, with
// the names, forms and states of the provider's official description (OpenAPI, version 10.2.0), on
// this machine and on a clock of the test's own (its sleep moves it on, so a setup of four minutes
// takes no time). It writes down every call it gets, and answers what it does not know with 404.
//
// faults: rate (this many first calls get 429 with Retry-After), action ("error": the next deploy ends
// so), slow (minutes an action takes), broken (calls answered 500 first, for GET), lost (a deploy
// loses the volumes), empty (a deploy leaves no container), docker (false: a system without Docker),
// bad (a part that does not come up), late (seconds until the check ends), stuck (a part that ends in
// an error and is started again, for ever), silent (the variables of a project are not given back),
// held (the provider holds the processor back), hides (a container that ended is not listed), garbled
// (this many calls are answered 200 with a page instead of JSON; done all the same), says (a path -> what
// it answers instead), sets (the state a machine is in once its setup has had its time: "running"), leaves
// (a container that the text of the next deploy does not start any more is let be).
import http from 'node:http';

export function clockOf(start = Date.UTC(2026, 11, 22, 9)) {
  const c = { at: start, now: () => c.at, slept: [], sleep: async (ms) => {
    c.at += ms;
    c.slept.push(ms);
  } };
  return c;
}

export const machineOf = (more = {}) => ({
  id: 17923, firewall_group_id: null, subscription_id: 'Azz353Uhl1xC54pR0', data_center_id: 521, plan: 'KVM 2', hostname: 'srv17923.hstgr.cloud', state: 'running',
  actions_lock: 'unlocked', cpus: 2, memory: 8192, disk: 102400, bandwidth: 8388608, ns1: '192.0.2.53', ns2: '192.0.2.54',
  ipv4: [{ id: 52347, address: '192.0.2.15', ptr: 'srv17923.hstgr.cloud' }], ipv6: [{ id: 52348, address: '2001:db8::15', ptr: null }],
  template: { id: 1121, name: 'Ubuntu 24.04 with Docker', description: 'Ubuntu with Docker', documentation: null }, created_at: '2026-12-22T08:00:00Z', ...more,
});
export const boughtOf = (more = {}) => machineOf({ state: 'initial', template: null, ipv4: null, ipv6: null, data_center_id: null, ...more });

const TEMPLATES = [[1000, 'Ubuntu 24.04 LTS'], [1121, 'Ubuntu 24.04 with Docker'], [1122, 'Ubuntu 24.04 with Docker and Traefik'], [1130, 'Debian 13'], [1131, 'Ubuntu 22.04 with Docker']]
  .map(([id, name]) => ({ id, name, description: `${name}, 64 bit`, documentation: null }));
const CENTERS = [[9, 'fast', 'us', 'Phoenix', 'North America'], [19, 'bom', 'in', 'Mumbai', 'Asia'], [21, 'bom2', 'in', 'Mumbai', 'Asia']]
  .map(([id, name, location, city, continent]) => ({ id, name, location, city, continent }));

export async function provider({ bearer = 'the-word-of-nobody', machines = [machineOf()], clock = clockOf(), faults = {}, firewalls = [] } = {}) {
  const calls = [];
  const actions = new Map();
  const projects = new Map();                         // machine id -> [{name, content, environment, at, n, born}]
  const setUp = new Map();                            // machine id -> when its setup began
  let ids = 65224;
  let deploys = 0;
  const iso = (t) => new Date(t).toISOString().replace(/\.\d+Z$/, 'Z');
  const action = (name, minutes, ends = 'success') => {
    const a = { id: (ids += 7), name, at: clock.at, takes: (faults.slow ?? minutes) * 60000, ends };
    actions.set(a.id, a);
    return seen(a);
  };
  const seen = (a) => {
    const age = clock.at - a.at;
    return { id: a.id, name: a.name, state: age >= a.takes ? a.ends : age > 0 ? 'started' : 'created', created_at: iso(a.at), updated_at: iso(Math.min(clock.at, a.at + a.takes)) };
  };
  const busy = () => [...actions.values()].find((a) => clock.at - a.at < a.takes);
  const page = (list) => ({ data: list, meta: { current_page: 1, per_page: 15, total: list.length } });

  // which parts wait for which (compose.yaml: each waits for what it needs by itself)
  const NEEDS = { code: [], npm: ['code'], world: ['code', 'npm'], match: ['code', 'npm'], front: ['code'], check: ['code', 'npm', 'world', 'match', 'front'] };
  // what Node writes when a program ends at its start: the reason, then where it was
  const NODE_ENDS = (name) => [`${name}: a file of this commit does not load`, ...Array.from({ length: 9 }, (_, i) => `    at step${i} (node:internal/modules/x:${i}:1)`), '', 'Node.js v22.24.0'];
  // the containers of our compose text, some seconds after the deploy
  const containersOf = (p) => [...everyOf(p).filter((c) => !(faults.hides && c.state === 'exited')),
    ...(p.fill ? [{ id: `${p.fill}cf`.padEnd(12, '0'), name: 'wolf-world-fill-1', image: 'node@sha256:0', command: 'sh -euc …', status: 'Up 5 seconds', state: 'running', health: '', ports: [], stats: null }] : [])];
  const everyOf = (p) => (faults.empty ? [] : [['code', 20], ['npm', 60], ['world', 75], ['match', 70], ['front', 15], ['check', faults.late ?? 110]].map(([service, s], i) => {
    const age = (clock.at - p.at) / 1000;
    const lasts = ['world', 'match', 'front'].includes(service);
    const up = age >= s && faults.stuck !== service && !NEEDS[service].includes(faults.stuck);
    const failed = faults.bad === service;
    let [state, status] = !lasts && up ? ['exited', `Exited (${failed ? 1 : 0}) 2 seconds ago`] : ['running', `Up ${Math.round(age)} seconds`];
    // (Docker starts it again and again; most of the time it waits for the next start)
    if (faults.stuck === service && age > 2) [state, status] = Math.floor(age / 5) % 4 ? ['restarting', 'Restarting (128) 4 seconds ago'] : ['running', 'Up Less than a second'];
    return {
      id: `${p.n}c${i}`.padEnd(12, '0'), name: `wolf-world-${service}-1`, image: `${service}@sha256:0`, command: 'sh -euc …', status, state,
      health: !lasts ? '' : failed ? 'unhealthy' : up ? 'healthy' : 'starting', ports: [],
      stats: up && lasts ? { cpu_percentage: 1.5, memory_percentage: 2.1, memory_used: 180 * 2 ** 20, memory_total: 8 * 2 ** 30, net_in: 10, net_out: 20 } : null,
    };
  }));
  const logsOf = (p, m) => {
    const gate = /GATE=(\w+)/.exec(p.environment ?? '')?.[1] ?? '';
    const lines = {
      code: [faults.stuck === 'code' ? 'fatal: remote error: upload-pack: not our ref' : 'code: the commit is in place'],
      npm: [faults.stuck === 'npm' ? 'npm error network request to the registry failed' : 'npm: the packages are in place'],
      world: [...faults.stuck === 'world' ? NODE_ENDS('world') : faults.long ? [] : [`world: ready: money off, database of ${p.born} UTC (20 migrations, 0 new), ${p.accounts} accounts, 3 matches`],
        ...(faults.now ? [`world: now: database of ${p.born} UTC, ${faults.now}`] : [])],
      match: faults.stuck === 'match' ? NODE_ENDS('match') : [],
      // (a program that says too much: the tool still shows none of it)
      front: [`an error about ${m.hostname} at 192.0.2.15 and ${gate}`],
      // (its last line comes when it ends)
      check: ['PASS  the world answers  (after 4 s)', ...(everyOf(p).find((c) => c.name.includes('check'))?.state === 'exited' ? [faults.bad === 'check' ? 'NOT GOOD: the result is stored in 20 s' : 'THE WORLD IS GOOD in 20 s'] : [])],
    };
    return Object.entries(lines).map(([service, l]) => ({ service, entries: l.map((line) => ({ timestamp: iso(p.at + (faults.late ?? 110) * 1000), line })) }));
  };

  const routes = [
    ['GET', /^\/api\/vps\/v1\/virtual-machines$/, () => machines],
    ['GET', /^\/api\/vps\/v1\/virtual-machines\/(\d+)$/, (m) => m],
    ['GET', /^\/api\/vps\/v1\/virtual-machines\/(\d+)\/actions\/(\d+)$/, (m, id) => (actions.has(Number(id)) ? seen(actions.get(Number(id))) : null)],
    ['GET', /^\/api\/vps\/v1\/virtual-machines\/(\d+)\/ongoing-action$/, () => {
      const a = busy();
      return { data: a ? { name: a.name, action: 'ct_action', time: a.takes / 1000 } : null, actions_lock: a ? 'locked' : 'unlocked' };
    }],
    ['GET', /^\/api\/vps\/v1\/templates$/, () => TEMPLATES],
    ['GET', /^\/api\/vps\/v1\/data-centers$/, () => CENTERS],
    ['POST', /^\/api\/vps\/v1\/virtual-machines\/(\d+)\/setup$/, (m, _, body) => {
      if (m.state !== 'initial') return { error: [422, { message: 'The machine is set up already', correlation_id: 'x' }] };
      const t = TEMPLATES.find((x) => x.id === body.template_id);
      const c = CENTERS.find((x) => x.id === body.data_center_id);
      if (!t || !c) return { error: [422, { message: 'The given data was invalid.', errors: { template_id: ['unknown'] }, correlation_id: 'x' }] };
      const at = clock.at;
      Object.defineProperty(m, 'state', { enumerable: true, get: () => (clock.at - at < 4 * 60000 ? 'creating' : faults.sets ?? 'running') });
      Object.defineProperty(m, 'actions_lock', { enumerable: true, get: () => (clock.at - at < 5 * 60000 ? 'locked' : 'unlocked') });
      Object.assign(m, { template: t, data_center_id: c.id, ipv4: machineOf().ipv4 });
      setUp.set(m.id, at);
      return m;
    }],
    ['GET', /^\/api\/vps\/v1\/firewall$/, () => page(firewalls)],
    ['POST', /^\/api\/vps\/v1\/firewall$/, (_, __, body) => {
      const f = { id: (ids += 7), name: body.name, is_synced: false, rules: [], created_at: iso(clock.at), updated_at: iso(clock.at) };
      firewalls.push(f);
      return f;
    }],
    ['PUT', /^\/api\/vps\/v1\/firewall\/(\d+)\/rules$/, (f, _, body) => {
      f.rules = body.rules.map((r) => ({ id: (ids += 7), action: 'accept', ...r }));
      f.is_synced = false;
      return f;
    }],
    ['POST', /^\/api\/vps\/v1\/firewall\/(\d+)\/activate\/(\d+)$/, (f, id) => {
      machines.find((m) => m.id === Number(id)).firewall_group_id = f.id;
      return action('Activate firewall', 0.5);
    }],
    ['POST', /^\/api\/vps\/v1\/firewall\/(\d+)\/sync$/, (f) => {
      f.is_synced = true;
      return { message: 'Request accepted' };
    }],
    ['GET', /^\/api\/vps\/v1\/virtual-machines\/(\d+)\/docker$/, (m) => {
      if (faults.docker === false || clock.at - (setUp.get(m.id) ?? -Infinity) < 6 * 60000) return { error: [422, { message: 'Docker is not available on this machine', correlation_id: 'x' }] };
      return (projects.get(m.id) ?? []).map((p) => ({ name: p.name, status: 'running(3)', state: 'running', path: `/docker/${p.name}/docker-compose.yml`, containers: containersOf(p) }));
    }],
    ['POST', /^\/api\/vps\/v1\/virtual-machines\/(\d+)\/docker$/, (m, _, body) => {
      if (!/^[A-Za-z0-9_-]{3,64}$/.test(body.project_name ?? '') || !body.content || body.content.length > 8192 || (body.environment ?? '').length > 8192) {
        return { error: [422, { message: 'The given data was invalid.', errors: { content: ['too long'] }, correlation_id: 'x' }] };
      }
      const list = projects.get(m.id) ?? [];
      const old = list.find((p) => p.name === body.project_name);
      const p = { name: body.project_name, content: body.content, environment: body.environment ?? null, at: clock.at + 60000, n: ++deploys, born: old && !faults.lost ? old.born : iso(clock.at).replace('T', ' ').replace('Z', ''), accounts: old && !faults.lost ? old.accounts + 2 : 0 };
      // (the scripted players: a service that starts when its profile's line is not there)
      p.fill = /\n {2}fill:\n(?! {4}profiles:)/.test(p.content) ? p.n : faults.leaves ? old?.fill : undefined;
      projects.set(m.id, [...list.filter((x) => x !== old), p]);
      return action('Docker compose up', 1, faults.action ?? 'success');
    }],
    ['GET', /^\/api\/vps\/v1\/virtual-machines\/(\d+)\/docker\/([\w-]+)$/, (m, name) => {
      const p = (projects.get(m.id) ?? []).find((x) => x.name === name);
      return p ? { content: p.content, environment: faults.silent ? null : p.environment } : null;
    }],
    ['GET', /^\/api\/vps\/v1\/virtual-machines\/(\d+)\/docker\/([\w-]+)\/containers$/, (m, name) => {
      const p = (projects.get(m.id) ?? []).find((x) => x.name === name);
      return p ? containersOf(p) : null;
    }],
    ['GET', /^\/api\/vps\/v1\/virtual-machines\/(\d+)\/docker\/([\w-]+)\/logs$/, (m, name) => {
      const p = (projects.get(m.id) ?? []).find((x) => x.name === name);
      return p ? logsOf(p, m) : null;
    }],
    ['DELETE', /^\/api\/vps\/v1\/virtual-machines\/(\d+)\/docker\/([\w-]+)\/down$/, (m, name) => {
      projects.set(m.id, (projects.get(m.id) ?? []).filter((x) => x.name !== name));
      return action('Docker compose down', 0.5);
    }],
    ['GET', /^\/api\/vps\/v2\/virtual-machines\/(\d+)\/metrics$/, (m, _, __, query) => ({
      period: query.get('period'), resolution: '5m',
      points: [0, 1].map((i) => ({
        timestamp: Math.floor(clock.at / 1000) - i * 300, cpu_usage: { avg: 5 + i, min: 1, max: 40 + i }, cpu_usage_throttled: { avg: 0, min: 0, max: faults.held ?? 0 },
        memory: i ? null : { used_avg: 2 ** 30, used_max: 2 ** 31, total: 2 ** 33 }, disk: { used_avg: 2 ** 33, used_max: 2 ** 34 }, bandwidth: { in: 1, out: 1, total: 2 },
        uptime: 1000, cpu_limit: faults.held ? 50 : null,
      })),
    })],
  ];

  const server = http.createServer((req, res) => {
    const parts = [];
    req.on('data', (d) => parts.push(d));
    req.on('end', () => {
      const text = Buffer.concat(parts).toString();
      const body = text ? JSON.parse(text) : undefined;
      const url = new URL(req.url, 'http://x');
      const answer = (status, value, headers = {}) => {
        calls.push({ method: req.method, path: req.url, body, status, answer: value });
        if (status === 200 && faults.garbled > 0) {
          faults.garbled--;
          res.writeHead(200, { 'content-type': 'text/html' });
          return res.end('<html>one moment, please');
        }
        res.writeHead(status, { 'content-type': 'application/json', ...headers });
        res.end(JSON.stringify(value));
      };
      if (req.headers.authorization !== `Bearer ${bearer}`) return answer(401, { message: 'Unauthenticated', correlation_id: 'x' });
      if (faults.rate > 0) {
        faults.rate--;
        return answer(429, { message: 'Too Many Requests', correlation_id: 'x' }, { 'retry-after': '17' });
      }
      if (faults.broken > 0 && req.method === 'GET') {
        faults.broken--;
        return answer(500, { message: 'Server error', correlation_id: 'x' });
      }
      if (faults.says && Object.hasOwn(faults.says, url.pathname)) return answer(200, faults.says[url.pathname]);
      for (const [method, path, fn] of routes) {
        const m = path.exec(url.pathname);
        if (method !== req.method || !m) continue;
        const first = url.pathname.startsWith('/api/vps/v1/firewall/') ? firewalls.find((f) => f.id === Number(m[1])) : machines.find((x) => x.id === Number(m[1]));
        if (m[1] !== undefined && !first) return answer(404, { message: 'Not found', correlation_id: 'x' });
        const value = fn(first, m[2], body, url.searchParams);
        if (value === null) return answer(404, { message: 'Not found', correlation_id: 'x' });
        return value.error ? answer(...value.error) : answer(200, value);
      }
      return answer(404, { message: 'Not found', correlation_id: 'x' });
    });
  });
  await new Promise((ok) => server.listen(0, '127.0.0.1', ok));
  return {
    api: `http://127.0.0.1:${server.address().port}`, token: bearer, clock, calls, machines, firewalls, projects, faults,
    changes: () => calls.filter((c) => c.method !== 'GET' && c.status === 200).map((c) => `${c.method} ${c.path}`),
    stop: () => {
      server.close();
      server.closeAllConnections();
    },
  };
}
