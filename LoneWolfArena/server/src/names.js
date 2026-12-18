// RESERVED NAMES (money v3 B18; the runtime setting reserved_names, off by default): the names a
// player could use to pass for the game's team. hello refuses a name that holds one of them, in any
// case and through the usual look-alikes: other alphabets' letters that look Latin, accents, digits
// and signs for letters (0 for o, 1 and | for i or l, 3 for e, 4 and @ for a, 5 and $ for s, 7 for t),
// "rn" for "m", "vv" for "w", and anything between the letters (spaces, dots, underscores).
// It is a containment test, so a longer name that holds one ("SupportTeam", "Wolf.Arena.Official")
// is refused too, and so, now and then, is an innocent one ("Badminton"): the player picks another.
export const RESERVED = Object.freeze(['admin', 'support', 'official', 'staff', 'owner', 'wolf arena']);

// Letters of other alphabets that look like Latin ones (Cyrillic and Greek, lower case).
const LOOKS = { а: 'a', в: 'b', е: 'e', ё: 'e', к: 'k', м: 'm', н: 'h', о: 'o', р: 'p', с: 'c', т: 't', у: 'y', х: 'x', і: 'i', ј: 'j', ѕ: 's', ԁ: 'd', ԛ: 'q', ԝ: 'w',
  α: 'a', β: 'b', ε: 'e', η: 'n', ι: 'i', κ: 'k', ν: 'v', ο: 'o', ρ: 'p', τ: 't', υ: 'u', χ: 'x', ω: 'w' };
// Digits and signs used for letters; i, l, 1, | and ! all read as one letter.
const SIGNS = { 0: 'o', 1: 'i', 3: 'e', 4: 'a', 5: 's', 7: 't', 8: 'b', 9: 'g', '@': 'a', $: 's', '|': 'i', '!': 'i', l: 'i' };

// A name folded to the letters it reads as: lower case, no accents, look-alikes made Latin, then
// only a-z.
export function fold(name) {
  let t = String(name).normalize('NFKD').replace(/\p{M}+/gu, '').toLowerCase();
  t = Array.from(t, (c) => LOOKS[c] ?? SIGNS[c] ?? c).join('');
  return t.replace(/[^a-z]+/g, '').replace(/rn/g, 'm').replace(/vv/g, 'w');
}

const FOLDED = RESERVED.map((w) => [w, fold(w)]);

// The reserved name `name` holds ('' none).
export function reservedIn(name) {
  const f = fold(name);
  for (const [w, x] of FOLDED) if (f.includes(x)) return w;
  return '';
}
