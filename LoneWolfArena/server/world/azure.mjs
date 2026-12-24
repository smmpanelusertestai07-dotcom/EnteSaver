#!/usr/bin/env node
// THE TOOL for a test world's machine at MICROSOFT AZURE (README.txt in this folder). It speaks to
// login.microsoftonline.com (one call, the login) and to management.azure.com, and to nothing else: no
// SSH, no password, no open port 22. What has to be done on the machine goes through the provider's own
// Run Command.
//
//   node world/azure.mjs plan <commit>               what up would send, and nothing sent
//   node world/azure.mjs up <commit> --go            the whole way: the firewall, the network, the address,
//                                                    the machine (from here on it costs money, or free
//                                                    credit while the account is the free one), the world,
//                                                    its check from inside and from outside
//   node world/azure.mjs update <commit> --go        the same world on another commit
//   node world/azure.mjs status | logs [service] | health | metrics [daily|weekly|monthly]
//   node world/azure.mjs firewall [--go]             whether it is as it should be (--go: made so)
//   node world/azure.mjs sleep --go                  the machine off: its hourly price stops; its disk (with
//                                                    the database) and its address stay, and so does their cost
//   node world/azure.mjs wake --go                   on again, the same world at the same address
//   node world/azure.mjs down --go                   everything away that this tool made, the database with
//                                                    it: then nothing costs any more
//
//   --go             without it nothing that changes anything is sent: it is only printed. (What reads
//                    is always sent, and Run Command's own questions too.)
//   --size <name>    one of SIZES; without it Standard_D2als_v7, and v6 when the account can not have v7
//   --name azure | sslip    the world's name: the one Azure gives (the usual one), or <address>.sslip.io,
//                    the way out on a day when Let's Encrypt gives no certificate to names under azure.com
//   --mail <address> an e-mail address for the front, so that Caddy may ask a second authority by itself
//   --procs N        a machine with more cores (--size): N processes hold the match server's rooms (three
//                    quarters of the cores are right). It stays so with every update, until another N is said
//   --fill           six scripted players in the world, company for two phones in a 4 V 4 (README.txt, COMPANY FOR
//                    TWO PHONES); --gun pick|deal: who says the gun of a quick 1 V 1, a player or the server. Both
//                    are for as long as they are asked for: the next up or update without the word takes it away
//   --group <name>   the resource group that azure_setup.sh made, when it is not wolf-world
//   --show           ids, names and addresses too (never the gate, never a key)
//   --file <path>    where the world's address is kept (world.json in the folder .lonewolf of the home
//                    folder; the same address alone, one line, beside it in world.url)
//   --repo <https address>  instead of what git calls origin
//   --unpushed       a commit that no branch of origin has, as far as git here knows, all the same
//
// The login: AZURE_TENANT_ID (azure_setup.sh prints it), and AZURE_CLIENT_ID and AZURE_CLIENT_SECRET, or a
// dummy for these two where a proxy puts the real ones in. The key can change things in one resource group
// only (azure_setup.sh makes it so), and this file holds the list of the calls it may make with the exact shape
// of what each may carry (callsOf): one machine of a size from SIZES, one 32 GB disk, no spot price, no
// marketplace plan, no extension, no rights for anybody, no other group. Anything else is refused here,
// before it leaves.
//
// THE GATE. What a machine is made with (customData) and what Run Command is told may be kept in Azure's
// activity log, so neither ever holds a secret: the machine makes its gate itself (cloudinit.mjs), and
// this tool asks for it with a public key made for that one question, so that the answer can be read here
// only. When the kept file is lost, the next command asks again.
import { constants, generateKeyPairSync, privateDecrypt, randomInt } from 'node:crypto';
import { gunzipSync } from 'node:zlib';
import { HOME, STATE, envFile, packed, setupText, startUp } from './cloudinit.mjs';
import { EXTRAS, extrasOf, saidExtras, wrongExtras } from './extras.mjs';
import { MINUTE, Stop, Usage, answered, checkOutside, clientOf, commitOf, countOf, desk, filesOf, gitOf, keyOfNobody, manyOf, readWorld, saveWorld, started, wordsOf } from './machine.mjs';
import { repoOf } from './vps.mjs';

