// THE AUDIT LOG: every change made in the panel, newest first, 50 at a time. Read only: nothing in
// the panel edits or deletes a row.
import { ok } from './http.js';
import { PAGE, bad, cursorOf, page } from './db.js';
import { Where } from './books.js';
import { parseDetail } from './users.js';

const ACTION_RE = /^[a-z_]{2,32}$/;

// GET log?action=&target=&before= -> {list: [{n, at, user, action, target, name, detail, reason}], next}
//   name: the player's name when the target is an account that still exists.
export async function log(cx) {
  const s = cx.url.searchParams;
  const w = new Where();
  const action = s.get('action');
  if (action) {
    if (!ACTION_RE.test(action)) throw bad('action', 'No such action.');
    w.add('l.action = $1', action);
  }
  const target = s.get('target');
  if (target) {
    if (!/^[0-9A-Za-z_.-]{1,64}$/.test(target)) throw bad('target', 'No such target.');
    w.add('l.target = $1', target);
  }
  const before = cursorOf(s.get('before'), false);
  if (before) w.add('l.n < $1', before.n);
  const r = await cx.env.DB.prepare(`SELECT l.n, l.at, l.user, l.action, l.target, l.detail, l.reason, a.name FROM admin_log l
      LEFT JOIN accounts a ON a.id = l.target WHERE ${w.sql} ORDER BY l.n DESC LIMIT ${PAGE + 1}`)
    .bind(...w.params)
    .all();
  return ok(page(r.results.map((x) => ({ ...x, name: x.name ?? null, detail: parseDetail(x.detail) })), (x) => String(x.n)));
}
