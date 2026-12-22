// A stand-in for Microsoft's program "az", for the test of ../azure_setup.sh. It knows the commands of LIST
// with the options their reference pages name (learn.microsoft.com/cli/azure), and nothing else: any other
// command or option is an error. What the account holds is one object, which the test looks at; every call
// is written down. --query is answered from a list of the questions that the script asks.
//
// The program itself is six lines of bash (PROGRAM) that hand their words to this process and print what
// comes back, because the script calls it some forty times.
//
// account.faults: { "<command>": [how many times it fails, the words] }.
import net from 'node:net';

const PROGRAM = `#!/bin/bash
exec 3<>"/dev/tcp/127.0.0.1/$AZ_PORT" || exit 99
{ printf '%s\\n' "$#"; printf '%s\\0' "$@"; } >&3
read -r code <&3
if [ "$code" = 0 ]; then cat <&3; else cat <&3 >&2; fi
exit "$code"
`;
// (the sizes that are asked about, and the name under which Azure counts their cores)
const FAMILIES = {
  D2als_v6: 'standardDalsv6Family', D2als_v7: 'standardDalsv7Family', D2as_v5: 'standardDASv5Family', D2as_v6: 'standardDasv6Family', D2ls_v5: 'standardDLSv5Family', F2s_v2: 'standardFSv2Family', B2als_v2: 'standardBasv2Family',
};
/** account.sizes and account.others: null is a size that is not named here, false one that is shut, a number so many cores. */
const coresOf = (a, size) => (/^D2als_/.test(size) ? a.sizes[size.slice(-2)] : a.others?.[size]) ?? null;
const LIST = {
  'account show': ['--query', '-o'],
  'account list': ['--query', '-o'],
  rest: ['--method', '--url', '--body', '--query', '-o'],
  'group exists': ['-n'],
  'group show': ['-n', '--query', '-o'],
  'group create': ['-l', '-n', '--tags', '-o'],
  'provider register': ['--namespace', '--wait', '-o'],
  'policy definition create': ['--name', '--display-name', '--mode', '--rules', '-o'],
  'policy assignment list': ['--query', '-o'],
  'policy assignment create': ['--name', '--display-name', '--policy', '--scope', '--params', '-o'],
  'ad signed-in-user show': ['--query', '-o'],
  'ad app list': ['--filter', '--query', '-o'],
  'ad app create': ['--display-name', '--sign-in-audience', '--query', '-o'],
  'ad app credential list': ['--id', '--query', '-o'],
  'ad app credential reset': ['--id', '--display-name', '--end-date', '--query', '-o'],
  'ad sp list': ['--filter', '--query', '-o'],
  'ad sp create': ['--id', '--query', '-o'],
  'role definition list': ['--custom-role-only', '--scope', '--query', '-o'],
  'role definition create': ['--role-definition', '-o'],
  'role definition update': ['--role-definition', '-o'],
  'role assignment list': ['--scope', '--query', '-o'],
  'role assignment create': ['--assignee-object-id', '--assignee-principal-type', '--role', '--scope', '-o'],
  'vm list-skus': ['-l', '--all', '--query', '-o'],
  'vm list-usage': ['-l', '--query', '-o'],
};
const FLAGS = ['--wait', '--all'];
/** The fields of a thing by the names that a rule has for them ("aliases", from the public list of what Azure itself says), and where each stands. */
export const ALIASES = {
  'Microsoft.Compute/disks/diskSizeGB': 'properties.diskSizeGB',
  'Microsoft.Compute/disks/sku.name': 'sku.name',
  'Microsoft.Compute/virtualMachines/sku.name': 'properties.hardwareProfile.vmSize',
  'Microsoft.Compute/virtualMachines/licenseType': 'properties.licenseType',
  'Microsoft.Compute/virtualMachines/storageProfile.imageReference.publisher': 'properties.storageProfile.imageReference.publisher',
  'Microsoft.Compute/virtualMachines/storageProfile.imageReference.offer': 'properties.storageProfile.imageReference.offer',
  'Microsoft.Compute/virtualMachines/storageProfile.imageReference.sku': 'properties.storageProfile.imageReference.sku',
  'Microsoft.Compute/virtualMachines/storageProfile.osDisk.diskSizeGB': 'properties.storageProfile.osDisk.diskSizeGB',
  'Microsoft.Compute/virtualMachines/storageProfile.osDisk.managedDisk.storageAccountType': 'properties.storageProfile.osDisk.managedDisk.storageAccountType',
  'Microsoft.Compute/virtualMachines/storageProfile.dataDisks[*]': 'properties.storageProfile.dataDisks',
  'Microsoft.Compute/virtualMachines/additionalCapabilities.ultraSSDEnabled': 'properties.additionalCapabilities.ultraSSDEnabled',
  'Microsoft.Compute/virtualMachines/networkProfile.networkInterfaceConfigurations[*]': 'properties.networkProfile.networkInterfaceConfigurations',
  'Microsoft.Network/publicIPAddresses/ddosSettings.protectionMode': 'properties.ddosSettings.protectionMode',
  'Microsoft.Network/publicIPAddresses/sku.tier': 'sku.tier',
};
class Wrong extends Error {}
const fail = (words, code = 1) => {
  throw Object.assign(new Wrong(`ERROR: ${words}`), { code });
};
const row = (...cells) => cells.map((c) => c ?? 'None').join('\t');

