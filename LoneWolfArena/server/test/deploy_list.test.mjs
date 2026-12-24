// The list of the next live update (DEPLOY_MONEY_V3.txt), held to the code: whoever carries it out
// reads there what each migration does, what each setting starts with and which secrets there are. A
// new migration, setting, secret or Worker that has no line there yet fails here, and so does a line
// that says something else than the code. Once the list has been carried out it is written anew, from
// what is live then.
import assert from 'node:assert/strict';
import { existsSync, readFileSync, readdirSync } from 'node:fs';
import { test } from 'node:test';
import { apiLimitsOf } from '../src/limits.js';
import { HIDDEN, SETTING_KEYS, checkSetting, defaults } from '../src/settings.js';
import { MIGRATION_FILES, migrationSql } from './helpers.mjs';
import { ALLOWED_VARS, SECRET_NAMES } from './secret_names.mjs';

const SERVER = new URL('../', import.meta.url);
const read = (path) => readFileSync(new URL(path, SERVER), 'utf8');
const PAPER = read('DEPLOY_MONEY_V3.txt');
const flat = (text) => text.replace(/\s+/g, ' ');

// The part of the list that starts with the line `from ...`, up to the next part's first line.
function part(from) {
  const lines = PAPER.split('\n');
  const a = lines.findIndex((l) => l.startsWith(from));
  assert.ok(a >= 0, `no part "${from}"`);
  const b = lines.findIndex((l, i) => i > a && /^(\d+\. )?[A-Z][A-Z' ,-]{6,}/.test(l));
  return lines.slice(a, b < 0 ? undefined : b).join('\n');
}

// The rows of a part's table: a name at 4 spaces, two spaces or more, then what stands beside it.
const rows = (text) => [...text.matchAll(/^ {4}(\S+) {2,}(\S.*)$/gm)].map((m) => [m[1], m[2]]);

test('the migrations: each one the live database has not had is named, and none deletes or changes what is there', () => {
  const live = /migrations 0001 to (\d{4})/.exec(part('LIVE TODAY'));
  assert.ok(live, 'LIVE TODAY says up to which migration the live database is');
  const todo = MIGRATION_FILES.filter((f) => f.slice(0, 4) > live[1]);
  assert.ok(todo.length > 0);
  const named = rows(part('2. THE DATABASE')).map(([name]) => name).filter((n) => n.endsWith('.sql'));
  assert.deepEqual(named, todo, 'step 2 names the files that are to be applied, in their order, and no other');
  for (const f of todo) {
    const own = new Set(); // the tables this file makes
    const sql = migrationSql(f).replace(/--.*$/gm, '');
    for (const st of sql.split(';').map((s) => s.trim().replace(/\s+/g, ' ')).filter(Boolean)) {
      const made = /^CREATE TABLE (?:IF NOT EXISTS )?(\w+)/.exec(st);
      if (made) own.add(made[1]);
      const into = /^INSERT INTO (\w+)/.exec(st);
      const adds = !!made || /^CREATE (UNIQUE )?INDEX /.test(st) || /^ALTER TABLE \w+ ADD COLUMN /.test(st) || (!!into && own.has(into[1]));
      assert.ok(adds, `${f}: step 2 says that no file deletes or changes what is there: ${st.slice(0, 80)}`);
    }
  }
});

test('the settings: each one has one line with its first value, which the server takes', () => {
  const text = part('8. THE FIRST SETTINGS');
  const table = rows(text).filter(([k]) => /^[a-z_]+$/.test(k));
  assert.deepEqual(table.map(([k]) => k).sort(), [...SETTING_KEYS].sort(), 'every setting of src/settings.js once, and no other');
  const first = new Map(table.map(([k, v]) => [k, v.split(/ {2,}/)[0]]));
  const words = { on: true, off: false, '""': '' };
  // a line's value; undefined for "private" (the private notes have the number) and "as today"
  const value = (k) => {
    const w = first.get(k);
    if (/^(private|as today)$/.test(w)) return undefined;
    if (Object.hasOwn(words, w)) return words[w];
    if (/^\d+$/.test(w)) return k === 'paid_sizes' ? [Number(w)] : Number(w);
    return w;
  };
  const set = new Set(rows(text.slice(0, text.indexOf('LEAVE'))).map(([k]) => k));
  const start = defaults({ MAX_ACCOUNTS: '100' });
  for (const k of SETTING_KEYS) {
    const v = value(k);
    if (v === undefined) continue;
    const c = checkSetting(k, v);
    assert.ok(c.ok, `${k} ${first.get(k)}: the server takes it`);
    if (set.has(k)) assert.notDeepEqual(c.value, start[k], `${k}: it is what the server starts with, so it is nothing to set`);
    // (relay_exact_subs was set before this list: it is on, and it stays)
    else if (k !== 'relay_exact_subs') assert.deepEqual(c.value, start[k], `${k}: left alone, so it is what the server starts with`);
  }
  assert.equal(value('paid_same_app'), true);
  assert.deepEqual(value('paid_sizes'), [1]);
  assert.equal(value('match_open'), false, 'until the match server has passed its checks');
});

// SETTINGS FOR THE FIRST PUBLIC DAY: its rows, {by, name, value, says}. Two groups, each with who sets it in its first
// line (at 2 spaces); a row is a name at 4 spaces, its value and what is said of it, which may go on in lines below.
function publicDay() {
  const out = [];
  let by = '';
  for (const line of part('SETTINGS FOR THE FIRST PUBLIC DAY').split('\n')) {
    const row = /^ {4}(\S+) {2,}(\S+) {2,}(\S.*)$/.exec(line);
    if (row) out.push({ by, name: row[1], value: row[2], says: row[3] });
    else if (/^ {20,}\S/.test(line)) out.at(-1).says += ` ${line.trim()}`;
    else if (/^ {2}BY \S/.test(line)) by = line.trim();
  }
  return out;
}

test('the first public day: every setting on its page is one the server has, with a value it takes, who sets it and how one sees it', () => {
  const table = publicDay();
  const words = { on: true, off: false };
  const panel = table.filter((r) => r.by.startsWith('BY THE OWNER, in the panel'));
  const got = {};
  for (const { name, value } of panel) {
    assert.ok(SETTING_KEYS.includes(name), `${name}: src/settings.js has no such setting`);
    assert.ok(!Object.hasOwn(got, name), `${name}: once`);
    const v = Object.hasOwn(words, value) ? words[value] : !/^\d+$/.test(value) ? value : name === 'paid_sizes' ? [Number(value)] : Number(value);
    const c = checkSetting(name, v);
    assert.ok(c.ok, `${name} ${value}: the server takes it`);
    got[name] = c.value;
  }
  // (what the owner decided for that day)
  assert.deepEqual(got, {
    withdraw_restore_wait_h: 72, gift_restore_wait_h: 72, paid_restore_wait_h: 72, signup_bonus: 0, max_accounts: 2000,
    paid_same_app: true, paid_sizes: [1], match_friends_only: true, match_open: false, match_host: 'node',
    recovery_keyed: true, notes: true, support: true,
  });
  const at = (name) => panel.findIndex((r) => r.name === name);
  assert.ok(at('signup_bonus') < at('max_accounts'), 'first the bonus, then the places');

  // what is no setting of the panel: the backup Worker, the migrations, two numbers and a key
  const rest = Object.fromEntries(table.filter((r) => !panel.includes(r)).map((r) => [r.name, r]));
  assert.deepEqual(Object.keys(rest), ['wa-backup', 'migrations', 'REC_KEY', 'NEW_ACCOUNTS_PER_IP', 'PER_ADDRESS'], 'in this order');
  for (const r of Object.values(rest)) assert.match(r.by, /^BY WHOEVER CARRIES THIS LIST OUT/);
  const files = rows(part('2. THE DATABASE')).map(([name]) => name).filter((n) => n.endsWith('.sql'));
  assert.equal(rest.migrations.value, `${files[0].slice(0, 4)}-${files.at(-1).slice(0, 4)}`, 'as step 2 names them');
  assert.ok(SECRET_NAMES.has('REC_KEY'));
  const limit = Number(rest.NEW_ACCOUNTS_PER_IP.value);
  assert.deepEqual([limit, rest.PER_ADDRESS.value], [300, '300'], 'the watch looks at the number that is in force');
  const taken = apiLimitsOf(JSON.stringify({ NEW_ACCOUNTS_PER_IP: limit }));
  assert.deepEqual([taken.NEW_ACCOUNTS_PER_IP, taken.ignored], [limit, []]);
  assert.match(read('watch/src/checks/networks.js'), /\bcx\.set\.PER_ADDRESS\b/);

  const steps = new Map(rows(part('8. THE FIRST SETTINGS')).map(([k, v]) => [k, v]));
  for (const { name, value, says } of table) {
    // each row says its step, where it is done, and what one sees
    const [, step, seen] = /^step (\d+)\b.*? SEEN: (\S.+)$/.exec(says) ?? [];
    assert.ok(seen, `${name}: its step first, and SEEN: ${says}`);
    const there = part(`${step}. `);
    assert.ok(name === 'migrations' || there.includes(name), `${name}: step ${step} has it`);
    if (!Object.hasOwn(got, name)) continue;
    // the settings of the first step are there with the same value; a later one is left alone until its step
    const first = steps.get(name).split(/ {2,}/)[0];
    if (step === '8') assert.equal(first, value, `${name}: the same value in step 8`);
    else assert.ok(first !== value && flat(there).includes(name), `${name}: from step ${step} on`);
    // (GET /v1/status shows only what is not hidden)
    assert.equal(/\bstatus\b/.test(seen), !HIDDEN.includes(name), `${name}: SEEN says status when it is in it, and only then`);
  }
  // every line of a log that it quotes is the code's own
  const says = flat(part('SETTINGS FOR THE FIRST PUBLIC DAY'));
  const lines = [...says.matchAll(/no line "([^"]+)"/g)].map((m) => m[1]);
  assert.equal(lines.length, 2);
  const code = `${read('src/accounts.js')}\n${read('src/limits.js')}`;
  for (const l of lines) assert.match(code, new RegExp(l.split(' ... ').map((w) => w.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')).join('.{1,40}')), l);
  // of the hidden numbers this page has the one that is no secret
  assert.doesNotMatch(says, /ROOM_LIMITS|AC_RULES|REPORT_RULES|COLLUSION_RULES|RELAY_LIMITS|DIAG_RULES|\bRATE\b|gift_(?:hold|min_age|receive)/);
});

test('the secrets and the plain variables: each one is named, none with a value, and no rule is written out', () => {
  const text = part('3. THE SECRETS');
  const named = (t, n) => new RegExp(`(^|[^A-Z_])${n}([^A-Z_]|$)`, 'm').test(t);
  for (const n of SECRET_NAMES) assert.ok(named(text, n), `step 3 names ${n}`);
  for (const n of ALLOWED_VARS) assert.ok(named(PAPER, n), `the list names the variable ${n}`);
  assert.doesNotMatch(PAPER, /\{\s*"/, 'no JSON of a rule');
  assert.doesNotMatch(PAPER, /[A-Za-z0-9+/_-]{40,}/, 'nothing that looks like a key');
});

test('the Workers: each one is named, and every step has its check and its way back', () => {
  const tomls = ['.', ...readdirSync(SERVER)].map((d) => new URL(`${d}/wrangler.toml`, SERVER)).filter((u) => existsSync(u));
  const names = tomls.map((u) => /^name = "([^"]+)"/m.exec(readFileSync(u, 'utf8'))[1]);
  assert.ok(names.includes('wa-api') && names.length >= 8, names.join(' '));
  for (const n of [...names, 'wa-qa']) assert.ok(PAPER.includes(n), `${n}: it has its step, or its line in NOT IN THIS LIST`);
  for (const step of ['1. ', '2. ', '3. ', '4. ', '5. ', '6. ', '7. ', '8. ', '10. ', '11. ']) {
    const text = part(step);
    for (const w of ['DO', 'CHECK', 'BACK']) assert.match(text, new RegExp(`^ {2}${w} `, 'm'), `step ${step}has its ${w}`);
  }
});
