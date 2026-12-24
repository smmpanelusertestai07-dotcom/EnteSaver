// A stand-in for Microsoft's login and its Resource Manager, for the tests of ../azure.mjs: the calls that
// tool may make, with the names, forms, headers and states of the official reference pages (Compute
// 2025-04-01, Network 2026-03-01, Monitor 2023-10-01, "Track asynchronous Azure operations"), on this
// machine and on a clock of the test's own. It writes down every call it gets.
//
// The machine it makes is a folder (folder.mjs): the start-up text it was sent is laid out there and its
// setup.sh really runs, and what comes by Run Command really runs there too, through sh, with its output
// cut to the last 4,096 characters as the real one does.
//
// faults: login (an AADSTS number), rate (this many first calls get 429), refuse ({size: 'size' | 'absent' |
// 'quota' | 'allocation' | 'policy' | 'region'}), denied (a pattern of calls answered 403), slow (seconds an
// operation takes), stuck (a pattern: its operation never ends), fail (a pattern: its operation ends
// "Failed"), busy (this many first Run Commands get 409), mute (this many first Run Commands fail, or all of
// one name), setup (this many first runs of setup.sh fail), never (the start-up text does not begin), bad (a
// part that does not come up), ends (a part that ends in an error after each start, and what waits for it
// waits), mends (seconds after which that part gets through all the same), empty (the update loses the
// database), taken (this many first names are somebody's), keeps (a machine that goes leaves its disk behind),
// waits (seconds until the check ends: a certificate that is long in coming), odd (a pattern of calls answered
// with a page that is no JSON), played (how many matches there are by now: the world writes that down when it
// changed).
import { spawnSync } from 'node:child_process';
import { chmodSync, existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import http from 'node:http';
import { join } from 'node:path';
import { STATE } from '../cloudinit.mjs';
import { machineOf } from './folder.mjs';
import { clockOf } from './provider.mjs';

const guid = (n) => `00000000-0000-4000-8000-${String(n).padStart(12, '0')}`;
export const SUB = guid(1);
export const TENANT = guid(2);
export const APP = guid(3);
export const WORD = 'not~a.real_secret-1';
export const IP = '192.0.2.44';

const CODES = {
  size: [409, 'SkuNotAvailable', (size) => `The requested VM size for resource 'Following SKUs have failed for Capacity Restrictions: ${size}' is currently not available in location 'centralindia'. Please try another size or deploy to a different location or different zone. See https://aka.ms/azureskunotavailable for details.`],
  absent: [400, 'InvalidParameter', (size) => `The requested VM size ${size} is not available in the current region. The sizes available in the current region are: Standard_B2als_v2, Standard_D2als_v6. Find out more on the available VM sizes in each region at https://aka.ms/azure-regions.`],
  quota: [409, 'OperationNotAllowed', (size) => `Operation could not be completed as it results in exceeding approved ${size.replace(/_D\d+als_/, 'Dals').replace(/^S/, 's')}Family Cores quota. Additional details - Deployment Model: Resource Manager, Location: centralindia, Current Limit: 0, Current Usage: 0, Additional Required: 2, (Minimum) New Limit Required: 2. Submit a request for Quota increase at https://aka.ms/ProdportalCRP/ by specifying parameters listed in the 'Details' section for deployment to succeed.`],
  policy: [403, 'RequestDisallowedByPolicy', () => 'Resource \'world-machine\' was disallowed by policy.'],
  region: [403, 'RequestDisallowedByAzure', () => 'Resource \'world-machine\' was disallowed by Azure: The selected region is currently not accepting new customers.'],
};

export async function azure({ clock = clockOf(), faults = {}, free = false, subscriptions = [{ subscriptionId: SUB, state: 'Enabled', subscriptionPolicies: { spendingLimit: free ? 'On' : 'Off' } }], group = 'wolf-world', region = 'centralindia', proxy = false, accounts = 2 } = {}) {
  const calls = [];
  const said = [];                                    // what the scripts of Run Command said
  const things = new Map();                           // the path in small letters -> the thing
  const operations = new Map();
  const tokens = new Map();                           // token -> when it ends
  let n = 100;
  const RG = `/subscriptions/${SUB}/resourceGroups/${group}`;
  const at = (path) => things.get(path.toLowerCase());
  const vmPath = `${RG}/providers/Microsoft.Compute/virtualMachines/world-machine`;
  const problem = (status, code, message) => ({ status, body: { error: { code, message } } });
  const iso = (t) => new Date(t).toISOString();

  // ---- the machine: a folder, and what its programs say at this moment of the clock
  const birth = (text) => {
    const m = machineOf(text);
    const d = join(m.root, 'docker');
    mkdirSync(d);
    const stub = (name, body) => {
      writeFileSync(join(m.root, 'bin', name), `#!/bin/bash\necho "${name} $*" >>'${m.root}/calls'\ncd '${d}'\n${body}\n`);
      chmodSync(join(m.root, 'bin', name), 0o755);
    };
    stub('docker', `[ -e ../docker.there ] || exit 1
case "$*" in
  'ps -aq '*) cat id ;;
  'ps -a '*) cat ps ;;
  'inspect '*) echo 2026-12-22T09:09:09Z ;;
  'logs --since '*) cat log.check ;;
  'stats '*) echo 'world 1.50%, 180MiB / 3.8GiB' ;;
  *' logs '*) for s in code npm world match front check; do case "$*" in *" $s") cat log.$s; exit ;; esac; done; cat log.* ;;
  *' stop') : >stopped ;;
  *' rm -sf fill') rm -f fill ;;
  *' up -d '*) rm -f stopped; ! grep -q '^COMPOSE_PROFILES=fill$' '${join(m.root, 'opt/world/world.env')}' || : >fill ;;
esac`);
    stub('journalctl', 'echo "E: Could not get lock /var/lib/dpkg/lock-frontend"');
    stub('cloud-init', 'echo "status: error"');
    return { ...m, begun: clock.at, again: false, ran: null, up: null, born: '2026-12-22 09:10', failures: faults.setup ?? 0 };
  };
  const live = (m) => {
    const age = (clock.at - m.begun) / 1000;
    const state = (s) => writeFileSync(join(m.root, STATE), `${s}\n`);
    if (!faults.never && m.ran !== m.begun && age >= (m.again ? 5 : 40)) {
      if (age < (m.again ? 25 : 160)) state(m.again ? '7 the images' : '3 Docker, its packages');
      else if (m.failures > 0) {
        m.failures -= 1;
        state('FAILED at: 3 Docker, its packages');
      } else {
        const r = m.run();
        if (r.code !== 0) throw new Error(`setup.sh: ${r.said}`);
        m.ran = m.begun;
        m.up = clock.at;
      }
    }
    const env = existsSync(join(m.root, 'opt/world/world.env')) ? m.read('/opt/world/world.env') : '';
    const v = (k) => new RegExp(`^${k}=(.*)$`, 'm').exec(env)?.[1] ?? '';
    const put = (name, text) => writeFileSync(join(m.root, 'docker', name), text);
    const up = m.up === null ? -1 : (clock.at - m.up) / 1000;
    const parts = up < 0 ? [] : [['code', 5], ['npm', 20], ['world', 35], ['match', 30], ['front', 10], ['check', faults.ends && !faults.mends ? 600 : faults.waits ?? (faults.mends ?? 0) + 60]];
    // (the code comes first, then its packages, and until both are there the others, the check too, only wait)
    const ends = up >= (faults.mends ?? Infinity) ? undefined : faults.ends;
    const waits = (name) => ends === 'code' || (ends === 'npm' && name !== 'code');
    put('id', parts.length ? 'c0ffee\n' : '');
    put('ps', parts.map(([name, s]) => {
      const lasts = ['world', 'match', 'front'].includes(name);
      const failed = faults.bad === name || ((faults.bad ?? ends) && name === 'check');
      if (ends === name) return `part ${name}|restarting|Restarting (1) 5 seconds ago\n`;
      if (waits(name)) return `part ${name}|running|Up ${Math.round(up)} seconds${lasts ? ' (health: starting)' : ''}\n`;
      if (lasts && existsSync(join(m.root, 'docker/stopped'))) return `part ${name}|exited|Exited (0) 2 seconds ago\n`;
      if (!lasts) return `part ${name}|${up >= s ? 'exited' : 'running'}|${up >= s ? `Exited (${failed ? 1 : 0}) 2 seconds ago` : 'Up 3 seconds'}\n`;
      return `part ${name}|running|Up ${Math.round(up)} seconds (${failed ? 'unhealthy' : up >= s ? 'healthy' : 'health: starting'})\n`;
    }).join('') + (parts.length && existsSync(join(m.root, 'docker/fill')) ? 'part fill|running|Up 3 seconds\n' : ''));
    put('log.code', 'code: the commit is in place\n');
    put('log.npm', 'npm: done\n');
    put('log.world', up >= 35 ? `world: ready: money off, database of ${m.born} UTC (20 migrations, 0 new), ${accounts} accounts, 3 matches\n${faults.played ? `world: now: database of ${m.born} UTC, ${accounts} accounts, ${faults.played} matches\n` : ''}` : 'world: starting\n');
    put('log.match', 'match: up\n');
    // (a program that says too much: the tool still shows none of it)
    put('log.front', `an error about ${v('HOST')} at ${IP} and ${v('GATE')}\n`);
    if (ends) put(`log.${ends}`, `${Array.from({ length: 9 }, (_, i) => `an older line ${i}\n`).join('')}this is why, ${v('GATE')}\n`);
    put('log.check', `PASS  the world answers  (after 4 s)\n${faults.bad ? 'NOT GOOD: the world is not there' : 'THE WORLD IS GOOD in 20 s'}\n`);
  };
  const run = (m, script) => {
    live(m);
    const file = join(m.root, 'script.sh');
    writeFileSync(file, `${script.join('\n')}\n`);
    writeFileSync(join(m.root, 'calls'), '');
    const r = spawnSync('sh', [file], { encoding: 'utf8', env: { PATH: `${join(m.root, 'bin')}:/usr/bin:/bin`, ROOT: m.root } });
    if (readFileSync(join(m.root, 'calls'), 'utf8').includes('systemctl restart --no-block world.service')) {
      Object.assign(m, { begun: clock.at, again: true, up: null, ...(faults.empty ? { born: '2026-12-22 11:11' } : {}) });
    }
    said.push(r.stdout);
    return { value: [{ code: 'ProvisioningState/succeeded', level: 'Info', displayStatus: 'Provisioning succeeded', message: `Enable succeeded: \n[stdout]\n${r.stdout.slice(-4096)}\n[stderr]\n${r.stderr.slice(-4096)}` }] };
  };

  // ---- long operations: { status, headers } of the call that began one
  const begin = (what, kind, seconds, { status = 202, body = null, error = null, end = () => {} } = {}) => {
    const id = guid(n += 1);
    const failed = error ?? (faults.fail?.test(what) ? { code: 'InternalServerError', message: 'An error occurred.' } : null);
    operations.set(id, { at: clock.at, takes: faults.stuck?.test(what) ? Infinity : (faults.slow ?? seconds) * 1000, error: failed, end, output: undefined, over: false });
    const url = `${api}/subscriptions/${SUB}/providers/Microsoft.${kind}/locations/centralindia/operations/${id}`;
    const q = 'api-version=2025-04-01&t=639000000000000000&c=MIIH&s=abc-_1&h=xyz';
    return {
      status, body,
      headers: { 'retry-after': '10', 'azure-asyncoperation': `${url}?p=1&${q}`, ...(kind === 'Compute' && status === 202 ? { location: `${url}?p=1&monitor=true&${q}` } : {}) },
    };
  };
  // (it ends when its time is over, whether somebody asks about it or not)
  const passed = () => {
    for (const o of operations.values()) {
      if (o.over || clock.at - o.at < o.takes) continue;
      o.over = true;
      if (!o.error) o.output = o.end();
    }
  };
  const seen = (id, monitor) => {
    const o = operations.get(id);
    if (!o) return problem(404, 'NotFound', 'No such operation.');
    if (clock.at - o.at < o.takes) return monitor ? { status: 202, body: null, headers: { 'retry-after': '10' } } : { status: 200, body: { startTime: iso(o.at), status: 'InProgress', name: id }, headers: { 'retry-after': '10' } };
    if (monitor) return { status: 200, body: o.output ?? null };
    return { status: 200, body: { startTime: iso(o.at), endTime: iso(o.at + o.takes), status: o.error ? 'Failed' : 'Succeeded', name: id, ...(o.error ? { error: o.error } : {}), ...(o.output ? { properties: { output: o.output } } : {}) } };
  };

  const NET = `${RG}/providers/Microsoft.Network`.toLowerCase();
  const used = {                                      // what may not go while something else is there
    [`${NET}/networkinterfaces/world-card`]: [vmPath, 'NicInUse'],
    [`${NET}/publicipaddresses/world-address`]: [`${NET}/networkinterfaces/world-card`, 'PublicIPAddressCannotBeDeleted'],
    [`${NET}/virtualnetworks/world-network`]: [`${NET}/networkinterfaces/world-card`, 'InUseSubnetCannotBeDeleted'],
    [`${NET}/networksecuritygroups/world-firewall`]: [`${NET}/networkinterfaces/world-card`, 'InUseNetworkSecurityGroupCannotBeDeleted'],
  };
  const answer = (method, path, query, body) => {
    passed();
    const key = path.toLowerCase();
    if (path === '/subscriptions') return { status: 200, body: { value: subscriptions } };
    // (Microsoft's page of the states: in these two everything can be done, else only looking and deleting)
    if (!/^(?:GET|DELETE)$/.test(method) && !['Enabled', 'PastDue'].includes(subscriptions.find((s) => s.subscriptionId === SUB)?.state)) {
      return problem(409, 'ReadOnlyDisabledSubscription', `The subscription '${SUB}' is disabled and therefore marked as read only. You cannot perform any write actions on this subscription until it is re-enabled.`);
    }
    const op = /\/locations\/centralindia\/operations\/([0-9a-f-]+)$/.exec(path);
    if (op) return seen(op[1], query.get('monitor') === 'true');
    if (!key.startsWith(RG.toLowerCase())) return /\/resourcegroups\//.test(key) ? problem(404, 'ResourceGroupNotFound', 'Resource group could not be found.') : problem(404, 'NotFound', 'nothing of this name');
    if (key === RG.toLowerCase()) return { status: 200, body: { id: RG, name: group, location: region, properties: { provisioningState: 'Succeeded' } } };
    if (key.endsWith('/providers/microsoft.compute/virtualmachines')) return { status: 200, body: { value: [...things.values()].filter((t) => t.type === 'Microsoft.Compute/virtualMachines') } };
    const vm = at(vmPath);
    if (key.endsWith('/providers/microsoft.insights/metrics')) {
      const metric = (name, data) => ({ name: { value: name }, timeseries: [{ data }] });
      return { status: 200, body: { value: [
        metric('Percentage CPU', [{ timeStamp: iso(clock.at), average: 4, maximum: 30 }, { timeStamp: iso(clock.at), average: 6, maximum: 81.5 }, { timeStamp: iso(clock.at) }]),
        metric('Available Memory Bytes', [{ timeStamp: iso(clock.at), minimum: 2.5 * 2 ** 30 }]), metric('Network In Total', [{ total: 1.5e9 }]), metric('Network Out Total', [{ total: 2.5e9 }]),
      ] } };
    }
    if (method === 'POST') {
      if (!vm) return problem(404, 'ResourceNotFound', 'The machine was not found.');
      const power = (to, end) => begin(path, 'Compute', 40, { end: () => {
        vm.properties.instanceView.statuses[1].code = `PowerState/${to}`;
        end();
      } });
      if (key.endsWith('/deallocate')) return power('deallocated', () => writeFileSync(join(vm.machine.root, STATE), ''));
      if (key.endsWith('/start')) return power('running', () => Object.assign(vm.machine, { begun: clock.at, again: true, up: null }));
      if (vm.properties.instanceView.statuses[1].code !== 'PowerState/running') return problem(409, 'OperationNotAllowed', 'The operation requires the VM to be running (or set to run).');
      if (faults.busy > 0) {
        faults.busy -= 1;
        return problem(409, 'Conflict', 'Run command extension execution is in progress. Please wait for completion before invoking a run command.');
      }
      const mute = typeof faults.mute === 'string' ? body.script[1].endsWith(`: ${faults.mute}`) : faults.mute > 0;
      if (mute && faults.mute > 0) faults.mute -= 1;
      return begin(path, 'Compute', 20, { end: () => run(vm.machine, body.script), error: mute ? { code: 'VMAgentStatusCommunicationError', message: 'VM has not reported status for VM agent or extensions.' } : null });
    }
    if (method === 'GET') return at(path) ? { status: 200, body: { ...at(path), machine: undefined } } : problem(404, 'ResourceNotFound', 'The Resource was not found. For more details please go to https://aka.ms/ARMResourceNotFoundFix');
    if (method === 'DELETE') {
      if (!at(path)) return { status: 204, body: null };
      const by = used[key];
      if (by && at(by[0])) return problem(400, by[1], 'It is in use.');
      if (!key.includes('microsoft.compute')) return begin(path, 'Network', 5, { end: () => void things.delete(key) });
      if (key.includes('/disks/')) return begin(path, 'Compute', 10, { end: () => void things.delete(key) });
      return begin(path, 'Compute', 45, { end: () => {
        things.delete(key);
        things.delete(`${NET}/networkinterfaces/world-card`);
        if (!faults.keeps) things.delete(`${RG}/providers/Microsoft.Compute/disks/world-disk`.toLowerCase());
      } });
    }
    // PUT
    const name = path.split('/').at(-1);
    const type = path.split('/providers/')[1].split('/').slice(0, 2).join('/');
    const fresh = !at(path);
    const thing = { id: path, name, type, ...structuredClone(body) };
    thing.properties.provisioningState = 'Creating';
    const ready = () => {
      thing.properties.provisioningState = 'Succeeded';
    };
    if (type === 'Microsoft.Network/publicIPAddresses') {
      if (faults.taken > 0) {
        faults.taken -= 1;
        return problem(400, 'DnsRecordInUse', 'DNS record is already used by another public IP.');
      }
      things.set(key, thing);
      return begin(path, 'Network', 4, { status: 201, body: thing, end: () => {
        ready();
        thing.properties.ipAddress = IP;
        thing.properties.dnsSettings.fqdn = `${body.properties.dnsSettings.domainNameLabel}.centralindia.cloudapp.azure.com`;
      } });
    }
    if (type !== 'Microsoft.Compute/virtualMachines') {
      things.set(key, thing);
      return begin(path, 'Network', 4, { status: fresh ? 201 : 200, body: thing, end: ready });
    }
    const size = body.properties.hardwareProfile.vmSize;
    const no = faults.refuse?.[size];
    if (no && no !== 'allocation') return problem(CODES[no][0], CODES[no][1], CODES[no][2](size));
    if (!at(body.properties.networkProfile.networkInterfaces[0].id)) return problem(400, 'InvalidResourceReference', 'The network card is not there.');
    const disk = `${RG}/providers/Microsoft.Compute/disks/${body.properties.storageProfile.osDisk.name}`;
    if (at(disk)) return problem(409, 'ConflictingUserInput', 'Disk already exists.');
    things.set(key, thing);
    things.set(disk.toLowerCase(), { id: disk, name: 'world-disk', type: 'Microsoft.Compute/disks', tags: body.tags });
    thing.properties.instanceView = { statuses: [{ code: 'ProvisioningState/creating' }, { code: 'PowerState/starting' }] };
    if (no) {
      thing.properties.provisioningState = 'Failed';
      return begin(path, 'Compute', 30, { status: 201, body: thing, error: { code: 'AllocationFailed', message: 'Allocation failed. We do not have sufficient capacity for the requested VM size in this region.' } });
    }
    return begin(path, 'Compute', 50, { status: 201, body: thing, end: () => {
      ready();
      delete thing.properties.osProfile.customData;     // (never given back)
      thing.properties.instanceView.statuses = [{ code: 'ProvisioningState/succeeded' }, { code: 'PowerState/running', displayStatus: 'VM running' }];
      Object.defineProperty(thing, 'machine', { value: birth(Buffer.from(body.properties.osProfile.customData, 'base64').toString()), enumerable: false });
    } });
  };

  const server = http.createServer(async (req, res) => {
    let text = '';
    for await (const part of req) text += part;
    const u = new URL(req.url, 'http://127.0.0.1');
    const say = ({ status, body = null, headers = {} }) => {
      res.writeHead(status, { 'content-type': 'application/json; charset=utf-8', ...headers });
      res.end(body === null ? '' : JSON.stringify(body));
    };
    const authorization = req.headers.authorization ?? '';
    if (u.pathname === `/${TENANT}/oauth2/v2.0/token`) {
      const form = Object.fromEntries(new URLSearchParams(text));
      calls.push({ method: 'LOGIN', path: u.pathname, authorization, form });
      const known = authorization === `Basic ${Buffer.from(`${encodeURIComponent(APP)}:${encodeURIComponent(WORD)}`).toString('base64')}` || proxy;
      const code = faults.login ?? (known ? null : 7000215);
      if (code) return say({ status: 401, body: { error: 'invalid_client', error_description: `AADSTS${code}: words with an id in them, '${APP}'. Trace ID: ${guid(9)}`, error_codes: [code], trace_id: guid(9), correlation_id: guid(8) } });
      const token = `eyJ0.${Buffer.from(`token ${n += 1}`).toString('base64url')}.sig`;
      tokens.set(token, clock.at + 3599000);
      return say({ status: 200, body: { token_type: 'Bearer', expires_in: 3599, ext_expires_in: 3599, access_token: token } });
    }
    const body = text ? JSON.parse(text) : undefined;
    calls.push({ method: req.method, path: u.pathname, query: u.search, authorization, body, at: clock.at });
    if (faults.rate > 0) {
      faults.rate -= 1;
      return say({ ...problem(429, 'TooManyRequests', 'The server rejected the request because too many requests have been received.'), headers: { 'retry-after': '17' } });
    }
    const ends = tokens.get(authorization.replace(/^Bearer /, ''));
    if (!ends || clock.at >= ends) return say(problem(401, ends ? 'ExpiredAuthenticationToken' : 'InvalidAuthenticationToken', 'The access token is not good.'));
    if (faults.odd?.test(`${req.method} ${u.pathname}`)) {
      res.writeHead(200, { 'content-type': 'text/html' });
      return res.end('<html>Please sign in to this network</html>');
    }
    if (faults.denied?.test(`${req.method} ${u.pathname}`)) return say(problem(403, 'AuthorizationFailed', `The client '${APP}' with object id '${guid(7)}' does not have authorization to perform action 'Microsoft.Network/networkSecurityGroups/write' over scope '${u.pathname}' or the scope is invalid. If access was recently granted, please refresh your credentials.`));
    return say(answer(req.method, u.pathname, u.searchParams, body));
  });
  await new Promise((r) => server.listen(0, '127.0.0.1', r));
  const api = `http://127.0.0.1:${server.address().port}`;
  return {
    api, clock, calls, said, things, faults, RG, tokens,
    stop: () => {
      server.closeAllConnections();
      server.close();
    },
    /** The calls that change something, short. */
    changes: () => calls.filter((c) => ['PUT', 'DELETE', 'POST'].includes(c.method) && !c.path.endsWith('/runCommand')).map((c) => `${c.method} ${c.path.split('/').at(-1)}`),
    scripts: () => calls.filter((c) => c.path.endsWith('/runCommand')).map((c) => c.body.script[1].replace('# world/azure.mjs: ', '')),
    vm: () => at(vmPath),
    /** One of the machine's variables. */
    env: (k) => new RegExp(`^${k}=(.*)$`, 'm').exec(at(vmPath).machine.read('/opt/world/world.env'))?.[1],
    put: (path, thing) => things.set(`${RG}${path}`.toLowerCase(), { id: `${RG}${path}`, name: path.split('/').at(-1), type: path.split('/providers/')[1].split('/').slice(0, 2).join('/'), ...thing }),
  };
}