function answer(a, argv, calls) {
  const words = argv.findIndex((w) => w.startsWith('-'));
  const command = argv.slice(0, words < 0 ? undefined : words).join(' ');
  calls.push({ command, argv });
  if (!Object.hasOwn(LIST, command)) fail(`'${command}' is not in this stand-in`, 2);
  const o = {};
  for (let i = words; i >= 0 && i < argv.length; i += 1) {
    if (!LIST[command].includes(argv[i])) fail(`unrecognized arguments: ${argv[i]}`, 2);
    if (FLAGS.includes(argv[i])) o[argv[i]] = true;
    else o[argv[i]] = argv[i += 1] ?? fail(`argument ${argv[i - 1]}: expected one argument`, 2);
  }
  if (a.faults?.[command]?.[0] > 0) {
    a.faults[command][0] -= 1;
    fail(a.faults[command][1]);
  }
  const q = (answers) => {
    if (!o['--query']) return undefined;
    if (!Object.hasOwn(answers, o['--query'])) fail(`argument --query: this stand-in was not told of ${o['--query']}`, 2);
    return answers[o['--query']];
  };
  const SCOPE = `/subscriptions/${a.sub}/resourceGroups/`;
  const scope = () => {
    const name = o['--scope'].startsWith(SCOPE) ? o['--scope'].slice(SCOPE.length) : '';
    if (!a.groups[name]) fail('(ResourceGroupNotFound) Resource group could not be found.');
    return name;
  };

  // (where a role is given: in the whole subscription, or in one group)
  const place = () => (o['--scope'] === `/subscriptions/${a.sub}` ? (a.whole ??= { roles: [] }) : a.groups[scope()]);

  let out;
  switch (command) {
    case 'account show': out = q({ '[[id, tenantId, state]]': row(a.sub, a.tenant, a.state ?? 'Enabled'), 'user.name': a.user }); break;
    case 'account list': out = q({ "length([?state=='Enabled'])": a.many ?? 1 }); break;
    case 'rest': {
      const [path, version] = o['--url'].split('?api-version=');
      const budgets = `/subscriptions/${a.sub}/providers/Microsoft.Consumption/budgets/`;
      if (path === `/subscriptions/${a.sub}` && version === '2022-12-01' && o['--method'] === 'get') out = q({ 'subscriptionPolicies.spendingLimit': a.free ? 'On' : 'Off' });
      else if (path.startsWith(budgets) && version === '2026-06-01') {
        const name = path.slice(budgets.length);
        if (a.young) fail('Bad Request({"error":{"code":"400","message":"Cost management supports only Enterprise Agreement, Web direct and Microsoft Customer Agreement offer types."}})');
        if (o['--method'] === 'put') a.budgets[name] = { ...JSON.parse(o['--body']).properties, currentSpend: a.money === null ? undefined : { amount: 0, unit: a.money ?? 'INR' } };
        const b = a.budgets[name];
        if (!b) fail('Not Found({"error":{"code":"404","message":"Budget with name not found"}})');
        const unit = b.currentSpend?.unit;
        out = q({ 'properties.currentSpend.unit': unit, '[[properties.amount, properties.timePeriod.startDate, properties.currentSpend.unit]]': row(b.amount, b.timePeriod.startDate, unit) });
      } else if (path.startsWith(`/subscriptions/${a.sub}/providers/Microsoft.Compute/locations/centralindia/providers/Microsoft.Quota/quotas/`) && version === '2025-09-01' && o['--method'] === 'put') {
        const { name, limit } = JSON.parse(o['--body']).properties;
        if (a.services['Microsoft.Quota'] !== 'Registered') fail('Conflict(MissingSubscriptionRegistration)');
        if (path.split('/').at(-1) !== name.value || limit.limitObjectType !== 'LimitValue') fail('Bad Request');
        a.asked = [name.value, limit.value];
        if (a.no) fail('Bad Request({"error":{"code":"ContactSupport","message":"Request failed, please contact support."}})');
        if (!a.silent) a.sizes[/v\d/.exec(name.value)[0]] = limit.value;
      } else if (path.startsWith(SCOPE) && o['--method'] === 'put') {
        // (the mail that comes within minutes: who gets it, and when. Its service may still be on its way)
        const [, group, kind, name] = /^([^/]+)\/providers\/Microsoft\.Insights\/(actionGroups|metricAlerts)\/([a-z-]+)$/.exec(path.slice(SCOPE.length)) ?? fail(`Not Found: ${path}`);
        if (version !== { actionGroups: '2023-01-01', metricAlerts: '2018-03-01' }[kind]) fail(`Bad Request: no api-version ${version} of ${kind}`);
        if (a.services['Microsoft.Insights'] !== 'Registered') {
          a.services['Microsoft.Insights'] = 'Registered';
          fail('Conflict(MissingSubscriptionRegistration)');
        }
        if (a.quiet === kind) fail(`Bad Request({"error":{"code":"BadRequest","message":"${kind} are not for this account."}})`);
        const body = JSON.parse(o['--body']);
        for (const x of body.properties.actions ?? []) if (!a.groups[group].watch?.[x.actionGroupId.split('/').at(-1)]) fail('Bad Request: no such action group');
        (a.groups[group].watch ??= {})[name] = { type: `Microsoft.Insights/${kind}`, name, ...body };
      } else fail(`Not Found: ${path}`);
      break;
    }
    case 'group exists': out = Boolean(a.groups[o['-n']]); break;
    case 'group show': out = q({ '[[location, tags."made-by"]]': row(a.groups[o['-n']].location, a.groups[o['-n']].tags['made-by']) }); break;
    case 'group create': a.groups[o['-n']] = { location: o['-l'], tags: Object.fromEntries([o['--tags'].split('=')]), rules: {}, roles: [] }; break;
    case 'provider register': a.services[o['--namespace']] = a.services[o['--namespace']] === 'Registered' || o['--wait'] ? 'Registered' : 'Registering'; break;
    case 'policy definition create': {
      const rule = JSON.parse(o['--rules'], (k, v) => (k !== 'field' || ['type', 'name', 'location'].includes(v) || Object.hasOwn(ALIASES, v) ? v : fail(`(InvalidPolicyAlias) The policy definition is invalid. The field '${v}' is not an alias.`)));
      a.rules[o['--name']] = { mode: o['--mode'], rule };
      break;
    }
    // (a rule of Azure's own that some new accounts have: account.places)
    case 'policy assignment list': out = q({ "[?displayName=='Allowed resource deployment regions'].parameters.*.value | [][] | join(' ', @)": a.places?.join(' ') ?? '' }); break;
    case 'policy assignment create': {
      const own = a.rules[o['--policy']];
      if (!own && !/^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$/.test(o['--policy'])) fail('(PolicyDefinitionNotFound) The policy definition could not be found.');
      a.groups[scope()].rules[o['--name']] = { policy: o['--policy'], params: o['--params'] ? JSON.parse(o['--params']) : undefined };
      break;
    }
    case 'ad signed-in-user show': out = q({ mail: a.mail ?? '' }); break;
    case 'ad app list': out = q({ '[0].appId': a.app && o['--filter'] === `displayName eq '${a.app.name}'` ? a.app.id : '' }); break;
    case 'ad app create':
      a.app = { id: '33333333-3333-4333-8333-333333333333', name: o['--display-name'], who: o['--sign-in-audience'], keys: [] };
      out = q({ appId: a.app.id });
      break;
    case 'ad app credential list': out = q({ 'max([].endDateTime)': a.app.keys.map((k) => k.until).sort().at(-1) ?? '' }); break;
    case 'ad app credential reset':
      a.made = (a.made ?? 0) + 1;
      a.app.keys = [{ until: o['--end-date'], word: a.odd >= a.made ? 'with+a/sign=in-it-that-is-odd' : `wOrd~number.${a.made}-of_nobody` }];
      out = q({ password: a.app.keys[0].word });
      break;
    case 'ad sp list': out = q({ '[0].id': a.sp && o['--filter'] === `appId eq '${a.app.id}'` ? a.sp : '' }); break;
    case 'ad sp create':
      a.sp = '44444444-4444-4444-8444-444444444444';
      out = q({ id: a.sp });
      break;
    case 'role definition list': {
      const name = /^\[\?roleName=='([^']+)'\]\.\[id, join\(' ', sort\(permissions\[0\]\.actions\)\)\]$/.exec(o['--query'])?.[1] ?? fail('argument --query: another one');
      const r = a.roles[name];
      out = r ? row(r.id, [...r.Actions].sort().join(' ')) : '';
      break;
    }
    case 'role definition create':
    case 'role definition update': {
      const r = JSON.parse(o['--role-definition']);
      const name = r.Name ?? r.roleName;
      if ((command === 'role definition create') === Object.hasOwn(a.roles, name)) fail(`(RoleDefinition) ${name}: wrong of the two`);
      a.roles[name] = { ...r, id: r.id ?? `/subscriptions/${a.sub}/providers/Microsoft.Authorization/roleDefinitions/55555555-5555-4555-8555-555555555555` };
      break;
    }
    case 'role assignment list': {
      const sp = /^\[\?principalId=='([^']+)'\]\.roleDefinitionName \| \[0\]$/.exec(o['--query'])?.[1] ?? fail('argument --query: another one');
      out = place().roles.find((r) => r.sp === sp)?.role ?? '';
      break;
    }
    case 'role assignment create':
      if (!a.roles[o['--role']]) fail(`Role '${o['--role']}' doesn't exist.`);
      if (!a.roles[o['--role']].AssignableScopes.includes(o['--scope'])) fail(`(InvalidRoleAssignment) the role can not be given at ${o['--scope']}`);
      place().roles.push({ sp: o['--assignee-object-id'], kind: o['--assignee-principal-type'], role: o['--role'] });
      break;
    case 'vm list-skus': {
      if (a.services['Microsoft.Compute'] !== 'Registered') fail('the service is not switched on');
      const names = JSON.parse(/^\[\?resourceType=='virtualMachines' && contains\(`(\[[^`]+\])`, name\)\]\.\[name, family, to_string\(restrictions\[\?type=='Location'\]\.reasonCode\)\]$/.exec(o['--query'])?.[1] ?? fail('argument --query: another one'));
      out = Object.entries(FAMILIES).filter(([s]) => names.includes(`Standard_${s}`) && coresOf(a, s) !== null).map(([s, f]) => row(`Standard_${s}`, f, JSON.stringify(coresOf(a, s) === false ? ['NotAvailableForSubscription'] : []))).join('\n');
      break;
    }
    case 'vm list-usage':
      out = q({ '[].[name.value, limit, currentValue]': [['cores', a.cores ?? 10], ...Object.entries(FAMILIES).map(([s, f]) => [f.replace(/^standardDalsv6/, 'StandardDalsv6'), coresOf(a, s) || 0])].map(([f, n]) => row(f, n, a.used?.[f] ?? 0)).join('\n') });
      break;
    default: fail('nothing');
  }
  return o['-o'] !== 'none' && out !== undefined && out !== '' ? `${out}\n` : '';
}

export async function az(account) {
  const calls = [];
  const server = net.createServer(async (socket) => {
    let text = Buffer.alloc(0);
    for await (const part of socket) {
      text = Buffer.concat([text, part]);
      const at = text.indexOf(10);
      const argv = text.subarray(at + 1).toString().split('\0').slice(0, -1);
      if (at < 0 || argv.length < Number(text.subarray(0, at))) continue;
      try {
        socket.end(`0\n${answer(account, argv, calls)}`);
      } catch (e) {
        socket.end(`${e.code ?? 97}\n${e instanceof Wrong ? e.message : e.stack}\n`);
      }
    }
  });
  await new Promise((r) => server.listen(0, '127.0.0.1', r));
  return { PROGRAM, calls, port: server.address().port, stop: () => server.close() };
}
