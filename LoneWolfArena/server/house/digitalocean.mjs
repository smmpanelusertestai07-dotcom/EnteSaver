#!/usr/bin/env node
// A MATCH HOST IN BENGALURU AT DIGITALOCEAN (HOUSE.txt in this folder), made over the provider's API and nothing else: no
// SSH, and no password that anybody has.
//
//   node house/digitalocean.mjs plan --api <https address> --commit <hash> [--cores 4|2|8] [--name b1] [--host <name>]
//                                              what up would send, and nothing sent
//   node house/digitalocean.mjs up ... --go    the whole way. From the machine on it costs money. The same line again goes on
//                                              where it stopped, and starts a machine that is switched off
//   node house/digitalocean.mjs state          machine, address, the look from outside, money; ends with 1 when something is wrong
//   node house/digitalocean.mjs again --go     a machine that hangs: off and on again (its matches end)
//   node house/digitalocean.mjs away --go      everything away that up made: then nothing costs any more
//
//   --go        without it nothing that changes anything is sent: it is only printed
//   --cores     the largest size to try, with cores of its own (4 without it); a smaller one follows when the account may
//               not have it yet
//   --show      addresses and numbers as they are
//
// The token: DIGITALOCEAN_TOKEN, or a dummy where a proxy puts the real one in. Its rights (Custom Scopes): all four of
// droplet, reserved_ip, ssh_key and uptime; and only "read" of account, billing, image, sizes, regions and actions. Such a
// token reaches every machine of the account, so what this tool may do is only in the list below (callsOf): one machine, one
// address, one look from outside, all with their name, and nothing of what it did not make. Anything else is refused here,
// before it leaves.
//
// How a thing is known as ours: the machine, the key and the look from outside by their exact name, house-<name>; the address
// because our machine has it. An address in Bengaluru that no machine has (a run was cut off) is taken, not a second one: it
// serves nobody and costs money.
//
// THE FIREWALL is the one inside the machine (machine/setup.sh). The provider's own cuts every running match when it moves the
// machine to another of its computers (docs.digitalocean.com/products/networking/firewalls/details/limits, 4 Aug 2026), and it
// would close nothing more: SSH is off before anything else starts, and the only key it would take is of nobody.
import { readFileSync } from 'node:fs';
import { LOST, MINUTE, Stop, Usage, answered, clientOf, commitOf, desk, gitOf, keyOfNobody, started, wordsOf } from '../world/machine.mjs';
import { repoOf } from '../world/vps.mjs';
import { FORMS, LIMIT, textOf } from './start.mjs';

const API = 'https://api.digitalocean.com/v2';
export const REGION = 'blr1';                       // Bengaluru
const IMAGE = 'ubuntu-24-04-x64';
const DUMMY = 'put-in-by-the-proxy';
const ALL = '?per_page=200';
const LOOK_FROM = ['se_asia', 'eu_west'];
const HERE = 'LoneWolfArena/server/house';

// ------------------------------------------------------------ the calls, and what they may carry

/** Sizes whose cores nobody shares: CPU-Optimized and General Purpose. */
const OWN = /^(?:c2?|gd?)-[a-z0-9-]{1,30}$/;
const KEY = /^ssh-rsa [A-Za-z0-9+/]+={0,2}$/;
const TEXT = (t) => typeof t === 'string' && t.startsWith('#!/bin/bash\n') && Buffer.byteLength(t) <= LIMIT;
const WELL = /^https:\/\/[a-z0-9][a-z0-9.-]{2,98}\/house\/well$/;
const MAIL = /^[^\s@"<>]{1,64}@[^\s@"<>]{3,190}$/;
// (backups cost a fifth more, and there is nothing on it to keep; the agent would open a shell in the browser; an agent for
// measuring is not needed: the machine measures itself)
const machineOf = ({ own, size, key, text }) => ({
  name: own, region: REGION, size, image: IMAGE, ssh_keys: [key], backups: false, ipv6: false, monitoring: false, with_droplet_agent: false, user_data: text,
});
const alarmOf = (own, mail) => ({ name: `${own} is not well`, type: 'down_global', notifications: { email: [mail], slack: [] }, period: '2m' });

