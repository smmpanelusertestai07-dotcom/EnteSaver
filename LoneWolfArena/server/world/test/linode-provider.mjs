// A stand-in for Linode's API, for the tests of ../linode.mjs: the calls that tool may make, with the names,
// forms and states of the official reference (techdocs.akamai.com/linode-api), on this machine and on a
// clock of the test's own. It writes down every call it gets.
//
// there(host) is what one sees of the machine from outside: nothing for six minutes, then an answer; and when
// its commit tag changes it goes away at its next look (once a minute) for twenty seconds, as follow.sh does.
//
// faults: rate (this many first calls get 429), denied (a pattern of calls answered 403), cards (the only kind
// of network card this account takes), full (no free machine of the type), deaf (the machine never takes a new
// tag), dark (it never answers), limit (a new account that may not make machines yet), odd (a pattern of calls
// answered with a page that is no JSON), lost (a pattern of calls that are done, but the line breaks before the
// answer), late (such a one, or an odd one, is done only after so many ms), down (no line at all until this moment
// of the clock), busy (so many first deletions are refused), slow (a machine that never starts), bare ([a pattern
// of calls, how many of them are answered with {} and nothing in it]), behind (the list shows a new machine only
// after so many ms), held ([a pattern of calls, a function]: the first of them comes in when its promise is done).
import http from 'node:http';
import { clockOf } from './provider.mjs';

