// WHERE THE ROOMS STAND. Cloudflare has no objects in India; of the places it has, Singapore is the nearest: 40 to 70 ms
// there and back from the Indian cities, where Hong Kong has about 90 and Japan and Korea 120 to 210. An object is made
// where its FIRST call sends it and stays there for good. Of 100 objects (where.durableobjects.live, the page that
// Cloudflare's own documentation points to, on 23 December 2026) so many came to Singapore:
//    41   with the hint "apac" (Asia-Pacific); 18 to Hong Kong, 41 to Japan and Korea
//    66   with the hint "apac-se" (its south-east); 34 to Hong Kong
//   100   without a hint, called from Singapore itself
// So the matchmaker is made in the south-east, and while it stands in Singapore it makes each room without a hint, beside
// itself. A matchmaker that finds itself elsewhere, at its very first call, leaves the work to one of the next name
// (Place, atMm); so whoever asks first, from wherever, decides nothing. The count says where it stands ("city").
const TRACE = 'https://www.cloudflare.com/cdn-cgi/trace';
const TRACE_MS = 2000;

/** The hints: the south-east first; when that room could not be made, all of Asia-Pacific. */
export const SOUTH_EAST = Object.freeze({ locationHint: 'apac-se' });
export const ALL_ASIA = Object.freeze({ locationHint: 'apac' });

/** Cities (their airports) beside which a room is well placed: Singapore, and those of India, should objects ever stand there. */
export const NEAR_INDIA = new Set(['SIN', 'BOM', 'DEL', 'MAA', 'BLR', 'HYD', 'CCU']);

/** The city the calling object stands in, from Cloudflare's own page about a call; '' when it does not say. */
export async function placeNow(get = fetch) {
  try {
    const res = await get(TRACE, { signal: AbortSignal.timeout(TRACE_MS) });
    return (res.ok && /^colo=([A-Z]{3})$/m.exec(await res.text())?.[1]) || '';
  } catch {
    return '';
  }
}

/**
 * Where the matchmaker's object stands, on its shelf: {city, elsewhere}. where(): placeNow (null: nobody looks). It is read
 * at the object's first call; whether it is "elsewhere" is said then and never changes (no: also when the city was not
 * known), so that all who ask find the same matchmaker. A city not known is read again after the next start.
 */
export class Place {
  constructor(shelf, kept, where) {
    this.shelf = shelf;
    this.at = kept ?? null;
    this.where = where;
    this.reading = null;
  }

  get city() {
    return this.at?.city ?? '';
  }

  async elsewhere() {
    if (!this.city && this.where) await (this.reading ??= this.read());
    return this.at?.elsewhere === true;
  }

  async read() {
    const city = await this.where();
    this.at = { city, elsewhere: this.at ? this.at.elsewhere : city !== '' && !NEAR_INDIA.has(city) };
    try {
      this.shelf.put('place', this.at);
    } catch (e) {
      console.error('wa-match: where the matchmaker stands was not kept:', String(e));
    }
  }
}

/** The names of the one matchmaker, in turn: the first that is not elsewhere is it, the last wherever it stands. */
const NAMES = ['mm', 'mm2', 'mm3', 'mm4', 'mm5'];
export const ELSEWHERE = Object.freeze({ elsewhere: true });
const found = new WeakMap();                        // env.MM -> which name it is, for as long as this Worker lives

/** call(the matchmaker's stub, whether it is the last name) -> its answer; one that is elsewhere says ELSEWHERE. */
export async function atMm(env, call) {
  for (let i = found.get(env.MM) ?? 0; ; i++) {
    const last = i === NAMES.length - 1;
    const out = await call(env.MM.get(env.MM.idFromName(NAMES[i]), SOUTH_EAST), last);
    if (out?.elsewhere === true && !last) continue;
    found.set(env.MM, i);
    return out;
  }
}