/** The calls this tool may make for the machine own; id, ip, key, check: the numbers of its parts, once they are known. */
export function callsOf({ own, id = null, ip = null, key = null, check = null }) {
  const path = (p) => new RegExp(`^${p.replace(/[.?/]/g, '\\$&')}$`);
  const calls = [
    ['GET', path('/account')],
    ['GET', path('/customers/my/balance')],
    ...['/sizes', '/droplets', '/reserved_ips', '/account/keys', '/uptime/checks'].map((p) => ['GET', path(p + ALL)]),
    ['POST', path('/account/keys'), { name: own, public_key: KEY }],
    ['POST', path('/reserved_ips'), { region: REGION }],
    ['POST', path('/uptime/checks'), { name: own, type: 'https', target: WELL, regions: LOOK_FROM, enabled: true }],
  ];
  if (key !== null) calls.push(['POST', path('/droplets'), machineOf({ own, size: OWN, key, text: TEXT })], ['DELETE', path(`/account/keys/${key}`)]);
  if (id !== null) {
    calls.push(['GET', path(`/droplets/${id}`)], ['DELETE', path(`/droplets/${id}`)]);
    for (const type of ['power_on', 'power_cycle']) calls.push(['POST', path(`/droplets/${id}/actions`), { type }]);
  }
  if (ip !== null) calls.push(['DELETE', path(`/reserved_ips/${ip}`)]);
  if (ip !== null && id !== null) calls.push(['POST', path(`/reserved_ips/${ip}/actions`), { type: 'assign', droplet_id: id }]);
  if (check !== null) {
    calls.push(['GET', path(`/uptime/checks/${check}/state`)], ['GET', path(`/uptime/checks/${check}/alerts${ALL}`)]);
    calls.push(['POST', path(`/uptime/checks/${check}/alerts`), alarmOf(own, MAIL)], ['DELETE', path(`/uptime/checks/${check}`)]);
  }
  return calls;
}

/** From the provider's list the cheapest size with cores of its own for each number of them, from most down. */
export const sizesOf = (sizes, most) => [8, 4, 2].filter((n) => n <= most).flatMap((n) => sizes
  .filter((s) => OWN.test(s?.slug ?? '') && s.available === true && s.vcpus === n && s.memory >= 4096 && (s.regions ?? []).includes(REGION) && s.price_monthly > 0 && s.price_monthly <= 40 * n)
  .sort((a, b) => a.price_monthly - b.price_monthly).slice(0, 1));

/** What the provider says when it says no, in plain words. */
export function wrongOf(status, answer) {
  const said = typeof answer?.message === 'string' && answer.message ? ` (${answer.message.slice(0, 300)})` : '';
  if (status === 401) return `the token is not taken: it is not there, it has ended, or it was cut when it was pasted${said}`;
  if (status === 403) return `the token has not the right for this${said}. The rights it needs are in the head of digitalocean.mjs`;
  if (status >= 500) return `the provider has a fault of its own, HTTP ${status}${said}`;
  return `the provider says no, HTTP ${status}${said}`;
}

// ------------------------------------------------------------ the tool

const day = (iso) => String(iso).slice(0, 16).replace('T', ' ');
const COMMANDS = { plan: 1, up: 1, state: 1, again: 1, away: 1 };

