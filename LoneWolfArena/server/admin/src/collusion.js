// REVIEW MARKS of a withdrawal request (money v3 M12): signs, in data the game keeps anyway, that it
// is worth a closer look, shown in WITHDRAWALS as short words to check before paying.
// A mark only asks the owner to look: it never holds, refuses or moves anything (CLAIM, PAID and
// REJECT work the same with or without one). They are worked out when the list is read
// (withdrawals.js), from the request's player's last GIFTS_SEEN_D days on this account: the paid
// rooms whose prize it took and who lost them (ledger 'prize', entries 'lost'), the cups it won a
// prize in and who lost a match there to it (cup_book, cup_games), the gifts it got (ledger 'gift'),
// and the UPI IDs of its withdrawals. Nothing new is stored for them.
//   same_loser  one other player lost at least `same_loser` of those rooms and matches
//   gift_loser  it got at least `gift_loser` coins as gifts from players who lost such rooms or matches
//   free_coins  at least free_pct % of what it won, and at least free_min coins, were the entry fees
//               of players who never bought coins
//   no_show     at least `no_show` of those rooms had nobody of the losing side in the match, or of
//               those cups had no match of it in which the other side was there
//   new_upi     (new_upi 1) the request's UPI ID is not the one of this account's first withdrawal
// The thresholds come from the wa-admin secret COLLUSION_RULES (JSON, any of the six fields), with
// the defaults below for each field it does not give; 0 switches that mark off. A field out of its
// range, or text that is not a JSON object, leaves the defaults in its place, and the log names the
// first such field once.
export const COLLUSION_DEFAULTS = Object.freeze({ same_loser: 3, gift_loser: 1, free_pct: 50, free_min: 100, no_show: 1, new_upi: 1 });
const RANGES = { same_loser: [0, 1000], gift_loser: [0, 1e9], free_pct: [0, 100], free_min: [0, 1e9], no_show: [0, 1000], new_upi: [0, 1] };

// The rules of a secret's text: {...the six numbers, bad: the first unusable field ('json' for text
// that does not parse; '' when all is well)}. Never throws.
export function collusionRulesOf(text) {
  if (text === undefined || text === null || text === '') return Object.freeze({ ...COLLUSION_DEFAULTS, bad: '' });
  let j = null;
  if (typeof text === 'string' && text.length <= 2048) {
    try {
      j = JSON.parse(text);
    } catch {
      j = null;
    }
  }
  if (!j || typeof j !== 'object' || Array.isArray(j)) return Object.freeze({ ...COLLUSION_DEFAULTS, bad: 'json' });
  const r = { ...COLLUSION_DEFAULTS };
  let bad = '';
  for (const k of Object.keys(j)) {
    const range = RANGES[k];
    if (range && Number.isSafeInteger(j[k]) && j[k] >= range[0] && j[k] <= range[1]) r[k] = j[k];
    else bad ||= k;
  }
  return Object.freeze({ ...r, bad });
}

let memo = null; // [text, rules]: a secret does not change while an isolate lives

// The rules this Worker works with (an unusable field is logged once, by name only).
export function collusionRules(env) {
  const text = env.COLLUSION_RULES;
  if (memo && memo[0] === text) return memo[1];
  const rules = collusionRulesOf(text);
  if (rules.bad) console.error(`wa-admin: COLLUSION_RULES has an unusable field (${rules.bad}): its default is used`);
  memo = [text, rules];
  return rules;
}

// The marks of one request (x: its row with won, won_free, loser {pid, name, n} or null,
// gifts_losers, no_shows and new_upi, all null for a deleted account), in this order.
export function marksOf(x, rules) {
  const m = [];
  if (rules.same_loser > 0 && x.loser && x.loser.n >= rules.same_loser) m.push('same_loser');
  if (rules.gift_loser > 0 && x.gifts_losers >= rules.gift_loser) m.push('gift_loser');
  if (rules.free_pct > 0 && x.won_free > 0 && x.won_free >= rules.free_min && x.won_free * 100 >= rules.free_pct * x.won) m.push('free_coins');
  if (rules.no_show > 0 && x.no_shows >= rules.no_show) m.push('no_show');
  if (rules.new_upi > 0 && x.new_upi === 1) m.push('new_upi');
  return m;
}
