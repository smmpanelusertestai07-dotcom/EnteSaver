// THE PRIZES OF A CUP (design/CUPS.txt HOW IT PAYS): what the coins that came in become. Pure: no database, no
// clock, no random number, so the same players in the same places give the same coins every time.
//
//   in      the entries that were really taken
//   house   HOUSE % of it, rounded down (a cup's own number, 0 to HOUSE_MAX: checkHouse)
//   outs    only in a mode whose places are for good (a player who is out stays out): each OUT pays OUT_PART % of one
//           entry, rounded down. A 1 against 1 cup has none
//   places  all the rest, shared by the number of players (SHARES), each share rounded down
//
// Players in the same place share what those places bring together, in equal parts. The rupees that rounding leaves go
// to place 1 (to several there one by one, in the order of the list). THE LAW: house + prizes = in, always.

export const HOUSE = 10;       // % the game keeps
export const HOUSE_MAX = 30;   // .. and never more than this
export const OUT_PART = 60;    // % of one entry for an OUT, where outs are paid
export const ENTRIES = Object.freeze([0, 10, 20, 50]);   // what a cup may cost (0: a free cup, no coin moves)

// up to so many players -> the % of the places
export const SHARES = Object.freeze([
  [6, [100]],
  [12, [65, 35]],
  [24, [50, 30, 20]],
  [Infinity, [40, 25, 15, 12, 8]],
].map(([to, parts]) => Object.freeze({ to, parts: Object.freeze(parts) })));

const whole = (v, lo, hi) => Number.isInteger(v) && v >= lo && v <= hi;
const need = (yes, what) => {
  if (!yes) throw new RangeError(`prizes: ${what}`);
};

export const checkHouse = (v) => whole(v, 0, HOUSE_MAX);

/** The % of the places for so many players: [100], [65, 35], ... */
export const sharesOf = (players) => SHARES.find((s) => players <= s.to).parts;

/** What the game keeps of `taken` coins. */
export const houseOf = (taken, house = HOUSE) => Math.floor((taken * house) / 100);

/** What one OUT pays at this entry, where outs are paid. */
export const outOf = (entry, part = OUT_PART) => Math.floor((entry * part) / 100);

/**
 * The prizes. entry: coins each player paid; house: %; out: % of one entry for an OUT (0: outs pay nothing);
 * ranks: every player whose entry was taken, best first: {id, place, outs?}. Players in one place carry the same
 * number and the next place is counted on past them (1, 1, 3). A player with place 0 is out of the cup: his entry
 * stays in and he gets nothing, and whoever stands below him has been moved up already.
 * -> {in, house, outs, places, prizes: Map(id -> coins)}
 */
export function prizesOf({ entry, house = HOUSE, out = 0, ranks }) {
  need(whole(entry, 0, 100000), 'entry');
  need(checkHouse(house), 'house');
  need(whole(out, 0, 100 - house), 'out');
  need(Array.isArray(ranks) && ranks.length > 0, 'ranks');
  const got = new Map(ranks.map((r) => [r.id, 0]));
  need(got.size === ranks.length, 'a player twice');
  const taken = entry * ranks.length;
  const kept = houseOf(taken, house);
  const placed = ranks.filter((r) => r.place !== 0);
  need(placed.length > 0, 'nobody has a place');
  placed.forEach((r, i) => {
    const before = placed[i - 1];
    need(r.place === i + 1 || (i > 0 && r.place === before.place), 'the places');
  });
  // the outs first: never more than one for each other player
  const each = outOf(entry, out);
  let outs = 0;
  if (each > 0) {
    for (const r of placed) {
      need(whole(r.outs ?? 0, 0, ranks.length - 1), 'outs');
      got.set(r.id, each * (r.outs ?? 0));
      outs += each * (r.outs ?? 0);
    }
    need(outs <= each * (ranks.length - 1), 'more outs than players');
  }
  const rest = taken - kept - outs;
  const parts = sharesOf(ranks.length);
  let left = rest;
  for (let i = 0; i < placed.length && i < parts.length; ) {
    let n = i;
    let sum = 0;   // % of the places these players stand in
    for (; n < placed.length && placed[n].place === placed[i].place; n++) sum += parts[n] ?? 0;
    const one = Math.floor((rest * sum) / (100 * (n - i)));
    for (let k = i; k < n; k++) got.set(placed[k].id, got.get(placed[k].id) + one);
    left -= one * (n - i);
    i = n;
  }
  const top = placed.filter((r) => r.place === 1);
  top.forEach((r, i) => got.set(r.id, got.get(r.id) + Math.floor(left / top.length) + (i < left % top.length ? 1 : 0)));
  return { in: taken, house: kept, outs, places: rest, prizes: got };
}

/** HOW IT PAYS before a cup begins: {players, in, house, places: [coins of place 1, 2, ...]} for so many players. */
export function payTable(entry, players, house = HOUSE) {
  const n = Math.max(1, players);
  const ranks = Array.from({ length: n }, (_, i) => ({ id: i, place: i + 1 }));
  const p = prizesOf({ entry, house, ranks });
  return { players: n, in: p.in, house: p.house, places: ranks.slice(0, sharesOf(n).length).map((r) => p.prizes.get(r.id)) };
}
