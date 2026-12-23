// The list of the next live update (DEPLOY_MONEY_V3.txt), held to the code: whoever carries it out
// reads there what each migration does, what each setting starts with and which secrets there are. A
// new migration, setting, secret or Worker that has no line there yet fails here, and so does a line
// that says something else than the code. Once the list has been carried out it is written anew, from
// what is live then.
import assert from 'node:assert/strict';
import { existsSync, readFileSync, readdirSync } from 'node:fs';
import { test } from 'node:test';
import { SETTING_KEYS, checkSetting, defaults } from '../src/settings.js';
import { MIGRATION_FILES, migrationSql } from './helpers.mjs';
import { ALLOWED_VARS, SECRET_NAMES } from './secret_names.mjs';

const SERVER = new URL('../', import.meta.url);
const PAPER = readFileSync(new URL('DEPLOY_MONEY_V3.txt', SERVER), 'utf8');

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
