// THE DAY'S PORTION OF THE FREE PLAN. For nothing, Cloudflare lets a whole account have 100,000 requests a day, 5 million
// rows read and 100,000 rows written in its databases; past one of them everything stops until 00:00 UTC (05:30 in India).
// Only Cloudflare knows the count, so this needs the account's number and a key that may read its statistics (README.txt,
// SETTINGS). With the paid plan (PLAN = paid) there is no day's portion.
import { bad, blind, off, ok } from '../say.js';

const URL = 'https://api.cloudflare.com/client/v4/graphql';
const MOST = { requests: 100000, reads: 5000000, writes: 100000 };
const NEAR = 0.8;
const READER = /^[0-9a-f]{32}$/;

const WORKERS = `query($a: string!, $from: Time!, $to: Time!) { viewer { accounts(filter: { accountTag: $a }) {
  all: workersInvocationsAdaptive(limit: 1, filter: { datetime_geq: $from, datetime_leq: $to }) { sum { requests } } } } }`;
const DATABASES = `query($a: string!, $day: Date!) { viewer { accounts(filter: { accountTag: $a }) {
  all: d1AnalyticsAdaptiveGroups(limit: 1, filter: { date_geq: $day, date_leq: $day }) { sum { rowsRead rowsWritten } } } } }`;

const says = (what) => [`{pct} % of the ${what} that the free plan gives for a day are used up.`,
  'When they are all used up, nothing works any more until 05:30 in the morning: no login, no match, no website.',
  'In the Cloudflare dashboard: Workers & Pages, Plans, the paid plan (5 dollars a month). Nothing else is needed.'];

export default {
  id: 'requests',
  every: 30,
  says: { requests: says('requests'), reads: says('database reads'), writes: says('database writes') },
  over: 'A new day: the free plan has its full portion again.',
  async look(cx) {
    if (cx.set.PLAN === 'paid') return off('no_limit');
    const a = String(cx.set.CF_ACCOUNT ?? '').trim();
    if (!READER.test(a) || !cx.set.CF_READ) return off('no_key');
    const now = new Date(cx.now).toISOString();
    const day = now.slice(0, 10);
    const ask = async (query, variables) => {
      const r = await cx.ask(URL, '', {
        method: 'POST', headers: { authorization: `Bearer ${cx.set.CF_READ}`, 'content-type': 'application/json' }, body: JSON.stringify({ query, variables }),
      });
      const rows = r.json?.data?.viewer?.accounts?.[0]?.all;
      return r.status === 200 && Array.isArray(rows) ? rows[0]?.sum ?? {} : null;      // (no row at all: nothing used yet)
    };
    const [w, d] = await Promise.all([ask(WORKERS, { a, from: `${day}T00:00:00Z`, to: now }), ask(DATABASES, { a, day })]);
    if (!w && !d) return blind('no_answer');
    const used = { requests: w?.requests ?? 0, reads: d?.rowsRead ?? 0, writes: d?.rowsWritten ?? 0 };
    const [kind, share] = Object.entries(used).map(([k, n]) => [k, n / MOST[k]]).sort((x, y) => y[1] - x[1])[0];
    const seen = { ...used, pct: Math.floor(share * 100) };
    if (share >= NEAR) return bad(kind, seen);
    return w && d ? ok(seen) : blind('half', seen);
  },
};