export async function linode({ clock = clockOf(), faults = {}, bearer = 'the-word-of-nobody' } = {}) {
  const calls = [];
  const machines = [];
  const walls = [];
  const events = [];
  let n = 41000;
  const iso = (t) => new Date(t).toISOString().slice(0, 19);
  const no = (status, reason, field) => ({ status, body: { errors: [{ reason, ...(field ? { field } : {}) }] } });
  const event = (action, m) => events.unshift({ id: n += 1, action, status: 'finished', created: iso(clock.at), entity: { id: m.id, type: 'linode', label: m.label } });
  // a machine as the API shows it at this moment
  const live = () => {
    for (const m of [...machines]) {
      if (m.at.gone !== null && clock.at - m.at.gone > 15000) machines.splice(machines.indexOf(m), 1);
      const age = faults.slow ? 0 : (clock.at - m.at.start) / 1000;
      m.status = m.at.gone !== null ? 'deleting' : age < 30 ? m.at.first : age < 50 ? 'booting' : 'running';
    }
  };
  const seen = ({ at, ...m }) => m;
  const start = (m, first) => Object.assign(m.at, { start: clock.at, first, up: clock.at + 360000, away: null });
  const page = (data) => ({ status: 200, body: { data, page: 1, pages: 1, results: data.length } });

  const waiting = [];                                // (calls that are done later: faults.late)
  const answer = (method, path, body) => {
    while (waiting.length && waiting[0].at <= clock.at) answer(...waiting.shift().call);
    live();
    const at = /^\/linode\/instances\/(\d+)(\/\w+)?$/.exec(path);
    const m = at && machines.find((x) => x.id === Number(at[1]));
    if (at && !m) return no(404, 'Not found');
    const wall = /^\/networking\/firewalls\/(\d+)(\/rules)?$/.exec(path);
    const w = wall && walls.find((x) => x.id === Number(wall[1]));
    if (wall && !w) return no(404, 'Not found');
    switch (`${method} ${path.replace(/\/\d+/, '/N')}`) {
      case 'GET /linode/instances': return page(machines.filter((x) => !(clock.at - x.at.made < faults.behind)).map(seen));
      case 'GET /networking/firewalls': return page(walls);
      case 'GET /account/events': return page(events);
      case 'GET /regions/in-bom-2/availability': return { status: 200, body: ['g7-dedicated-4-2', 'g6-standard-2', 'g7-dedicated-8-4', 'g7-dedicated-16-8'].map((plan) => ({ region: 'in-bom-2', plan, available: faults.full !== plan })) };
      case 'GET /linode/types/g7-dedicated-4-2': return { status: 200, body: { id: 'g7-dedicated-4-2', price: { hourly: 0.0645, monthly: 43 }, region_prices: [{ id: 'br-gru', hourly: 0.09, monthly: 60 }] } };
      case 'GET /linode/types/g6-standard-2': return { status: 200, body: { id: 'g6-standard-2', price: { hourly: 0.036, monthly: 24 }, region_prices: [] } };
      case 'GET /linode/types/g7-dedicated-8-4': return { status: 200, body: { id: 'g7-dedicated-8-4', price: { hourly: 0.129, monthly: 86 }, region_prices: [] } };
      case 'GET /linode/types/g7-dedicated-16-8': return { status: 200, body: { id: 'g7-dedicated-16-8', price: { hourly: 0.26, monthly: 173 }, region_prices: [] } };
      case 'POST /networking/firewalls': {
        if (walls.some((x) => x.label === body.label)) return no(400, 'Label must be unique', 'label');
        const x = { id: n += 7, status: 'enabled', created: iso(clock.at), entities: [], ...structuredClone(body) };
        Object.assign(x.rules, { version: 1, fingerprint: '997dd135', effective_rule_count: 1 });
        x.rules.inbound[0].description = null;
        walls.push(x);
        return { status: 200, body: x };
      }
      case 'PUT /networking/firewalls/N/rules':
        w.rules = { ...structuredClone(body), version: 2, fingerprint: '997dd136' };
        return { status: 200, body: w.rules };
      case 'DELETE /networking/firewalls/N':
        walls.splice(walls.indexOf(w), 1);
        return { status: 200, body: {} };
      case 'POST /linode/instances': {
        if (faults.limit) return no(400, 'Account Limit reached. Please open a support ticket.');
        if (faults.cards && body.interface_generation !== faults.cards) return no(400, `This account can only use ${faults.cards} interfaces.`, 'interface_generation');
        if (machines.some((x) => x.label === body.label)) return no(400, 'Label must be unique among your linodes', 'label');
        const on = body.firewall_id ?? body.interfaces[0].firewall_id;
        if (!walls.some((v) => v.id === on)) return no(400, 'firewall_id is not valid', 'firewall_id');
        const x = {
          id: n += 7, label: body.label, type: body.type, region: body.region, tags: body.tags, status: 'provisioning', created: iso(clock.at), has_user_data: true, specs: { vcpus: Number(body.type.split('-').at(-1)) }, ipv4: [`192.0.2.${77 + machines.length}`], ipv6: '2001:db8::77/128',
          interface_generation: body.interface_generation, at: { start: 0, made: clock.at, gone: null, text: body.metadata.user_data },
        };
        start(x, 'provisioning');
        machines.push(x);
        walls.find((v) => v.id === on).entities.push(body.interfaces ? { id: n += 1, type: 'linode_interface', parent_entity: { id: x.id, type: 'linode', label: x.label } } : { id: x.id, type: 'linode', label: x.label });
        event('linode_create', x);
        return { status: 200, body: { ...seen(x), ipv4: [] } };
      }
      case 'GET /linode/instances/N': return { status: 200, body: seen(m) };
      case 'GET /linode/instances/N/stats': return { status: 200, body: { title: 'x', data: { cpu: [[1, 2], [2, 6]], io: {}, netv4: { in: [[1, 1e6], [2, 3e6]], out: [[1, 5e6]] } } } };
      case 'PUT /linode/instances/N':
        if (!faults.deaf && body.tags.join() !== m.tags.join() && clock.at >= m.at.up) m.at.away = clock.at + 40000;
        m.tags = body.tags;
        event('linode_update', m);
        return { status: 200, body: seen(m) };
      case 'POST /linode/instances/N/rebuild':
        // (its reference has root_pass in the list of what must be there, though its words say that a key is enough)
        if (!/^.{11,128}$/.test(body.root_pass ?? '')) return no(400, 'root_pass is required', 'root_pass');
        m.at.text = body.metadata.user_data;
        start(m, 'rebuilding');
        event('linode_rebuild', m);
        return { status: 200, body: { ...seen(m), status: 'rebuilding' } };
      case 'DELETE /linode/instances/N':
        if (faults.busy > 0) {
          faults.busy -= 1;
          return no(400, 'Linode busy.');
        }
        m.at.gone = clock.at;
        for (const x of walls) x.entities = x.entities.filter((e) => e.id !== m.id && e.parent_entity?.id !== m.id);
        return { status: 200, body: {} };
      default: return no(404, 'Not found');
    }
  };

  const server = http.createServer(async (req, res) => {
    let text = '';
    for await (const part of req) text += part;
    const u = new URL(req.url, 'http://127.0.0.1');
    const body = text ? JSON.parse(text) : undefined;
    if (clock.at < faults.down) return req.socket.destroy();
    calls.push({ method: req.method, path: u.pathname, query: u.search, authorization: req.headers.authorization, body });
    if (faults.held?.[0].test(`${req.method} ${u.pathname}`)) {
      const [, comes] = faults.held;
      delete faults.held;
      await comes();
    }
    if (faults.lost?.test(`${req.method} ${u.pathname}`)) {
      if (faults.late) waiting.push({ at: clock.at + faults.late, call: [req.method, u.pathname, body] });
      else answer(req.method, u.pathname, body);
      delete faults.lost;
      return req.socket.destroy();
    }
    const say = ({ status, body: b, headers = {} }) => {
      res.writeHead(status, { 'content-type': 'application/json', ...headers });
      res.end(JSON.stringify(b));
    };
    if (faults.rate > 0) {
      faults.rate -= 1;
      return say({ ...no(429, 'Too many requests'), headers: { 'retry-after': '11' } });
    }
    if (req.headers.authorization !== `Bearer ${bearer}`) return say(no(401, 'Invalid Token'));
    if (faults.bare?.[0].test(`${req.method} ${u.pathname}`) && faults.bare[1]-- > 0) return say({ status: 200, body: {} });
    if (faults.odd?.test(`${req.method} ${u.pathname}`)) {
      if (faults.late) waiting.push({ at: clock.at + faults.late, call: [req.method, u.pathname, body] });
      res.writeHead(200, { 'content-type': 'text/html' });
      return res.end('<html>Please sign in to this network</html>');
    }
    if (faults.denied?.test(`${req.method} ${u.pathname}`)) return say(no(403, 'Unauthorized'));
    return say(answer(req.method, u.pathname, body));
  });
  await new Promise((r) => server.listen(0, '127.0.0.1', r));
  return {
    api: `http://127.0.0.1:${server.address().port}`, clock, calls, machines, walls, faults, bearer,
    stop: () => {
      server.closeAllConnections();
      server.close();
    },
    changes: () => calls.filter((c) => c.method !== 'GET').map((c) => `${c.method} ${c.path.replace(/\/\d+/, '/N')}`),
    there: async (host) => {
      live();
      const m = machines.find((x) => host === `${x.ipv4[0].replaceAll('.', '-')}.ip.linodeusercontent.com`);
      if (!m || faults.dark || clock.at < m.at.up) return false;
      return !(m.at.away !== null && clock.at >= m.at.away && clock.at < m.at.away + 20000);
    },
  };
}
