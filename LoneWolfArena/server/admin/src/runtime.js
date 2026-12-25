// SETTINGS: the runtime settings of ../../src/settings.js, changed here and obeyed by every phone and
// by wa-api within about a minute (wa-api reads them at most every 30 s), with no game update. A
// value is checked by the same checkSetting the server's loader uses; it is stored as the checked
// value (lists in rising order, prices as "10.00"). Every change and reset writes an audit row with
// the value before and after, in the same batch.
import { HttpError, ok } from './http.js';
import { GATED, NEW_OP, bad, change, newTok, opOf, stmt, textOf } from './db.js';
import { SETTING_KEYS, checkSetting, defaults, forgetSettings, fromRows } from '../../src/settings.js';
import { SUPPORT_TABLES } from '../../src/support.js';

async function rows(db) {
  return (await db.prepare('SELECT k, v, at, by FROM config').all()).results;
}

// GET settings -> {list: [{key, value (in force), def, stored, bad, at, by}]}
//   stored: a row exists; bad: its value fails the check (the default is in force).
export async function getSettings(cx) {
  const r = await rows(cx.env.DB);
  const now = fromRows(cx.env, r);
  const def = defaults(cx.env);
  const list = SETTING_KEYS.map((k) => {
    const row = r.find((x) => x.k === k);
    let bad = false;
    if (row) {
      try {
        bad = !checkSetting(k, JSON.parse(row.v)).ok;
      } catch {
        bad = true;
      }
    }
    return { key: k, value: now[k], def: def[k], stored: !!row, bad, at: row ? row.at : 0, by: row ? row.by : '' };
  });
  return ok({ list });
}

function keyOf(v) {
  if (typeof v !== 'string' || !SETTING_KEYS.includes(v)) throw bad('key', 'No such setting.');
  return v;
}

// `notes` on with no notes table would fail every coin move that writes a note: wa-admin turns it
// on only once migration 0018 is applied (its five tables there).
export const NOTES_TABLES = Object.freeze(['notes', 'push_devices', 'note_prefs', 'note_casts', 'push_runs']);
const NOTES_TABLE_MSG = 'Apply migration 0018 (the INBOX tables) first: without them every coin move would fail.';
async function hasTables(db, names) {
  const list = names.map((t) => `'${t}'`).join(', ');
  const row = await db.prepare(`SELECT COUNT(*) AS n FROM sqlite_master WHERE type = 'table' AND name IN (${list})`).first();
  return row?.n === names.length;
}
export const notesTables = (db) => hasTables(db, NOTES_TABLES);

// The same for `support`: with it on, every player's lobby poll counts his unread answers in 0022's tables.
const SUPPORT_TABLE_MSG = 'Apply migration 0022 (the SUPPORT tables) first: without them every lobby would fail.';
export const supportTables = (db) => hasTables(db, SUPPORT_TABLES);

// The same for `cups`: the page of the game and the panel read the tables of 0026.
export const CUP_TABLES = Object.freeze(['cups', 'cup_players', 'cup_games', 'cup_book']);
const CUP_TABLE_MSG = 'Apply migration 0026 (the CUPS tables) first: without them the game has no cup to show.';
export const cupTables = (db) => hasTables(db, CUP_TABLES);

// COIN PACKS: a coin costs at least COIN_INR rupees, what one diamond pays out (the owner's rule: 1 coin
// = 1 diamond = Rs 1). While a pack sells one for less every phone turns its WITHDRAW off by itself
// (Unity ServerApi.Config.cs PricedRight, scripts/server_api.gd priced_right), so no such list is
// saved here. One that was saved before this rule stays in force: HOME and SETTINGS say what it does.
export const COIN_INR = 1;

/** The first pack of a checked list that sells a coin for less than COIN_INR rupees, or null. */
export const cheapPack = (packs) => packs.find((p) => Number(p.inr) < p.coins * COIN_INR) ?? null;

