// THE NAME of the website is paid for: the registry says until when (RDAP, the registries' own free directory; asked once
// a day, with nothing but the public name). How many days its certificate has left no Worker can read: Cloudflare renews
// it by itself, and one that is not valid shows at once (site.js); a machine of ours counts its own days (machine.js).
import { bad, blind, off, ok } from '../say.js';
import { DAY } from '../../../src/config.js';
import { siteOf } from './site.js';

const DIRECTORY = 'https://rdap.org';             // (leads to the directory of the registry the name belongs to)
const SOON = 21;                                  // days
const SHARED = /^(?:co|com|net|org|gen|firm|ind)$/; // (x.co.in: the name bought has three parts)

/** The name that was bought, of the host the website has. */
export function boughtName(host) {
  const parts = host.split('.');
  return parts.slice(parts.at(-1).length === 2 && SHARED.test(parts.at(-2)) ? -3 : -2).join('.');
}

export default {
  id: 'domain',
  every: 24 * 60,
  again: 72,
  says: {
    ends: ['The name of the website ends in {days} days.', 'Then the website is gone, and somebody else can take the name.', 'Where you bought the name: pay for one more year, and turn on renewal by itself.'],
  },
  over: 'The name of the website is paid for again.',
  async look(cx) {
    const at = siteOf(cx);
    if (!at) return off('no_address');
    const host = new URL(at).hostname;
    if (host.endsWith('.workers.dev')) return off('no_name');           // (Cloudflare's own name, nothing to renew)
    const a = await cx.ask(DIRECTORY, `/domain/${boughtName(host)}`, { redirect: 'follow', headers: { accept: 'application/rdap+json, application/json' } });
    if (a.status === 403 || a.status === 404) return off('not_told');   // (not every registry tells, and not everybody)
    const end = Date.parse(a.json?.events?.find?.((e) => e?.eventAction === 'expiration')?.eventDate ?? '');
    if (a.status !== 200 || !Number.isFinite(end)) return blind('no_answer');
    const days = Math.floor((end - cx.now) / DAY);
    return days <= SOON ? bad('ends', { days: Math.max(0, days) }) : ok({ days });
  },
};
