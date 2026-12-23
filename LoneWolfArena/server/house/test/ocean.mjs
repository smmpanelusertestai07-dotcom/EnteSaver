// A stand-in for DigitalOcean's API, for the tests of ../digitalocean.mjs: the calls that tool may make, with the names, forms
// and states of the official reference (docs.digitalocean.com/reference/api, generated 22 Dec 2026), on this computer and on a
// clock of the test's own. It writes down every call it gets.
//
// A machine is "new" for forty seconds, then "active"; its address answers six minutes after its start, once it is on it.
//
// faults: rate (this many first calls get 429), denied (a pattern of calls answered 403), lost (a pattern of calls: the first of
// them is done, but the line breaks before the answer), cut (this many changes are taken, then the line is dead), most (more
// cores than this the account may not have: 422), dark (the machine never answers), late (the list shows a new machine only
// after so many ms), odd (a pattern of calls answered with a page that is no JSON), tired (a line that has carried one call is
// closed when a second one comes on it, as a server does that waited too long for it).
import http from 'node:http';
import { clockOf } from '../../world/test/provider.mjs';

const BLR = ['blr1', 'nyc3'];
const SIZES = [
  ['s-4vcpu-8gb', 4, 8192, 48, 5, BLR, 'Basic'], ['c-2', 2, 4096, 42, 4, BLR, 'CPU-Optimized'], ['c-4-intel', 4, 8192, 109, 5, BLR, 'CPU-Optimized'], ['c-4', 4, 8192, 84, 5, BLR, 'CPU-Optimized'],
  ['g-4vcpu-16gb', 4, 16384, 126, 5, BLR, 'General Purpose'], ['c-8', 8, 16384, 168, 6, BLR, 'CPU-Optimized'], ['c-2-else', 2, 4096, 20, 4, ['nyc3'], 'CPU-Optimized'], ['c-4-gone', 4, 8192, 60, 5, BLR, 'CPU-Optimized', false],
].map(([slug, vcpus, memory, price_monthly, transfer, regions, description, available = true]) => ({ slug, vcpus, memory, price_monthly, price_hourly: price_monthly / 672, transfer, regions, description, available, disk: 50 }));

