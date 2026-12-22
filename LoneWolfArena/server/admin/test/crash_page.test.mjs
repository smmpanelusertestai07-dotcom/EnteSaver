// The CRASHES pages of ui/panel.js, run in a document stand-in (minidom.mjs: no HTML parser, every
// way to put markup into a page recorded and refused) against the Worker's own API, with reports
// put in through wa-diag's own handler. Every text field of a crash report comes from an unsigned
// public endpoint: markup in each of them is shown as text, and no element comes from it. The list
// says that its counts are lower bounds and marks a group that came back after FIXED; without the
// binding both pages say CRASH SERVER NOT SET UP.
import { describe, test } from 'node:test';
import assert from 'node:assert/strict';
import { BASE, ORIGIN, admin, adminEnv, loggedIn, newOp } from './helpers.mjs';
import { everything, runPanel, textsOf } from './minidom.mjs';
import { DIAG_IP_KEY, DIAG_RULES, diagDb, report, send } from '../../diag/test/helpers.mjs';
import { DAY } from '../../src/config.js';

const MARKUP = '<img src=x onerror=alert(1)>';
const SHORT = '<svg onload=alert(1)>'; // (os and gfx: at most 24 characters)
const HASH = '00000000c0ffee00';
const UNSAFE = new Set(['img', 'svg', 'image', 'script', 'iframe', 'frame', 'object', 'embed', 'style', 'link', 'video', 'audio', 'source', 'math', 'base', 'meta', 'form']);

// The panel at `hash`, logged in as the browser b (its cookie, address and user agent).
async function panelAt(env, b, hash) {
  const p = runPanel({
    hash,
    fetch: async (url, init) => {
      const headers = new Headers(init.headers);
      headers.set('cookie', `__Host-wa_admin=${b.cookie}`);
      headers.set('sec-fetch-site', 'same-origin');
      headers.set('cf-connecting-ip', b.ip);
      headers.set('user-agent', b.ua);
      if (init.method === 'POST') headers.set('origin', ORIGIN);
      return admin.fetch(new Request(BASE + url, { method: init.method, headers, body: init.body }), env);
    },
  });
  await p.settle();
  return p;
}

// Nothing was put in as markup, and no element of a kind the panel never makes, nor an on...
// attribute, is in the page.
function onlyText(doc) {
  assert.deepEqual(doc.sinks, [], 'no markup sink was used');
  let n = 0;
  for (const el of everything(doc)) {
    n++;
    // (the panel's own forms are made by it: only an element made from a report would be unsafe)
    if (el.localName !== 'form') assert.ok(!UNSAFE.has(el.localName), `an element <${el.localName}> is in the page`);
    for (const a of el.attributeNames) assert.ok(!/^on/i.test(a), `an attribute ${a} is in the page`);
  }
  assert.ok(n > 40, `the page was drawn (${n} elements)`);
}

const count = (list, t) => list.filter((x) => x === t).length;

let ipN = 0;
async function post(env, o, now = Date.now()) {
  ipN++;
  const r = await send({ DIAG: env.DIAG, DIAG_IP_KEY, DIAG_RULES }, report({ hash: HASH, ...o }), { now, ip: `192.0.2.${ipN}` });
  assert.equal(r.status, 200, JSON.stringify(r.body));
  assert.equal(r.body.kept, true);
}

describe('CRASHES pages: markup in a report is text', () => {
  test('one crash: every field shown, as text; the list: lower bounds, BACK AGAIN; the audit log', async () => {
    const env = adminEnv({ DIAG: diagDb() });
    const b = await loggedIn(env);
    // a report with markup in every text field wa-diag lets through, FIXED with a note in markup,
    // then the same crash again from the fixed versionCode: BACK AGAIN
    await post(env, { type: MARKUP, frames: [MARKUP, 'Arena.Update'], log: [MARKUP, '+2.0s E done'], reason: MARKUP, os: SHORT, gfx: SHORT }, Date.now() - DAY);
    const r = await b.post('crash/state', { hash: HASH, state: 'fixed', fixed_in: 33, note: MARKUP, op: newOp() });
    assert.equal(r.status, 200, JSON.stringify(r.body));
    await post(env, { type: MARKUP, frames: [MARKUP] });

    const one = await panelAt(env, b, `#/crash/${HASH}`);
    onlyText(one.doc);
    const texts = textsOf(one.doc);
    assert.ok(!texts.includes('THIS PAGE DID NOT LOAD'), texts.join(' | '));
    // the name, the top frame, a frame, a log line, what Android said, the note
    assert.ok(count(texts, MARKUP) >= 6, `the markup is shown as text (${count(texts, MARKUP)} times)`);
    assert.ok(texts.includes(`${SHORT}, API 33`), 'the Android version');
    assert.ok(texts.includes(SHORT), 'the graphics');
    assert.ok(texts.includes('+2.0s E done'));
    assert.ok(texts.includes('BACK AGAIN'));
    assert.ok(texts.includes('CHANGE STATE'));
    assert.ok(one.doc.title.startsWith(`${MARKUP} - `), 'the window title');

    const list = await panelAt(env, b, '#/crashes');
    onlyText(list.doc);
    const lt = textsOf(list.doc);
    assert.ok(lt.includes('Counts are lower bounds (per-address daily caps).'), lt.join(' | '));
    assert.ok(lt.includes('BACK AGAIN'));
    assert.ok(count(lt, MARKUP) >= 2, 'the name and the top frame');

    const log = await panelAt(env, b, '#/log');
    onlyText(log.doc);
    assert.ok(textsOf(log.doc).includes('Crash state'));
    assert.ok(textsOf(log.doc).some((t) => t.includes(MARKUP)), 'the crash and the note, in words');
  });

  test('without the binding: CRASH SERVER NOT SET UP on both pages', async () => {
    const env = adminEnv();
    const b = await loggedIn(env);
    for (const hash of ['#/crashes', `#/crash/${HASH}`]) {
      const p = await panelAt(env, b, hash);
      onlyText(p.doc);
      assert.ok(textsOf(p.doc).includes('CRASH SERVER NOT SET UP'), hash);
    }
  });
});
