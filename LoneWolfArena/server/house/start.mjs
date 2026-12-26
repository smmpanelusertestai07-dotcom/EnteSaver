// THE START TEXT AND THE ORDERS (HOUSE.txt): what goes to a machine, written and looked at here before it goes.
//
//   textOf({ name, host, api, repo, commit, cores, free, hours, operator, orders, reserve, mail })    start.sh, filled in
//   operatorOf(text)                                                                            the public key file
//   orderOf({ machine, what, when, from, until, number }, key)                                  one signed order
//
// Nothing secret can come into the text: what it takes is this list, each value with its form, and the operator's
// keys are the public ones. google.sh fills in the same file with the same forms.
import { readFileSync } from 'node:fs';
import { sign } from './seal.mjs';

const FORM = readFileSync(new URL('./start.sh', import.meta.url), 'utf8');
/** The least that any provider takes in its field for this, in bytes (HOUSE.txt has the list). */
export const LIMIT = 16384;
export const ORDERS_AT = 'LoneWolfArena/server/house/orders';

const KEY = /^[A-Za-z0-9+/]{43}=$/;
const NAME = /^[a-z][a-z0-9-]{0,28}[a-z0-9]$/;
const HTTPS = /^https:\/\/[a-z0-9.-]+(?:\/[A-Za-z0-9._~%?&=/-]*)?$/;
export const FORMS = {
  NAME,
  HOST: /^(?=.{4,100}$)[a-z0-9](?:[a-z0-9-]*[a-z0-9])?(?:\.[a-z0-9](?:[a-z0-9-]*[a-z0-9])?)+$/,
  API: /^https:\/\/[a-z0-9.-]+$/,
  REPO: /^https:\/\/[a-z0-9.-]+\/[A-Za-z0-9_./-]+$/,
  COMMIT: /^[0-9a-f]{40}$/,
  CORES: /^(?:[1-9]\d?)?$/,
  FREE_GB: /^\d{1,6}$/,
  HOURS: /^(?:[1-9]|[1-6]\d|7[0-2])?$/,
  SEAL: KEY,
  SIGN: KEY,
  ORDERS: HTTPS,
  RESERVE: new RegExp(`${HTTPS.source}|^$`),
  CERTS: /^(?:email [A-Za-z0-9][A-Za-z0-9._+-]*@[A-Za-z0-9.-]+|local_certs)?$/,
};
const SAID = {
  NAME: '--name: small letters, digits and -, 2 to 30 of them', HOST: '--host: a name such as match.example.in', API: '--api: https://<the name of the live wa-api>, nothing after it',
  COMMIT: '--commit: all 40 characters', CORES: '--cores: a number (without it the machine uses all it has)', FREE_GB: '--free-gb: how many GB may leave the machine in a month before that costs money (0: it does not matter)',
  HOURS: '--hours: after how many hours the machine switches itself off, 72 at most (without it: never)',
  SEAL: 'the operator\'s file has no line "seal <key>"', SIGN: 'the operator\'s file has no line "sign <key>"', CERTS: '--mail: an e-mail address',
};

/** The operator's public keys from the text of their file: lines "seal <key>" and "sign <key>". */
export function operatorOf(text) {
  const key = (word) => new RegExp(`^${word} ([A-Za-z0-9+/]{43}=)\\s*$`, 'm').exec(String(text))?.[1] ?? '';
  return { SEAL: key('seal'), SIGN: key('sign') };
}

/** Where a machine's orders lie by itself: its file on the repository's branch main, and the same one through the provider's API, which keeps no old copy. */
export function ordersOf(repo, name) {
  const m = /^https:\/\/github\.com\/([A-Za-z0-9_.-]+)\/([A-Za-z0-9_.-]+?)(?:\.git)?$/.exec(repo);
  if (!m) return { ORDERS: '', RESERVE: '' };
  const file = `${ORDERS_AT}/${name}.txt`;
  return { ORDERS: `https://raw.githubusercontent.com/${m[1]}/${m[2]}/main/${file}`, RESERVE: `https://api.github.com/repos/${m[1]}/${m[2]}/contents/${file}?ref=main` };
}

export function textOf({ name, host, api, repo, commit, cores = '', free = 0, hours = '', operator, orders, reserve, mail }) {
  const own = ordersOf(repo ?? '', name);
  const vars = {
    NAME: name, HOST: host, API: api, REPO: repo, COMMIT: commit, CORES: String(cores), FREE_GB: String(free), HOURS: String(hours), ...operatorOf(operator),
    ORDERS: orders ?? own.ORDERS, RESERVE: reserve ?? own.RESERVE, CERTS: mail === 'local_certs' ? mail : mail ? `email ${mail}` : '',
  };
  for (const [k, form] of Object.entries(FORMS)) if (typeof vars[k] !== 'string' || !form.test(vars[k])) throw new Error(SAID[k] ?? `${k} has not the form it should have`);
  const text = FORM.replace(/@([A-Z_]+)@/g, (all, k) => vars[k] ?? all);
  if (Buffer.byteLength(text) > LIMIT) throw new Error(`the start text has ${Buffer.byteLength(text)} bytes, and some providers take ${LIMIT}`);
  return text;
}

/** What an order may say; machine/lib.sh looks at it once more, in the same way. */
export const DO = /^(?:run [0-9a-f]{40}|restart|join|host [a-z0-9.-]{4,100}|limits [A-Za-z0-9+/=]{60,3000}|keys-gone|keys-again|check|load|load [a-z,]{2,20}|stop)$/;

export function orderOf({ machine, what, when = 'quiet', from, until, number }, key) {
  if (!NAME.test(machine)) throw new Error(SAID.NAME);
  if (!DO.test(what)) throw new Error(`no machine knows this order: ${what.slice(0, 60)}`);
  if (when !== 'quiet' && when !== 'now') throw new Error('an order is done now, or in a quiet moment');
  if (![number, from, until].every((n) => Number.isInteger(n) && n > 1e8 && n < 1e11) || until <= from) throw new Error('an order needs a number and a time from when until when');
  const text = `house 1\nnumber ${number}\nmachine ${machine}\nfrom ${from}\nuntil ${until}\nwhen ${when}\ndo ${what}\n`;
  return `${text}signed ${sign(key, text)}\n`;
}
