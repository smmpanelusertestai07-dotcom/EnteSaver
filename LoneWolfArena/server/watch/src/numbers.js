// GET /numbers, for the agent: the totals of the last 35 days (night.js), the state of every check, the troubles of these
// days, how fast the others answered, and which of the watch's own settings are there (their names only). Its secret,
// NUMBERS_KEY, comes in the header x-watch-key; without that secret set, or with another one, the page does not exist.
//
// The database puts the texts together (json_group_array), so that a hundred kilobytes of numbers cost this Worker next
// to no time of its own; and an answer is good for a minute, whoever asks how often.
import { answer } from './http.js';
import { DAY, IST_OFFSET, MINUTE } from '../../src/config.js';
import { istDay } from '../../src/util.js';

export const DAYS = 35;
const SETTINGS = ['SITE_URL', 'MATCH', 'MATCH_NODE_URL', 'CALL_BOT', 'CALL_CHAT', 'OK_WORD', 'CF_ACCOUNT', 'CF_READ', 'PLAN', 'PER_ADDRESS'];

// Each gives one row; its columns are the fields of the answer, JSON already. (nights: { "20814": { "players": 61, ... } };
// marked: the same for what is not simply right: { "20814": { "back7": "missing" } })
const ASKS = [
  `SELECT json_group_object(day, json(n)) AS nights, json_group_object(day, json(m)) FILTER (WHERE m != '{}') AS marked FROM (
    SELECT day, json_group_object(k, v) AS n, json_group_object(k, mark) FILTER (WHERE mark != 'ok') AS m FROM nights WHERE day >= ?1 GROUP BY day)`,
  `SELECT json_group_object(id, json_object('state', state, 'kind', kind, 'at', at, 'since', since, 'bad_since', bad_since, 'dark', dark, 'ms', ms, 'n', json(n))) AS checks FROM checks`,
  `SELECT json_group_array(json_object('id', id, 'kind', kind, 'since', since, 'told', told, 'heard', heard, 'over', over)) AS troubles FROM (
    SELECT * FROM troubles WHERE over = 0 OR over >= ?1 * ${DAY} - ${IST_OFFSET} ORDER BY n DESC LIMIT 200)`,
  `SELECT json_group_array(json_object('day', day, 'id', id, 'looks', looks, 'bad', bad, 'ms', ms_sum / MAX(ms_n, 1), 'max', ms_max)) AS speeds FROM speeds WHERE day >= ?1`,
  `SELECT json_group_object(k, json(v)) AS marks FROM marks`,
];

const kept = new WeakMap();                       // the database -> { at, body }: the answer of this minute

export async function numbersPage(env, now) {
  const had = kept.get(env.WATCH);
  if (had && now >= had.at && now - had.at < MINUTE) return answer(200, had.body, 'application/json; charset=utf-8');
  const from = istDay(now) - DAYS;
  let body;
  try {
    const got = await env.WATCH.batch(ASKS.map((sql) => (sql.includes('?1') ? env.WATCH.prepare(sql).bind(from) : env.WATCH.prepare(sql))));
    const parts = got.flatMap((r) => Object.entries(r.results[0])).map(([k, v]) => `"${k}":${v}`);
    body = `{"ok":true,"at":${now},"day":${istDay(now)},${parts.join(',')},"set":${JSON.stringify(SETTINGS.filter((k) => env[k]))}}\n`;
  } catch (e) {
    console.error(`wa-watch: /numbers: ${String(e?.message ?? e).slice(0, 200)}`);
    return answer(503, '{"ok":false,"err":"memory"}\n', 'application/json; charset=utf-8');
  }
  kept.set(env.WATCH, { at: now, body });
  return answer(200, body, 'application/json; charset=utf-8');
}