// What a change of a setting answers: {again, value, other?}. value: the one in force now. A retry of
// an old change did nothing, and the setting may have been set to something else since: other: true.
async function answered(cx, res, key, made) {
  const value = fromRows(cx.env, await rows(cx.env.DB))[key];
  const again = res.state === 'again';
  return ok({ again, value, ...(again && JSON.stringify(value) !== JSON.stringify(made) ? { other: true } : {}) });
}

// POST settings {key, value, reason?, op} -> {again, value, other?}; 400 "bad" {field: "value", msg}.
export async function setSetting(cx) {
  const b = cx.body;
  const key = keyOf(b.key);
  const op = opOf(b);
  const reason = textOf(b.reason ?? '', 'reason', 0, 120);
  const r = checkSetting(key, b.value);
  if (!r.ok) throw new HttpError(400, 'bad', { field: 'value', msg: r.err });
  const cheap = key === 'packs' ? cheapPack(r.value) : null;
  if (cheap) {
    throw new HttpError(400, 'bad', {
      field: 'value',
      msg: `packs: a coin must cost ₹${COIN_INR} or more, and ${cheap.id} sells ${cheap.coins} coins for ₹${cheap.inr}. With such a pack every phone turns WITHDRAW off.`,
    });
  }
  const db = cx.env.DB;
  if (key === 'notes' && r.value === true && !(await notesTables(db))) throw new HttpError(409, 'notes_table', { msg: NOTES_TABLE_MSG });
  if (key === 'support' && r.value === true && !(await supportTables(db))) throw new HttpError(409, 'support_table', { msg: SUPPORT_TABLE_MSG });
  if (key === 'cups' && r.value === true && !(await cupTables(db))) throw new HttpError(409, 'cups_table', { msg: CUP_TABLE_MSG });
  const before = fromRows(cx.env, await rows(db))[key];
  const tok = newTok();
  // ?5 key, ?6 the value (JSON), ?7 before (JSON), ?8 reason
  const P = [op, tok, cx.now, cx.session.user, key, JSON.stringify(r.value), JSON.stringify(before), reason];
  const res = await change(
    db,
    [
      stmt(db, `INSERT INTO admin_log (at, user, action, target, detail, reason, op, tok)
        SELECT ?3, ?4, 'setting', ?5, json_object('before', json(?7), 'after', json(?6)), ?8, ?1, ?2 WHERE ${NEW_OP}`, P),
      stmt(db, `INSERT INTO config (k, v, at, by) SELECT ?5, ?6, ?3, ?4 WHERE ${GATED}
        ON CONFLICT (k) DO UPDATE SET v = excluded.v, at = excluded.at, by = excluded.by`, P),
    ],
    op, tok, 'setting', key,
  );
  forgetSettings(cx.env);
  return answered(cx, res, key, r.value);
}

// POST settings/reset {key, op} -> {again, value, other?}: the key back to its default (its row
// deleted).
export async function resetSetting(cx) {
  const b = cx.body;
  const key = keyOf(b.key);
  const op = opOf(b);
  const db = cx.env.DB;
  const before = fromRows(cx.env, await rows(db))[key];
  const def = defaults(cx.env)[key];
  const tok = newTok();
  const P = [op, tok, cx.now, cx.session.user, key, JSON.stringify(def), JSON.stringify(before)];
  const res = await change(
    db,
    [
      stmt(db, `INSERT INTO admin_log (at, user, action, target, detail, reason, op, tok)
        SELECT ?3, ?4, 'setting_reset', ?5, json_object('before', json(?7), 'after', json(?6)), '', ?1, ?2 WHERE ${NEW_OP}`, P),
      stmt(db, `DELETE FROM config WHERE k = ?5 AND ${GATED}`, P),
    ],
    op, tok, 'setting_reset', key,
  );
  forgetSettings(cx.env);
  return answered(cx, res, key, def);
}
