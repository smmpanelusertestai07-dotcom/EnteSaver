// The panel as its user has it in front of him: ui/panel.js in the document stand-in (minidom.mjs),
// logged in as a browser of helpers.mjs, against the Worker's own API. A test opens a page, presses
// a button by its words, types into a field by its label and reads what the page says.
import assert from 'node:assert/strict';
import { BASE, ORIGIN, admin } from './helpers.mjs';
import { everything, runPanel, textsOf } from './minidom.mjs';

const clean = (t) => t.replace(/\s+/g, ' ').trim();

// The panel at `hash` in the browser b. o.lose(name, method): true makes the answer of that call
// get lost on the way (the server did what it asks; the page hears nothing).
export async function openPage(env, b, hash, o = {}) {
  const calls = [];
  const p = runPanel({
    hash,
    now: () => Date.now(), // (the test's clock: ../../test/helpers.mjs clock)
    fetch: async (url, init) => {
      const headers = new Headers(init.headers);
      headers.set('cookie', `__Host-wa_admin=${b.cookie}`);
      headers.set('sec-fetch-site', 'same-origin');
      headers.set('cf-connecting-ip', b.ip);
      headers.set('user-agent', b.ua);
      if (init.method === 'POST') headers.set('origin', ORIGIN);
      const res = await admin.fetch(new Request(BASE + url, { method: init.method, headers, body: init.body }), env);
      const name = url.replace(/^api\//, '').replace(/\?.*$/, '');
      calls.push({ method: init.method, name, status: res.status, body: init.body ? JSON.parse(init.body) : null });
      if (page.lose && page.lose(name, init.method)) throw new TypeError('the answer was lost');
      return res;
    },
  });
  const page = {
    ...p,
    calls,
    lose: o.lose ?? null,
    // every text of the page (or under el), one line each
    texts: (el) => textsOf(el ? { documentElement: el } : p.doc).map(clean).filter(Boolean),
    // the whole text of the page, or of el
    text: (el = p.doc.documentElement) => clean(textsOf({ documentElement: el }).join(' ')),
    // the open sheet, or null. (Never hand an element to an assert that prints what it got: the
    // whole document hangs on it. Use assert.ok, or its text.)
    sheet: () => p.doc.querySelector('dialog.sheet'),
    // the message after a change
    toast: () => (p.doc.querySelector('.toast') ? page.text(p.doc.querySelector('.toast')) : null),
    // the buttons one can press now: under el, else in the open sheet, else on the page
    buttons: (el) => [...(el ?? page.sheet() ?? p.doc.documentElement).querySelectorAll('button')].filter((x) => !x.disabled && !x.hidden),
    names: (el) => page.buttons(el).map((x) => page.text(x)).filter(Boolean),
    async press(text, el) {
      const list = page.buttons(el).filter((x) => page.text(x) === text);
      assert.equal(list.length, 1, `one button "${text}" (there are: ${page.names(el).join(' | ')})`);
      list[0].click();
      await p.settle();
    },
    // types into the field with that label (in the open sheet)
    type(label, text) {
      const l = [...page.sheet().querySelectorAll('label')].find((x) => clean(x.textContent).startsWith(label));
      assert.ok(l, `a field "${label}"`);
      const box = [...everything(p.doc)].find((x) => x.id && x.id === l.htmlFor);
      box.value = text;
      box.dispatchEvent({ type: 'input' });
    },
    // picks one of the choices that look like cards (in the open sheet), by its value
    choose(value) {
      const all = [...page.sheet().querySelectorAll('input[type=radio]')];
      const one = all.find((x) => x.value === value);
      assert.ok(one, `a choice "${value}"`);
      for (const x of all) if (x.name === one.name) x.checked = x === one;
      one.dispatchEvent({ type: 'change' });
    },
  };
  await p.settle();
  assert.deepEqual(p.doc.sinks, [], 'nothing was put in as markup');
  return page;
}