const LOGIN = 'https://login.microsoftonline.com';
const API = 'https://management.azure.com';
export const GROUP = 'wolf-world';
export const REGION = 'centralindia';               // Pune
/** The sizes this tool may make (the same list as in azure_setup.sh), rupees an hour before tax (public list, 22 Dec 2026). */
export const SIZES = {
  Standard_D2als_v7: 4.83, Standard_D2als_v6: 4.83, Standard_F1als_v7: 3.63, Standard_F2als_v7: 7.27, Standard_F2als_v6: 7.27, Standard_D4als_v7: 9.66, Standard_D4als_v6: 9.66,
  Standard_D2as_v5: 5.17,                             // a step older, 8 GB: for an account that may have neither v7 nor v6
};
const USUAL = ['Standard_D2als_v7', 'Standard_D2als_v6'];
const REST = 584;                                   // rupees a month, asleep too: disk 245, address 339
const DISK_WORK = 1.61;                             // rupees an hour at most: 0.1858 for 10,000 reads or writes, and no more than 86,800 are counted
const TAGS = { 'made-by': 'world-azure' };
const LIVE = ['Enabled', 'PastDue'];               // the states of a subscription in which everything can be done
const NAMES = { wall: 'world-firewall', net: 'world-network', address: 'world-address', card: 'world-card', vm: 'world-machine', disk: 'world-disk' };
const LASTING = ['world', 'match', 'front'];        // run all the time; the others end by themselves
const PARTS = ['code', 'npm', ...LASTING, 'check'];
const SHOWN = [...PARTS, 'fill'];                   // (the scripted players: only with --fill, and no part of what makes a world good)
// what stands in the way when one of these ends in an error again and again
const STUCK = {
  code: 'does not get through: is the commit pushed, and does the machine reach the repository?', npm: 'does not get through: does the machine reach the package registry?',
  ...Object.fromEntries(LASTING.map((n) => [n, 'ends again after each start: its own last lines are above.'])),
};
const PATIENCE = (n) => (LASTING.includes(n) ? 1.5 : 4) * MINUTE;       // (what fetches may get through at a later try)
const COMPUTE = '2025-04-01';
const NETWORK = '2026-03-01';
const DUMMY = 'put-in-by-the-proxy';
const GUID = /^[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i;
const LABEL = /^[a-z][a-z0-9]{13}$/;

// ------------------------------------------------------------ the calls, and what they may carry

const rule = (name, priority, access, protocol, port) => ({
  name,
  properties: {
    priority, access, protocol, direction: 'Inbound', sourceAddressPrefix: '*', sourcePortRange: '*', destinationAddressPrefix: '*', destinationPortRange: port,
  },
});
const RULES = [rule('http', 100, 'Allow', 'Tcp', '80'), rule('https', 110, 'Allow', 'Tcp', '443'), rule('nothing-else', 4096, 'Deny', '*', '*')];
const WALL = { location: REGION, tags: TAGS, properties: { securityRules: RULES } };
const NET = {
  location: REGION, tags: TAGS,
  properties: { addressSpace: { addressPrefixes: ['10.20.0.0/24'] }, subnets: [{ name: 'world', properties: { addressPrefix: '10.20.0.0/24' } }] },
};
const addressBody = (label) => ({
  location: REGION, tags: TAGS, sku: { name: 'Standard' },
  properties: { publicIPAllocationMethod: 'Static', publicIPAddressVersion: 'IPv4', dnsSettings: { domainNameLabel: label } },
});

/** Every place of the one resource group, as Azure writes it. */
export function placesOf(sub, group) {
  const all = `/subscriptions/${sub}/resourceGroups/${group}`;
  const net = (kind, name) => `${all}/providers/Microsoft.Network/${kind}/${name}`;
  const vm = `${all}/providers/Microsoft.Compute/virtualMachines/${NAMES.vm}`;
  return {
    group: `${all}?api-version=2021-04-01`,
    vms: `${all}/providers/Microsoft.Compute/virtualMachines?api-version=${COMPUTE}`,
    vm: `${vm}?api-version=${COMPUTE}`,
    look: `${vm}?$expand=instanceView&api-version=${COMPUTE}`,
    run: `${vm}/runCommand?api-version=${COMPUTE}`,
    off: `${vm}/deallocate?api-version=${COMPUTE}`,
    on: `${vm}/start?api-version=${COMPUTE}`,
    metrics: `${vm}/providers/Microsoft.Insights/metrics?api-version=2023-10-01`,
    disk: `${all}/providers/Microsoft.Compute/disks/${NAMES.disk}?api-version=2024-03-02`,
    wall: `${net('networkSecurityGroups', NAMES.wall)}?api-version=${NETWORK}`,
    net: `${net('virtualNetworks', NAMES.net)}?api-version=${NETWORK}`,
    address: `${net('publicIPAddresses', NAMES.address)}?api-version=${NETWORK}`,
    card: `${net('networkInterfaces', NAMES.card)}?api-version=${NETWORK}`,
  };
}
const idOf = (place) => place.replace(/\?.*$/, '');
const cardBody = (p) => ({
  location: REGION, tags: TAGS,
  properties: {
    enableAcceleratedNetworking: true,
    networkSecurityGroup: { id: idOf(p.wall) },
    ipConfigurations: [{ name: 'world', properties: { subnet: { id: `${idOf(p.net)}/subnets/world` }, publicIPAddress: { id: idOf(p.address) } } }],
  },
});
const machineBody = (p, { size, customData, key }) => ({
  location: REGION, tags: TAGS,
  properties: {
    hardwareProfile: { vmSize: size },
    securityProfile: { securityType: 'TrustedLaunch', uefiSettings: { secureBootEnabled: true, vTpmEnabled: true } },
    storageProfile: {
      imageReference: { publisher: 'Canonical', offer: 'ubuntu-24_04-lts', sku: 'server', version: 'latest' },
      osDisk: { name: NAMES.disk, createOption: 'FromImage', diskSizeGB: 32, deleteOption: 'Delete', managedDisk: { storageAccountType: 'StandardSSD_LRS' } },
    },
    osProfile: {
      computerName: 'world', adminUsername: 'keeper', customData,
      linuxConfiguration: { disablePasswordAuthentication: true, provisionVMAgent: true, ssh: { publicKeys: [{ path: '/home/keeper/.ssh/authorized_keys', keyData: key }] } },
    },
    networkProfile: { networkInterfaces: [{ id: idOf(p.card), properties: { primary: true, deleteOption: 'Delete' } }] },
    diagnosticsProfile: { bootDiagnostics: { enabled: true } },
  },
});
const A_SCRIPT = (s) => Array.isArray(s) && s.every((l) => typeof l === 'string') && s[0] === '#!/bin/bash' && /^# world\/azure\.mjs: (?:state|logs|address|now|update)$/.test(s[1]);

/** The first call: which subscriptions this login sees. Everything after it is one subscription and one group (callsOf). */
export const FIRST = [['GET', /^\/subscriptions\?api-version=2022-12-01$/]];
/** Every other call this tool may make: method, the whole path, and the exact shape of the body. */
export function callsOf(sub, group) {
  const p = placesOf(sub, group);
  const the = (place, more = '') => new RegExp(`^${place.replace(/[.?$+]/g, '\\$&')}${more}$`);
  return [
    ...['group', 'vms', 'vm', 'look', 'disk', 'wall', 'net', 'address', 'card'].map((k) => ['GET', the(p[k])]),
    ['GET', the(p.metrics, '&metricnames=[A-Za-z,%0-9]+&aggregation=[a-z,]+&interval=P[A-Z0-9]+&timespan=[0-9TZ:.-]+/[0-9TZ:.-]+')],
    // (how a long operation stands: the addresses that Azure itself hands out for it)
    ['GET', new RegExp(`^/subscriptions/${sub}/providers/Microsoft\\.(?:Compute|Network)/locations/${REGION}/(?:operations|operationResults)/(?!.*(?:\\.\\.|%2e))[!-~]{1,8000}$`, 'i')],
    ['PUT', the(p.wall), WALL],
    ['PUT', the(p.net), NET],
    ['PUT', the(p.address), addressBody(LABEL)],
    ['PUT', the(p.card), cardBody(p)],
    ['PUT', the(p.vm), machineBody(p, { size: (s) => typeof s === 'string' && Object.hasOwn(SIZES, s), customData: /^[A-Za-z0-9+/]{100,87380}={0,2}$/, key: /^ssh-rsa [A-Za-z0-9+/]+={0,2}$/ })],
    ['POST', the(p.run), { commandId: 'RunShellScript', script: A_SCRIPT }],
    ['POST', the(p.off)],
    ['POST', the(p.on)],
    ...['vm', 'disk', 'card', 'address', 'net', 'wall'].map((k) => ['DELETE', the(p[k])]),
  ];
}

// ------------------------------------------------------------ what is run on the machine

// Azure hands back the last 4,096 characters of what a script says, so an answer is packed, and cut (at its
// end, or with "tail" at its beginning) until it fits; what goes wrong inside is said in it or not at all.
// Azure and the machine keep it for a while, so the gate is taken out of it before it leaves.
const script = (name, body) => `#!/bin/bash
# world/azure.mjs: ${name}
[ -n "$BASH_VERSION" ] || exec bash "$0"
exec 2>/dev/null
cd "\${ROOT:-}${HOME}" || cd /
S=\${ROOT:-}${STATE}
world() { docker compose -p wolf-world --env-file world.env -f compose.yaml "$@"; }
G=$(sed -n 's/^GATE=//p' world.env)
answer() {
  local t o; t=$(cat); [ -z "$G" ] || t=\${t//"$G"/<gate>}
  while o=$(gzip -9 <<<"$t" | base64 -w 0); [ \${#o} -gt 3800 ]; do t=$(\${1:-head} -n $(($(wc -l <<<"$t") * 4 / 5)) <<<"$t"); done
  printf 'WORLD:%s:\\n' "$o"
}
${body}`;

export const SCRIPTS = {
  state: () => script('state', `{
  echo "setup $(cat "$S" || echo 'not begun')"
  echo "commit $(sed -n 's/^COMMIT=//p' world.env)"
  sed -n -E 's/^(${EXTRAS.join('|')})=/extra &/p' world.env
  docker ps -a --filter label=com.docker.compose.project=wolf-world --format 'part {{.Label "com.docker.compose.service"}}|{{.State}}|{{.Status}}'
  docker compose -p wolf-world logs --no-log-prefix --no-color world | grep -E 'ready: money off|now: database of' | tail -n 1 | sed 's/^/world /'
  C=$(docker ps -aq --filter label=com.docker.compose.project=wolf-world --filter label=com.docker.compose.service=check | head -n 1)
  [ -z "$C" ] || docker logs --since "$(docker inspect -f '{{.State.StartedAt}}' "$C")" "$C" 2>&1 | tail -n 30 | cut -c 1-200 | sed 's/^/check /'
  case "$(cat "$S")" in
    '') cloud-init status --long | cut -c 1-200 | sed 's/^/trouble /' ;;
    FAILED*) journalctl -u world.service -n 12 -o cat | cut -c 1-200 | sed 's/^/trouble /' ;;
  esac
} | answer`),
  logs: (service) => script('logs', `${service === 'setup' ? 'journalctl -u world.service -o cat -n 300' : `world logs --no-color --tail 300 ${service ?? ''}`} 2>&1 | cut -c 1-300 | answer tail`),
  address: (key) => script('address', `K=$(mktemp)
{ echo '-----BEGIN PUBLIC KEY-----'; fold -w 64 <<<'${key}'; echo '-----END PUBLIC KEY-----'; } >"$K"
echo "$(sed -n 's/^HOST=//p' world.env) $(sed -n 's/^GATE=//p' world.env) $(sed -n 's/^COMMIT=//p' world.env)" |
  openssl pkeyutl -encrypt -pubin -inkey "$K" -pkeyopt rsa_padding_mode:oaep -pkeyopt rsa_oaep_md:sha256 | base64 -w 0 | answer
rm -f "$K"`),
  now: () => script('now', `{
  free -m | awk '/^Mem/{print "memory " $3 " of " $2 " MB"} /^Swap/{print "swap " $3 " of " $2 " MB"}'
  df -h / | awk 'NR==2{print "disk " $3 " of " $2}'
  awk '{printf "sent %.1f GB in %s (100 GB a month are free; at %d the world stops itself)\\n", $2 / 1e9, $1, $4}' sent
  uptime | sed 's/.*load average: /load /'
  docker stats --no-stream --format '{{.Label "com.docker.compose.service"}} {{.CPUPerc}} processor, {{.MemUsage}}' || docker stats --no-stream --format '{{.Name}} {{.CPUPerc}} processor, {{.MemUsage}}'
} | answer`),
  // everything is made beside the old files and looked at before it takes their place. over, vars: the
  // overlay and its variables (manyOf in machine.mjs); extras: what this run switches on (extrasOf in
  // extras.mjs), and what an earlier one did goes
  update: ({ commit, compose, host, mail, over, vars = {}, extras = {} }) => script('update', `{
  exec 2>&1
  set -e
  umask 077
  base64 -d <<<'${packed(compose)}' | gunzip >compose.new
  ${over ? `base64 -d <<<'${packed(over)}' | gunzip >over.new
  ` : ''}base64 -d <<<'${packed(setupText('azure', Boolean(over)))}' | gunzip >setup.new
  sed -e 's/^COMMIT=.*/COMMIT=${commit}/'${host ? ` -e 's/^HOST=.*/HOST=${host}/'` : ''}${mail ? ` -e '/^CERTS=/d'` : ''} -e '/^\\(${[...(over ? Object.keys(vars) : []), ...EXTRAS].join('\\|')}\\)=/d' world.env >env.new
  ${mail ? `echo 'CERTS=email ${mail}' >>env.new` : ':'}
  ${over || Object.keys(extras).length ? `cat >>env.new <<'E'
${envFile({ ...(over ? vars : {}), ...extras })}E
  ` : ''}grep -q '^COMMIT=${commit}$' env.new
  bash -n setup.new
  chmod 700 setup.new
  echo '0 waiting to begin' >"$S"
  mv compose.new compose.yaml
  ${over ? `mv over.new over.yaml
  ` : ''}mv setup.new setup.sh
  mv env.new world.env
  rm -f stopped
  systemctl restart --no-block world.service
  echo taken
} | answer`),
};

/** What the script state says, read. */
export function stateOf(text) {
  const s = { setup: 'not begun', commit: '', parts: {}, extra: [], world: [], check: [], trouble: [] };
  for (const l of text.split('\n')) {
    const m = /^(\w+) ?(.*)$/.exec(l);
    if (!m) continue;
    if (m[1] === 'part') {
      const [name, state, status] = m[2].split('|');
      s.parts[name] = { state, status, health: /\((?:health: )?(healthy|unhealthy|starting)\)/.exec(status)?.[1] ?? null, code: state === 'exited' ? Number(/\((\d+)\)/.exec(status)?.[1] ?? NaN) : null };
    } else if (m[1] === 'setup' || m[1] === 'commit') s[m[1]] = m[2];
    else if (Object.hasOwn(s, m[1])) s[m[1]].push(m[2]);
  }
  return s;
}
/** In how many processes the match server runs, from what the machine's check said of it (check.mjs); undefined: it said nothing of processes. */
const procsIn = (s) => Number(s.check.map((l) => /^ +(\d+) process(?:es hold| holds) the rooms\b/.exec(l)?.[1]).findLast(Boolean)) || undefined;
const coresOf = (size) => Number(/^Standard_[A-Z]+(\d+)/.exec(size)?.[1] ?? 2);
const STOPPED = /^STOPPED/;                         // (by itself, before its outgoing data costs money: sent.sh in cloudinit.mjs)
const good = (name, p) => Boolean(p) && (LASTING.includes(name) ? p.state === 'running' && p.health === 'healthy' : p.code === 0);
const badOf = (s, names = PARTS) => names.filter((n) => !good(n, s.parts[n]));
/** What the world said last of its database: since when it is there, its accounts and matches; now: from a later line than that of its start. */
const countsOf = (s) => {
  const m = /(ready: money off,|now:) database of (.+?) UTC.*?(\d+) accounts?, (\d+) match/.exec(s.world.at(-1) ?? '');
  return m && { born: m[2], accounts: Number(m[3]), matches: Number(m[4]), now: m[1] === 'now:' };
};

// ------------------------------------------------------------ what went wrong, in plain words

const LIMIT = /(?:Current Limit|Maximum allowed): ?(\d+)/i;
const QUOTA_PAGE = 'portal.azure.com, in the search field "Quotas", then Compute, region Central India';
const UPGRADE = 'What is left is a step of the owner\'s own, "Upgrade subscription" (portal.azure.com, Subscriptions, the subscription). After it what is used is paid for: ask the owner first, and the limits on what the key can make and the mails about the cost have to be there before it (the setup text makes both; its last line then says limits=yes mails=yes)';
/**
 * An answer that says no: { kind, text }. kind says what the tool can do about it: another size, another
 * name, wait. free: the account is still the free one, for which Azure raises no limit.
 */
export function wrongOf(status, answer, free = false) {
  const e = answer?.error ?? answer ?? {};
  const all = [e, ...(e.details ?? []), ...(e.innererror ? [e.innererror] : [])].filter(Boolean);
  const code = all.map((x) => x.code).filter(Boolean).join(', ') || `HTTP ${status}`;
  const said = all.map((x) => x.message ?? '').join(' ');
  const is = (re) => re.test(code);
  const as = (kind, text) => ({ kind, code, text: `${text} (${code})` });
  if (is(/QuotaExceeded/) || (is(/OperationNotAllowed/) && /quota/i.test(said))) {
    const n = (re) => re.exec(said)?.[1];
    const what = n(/approved (.+?) (?:Cores )?quota/i);
    return as('quota', `the account's limit for this kind of machine is too low${what ? `: "${what}"` : ''}${n(LIMIT) ? `, limit ${n(LIMIT)}, wanted ${n(/New Limit Required: ?(\d+)/i) ?? 'more'}` : ''}. ${free ? 'This is still the free account, and for a free one Azure does not raise it' : `The owner asks for more there, free, mostly answered in minutes: ${QUOTA_PAGE}, that row, New Quota Request`}`);
  }
  if (is(/SkuNotAvailable|NotAvailableForSubscription/)) return as('size', `this account${free ? ', still the free one,' : ''} can not have this size in Central India at the moment`);
  // (a size that the whole region does not have comes under a code for everything that is wrong: its words tell it)
  if (is(/InvalidParameter/) && /\bVM size\b[^.]* is not (?:available|valid)\b/i.test(said)) return as('size', 'Central India has no machines of this size');
  if (is(/AllocationFailed|OverconstrainedAllocation|OverconstrainedZonal/i)) return as('size', 'the region has no free machine of this size at the moment');
  if (is(/RequestDisallowedByAzure|RegionDoesNotAllowProvisioning|LocationNotAvailable|RegionNotAvailable/)) return as('region', free ? `Central India takes nothing new from the free account. (Where it may: portal.azure.com, Policy, Assignments, "Allowed resource deployment regions".) ${UPGRADE}` : 'Central India takes nothing new from this account. The owner asks for the region there, free: portal.azure.com, Help + support, Create a support request, "Service and subscription limits (quotas)"');
  if (is(/RequestDisallowedByPolicy/)) return as('fence', 'the fence that azure_setup.sh put round the resource group does not allow it');
  if (is(/MissingSubscriptionRegistration|SubscriptionNotRegistered|NoRegisteredProviderFound|MissingRegistrationForLocation/)) return as('setup', 'a part of Azure is not switched on for this account yet: the owner pastes the setup text once more, and it can take ten minutes');
  if (is(/ReadOnlyDisabledSubscription|SubscriptionDisabled|DisabledSubscription/)) return as('account', 'the subscription is switched off (credit used up, a limit reached or a payment missing): the owner looks at Subscriptions in the portal');
  if (is(/DnsRecordInUse/)) return as('name', 'somebody has this name already');
  if (is(/ResourceGroupNotFound/)) return as('setup', 'there is no such resource group: the owner\'s setup text makes it');
  if (is(/Authorization(?:Failed|PermissionMismatch)/) || status === 403) {
    return as('right', `the key has no right for ${/action '([^']+)'/.exec(said)?.[1] ?? 'this'}: the owner pastes the setup text once more. A right that is new works after some minutes`);
  }
  if (status === 401) return as('login', 'Azure does not take the login');
  if (status === 409 || is(/AnotherOperationInProgress|RetryableError|Conflict|InUse|CannotBeDeleted|NicReservedForAnotherVm/)) return as('busy', 'something else is being done there at this moment');
  if (status === 429 || is(/TooManyRequests|RequestsThrottled/)) return as('busy', 'Azure asks for a pause');
  return as('other', said ? `Azure says: ${said.slice(0, 400)}` : 'Azure says no');
}

const LOGIN_WORDS = [
  [7000215, 'the secret is wrong: it has to be the secret\'s value, not its id'],
  [7000222, 'the secret is out of date: the owner pastes the setup text once more, which makes a new one'],
  [700016, 'there is no such application in this directory: is AZURE_TENANT_ID the right one?'],
  [90002, 'there is no such directory: is AZURE_TENANT_ID the right one?'],
  [900023, 'there is no such directory: is AZURE_TENANT_ID the right one?'],
  [900144, 'it wants the application\'s id in the text as well: put it into AZURE_CLIENT_ID (it is not a secret)'],
];

// ------------------------------------------------------------ the tool

/** One run: argv without node and the file's name. Everything outside is handed in; resolves to the exit code. */
export async function run(argv, {
  api = API, login = LOGIN, env = process.env, say = console.log, sleep = (ms) => new Promise((r) => setTimeout(r, ms)), now = Date.now, git = gitOf, outside = checkOutside,
} = {}) {
  for (const [a, real] of [[api, API], [login, LOGIN]]) if (a !== real && !/^http:\/\/127\.0\.0\.1:\d+$/.test(a)) throw new Stop('the login goes to the provider only');
  const d = desk({ say, sleep, now, names: [/\b[a-z0-9-]+\.[a-z0-9]+\.cloudapp\.azure\.com\b/g, /\b\d+(?:-\d+){3}\.sslip\.io\b/g] });
  const { tell, hide, until } = d;
  // (a call as it is said: without the ids and the version)
  const short = d.short = (path) => idOf(path).replace(/^\/subscriptions\/[^/]+\/resourceGroups\/([^/]+)/, '$1').replace(/\/providers\/Microsoft\.\w+/, '').replace(/^\/subscriptions\/.*\/locations\/.*/, 'how the operation stands');
  let o = { words: [] };
  let p = null;                                     // the places (placesOf), once the subscription is known
  let free = false;                                 // whether it is still the free account (its spending limit is on)
  let world = {};

  // ---- the login: in memory only
  const id = (env.AZURE_CLIENT_ID ?? '').trim();
  const secret = (env.AZURE_CLIENT_SECRET ?? '').trim();
  d.secret(secret, '<secret>');
  hide(id, '<application>');
  hide(env.AZURE_TENANT_ID?.trim(), '<directory>');
  let token = null;
  let ends = 0;
  const signIn = async () => {
    const tenant = (env.AZURE_TENANT_ID ?? '').trim();
    if (!GUID.test(tenant) && !/^[a-z0-9-]+\.onmicrosoft\.com$/i.test(tenant)) throw new Stop('AZURE_TENANT_ID is missing: the directory\'s id, which the owner\'s setup text prints');
    const basic = Buffer.from(`${encodeURIComponent(id || DUMMY)}:${encodeURIComponent(secret || DUMMY)}`).toString('base64');
    d.secret(basic, '<secret>');
    for (let n = 1; ; n++) {
      let res;
      try {
        res = await fetch(`${login}/${tenant}/oauth2/v2.0/token`, {
          method: 'POST', redirect: 'error', signal: AbortSignal.timeout(MINUTE), headers: { authorization: `Basic ${basic}`, accept: 'application/json' },
          body: new URLSearchParams({ grant_type: 'client_credentials', scope: 'https://management.azure.com/.default', ...(id ? { client_id: id } : {}) }),
        });
      } catch (e) {
        if (n < 4) {
          await sleep(2 ** n * 1000);
          continue;
        }
        throw new Stop(`the login: no answer (${e.cause?.code ?? e.name}). Does this network let login.microsoftonline.com and management.azure.com through?`);
      }
      const a = await res.json().catch(() => null);
      if (res.ok && typeof a?.access_token === 'string') {
        token = a.access_token;
        ends = now() + (Number(a.expires_in) || 3600) * 1000 - 5 * MINUTE;
        d.secret(token, '<token>');
        return;
      }
      if (n < 4 && (res.status === 429 || res.status >= 500)) {
        await sleep(Math.min(Number(res.headers.get('retry-after')) || 2 ** n, 60) * 1000);
        continue;
      }
      const codes = a?.error_codes ?? [];
      const known = LOGIN_WORDS.find(([c]) => codes.includes(c));
      throw new Stop(`the login was not taken (HTTP ${res.status}${codes.length ? `, AADSTS${codes[0]}` : ''}): ${known ? known[1] : 'are the application\'s id and secret there, and not out of date?'}`);
    }
  };
  const calls = [...FIRST];
  const send = clientOf({
    api, calls, tell, sleep, now, leaks: d.leaks,
    headers: async (again) => {
      if (!token || again || now() > ends) await signIn();
      return { authorization: `Bearer ${token}` };
    },
    wrong: (status, answer, method, path) => no(status, answer, `${method} ${short(path)}`),
  });
  const no = (status, answer, what) => {
    const w = wrongOf(status, answer, free);
    return Object.assign(new Stop(`${what}: ${w.text}`), { status, ...w });
  };
  const get = async (path) => {
    const { body } = await send('GET', path);
    if (body === null || typeof body !== 'object') throw new Stop(`GET ${short(path)}: an answer that does not read (no JSON). Is it Azure that answers here?`);
    return body;
  };
  const maybe = async (path) => {
    try {
      return await get(path);
    } catch (e) {
      if (e.status === 404 && e.kind !== 'setup') return null;
      throw e;
    }
  };
  const change = (method, path, body, lines) => d.change(send, method, path, body, lines);

  // a long operation: first where Azure says how it stands (Azure-AsyncOperation), else where its result
  // will be (Location). answer: what it gave back is wanted
  const ended = async (r, what, { limit = 20 * MINUTE, answer = false } = {}) => {
    const link = (name) => {
      const u = r.headers.get(name) && new URL(r.headers.get(name), api);
      if (u && u.origin !== new URL(api).origin) throw new Stop(`${what}: Azure points to another address than its own, and it is not asked`);
      return u ? u.pathname + u.search : null;
    };
    const state = link('azure-asyncoperation');
    const place = link('location');
    if (!state && !(place && r.status === 202)) return r.body;
    let last = r;
    for (const end = now() + limit; ;) {
      await sleep(Math.min(Math.max(Number(last.headers.get('retry-after')) || 10, 1), 60) * 1000);
      if (now() > end) throw new Stop(`${what}: not done after ${Math.round(limit / MINUTE)} minutes; nothing was undone: look with status`);
      last = await send('GET', state ?? place);
      if (state) {
        const s = String(last.body?.status ?? '').toLowerCase();
        if (s === 'succeeded') return answer ? last.body.properties?.output ?? (place ? (await send('GET', place)).body : null) : last.body;
        if (s === 'failed' || s === 'canceled') throw no(200, last.body, what);
      } else if (last.status !== 202) return last.body;
    }
  };
  const ours = (x) => x?.tags?.['made-by'] === TAGS['made-by'];
  const mine = (x, what) => {
    if (x && !ours(x)) throw new Stop(`${what}: something of this name is there that this tool did not make. It is left alone`);
    return x;
  };

  // ---- the account and the machine
  const isFree = (s) => s.subscriptionPolicies?.spendingLimit === 'On';
  const account = () => tell(`ACCOUNT     ${free
    ? 'still the free one: this comes out of the free credit, and the card is not charged. When the credit or its 30 days are over, Azure stops the machine'
    : 'pay as you go: what is used is paid for (out of the free credit first, while there is some)'}`);
  // shut: the command has a use on a subscription that Azure has switched off too, where one can still look
  // and delete, and nothing else (in LIVE, and only there, everything can be done, a late payment or not)
  const begin = async ({ shut = false } = {}) => {
    const list = (await get('/subscriptions?api-version=2022-12-01')).value ?? [];
    if (!list.length) throw new Stop('the login works, but it sees no subscription: a right that is new needs some minutes; else the owner pastes the setup text once more');
    const wanted = (env.AZURE_SUBSCRIPTION_ID ?? '').trim();
    const seen = wanted ? list.filter((s) => s.subscriptionId === wanted) : list;
    if (!seen.length) throw new Stop('this login does not see the subscription that AZURE_SUBSCRIPTION_ID names');
    const live = seen.filter((s) => LIVE.includes(s.state));
    const fit = live.length ? live : seen;
    if (fit.length > 1) throw new Stop(`this login sees ${fit.length} subscriptions: say which one in AZURE_SUBSCRIPTION_ID`);
    const sub = fit[0].subscriptionId;
    if (!GUID.test(sub)) throw new Stop('Azure\'s answer has no subscription id');
    hide(sub, '<subscription>');
    free = isFree(fit[0]);
    if (!live.length) {
      const why = free ? 'the free credit or its 30 days are over: Azure has stopped everything, and nothing was charged' : `the subscription is "${fit[0].state}": Azure has stopped everything there, and the owner looks at Subscriptions in the portal`;
      const ways = `down --go still works, and it comes before anything else: once the subscription is good again, what is still there runs again by itself and is paid for.${free ? ` ${UPGRADE}` : ''}`;
      if (!shut) throw new Stop(`${why}. ${ways}`);
      tell(`ATTENTION   ${why}. ${ways}`);
    }
    p = placesOf(sub, o.group ?? GROUP);
    calls.push(...callsOf(sub, o.group ?? GROUP));
    const g = await get(p.group);
    if (g.location !== REGION) throw new Stop(`the resource group is in ${g.location}, and this tool works in ${REGION} only`);
    return live.length > 0;
  };
  const powerOf = (vm) => vm.properties?.instanceView?.statuses?.map((s) => /^PowerState\/(\w+)$/.exec(s.code)?.[1]).find(Boolean) ?? 'unknown';
  const theMachine = async () => {
    const list = (await get(p.vms)).value ?? [];
    const other = list.filter((x) => x.name !== NAMES.vm || !ours(x));
    if (other.length) throw new Stop(`${other.length === 1 ? 'a machine is' : `${other.length} machines are`} in the resource group that this tool did not make. It works only where its own is the only one`);
    return list.length ? get(p.look) : null;
  };
  const needed = async () => {
    const vm = await theMachine();
    if (!vm) throw new Stop('there is no machine yet: up <commit>');
    return vm;
  };
  const awake = async () => {
    const vm = await needed();
    if (powerOf(vm) !== 'running') throw new Stop(`the machine is "${powerOf(vm)}": wake --go`);
    return vm;
  };
  const about = (vm) => `${vm.properties.hardwareProfile.vmSize}, ${REGION}, ${powerOf(vm)}${vm.properties.provisioningState === 'Succeeded' ? '' : `, ${vm.properties.provisioningState}`}`;

  // ---- a question to the machine (Run Command: one at a time, some twenty seconds each)
  const ask = async (name, ...args) => {
    const body = { commandId: 'RunShellScript', script: SCRIPTS[name](...args).split('\n') };
    let r = null;
    await until('the machine takes a command', 15 * MINUTE, async () => {
      try {
        r = await send('POST', p.run, body);
        return true;
      } catch (e) {
        if (e.kind !== 'busy') throw e;
        return false;
      }
    }, 20000);
    const out = await ended(r, 'the question to the machine', { limit: 15 * MINUTE, answer: true });
    const said = (out?.value ?? []).map((v) => v.message ?? '').join('\n');
    const m = /WORLD:([A-Za-z0-9+/=]*):/.exec(said);
    if (!m) throw new Stop('the machine took the question, but its answer is not one of this tool\'s. Its console is in the portal: the machine, Help, Boot diagnostics');
    return gunzipSync(Buffer.from(m[1], 'base64')).toString();
  };
  const theState = async () => stateOf(await ask('state'));
  // the world's address, sealed for this one question
  const theAddress = async () => {
    const { publicKey, privateKey } = generateKeyPairSync('rsa', { modulusLength: 2048 });
    const sealed = await ask('address', publicKey.export({ type: 'spki', format: 'der' }).toString('base64'));
    let open = '';
    try {
      open = privateDecrypt({ key: privateKey, padding: constants.RSA_PKCS1_OAEP_PADDING, oaepHash: 'sha256' }, Buffer.from(sealed, 'base64')).toString().trim();
    } catch {
      // (said below, without what came)
    }
    const m = /^([a-z0-9.-]+) ([a-z0-9]{24,40}) ([0-9a-f]{40})$/.exec(open);
    if (!m) throw new Stop('the machine has no address to give yet: look with status');
    hide(m[1], '<machine\'s name>');
    d.secret(m[2], '<gate>');
    return { host: m[1], gate: m[2], commit: m[3] };
  };
  const keep = ({ host, gate, commit }) => {
    if (world.host && world.host !== host) tell('NOTE        the world has another address than the one that was kept here: the test app has to be built again');
    world = { provider: 'azure', host, gate, url: `https://${host}/${gate}`, commit, ...(world.good ? { good: world.good } : {}), ...(world.procs ? { procs: world.procs, base: commit } : {}) };
    saveWorld(o, world);
  };
  // before anything is shown that the machine's programs say: its name and its gate have to be known here,
  // or they could not be hidden (a machine that has none yet has none to tell)
  const known = async () => {
    if (world.host) return;
    try {
      keep(await theAddress());
    } catch (e) {
      if (!(e instanceof Stop)) throw e;
    }
  };

  // ---- the steps of up
  // a thing once Azure has done with it (an answer may come before that)
  const ready = async (place, what) => {
    let x = null;
    await until(what, 10 * MINUTE, async () => !/ing$/.test((x = await get(p[place])).properties.provisioningState ?? ''));
    if (x.properties.provisioningState === 'Failed') throw new Stop(`${what}: Azure could not finish it. Again: down --go, and up`);
    return x;
  };
  const make = async (what, place, body, lines) => {
    if (mine(await maybe(p[place]), what)) return ready(place, what);
    const r = await change('PUT', p[place], body, lines);
    if (!r) return null;
    await ended(r, what);
    const x = await ready(place, what);
    tell(`OK          ${what}`);
    return x;
  };
  const sameWall = (x) => {
    const rules = x?.properties?.securityRules ?? [];
    return rules.length === RULES.length && RULES.every((w) => rules.some((r) => r.name === w.name && Object.entries(w.properties).every(([k, v]) => String(r.properties[k]) === String(v))));
  };
  const wall = async () => {
    const x = mine(await maybe(p.wall), 'the firewall');
    const card = await maybe(p.card);
    const on = !card || (card.properties.networkSecurityGroup?.id ?? '').toLowerCase() === idOf(p.wall).toLowerCase();
    if (!on) throw new Stop('the machine\'s network card has not this firewall: down --go and up again, or the owner looks at the card in the portal');
    if (sameWall(x)) {
      tell('OK          the firewall: 80 and 443 are open, everything else is shut');
      return true;
    }
    const r = await change('PUT', p.wall, WALL, ['TCP 80 and TCP 443 from anywhere, and a rule that refuses everything else']);
    if (!r) return false;
    await ended(r, 'the firewall');
    if (!sameWall(await ready('wall', 'the firewall'))) throw new Stop('the firewall is not as it was sent: look at it in the portal');
    tell('OK          the firewall: 80 and 443 are open, everything else is shut');
    return true;
  };
  const address = async () => {
    if (mine(await maybe(p.address), 'the address')) return ready('address', 'the address');
    for (let n = 1; ; n++) {
      const label = `w${Array.from({ length: 13 }, () => 'abcdefghijklmnopqrstuvwxyz0123456789'[randomInt(36)]).join('')}`;
      hide(label, '<name>');
      try {
        const r = await change('PUT', p.address, addressBody(label), ['one fixed address of its own, with a random name']);
        if (!r) return null;
        await ended(r, 'the address');
        const x = await ready('address', 'the address');
        tell('OK          the address');
        return x;
      } catch (e) {
        if (e.kind !== 'name' || n > 3) throw e;
      }
    }
  };
  const nameOf = (x) => {
    const own = x?.properties?.dnsSettings?.fqdn;
    const ip = x?.properties?.ipAddress;
    hide(own, '<machine\'s name>');
    hide(ip, '<address>');
    const host = o.name === 'sslip' ? ip && `${ip.replaceAll('.', '-')}.sslip.io` : own;
    if (!host) throw new Stop('Azure has not said the machine\'s name and address yet: again in a minute');
    hide(host, '<machine\'s name>');
    return host;
  };
  const price = (sizes) => {
    const h = SIZES[sizes[0]];
    tell(`PRICE       about ${h.toFixed(2)} rupees an hour while it runs (${Math.round(h * 730)} a month without a pause), and ${REST} a month for its disk and address, asleep too (Microsoft's public list, 22 Dec 2026)`);
    tell(`            Besides: every read and write of the disk (at most ${DISK_WORK.toFixed(2)} an hour while it runs, mostly much less), what is sent out after 100 GB in a month (about 11 for each GB), and tax`);
    account();
  };
  const machine = async (host, { commit, compose, procs, over, vars, line }) => {
    const text = startUp({ provider: 'azure', compose, over, vars: { HOST: host, COMMIT: commit, REPO: o.repo ?? repoOf(git(['remote', 'get-url', 'origin'])), ...(o.mail ? { MAIL: o.mail } : {}), ...vars, ...extrasOf(o) } });
    const sizes = o.size ? [o.size] : USUAL;
    price(sizes);
    if (line) tell(line);
    world.procs = procs;                            // (kept with the address, once the machine has one)
    const lines = [
      `${sizes.join(', or if the account can not have it ')}; Ubuntu 24.04 LTS, 32 GB Standard SSD, Trusted Launch`,
      `the start-up text, ${Buffer.byteLength(text)} bytes, commit ${commit.slice(0, 12)}; no secret is in it: the machine makes its gate itself`,
      'an administrator nobody can be: its private key is thrown away at once, and there is no password',
    ];
    const refused = [];
    for (const size of sizes) {
      const body = machineBody(p, { size, customData: Buffer.from(text).toString('base64'), key: keyOfNobody() });
      let begun = false;
      try {
        const r = await change('PUT', p.vm, body, lines);
        if (!r) return false;
        begun = true;
        await ended(r, 'the machine');
        await ready('vm', 'the machine');
        tell(`OK          the machine: ${size}`);
        return true;
      } catch (e) {
        if (e.kind !== 'size' && e.kind !== 'quota') throw e;
        tell(`NOTE        ${size}: ${e.text}`);
        refused.push(e);
        // (made by name, but it never ran: away with it before the next size takes the name. Its card goes with it)
        if (begun) {
          await remove('vm', 'the machine that did not come to life');
          await noDisk();
          await remove('card', 'its network card');
          await make('the network card', 'card', cardBody(p), ['the same once more']);
        }
      }
    }
    if (free) throw new Stop(`no machine: the free account is too small for it (see above). Nothing runs, and nothing was charged. ${UPGRADE}. The address that is there now uses up a little of the credit: down --go takes it away`);
    throw new Stop(`no machine: ${refused.some((e) => e.kind === 'quota') ? 'the account\'s limits have to be raised first (see above)' : 'none of these sizes is to be had at the moment. Another one with --size, or again later'}. Nothing runs, but the address costs a little: down --go takes it away`);
  };
  const remove = async (place, what) => {
    if (!mine(await maybe(p[place]), what)) return;
    await until(`${what}: away`, 10 * MINUTE, async () => {
      try {
        const r = await change('DELETE', p[place], undefined, [what]);
        if (r) {
          await ended(r, what);
          tell(`OK          ${what}: gone`);
        }
        return true;
      } catch (e) {
        if (e.kind !== 'busy') throw e;
        return !await maybe(p[place]);
      }
    }, 15000);
  };
  // the disk goes with its machine (deleteOption); one that does not is taken away by itself. wait: how long
  // it may take to go
  const noDisk = async (wait = 5 * MINUTE) => {
    const gone = (limit) => until('the disk (it costs about 245 rupees a month) is still there. Again in some minutes, else the owner deletes the resource group in the portal', limit, async () => !await maybe(p.disk), 10000);
    try {
      await gone(wait);
    } catch (e) {
      if (!mine(await maybe(p.disk), 'the disk')) throw e;
      await change('DELETE', p.disk, undefined, ['the disk, which did not go with its machine']);
      await gone(5 * MINUTE);
    }
  };

  // from the machine's first breath to a good world. commit: none is "the one the machine has"; host: the
  // name it was asked to take; before: how its database was
  const settled = async ({ commit = null, host = null, before = null } = {}) => {
    let last = '';
    let failed = 0;
    let silent = 0;
    const failing = new Map();                      // a part -> since when it ends in an error (and is started again)
    const begun = now();
    const says = async (n, lines) => {
      try {
        await known();
        for (const l of (await ask('logs', n)).trim().split('\n').slice(-lines)) tell(`   ${l}`);
      } catch (e) {
        if (!(e instanceof Stop)) throw e;
        tell(`   (no answer this time: ${e.message})`);
      }
    };
    let up = null;                                  // since when the three are well
    const back = () => (world.good && world.good !== commit ? `; update ${world.good.slice(0, 12)} --go brings back what ran before` : '');
    const trouble = (x, text) => {
      for (const l of x.trouble) tell(`   ${l}`);
      throw new Stop(text);
    };
    tell('the machine sets itself up (some minutes the first time):');
    const s = await until('the world\'s start', 45 * MINUTE, async () => {
      let x = null;
      try {
        x = await theState();
        silent = 0;
      } catch (e) {
        if (!(e instanceof Stop) || e.kind === 'right' || ++silent > 5) throw e;
        tell(`   (no answer this time: ${e.message})`);
        return null;
      }
      commit ??= x.commit || null;
      const done = Boolean(commit) && x.setup === `done ${commit}`;
      const line = done ? PARTS.map((n) => `${n} ${!x.parts[n] ? '-' : x.parts[n].state === 'exited' ? `ended ${x.parts[n].code}` : x.parts[n].health ?? x.parts[n].state}`).join(', ') : x.setup;
      if (line !== last) tell(`   ${last = line}`);
      if (STOPPED.test(x.setup)) throw new Stop(`the world has stopped itself (see above). To have it all the same: up ${commit.slice(0, 12)} --go`);
      if (/^FAILED/.test(x.setup) && ++failed >= 6) trouble(x, 'the machine can not set itself up: see above. It tries again by itself every half minute; status says how it stands');
      if (x.setup === 'not begun' && now() - begun > 12 * MINUTE) trouble(x, 'the machine is on, but its start-up text has not begun: see above. A new machine: down --go, and up again');
      for (const n of done ? Object.keys(STUCK) : []) {
        const part = x.parts[n];
        if (!part || good(n, part)) failing.delete(n);
        else if ((part.state === 'restarting' || part.code > 0) && !failing.has(n)) failing.set(n, now());
        if (now() - failing.get(n) > PATIENCE(n)) {
          await says(n, 20);                        // (what Node says when it ends is a dozen lines, the reason first)
          throw new Stop(`${n} ${STUCK[n]} The machine goes on trying by itself for some minutes (status shows it), and the same command begins anew${back()}`);
        }
      }
      if (up === null && done && badOf(x, LASTING).length === 0) up = now();
      if (up !== null && now() - up > PATIENCE('front') && x.parts.check?.state !== 'exited') {
        up = Infinity;                              // (said once)
        tell('   the check still waits for the world to answer under its name (a certificate can take a while); the front says:');
        await says('front', 5);
      }
      return done && x.parts.check?.state === 'exited' && x;
    }, 15000);
    keep(await theAddress());
    tell('its check, on the machine itself:');
    for (const l of s.check) tell(`   ${l}`);
    const after = countsOf(s);
    if (before && after) {
      if (before.born === after.born && after.accounts >= before.accounts) tell(`OK          the database is the one from before (${after.accounts} accounts)`);
      else tell('ATTENTION   the database is a NEW one. The test accounts are gone; each phone makes a new one by itself');
    }
    const bad = badOf(s);
    if (bad.length) {
      tell(`NOT GOOD    ${bad.join(', ')}`);
      if (bad.includes('front') || bad.includes('check')) tell(`            (no certificate? The front says why. The way out: update ${commit.slice(0, 12)} --name sslip --go)`);
      // (the check says what it saw; why, the three may say: a front without a certificate is healthy)
      for (const n of new Set([...bad.filter((b) => b !== 'check'), ...(bad.includes('check') ? LASTING : [])])) {
        tell(`            ${n} says:`);
        await says(n, 15);
      }
    }
    if (host && host !== world.host) tell('NOTE        the machine has kept another name than the one it was asked to take');
    if (bad.length === 0) saveWorld(o, world = { ...world, good: commit });
    tell('its check, from here:');
    const from = await outside(filesOf(o).url, { env, say: tell, procs: world.procs });
    if (bad.length) throw new Stop(`the world is not good yet: see above${back()}`);
    if (!from) throw new Stop('the world is good on the machine itself, but not from here: see above. The firewall is between (the command firewall looks at it), and this network, which may not let that name through: a phone on mobile data tells them apart');
    tell(`THE WORLD IS UP. Its address is in ${o.file ?? 'world.json and world.url in the folder .lonewolf of your home folder'}`);
    const taken = Object.entries(extrasOf(o)).every(([k, v]) => s.extra.includes(`${k}=${v}`));
    for (const l of taken ? saidExtras(o) : ['NOTE        the machine was still at work, so --fill and --gun were not taken: the same command once more']) tell(l);
    return true;
  };
  const refresh = async (what, cores) => {
    const s = await theState();
    // (with the kept file lost, the machine's own check still says in how many processes it runs)
    const had = world.procs ?? procsIn(s);
    const { commit, compose, procs, over, vars, line } = manyOf(git, what, { procs: o.procs ?? had, cores });
    world = { ...world, procs };
    const stopped = STOPPED.test(s.setup);
    if (stopped) tell(`   ${s.setup}\n   this command starts it again (a restart of the machine does not)`);
    else if (!s.setup.startsWith('done ') && (s.commit === commit || !/^FAILED/.test(s.setup))) {
      if (s.commit && s.commit !== commit) throw new Stop('the machine is still setting itself up on another commit: look with status, and again when it is done');
      if (d.go) return settled({ commit });
      return tell(`   ${s.setup}\nthe machine is still setting itself up on this commit: up --go waits for it`);
    }
    const host = o.name ? nameOf(await get(p.address)) : null;
    const extras = extrasOf(o);
    const lines = Object.entries(extras).map(([k, v]) => `${k}=${v}`);
    const as = lines.toSorted().join() === s.extra.toSorted().join();
    if (s.commit === commit && procs === had && as && !host && !o.mail && !stopped && badOf(s).length === 0) {
      tell(`OK          the world runs on ${commit.slice(0, 12)} already`);
      return d.go ? settled({ commit }) : true;
    }
    if (line) tell(line);
    tell(`${d.go ? 'SEND' : 'WOULD SEND'}  POST ${short(p.run)}`);
    tell(`            commit ${commit.slice(0, 12)} in the place of ${s.commit.slice(0, 12)}; its compose.yaml, ${compose.length} characters${host ? '; another name' : ''}${o.mail ? '; an e-mail address for the certificates' : ''}`);
    const gone = s.extra.filter((l) => !lines.includes(l) && !Object.hasOwn(extras, l.split('=')[0]));
    const says = [...(extras.COMPOSE_PROFILES ? ['the scripted players start'] : []), ...(extras.DUEL_GUN ? [`DUEL_GUN=${extras.DUEL_GUN}`] : []), ...gone.map((l) => (l.startsWith('COMPOSE_') ? 'the scripted players go' : `${l} goes`))];
    if (says.length) tell(`            ${says.join('; ')}`);
    tell('            the gate, the accounts and the certificates stay on the machine');
    if (!d.go) return true;
    const said = (await ask('update', { commit, compose, host, mail: o.mail, over, vars, extras })).trim();
    if (said !== 'taken') {
      tell(`   ${said.slice(-400)}`);
      throw new Stop('the machine did not take the update; it runs on as before');
    }
    return settled({ commit, host, before: countsOf(s) });
  };

  // ---- the commands
  const commands = {
    plan: async () => {
      d.go = false;
      await commands.up();
    },
    up: async () => {
      const what = commitOf(git, o.words[0], tell, { go: d.go, unpushed: o.unpushed, extras: o });
      await begin();
      let vm = await theMachine();
      if (/^(?:Creating|Updating)$/.test(vm?.properties.provisioningState)) {
        tell('something is being done to the machine: waiting for its end');
        await until('the machine', 20 * MINUTE, async () => !/ing$/.test((vm = await get(p.look)).properties.provisioningState), 15000);
      }
      if (vm) {
        tell(about(vm));
        if (vm.properties.provisioningState === 'Failed') throw new Stop('the machine is there, but Azure could not finish what was last done to it: status says more; when it is new and empty, down --go and up again');
        if (powerOf(vm) !== 'running') throw new Stop(`the machine is "${powerOf(vm)}": wake --go`);
        await wall();
        await refresh(what, coresOf(vm.properties.hardwareProfile.vmSize));
      } else {
        const it = manyOf(git, what, { procs: o.procs, cores: coresOf(o.size ?? USUAL[0]) });
        if (mine(await maybe(p.disk), 'the disk')) throw new Stop('the disk of an earlier machine is still there, with its database: down --go takes it away, and then up again');
        await wall();
        await make('the network', 'net', NET, ['a network with one part, for one machine']);
        const a = await address();
        await make('the network card', 'card', cardBody(p), ['the address and the firewall on it']);
        const host = a || d.go ? nameOf(a) : 'the-name-azure-gives.centralindia.cloudapp.azure.com';
        if (await machine(host, it)) await settled({ commit: what.commit, host });
      }
      if (!d.go) tell('nothing was sent that changes anything (--go sends it)');
    },
    update: async () => {
      const what = commitOf(git, o.words[0], tell, { go: d.go, unpushed: o.unpushed, extras: o });
      await begin();
      const vm = await awake();
      tell(about(vm));
      await refresh(what, coresOf(vm.properties.hardwareProfile.vmSize));
      if (!d.go) tell('nothing was sent that changes anything (--go sends it)');
    },
    status: async () => {
      if (!await begin({ shut: true })) {
        const vm = await theMachine();
        tell(vm ? about(vm) : 'there is no machine');
        return false;
      }
      const vm = await needed();
      account();
      tell(about(vm));
      if (powerOf(vm) !== 'running') {
        tell(`   its hourly price has stopped; disk and address cost about ${REST} rupees a month before tax`);
        return true;
      }
      const s = await theState();
      if (s.trouble.length) await known();
      tell(`   setup  ${s.setup}`);
      for (const l of s.trouble) tell(`          ${l}`);
      if (STOPPED.test(s.setup)) tell(`          up ${s.commit.slice(0, 12)} --go starts it again`);
      for (const n of SHOWN.filter((x) => s.parts[x])) tell(`   ${n.padEnd(6)} ${s.parts[n].state.padEnd(10)} ${(s.parts[n].health ?? '-').padEnd(10)} ${s.parts[n].status}`);
      const r = countsOf(s);
      if (r) tell(`   the database: from ${r.born} UTC; ${r.now ? 'now' : 'at the last start'} ${r.accounts} accounts, ${r.matches} matches`);
      return badOf(s).length === 0;
    },
    logs: async () => {
      if (o.words[0] && !['setup', ...SHOWN].includes(o.words[0])) throw new Usage(`logs of what? setup, ${SHOWN.join(', ')}`);
      await begin();
      await awake();
      await known();
      for (const l of (await ask('logs', o.words[0])).split('\n').filter(Boolean)) tell(`   ${l}`);
    },
    health: async () => {
      await begin();
      await awake();
      const s = await theState();
      const bad = badOf(s, LASTING);
      tell(bad.length ? `NOT GOOD    ${bad.join(', ')}` : `OK          ${LASTING.join(', ')}`);
      await known();
      if (!world.host) throw new Stop('the machine has no address to give yet: look with status');
      const from = await outside(filesOf(o).url, { env, say: tell, look: true, procs: world.procs });
      tell(from ? 'OK          it answers from outside' : 'NOT GOOD    it does not answer from outside');
      return bad.length === 0 && from;
    },
    metrics: async () => {
      const [days, interval] = { daily: [1, 'PT1H'], weekly: [7, 'PT6H'], monthly: [30, 'P1D'] }[o.words[0] ?? 'daily'] ?? [];
      if (!days) throw new Usage('metrics of daily, weekly or monthly');
      await begin();
      const vm = await needed();
      const span = `${new Date(now() - days * 1440 * MINUTE).toISOString()}/${new Date(now()).toISOString()}`;
      const r = await get(`${p.metrics}&metricnames=${encodeURIComponent('Percentage CPU,Available Memory Bytes,Network In Total,Network Out Total')}&aggregation=average,maximum,minimum,total&interval=${interval}&timespan=${span}`);
      const of = (name, field) => (r.value ?? []).filter((m) => m.name?.value === name).flatMap((m) => m.timeseries ?? []).flatMap((t) => t.data ?? []).map((x) => x[field]).filter((v) => typeof v === 'number');
      const sum = (l) => l.reduce((a, b) => a + b, 0);
      const cpu = of('Percentage CPU', 'average');
      const free = of('Available Memory Bytes', 'minimum');
      tell(`${o.words[0] ?? 'daily'}, ${cpu.length} points`);
      if (cpu.length) tell(`   processor: ${(sum(cpu) / cpu.length).toFixed(1)} % on average, ${Math.max(...of('Percentage CPU', 'maximum')).toFixed(1)} % at most`);
      if (free.length) tell(`   memory: at least ${(Math.min(...free) / 2 ** 30).toFixed(1)} GB were free`);
      tell(`   network: ${(sum(of('Network In Total', 'total')) / 1e9).toFixed(2)} GB in, ${(sum(of('Network Out Total', 'total')) / 1e9).toFixed(2)} GB out (100 GB out a month are free, then about 11 rupees each)`);
      if (powerOf(vm) === 'running') for (const l of (await ask('now')).split('\n').filter(Boolean)) tell(`   now: ${l}`);
    },
    firewall: async () => {
      await begin();
      return wall();
    },
    sleep: async () => {
      await begin();
      const vm = await needed();
      if (powerOf(vm) === 'deallocated') tell('OK          it is asleep already');
      else {
        const r = await change('POST', p.off, undefined, ['the machine off and given back: its hourly price stops', 'its disk with the database and its address stay']);
        if (!r) return;
        await ended(r, 'going to sleep');
        if (powerOf(await get(p.look)) !== 'deallocated') throw new Stop('the machine is not asleep, so it still costs: look with status');
        tell('OK          it is asleep, and its hourly price has stopped');
      }
      tell(`            disk and address go on: about ${REST} rupees a month before tax. Nothing at all costs only after down --go`);
    },
    wake: async () => {
      await begin();
      const vm = await needed();
      if (powerOf(vm) === 'running') tell('OK          the machine is on already');
      else {
        price([vm.properties.hardwareProfile.vmSize in SIZES ? vm.properties.hardwareProfile.vmSize : USUAL[0]]);
        const r = await change('POST', p.on, undefined, ['the machine on: its hourly price begins again']);
        if (!r) return;
        await ended(r, 'waking up');
        tell('OK          the machine is on');
      }
      if (d.go) await settled();
    },
    down: async () => {
      await begin({ shut: true });
      const vm = await theMachine();
      if (!d.go) tell('the world and all it keeps: accounts, matches, keys, the certificate. The next up has another address');
      await remove('vm', 'the machine and its disk');
      await remove('card', 'the network card');
      await remove('address', 'the address');
      await remove('net', 'the network');
      await remove('wall', 'the firewall');
      if (!d.go) return;
      await noDisk(vm ? undefined : 0);
      tell('NOTHING OF THE WORLD IS LEFT, and nothing of it costs any more. (The empty resource group and the key stay: they are free)');
    },
  };

  return answered('azure.mjs', commands, d, say, async () => {
    o = wordsOf(argv, ['go', 'show', 'unpushed', 'fill'], ['size', 'name', 'mail', 'group', 'file', 'repo', 'procs', 'gun']);
    d.go = o.go;
    d.show = o.show;
    if (!Object.hasOwn(commands, o.command ?? '')) throw new Usage(o.command ? `what is ${o.command}?` : 'what shall it do?');
    if (o.size !== undefined && !Object.hasOwn(SIZES, o.size)) throw new Usage(`--size is one of ${Object.keys(SIZES).join(', ')}`);
    if (o.name !== undefined && !['azure', 'sslip'].includes(o.name)) throw new Usage('--name is azure or sslip');
    if (o.group !== undefined && !/^[A-Za-z0-9_-]{1,64}$/.test(o.group)) throw new Usage('--group needs the name of a resource group');
    if (o.repo !== undefined && !/^https:\/\/[a-z0-9.-]+\/[A-Za-z0-9_./-]+$/.test(o.repo)) throw new Usage('--repo needs an https address without a name or a key in it');
    countOf(o);
    if (wrongExtras(o)) throw new Usage(wrongExtras(o));
    hide(o.mail, '<mail>', true);
    if (o.mail !== undefined) {
      try {
        envFile({ MAIL: o.mail });
      } catch {
        throw new Usage('--mail needs an e-mail address');
      }
    }
    world = readWorld(o);
    if (world.host && world.provider !== 'azure') throw new Stop('the kept file is about a world at another provider. Give this one a file of its own with --file, or move the old one away when that world is gone');
    d.secret(world.gate, '<gate>');
    hide(world.host, '<machine\'s name>');
    return commands[o.command]();
  });
}

await started(import.meta.url, run);
