// REPORT A PLAYER test helpers: the tests' own REPORT_RULES (none of its numbers is a live one:
// README.txt REPORTS) and what the tests of the automatic check build on.

// shadow off: the tests of the automatic paths act
export const TEST_RULES = Object.freeze({
  auto: true, shadow: false, window_d: 10, trigger: 2, min_age_h: 1, min_matches: 2, rep_min: 0.25, rep_prior: [2, 3], recheck_h: 6, days: 7,
  last_n: 30, min_matches_t: 4, min_events: { r: 6, s: 11, h: 16, a: 21 }, pool: { R: [7, 10], S: [3, 5], H: [4, 5], A: [19, 20] },
  ban_points: 3, clear_points: 1, leave: { last_n: 8, min: 4, clear_max: 1 }, reveal_h: 6, day_max: 40,
});