export async function run(argv, {
  api = API, env = process.env, say = console.log, sleep = (ms) => new Promise((r) => setTimeout(r, ms)), now = Date.now, git = gitOf,
  form = () => readFileSync(new URL('./start.sh', import.meta.url), 'utf8'),
} = {}) {
  if (api !== API && !/^http:\/\/127\.0\.0\.1:\d+$/.test(api)) throw new Stop('the token goes to the provider only');
  const d = desk({ say, sleep, now });
  const { tell } = d;
  const token = (env.DIGITALOCEAN_TOKEN ?? '').trim() || DUMMY;
  if (token !== DUMMY) d.secret(token, '<token>');
  // (a call as it is said: without the numbers)
  d.short = (path) => path.replace(/\?.*$/, '').replace(/\/(?:\d+(?:\.\d+){3}|\d+|[0-9a-f]{8}-[0-9a-f-]{27}|null)(?=\/|$)/g, '');
  let o = { words: [] };
  let own = '';
  const known = { id: null, ip: null, key: null, check: null };
  const calls = [];
  const know = (more) => {
    for (const [k, v] of Object.entries(more)) {
      const good = { id: Number.isSafeInteger, key: Number.isSafeInteger, ip: (x) => /^\d{1,3}(?:\.\d{1,3}){3}$/.test(x), check: (x) => /^[0-9a-f-]{36}$/.test(x) }[k];
      if (v !== null && !good(v)) throw new Stop(`the provider's answer has no ${k === 'ip' ? 'address' : 'number'} for it (${LOST})`);
      known[k] = v;
      if (v !== null) d.hide(v, { id: '<machine>', key: '<key>', ip: '<address>', check: '<look>' }[k]);
    }
    calls.splice(0, calls.length, ...callsOf({ own, ...known }));
  };
  // (each call on a line of its own: one that is kept may be closed over there just when the next change goes out on it, and
  // then nobody knows whether that was done)
  const send = clientOf({
    api, calls, tell, sleep, now, leaks: d.leaks, headers: async () => ({ authorization: `Bearer ${token}`, connection: 'close' }),
    wrong: (status, answer, method, path) => Object.assign(new Stop(`${method} ${d.short(path)}: ${wrongOf(status, answer)}`), { status, lost: method !== 'GET' && status >= 500 }),
  });
  const part = (body, key, path) => {
    if (body?.[key] === undefined || body[key] === null) throw new Stop(`${d.short(path)}: an answer that does not read. Is it the provider that answers here?`);
    return body[key];
  };
  const get = async (path, key) => part((await send('GET', path)).body, key, path);
  const list = async (path, key) => {
    const { body } = await send('GET', path + ALL);
    const all = part(body, key, path);
    // (a list that does not read, or is not whole, is not an empty one: nobody may take what costs money for gone)
    if (!Array.isArray(all) || (body.meta?.total ?? 0) > all.length) throw new Stop(`${path}: more than this tool can read`);
    return all;
  };
  const change = (method, path, body, ...lines) => d.change(send, method, path, body, lines);
  // (what the machine can do without: a token that may not do it is no reason to stop)
  const may = (work) => work().catch((e) => {
    if (e.status === 403) return null;
    throw e;
  });
  const the = (all, what) => {
    const mine = all.filter((x) => x.name === own);
    if (mine.length > 1) throw new Stop(`${mine.length} ${what} are called ${own}: the owner takes the wrong one away in the control panel`);
    return mine[0] ?? null;
  };

  // ---- what is there
  const there = async () => {
    const all = await list('/droplets', 'droplets');
    const m = the(all, 'machines');
    const ips = await list('/reserved_ips', 'reserved_ips');
    const free = ips.filter((x) => !x.droplet && x.region?.slug === REGION);
    const ip = ips.find((x) => m && x.droplet?.id === m.id) ?? free[0] ?? null;
    const looks = await may(() => list('/uptime/checks', 'checks'));
    const look = the(looks ?? [], 'looks from outside');
    const key = the(await list('/account/keys', 'ssh_keys'), 'keys');
    know({ id: m?.id ?? null, ip: ip?.ip ?? null, check: look?.id ?? null, key: key?.id ?? null });
    return { m, ip, look, key, blind: looks === null, others: all.length - (m ? 1 : 0), lonely: ips.filter((x) => !x.droplet && x !== ip).length };
  };
  const account = async () => {
    const a = await get('/account', 'account');
    if (a.email) d.hide(a.email, '<the account\'s mail>', true);
    return a;
  };
  // (the name that leads to an address without anybody setting it up; and the name the look from outside keeps for us)
  const plain = () => `${known.ip?.replaceAll('.', '-') ?? '<address>'}.sslip.io`;
  const hostOf = ({ look }) => WELL.exec(look?.target ?? '')?.[0].split('/')[2] ?? null;
  const end = (m, host, how) => tell(`HOUSE ${o.name} ${host ?? '-'} ${m?.size_slug ?? '-'} ${REGION} ${how}`);
  const seen = async () => {
    const { regions = {} } = await get(`/uptime/checks/${known.check}/state`, 'state');
    return LOOK_FROM.map((r) => regions[r]?.status ?? 'CHECKING');
  };
  const runs = (limit = 10 * MINUTE) => d.until('the machine starts', limit, async () => {
    const m = await get(`/droplets/${known.id}`, 'droplet');
    return m.status === 'active' ? m : null;
  });
  // (the provider looks from two places, once a minute, at the address that is there only while the machine is well)
  const answers = (limit = 40 * MINUTE) => d.until('the machine answers', limit, async () => (await seen()).includes('UP'), 20000, ': the same line again goes on waiting. HOUSE.txt, WHEN IT DOES NOT COME UP, says where to look');

  const work = {
    async up() {
      const { commit } = commitOf(git, o.commit, tell, { go: d.go, unpushed: null });
      const [operator, start] = ['operator.txt', 'start.sh'].map((f) => git(['show', `${commit}:${HERE}/${f}`]));
      if (!operator) throw new Stop('that commit has no house/operator.txt: house.mjs keys, then a commit of the public file');
      if (start !== form()) throw new Stop('the start.sh here is not that of the commit: git checkout that commit, or take the one that is here');
      const a = await account();
      if (a.status !== 'active') throw new Stop(`the account is "${a.status}": ${(a.status_message || 'no reason is given').replace(/\.\s*$/, '')}. The owner writes to the provider's support, and opens no second account`);
      const x = await there();
      let { m } = x;
      const repo = o.repo ?? repoOf(git(['remote', 'get-url', 'origin']));
      const sizes = m ? [] : sizesOf(await list('/sizes', 'sizes'), Number(o.cores));
      if (!m) {
        if (!sizes.length) throw new Stop('no size with cores of its own stands in Bengaluru now');
        if (x.others >= a.droplet_limit) throw new Stop(`the account may have ${a.droplet_limit} machines, and has them`);
      }

      if (!known.ip) {
        const r = await change('POST', '/reserved_ips', { region: REGION }, 'an address that stays; free while a machine has it, else $5 a month');
        if (r) know({ ip: part(r.body, 'reserved_ip', '/reserved_ips').ip });
      }
      const kept = hostOf(x), host = o.host ?? kept ?? plain();
      if (o.host) tell(`NOTE        ${o.host} has to lead to the same address as ${plain()} (an A record), before the machine can get its certificate`);
      // (the look comes before the machine: its address keeps the name, also when this run is cut off)
      if (known.check && kept !== host) {
        await change('DELETE', `/uptime/checks/${known.check}`, undefined, `it looks at ${kept}. (A machine that is there takes another name by the order host)`);
        if (d.go) know({ check: null });
      }
      if (x.blind) tell('NOTE        nobody looks from outside, and no alarm: the token has not the rights of uptime');
      else if (!known.check) {
        const r = await change('POST', '/uptime/checks', { name: own, type: 'https', target: `https://${host}/house/well`, regions: LOOK_FROM, enabled: true }, 'a look from outside, every minute from two places (the first one of an account is free, each more $1 a month)');
        if (r) know({ check: part(r.body, 'check', '/uptime/checks').id });
      }

      if (!m) {
        if (known.key === null) {
          const r = await change('POST', '/account/keys', { name: own, public_key: keyOfNobody() }, 'a key of nobody: its private half is gone already. Without one a root password would be sent by mail');
          if (r) know({ key: part(r.body, 'ssh_key', '/account/keys').id });
        }
        let no = null;
        for (const s of sizes) {
          const text = textOf({ name: o.name, host: d.go ? host : 'example.sslip.io', api: o.api, repo, commit, operator, free: Math.floor((s.transfer ?? 0) * 1000) });
          try {
            const r = await change('POST', '/droplets', machineOf({ own, size: s.slug, key: known.key, text }),
              `${s.slug}: ${s.vcpus} cores of its own, ${s.memory / 1024} GB, $${s.price_monthly} a month before tax, counted by the second; switched off it costs the same`,
              `Ubuntu 24.04, the start text for commit ${commit.slice(0, 12)} (${Buffer.byteLength(text)} bytes, nothing secret), no password, no agent, no backups`);
            m = r ? part(r.body, 'droplet', '/droplets') : { size_slug: s.slug };
            no = null;
            break;
          } catch (e) {
            if (e.lost) {                             // (made or not? The list knows it after a while)
              m = await d.until('the machine in the list', 2 * MINUTE, async () => the(await list('/droplets', 'droplets'), 'machines'), 10000, `. ${LOST}`);
              no = null;
              break;
            }
            if (e.status !== 422) throw e;
            no = e;
            tell(`NOTE        not this size: ${e.message}`);
          }
        }
        if (no) {
          await work.away();
          throw new Stop(`the account gets no machine with cores of its own yet. They open when $50 are paid in advance (Billing in the control panel); then the same line again. ${no.message}`);
        }
        if (d.go) know({ id: m.id });
      } else if (m.status === 'off') {
        await change('POST', `/droplets/${known.id}/actions`, { type: 'power_on' }, 'the machine is switched off: on again');
      } else tell(`OK          the machine is there: ${m.size_slug}, ${m.status}, since ${day(m.created_at)}`);
      if (d.go) m = await runs();

      if (!d.go || x.ip?.droplet?.id !== known.id) {
        await change('POST', `/reserved_ips/${known.ip}/actions`, { type: 'assign', droplet_id: known.id }, 'the address goes to the machine');
        if (d.go) await d.until('the address on the machine', 5 * MINUTE, async () => (await list('/reserved_ips', 'reserved_ips')).some((i) => i.ip === known.ip && i.droplet?.id === known.id));
      }
      if (known.key !== null || !d.go) {
        await change('DELETE', `/account/keys/${known.key}`, undefined, 'the key of nobody goes out of the account');
        if (d.go) know({ key: null });
      }
      if (x.blind) {
        end(m, host, d.go ? 'MADE. Whether it answers: house.mjs state in ten minutes' : 'WOULD BE MADE. Nothing was sent: --go does it');
        return true;
      }
      if (d.go) {
        tell('WAIT        the machine sets itself up: 5 to 15 minutes, and nothing is seen of it before. This may be cut off: the same line again goes on');
        await answers();
        tell('OK          the machine answers from outside, with its certificate');
      }
      // (the alarm comes last: while the machine sets itself up it would only cry)
      if (!d.go || !(await list(`/uptime/checks/${known.check}/alerts`, 'alerts')).length) {
        if (d.go && !a.email_verified) tell('NOTE        no alarm: the account\'s mail is not confirmed yet. The owner presses the link in its first mail; then the same line again');
        else await change('POST', `/uptime/checks/${known.check}/alerts`, alarmOf(own, a.email), 'a mail to the account\'s own address when it is not well for two minutes, and one when it is again');
      }
      end(m, host, d.go ? 'ready' : 'WOULD BE MADE. Nothing was sent: --go does it');
      return true;
    },

    async state() {
      let bad = 0;
      const line = (level, what, words) => {
        if (level === 'bad') bad += 1;
        tell(`${{ ok: '  ok  ', look: ' LOOK ', bad: 'WRONG ' }[level]}${what.padEnd(10)}${words}`);
      };
      const a = await account();
      line(a.status === 'active' ? 'ok' : 'bad', 'account', `${a.status}${a.status_message ? `: ${a.status_message}` : ''}`);
      const x = await there();
      const { m } = x;
      const host = hostOf(x) ?? (x.ip ? plain() : null);
      line(m?.status === 'active' ? 'ok' : 'bad', 'machine', m ? `${m.size_slug}, ${m.status}, since ${day(m.created_at)}${m.status === 'off' ? ': up --go starts it' : ''}` : 'none');
      line(m && x.ip?.droplet?.id === m.id ? 'ok' : 'bad', 'address', !x.ip ? 'none' : x.ip.droplet ? 'on the machine' : 'on no machine: it costs $5 a month');
      if (x.look) {
        const how = await seen();
        line(how.includes('UP') ? how.includes('DOWN') ? 'look' : 'ok' : 'bad', 'outside', `seen from ${LOOK_FROM.map((r, i) => `${r}: ${how[i]}`).join(', ')}`);
        if (!(await list(`/uptime/checks/${known.check}/alerts`, 'alerts')).length) line('look', 'alarm', 'none: up --go makes it');
      } else line(x.blind ? 'look' : 'bad', 'outside', x.blind ? 'the token may not see it' : 'nobody looks: up --go makes it');
      const b = await may(() => send('GET', '/customers/my/balance').then((r) => r.body));
      const [left, used] = [-Number(b?.month_to_date_balance), Number(b?.month_to_date_usage)];
      const daily = (m?.size?.price_hourly ?? 0) * 24;
      if (!Number.isFinite(left) || !Number.isFinite(used)) line('look', 'money', b ? 'the balance does not read' : 'the token may not see it');
      else if (left <= 0) line('look', 'money', `$${used.toFixed(2)} used this month, nothing paid in advance: $${(-left).toFixed(2)} will be taken from the card, and when that fails the machines go off`);
      else line(daily && left / daily < 4 ? 'bad' : daily && left / daily < 14 ? 'look' : 'ok', 'money', `$${used.toFixed(2)} used this month, $${left.toFixed(2)} in advance${daily ? `: enough for ${Math.floor(left / daily)} days` : ''}`);
      if (x.lonely) line('look', 'address', `${x.lonely} more that no machine has: each costs $5 a month`);
      if (x.others) line('look', 'others', `${x.others} more machine${x.others === 1 ? '' : 's'} in this account`);
      tell(bad ? `NOT WELL    ${bad} thing${bad === 1 ? '' : 's'} wrong` : `WELL        nothing is wrong. How it is inside: house.mjs state ${host}`);
      end(m, host, bad ? 'NOT WELL' : 'ready');
      return bad === 0;
    },

    async again() {
      const x = await there();
      if (!x.m) throw new Stop('there is no machine of this name');
      await change('POST', `/droplets/${known.id}/actions`, { type: x.m.status === 'off' ? 'power_on' : 'power_cycle' }, 'off and on again, as with a switch: the matches on it end, what it knows of itself stays');
      if (!d.go) return true;
      await sleep(2 * MINUTE);
      const m = await runs();
      if (known.check) await answers(15 * MINUTE);
      end(m, hostOf(x), known.check ? 'ready' : 'runs again');
      return true;
    },

    async away() {
      const x = await there();
      if (!x.m && !x.ip && !x.look && !x.key) {
        tell('OK          nothing of it is there');
        return true;
      }
      if (x.look) await change('DELETE', `/uptime/checks/${known.check}`, undefined, 'the look from outside, and its alarm');
      if (x.m) {
        await change('DELETE', `/droplets/${known.id}`, undefined, 'the machine: from now on it costs nothing, and its keys are gone for ever');
        if (d.go) await d.until('the machine is gone', 10 * MINUTE, async () => !the(await list('/droplets', 'droplets'), 'machines'), 5000, ': look with state');
      }
      if (x.ip) {
        if (d.go) await d.until('the address is free', 5 * MINUTE, async () => (await list('/reserved_ips', 'reserved_ips')).some((i) => i.ip === known.ip && !i.droplet && !i.locked), 5000, ': the same line again');
        await change('DELETE', `/reserved_ips/${known.ip}`, undefined, 'the address: nobody gets it back');
      }
      if (x.key) await change('DELETE', `/account/keys/${known.key}`, undefined, 'the key of nobody');
      if (!d.go) return true;
      const y = await there();
      if (y.m || y.look || y.key) throw new Stop('something of it is still there: the same line again');
      if (y.ip || y.lonely) tell(`NOTE        ${y.lonely + (y.ip ? 1 : 0)} address${y.lonely ? 'es' : ''} without a machine, not of this one: $5 a month each`);
      end(null, null, 'AWAY, nothing of it is left that costs money');
      return true;
    },
  };

  return answered('digitalocean.mjs', COMMANDS, d, (l) => say(d.veil(l.replace('node world/', 'node house/'))), async () => {
    o = wordsOf(argv, ['go', 'show'], ['api', 'commit', 'cores', 'name', 'host', 'repo']);
    if (!Object.hasOwn(COMMANDS, o.command ?? '') || o.words.length) throw new Usage(o.command ? `what is ${[o.command, ...o.words].join(' ')}?` : 'what shall it do?');
    o.name ??= 'b1';
    o.cores ??= '4';
    if (o.command === 'plan' && o.go) throw new Usage('plan sends nothing: up --go does');
    for (const [k, form_] of [['name', FORMS.NAME], ['cores', /^[248]$/], ['host', FORMS.HOST], ['repo', FORMS.REPO]]) if (o[k] !== undefined && !form_.test(o[k])) throw new Usage(`--${k} has not the form it should have`);
    if ((o.command === 'plan' || o.command === 'up') && (!FORMS.API.test(o.api ?? '') || !o.commit)) throw new Usage('it needs --api https://<the name of the live wa-api> and --commit <hash>');
    [d.go, d.show, own] = [o.go, o.show, `house-${o.name}`];
    know({});
    return work[o.command === 'plan' ? 'up' : o.command]();
  });
}

await started(import.meta.url, run);
