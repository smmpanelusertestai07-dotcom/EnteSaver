// REPORT A PLAYER test helpers: the tests' own REPORT_RULES (none of its numbers is a live one:
// README.txt REPORTS) and what the tests of the automatic check build on.

// shadow off: the tests of the automatic paths act
export const TEST_RULES = Object.freeze({
  auto: true, shadow: false, window_d: 10, trigger: 2, min_age_h: 1, min_matches: 2, rep_min: 0.25, rep_prior: [2, 3], recheck_h: 6, days: 7,
  last_n: 30, min_matches_t: 4, min_events: { r: 6, s: 11, h: 16, a: 21 }, pool: { R: [7, 10], S: [3, 5], H: [4, 5], A: [19, 20] },
  ban_points: 3, clear_points: 1, leave: { last_n: 8, min: 4, clear_max: 1 }, reveal_h: 6, day_max: 40,
});

const DAY = 24 * 3600 * 1000;
let results = 0;

/** A match's aim measures as a room keeps them (match/src/core/measures.js): {r, s, h, a: [events, of them]}. */
export const measures = (o = {}) => ({ enc: 0, r: [0, 0], s: [0, 0], h: [0, 0], a: [0, 0], ...o });

/**
 * A referee's match in match_results as wa-api keeps it (src/match.js applyResult), ended at `at`:
 * list = [[player or account id, measures?, extra fields of his row?], ...]. o.raw: the row text
 * itself (e.g. broken JSON).
 */
export function addMatch(env, room, list, at = Date.now(), o = {}) {
  const row = {
    room, mode: 1, winner: 0, reason: 0, endTick: 9000, lateTicks: 0,
    players: list.map(([p, m = measures(), extra = {}], slot) => ({
      slot, team: slot % 2, kills: 0, deaths: 0, damage: 0, headshots: 0, flags: 0, account: p.id ?? p, joined: true, left: false, counts: {},
      measures: m, ...extra,
    })),
  };
  env.DB.db
    .prepare("INSERT INTO match_results (room, report, host, mode, reason, winner, players, row, op, at) VALUES (?, ?, 'cf', 1, 0, 0, ?, ?, 'op', ?)")
    .run(room, `rep-${++results}`, list.length, o.raw ?? JSON.stringify(row), at);
}

/** A reporter whose report can count: an account `days` old with `matches` refereed matches. */
export function veteran(env, p, matches = 5, days = 2) {
  env.DB.db.prepare('UPDATE accounts SET created = created - ? WHERE id = ?').run(days * DAY, p.id);
  env.DB.db
    .prepare('INSERT INTO match_trust (account, matches) VALUES (?, ?) ON CONFLICT (account) DO UPDATE SET matches = excluded.matches')
    .run(p.id, matches);
}