export async function ocean({ clock = clockOf(), faults = {}, bearer = 'the-word-of-nobody', account = {}, balance = {} } = {}) {
  const calls = [];
  const [droplets, ips, keys, checks] = [[], [], [], []];
  let n = 41230000;
  const uuid = () => `5a4981aa-9653-4bd1-bef5-${String(n += 1).padStart(12, '0')}`;
  const no = (status, id, message) => ({ status, body: { id, message, request_id: uuid() } });
  const page = (key, all) => ({ status: 200, body: { [key]: all, links: {}, meta: { total: all.length } } });
  const seen = ({ at, ...x }) => ({ ...x, status: at.off ? 'off' : clock.at - at.start < 40000 ? 'new' : 'active' });
  const well = (m) => m && !faults.dark && !m.at.off && clock.at - m.at.start >= 360000 && ips.some((i) => i.on === m.id);
  const address = ({ on, ...x }) => ({ ...x, droplet: on === null ? null : seen(droplets.find((m) => m.id === on)) });

  const answer = (method, path, body) => {
    const [, kind, which, then] = /^(\/droplets|\/reserved_ips|\/account\/keys|\/uptime\/checks)(?:\/([^/]+))?(\/\w+)?$/.exec(path) ?? [];
    const of = { '/droplets': droplets, '/reserved_ips': ips, '/account/keys': keys, '/uptime/checks': checks }[kind];
    const it = which && of.find((x) => String(x.id ?? x.ip) === which);
    if (which && !it) return no(404, 'not_found', 'The resource you were accessing could not be found.');
    switch (`${method} ${kind ?? path}${which ? '/N' : ''}${then ?? ''}`) {
      case 'GET /account': return { status: 200, body: { account: { droplet_limit: 10, floating_ip_limit: 3, email: 'owner@example.com', email_verified: true, name: 'Somebody', uuid: uuid(), status: 'active', status_message: '', ...account } } };
      case 'GET /customers/my/balance': return { status: 200, body: { month_to_date_balance: '-41.20', account_balance: '-50.00', month_to_date_usage: '8.80', generated_at: new Date(clock.at).toISOString(), ...balance } };
      case 'GET /sizes': return page('sizes', SIZES);
      case 'GET /droplets': return page('droplets', droplets.filter((m) => !(clock.at - m.at.made < (faults.late ?? 0))).map(seen));
      case 'GET /reserved_ips': return page('reserved_ips', ips.map(address));
      case 'GET /account/keys': return page('ssh_keys', keys);
      case 'GET /uptime/checks': return page('checks', checks.map(({ alerts, ...c }) => c));
      case 'POST /account/keys': {
        if (keys.some((k) => k.public_key === body.public_key)) return no(422, 'unprocessable_entity', 'SSH Key is already in use on your account');
        keys.push({ id: n += 1, fingerprint: '3b:16:bf', name: body.name, public_key: body.public_key });
        return { status: 201, body: { ssh_key: keys.at(-1) } };
      }
      case 'DELETE /account/keys/N': case 'DELETE /uptime/checks/N':
        of.splice(of.indexOf(it), 1);
        return { status: 204 };
      case 'POST /reserved_ips':
        ips.push({ ip: `203.0.113.${7 + ips.length}`, region: { slug: body.region }, locked: false, on: null });
        return { status: 202, body: { reserved_ip: address(ips.at(-1)) } };
      case 'POST /reserved_ips/N/actions': {
        const m = droplets.find((x) => x.id === body.droplet_id);
        if (!m || seen(m).status === 'new') return no(422, 'unprocessable_entity', 'Droplet already has a pending event.');
        it.on = m.id;
        return { status: 201, body: { action: { id: n += 1, status: 'in-progress', type: 'assign_ip' } } };
      }
      case 'DELETE /reserved_ips/N':
        if (it.on !== null) return no(422, 'unprocessable_entity', 'The reserved IP is assigned.');
        ips.splice(ips.indexOf(it), 1);
        return { status: 204 };
      case 'POST /droplets': {
        const s = SIZES.find((x) => x.slug === body.size);
        if (!body.ssh_keys?.every((k) => keys.some((x) => x.id === k)) || !body.ssh_keys.length) return no(422, 'unprocessable_entity', 'ssh_keys is not valid');
        if (s.vcpus > (faults.most ?? 99)) return no(422, 'unprocessable_entity', 'This size is currently restricted. Please open a ticket if you would like to request access.');
        droplets.push({
          id: n += 11, name: body.name, size_slug: s.slug, size: s, vcpus: s.vcpus, region: { slug: body.region }, created_at: new Date(clock.at).toISOString(),
          at: { made: clock.at, start: clock.at, off: false, body },
        });
        return { status: 202, body: { droplet: seen(droplets.at(-1)), links: { actions: [] } } };
      }
      case 'GET /droplets/N': return { status: 200, body: { droplet: seen(it) } };
      case 'POST /droplets/N/actions':
        Object.assign(it.at, { off: false, start: clock.at });
        return { status: 201, body: { action: { id: n += 1, status: 'in-progress', type: body.type } } };
      case 'DELETE /droplets/N':
        for (const i of ips) if (i.on === it.id) i.on = null;
        droplets.splice(droplets.indexOf(it), 1);
        return { status: 204 };
      case 'POST /uptime/checks':
        checks.push({ id: uuid(), ...body, alerts: [] });
        return { status: 201, body: { check: checks.at(-1) } };
      case 'GET /uptime/checks/N/state': {
        const host = /^https:\/\/([^/]+)/.exec(it.target)[1];
        const i = ips.find((x) => host === `${x.ip.replaceAll('.', '-')}.sslip.io`) ?? ips.find((x) => x.on !== null);
        const status = well(droplets.find((m) => m.id === i?.on)) ? 'UP' : 'DOWN';
        return { status: 200, body: { state: { regions: Object.fromEntries(it.regions.map((r) => [r, { status, thirty_day_uptime_percentage: 99.9 }])), previous_outage: null } } };
      }
      case 'GET /uptime/checks/N/alerts': return page('alerts', it.alerts);
      case 'POST /uptime/checks/N/alerts':
        it.alerts.push({ id: uuid(), ...body });
        return { status: 201, body: { alert: it.alerts.at(-1) } };
      default: return no(404, 'not_found', 'The resource you were accessing could not be found.');
    }
  };

  const lines = new WeakSet();
  const server = http.createServer(async (req, res) => {
    if (faults.tired && lines.has(req.socket)) return req.socket.destroy();
    lines.add(req.socket);
    let text = '';
    for await (const p of req) text += p;
    const u = new URL(req.url, 'http://127.0.0.1');
    const [body, call] = [text ? JSON.parse(text) : undefined, `${req.method} ${u.pathname}`];
    const say = ({ status, body: b, headers = {} }) => {
      res.writeHead(status, { 'content-type': 'application/json', ...headers });
      res.end(b === undefined ? undefined : JSON.stringify(b));
    };
    if (faults.cut <= 0) return req.socket.destroy();
    if (req.method !== 'GET' && faults.cut > 0) faults.cut -= 1;
    calls.push({ call, query: u.search, body });
    if (faults.rate > 0) {
      faults.rate -= 1;
      return say({ ...no(429, 'too_many_requests', 'API rate limit exceeded.'), headers: { 'retry-after': '7' } });
    }
    if (req.headers.authorization !== `Bearer ${bearer}`) return say(no(401, 'unauthorized', 'Unable to authenticate you'));
    if (faults.denied?.test(call)) return say(no(403, 'forbidden', 'You are not authorized to perform this operation'));
    if (faults.odd?.test(call)) return res.writeHead(200, { 'content-type': 'text/html' }).end('<html>Sign in to this network</html>');
    const said = answer(req.method, u.pathname, body);
    if (faults.lost?.test(call)) {
      delete faults.lost;
      return req.socket.destroy();
    }
    return say(said);
  });
  await new Promise((r) => server.listen(0, '127.0.0.1', r));
  return {
    api: `http://127.0.0.1:${server.address().port}`, clock, calls, faults, bearer, droplets, ips, keys, checks,
    stop: () => {
      server.closeAllConnections();
      server.close();
    },
    changes: () => calls.filter((c) => !c.call.startsWith('GET')).map((c) => c.call.replace(/\/(?:\d[\d.]*|[0-9a-f-]{36})(?=\/|$)/g, '/N')),
  };
}
