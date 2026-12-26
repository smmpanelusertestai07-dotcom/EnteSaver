'use strict';
// Wolf Arena admin panel: one small page, no framework and no outside file. It talks only to its
// own API (api/<name>, next to this file), with the header X-WA-Admin: 1 on every call and JSON on
// every change. Everything a player or an admin typed is put into the page as text (textContent,
// text nodes), never as markup; links only ever point at the panel's own pages (#/...); the icons
// are copies of the drawings in index.html's <template id="icons">.
//
// Pages (the part after # in the address):
//   #/home  #/withdrawals?state=  #/users?q=&sort=  #/user/<id>  #/tx?q=&kind=&from=&to=&ref=
//   #/tx?tab=orders&state=&q=  #/rooms?state=  #/settings?key=  #/admin  #/log?action=&target=
//   #/support?view=&topic=  #/ticket/<id>  #/reports?view=  #/report/<id>
//   #/crashes?view=  #/crash/<hash>
//   #/gifts?pid=&from=&to=  #/gifts?tab=top&from=&to=
// The frame: a side bar from 900 px; on a phone a top bar (the page's title, a back arrow) and a
// bottom bar (HOME, WITHDRAWALS, PLAYERS, MORE). A page shows grey shapes where it will be until its
// first answer comes (nothing jumps), and keeps what it shows while REFRESH reads it again.
// Every change happens in a sheet (a dialog, from the bottom on a phone) that says what will
// happen and acts only on YES. Its button is busy while the server works, and the change carries
// an op token (a random id the server uses to do a change once) that stays the same for the same
// change until it worked: YES again after a lost answer, or the same change sent again from a new
// sheet, is never done twice. A toast says what happened.
(() => {
  const app = document.getElementById('app');
  const ICONS = document.getElementById('icons');
  const root = document.documentElement;
  const ID_RE = /^[0-9a-f]{32}$/;
  const OLD = 'Old games (1.13.0 and older)';

  // ---------------------------------------------------------------- the page's elements
  const PROPS = new Set([
    'value', 'checked', 'disabled', 'hidden', 'type', 'name', 'min', 'max', 'step', 'placeholder', 'autocomplete', 'required',
    'readOnly', 'maxLength', 'tabIndex', 'id', 'htmlFor', 'title', 'inputMode', 'spellcheck', 'autocapitalize', 'noValidate',
    'enterKeyHint',
  ]);

  // h('div.card', {props}, ...children): an element; children are elements or plain text.
  function h(tag, props, ...kids) {
    const dot = tag.indexOf('.');
    const el = document.createElement(dot < 0 ? tag : tag.slice(0, dot));
    if (dot >= 0) el.className = tag.slice(dot + 1).replace(/\./g, ' ');
    if (props) {
      for (const k of Object.keys(props)) {
        const v = props[k];
        if (v === undefined || v === null || v === false) continue;
        if (k === 'on') for (const ev of Object.keys(v)) el.addEventListener(ev, v[ev]);
        else if (k === 'cls') el.classList.add(...String(v).split(' ').filter(Boolean));
        else if (k === 'text') el.textContent = String(v);
        else if (k === 'href') {
          if (typeof v !== 'string' || !v.startsWith('#/')) throw new Error('a link of the panel goes to one of its own pages');
          el.setAttribute('href', v);
        } else if (PROPS.has(k)) el[k] = v;
        else el.setAttribute(k, v === true ? '' : String(v));
      }
    }
    return put(el, kids);
  }

  function put(el, kids) {
    for (const k of kids) {
      if (k === null || k === undefined || k === false || k === '') continue;
      if (Array.isArray(k)) put(el, k);
      else el.append(k instanceof Node ? k : String(k));
    }
    return el;
  }

  const clear = (el) => {
    el.replaceChildren();
    return el;
  };

  let uidN = 0;
  const uid = (p) => `${p}-${++uidN}`;

  // One of the drawings of index.html (lines in the text colour; "art" ones keep their colours).
  function icon(name, cls) {
    const src = ICONS ? ICONS.content.getElementById(`i-${name}`) : null;
    if (!src) return null;
    const el = src.cloneNode(true);
    el.removeAttribute('id');
    el.setAttribute('aria-hidden', 'true');
    el.setAttribute('focusable', 'false');
    el.classList.add('ico');
    if (cls) for (const c of cls.split(' ')) if (c) el.classList.add(c);
    return el;
  }

  // ---------------------------------------------------------------- numbers, money, times
  const fmtN = new Intl.NumberFormat('en-IN');
  const fmt2 = new Intl.NumberFormat('en-IN', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
  const num = (x) => (typeof x === 'number' && Number.isFinite(x) ? fmtN.format(x) : '-');
  const signed = (x) => (x > 0 ? `+${num(x)}` : x < 0 ? `−${num(-x)}` : '0');
  const plural = (n, one, many) => `${num(n)} ${n === 1 ? one : many}`;
  const short = (id) => (typeof id === 'string' ? id.slice(0, 8) : '-');

  // Rupees: a whole number (a withdrawal: 1 diamond pays ₹1) or a price as the server keeps it ("50.00").
  function rupees(v) {
    const n = typeof v === 'string' ? Number(v) : v;
    if (typeof n !== 'number' || !Number.isFinite(n)) return '-';
    return `₹${Number.isInteger(n) ? fmtN.format(n) : fmt2.format(n)}`;
  }

  // The game a player last came with: its version name ("1.13.0") or code (30).
  const verText = (v) => (!v ? '-' : /^[0-9]+$/.test(v) ? `code ${v}` : `v${v}`);

  // A whole number typed in a box, from lo to hi, or null.
  function intOf(text, lo, hi) {
    const t = String(text).trim();
    if (!/^[0-9]{1,9}$/.test(t)) return null;
    const v = Number(t);
    return v >= lo && v <= hi ? v : null;
  }
  // What is wrong with a number intOf() refused: too big, too small, or not a whole number.
  function rangeErr(text, lo, hi) {
    const t = String(text).trim();
    const v = /^[0-9]{1,15}$/.test(t) ? Number(t) : null;
    if (v !== null && v > hi) return `${num(v)} is more than ${num(hi)}.`;
    if (v !== null && v < lo) return `${num(v)} is less than ${num(lo)}.`;
    return `A whole number from ${num(lo)} to ${num(hi)}.`;
  }

  const TZ = 'Asia/Kolkata';
  const DAY_MS = 86400000;
  const fmtDay = new Intl.DateTimeFormat('en-IN', { timeZone: TZ, day: 'numeric', month: 'short' });
  const fmtDayYear = new Intl.DateTimeFormat('en-IN', { timeZone: TZ, day: 'numeric', month: 'short', year: 'numeric' });
  const fmtWeek = new Intl.DateTimeFormat('en-IN', { timeZone: TZ, weekday: 'short', day: 'numeric', month: 'short' });
  const fmtTime = new Intl.DateTimeFormat('en-IN', { timeZone: TZ, hour: 'numeric', minute: '2-digit', hour12: true });
  const fmtYear = new Intl.DateTimeFormat('en-IN', { timeZone: TZ, year: 'numeric' });
  const fmtISO = new Intl.DateTimeFormat('en-CA', { timeZone: TZ, year: 'numeric', month: '2-digit', day: '2-digit' });
  const fmtDate = new Intl.DateTimeFormat('en-IN', { timeZone: 'UTC', day: 'numeric', month: 'short', year: 'numeric' });
  const thisYear = (d) => fmtYear.format(d) === fmtYear.format(new Date());

  // A moment as India time: "4 Dec, 11:30 am" (with the year when it is not this year).
  function when(ms) {
    if (!ms) return '-';
    const d = new Date(ms);
    return `${(thisYear(d) ? fmtDay : fmtDayYear).format(d)}, ${fmtTime.format(d)}`;
  }

  // Only the day: "4 Dec" (with the year when it is not this year).
  function dateOf(ms) {
    if (!ms) return '-';
    const d = new Date(ms);
    return (thisYear(d) ? fmtDay : fmtDayYear).format(d);
  }

  const timeOf = (ms) => fmtTime.format(new Date(ms));
  const dayOf = (ms) => fmtISO.format(new Date(ms)); // "2026-12-05" in India
  const dayText = (iso) => fmtDate.format(new Date(`${iso}T00:00:00Z`)); // "5 Dec 2026"

  // How long something lasted: "12 min", "3 h", "2 days".
  function lasted(ms) {
    const m = Math.max(0, Math.round(ms / 60000));
    if (m < 60) return `${Math.max(1, m)} min`;
    const hrs = Math.round(m / 60);
    if (hrs < 48) return `${hrs} h`;
    return `${Math.round(hrs / 24)} days`;
  }

  function ago(ms) {
    if (!ms) return 'never';
    const d = Date.now() - ms;
    return d < 60000 ? 'just now' : `${lasted(d)} ago`;
  }

  // The heading of a day in a list: TODAY, YESTERDAY, THU, 3 DEC.
  function dayLabel(ms) {
    const d = dayOf(ms);
    if (d === dayOf(Date.now())) return 'TODAY';
    if (d === dayOf(Date.now() - DAY_MS)) return 'YESTERDAY';
    const t = new Date(ms);
    return (thisYear(t) ? fmtWeek.format(t) : fmtDayYear.format(t)).toUpperCase();
  }

  // ---------------------------------------------------------------- the API
  class ApiError extends Error {
    constructor(status, body) {
      super(body && typeof body.msg === 'string' ? body.msg : `HTTP ${status}`);
      this.status = status;
      this.body = body && typeof body === 'object' ? body : {};
    }
  }

  // A problem found before anything is sent; field: the form field it is about (shown under it).
  class Problem extends Error {
    constructor(msg, field) {
      super(msg);
      this.field = field || null;
    }
  }

  // quiet: a 401 is the caller's to handle (the first look, before any login)
  async function api(method, name, data, quiet) {
    let url = `api/${name}`;
    const init = { method, headers: { 'X-WA-Admin': '1' }, credentials: 'same-origin', cache: 'no-store', redirect: 'error' };
    if (method === 'GET') {
      const q = new URLSearchParams();
      for (const [k, v] of Object.entries(data || {})) if (v !== undefined && v !== null && v !== '') q.set(k, String(v));
      const s = q.toString();
      if (s) url += `?${s}`;
    } else {
      init.headers['Content-Type'] = 'application/json';
      init.body = JSON.stringify(data || {});
    }
    let res;
    try {
      res = await fetch(url, init);
    } catch {
      throw new ApiError(0, { err: 'net' });
    }
    let body;
    try {
      body = await res.json();
    } catch {
      body = { ok: false, err: res.status === 404 ? 'gone' : 'server' };
    }
    if (res.ok && body && body.ok === true) return body;
    const e = new ApiError(res.status, body);
    if (res.status === 401 && e.body.err === 'auth' && !quiet) {
      loggedOut('Your login has ended. Log in again.');
    }
    throw e;
  }

  const isAuthEnd = (e) => e instanceof ApiError && e.status === 401 && e.body.err === 'auth';
  const isNet = (e) => e instanceof ApiError && e.status === 0;

  function errText(e) {
    if (e instanceof Problem) return e.message;
    if (!(e instanceof ApiError)) return 'Something went wrong on this page. Reload it and try again.';
    const b = e.body;
    if (typeof b.msg === 'string' && b.msg) return b.msg;
    switch (b.err) {
      case 'net':
        return 'No answer from the server. Check your internet and try again.';
      case 'auth':
        return 'Your login has ended. Log in again.';
      case 'csrf':
        return 'Refused: this did not come from the panel. Reload the page.';
      case 'slow':
        return `Too many wrong passwords. Wait ${plural(Math.max(1, Math.ceil((b.wait || 60) / 60)), 'minute', 'minutes')}, then try again.`;
      case 'login':
        return 'Wrong name or password.';
      case 'code':
        return 'Type the 6-digit code from your authenticator app.';
      case 'reauth':
        return 'Type your password again first.';
      case 'big':
        return 'Too much text.';
      case 'gone':
        return "The panel's address has changed: open the new link.";
      case 'server':
        return 'The server had a problem. Try again in a minute.';
      case 'none':
        return 'Not found. It may have been deleted.';
      case 'bad':
        return 'Something in the form is not right. Check it and try again.';
      default:
        return `The server said no (${e.status}${b.err ? `, ${b.err}` : ''}).`;
    }
  }

  // What a load that failed says (a page, more rows, a login: nothing that changes anything, so no
  // word about a change done twice); again: what to do once the connection is back.
  function loadErr(e, again) {
    return isNet(e) ? `No answer from the server. Check your internet, then ${again}.` : errText(e);
  }

  function newOp() {
    const b = new Uint8Array(16);
    crypto.getRandomValues(b);
    return Array.from(b, (x) => x.toString(16).padStart(2, '0')).join('');
  }

  // The op token of a change: the same one for the same change (sig: what it sends) until the
  // server answered that it worked, so a retry after a lost answer is never done twice.
  const ops = new Map();
  function opFor(key, sig) {
    const o = ops.get(key);
    if (o && o.sig === sig) return o.op;
    const op = newOp();
    ops.set(key, { sig, op });
    return op;
  }
  const opDone = (key) => ops.delete(key);

  // The same ADD, MINUS or BONUS TO ALL of the last 12 hours, from the audit log: its newest row,
  // or null. A press whose answer got lost was done all the same, and a page that was loaded again
  // knows nothing of it. So the review tells of it (sameNote) and its YES says ONCE MORE; the row's
  // number goes with the change (seen), so that one that comes in meanwhile is asked about too (409
  // "twice", src/twice.js).
  const TWICE_MS = 12 * 3600 * 1000;
  async function sameBefore(action, target, isSame) {
    const r = await api('GET', 'log', { action, target });
    return r.list.find((l) => l.at > Date.now() - TWICE_MS && isSame(l)) || null;
  }
  const sameNote = (x, what, more) =>
    h('div.msg.msg-bad', null, icon('alert'), h('span', { text: `The same ${what} ${ago(x.at)} by ${x.user}: “${x.reason}”. It is done: YES ${more} once more.` }));
  // a 409 "twice" as such a row, or null
  const twiceIn = (e) => (e instanceof ApiError && e.status === 409 && e.body.err === 'twice' ? { n: e.body.n, at: e.body.at, user: e.body.by, reason: e.body.reason } : null);

  // ---------------------------------------------------------------- small parts
  const badge = (text, tone) => h('span.badge', { cls: tone ? `b-${tone}` : '', text });
  const PLAYER_STATE = { open: ['OPEN', 'good'], blocked: ['BLOCKED', 'bad'], moved: ['MOVED', 'info'], deleted: ['DELETED', 'bad'] };
  const stateBadge = (st) => (PLAYER_STATE[st] ? badge(...PLAYER_STATE[st]) : null);

  // An amount of one wallet with its picture: the coin (DEPOSIT) or the diamond (WINNING).
  function money(n, wallet, sign) {
    const cls = sign ? (n > 0 ? 'plus' : n < 0 ? 'minus' : 'zero') : '';
    const gem = wallet === 'winning';
    return h('span.money', { cls }, icon(gem ? 'gem' : 'coin'), sign ? signed(n) : num(n), h('span.sr', { text: gem ? ' diamonds' : ' coins' }));
  }

  // A card's big number: how many characters wide it is (a picture counted as 3) in --n, so a long
  // one gets smaller to fit its card instead of breaking over two lines (panel.css .stat-value).
  function fit(el) {
    let n = 0;
    for (const k of el.childNodes) {
      if (k.nodeType === Node.TEXT_NODE) n += k.textContent.length;
      else if (k.classList && k.classList.contains('ico')) n += 3;
    }
    el.style.setProperty('--n', String(Math.max(n, 1)));
    return el;
  }

  const userHref = (id) => `#/user/${encodeURIComponent(id)}`;

  // A player: a link to their page (a deleted one's page shows its history too).
  // name: the player's name; null: the account is deleted; undefined: not known here.
  function who(id, name) {
    if (!id) return h('span.dim', { text: '-' });
    const text = name === undefined ? `player ${short(id)}` : name === null ? `deleted player ${short(id)}` : name || `(no name) ${short(id)}`;
    return h('a.nm', { href: userHref(id), text });
  }

  // A round badge with the first letter of a name, its colour from the id.
  function avatar(id, name, big) {
    const t = typeof name === 'string' ? name.trim() : '';
    const hue = typeof id === 'string' && /^[0-9a-f]{2}/.test(id) ? parseInt(id.slice(0, 2), 16) % 6 : 0;
    return h('span.avatar', { cls: `h${hue}${big ? ' avatar-lg' : ''}`, 'aria-hidden': 'true', text: t ? [...t][0] : '?' });
  }

  function playerChip(a) {
    return h('div.who', null, avatar(a.id, a.name), h('div', null, h('div.name', { text: a.name || '(no name)' }), h('div.meta.mono.one', { text: a.id })));
  }

  function hrefOf(path, params) {
    let s = `#/${path}`;
    if (params) {
      const q = new URLSearchParams();
      for (const [k, v] of Object.entries(params)) if (v !== '' && v !== undefined && v !== null) q.set(k, String(v));
      const t = q.toString();
      if (t) s += `?${t}`;
    }
    return s;
  }

  function go(hash) {
    if (location.hash === hash) route(true);
    else location.hash = hash;
  }

  async function copyText(text) {
    try {
      await navigator.clipboard.writeText(text);
      return true;
    } catch {
      const t = h('textarea.sr', { readOnly: true });
      t.value = text;
      (document.querySelector('dialog[open]') || document.body).append(t);
      t.select();
      let done = false;
      try {
        done = document.execCommand('copy');
      } catch {
        done = false;
      }
      t.remove();
      return done;
    }
  }

  // A value to copy (a UPI id, an id) with its COPY button.
  function copyBox(text, what) {
    const btn = h('button.icon-btn', { type: 'button', title: `Copy ${what}`, 'aria-label': `Copy ${what}` }, icon('copy'));
    btn.addEventListener('click', async () => {
      if (await copyText(text)) {
        btn.replaceChildren(icon('check'));
        btn.classList.add('done');
        toast(`Copied ${what}.`, 'quiet');
        setTimeout(() => {
          btn.replaceChildren(icon('copy'));
          btn.classList.remove('done');
        }, 1800);
      } else {
        toast(`Copying did not work here: select ${what} and copy it.`, 'bad');
      }
    });
    // (a <wbr> after each "@" and ".": a UPI id that needs two lines breaks there, not inside a word)
    const parts = String(text).split(/(?<=[@.])/);
    return h('div.copy', null, h('span.mono', null, parts.map((p, i) => (i ? [h('wbr'), p] : p))), btn);
  }

  const emptyBox = (ico, title, text) => h('div.empty', null, icon(ico), h('b', { text: title }), text ? h('span', { text }) : null);

  // A message in a form or a sheet: msg.bad(text), msg.info(text), msg.good(text), msg.clear().
  function msgBox() {
    const el = h('div.msg', { hidden: true, role: 'status' });
    const set = (text, kind) => {
      el.className = `msg msg-${kind}`;
      el.replaceChildren(icon(kind === 'bad' ? 'alert' : kind === 'good' ? 'check' : 'info'), h('span', { text }));
      el.hidden = !text;
    };
    return {
      el,
      bad: (t) => set(t, 'bad'),
      info: (t) => set(t, 'info'),
      good: (t) => set(t, 'good'),
      clear() {
        el.hidden = true;
        el.replaceChildren();
      },
    };
  }

  // A labelled control with its hint and its error line (setErr), both read out with it; while
  // the error shows it stands in for the hint (one message, never the same one twice).
  //   o.opt: a word after the label (OPTIONAL); o.box: what to show instead of the control (a
  //   wrapper around it); o.after: something under it (a counter, a preview). .err: the error line
  //   (a row of narrow fields puts it under the whole row).
  function field(label, control, o = {}) {
    if (!control.id) control.id = uid('f');
    const hint = o.hint ? h('p.field-hint', { id: `${control.id}-h`, text: o.hint }) : null;
    const err = h('p.field-err', { id: `${control.id}-e`, hidden: true });
    const describe = (bad) => control.setAttribute('aria-describedby', [hint && !bad ? hint.id : '', err.id].filter(Boolean).join(' '));
    describe(false);
    const el = h('div.field', null, h('label.field-label', { htmlFor: control.id }, label, o.opt ? h('span.opt', { text: o.opt }) : null), o.box || control, o.after || null, hint, err);
    el.setErr = (t) => {
      err.textContent = t || '';
      err.hidden = !t;
      if (hint) hint.hidden = !!t;
      describe(!!t);
      if (t) control.setAttribute('aria-invalid', 'true');
      else control.removeAttribute('aria-invalid');
    };
    el.err = err;
    control.addEventListener('input', () => {
      if (!err.hidden) el.setErr('');
    });
    return el;
  }

  // A labelled group of controls (switches, pack rows) with one error line.
  function group(label, content, o = {}) {
    const id = uid('g');
    const err = h('p.field-err', { hidden: true });
    const hint = o.hint ? h('p.field-hint', { text: o.hint }) : null;
    const el = h('div.field', { role: 'group', 'aria-labelledby': id }, h('span.field-label', { id, text: label }), content, hint, err);
    el.setErr = (t) => {
      err.textContent = t || '';
      err.hidden = !t;
      if (hint) hint.hidden = !!t;
    };
    el.err = err;
    return el;
  }

  const textInput = (o = {}) => h('input.input', { type: 'text', autocomplete: 'off', spellcheck: false, ...o });
  const numInput = (o = {}) => h('input.input', { type: 'text', inputMode: 'numeric', autocomplete: 'off', ...o });
  const pwInput = (autocomplete) => h('input.input', { type: 'password', autocomplete, maxLength: 512 });

  function selectBox(options, value) {
    const s = h('select.select', null, options.map(([v, t]) => h('option', { value: v, text: t })));
    s.value = value;
    if (s.selectedIndex < 0) s.selectedIndex = 0;
    return s;
  }

  // Choices that look like cards: options [value, title, small text, icon].
  function choice(label, options, value) {
    const name = uid('c');
    const inputs = [];
    const el = h(
      'fieldset.field',
      null,
      h('legend.field-label', { text: label }),
      h(
        'div.choice',
        { cls: options.some((o) => o[2]) ? 'choice-sub' : '' },
        options.map(([v, title, sub, ico]) => {
          const input = h('input', { type: 'radio', name, value: v, checked: v === value });
          inputs.push(input);
          return h('label.choice-opt', null, input, h('span.dot'), ico ? icon(ico) : null, h('span', null, title, sub ? h('small', { text: sub }) : null));
        }),
      ),
    );
    return {
      el,
      get value() {
        const c = inputs.find((x) => x.checked);
        return c ? c.value : '';
      },
    };
  }

  function switchRow(title, sub, checked) {
    const input = h('input.switch', { type: 'checkbox', role: 'switch', checked });
    return { el: h('label.switch-row', null, h('span', null, h('b', { text: title }), sub ? h('small', { text: sub }) : null), input), input };
  }

  // (a row whose value holds a link gets kv-a: more room around it for the link's tap area)
  const hasLink = (v) => (v instanceof Element ? v.matches('a') || v.querySelector('a') !== null : Array.isArray(v) && v.some(hasLink));
  function kv(rows) {
    return h(
      'dl.kv',
      null,
      rows.filter(Boolean).map(([k, v]) => {
        const cls = hasLink(v) ? 'kv-a' : '';
        return [h('dt', { text: k, cls }), h('dd', { cls }, v === null || v === undefined || v === '' ? '-' : v)];
      }),
    );
  }

  const card = (title, ico, ...kids) => h('section.card', null, h('div.card-head', null, ico ? icon(ico) : null, h('h2.card-title', { text: title })), h('div.card-body', null, kids));

  const pill = (text, o = {}) => h('span.pill', { cls: o.off ? 'off' : '' }, o.ico ? icon(o.ico) : null, h('b', { text }), o.sub ? ` ${o.sub}` : null, o.sr ? h('span.sr', { text: o.sr }) : null);

  function button(text, ico, cls, onClick) {
    const b = h('button.btn', { type: 'button', cls }, icon(ico), text);
    b.addEventListener('click', onClick);
    return b;
  }

  function sectionHead(title, aside) {
    return h('div.section-head', null, h('h2.section-title', { text: title }), aside || null);
  }

  // A list read PAGE rows at a time: [the list, the LOAD MORE place].
  //   o.first: the first answer; o.more(cursor): the next one; o.row(x): one row; o.empty: what an
  //   empty list shows; o.head: the column names of a wide screen; o.cls: a class of the list;
  //   o.group(x) / o.groupHead(x): rows under a heading each (the days of the audit log).
  function pager(o) {
    const box = h('div', { cls: o.cls || '' });
    const moreBox = h('div.more');
    let rows = null;
    let lastKey = null;
    let count = 0;
    const add = (p) => {
      for (const x of p.list) {
        if (o.group) {
          const k = o.group(x);
          if (!rows || k !== lastKey) {
            lastKey = k;
            rows = h('div.rows');
            box.append(o.groupHead(x), rows);
          }
        } else if (!rows) {
          rows = h('div.rows', null, o.head || null);
          box.append(rows);
        }
        rows.append(o.row(x));
        count++;
      }
      if (!count && !box.firstChild) box.append(h('div.rows', null, o.empty));
      moreBox.replaceChildren();
      if (p.next) {
        const btn = h('button.btn', { type: 'button', text: 'LOAD MORE' });
        btn.addEventListener('click', async () => {
          btn.disabled = true;
          btn.classList.add('busy');
          try {
            add(await o.more(p.next));
          } catch (e) {
            btn.disabled = false;
            btn.classList.remove('busy');
            if (!isAuthEnd(e)) toast(loadErr(e, 'press LOAD MORE again'), 'bad');
          }
        });
        moreBox.append(btn, h('small', { text: `${num(count)} shown` }));
      } else if (count > 20) {
        moreBox.append(h('small', { text: `All ${num(count)} shown.` }));
      }
    };
    add(o.first);
    return [box, moreBox];
  }

  const rowsOf = (list, row, empty) => h('div.rows', null, list.length ? list.map(row) : empty);

  // ---------------------------------------------------------------- toasts
  // The message after a change: one at a time, so messages never pile up over the page (a new one
  // takes the last one's place at once; the live region stays, so a screen reader reads the new
  // one); gone after 4 seconds (a problem: 8) or at a tap, which its X shows. Inside the open sheet
  // while there is one: a modal dialog covers everything else. Its place: see place().
  //   kind: 'good', 'bad', or 'quiet': for a screen reader only (the copy button shows its own check)
  const toastBox = h('div.toasts', { role: 'status', 'aria-live': 'polite' });

  function toast(text, kind = 'good') {
    const host = document.querySelector('dialog.sheet[open]') || document.body;
    if (toastBox.parentNode !== host) host.append(toastBox);
    const bad = kind === 'bad';
    const t = kind === 'quiet' ? h('p.sr', { text }) : h('div.toast', { cls: bad ? 'toast-bad' : '' }, icon(bad ? 'alert' : 'check'), h('span', { text }), icon('x', 'toast-x'));
    toastBox.replaceChildren(t);
    const end = () => {
      t.classList.add('out');
      setTimeout(() => t.remove(), 250);
    };
    const timer = setTimeout(end, bad ? 8000 : 4000);
    t.addEventListener('click', () => {
      clearTimeout(timer);
      end();
    });
    place();
  }

  // Where the message lies. On a phone just above the tab bar (panel.css), never over it: one tap
  // on a tab opens that page at once. In an open sheet just above the sheet's foot, never over
  // CANCEL or YES: it is lifted by what it would cover (--toast-lift). What has the keyboard is
  // never under it: while it would be (after a change the keyboard goes back to the page, maybe to
  // a button under the message), the message waits at the top of the screen, under the title (in
  // a sheet: under the sheet's head, --toast-top), and it comes back down once the keyboard moves
  // on (another page: its title). The box's place is measured, not the message's own: that one
  // starts 12 px lower (it rises).
  const meet = (a, b) => a.left < b.right && b.left < a.right && a.top < b.bottom && b.top < a.bottom;
  function place(el = document.activeElement) {
    const st = toastBox.style;
    toastBox.classList.remove('up');
    st.removeProperty('--toast-lift');
    st.removeProperty('--toast-top');
    if (!toastBox.querySelector('.toast')) return;
    const dlg = toastBox.closest('dialog.sheet');
    if (dlg) {
      const box = toastBox.getBoundingClientRect();
      const f = dlg.querySelector('.sheet-foot').getBoundingClientRect();
      const top = f.top - parseFloat(getComputedStyle(toastBox).getPropertyValue('--s-2')); // (a gap above it)
      if (meet(box, { left: f.left, right: f.right, top, bottom: f.bottom })) st.setProperty('--toast-lift', `${box.bottom - top}px`);
      st.setProperty('--toast-top', `${dlg.querySelector('.sheet-head').getBoundingClientRect().bottom}px`);
    }
    if (!(el instanceof Element) || el === document.body || toastBox.contains(el)) return;
    if (meet(toastBox.getBoundingClientRect(), el.getBoundingClientRect())) toastBox.classList.add('up');
  }
  document.addEventListener('focusin', (ev) => place(ev.target));
  window.addEventListener('resize', () => place());

  // ---------------------------------------------------------------- sheets
  const sheets = new Set();

  // The keyboard's place is never lost on the page's body when what had it goes away (a sheet's
  // change, a page drawn again): it goes back to the button or link it was on, or to its new copy
  // (the same words at the same place among the page's buttons and links), else to the page title.
  const FOCUSABLE = 'a[href], button';
  const markOf = (el) => `${el.tagName} ${el.getAttribute('href') || ''} ${el.getAttribute('aria-label') || el.textContent.trim()}`;
  function markFocus(el) {
    if (!F || !(el instanceof HTMLElement) || el === F.main || !F.main.contains(el)) return null;
    if (!el.matches(FOCUSABLE)) return { key: '', nth: 0 };
    const key = markOf(el);
    return { key, nth: [...F.main.querySelectorAll(FOCUSABLE)].filter((x) => markOf(x) === key).indexOf(el) };
  }
  function focusBack(el, mark) {
    if (!F) return;
    const now = document.activeElement;
    if (now && now !== document.body && now.isConnected) return;
    let to = el instanceof HTMLElement && el.isConnected && !el.disabled ? el : null;
    if (!to && mark && mark.key) {
      const same = [...F.main.querySelectorAll(FOCUSABLE)].filter((x) => markOf(x) === mark.key && !x.disabled);
      to = same[Math.min(Math.max(mark.nth, 0), same.length - 1)] || null;
    }
    if (!to && !mark && !el) return;
    (to || F.title).focus({ preventScroll: true });
  }

  function closeSheets() {
    for (const s of [...sheets]) s.close(true);
  }

  // A sheet: {body, foot, form (around body and foot: Enter in a box presses the submit button),
  // close(force), setBusy(on, button), left (what to do when its user closed it)}. It closes with
  // its X, Esc, the phone's back gesture or a tap beside it, never while it is busy (force: the page
  // changes, it closes all the same).
  function openSheet(title, o = {}) {
    closeSheets();
    const titleId = uid('sh');
    const x = h('button.icon-btn', { type: 'button', title: 'Close', 'aria-label': 'Close' }, icon('x'));
    const body = h('div.sheet-body');
    const foot = h('div.sheet-foot');
    const form = h('form.sheet-form', { noValidate: true }, body, foot);
    const box = h('div.sheet-card', { cls: o.danger ? 'sheet-danger' : '' }, h('div.sheet-head', null, h('h2.sheet-title', { id: titleId, text: title }), x), form);
    const dlg = h('dialog.sheet', { 'aria-labelledby': titleId }, box);
    const opener = document.activeElement;
    const s = { dlg, body, foot, form, busy: false, closed: false };
    s.close = (force) => {
      if (s.closed || (s.busy && !force)) return;
      s.closed = true;
      sheets.delete(s);
      const moved = toastBox.parentNode === dlg;
      if (moved) document.body.append(toastBox);
      if (dlg.open) dlg.close();
      dlg.remove();
      if (!sheets.size) root.classList.remove('modal-open');
      if (moved) place(); // (the message stays: on the page now)
      if (!force && s.left) s.left();
      if (!force && opener && opener.isConnected && typeof opener.focus === 'function') opener.focus({ preventScroll: true });
      else if (force) {
        // (after a change: once the page shows it, see focusBack)
        const mark = markFocus(opener);
        queueMicrotask(() => focusBack(opener, mark));
      }
    };
    s.setBusy = (on, btn) => {
      s.busy = on;
      dlg.setAttribute('aria-busy', on ? 'true' : 'false');
      for (const c of box.querySelectorAll('button, input, select, textarea')) {
        if (on) {
          if (!c.disabled) {
            c.disabled = true;
            c.dataset.lock = '1';
          }
        } else if (c.dataset.lock) {
          c.disabled = false;
          delete c.dataset.lock;
        }
      }
      if (btn) btn.classList.toggle('busy', on);
    };
    x.addEventListener('click', () => s.close());
    dlg.addEventListener('cancel', (ev) => {
      ev.preventDefault();
      s.close();
    });
    // (the browser may close it by itself: a second Esc, a back gesture)
    dlg.addEventListener('close', () => s.close(true));
    let downOut = false;
    dlg.addEventListener('pointerdown', (ev) => {
      downOut = ev.target === dlg;
    });
    dlg.addEventListener('click', (ev) => {
      if (ev.target === dlg && downOut) s.close();
      downOut = false;
    });
    sheets.add(s);
    document.body.append(dlg);
    dlg.showModal();
    root.classList.add('modal-open');
    return s;
  }

  // A change made in a sheet. Step 1: the form (o.top, o.fields, o.submit). With a review (two
  // steps), REVIEW shows what will happen and YES does it; o.oneStep: the sheet itself says what
  // will happen and its button does it.
  //   o.key: the op's key; o.fresh: a change that only sets how something is (BLOCK, a setting):
  //   each sheet starts with a new op, so it is never taken for an older one whose answer got lost
  //   (what was changed since is changed again); every other change keeps its op until the server
  //   answered. o.check(): {payload, sig, review, yes, danger} (may ask the server; a Problem names
  //   the field it is about); o.run(payload, op): the API call; o.done(result, payload): the
  //   toast's text; o.fieldOf: the server's field names -> their fields; o.again(e, change): a
  //   refusal that asks again ({review, note}); o.conflict(e, sheet): true when it handled a
  //   refusal itself.
  // After a lost answer nobody knows what the page still shows rightly: closing the sheet then
  // loads the page again.
  function changeSheet(o) {
    const s = openSheet(o.title, { danger: o.danger });
    if (o.fresh) opDone(o.key);
    let sent = false;
    let lost = false;
    s.left = () => {
      if (lost) route(true);
    };
    const msg = msgBox();
    const cancel = h('button.btn.btn-ghost', { type: 'button', text: 'CANCEL' });
    cancel.addEventListener('click', () => s.close());
    const next = h('button.btn', { type: 'submit', cls: o.danger && o.oneStep ? 'btn-danger' : 'btn-primary', text: o.submit });
    const fields = (o.fields || []).filter(Boolean);
    const top = [].concat(o.top || []).filter(Boolean);
    let step = 1;
    let c = null;

    // the wrong field gets the keyboard, and its error line is in sight, not under the buttons
    const focusIn = (f) => {
      const el = f.querySelector('input:not([type=radio]):not([type=checkbox]), select, textarea, input');
      if (el) el.focus();
      f.err.scrollIntoView({ block: 'nearest' });
    };

    function showForm(first) {
      step = 1;
      s.body.replaceChildren(...top, ...fields, msg.el);
      s.foot.replaceChildren(cancel, next);
      if (!first) return;
      if (o.focus) o.focus.focus();
      else next.focus();
    }

    function showReview() {
      step = 2;
      const back = h('button.btn.btn-ghost', { type: 'button', text: 'BACK' });
      back.addEventListener('click', () => {
        msg.clear();
        showForm();
        next.focus();
      });
      const yes = h('button.btn', { type: 'submit', cls: c.danger ? 'btn-danger' : 'btn-primary', text: c.yes });
      s.body.replaceChildren(...c.review, msg.el);
      s.foot.replaceChildren(back, yes);
      s.body.scrollTop = 0;
      yes.focus();
    }

    function failed(e, btn) {
      if (e instanceof Problem) {
        if (e.field && e.field.setErr) {
          if (step === 2) showForm();
          e.field.setErr(e.message);
          focusIn(e.field);
        } else {
          msg.bad(e.message);
        }
        return;
      }
      const again = o.again ? o.again(e, c) : null;
      if (again) {
        c.review = again.review;
        showReview();
        msg.info(again.note);
        return;
      }
      const f = e instanceof ApiError && e.status === 400 && o.fieldOf ? o.fieldOf[e.body.field] : null;
      if (f) {
        if (step === 2) showForm();
        f.setErr(errText(e));
        focusIn(f);
        return;
      }
      if (o.conflict && o.conflict(e, s)) return;
      if (isNet(e)) msg.bad(`No answer from the server. Check your internet, then press ${btn ? btn.textContent : 'YES'} again: nothing is done twice.`);
      else msg.bad(errText(e));
      if (btn && btn.isConnected) btn.focus();
    }

    s.form.addEventListener('submit', async (ev) => {
      ev.preventDefault();
      if (s.busy) return;
      const btn = ev.submitter instanceof HTMLButtonElement ? ev.submitter : s.foot.querySelector('button[type=submit]');
      msg.clear();
      s.setBusy(true, btn);
      sent = false;
      try {
        if (step === 1) {
          for (const f of s.body.querySelectorAll('.field')) if (f.setErr) f.setErr('');
          c = await o.check();
          if (c.review && !o.oneStep) {
            s.setBusy(false, btn);
            if (!s.closed) showReview();
            return;
          }
        }
        sent = true;
        const r = await o.run(c.payload, opFor(o.key, c.sig));
        opDone(o.key);
        s.setBusy(false, btn);
        s.close(true);
        const text = o.done(r, c.payload);
        if (text) toast(text);
      } catch (e) {
        if (isAuthEnd(e)) return;
        if (sent && isNet(e)) lost = true;
        s.setBusy(false, btn);
        if (s.closed) {
          toast(errText(e), 'bad');
          return;
        }
        failed(e, btn);
      }
    });
    showForm(true);
    return s;
  }

  // ---------------------------------------------------------------- the frame
  // (waiting: withdrawals, asking: support tickets: the numbers in the menus; null: not known yet)
  const state = { user: null, expires: 0, waiting: null, asking: null };
  let F = null; // the frame's parts while someone is logged in

  const NAV = [
    ['home', 'HOME', 'home'],
    ['withdrawals', 'WITHDRAWALS', 'withdraw'],
    ['support', 'SUPPORT', 'chat'],
    ['users', 'PLAYERS', 'users'],
    ['tx', 'TRANSACTIONS', 'tx'],
    ['rooms', 'ROOMS', 'rooms'],
    ['cups', 'CUPS', 'cup'],
    ['gifts', 'GIFTS', 'gift'],
    null,
    ['settings', 'SETTINGS', 'settings'],
    ['admin', 'ADMIN', 'admin'],
    ['log', 'AUDIT LOG', 'log'],
    ['reports', 'REPORTS', 'alert'],
    ['crashes', 'CRASHES', 'alert'],
  ];
  const TABS = [
    ['home', 'HOME', 'home'],
    ['withdrawals', 'WITHDRAWALS', 'withdraw'],
    ['users', 'PLAYERS', 'users'],
  ];
  const MORE = [
    ['support', 'SUPPORT', 'chat', 'What players write to you'],
    ['tx', 'TRANSACTIONS', 'tx', 'Coin history and coin orders'],
    ['rooms', 'ROOMS', 'rooms', 'Paid rooms and FORCE REFUND'],
    ['cups', 'CUPS', 'cup', 'Tournaments that run by themselves'],
    ['gifts', 'GIFTS', 'gift', 'Coins players sent each other'],
    ['settings', 'SETTINGS', 'settings', 'Fees, coin packs, switches, notice'],
    ['admin', 'ADMIN', 'admin', 'Your password and your logins'],
    ['log', 'AUDIT LOG', 'log', 'Every change and login'],
    ['reports', 'REPORTS', 'alert', 'Player reports and bans'],
    ['crashes', 'CRASHES', 'alert', 'Crash reports from the game'],
  ];

  function frame() {
    const side = h('nav.side', { 'aria-label': 'Pages' });
    const back = h('button.icon-btn', { type: 'button', title: 'Back', 'aria-label': 'Back', hidden: true }, icon('back'));
    const mark = h('span.bar-mark', null, icon('mark'));
    const title = h('h1.bar-title', { tabIndex: -1 });
    const refresh = h('button.icon-btn', { type: 'button', title: 'Refresh', 'aria-label': 'Refresh this page' }, icon('refresh'));
    const progress = h('div.progress', { 'aria-hidden': 'true' });
    const main = h('main.main', { id: 'main', tabIndex: -1 });
    const tabbar = h('nav.tabbar', { 'aria-label': 'Pages' });
    const skip = h('button.skip', { type: 'button', text: 'SKIP TO THE PAGE' });
    skip.addEventListener('click', () => main.focus());
    back.addEventListener('click', goBack);
    refresh.addEventListener('click', () => route(true));
    const shell = h(
      'div.shell',
      null,
      skip,
      side,
      h('div.col', null, h('header.bar', null, back, mark, title, h('div.bar-acts', null, refresh)), progress, main, h('footer.foot', { text: 'All times are India time (IST).' })),
      tabbar,
    );
    clear(app).append(shell);
    F = { shell, side, tabbar, back, mark, title, refresh, progress, main, counts: [], active: '', parent: '#/home' };
  }

  function drawNav(active) {
    if (!F) return;
    F.active = active;
    F.counts = [];
    const count = (k) => {
      const c = h('span.count');
      F.counts.push([k, c]);
      return c;
    };
    const link = ([path, label, ico]) => {
      const on = path === active;
      return h('a.nav-a', { href: `#/${path}`, cls: on ? 'on' : '', 'aria-current': on ? 'page' : null }, icon(ico), h('span', { text: label }), COUNTED[path] ? count(COUNTED[path]) : null);
    };
    const out = h('button.icon-btn', { type: 'button', title: 'Log out', 'aria-label': 'Log out' }, icon('logout'));
    out.addEventListener('click', logOut);
    F.side.replaceChildren(
      h('div.brand', null, icon('mark'), h('div', null, h('b', { text: 'WOLF ARENA' }), h('small', { text: 'ADMIN' }))),
      ...NAV.map((n) => (n ? link(n) : h('div.nav-gap', { role: 'presentation' }))),
      h('div.side-user', null, avatar('', state.user), h('div', null, h('b', { text: state.user || '' }), h('small', { text: 'Logged in' })), out),
    );
    const tab = ([path, label, ico]) => {
      const on = path === active;
      return h('a.tab-a', { href: `#/${path}`, cls: on ? 'on' : '', 'aria-current': on ? 'page' : null }, h('span.tab-pill', null, icon(ico)), h('span.tab-label', { text: label }), COUNTED[path] ? count(COUNTED[path]) : null);
    };
    const inMore = MORE.some(([p]) => p === active);
    const more = h('button.tab-a', { type: 'button', cls: inMore ? 'on' : '', 'aria-haspopup': 'dialog' }, h('span.tab-pill', null, icon('more')), h('span.tab-label', { text: 'MORE' }), count('asking'));
    more.addEventListener('click', openMore);
    F.tabbar.replaceChildren(...TABS.map(tab), more);
    paintCount();
  }

  // How many wait, next to WITHDRAWALS and SUPPORT in the menus (on a phone SUPPORT is under MORE).
  const COUNTED = { withdrawals: 'waiting', support: 'asking' };
  const COUNT_WORDS = { waiting: ['withdrawal', 'withdrawals'], asking: ['support ticket', 'support tickets'] };
  function paintCount() {
    if (!F) return;
    for (const [k, c] of F.counts) {
      const n = state[k] || 0;
      c.textContent = num(n);
      c.title = `${plural(n, ...COUNT_WORDS[k])} waiting`;
      c.hidden = n <= 0;
    }
  }

  function setWaiting(n, k = 'waiting') {
    if (typeof n !== 'number') return;
    state[k] = Math.max(0, n);
    paintCount();
  }

  // both, from HOME's answer (support: null before its tables are there)
  function setCounts(d) {
    setWaiting(d.withdrawals.n);
    setWaiting(d.support ? d.support.n : 0, 'asking');
  }

  function openMore() {
    const s = openSheet('MORE');
    const active = F ? F.active : '';
    s.body.append(
      h(
        'nav.more-list',
        { 'aria-label': 'More pages' },
        MORE.map(([path, label, ico, sub]) => {
          const on = path === active;
          const a = h('a.more-a', { href: `#/${path}`, cls: on ? 'on' : '', 'aria-current': on ? 'page' : null }, h('span.act-ico', null, icon(ico)), h('div', null, h('b', { text: label }), h('small', { text: sub })), COUNTED[path] && state[COUNTED[path]] ? h('span.count', { text: num(state[COUNTED[path]]) }) : null, icon('chev'));
          a.addEventListener('click', () => s.close(true));
          return a;
        }),
      ),
    );
    const out = h('button.btn.btn-ghost', { type: 'button' }, icon('logout'), 'LOG OUT');
    out.addEventListener('click', () => {
      s.close(true);
      logOut();
    });
    s.foot.append(h('p.sheet-who', null, 'Logged in as ', h('b', { text: state.user || '' })), out);
    const first = s.body.querySelector('a');
    if (first) first.focus();
  }

  async function logOut() {
    try {
      await api('POST', 'logout', {});
    } catch (e) {
      // (without the server's answer this login still works: the page must not say it ended)
      if (isAuthEnd(e)) drafts.clear();
      else toast('NOT logged out: no answer from the server. Press LOG OUT again.', 'bad');
      return;
    }
    drafts.clear();
    loggedOut('You are logged out.');
  }

  function loggedOut(message) {
    state.user = null;
    state.waiting = null;
    state.asking = null;
    F = null;
    closeSheets();
    showLogin(message);
  }

  // ---------------------------------------------------------------- the login
  function showLogin(message) {
    document.title = 'Log in - Wolf Arena Admin';
    const name = textInput({ autocomplete: 'username', autocapitalize: 'none', maxLength: 64, id: 'login-name', enterKeyHint: 'next' });
    const pw = h('input.input', { type: 'password', autocomplete: 'current-password', maxLength: 512, id: 'login-pw', enterKeyHint: 'go' });
    const eye = h('button.icon-btn', { type: 'button', title: 'Show the password', 'aria-label': 'Show the password', 'aria-pressed': 'false' }, icon('eye'));
    eye.addEventListener('click', () => {
      const show = pw.type === 'password';
      pw.type = show ? 'text' : 'password';
      eye.setAttribute('aria-pressed', show ? 'true' : 'false');
      eye.replaceChildren(icon(show ? 'eyeoff' : 'eye'));
      pw.focus();
    });
    const msg = msgBox();
    if (message) msg.info(message);
    const btn = h('button.btn.btn-primary.btn-block', { type: 'submit', text: 'LOG IN' });
    const fName = field('NAME', name);
    const fPw = field('PASSWORD', pw, { box: h('div.pw', null, pw, eye) });
    // TWO-STEP LOGIN: the code box shows once the server asks for it (the right password of an
    // admin who turned two-step login on); the password stays typed and goes again with the code.
    const code = numInput({ autocomplete: 'one-time-code', maxLength: 7, id: 'login-code', enterKeyHint: 'go' });
    const fCode = field('CODE FROM YOUR APP', code, { hint: 'The 6 digits your authenticator app shows now.' });
    fCode.hidden = true;
    const form = h('form.form', { noValidate: true }, fName, fPw, fCode, msg.el, btn);
    form.addEventListener('submit', async (ev) => {
      ev.preventDefault();
      if (btn.disabled) return;
      msg.clear();
      if (!name.value.trim()) {
        fName.setErr('Type your name.');
        name.focus();
        return;
      }
      if (!pw.value) {
        fPw.setErr('Type your password.');
        pw.focus();
        return;
      }
      if (!fCode.hidden && !code.value.trim()) {
        fCode.setErr('Type the code from your app.');
        code.focus();
        return;
      }
      btn.disabled = true;
      btn.classList.add('busy');
      const sent = { name: name.value.trim(), password: pw.value };
      if (!fCode.hidden) sent.code = code.value.trim();
      try {
        const r = await api('POST', 'login', sent);
        pw.value = '';
        code.value = '';
        state.user = r.user;
        await start();
      } catch (e) {
        btn.disabled = false;
        btn.classList.remove('busy');
        code.value = '';
        if (e instanceof ApiError && e.status === 401 && e.body.err === 'code') {
          fCode.hidden = false;
          if (e.body.wrong) fCode.setErr(errText(e));
          else msg.info(errText(e));
          code.focus();
          return;
        }
        pw.value = '';
        fCode.hidden = true;
        msg.bad(loadErr(e, 'press LOG IN again'));
        (name.value ? pw : name).focus();
      }
    });
    clear(app).append(
      h(
        'main.login',
        null,
        h(
          'div.login-card',
          null,
          h('div.login-brand', null, icon('mark'), h('h1', null, h('b', { text: 'WOLF ARENA' })), h('span', { text: 'ADMIN' })),
          form,
          h('p.login-foot', { text: 'Every login is kept in the AUDIT LOG.' }),
        ),
      ),
    );
    name.focus();
  }

  async function start(quiet) {
    const me = await api('GET', 'me', null, quiet);
    state.user = me.user;
    state.expires = me.expires;
    frame();
    noteTrail();
    await route();
    if ((state.waiting === null || state.asking === null) && F) {
      api('GET', 'home')
        .then(setCounts)
        .catch(() => {});
    }
  }

  // ---------------------------------------------------------------- the router
  // The pages visited in this panel, so the back arrow goes where the admin came from.
  const trail = [];
  let replacing = false;

  function noteTrail() {
    const cur = location.hash || '#/home';
    if (replacing) {
      replacing = false;
      trail[Math.max(0, trail.length - 1)] = cur;
    } else if (trail.length > 1 && trail[trail.length - 2] === cur) {
      trail.pop();
    } else if (trail[trail.length - 1] !== cur) {
      trail.push(cur);
    }
    if (trail.length > 60) trail.splice(0, trail.length - 60);
  }

  function goBack() {
    if (trail.length > 1) {
      history.back();
      return;
    }
    replacing = true;
    location.replace(F ? F.parent : '#/home');
  }

  function parseHash() {
    const raw = location.hash.replace(/^#\/?/, '');
    const qi = raw.indexOf('?');
    const parts = (qi < 0 ? raw : raw.slice(0, qi)).split('/');
    let id = '';
    try {
      id = parts[1] ? decodeURIComponent(parts[1]) : '';
    } catch {
      id = '';
    }
    return { path: parts[0] || 'home', id, params: new URLSearchParams(qi < 0 ? '' : raw.slice(qi + 1)) };
  }

  function setTitle(t, doc) {
    if (F) F.title.textContent = t;
    document.title = `${doc || t} - Wolf Arena Admin`;
  }

  // Grey shapes where the page will be.
  function skeleton(kind) {
    const n = (k, cls) => Array.from({ length: k }, () => h(`div.skel.${cls}`));
    const rows = (k) => h('div.skel-rows', null, n(k, 'skel-row'));
    const line = (cls) => h(`div.skel.skel-line${cls ? `.${cls}` : ''}`);
    let kids;
    if (kind === 'home') {
      kids = [
        line('skel-head'),
        h('div.grid.grid-acts', null, n(1, 'skel-act')),
        h('div.section', null, line('skel-head'), h('div.grid.grid-stats', null, n(4, 'skel-stat'))),
        h('div.section', null, line('skel-head'), h('div.grid.grid-3', null, n(3, 'skel-stat'))),
      ];
    } else if (kind === 'users') {
      kids = [h('div.skel.skel-bar'), h('div.skel.skel-chips'), line(), rows(8)];
    } else if (kind === 'tx') {
      kids = [h('div.skel.skel-seg'), h('div.skel.skel-bar'), line(), rows(8)];
    } else if (kind === 'log') {
      kids = [line(), h('div.skel.skel-filters'), rows(6)];
    } else if (kind === 'player') {
      kids = [h('div.player', null, h('div.player-main', null, n(1, 'skel-card'), h('div.wallets', null, n(2, 'skel-stat'))), h('div.player-side', null, h('div.skel.skel-seg'), rows(5)))];
    } else if (kind === 'cards') {
      kids = [h('div.stack', null, n(3, 'skel-card'))];
    } else {
      kids = [h('div.skel.skel-seg'), line(), rows(kind === 'queue' ? 4 : 8)];
    }
    return [h('p.sr', { text: 'Loading...' }), h('div', { 'aria-hidden': 'true' }, kids)];
  }

  function problemBox(e) {
    const again = h('button.btn.btn-primary', { type: 'button' }, icon('refresh'), 'TRY AGAIN');
    again.addEventListener('click', () => route());
    return h('div.problem.card', { role: 'alert' }, icon('alert'), h('b', { text: 'THIS PAGE DID NOT LOAD' }), h('p.help', { text: loadErr(e, 'press TRY AGAIN') }), again);
  }

  let gen = 0;

  // A strip that scrolls sideways (tabs, chips) fades out at an edge with more behind it.
  const stripWatch = typeof ResizeObserver === 'function' ? new ResizeObserver((list) => list.forEach((e) => paintStrip(e.target))) : null;
  function paintStrip(el) {
    const max = el.scrollWidth - el.clientWidth;
    el.classList.toggle('more-l', max > 1 && el.scrollLeft > 1);
    el.classList.toggle('more-r', max > 1 && el.scrollLeft < max - 1);
  }
  // A strip that scrolls brings its chosen tab or chip into sight (to the middle) when the page is
  // shown: a filter picked on another page (HOME's PAYMENTS TO REFUND) is never behind the edge.
  function showIn(strip, item) {
    if (strip.scrollWidth > strip.clientWidth) {
      const s = strip.getBoundingClientRect();
      const r = item.getBoundingClientRect();
      strip.scrollLeft += r.left + r.width / 2 - (s.left + s.width / 2);
    }
    paintStrip(strip);
  }
  function strips(box) {
    if (stripWatch) stripWatch.disconnect();
    for (const el of box.querySelectorAll('.seg, .chips')) {
      el.addEventListener('scroll', () => paintStrip(el), { passive: true });
      const on = el.querySelector('[aria-current="page"], [aria-current="true"], [aria-selected="true"]');
      if (on) showIn(el, on);
      if (stripWatch) stripWatch.observe(el);
      else paintStrip(el);
    }
  }

  // Shows the page of the address. soft: keep what is shown until the new answer is there (REFRESH,
  // after a change), at the same place on the page.
  async function route(soft) {
    if (!state.user) return;
    if (!F) frame();
    const { path, id, params } = parseHash();
    const r = Object.hasOwn(ROUTES, path) ? ROUTES[path] : ROUTES.home;
    closeSheets();
    const my = ++gen;
    const main = F.main;
    const y = window.scrollY;
    drawNav(r.nav);
    F.parent = r.parent || '#/home';
    F.back.hidden = !!r.tab;
    F.back.classList.toggle('bar-back-top', !r.parent);
    F.mark.hidden = !r.tab;
    setTitle(r.title);
    if (!soft) {
      main.replaceChildren(...skeleton(r.skel));
      main.setAttribute('aria-busy', 'true');
      window.scrollTo(0, 0);
    }
    F.progress.classList.add('on');
    F.refresh.disabled = true;
    F.refresh.classList.add('spin');
    const view = {
      soft,
      live: () => my === gen && F !== null && F.main === main,
      show(...kids) {
        if (!view.live()) return;
        const mark = soft ? markFocus(document.activeElement) : null;
        main.replaceChildren();
        put(main, kids);
        main.removeAttribute('aria-busy');
        strips(main);
        if (!typingIn(document.activeElement)) root.classList.remove('typing');
        if (soft) window.scrollTo(0, y);
        if (mark) focusBack(null, mark);
      },
      title(t, doc) {
        if (view.live()) setTitle(t, doc);
      },
    };
    try {
      await r.page(view, params, id);
    } catch (e) {
      if (view.live() && !isAuthEnd(e)) {
        if (soft) toast(loadErr(e, 'refresh the page'), 'bad');
        else view.show(problemBox(e));
      }
    }
    if (view.live()) {
      F.progress.classList.remove('on');
      F.refresh.disabled = false;
      F.refresh.classList.remove('spin');
      if (!soft) F.title.focus({ preventScroll: true });
    }
  }

  // ---------------------------------------------------------------- HOME
  const FEATURES = [
    ['buy', 'BUY COINS', 'Players can buy coin packs'],
    ['paid', 'PAID ROOMS', 'Rooms with an entry fee and a prize'],
    ['withdraw', 'WITHDRAWALS', 'Players can ask for their diamonds as rupees'],
    ['gift', 'GIFTS', 'Players can send coins to each other'],
    ['direct_strangers', 'DIRECT WITH STRANGERS', 'Godot versions only: a free match goes phone to phone with players who are not friends'],
  ];

  function stat(href, label, ico, value, sub, extra) {
    return h(href ? 'a.stat' : 'div.stat', { href }, h('div.stat-top', null, h('span.stat-label', { text: label }), ico ? icon(ico) : null), fit(h('div.stat-value', null, value)), sub ? h('div.stat-sub', { text: sub }) : null, extra || null);
  }

  // Something that needs the owner: warm (bad: red), a link to where it is done.
  function act(href, ico, label, value, sub, bad) {
    return h(
      'a.act',
      { href, cls: bad ? 'act-bad' : '' },
      h('span.act-ico', null, icon(ico)),
      h('div.act-text', null, h('div.act-label', { text: label }), h('div.act-value', { text: value }), h('div.act-sub', { text: sub })),
      icon('chev'),
    );
  }

  // PAID TODAY's line: how many orders; an older one that was closed by hand today is no money of today.
  function paidText(d) {
    const n = plural(d.orders_today.n, 'coin order', 'coin orders');
    const old = d.by_hand_today;
    return old && old.n ? `${n}. Not counted: ${plural(old.n, 'old one', 'old ones')} closed by hand (${rupees(old.inr)})` : n;
  }

  // The entry fees held now: in how many rooms, open (waiting for players) and running.
  function roomsText(r) {
    const n = r.open + r.running;
    return n ? `entry fees in ${plural(n, 'room', 'rooms')}: ${num(r.open)} open, ${num(r.running)} running` : 'no paid room is open or running';
  }

  // DOWNLOADS: the download site's counter (wa-dl; nothing about who downloads). Not there before
  // the database has its table (migration 0010).
  function downloadsSection(dl) {
    if (!dl) return null;
    const b = dl.builds[0];
    return h(
      'section.section',
      null,
      sectionHead('DOWNLOADS', h('span.meta', { text: 'The APK, from the download site' })),
      h(
        'div.grid.grid-3.grid-list',
        null,
        stat(null, 'TODAY', 'download', num(dl.today.done), `finished \u00b7 ${num(dl.today.started)} started`),
        stat(null, 'LAST 7 DAYS', 'calendar', num(dl.week.done), `finished \u00b7 ${num(dl.week.started)} started`),
        stat(null, 'NEWEST BUILD', 'tag', b ? (b.ver ? `v${b.ver}` : b.build) : '-', b ? `${plural(b.done, 'download', 'downloads')} since ${dateOf(b.first)}` : 'Not downloaded yet'),
      ),
    );
  }

  // BACKUP AND CRASHES: wa-backup's weekly copy of the money database (its own database) and the new
  // kinds of crash of the last 7 days (wa-diag's). Each says NOT SET UP while its database is not
  // connected to the panel (admin/wrangler.toml).
  const BACKUP_DB_MB = 500; // a D1 database's size limit (Free)

  function sizeText(b) {
    if (!(b > 0)) return '0 MB';
    if (b >= 1e6) return `${(b / 1e6).toFixed(1)} MB`;
    return `${Math.max(1, Math.round(b / 1e3))} KB`;
  }

  // the tables of a copy in the owner's words (any other: its own name)
  const COPY_WORDS = { accounts: 'PLAYERS', withdrawals: 'WITHDRAWALS', pay_orders: 'COIN ORDERS', ledger: 'THE COIN LOG', admin_log: 'THE AUDIT LOG' };
  const COPY_COINS = ['accounts', 'withdrawals', 'pay_orders']; // (without them a copy gives no coins back)
  const COPY_ROOMS = ['challenges', 'entries', 'match_paid', 'match_seats'];

  // the red lines over HOME: the newest run failed or was cut off, no good copy for more than 8 days,
  // the newest good copy does not hold everything (../../backup/README.txt SIZE)
  function backupBanners(bk) {
    if (!bk || bk.err) return [];
    const out = [];
    const red = (ico, title, ...texts) => out.push(h('div.banner.banner-bad', null, icon(ico), h('div.banner-body', null, h('b', { text: title }), texts.map((text) => h('p', { text })))));
    const n = bk.newest;
    const cut = n && n.state === 'started' && Date.now() - n.at > 3600000; // (an hour: a run takes seconds)
    if (cut || (n && (n.state === 'failed' || n.state === 'too_big'))) {
      red('alert', `BACKUP FAILED: ${cut ? 'THE RUN WAS CUT OFF' : n.error || n.state}`, `The copy of ${when(n.at)} (run ${n.run}). The next night tries again.`);
    }
    const l = bk.last;
    if (bk.late) {
      const title = l ? `BACKUP LATE: THE LAST GOOD COPY IS ${plural(Math.floor((Date.now() - l.at) / DAY_MS), 'DAY', 'DAYS')} OLD` : 'BACKUP LATE: NO GOOD COPY YET';
      red('clock', title, 'wa-backup copies the money database every Sunday, 2:53 AM India time.');
    }
    if (!l) return out;
    const nameOf = (t) => (COPY_ROOMS.includes(t) ? (l.only.includes(t) ? 'FINISHED ROOMS' : 'ROOMS') : COPY_WORDS[t] || t);
    if (l.skipped_size.length) {
      red(
        'alert',
        `BACKUP NOT WHOLE: ${[...new Set(l.skipped_size.map(nameOf))].join(', ')} LEFT OUT`,
        ...(l.skipped_size.some((t) => COPY_COINS.includes(t))
          ? ['They did not fit into the last copy, and without them it cannot give the COINS back.', 'The backup needs a higher limit now: backup/README.txt, SIZE.']
          : ['They did not fit into the last copy.', 'The players, their COINS, the withdrawals and the coin orders are in it.']),
      );
    }
    for (const [t, rows] of Object.entries(l.behind)) {
      red('clock', `BACKUP NOT WHOLE: ${plural(rows, 'ROW', 'ROWS')} OF ${nameOf(t)} TO GO`, 'Too many for one night. The next nights copy the rest.');
    }
    return out;
  }

  // THE WATCH (wa-watch; ../../watch/README.txt): each thing that is wrong now is a red line over HOME, in its own words;
  // while its database is not connected to the panel (admin/wrangler.toml) HOME says nothing of it
  function watchBanners(w) {
    if (!w || w.err) return [];
    const red = (ico, title, text) => h('div.banner.banner-bad', null, icon(ico), h('div.banner-body', null, h('b', { text: title }), h('p', { text })));
    if (w.asleep) return [red('clock', 'THE WATCH IS ASLEEP', `${w.at ? `It looked last at ${when(w.at)}.` : 'It has not looked yet.'} When something breaks now, nobody is told.`)];
    return w.red.map((r) => red('alert', r.what.replace(/\.$/, '').toUpperCase(), `Since ${when(r.since)}.`));
  }

  function watchSection(w) {
    if (!w) return null;
    const card = w.err ? ['-', 'Its database did not answer.'] : [w.asleep ? 'ASLEEP' : w.red.length ? `${num(w.red.length)} WRONG` : 'ALL IS WELL', w.at ? `Looked at ${when(w.at)}` : 'Not looked yet'];
    return h('section.section', null, sectionHead('THE WATCH'), h('div.grid.grid-2', null, stat(null, 'EVERY FIVE MINUTES', 'clock', ...card)));
  }

  function backupStat(bk) {
    if (!bk) return stat(null, 'LAST BACKUP', 'clock', 'NOT SET UP', 'The backup database is not connected yet.');
    if (bk.err) return stat(null, 'LAST BACKUP', 'clock', '-', 'The backup database did not answer.');
    const l = bk.last;
    const db = h('div.stat-sub', { text: `Backup database ${sizeText(bk.db_size)} of ${BACKUP_DB_MB} MB` });
    if (!l) return stat(null, 'LAST BACKUP', 'clock', 'NONE YET', 'No good copy yet.', db);
    return stat(null, 'LAST BACKUP', 'clock', dateOf(l.at), `${timeOf(l.at)}, ${plural(l.rows, 'row', 'rows')}: ${sizeText(l.bytes)} in ${num(l.took_ms)} ms`, db);
  }

  function crashStat(c) {
    if (!c) return stat(null, 'NEW CRASHES', 'alert', 'NOT SET UP', 'The crash database is not connected yet.');
    if (c.err) return stat(null, 'NEW CRASHES', 'alert', '-', 'The crash database did not answer.');
    return stat('#/crashes', 'NEW CRASHES', 'alert', num(c.new), 'kinds of crash, last 7 days');
  }

  async function pageHome(view) {
    const d = await api('GET', 'home');
    if (!view.live()) return;
    setCounts(d);
    const f = d.features || {};
    const banner = d.maintenance
      ? h(
          'div.banner.banner-bad',
          null,
          icon('power'),
          h(
            'div.banner-body',
            null,
            h('b', { text: 'MAINTENANCE: COINS AND NEW MATCHES CLOSED' }),
            h('p', { text: `Players see: ${d.maintenance}` }),
            h('div.btns', null, h('a.btn.btn-sm', { href: hrefOf('settings', { key: 'maintenance' }) }, icon('settings'), 'CHANGE IN SETTINGS')),
          ),
        )
      : null;
    const needs = [];
    if (d.withdrawals.n > 0) {
      needs.push(act('#/withdrawals', 'withdraw', 'WITHDRAWALS WAITING', rupees(d.withdrawals.coins), `${plural(d.withdrawals.n, 'request', 'requests')} to pay by UPI`));
    }
    if (d.support && d.support.n > 0) {
      needs.push(act('#/support', 'chat', 'SUPPORT TICKETS WAITING', num(d.support.n), `The first since ${when(d.support.since)}`));
    }
    if (d.orphans && d.orphans.n > 0) {
      needs.push(act(hrefOf('tx', { tab: 'orders', state: 'orphan' }), 'refund', 'PAYMENTS TO REFUND', rupees(d.orphans.inr), `${plural(d.orphans.n, 'payment', 'payments')} for deleted players: refund by UPI`));
    }
    if (d.packs_cheap) {
      needs.push(act(hrefOf('settings', { key: 'packs' }), 'withdraw', 'WITHDRAW IS OFF ON EVERY PHONE', 'COIN PACKS', 'A pack sells a coin for less than ₹1. Change it in SETTINGS.', true));
    }
    const limitHref = hrefOf('settings', { key: 'max_accounts' });
    if (d.accounts >= d.limit) {
      needs.push(act(limitHref, 'users', 'PLAYER LIMIT REACHED', `${num(d.accounts)} of ${num(d.limit)}`, 'New players are refused. Raise PLAYER LIMIT in SETTINGS.', true));
    } else if (d.accounts >= d.limit * 0.9) {
      needs.push(act(limitHref, 'users', 'PLAYER LIMIT ALMOST REACHED', `${num(d.accounts)} of ${num(d.limit)}`, `${plural(d.limit - d.accounts, 'place', 'places')} left for new players.`));
    }
    const needBox = needs.length
      ? h('div.grid.grid-acts', null, needs)
      : h('div.calm', null, h('span.act-ico', null, icon('check')), h('div', null, h('b', { text: 'NOTHING NEEDS YOU NOW' }), h('span', { text: `No withdrawals waiting, no payments to refund${d.support ? ', nobody waits in SUPPORT' : ''}.` })));
    const pct = d.limit > 0 ? Math.min(100, Math.round((d.accounts / d.limit) * 100)) : 100;
    const bar = h('i');
    bar.style.width = `${pct}%`;
    const meter = h('div.meter', { cls: pct >= 100 ? 'full' : pct >= 90 ? 'hot' : '', role: 'img', 'aria-label': `${pct}% of the player limit` }, bar);
    const give = button('GIVE A BONUS', 'gift', 'btn-primary', () => bonusSheet(() => route(true)));
    view.show(
      banner,
      ...watchBanners(d.watch),
      ...backupBanners(d.backup),
      h('section.section', null, sectionHead('NEEDS YOU', h('span.meta', { text: `As of ${timeOf(Date.now())}, India time` })), needBox),
      h(
        'section.section',
        null,
        sectionHead('AT A GLANCE'),
        h(
          'div.grid.grid-stats',
          null,
          stat('#/users', 'PLAYERS', 'users', [num(d.accounts), h('small', { text: `of ${num(d.limit)} max` })], `${num(d.blocked)}\u00a0blocked, ${num(d.moved)}\u00a0moved`, meter),
          stat('#/users', 'ONLINE NOW', 'phone', num(d.seen5m), `${num(d.seen24h)} in 24 hours`),
          stat(hrefOf('users', { sort: 'created' }), 'NEW TODAY', 'user', num(d.new_today), 'since midnight'),
          stat(hrefOf('tx', { tab: 'orders', state: 'paid' }), 'PAID TODAY', 'receipt', rupees(d.orders_today.inr), paidText(d)),
        ),
      ),
      h(
        'section.section',
        null,
        sectionHead('MONEY IN THE GAME'),
        h(
          'div.grid.grid-3.grid-list',
          null,
          stat(hrefOf('users', { sort: 'deposit' }), 'COINS', null, [icon('coin'), num(d.deposit)], 'in all DEPOSIT wallets'),
          stat(hrefOf('users', { sort: 'winning' }), 'DIAMONDS', null, [icon('gem'), num(d.winning)], `in all WINNING wallets: ${rupees(d.winning)} if withdrawn`),
          stat('#/rooms', 'IN ROOMS NOW', 'rooms', num(d.escrow), roomsText(d.rooms)),
        ),
      ),
      downloadsSection(d.downloads),
      watchSection(d.watch),
      h('section.section', null, sectionHead('BACKUP AND CRASHES'), h('div.grid.grid-2', null, backupStat(d.backup), crashStat(d.crashes))),
      // (a box, not a section: its two cards are the sections, each with its heading)
      h(
        'div.section',
        null,
        h(
          'div.grid.grid-2',
          null,
          h(
            'section.card',
            null,
            h('div.card-head', null, h('h2.card-title', { text: 'GAME STATUS' }), d.maintenance ? badge('MAINTENANCE', 'bad') : badge('OPEN', 'good')),
            h(
              'div.card-body',
              null,
              kv([['NOTICE', d.notice ? d.notice : h('span.dim', { text: 'No notice' })]]),
              h('div.pills', null, [...FEATURES.map(([k, t]) => [t, f[k] !== false]), ['NEW ONLINE MATCHES', d.match_open !== false]].map(([t, on]) => pill(t, { off: !on, ico: on ? 'check' : 'x', sr: on ? ' on' : ' off' }))),
              h('div.btns', null, h('a.btn.btn-sm', { href: hrefOf('settings', { key: 'features' }) }, icon('settings'), 'CHANGE IN SETTINGS')),
            ),
          ),
          h(
            'section.card',
            null,
            h('div.card-head', null, icon('gift'), h('h2.card-title', { text: 'BONUS TO ALL' })),
            h('div.card-body', null, h('p.help', { text: 'Give COINS to every player at once.' }), h('div.btns', null, give)),
          ),
        ),
      ),
    );
  }

  // BONUS TO ALL: amount, reason; REVIEW asks the server how many players get it and the total; YES
  // gives it (the server pays only if the number of players is still the one shown). COINS
  // (DEPOSIT) only: DIAMONDS come only from prizes (money v3 B5; the server refuses them too).
  function bonusSheet(after) {
    const amount = numInput({ maxLength: 5, placeholder: 'e.g. 10', enterKeyHint: 'next' });
    const fAmount = field('COINS FOR EACH PLAYER', amount, { hint: 'A whole number from 1 to 10,000. COINS only: DIAMONDS come only from prizes.' });
    const wallet = { value: 'deposit' };
    const reason = textInput({ maxLength: 80, placeholder: 'e.g. Welcome bonus', enterKeyHint: 'done' });
    const fReason = field('REASON (PLAYERS READ IT)', reason, { hint: 'Players see “Bonus: <reason>” in their coin history.' });
    const once = h('input', { type: 'checkbox', checked: true });
    const onceBox = h('label.check', null, once, h('span', null, 'Only players who never got a bonus with this reason', h('small', { text: 'For “Welcome bonus”, the one from joining counts too.' })));
    const words = (w) => (w === 'winning' ? 'DIAMONDS' : 'COINS');
    const review = (p, count, total) => [
      h(
        'div.receipt',
        null,
        h('div.receipt-big', null, icon(p.wallet === 'winning' ? 'gem' : 'coin'), `+${num(p.amount)}`, h('small', { text: `${words(p.wallet)} for each player` })),
        h(
          'dl',
          null,
          h('dt', { text: 'PLAYERS' }),
          h('dd', null, h('b', { text: num(count) })),
          h('dt', { text: 'IN ALL' }),
          h('dd', { text: `${num(total)} ${words(p.wallet)}` }),
          h('dt', { text: 'REASON' }),
          h('dd', { text: p.reason }),
          h('dt', { text: 'WHO' }),
          h('dd', { text: p.once ? 'Only players who never got it' : 'Every player, even if they got it before' }),
        ),
      ),
      h('p.help', { text: 'Blocked and moved accounts get nothing.' }),
    ];
    // what YES sends, and the review before it. same: the same bonus given before (sameBefore), or null
    const asked = (p, count, total, same) => {
      const { expect, ...sig } = p;
      return {
        payload: p,
        same,
        sig: JSON.stringify(sig),
        review: [...review(p, count, total), same ? sameNote(same, 'bonus was given', 'gives it') : null].filter(Boolean),
        yes: same ? 'YES, GIVE IT ONCE MORE' : 'YES, GIVE IT',
      };
    };
    changeSheet({
      title: 'BONUS TO ALL',
      key: 'bonus',
      fields: [fAmount, fReason, onceBox],
      submit: 'REVIEW',
      focus: amount,
      async check() {
        const a = intOf(amount.value, 1, 10000);
        if (a === null) throw new Problem(rangeErr(amount.value, 1, 10000), fAmount);
        const r = reason.value.trim();
        if (!r) throw new Problem('Write the reason: the players read it.', fReason);
        const ask = { amount: a, wallet: wallet.value, reason: r, once: once.checked };
        const p = await api('GET', 'bonus/preview', { amount: a, wallet: ask.wallet, reason: r, once: ask.once ? 1 : 0 });
        if (p.count < 1) throw new Problem('No player would get it: they all got this bonus already.');
        // (the panel's daily limit of added COINS, admin/src/mint.js: null when there is none)
        if (p.mint_left !== null && p.mint_left !== undefined && p.total > p.mint_left) {
          throw new Problem(`Over the daily limit of added COINS: ${num(p.mint_left)} left in these 24 hours.`);
        }
        // (with ONLY PLAYERS WHO NEVER GOT IT, a bonus of the same reason is no second one)
        const same = await sameBefore('bonus_all', '', (l) => l.detail.amount === a && l.detail.wallet === ask.wallet && !(ask.once && l.reason.toLowerCase() === r.toLowerCase()));
        return asked({ ...ask, expect: p.count, seen: same ? same.n : 0 }, p.count, p.total, same);
      },
      run: (p, op) => api('POST', 'bonus', { ...p, op }),
      again(e, c) {
        const same = twiceIn(e);
        if (same) {
          Object.assign(c, asked({ ...c.payload, seen: same.n }, c.payload.expect, c.payload.expect * c.payload.amount, same));
          return { review: c.review, note: '' };
        }
        if (!(e instanceof ApiError) || e.status !== 409 || e.body.err !== 'count' || !(e.body.count > 0)) return null;
        Object.assign(c, asked({ ...c.payload, expect: e.body.count }, e.body.count, e.body.total, c.same));
        return { review: c.review, note: `Now ${plural(e.body.count, 'player', 'players')} would get it. Check, then press YES again.` };
      },
      fieldOf: { amount: fAmount, reason: fReason },
      done(r, p) {
        after();
        return r.again ? 'Given already: nothing more was paid.' : `Bonus given: ${num(p.amount)} ${words(p.wallet)} each to ${plural(r.count, 'player', 'players')}.`;
      },
    });
  }

  // ---------------------------------------------------------------- WITHDRAWALS
  const WD_TABS = [
    ['requested', 'WAITING'],
    ['paid', 'PAID'],
    ['rejected', 'REJECTED'],
    ['all', 'ALL'],
  ];

  async function pageWithdrawals(view, params) {
    const st = WD_TABS.some(([k]) => k === params.get('state')) ? params.get('state') : 'requested';
    const first = await api('GET', 'withdrawals', { state: st });
    if (!view.live()) return;
    const c = first.counts;
    setWaiting(c.requested.n);
    const counts = {};
    const seg = h(
      'nav.seg',
      { 'aria-label': 'Withdrawals by state' },
      WD_TABS.map(([k, label]) => {
        // (on a phone only WAITING's count: the four states fit its width; the others only grow)
        const n = k === 'all' ? null : h('span.seg-n', { cls: k === 'requested' ? (c.requested.n ? 'warm' : '') : 'wide-only', text: num(c[k].n) });
        if (n) counts[k] = n;
        return h('a.seg-a', { href: hrefOf('withdrawals', { state: k === 'requested' ? '' : k }), cls: k === st ? 'on' : '', 'aria-current': k === st ? 'page' : null }, label, n);
      }),
    );
    const lede =
      st === 'requested'
        ? c.requested.n
          ? h(
              'p.lede',
              null,
              h('b', { text: rupees(c.requested.coins) }),
              ` to pay for ${plural(c.requested.n, 'request', 'requests')}, oldest first. `,
              first.list.some((w) => w.auto_return === 1) ? 'Press I AM PAYING THIS NOW, pay it by UPI, then press PAID.' : 'Pay each by UPI, then press PAID.',
            )
          : null
        : h('p.lede', { text: st === 'all' ? 'Every request, newest first.' : 'Newest first.' });
    const ctx = { counts, c };
    const [list, more] = pager({
      first,
      more: (after) => api('GET', 'withdrawals', { state: st, after }),
      row: (w) => wdRow(w, ctx),
      empty:
        st === 'requested'
          ? emptyBox('check', 'NOTHING IS WAITING', 'New requests show up here.')
          : emptyBox('withdraw', { paid: 'NONE PAID YET', rejected: 'NONE REJECTED', all: 'NO WITHDRAWALS YET' }[st], st === 'all' ? 'Players ask with WITHDRAW in the game.' : ''),
    });
    view.show(seg, lede, list, more);
  }

  // A review mark of a withdrawal request in words (admin/src/collusion.js: a sign that it is worth a
  // look before it is paid; nothing is held back).
  function markText(m, w) {
    if (m === 'same_loser' && w.loser) return `${w.loser.name} lost to them ${plural(w.loser.n, 'time', 'times')} in ${GIFTS_SEEN_D} days`;
    if (m === 'gift_loser') return `Got ${num(w.gifts_losers)} coins as gifts from players who lost to them`;
    if (m === 'free_coins') return `${Math.round((w.won_free * 100) / Math.max(1, w.won))}% of their wins came from players who never bought coins`;
    if (m === 'no_show') return `${plural(w.no_shows, 'win', 'wins')} in ${GIFTS_SEEN_D} days with nobody of the other side in the match`;
    if (m === 'new_upi') return 'A new UPI ID: not the one of their first withdrawal';
    return m;
  }

  // How a request that was not paid in the end, so its DIAMONDS went back, reads (the server's
  // result, admin/src/withdrawals.js resultOf). One that came back by itself, or that its player
  // took back, was never rejected by anyone.
  const WD_BACK = {
    rejected: ['REJECTED', 'bad'],
    returned: ['NOT PAID IN TIME', ''],
    cancelled: ['CANCELLED', ''],
    bounced: ['BOUNCED', 'warm'],
  };
  const wdBack = (w) => (Object.hasOwn(WD_BACK, w.result) ? w.result : 'rejected');

  // An answered request's lines: who ended it and when, and what the player reads.
  function wdDone(w) {
    const end = w.state === 'paid' ? 'paid' : wdBack(w);
    const word = h('b', { text: end === 'paid' ? 'PAID' : WD_BACK[end][0] });
    const by = (name, at) => ` by ${name || '-'}${at ? `, ${when(at)}` : ''}`;
    const at = w.done_at ? `, ${when(w.done_at)}` : '';
    if (end === 'returned') return h('div.wd-done', null, word, `${at}: the DIAMONDS went back to the player by themselves.`);
    if (end === 'cancelled') return h('div.wd-done', null, word, ` by the player${at}: the DIAMONDS went back.`);
    if (end === 'bounced') {
      return h('div.wd-done', null, word, `${by(w.bounced_by, w.bounced_at)}: the bank sent the money back, the DIAMONDS went back.`, h('div', { text: `Paid${by(w.by, w.done_at)}` }));
    }
    return h('div.wd-done', null, word, by(w.by, w.done_at), w.note ? h('div', null, `${end === 'paid' ? 'Note' : 'Reason'}: `, w.note) : null);
  }

  // One request: the rupees to pay, the player, the UPI id to pay to, PAID / REJECT (or the answer).
  // ctx: the page's counts, kept right after an answer (null on a player's page).
  function wdRow(w, ctx) {
    const el = h('div.wd');
    const draw = () => {
      const waiting = w.state === 'requested';
      el.classList.toggle('answered', !waiting);
      const age = Date.now() - w.created;
      const tag = waiting
        ? h('span.badge', { cls: age > DAY_MS ? 'b-bad' : 'b-warm', title: 'Waiting for' }, icon('clock', 'ico-sm'), lasted(age))
        : w.state === 'paid'
          ? badge('PAID', 'good')
          : badge(...WD_BACK[wdBack(w)]);
      // (what the player spent on coins, which BUY BEFORE WITHDRAW asks for; null: the account is gone)
      const bought = w.bought_inr === null || w.bought_inr === undefined ? null : Number(w.bought_inr) > 0 ? `Spent ${rupees(w.bought_inr)} on coins` : 'Never bought coins';
      const person = h(
        'div.who',
        null,
        avatar(w.pid, w.name),
        h(
          'div',
          null,
          h('div.name', null, who(w.pid, w.name)),
          h('div.meta', null, `Asked ${when(w.created)}`, bought ? ` · ${bought}` : null, w.player && w.player !== 'open' ? [' ', stateBadge(w.player)] : null),
          // (its player's last GIFTS_SEEN_D days on this account, GET withdrawals: none on a player's page)
          w.gifts_in > 0 ? h('div.meta', { text: `Got ${num(w.gifts_in)} coins as gifts from ${plural(w.gifts_from, 'player', 'players')} in ${GIFTS_SEEN_D} days` }) : null,
          w.won > 0
            ? h('div.meta', null, `Won ${num(w.won)} coins in ${GIFTS_SEEN_D} days. `, `In those rooms, players who never bought coins paid ${num(w.won_free)} coins.`)
            : null,
          // (its review marks, GET withdrawals: things to look at before paying; they hold nothing back)
          w.marks && w.marks.length ? h('div.meta', null, badge('CHECK', 'warm'), ' ', w.marks.map((m) => markText(m, w)).join(' · ')) : null,
          // (its ban that holds now, else that it had one for fair play: it informs too)
          w.ban
            ? h('div.meta', null, badge('BANNED', 'bad'), ' ', h('a.ref', { href: reportHref(w.pid), text: `${reasonText(w.ban.reason)}, ${endText(w.ban.until)}` }))
            : w.ban_before
              ? h('div.meta', null, badge('CHECK', 'warm'), ' ', h('a.ref', { href: reportHref(w.pid), text: 'Had a ban for fair play before' }))
              : null,
        ),
      );
      let end;
      if (waiting) {
        // (a claim holds for CLAIM_HOLDS_MS: until then only the admin who made it answers the request)
        const held = w.claimed_at > 0 && Date.now() - w.claimed_at < CLAIM_HOLDS_MS;
        const mine = held && w.claimed_by === state.user;
        const auto = w.auto_return === 1; // (it comes back by itself, and its player may cancel it: claimed before it is paid)
        const reject = button('REJECT', 'x', 'btn-soft-bad', () => answerSheet(w, 'rejected', update));
        const claim = (cls) => button('I AM PAYING THIS NOW', 'clock', cls, () => claimSheet(w, update));
        end = h(
          'div.stack',
          null,
          held
            ? h(
                'div.wd-done',
                null,
                h('b', { text: mine ? 'You are paying this' : `${w.claimed_by} is paying this` }),
                ` (since ${when(w.claimed_at)})${mine ? ': pay it, then press PAID.' : ': leave it to them.'}`,
              )
            : null,
          auto && w.until ? h('div.wd-done', { text: `Not paid by ${when(w.until)}: the DIAMONDS go back by themselves.` }) : null,
          held && !mine
            ? null
            : auto && !mine
              ? h('div.btns', null, reject, claim('btn-primary'))
              : h('div.wd-acts', null, reject, button('PAID', 'check', 'btn-primary', () => answerSheet(w, 'paid', update)), mine ? null : claim('btn-ghost btn-sm wd-claim')),
        );
      } else {
        end = h('div.stack', null, wdDone(w), w.state === 'paid' ? h('div.btns', null, button('BOUNCED', 'refund', 'btn-sm', () => bouncedSheet(w, update))) : null);
      }
      el.replaceChildren(
        h('div.wd-top', null, h('div.wd-amount', null, rupees(w.amount), h('small', { text: `${num(w.amount)} DIAMONDS` })), tag),
        person,
        h('div', null, h('div.lbl', { text: w.state === 'requested' ? 'PAY TO UPI ID' : 'UPI ID' }), upiBox(w)),
        end,
      );
    };
    // after a change (this panel's, or another admin's found by a refusal): the row as it is now
    const update = (now) => {
      const was = w.state;
      Object.assign(w, now);
      draw();
      if (was === w.state) return; // (a claim: it still waits)
      if (was === 'requested') setWaiting((state.waiting || 1) - 1);
      if (!ctx) {
        route(true); // (a player's page: the DIAMONDS and the history of it moved too)
        return;
      }
      for (const [st, by] of [[was, -1], [w.state, 1]]) {
        if (!ctx.c[st] || !ctx.counts[st]) continue;
        ctx.c[st].n = Math.max(0, ctx.c[st].n + by);
        ctx.counts[st].textContent = num(ctx.c[st].n);
      }
      ctx.counts.requested.classList.toggle('warm', ctx.c.requested.n > 0);
    };
    draw();
    return el;
  }

  // Where to pay a request. The server says it only to who is paying it, when the request can still
  // come back by itself or be cancelled (admin/src/db.js UPI_SHOWN).
  const upiBox = (w) => (w.upi === null || w.upi === undefined ? h('p.help', { text: 'It shows once you press I AM PAYING THIS NOW.' }) : copyBox(w.upi, 'the UPI id'));

  const wdName = (w) => (w.name === null ? `deleted player ${short(w.pid)}` : w.name || '(no name)');

  // A request at the top of its sheets: the rupees (small: what about them), where to, the player.
  function wdReceipt(w, small, more) {
    return h(
      'div.receipt',
      null,
      h('div.receipt-big', null, rupees(w.amount), h('small', { text: small })),
      h('div.receipt-upi', null, h('span.lbl', { text: 'TO UPI ID' }), upiBox(w)),
      h('dl', null, h('dt', { text: 'PLAYER' }), h('dd', { text: wdName(w) }), h('dt', { text: 'ASKED' }), h('dd', { text: `${when(w.created)} (${ago(w.created)})` }), more || null),
    );
  }

  // A refusal that says the request is not what this page shows any more: answered, returned,
  // cancelled, or another admin is paying it. The row shows it as it is now; the message is the
  // server's (it says "Do not pay it" where that matters).
  function wdConflict(e, sheet, update) {
    if (!(e instanceof ApiError) || e.status !== 409 || (e.body.err !== 'state' && e.body.err !== 'claimed')) return false;
    const b = e.body;
    sheet.close(true);
    if (b.err === 'state') update({ state: b.state, by: b.by, result: b.result, note: '', done_at: b.done_at, bounced_at: b.bounced_at, bounced_by: b.bounced_by });
    else if (b.by === state.user) route(true); // (claimed by this admin in another tab: read it again, with its UPI id)
    else update({ claimed_at: b.at, claimed_by: b.by, until: b.until });
    toast(errText(e), 'bad');
    return true;
  }

  function answerSheet(w, action, update) {
    const paid = action === 'paid';
    const note = textInput({ maxLength: 120, enterKeyHint: 'done', placeholder: paid ? 'e.g. the UTR of your payment' : '' });
    const fNote = field(paid ? 'NOTE (THE PLAYER READS IT)' : 'REASON (THE PLAYER READS IT)', note, { opt: paid ? 'OPTIONAL' : null });
    changeSheet({
      title: paid ? 'MARK AS PAID' : 'REJECT THIS REQUEST',
      danger: !paid,
      oneStep: true,
      key: `wd:${w.wid}`,
      top: [
        wdReceipt(w, paid ? 'paid by you' : 'not paid'),
        paid
          ? h('div.msg.msg-info', null, icon('info'), h('span', { text: 'Press YES only after you have sent the money.' }))
          : h('div.msg.msg-info', null, icon('info'), h('span', { text: `The ${num(w.amount)} DIAMONDS go back to the player, with your reason.` })),
      ],
      fields: [fNote],
      submit: paid ? 'YES, I PAID IT' : 'YES, REJECT',
      focus: paid ? null : note,
      check() {
        const n = note.value.trim();
        if (!paid && !n) throw new Problem('Write the reason: the player reads it.', fNote);
        return { payload: { wid: w.wid, action, note: n }, sig: `${action}|${n}` };
      },
      run: (p, op) => api('POST', 'withdrawals/answer', { ...p, op }),
      fieldOf: { note: fNote, reason: fNote },
      conflict: (e, s) => wdConflict(e, s, update),
      done(r, p) {
        update({ state: r.state, result: r.state, by: state.user, note: p.note, done_at: Date.now() });
        if (r.again) return 'Answered already: nothing more changed.';
        if (r.state === 'paid') return `Marked as paid: ${rupees(w.amount)} to ${w.upi}.`;
        return `Rejected: ${num(w.amount)} DIAMONDS went back to ${wdName(w)}${movedText(r, w)}.`;
      },
    });
  }
  const movedText = (r, w) => (r.back_to && r.back_to !== w.pid ? ' (their new account)' : '');

  // I AM PAYING THIS NOW (withdrawals/claim), pressed before paying: for a day only this admin can
  // answer the request, its player cannot cancel it and it does not come back by itself.
  function claimSheet(w, update) {
    changeSheet({
      title: 'I AM PAYING THIS NOW',
      oneStep: true,
      key: `claim:${w.wid}`,
      top: [
        wdReceipt(w, 'to pay now'),
        h('div.msg.msg-info', null, icon('info'), h('span', { text: 'Press YES before you pay. Then pay it by UPI, and press PAID.' })),
        h('ul.note-list', null, h('li', { text: 'For 24 hours only you can answer this request, and the player cannot cancel it.' })),
      ],
      submit: 'YES, I AM PAYING IT',
      check: () => ({ payload: { wid: w.wid }, sig: 'claim' }),
      run: (p, op) => api('POST', 'withdrawals/claim', { ...p, op }),
      conflict: (e, s) => wdConflict(e, s, update),
      done(r) {
        update({ state: r.state, claimed_at: r.claimed_at, claimed_by: r.claimed_by, until: r.until, upi: r.upi ?? w.upi });
        return `Now pay ${rupees(w.amount)}${w.upi ? ` to ${w.upi}` : ''}, then press PAID.`;
      },
    });
  }

  // BOUNCED (withdrawals/bounced): the bank sent a paid payout back, so its DIAMONDS go back.
  function bouncedSheet(w, update) {
    const note = textInput({ maxLength: 120, enterKeyHint: 'done', placeholder: 'e.g. what the bank said' });
    const fNote = field('NOTE', note, { opt: 'OPTIONAL', hint: 'Kept in the audit log.' });
    changeSheet({
      title: 'THE BANK SENT IT BACK',
      oneStep: true,
      key: `bounced:${w.wid}`,
      top: [
        wdReceipt(w, 'sent back to you', [h('dt', { text: 'PAID' }), h('dd', { text: `by ${w.by || '-'}${w.done_at ? `, ${when(w.done_at)}` : ''}` })]),
        h('div.msg.msg-info', null, icon('info'), h('span', { text: 'Press YES only when the bank has sent this payment back to you.' })),
        h('ul.note-list', null, h('li', { text: `The ${num(w.amount)} DIAMONDS go back to the player, who can ask again.` })),
      ],
      fields: [fNote],
      submit: 'YES, IT CAME BACK',
      check() {
        const n = note.value.trim();
        return { payload: { wid: w.wid, note: n }, sig: n };
      },
      run: (p, op) => api('POST', 'withdrawals/bounced', { ...p, op }),
      fieldOf: { note: fNote },
      conflict: (e, s) => wdConflict(e, s, update),
      done(r) {
        update({ state: r.state, result: 'bounced', bounced_at: Date.now(), bounced_by: state.user });
        if (r.again) return 'Done already: nothing more changed.';
        return `${num(w.amount)} DIAMONDS went back to ${wdName(w)}${movedText(r, w)}.`;
      },
    });
  }

  // ---------------------------------------------------------------- PLAYERS
  const SORTS = [
    ['seen', 'LAST SEEN'],
    ['deposit', 'MOST COINS'],
    ['winning', 'MOST DIAMONDS'],
    ['created', 'NEWEST'],
  ];

  // The search box of a list (Enter searches; X empties it). label: what a screen reader says;
  // hint: the short placeholder that fits a phone.
  function searchForm(value, label, hint, submit) {
    const input = h('input.input', { type: 'search', value, maxLength: 40, placeholder: hint, 'aria-label': label, autocomplete: 'off', spellcheck: false, enterKeyHint: 'search' });
    const x = h('button.icon-btn', { type: 'button', title: 'Clear the search', 'aria-label': 'Clear the search', hidden: !value }, icon('x'));
    input.addEventListener('input', () => {
      x.hidden = !input.value;
    });
    x.addEventListener('click', () => {
      input.value = '';
      x.hidden = true;
      if (value) submit('');
      else input.focus();
    });
    const form = h('form.search', { role: 'search', noValidate: true }, icon('search'), input, x);
    form.addEventListener('submit', (ev) => {
      ev.preventDefault();
      input.blur();
      submit(input.value.trim());
    });
    return form;
  }

  async function pageUsers(view, params) {
    const q = (params.get('q') || '').trim().slice(0, 40);
    const sort = SORTS.some(([k]) => k === params.get('sort')) ? params.get('sort') : 'seen';
    const first = await api('GET', 'users', { q, sort });
    if (!view.live()) return;
    const sortQ = sort === 'seen' ? '' : sort;
    const head = h('div.rows-head.uhead', { 'aria-hidden': 'true' }, ['PLAYER', 'COINS', 'DIAMONDS', 'LAST SEEN', 'GAME', 'STATE'].map((t, i) => h('span', { cls: i === 1 || i === 2 ? 'cell-r' : '', text: t })));
    const [list, more] = pager({
      first,
      more: (after) => api('GET', 'users', { q, sort, after }),
      row: userRow,
      head,
      empty: q ? emptyBox('search', 'NO PLAYER FOUND', 'Try part of the name, or the start of the id.') : emptyBox('users', 'NO PLAYERS YET', ''),
    });
    view.show(
      h('div.toolbar', null, searchForm(q, 'Search players: a name or the start of an id', 'Name or id', (t) => go(hrefOf('users', { q: t, sort: sortQ })))),
      h(
        'nav.chips',
        { 'aria-label': 'Order' },
        SORTS.map(([k, label]) => h('a.chip', { href: hrefOf('users', { q, sort: k === 'seen' ? '' : k }), cls: k === sort ? 'on' : '', 'aria-current': k === sort ? 'true' : null, text: label })),
      ),
      h('p.lede', null, h('b', { text: plural(first.count, 'player', 'players') }), q ? ` found for “${q}”.` : ' in all.'),
      list,
      more,
    );
  }

  function userRow(u) {
    return h(
      'a.row.urow',
      { href: userHref(u.id) },
      h(
        'div.who',
        null,
        avatar(u.id, u.name),
        h(
          'div',
          null,
          h('div.name.one', { text: u.name || '(no name)' }),
          h('div.meta.u-sub', null, h('span.mono', { text: short(u.id) }), h('span.dotsep', { text: ago(u.seen) }), u.state !== 'open' ? [' ', stateBadge(u.state)] : null),
        ),
      ),
      h('span.u-coins', null, money(u.deposit, 'deposit')),
      h('span.u-gems', null, money(u.winning, 'winning')),
      h('span.u-seen.meta', { text: ago(u.seen) }),
      h('span.u-ver.meta', { text: verText(u.ver) }),
      h('span.u-state', null, u.state !== 'open' ? stateBadge(u.state) : null),
    );
  }

  // ---------------------------------------------------------------- one player
  let lastTab = { id: '', key: '' };
  // the player page's DETAILS: open or folded as the owner left it (null: by the screen's width)
  let detailsOpen = null;

  // Tabs (arrow keys move between them); items: [{key, text, n, build()}], built when first shown.
  function tabsBox(label, items, startKey, onPick) {
    const bar = h('div.seg', { role: 'tablist', 'aria-label': label });
    const tabs = [];
    const panels = [];
    const built = [];
    const pick = (i, focus) => {
      tabs.forEach((b, j) => {
        const on = i === j;
        b.classList.toggle('on', on);
        b.setAttribute('aria-selected', on ? 'true' : 'false');
        b.tabIndex = on ? 0 : -1;
        panels[j].hidden = !on;
      });
      if (!built[i]) {
        put(panels[i], [items[i].build()]);
        built[i] = true;
      }
      if (focus) tabs[i].focus();
      showIn(bar, tabs[i]);
      if (onPick) onPick(items[i].key);
    };
    items.forEach((it, i) => {
      const tid = uid('tab');
      const pid = uid('panel');
      const b = h(
        'button.seg-a',
        { type: 'button', role: 'tab', id: tid, 'aria-controls': pid, 'aria-selected': 'false', tabIndex: -1 },
        it.text,
        it.n !== undefined && it.n !== null ? h('span.seg-n', { text: it.n }) : null,
      );
      b.addEventListener('click', () => pick(i));
      tabs.push(b);
      panels.push(h('div.tab-panel', { role: 'tabpanel', id: pid, 'aria-labelledby': tid, hidden: true, tabIndex: 0 }));
    });
    bar.addEventListener('keydown', (ev) => {
      const i = tabs.indexOf(document.activeElement);
      if (i < 0) return;
      const j = { ArrowRight: (i + 1) % tabs.length, ArrowLeft: (i - 1 + tabs.length) % tabs.length, Home: 0, End: tabs.length - 1 }[ev.key];
      if (j === undefined) return;
      ev.preventDefault();
      pick(j, true);
    });
    put(bar, tabs);
    pick(Math.max(0, items.findIndex((x) => x.key === startKey)));
    return h('div', null, bar, panels);
  }

  // Why a blocked player has no DELETE, and what to do instead (src/users.js says the same when it
  // refuses one): the deleted phone's next hello makes it a new player, with the welcome bonus, so
  // only the block keeps a player out; UNBLOCK, then DELETE, is for a phone that may start fresh.
  const NO_DELETE_BLOCKED = ['No DELETE while blocked: the phone would come back at once as a new player, with the welcome bonus.', 'To keep the player out, keep the block. To let the phone start fresh: UNBLOCK, then DELETE.'];

  async function pageUser(view, params, id) {
    if (!ID_RE.test(id)) throw new ApiError(400, { msg: 'That is not a player id (32 characters 0-9 a-f).' });
    const [d, gifts] = await Promise.all([api('GET', 'user', { id }), api('GET', 'gifts', { pid: id })]);
    if (!view.live()) return;
    const a = d.account;
    const name = a ? a.name || '(no name)' : d.deleted && d.deleted.name ? d.deleted.name : `deleted player ${short(id)}`;
    view.title('PLAYER', name);
    const reload = () => route(true);
    const banners = [];
    if (!a) {
      banners.push(
        h(
          'div.banner.banner-bad',
          null,
          icon('trash'),
          h(
            'div.banner-body',
            null,
            h('b', { text: 'DELETED' }),
            h('p', { text: d.deleted ? `Deleted ${when(d.deleted.at)} by ${d.deleted.by}. Reason: ${d.deleted.reason || '-'}` : 'This account is not there any more.' }),
            h('p', { text: 'Its history stays on this page.' }),
          ),
        ),
      );
    } else if (a.state === 'blocked') {
      banners.push(
        h(
          'div.banner.banner-bad',
          null,
          icon('block'),
          h(
            'div.banner-body',
            null,
            h('b', { text: 'BLOCKED' }),
            d.block ? h('p', { text: `Blocked ${when(d.block.at)} by ${d.block.by}. Reason: ${d.block.reason || '-'}` }) : null,
            h('p', { text: 'Coin actions refused at once; online play and chat within an hour. Their COINS and DIAMONDS stay.' }),
            h('div.btns', null, button('UNBLOCK', 'unlock', 'btn-sm', () => unblockSheet(a, reload))),
          ),
        ),
      );
    } else if (a.state === 'moved') {
      banners.push(
        h(
          'div.banner.banner-info',
          null,
          icon('phone'),
          h(
            'div.banner-body',
            null,
            h('b', { text: 'MOVED TO A NEW PHONE' }),
            h('p', { text: `Moved with the recovery code, ${when(a.closed_at)}. Their COINS and DIAMONDS are on the new account now.` }),
            h('div.btns', null, h('a.btn.btn-sm', { href: userHref(a.moved_to) }, icon('user'), 'OPEN THE NEW ACCOUNT')),
          ),
        ),
      );
    }

    const hero = h(
      'section.card.hero',
      null,
      avatar(id, a ? a.name : name, true),
      h(
        'div.hero-text',
        null,
        h('h2.hero-name', { text: name }),
        h('div.hero-badges', null, stateBadge(a ? a.state : 'deleted'), a && a.active ? badge('IN A ROOM', 'warm') : null, giftBadges(d.gift)),
        a ? h('p.meta', null, `Game ${verText(a.ver)}`, h('span.dotsep', { text: `seen ${ago(a.seen)}` })) : null,
        copyBox(id, 'the player id'),
      ),
    );
    const main = [hero];
    if (a) {
      main.push(
        h(
          'div.wallets',
          null,
          h('div.wallet', null, h('div.wallet-label', null, icon('coin'), 'COINS', badge('DEPOSIT')), fit(h('div.wallet-value', { text: num(a.deposit) })), h('small', { text: 'for entry fees' })),
          h('div.wallet', null, h('div.wallet-label', null, icon('gem'), 'DIAMONDS', badge('WINNING')), fit(h('div.wallet-value', { text: num(a.winning) })), h('small', { text: `${rupees(a.winning)} if withdrawn` })),
        ),
      );
      const acts = [];
      if (a.state !== 'moved') {
        acts.push(button('ADD', 'plus', '', () => coinsSheet(a, 'add', reload)), button('MINUS', 'minus', '', () => coinsSheet(a, 'minus', reload)));
      }
      if (a.state === 'open') acts.push(button('BLOCK', 'block', 'btn-soft-bad', () => blockSheet(a, reload)));
      if (a.state === 'blocked') acts.push(button('UNBLOCK', 'unlock', '', () => unblockSheet(a, reload)));
      // never DELETE a blocked player: its phone would be back at once as a new player
      if (a.state !== 'blocked') acts.push(button('DELETE', 'trash', 'btn-soft-bad', () => deleteSheet(a, reload)));
      // (an account RESTORE COINS closed: the switches are on the account it moved to)
      if (a.state !== 'moved' && d.gift) acts.push(button('GIFT SWITCHES', 'gift', '', () => giftSwitchesSheet(a, d.gift, reload)));
      main.push(h('div.acts', null, acts));
      if (a.state === 'blocked') main.push(h('p.help', { text: NO_DELETE_BLOCKED.join(' ') }));
      // DETAILS folds away on a phone (the history tabs come first there); open on a wide screen
      const det = h(
        'details.card.fold',
        null,
        h('summary.fold-head', null, h('h2.card-title', { text: 'DETAILS' }), h('span.fold-sum', { text: `Joined ${dateOf(a.created)} · game ${verText(a.ver)}` }), icon('chev', 'fold-chev')),
        h(
          'div.card-body',
          null,
          kv([
            ['JOINED', when(a.created)],
            ['LAST SEEN', `${when(a.seen)} (${ago(a.seen)})`],
            ['GAME', verText(a.ver)],
            ['COINS BOUGHT (THIS ACCOUNT)', d.gift ? num(d.gift.bought) : null],
            ['SPENT ON COINS', a.bought_inr === null || a.bought_inr === undefined ? '-' : rupees(a.bought_inr)],
            ['RECOVERY CODE', a.has_code ? 'Set' : 'Not set'],
            ['CLOUD SAVE', a.restore_at ? when(a.restore_at) : 'None'],
            ['IN A ROOM NOW', a.active ? h('a.mono.ref', { href: hrefOf('tx', { ref: a.active }), text: a.active }) : 'No'],
            a.state === 'moved' ? ['MOVED TO', who(a.moved_to, a.moved_to_name)] : null,
            d.moved_from.length ? ['MOVED FROM', d.moved_from.map((m, i) => [i ? ', ' : '', who(m.id, m.name)])] : null,
          ]),
        ),
      );
      det.open = detailsOpen === null ? window.matchMedia('(min-width: 1000px)').matches : detailsOpen;
      det.addEventListener('toggle', () => {
        detailsOpen = det.open;
      });
      main.push(det);
      if (d.gift) main.push(giftCard(d.gift));
    }

    const mineHead = h('div.rows-head.lhead', { 'aria-hidden': 'true' }, ['WHEN', 'WHAT', 'COINS', 'DIAMONDS', 'BALANCE'].map((t, i) => h('span', { cls: i > 1 ? 'cell-r' : '', text: t })));
    const pState = a ? a.state : 'deleted';
    const upTo = (list) => (list.length >= 20 ? '20+' : list.length);
    const items = [
      {
        key: 'history',
        text: 'COIN HISTORY',
        build: () => pager({ first: d.ledger, more: (before) => api('GET', 'ledger', { pid: id, before }), row: (r) => ledgerRow(r, true), head: mineHead, cls: 'mine', empty: emptyBox('tx', 'NO COIN HISTORY', '') }),
      },
      {
        key: 'gifts',
        text: 'GIFTS',
        build: () => pager({ first: gifts, more: (after) => api('GET', 'gifts', { pid: id, after }), row: (g) => giftRow(g, reload), empty: emptyBox('gift', 'NO GIFTS', 'None sent or received.') }),
      },
      {
        key: 'withdrawals',
        text: 'WITHDRAWALS',
        n: upTo(d.withdrawals),
        build: () => [
          rowsOf(d.withdrawals, (w) => wdRow({ ...w, pid: id, name: a ? a.name : null, player: pState }, null), emptyBox('withdraw', 'NO WITHDRAWALS', '')),
          d.withdrawals.length >= 20 ? h('p.help.more', { text: 'Showing the last 20.' }) : null,
        ],
      },
      { key: 'rooms', text: 'ROOMS', n: upTo(d.rooms), build: () => rowsOf(d.rooms, playerRoomRow, emptyBox('rooms', 'NO PAID ROOMS', '')) },
      {
        key: 'orders',
        text: 'COIN ORDERS',
        n: upTo(d.orders),
        build: () => [rowsOf(d.orders, orderRow, emptyBox('receipt', 'NO COIN ORDERS', '')), d.orders.length >= 20 ? h('div.more', null, h('a.btn.btn-sm', { href: hrefOf('tx', { tab: 'orders', q: id }), text: 'ALL OF THEM' })) : null],
      },
      {
        key: 'admin',
        text: 'AUDIT LOG',
        n: upTo(d.log),
        build: () => [
          rowsOf(d.log, (l) => logRow({ ...l, target: id, name: a ? a.name : null }, true), emptyBox('log', 'NO ADMIN ACTION', 'Nothing was done to this player in this panel.')),
          h('div.more', null, h('a.btn.btn-sm', { href: hrefOf('log', { target: id }) }, icon('log'), 'ALL OF THEM IN THE AUDIT LOG')),
        ],
      },
    ];
    const startKey = lastTab.id === id ? lastTab.key : 'history';
    const tabs = tabsBox('History of this player', items, startKey, (k) => {
      lastTab = { id, key: k };
    });
    view.show(...banners, h('div.player', null, h('div.player-main', null, main), h('div.player-side', null, tabs)));
  }

  function nameMatches(a, typed) {
    const t = typed.trim().toLowerCase();
    return !!t && ((!!a.name && t === a.name.toLowerCase()) || t === short(a.id));
  }

  function confirmField(a) {
    const typed = textInput({ maxLength: 80, autocapitalize: 'none', enterKeyHint: 'done' });
    const f = field("TYPE THE PLAYER'S NAME TO CONFIRM", typed, { hint: `Or the first 8 characters of the id: ${short(a.id)}` });
    return { typed, f };
  }

  // ADD or MINUS: the form, then what the wallet will be, then YES.
  function coinsSheet(a, action, reload) {
    const what = choice('ADD OR MINUS', [['add', 'ADD', null, 'plus'], ['minus', 'MINUS', null, 'minus']], action);
    const wallet = choice('WALLET', [['deposit', 'COINS', `DEPOSIT: has ${num(a.deposit)}`, 'coin'], ['winning', 'DIAMONDS', `WINNING: has ${num(a.winning)}`, 'gem']], 'deposit');
    const amount = numInput({ maxLength: 6, placeholder: 'e.g. 50', enterKeyHint: 'next' });
    const fAmount = field('AMOUNT', amount, { hint: `A whole number from 1 to ${num(100000)}.` });
    const reason = textInput({ maxLength: 120, enterKeyHint: 'done' });
    const fReason = field('REASON (THE PLAYER READS IT)', reason);
    // what YES sends, and the review before it. have: what the wallet has; same: the same change made
    // before (sameBefore), or null
    const asked = (p, have, same) => {
      const add = p.action === 'add';
      const gem = p.wallet === 'winning';
      const word = gem ? 'DIAMONDS' : 'COINS';
      const yes = add ? 'YES, ADD' : 'YES, MINUS';
      return {
        payload: p,
        sig: JSON.stringify(p),
        yes: same ? `${yes} ONCE MORE` : yes,
        danger: !add,
        review: [
          playerChip(a),
          h(
            'div.receipt',
            null,
            h('div.receipt-big', { cls: add ? 'plus' : 'minus' }, icon(gem ? 'gem' : 'coin'), `${add ? '+' : '−'}${num(p.amount)}`, h('small', { text: `${word} (${gem ? 'WINNING' : 'DEPOSIT'})` })),
            h(
              'dl',
              null,
              h('dt', { text: word }),
              h('dd', null, `${num(have)} → `, h('b', { text: num(add ? have + p.amount : have - p.amount) })),
              h('dt', { text: 'PLAYER READS' }),
              h('dd', { text: `${add ? 'Added' : 'Removed'} by admin: ${p.reason}` }),
            ),
          ),
          same ? sameNote(same, add ? 'ADD was made' : 'MINUS was made', add ? 'adds it' : 'takes it') : null,
        ].filter(Boolean),
      };
    };
    changeSheet({
      title: 'ADD OR MINUS',
      key: `coins:${a.id}`,
      top: [playerChip(a)],
      fields: [what.el, wallet.el, fAmount, fReason],
      submit: 'REVIEW',
      focus: amount,
      async check() {
        const n = intOf(amount.value, 1, 100000);
        if (n === null) throw new Problem(rangeErr(amount.value, 1, 100000), fAmount);
        const r = reason.value.trim();
        if (!r) throw new Problem('Write the reason: the player reads it.', fReason);
        const p = { id: a.id, action: what.value, wallet: wallet.value, amount: n, reason: r };
        const add = p.action === 'add';
        const gem = p.wallet === 'winning';
        // (money v3 B5: the server refuses it too)
        if (add && gem) throw new Problem('ADD gives COINS only: DIAMONDS come from prizes. REJECT, BOUNCED or FORCE REFUND gives them back.', wallet.el);
        const have = gem ? a.winning : a.deposit;
        if (!add && n > have) throw new Problem(`This player has only ${num(have)} ${gem ? 'DIAMONDS' : 'COINS'}.`, fAmount);
        const same = await sameBefore(add ? 'coins_add' : 'coins_minus', a.id, (l) => l.detail.amount === n && l.detail.wallet === p.wallet);
        return asked({ ...p, seen: same ? same.n : 0 }, have, same);
      },
      again(e, c) {
        const same = twiceIn(e);
        if (!same) return null;
        // (what the wallet has now: that change is in it)
        const { amount: n, action, wallet: w } = c.payload;
        Object.assign(c, asked({ ...c.payload, seen: same.n }, (w === 'winning' ? a.winning : a.deposit) + (action === 'add' ? n : -n), same));
        return { review: c.review, note: '' };
      },
      run: (p, op) => api('POST', 'user/coins', { ...p, op }),
      fieldOf: { amount: fAmount, reason: fReason },
      done(r) {
        reload();
        return r.again ? 'Done already: nothing more changed.' : `Done. ${a.name || 'The player'} has ${num(r.deposit)} COINS and ${num(r.winning)} DIAMONDS now.`;
      },
    });
  }

  function blockSheet(a, reload) {
    const reason = textInput({ maxLength: 120, enterKeyHint: 'next' });
    const fReason = field('REASON', reason, { hint: 'Kept in the audit log.' });
    const { typed, f: fTyped } = confirmField(a);
    changeSheet({
      title: 'BLOCK THIS PLAYER',
      danger: true,
      oneStep: true,
      key: `block:${a.id}`,
      fresh: true,
      // (the API refuses a blocked account at once; the relay drops a game already online at its
      // re-check, within about 5 minutes, and at the latest at its hourly run; games 1.13.0 and
      // older play online through other servers)
      top: [
        playerChip(a),
        h(
          'ul.note-list',
          null,
          h('li', { text: 'Coin actions are refused at once; online play and chat within an hour.' }),
          h('li', { text: `${OLD} keep free matches and chat; only their coin actions are refused.` }),
          h('li', { text: 'Their COINS and DIAMONDS stay. UNBLOCK lets them back in.' }),
        ),
      ],
      fields: [fReason, fTyped],
      submit: 'YES, BLOCK',
      focus: reason,
      check() {
        const r = reason.value.trim();
        if (!r) throw new Problem('Write the reason.', fReason);
        if (!nameMatches(a, typed.value)) throw new Problem("That is not this player's name or the first 8 characters of the id.", fTyped);
        return { payload: { id: a.id, reason: r, confirm: typed.value.trim() }, sig: `${r}|${typed.value.trim()}` };
      },
      run: (p, op) => api('POST', 'user/block', { ...p, op }),
      fieldOf: { reason: fReason, confirm: fTyped },
      done(r) {
        reload();
        if (r.again && r.state !== 'blocked') return 'The BLOCK was done, then somebody pressed UNBLOCK: the player is not blocked now.';
        return r.again ? 'Blocked already: nothing more changed.' : `Blocked: ${a.name || 'the player'}. Coin actions refused now, online play within an hour.`;
      },
    });
  }

  function unblockSheet(a, reload) {
    const reason = textInput({ maxLength: 120, enterKeyHint: 'done' });
    const fReason = field('REASON', reason, { opt: 'OPTIONAL' });
    changeSheet({
      title: 'UNBLOCK THIS PLAYER',
      oneStep: true,
      key: `unblock:${a.id}`,
      fresh: true,
      // (a blocked game asks again every 10 minutes while its lobby shows, and when it starts)
      top: [
        playerChip(a),
        h(
          'ul.note-list',
          null,
          h('li', { text: 'Their game lets them back online within 10 minutes in the lobby, or at once if they restart it.' }),
          h('li', { text: 'They keep their COINS and DIAMONDS.' }),
        ),
      ],
      fields: [fReason],
      submit: 'YES, UNBLOCK',
      check: () => ({ payload: { id: a.id, reason: reason.value.trim() }, sig: reason.value.trim() }),
      run: (p, op) => api('POST', 'user/unblock', { ...p, op }),
      fieldOf: { reason: fReason },
      done(r) {
        reload();
        if (r.again && r.state === 'blocked') return 'The UNBLOCK was done, then somebody pressed BLOCK: the player is blocked now.';
        return r.again ? 'Unblocked already: nothing more changed.' : 'Unblocked: the player is back online within 10 minutes, or at once after a restart.';
      },
    });
  }

  // What a DELETE writes off, as the server does it (src/users.js remove): the waiting withdrawals
  // are rejected first; their diamonds come back to this account and are written off with the rest,
  // or go back to the account a recovery moved it to (where the player plays now), or, when that one
  // is gone, the delete is refused until they are answered.
  function writeOff(a) {
    const wt = a.waiting || { count: 0, amount: 0, to: a.id, to_name: a.name };
    const here = wt.count > 0 && wt.to === a.id;
    const away = wt.count > 0 && !!wt.to && wt.to !== a.id;
    const stuck = wt.count > 0 && !wt.to;
    const waits = plural(wt.count, 'waiting withdrawal', 'waiting withdrawals');
    const rows = [h('dt', { text: 'WRITTEN OFF' }), h('dd', null, money(a.deposit, 'deposit'), ' and ', money(a.winning + (here ? wt.amount : 0), 'winning'))];
    if (here) rows.push(h('dt', { text: 'DIAMONDS' }), h('dd', { text: `${num(a.winning)} + ${num(wt.amount)} waiting = ${num(a.winning + wt.amount)}` }));
    if (away) rows.push(h('dt', { text: 'GO BACK TO' }), h('dd', null, h('b', { text: wt.to_name || short(wt.to) }), ': ', money(wt.amount, 'winning'), ` (${waits})`));
    if (stuck) rows.push(h('dt', { text: 'WAITING' }), h('dd', null, money(wt.amount, 'winning'), ` (${waits})`));
    const one = wt.count === 1;
    const them = one ? 'the waiting withdrawal' : `the ${waits}`;
    const its = one ? 'its' : 'their';
    const are = one ? 'is' : 'are';
    const note = here
      ? `First, ${them} ${are} rejected: ${its} diamonds are written off with the rest.`
      : away
        ? `First, ${them} ${are} rejected: ${its} diamonds go back to ${wt.to_name || short(wt.to)}, the player's new account.`
        : stuck
          ? `Answer ${them} first: the new account is gone, so ${its} diamonds have nowhere to go.`
          : null;
    return { box: h('div.receipt', null, h('dl', null, rows)), note };
  }

  function deleteSheet(a, reload) {
    const reason = textInput({ maxLength: 120, enterKeyHint: 'next' });
    const fReason = field('REASON (THE PLAYER MAY READ IT)', reason);
    const { typed, f: fTyped } = confirmField(a);
    const off = writeOff(a);
    changeSheet({
      title: 'DELETE THIS PLAYER',
      danger: true,
      oneStep: true,
      key: `delete:${a.id}`,
      top: [
        playerChip(a),
        off.box,
        h(
          'ul.note-list',
          null,
          h('li', { text: 'The phone starts again as a new player. To keep someone out, BLOCK instead.' }),
          off.note ? h('li', { text: off.note }) : null,
          h('li', { text: 'Refused while the player is in a paid room or a payment of the last 24 hours is pending.' }),
          h('li', { text: 'A payment that comes in later adds no coins: refund it from COIN ORDERS (TO REFUND).' }),
          h('li', { text: 'The history stays: if the phone comes back, it has the same id.' }),
        ),
      ],
      fields: [fReason, fTyped],
      submit: 'YES, DELETE FOR EVER',
      focus: reason,
      check() {
        const r = reason.value.trim();
        if (!r) throw new Problem('Write the reason.', fReason);
        if (!nameMatches(a, typed.value)) throw new Problem("That is not this player's name or the first 8 characters of the id.", fTyped);
        return { payload: { id: a.id, reason: r, confirm: typed.value.trim() }, sig: `${r}|${typed.value.trim()}` };
      },
      run: (p, op) => api('POST', 'user/delete', { ...p, op }),
      fieldOf: { reason: fReason, confirm: fTyped },
      done(r) {
        reload();
        return r.again ? 'Deleted already: nothing more changed.' : 'Deleted. Its history stays on this page.';
      },
    });
  }

  // ---------------------------------------------------------------- ROOMS
  const ROOM_TABS = [
    ['all', 'ALL'],
    ['open', 'OPEN'],
    ['running', 'RUNNING'],
    ['done', 'PAID OUT'],
    ['refunded', 'REFUNDED'],
  ];
  const ROOM_LOOK = { open: ['OPEN', 'info'], running: ['RUNNING', 'warm'], started: ['RUNNING', 'warm'], done: ['PAID OUT', 'good'], refunded: ['REFUNDED', ''] };
  const roomBadge = (s) => badge(...(ROOM_LOOK[s] || [s, '']));
  const ENTRY_TEXT = { paid: 'joined', in: 'playing', left: 'left', won: 'won', lost: 'lost', refunded: 'refunded' };
  // why a room ended without a winner, in the words its players read in TRANSACTIONS (the server's
  // src/pay.js WHY; admin/test/panel.test.mjs keeps the two the same)
  const WHY = {
    cancel: 'the host closed the room',
    timeout: 'the match did not start in time',
    nostart: 'no player was seen playing',
    noreport: 'no result was reported',
    novotes: 'no result was agreed',
    split: 'players did not agree',
    unconfirmed: 'the result was not confirmed',
    draw: 'draw or no result',
    nowinner: 'no winner',
    admin: 'refunded by admin',
  };

  // a team as the game numbers them (1, 2); none before the start
  const teamOf = (t) => (Number.isInteger(t) && t >= 0 ? `team ${t + 1}` : 'no team yet');

  // what an entry paid: held now (and how much of it came from WINNING), or not taken yet (a host
  // pays at the start), or given back / paid out
  function feeText(e) {
    const live = e.st === 'paid' || e.st === 'in';
    if (live && !e.held) return `${num(e.amt)}, not taken yet`;
    return `${num(e.amt)}${e.win_amt ? ` (${num(e.win_amt)} from DIAMONDS)` : ''}`;
  }

  async function pageRooms(view, params) {
    const st = ROOM_TABS.some(([k]) => k === params.get('state')) ? params.get('state') : 'all';
    const first = await api('GET', 'rooms', { state: st });
    if (!view.live()) return;
    const c = first.counts;
    const [list, more] = pager({ first, more: (after) => api('GET', 'rooms', { state: st, after }), row: roomRow, empty: emptyBox('rooms', 'NO ROOMS HERE', '') });
    view.show(
      h(
        'nav.seg',
        { 'aria-label': 'Rooms by state' },
        ROOM_TABS.map(([k, label]) => h('a.seg-a', { href: hrefOf('rooms', { state: k === 'all' ? '' : k }), cls: k === st ? 'on' : '', 'aria-current': k === st ? 'page' : null }, label, k === 'all' ? null : h('span.seg-n', { text: num(c[k]) }))),
      ),
      h('p.lede', { text: 'Paid rooms, newest first. A STUCK room is past its time: FORCE REFUND gives every fee back.' }),
      list,
      more,
    );
  }

  const fig = (label, value) => h('div', null, h('span.lbl', { text: label }), h('b', null, value));

  function roomRow(r) {
    const nameOf = (pid) => {
      const e = r.entries.find((x) => x.pid === pid);
      return e ? e.name : short(pid);
    };
    const out = r.outcome;
    const live = r.state === 'open' || r.state === 'running';
    return h(
      'div.room',
      null,
      h('div.room-top', null, h('span.name', { text: r.name || 'Room' }), roomBadge(r.state), r.stuck ? badge('STUCK', 'bad') : null),
      h('div.room-nums', null, fig('FEE', money(r.fee, 'deposit')), fig('SIZE', `${r.size} v ${r.size}`), fig(live ? 'HELD NOW' : 'HELD', num(r.escrow)), fig('POT', num(r.pot)), fig('CODE', h('span.mono', { text: r.code }))),
      h(
        'div.meta',
        null,
        'Host ',
        who(r.host, r.host_name),
        h('span.dotsep', { text: `made ${when(r.created)}` }),
        r.ended ? h('span.dotsep', { text: `ended ${when(r.ended)}` }) : null,
        h('span.dotsep', { text: r.public ? 'public' : r.pw ? 'private, password' : 'private' }),
      ),
      out
        ? h(
            'div.room-out',
            null,
            out.win_team >= 0
              ? [h('b', { text: `Won by team ${out.win_team + 1}` }), `: ${(out.winners || []).map(nameOf).join(', ') || '-'} · ${num(out.prize_each)} each`]
              : [h('b', { text: 'No winner' }), `: ${WHY[out.why] || out.why || '-'}`],
          )
        : null,
      r.entries.length
        ? h(
            'div.entries',
            null,
            r.entries.map((e) =>
              h('div.entry', null, h('span', null, who(e.pid, e.name)), h('span.cell-r.dim', { text: teamOf(e.team) }), h('span.meta', { text: `Fee ${feeText(e)} · ${ENTRY_TEXT[e.st] || e.st}${e.prize ? ` · prize ${num(e.prize)}` : ''}` })),
            ),
          )
        : null,
      live ? h('div.btns', null, button('FORCE REFUND', 'refund', 'btn-soft-bad', () => refundSheet(r))) : null,
    );
  }

  function refundSheet(r) {
    const held = r.entries.filter((e) => (e.st === 'paid' || e.st === 'in') && e.held);
    const reason = textInput({ maxLength: 120, enterKeyHint: 'done' });
    const fReason = field('REASON', reason, { hint: 'Kept in the audit log.' });
    changeSheet({
      title: 'FORCE REFUND',
      danger: true,
      oneStep: true,
      key: `refund:${r.tid}`,
      top: [
        h(
          'div.receipt',
          null,
          h('div.receipt-big', null, icon('coin'), num(r.escrow), h('small', { text: `back to ${plural(held.length, 'player', 'players')}` })),
          h('dl', null, h('dt', { text: 'ROOM' }), h('dd', { text: `${r.name || 'Room'} (${r.code})` }), held.length ? [h('dt', { text: 'BACK TO' }), h('dd', null, held.map((e) => h('div', { text: `${e.name || short(e.pid)}: ${feeText(e)}` })))] : null),
        ),
        h('p.help', { text: 'Each fee goes back to the wallet it came from. The room ends at once: a match under way pays nobody.' }),
      ],
      fields: [fReason],
      submit: 'YES, REFUND',
      focus: reason,
      check() {
        const t = reason.value.trim();
        if (!t) throw new Problem('Write the reason.', fReason);
        return { payload: { tid: r.tid, reason: t }, sig: t };
      },
      run: (p, op) => api('POST', 'rooms/refund', { ...p, op }),
      fieldOf: { reason: fReason },
      conflict(e, s) {
        if (!(e instanceof ApiError) || e.status !== 409 || e.body.err !== 'state') return false;
        s.close(true);
        toast(errText(e), 'bad');
        route(true);
        return true;
      },
      done(res) {
        route(true);
        return res.again ? 'Refunded already: nothing more changed.' : 'Refunded: every entry fee went back. The room has ended.';
      },
    });
  }

  function playerRoomRow(r) {
    return h(
      'div.row.orow',
      null,
      h('div', null, h('div.name', { text: r.name || 'Room' }), h('div.meta', { text: `Fee ${num(r.fee)} · ${r.size} v ${r.size} · ${teamOf(r.team)} · ${ENTRY_TEXT[r.st] || r.st}${r.prize ? ` · prize ${num(r.prize)}` : ''}` })),
      h('div.cell-r', null, roomBadge(r.state), r.host ? [' ', badge('HOST', 'info')] : null),
      h('div.o-meta.meta', null, when(r.created), h('span.dotsep'), h('a.mono.ref', { href: hrefOf('tx', { ref: r.tid }), text: r.tid })),
    );
  }

  // ---------------------------------------------------------------- CUPS
  const CUP_STATE = {
    sign: ['SIGN-UP', 'info'], check: ['CHECK-IN', 'info'], set: ['STARTS SOON', 'info'], run: ['RUNNING', 'good'], done: ['PRIZES WAIT', 'warm'], paid: ['OVER', ''], off: ['CALLED OFF', 'bad'],
  };
  const CUP_KIND = { league: 'League', knockout: 'Knock-out' };
  const CUP_WHY = { few: 'too few players', nobody: 'nobody played', broken: 'our own fault: matches could not be played', admin: 'by an admin' };
  const CUP_ST = { in: 'in', wait: 'waiting list', left: 'left', out: 'taken out' };
  const CUP_LEFT = { self: 'left by himself', late: 'did not check in', full: 'no place became free', admin: 'taken out by an admin', ban: 'banned', team: 'the team has not its four' };
  const CUP_END = { played: '', late: 'the other one came too late', nobody: 'nobody came', out: 'the other one was taken out', broken: 'our own fault', empty: 'nobody came into the room' };
  const CUP_AWARD = [['', 'FOR HONOUR', 'The first place of the cup, nothing more']];   // (src/cups.js AWARDS: only what the game can show)
  const CUP_ENTRY = [['0', 'FREE'], ['10', '10'], ['20', '20'], ['50', '50']];
  // A cup of teams (team 4): its places, its least and its players are teams.
  const cupSides = (c) => (c.team > 1 ? '4 AGAINST 4' : '1 AGAINST 1');
  const cupHeads = (c) => (c.team > 1 ? 'TEAMS' : 'PLAYERS');
  const cupMany = (c, n) => (c.team > 1 ? plural(n, 'team', 'teams') : plural(n, 'player', 'players'));
  const CUP_TABS = [['live', 'COMING AND RUNNING'], ['over', 'OVER']];
  const cupHref = (cid) => `#/cup/${encodeURIComponent(cid)}`;
  const cupAward = (c) => (CUP_AWARD.find(([k]) => k === c.award) || CUP_AWARD[0])[1];
  const cupBadge = (c) => badge(...(CUP_STATE[c.phase] || [c.phase, '']));
  const cupTime = (c) => (c.ends ? `${when(c.start)} to ${timeOf(c.ends)}` : when(c.start));
  const WEEK = 7 * 24 * 3600 * 1000;
  // "2026-12-25" and "20:00" in India as unix ms; NaN: not a day or a time
  const istOf = (day, time) => Date.parse(`${day}T${time}:00+05:30`);
  const clockOf = (ms) => new Date(ms + 330 * 60000).toISOString().slice(11, 16);

  const cupsOffBanner = (title, text, key) =>
    h(
      'div.banner.banner-info',
      null,
      icon('info'),
      h('div.banner-body', null, h('b', { text: title }), h('p', { text }), h('div.btns', null, h('a.btn.btn-sm', { href: hrefOf('settings', { key }) }, icon('settings'), 'CHANGE IN SETTINGS'))),
    );

  async function pageCups(view, params) {
    const v = params.get('view') === 'over' ? 'over' : 'live';
    const first = await api('GET', 'cups', { view: v });
    if (!view.live()) return;
    if (!first.tables) {
      view.show(emptyBox('cup', 'NOT READY YET', 'Apply the migrations 0026, 0027 and 0028 first: they make the tables of the cups.'));
      return;
    }
    const [list, more] = pager({
      first,
      more: (after) => api('GET', 'cups', { view: v, after }),
      row: cupRow,
      empty: v === 'live' ? emptyBox('cup', 'NO CUP', 'Make one: the server does the rest by itself.') : emptyBox('cup', 'NO CUP IS OVER YET', ''),
    });
    view.show(h(
      'div.stack',
      null,
      first.on ? null : cupsOffBanner('CUPS ARE OFF IN THE GAME', 'Players see none of these, and nobody can sign up.', 'cups'),
      first.on && !first.paid_on && first.list.some((c) => c.entry > 0 && v === 'live')
        ? cupsOffBanner('CUPS WITH AN ENTRY ARE OFF', 'Players see them, but only free cups take players.', 'cups_paid')
        : null,
      first.counts.asks
        ? h('div.banner', null, icon('cup'), h('div.banner-body', null, h('b', { text: 'PRIZES WAIT FOR YOUR YES' }), h('p', { text: `${plural(first.counts.asks, 'cup is', 'cups are')} played to the end. Nobody is paid before you looked at the places and pressed PAY PRIZES.` })))
        : null,
      h(
        'nav.seg',
        { 'aria-label': 'Cups' },
        CUP_TABS.map(([k, label]) =>
          h('a.seg-a', { href: hrefOf('cups', { view: k === 'live' ? '' : k }), cls: k === v ? 'on' : '', 'aria-current': k === v ? 'page' : null }, label, h('span.seg-n', { text: num(first.counts[k]) })),
        ),
      ),
      h('p.lede', { text: 'Sign-up, check-in, matches, places and prizes go by themselves. All times are India time.' }),
      h('div.btns', null, button('NEW CUP', 'plus', 'btn-primary', () => cupSheet({ name: 'EVENING CUP', kind: 'league', entry: 0, least: 4, most: 24, house: first.house, teams: first.teams }))),
      list,
      more,
    ));
  }

  function cupRow(c) {
    return h(
      'div.room',
      null,
      h('div.room-top', null, h('a.name', { href: cupHref(c.cid), text: c.name }), cupBadge(c), c.holds ? badge('PRIZE HELD', 'warm') : null),
      h('div.room-nums', null, fig('START', when(c.start)), fig(cupHeads(c), `${num(c.n)} of ${num(c.most)}`), fig('ENTRY', c.entry ? money(c.entry, 'deposit') : 'FREE')),
      c.m_in ? h('div.room-nums', null, fig('MONEY IN', num(c.m_in)), fig('WENT BACK', num(c.m_back)), fig('PRIZES PAID', num(c.m_prize)), fig("THE GAME'S PART", num(c.m_house)), fig('HELD NOW', num(c.held))) : null,
      h(
        'div.meta',
        null,
        CUP_KIND[c.kind] || c.kind,
        h('span.dotsep', { text: cupSides(c) }),
        h('span.dotsep', { text: `least ${num(c.least)}` }),
        c.waiting ? h('span.dotsep', { text: `${num(c.waiting)} waiting` }) : null,
        c.why ? h('span.dotsep', { text: CUP_WHY[c.why] || c.why }) : null,
      ),
      c.state === 'done' && c.entry ? h('div.btns', null, h('a.btn.btn-sm.btn-primary', { href: cupHref(c.cid) }, icon('cup'), 'LOOK AT THE PLACES AND PAY')) : null,
    );
  }

  // A new cup, filled with `c` (REPEAT: last week's, a week later, with its sides). c.teams: the owner's switch for cups of 4 against 4.
  function cupSheet(c) {
    const now = Date.now();
    const evening = istOf(dayOf(now), '20:00');
    const start = c.start || (evening > now + 15 * 60000 ? evening : evening + 24 * 3600 * 1000);
    const name = textInput({ maxLength: 24, value: c.name });
    const day = h('input.input', { type: 'date', value: dayOf(start), min: dayOf(now) });
    const from = h('input.input', { type: 'time', value: clockOf(start) });
    const to = h('input.input', { type: 'time', value: clockOf(c.ends || start + 105 * 60000) });
    const least = numInput({ value: String(c.least) });
    const most = numInput({ value: String(c.most) });
    const house = numInput({ value: String(c.house) });
    const kind = choice('KIND', [['league', 'LEAGUE', 'From the start to its end: four matches each, the table decides'], ['knockout', 'KNOCK-OUT', '4, 8 or 16 places: who loses is out']], c.kind);
    const side = choice('SIDES', [['1', '1 AGAINST 1', 'Everybody plays for himself'], ['4', '4 AGAINST 4', 'Teams of four friends; each of the four pays the entry']], String(c.team || 1));
    const four = () => (c.teams ? side.value === '4' : c.team > 1);
    const entry = choice('ENTRY', CUP_ENTRY.map(([k, t]) => [k, t]), String(c.entry));
    const award = choice('THE WINNER OF A FREE CUP GETS', CUP_AWARD, CUP_AWARD.some(([k]) => k === c.award) ? c.award : '');
    const f = {
      name: field('NAME', name, { hint: 'What the players see.' }),
      start: field('DAY', day),
      from: field('START', from, { hint: 'India time. Check-in is from 15 to 5 minutes before.' }),
      ends: field('END', to, { hint: 'No new match begins after it.' }),
      least: field('LEAST', least, { hint: 'Fewer at the start: the cup is called off, every entry goes back.' }),
      most: field('PLACES', most, c.teams ? { hint: 'For players, or for teams of four.' } : undefined),
      house: field("THE GAME'S PART", house, { hint: '% of the entries. 0: all of it goes to the players.' }),
    };
    const show = () => {
      f.ends.hidden = kind.value !== 'league';
      f.house.hidden = entry.value === '0';
      award.el.hidden = entry.value !== '0';
    };
    for (const el of [kind.el, entry.el]) for (const x of el.querySelectorAll('input')) x.addEventListener('change', show);
    show();
    changeSheet({
      title: c.start ? 'REPEAT THIS CUP' : 'NEW CUP',
      key: 'cup_make',
      fields: [f.name, c.teams ? side.el : null, kind.el, f.start, f.from, f.ends, entry.el, award.el, f.least, f.most, f.house],
      submit: 'REVIEW',
      check() {
        const at = istOf(day.value, from.value);
        if (!Number.isFinite(at)) throw new Problem('Pick the day and the time.', f.start);
        let ends = 0;
        if (kind.value === 'league') {
          ends = istOf(day.value, to.value);
          if (!Number.isFinite(ends)) throw new Problem('Pick the time of the end.', f.ends);
          if (ends <= at) ends += 24 * 3600 * 1000;
        }
        const whole = (box, lo, hi, field) => {
          const n = intOf(box.value, lo, hi);
          if (n === null) throw new Problem(rangeErr(box.value, lo, hi), field);
          return n;
        };
        const p = {
          name: name.value.trim(), kind: kind.value, start: at, ends, entry: Number(entry.value),
          house: entry.value === '0' ? c.house : whole(house, 0, 30, f.house), team: four() ? 4 : 1,
          least: whole(least, 2, 64, f.least), most: whole(most, 2, four() ? 16 : 64, f.most),
          award: entry.value === '0' ? award.value : '',
        };
        if (!p.name) throw new Problem('Write the name.', f.name);
        if (p.kind === 'knockout' && ![4, 8, 16].includes(p.most)) throw new Problem('A knock-out has 4, 8 or 16 places.', f.most);
        if (p.least > p.most) throw new Problem('Not more than the places.', f.least);
        return {
          payload: p,
          sig: JSON.stringify(p),
          review: [
            kv([
              ['NAME', p.name],
              ['SIDES', cupSides(p)],
              ['KIND', CUP_KIND[p.kind]],
              ['TIME', cupTime(p)],
              ['ENTRY', p.entry ? num(p.entry) : 'FREE'],
              [cupHeads(p), `${num(p.least)} to ${num(p.most)}`],
              p.entry ? ["THE GAME'S PART", `${num(p.house)} %`] : ['THE WINNER GETS', cupAward(p)],
            ].filter(Boolean)),
            h('p.help', { text: 'Players can sign up at once. The rest goes by itself.' }),
          ],
          yes: 'YES, MAKE THE CUP',
        };
      },
      run: (p, op) => api('POST', 'cups/make', { ...p, op }),
      fieldOf: { name: f.name, start: f.start, ends: f.ends, least: f.least, most: f.most, house: f.house },
      done(res) {
        go(cupHref(res.cid));
        return res.again ? 'This cup was made already.' : 'The cup is made.';
      },
    });
  }

  // One of the owner's changes of a cup: what it does (top), a reason, and its button.
  function cupChange(d, o) {
    const reason = o.reason === false ? null : textInput({ maxLength: 120, enterKeyHint: 'done' });
    const fReason = reason ? field('REASON', reason, { hint: 'Kept in the audit log.' }) : null;
    changeSheet({
      title: o.title,
      danger: o.danger,
      oneStep: true,
      key: `cup:${o.call}:${d.cup.cid}:${o.pid || ''}:${o.on === undefined ? '' : o.on}`,
      top: o.top.map((t) => (typeof t === 'string' ? h('p.help', { text: t }) : t)),
      fields: [fReason],
      submit: o.yes,
      focus: reason || undefined,
      check() {
        const t = reason ? reason.value.trim() : '';
        if (reason && !t) throw new Problem('Write the reason.', fReason);
        return { payload: { cid: d.cup.cid, state: d.cup.state, reason: t, ...(o.rev === undefined ? {} : { rev: o.rev }), ...(o.pid ? { pid: o.pid } : {}), ...(o.on === undefined ? {} : { on: o.on }) }, sig: o.rev === undefined ? t : `${o.rev}:${t}` };
      },
      run: (p, op) => api('POST', o.call, { ...p, op }),
      fieldOf: { reason: fReason },
      conflict(e, s) {
        if (!(e instanceof ApiError) || e.status !== 409 || e.body.err !== 'state') return false;
        s.close(true);
        toast(errText(e), 'bad');
        route(true);
        return true;
      },
      done(res) {
        // (a hold is let go, or the other way round: what was pressed before that is over, also when its answer got lost)
        if (o.on !== undefined) opDone(`cup:${o.call}:${d.cup.cid}:${o.pid || ''}:${!o.on}`);
        route(true);
        // (o.is: the state the cup must have after it. It is said only when it is so)
        if (o.is && res.cup.state !== o.is) return o.not;
        return res.again ? 'Done already: nothing more changed.' : o.said;
      },
    });
  }

  const roundName = (n, all) => (n === all ? 'FINAL' : n === all - 1 ? 'SEMI-FINALS' : `ROUND ${n}`);
  function treeLine(g) {
    const side = (text, won) => (won ? h('b', { text: text || '-' }) : h('span', { text: text || (g.over ? 'free round' : 'to come') }));
    return h(
      'div.entry',
      null,
      h('span', null, side(g.a, g.win === 0), ' v ', side(g.b, g.win === 1)),
      h('span.cell-r.dim', { text: g.over && g.a && g.b ? `${num(g.ra)} : ${num(g.rb)}` : '' }),
    );
  }

  async function pageCup(view, params, id) {
    const d = await api('GET', 'cup', { cid: id });
    if (!view.live()) return;
    const c = d.cup;
    const live = c.state !== 'paid' && c.state !== 'off';
    const paid = c.entry > 0;
    const heldN = d.players.filter((p) => p.held).length;
    const off = () =>
      cupChange(d, {
        call: 'cups/off', title: 'CALL OFF WITH EVERYTHING BACK', danger: true, yes: 'YES, CALL IT OFF', said: 'Called off.',
        top: [paid ? `${num(d.book.held)} COINS and DIAMONDS go back to ${plural(heldN, 'player', 'players')}, each to where it came from.` : 'A free cup: nothing was paid.', 'The cup ends at once. It cannot be opened again.'],
      });
    const teamOut = c.state === 'open' ? `${paid ? 'The entry goes back. ' : ''}The other three stay, and have a place again once they are four.`
      : c.state === 'set' ? `The whole team leaves${paid ? ', and every entry of it goes back' : ''}.` : `${paid ? 'The entries stay in. ' : ''}The whole team is out: the other teams go on and move up.`;
    const out = (p) =>
      cupChange(d, {
        call: 'cups/out', pid: p.pid, title: 'TAKE OUT', danger: true, yes: 'YES, TAKE OUT', said: `${p.name} is out.`,
        top: [h('p', null, h('b', { text: p.name }), ' is out of this cup for good.'), c.team > 1 ? teamOut : c.state === 'open' || c.state === 'set' ? (paid ? 'The entry goes back.' : 'The first of the waiting list has the place.') : `${paid ? 'The entry stays in. ' : ''}The other players go on without this one and move up.`],
      });
    const hold = (p) =>
      cupChange(d, {
        call: 'cups/hold', pid: p.pid, on: true, title: 'HOLD THE PRIZE', yes: 'YES, HOLD IT', said: 'Held.',
        top: [h('p', null, 'The prize of ', h('b', { text: p.name }), ' waits for you. Nobody of this cup is paid before that.')],
      });
    const free = (p) =>
      cupChange(d, {
        call: 'cups/hold', pid: p.pid, on: false, reason: false, title: 'LET THE PRIZE GO', yes: 'YES, LET IT GO', said: 'Let go.',
        top: [h('p', null, h('b', { text: p.name }), ' gets what the place brings. The cup is paid once you press PAY PRIZES.')],
      });
    const canHold = paid && (c.state === 'run' || c.state === 'done');
    // the places are fixed and nobody is paid before a person says yes
    const waits = paid && c.state === 'done';
    const winners = d.players.filter((p) => p.prize > 0).sort((a, b) => a.place - b.place);
    const sum = winners.reduce((x, p) => x + p.prize, 0);
    const heldNow = d.players.filter((p) => p.hold && p.st === 'in');
    const pay = () =>
      cupChange(d, {
        call: 'cups/pay', rev: c.rev, reason: false, title: 'PAY PRIZES', yes: `YES, PAY ${num(sum)}`, said: 'Paid.',
        is: 'paid', not: 'Nobody is paid yet: look at the places, then press once more.',
        top: [
          h('p', null, `${num(sum)} DIAMONDS to ${plural(winners.length, 'player', 'players')}, all at once. It cannot be taken back here.`),
          kv(winners.map((p) => [`PLACE ${p.place}`, `${p.name}: ${num(p.prize)}`])),
        ],
      });
    const placeText = (p) => (p.place ? `place ${p.place}${p.prize ? ` · ${c.state === 'paid' ? 'won' : 'waits for'} ${num(p.prize)} DIAMONDS` : ''}` : '');
    const playerRow = (p) =>
      h(
        'div.entry',
        null,
        h('span', null, who(p.pid, p.name)),
        h('span.cell-r', null, p.hold && live ? badge('HELD', 'warm') : null, p.banned ? badge('BANNED', 'bad') : null),
        h('span.meta', {
          text: [p.team ? `team of ${p.team}` : '', p.why ? CUP_LEFT[p.why] || p.why : CUP_ST[p.st] || p.st, p.st === 'in' && !c.began ? (p.checked ? 'checked in' : 'not checked in') : '', placeText(p), p.amt ? `entry ${num(p.amt)}${p.win_amt ? ` (${num(p.win_amt)} from DIAMONDS)` : ''}${p.held ? '' : p.st === 'left' || c.state === 'off' ? ', given back' : ''}` : '']
            .filter(Boolean)
            .join(' · '),
        }),
        live && (p.st === 'in' || p.st === 'wait')
          ? h('div.btns', null, canHold && p.st === 'in' ? (p.hold ? button('LET THE PRIZE GO', 'unlock', 'btn-sm', () => free(p)) : button('HOLD THE PRIZE', 'lock', 'btn-sm', () => hold(p))) : null, button('TAKE OUT', 'block', 'btn-sm btn-soft-bad', () => out(p)))
          : null,
      );
    const gameRow = (g) =>
      h(
        'div.entry',
        null,
        h('span', null, g.win === 0 ? h('b', { text: g.a_name }) : g.a_name, ' v ', g.win === 1 ? h('b', { text: g.b_name }) : g.b_name),
        h('span.cell-r.dim', { text: g.state === 'done' ? `${num(g.ra)} : ${num(g.rb)}` : g.state === 'void' ? 'not counted' : g.state === 'play' ? 'playing' : 'called' }),
        h('span.meta', { text: [when(g.at), g.again ? `played again (${g.again})` : '', CUP_END[g.why] || ''].filter(Boolean).join(' · ') }),
      );
    const pays = (t) => t.places.map((n, i) => `${i + 1}: ${num(n)}`).join('   ');
    const n = d.tree ? d.tree.rounds.length : 0;
    view.show(h(
      'div.stack',
      null,
      card(
        c.name,
        'cup',
        h('div', null, cupBadge(c)),
        kv([
          ['SIDES', cupSides(c)],
          ['KIND', CUP_KIND[c.kind] || c.kind],
          ['TIME', cupTime(c)],
          ['ENTRY', paid ? num(c.entry) : 'FREE'],
          paid ? null : ['THE WINNER GETS', cupAward(c)],
          [cupHeads(c), `${num(c.n)} of ${num(c.most)}, at least ${num(c.least)}${c.waiting ? `, ${num(c.waiting)} waiting` : ''}`],
          ['CHECK-IN', `${timeOf(c.check)} to ${timeOf(c.close)}`],
          c.why ? ['WHY', CUP_WHY[c.why] || c.why] : null,
          c.ended ? ['ENDED', when(c.ended)] : null,
        ].filter(Boolean)),
        h(
          'div.btns',
          null,
          button('REPEAT NEXT WEEK', 'calendar', '', () => cupSheet({ ...c, start: c.start + WEEK, ends: c.ends ? c.ends + WEEK : 0 })),
          live ? button('CALL OFF', 'refund', 'btn-soft-bad', off) : null,
        ),
      ),
      waits
        ? card(
            'PRIZES WAIT FOR YOUR YES',
            'cup',
            h('div', null, badge(`${num(sum)} DIAMONDS`, 'warm')),
            kv(winners.map((p) => [`PLACE ${p.place}`, `${p.name}: ${num(p.prize)}`])),
            h('p.help', { text: heldNow.length ? `The prize of ${heldNow.map((p) => p.name).join(', ')} is held: let it go or take the player out first.` : 'Look at the matches below. A player who did not play fair: TAKE OUT, and everybody below moves up.' }),
            heldNow.length ? null : h('div.btns', null, button('PAY PRIZES', 'receipt', 'btn-primary', pay)),
          )
        : null,
      paid
        ? card(
            'BOOK',
            'receipt',
            kv([
              ['ENTRIES', num(d.book.in)],
              ['GIVEN BACK', num(d.book.back)],
              ['HELD NOW', num(d.book.held)],
              ['PRIZES', num(d.book.prize)],
              ["THE GAME'S PART", num(d.book.house)],
              ['DIFFERENCE', d.book.off === 0 ? '0' : badge(signed(d.book.off), 'bad')],
            ]),
            d.pay ? h('p.help', { text: `Pays with ${cupMany(c, d.pay.now.players)}: ${pays(d.pay.now)}${c.team > 1 ? ', to each of the four' : ''}` }) : null,
            d.pay && d.pay.full.players !== d.pay.now.players ? h('p.help', { text: `Pays when full, ${cupMany(c, d.pay.full.players)}: ${pays(d.pay.full)}${c.team > 1 ? ', to each of the four' : ''}` }) : null,
          )
        : null,
      d.table
        ? card(
            'TABLE',
            'cup',
            h('div.entries', null, d.table.map((r) => h('div.entry', null, h('span', null, h('b', { text: r.place ? `${r.place}. ` : '- ' }), r.name), h('span.cell-r', { text: `${(r.pts / 10).toFixed(1)} points` }), h('span.meta', { text: `${plural(r.games, 'match', 'matches')} · ${plural(r.wins, 'win', 'wins')} · ${plural(r.rounds, 'round', 'rounds')} · ${plural(r.outs, 'out', 'outs')}` })))),
          )
        : null,
      d.tree
        ? card('TREE', 'cup', d.tree.rounds.map((r, i) => [h('p.lbl', { text: roundName(i + 1, n) }), h('div.entries', null, r.map(treeLine))]), d.tree.third ? [h('p.lbl', { text: 'PLACE 3' }), h('div.entries', null, treeLine(d.tree.third))] : null)
        : null,
      card('PLAYERS', 'users', d.players.length ? h('div.entries', null, d.players.map(playerRow)) : h('p.help', { text: 'Nobody has signed up yet.' })),
      d.games.length ? card('MATCHES', 'clock', h('div.entries', null, d.games.map(gameRow))) : null,
    ));
  }

  // ---------------------------------------------------------------- TRANSACTIONS
  const KINDS = [
    ['gift', 'Gifts'],
    ['admin_bonus', 'BONUS TO ALL'],
    ['admin', 'ADD / MINUS by admin'],
    ['buy', 'Coins bought'],
    ['withdraw', 'Withdrawals'],
    ['withdraw_back', 'Withdrawals rejected'],
    ['fee', 'Room fees'],
    ['prize', 'Prizes'],
    ['refund', 'Room refunds'],
    ['bonus', 'Welcome bonus'],
    ['recover_out', 'Moved to a new phone'],
    ['recover_in', 'Moved from an old phone'],
    ['writeoff', 'Written off (deleted)'],
    ['start', 'Start coins (test)'],
    ['daily', 'Daily coins (test)'],
    ['test', 'Test coins'],
  ];
  const KIND_TEXT = Object.fromEntries(KINDS);

  // A reference: a link to what it is (the other player of a gift, the order, or every row with it).
  function refLink(r) {
    if (!r.ref) return null;
    if (r.kind === 'gift' && ID_RE.test(r.ref)) return ['with ', h('a.nm', { href: userHref(r.ref), text: r.note || `player ${short(r.ref)}` })];
    // a welcome bonus taken back (one per player): the old account restored onto this one
    if (r.kind === 'bonus' && ID_RE.test(r.ref)) return ['restored from ', who(r.ref)];
    if (r.kind === 'buy') return h('a.mono.ref', { href: hrefOf('tx', { tab: 'orders', q: r.ref }), text: r.ref });
    return h('a.mono.ref', { href: hrefOf('tx', { ref: r.ref }), text: r.ref });
  }

  // One coin movement: what the player reads, its kind, the change of each wallet, the total after.
  // mine: on the player's own page (no player column).
  function ledgerRow(r, mine) {
    const amt = (v, wallet, cls) => h('span', { cls: `${cls}${v ? '' : ' nil'}` }, money(v, wallet, true));
    return h(
      'div.row.lrow',
      null,
      h('div.l-wide.meta', { text: when(r.at) }),
      mine ? null : h('div.l-wide', null, who(r.pid, r.name)),
      h(
        'div.l-what',
        null,
        // (narrow: the player first, the reason between their link and the reference's)
        h('div.l-narrow.meta', null, mine ? when(r.at) : [who(r.pid, r.name), h('span.dotsep', { text: when(r.at) })]),
        h('div.l-reason', { text: r.reason }),
        h('div.meta', null, badge(KIND_TEXT[r.kind] || r.kind), r.ref ? [' ', refLink(r)] : null),
      ),
      h('div.l-amt', null, amt(r.deposit, 'deposit', 'l-dep'), amt(r.w, 'winning', 'l-win'), h('span.l-bal', null, h('span.l-narrow', { text: 'total ' }), num(r.bal))),
    );
  }

  async function pageTx(view, params) {
    const tab = params.get('tab') === 'orders' ? 'orders' : 'ledger';
    const seg = h(
      'nav.seg',
      { 'aria-label': 'Transactions' },
      [
        ['ledger', 'COIN HISTORY', '#/tx'],
        ['orders', 'COIN ORDERS', hrefOf('tx', { tab: 'orders' })],
      ].map(([k, label, href]) => h('a.seg-a', { href, cls: k === tab ? 'on' : '', 'aria-current': k === tab ? 'page' : null, text: label })),
    );
    if (tab === 'orders') {
      await pageOrders(view, params, seg);
      return;
    }
    const day = (k) => (/^\d{4}-\d{2}-\d{2}$/.test(params.get(k) || '') ? params.get(k) : '');
    const f = {
      q: (params.get('q') || '').trim().slice(0, 40),
      kind: KINDS.some(([k]) => k === params.get('kind')) ? params.get('kind') : '',
      from: day('from'),
      to: day('to'),
      ref: (params.get('ref') || '').trim().slice(0, 64),
    };
    const first = await api('GET', 'ledger', f);
    if (!view.live()) return;
    const active = [];
    if (f.kind) active.push(['kind', `KIND: ${KIND_TEXT[f.kind]}`]);
    if (f.from) active.push(['from', `FROM ${dayText(f.from)}`]);
    if (f.to) active.push(['to', `TO ${dayText(f.to)}`]);
    if (f.ref) active.push(['ref', `REFERENCE: ${f.ref}`]);
    const kind = selectBox([['', 'ALL KINDS'], ...KINDS], f.kind);
    const today = dayOf(Date.now());
    const from = h('input.input', { type: 'date', value: f.from, max: today });
    const to = h('input.input', { type: 'date', value: f.to, max: today });
    const ref = textInput({ value: f.ref, maxLength: 64, placeholder: 'WA…, WD…, a room id, L12', enterKeyHint: 'search' });
    const fFrom = field('FROM (DAY)', from);
    const fTo = field('TO (DAY)', to);
    const fRef = field('REFERENCE', ref);
    const panelId = uid('filters');
    const panel = h(
      'form.filters',
      { id: panelId, hidden: true, noValidate: true, 'aria-label': 'Filters' },
      field('KIND', kind),
      fFrom,
      fTo,
      fRef,
      h('div.btns', null, h('button.btn.btn-primary', { type: 'submit' }, icon('check'), 'APPLY'), active.length ? h('a.btn.btn-ghost', { href: hrefOf('tx', { q: f.q }), text: 'CLEAR FILTERS' }) : null),
    );
    panel.addEventListener('submit', (ev) => {
      ev.preventDefault();
      const t = ref.value.trim();
      if (from.value && to.value && from.value > to.value) {
        fTo.setErr('TO must not be before FROM.');
        to.focus();
        return;
      }
      if (t && !/^[0-9A-Za-z_-]{1,64}$/.test(t)) {
        fRef.setErr('Only letters, digits, _ and - (e.g. WA…, WD…, L12).');
        ref.focus();
        return;
      }
      go(hrefOf('tx', { q: f.q, kind: kind.value, from: from.value, to: to.value, ref: t }));
    });
    const toggle = h('button.btn', { type: 'button', 'aria-expanded': 'false', 'aria-controls': panelId }, icon('filter'), 'FILTERS', active.length ? h('span.count', { text: String(active.length) }) : null);
    toggle.addEventListener('click', () => {
      panel.hidden = !panel.hidden;
      toggle.setAttribute('aria-expanded', panel.hidden ? 'false' : 'true');
      if (!panel.hidden) kind.focus();
    });
    const head = h('div.rows-head.lhead', { 'aria-hidden': 'true' }, ['WHEN', 'PLAYER', 'WHAT', 'COINS', 'DIAMONDS', 'TOTAL AFTER'].map((t, i) => h('span', { cls: i > 2 ? 'cell-r' : '', text: t })));
    const [list, more] = pager({
      first,
      more: (before) => api('GET', 'ledger', { ...f, before }),
      row: (r) => ledgerRow(r, false),
      head,
      empty: emptyBox('tx', 'NOTHING MATCHES', active.length || f.q ? 'Change the search or the filters.' : ''),
    });
    view.show(
      seg,
      h('div.toolbar', null, searchForm(f.q, 'Search a player: a name or the start of an id', 'Name or id', (t) => go(hrefOf('tx', { ...f, q: t }))), toggle),
      panel,
      active.length
        ? h(
            'div.chips',
            null,
            active.map(([k, t]) => h('a.chip.on', { href: hrefOf('tx', { ...f, [k]: '' }), title: 'Remove this filter', 'aria-label': `Remove the filter ${t}` }, t, icon('x'))),
          )
        : null,
      h('p.lede', { text: 'Every coin move, newest first, with the player’s total after it.' }),
      list,
      more,
    );
  }

  const ORDER_STATES = [
    ['', 'ALL'],
    ['paid', 'PAID'],
    ['pending', 'PENDING'],
    ['failed', 'FAILED'],
    ['expired', 'EXPIRED'],
    ['orphan', 'TO REFUND'],
    ['upi_refunded', 'REFUNDED'],
  ];
  const ORDER_LOOK = {
    paid: ['PAID', 'good'],
    pending: ['PENDING', 'info'],
    failed: ['FAILED', 'bad'],
    expired: ['EXPIRED', ''],
    orphan: ['TO REFUND', 'warm'],
    upi_refunded: ['REFUNDED', 'good'],
  };

  async function pageOrders(view, params, seg) {
    const f = { state: ORDER_STATES.some(([k]) => k === params.get('state')) ? params.get('state') || '' : '', q: (params.get('q') || '').trim().slice(0, 40) };
    const first = await api('GET', 'orders', f);
    if (!view.live()) return;
    const [list, more] = pager({
      first,
      more: (after) => api('GET', 'orders', { ...f, after }),
      row: orderRow,
      empty: f.state === 'orphan' ? emptyBox('check', 'NOTHING TO REFUND', '') : emptyBox('receipt', 'NO COIN ORDERS', f.q ? 'Change the search.' : ''),
    });
    view.show(
      seg,
      h('div.toolbar', null, searchForm(f.q, 'Search: an order id, a UTR or a player', 'Order id, UTR, player', (t) => go(hrefOf('tx', { tab: 'orders', state: f.state, q: t })))),
      h(
        'nav.chips',
        { 'aria-label': 'Order state' },
        ORDER_STATES.map(([k, label]) => h('a.chip', { href: hrefOf('tx', { tab: 'orders', state: k, q: f.q }), cls: k === f.state ? 'on' : '', 'aria-current': k === f.state ? 'true' : null, text: label })),
      ),
      h('p.lede', { text: f.state === 'orphan' ? 'Paid after the player was deleted. Press REFUNDED BY UPI on each one, then send its money back.' : 'Coin orders, newest first.' }),
      list,
      more,
    );
  }

  function orderRow(o) {
    const [t, tone] = ORDER_LOOK[o.state] || [o.state, ''];
    const orphan = o.state === 'orphan';
    return h(
      'div.row.orow',
      { cls: orphan ? 'warmrow' : '' },
      h('div', null, h('div.o-amt', { text: rupees(o.inr) }), h('div.meta', null, money(o.coins, 'deposit'), h('span.dotsep', { text: `pack ${o.pack}` }))),
      h('div.cell-r', null, badge(t, tone)),
      orphan ? h('div.warn-line', null, icon('alert'), h('span', { text: `Paid after the player was deleted: no coins were added. Send ${rupees(o.inr)} back by UPI.` })) : null,
      h('div.o-meta.meta', null, who(o.pid, o.name), h('span.dotsep', { text: `made ${when(o.created)}` }), o.paid_at ? h('span.dotsep', { text: `paid ${when(o.paid_at)}` }) : null),
      h('div.o-meta.meta', null, o.utr ? ['UTR ', h('span.mono', { text: o.utr }), h('span.dotsep')] : null, 'Order ', h('span.mono', { text: o.oid })),
      orphan && o.utr ? h('div.o-meta', null, copyBox(o.utr, 'the UTR')) : null,
      orphan ? h('div.o-meta', null, h('div.btns', null, button('REFUNDED BY UPI', 'refund', 'btn-sm', () => refundedSheet(o)))) : null,
      o.state === 'upi_refunded'
        ? h('div.o-meta.meta', null, icon('check'), h('span', { text: `Refunded by UPI by ${o.refunded_by || '-'}${o.refunded_at ? `, ${when(o.refunded_at)}` : ''}: it never adds coins.` }))
        : null,
      o.credited_by
        ? h('div.o-meta.meta', null, icon('check'), h('span', { text: o.settled ? `Settled with an ADD: closed by ${o.credited_by}` : `Credited by hand by ${o.credited_by}` }))
        : null,
      o.can_credit && o.adds && o.adds.n > 0 ? addsWarn(o) : null,
      o.can_credit
        ? h(
            'div.o-meta',
            null,
            h('p.help', {
              text: o.by_hand
                ? 'Made before the automatic checks: if it was paid and not settled yet, credit it here (never ADD).'
                : 'Its checks ended unpaid: if it was paid and not settled yet, credit it here (never ADD).',
            }),
            h(
              'div.btns',
              null,
              button('CREDIT THIS ORDER', 'coin', 'btn-sm', () => creditSheet(o)),
              o.can_settle ? button('SETTLED WITH ADD', 'check', 'btn-sm', () => settledSheet(o)) : null,
            ),
          )
        : null,
    );
  }

  // REFUNDED BY UPI (orders/upi_refunded), pressed before the money is sent back: from then on the
  // order can add its coins to nobody, so nobody gets both. The payment service has no refund of its own.
  function refundedSheet(o) {
    const note = textInput({ maxLength: 120, placeholder: 'e.g. from my UPI app', enterKeyHint: 'done' });
    const fNote = field('NOTE', note, { opt: 'OPTIONAL', hint: 'Kept in the audit log.' });
    changeSheet({
      title: 'REFUNDED BY UPI',
      oneStep: true,
      key: `refunded:${o.oid}`,
      top: [
        h(
          'div.receipt',
          null,
          h('div.receipt-big', null, rupees(o.inr), h('small', { text: 'to send back' })),
          o.utr ? h('div.receipt-upi', null, h('span.lbl', { text: 'UTR OF THE PAYMENT' }), copyBox(o.utr, 'the UTR')) : null,
          h('dl', null, h('dt', { text: 'ORDER' }), h('dd', { text: o.oid }), h('dt', { text: 'PLAYER' }), h('dd', null, who(o.pid, o.name)), o.paid_at ? [h('dt', { text: 'PAID' }), h('dd', { text: when(o.paid_at) })] : null),
        ),
        h(
          'div.msg.msg-info',
          null,
          icon('info'),
          h('span', { text: 'Press YES first, then send the money back to the UPI account that paid.' }),
        ),
        h(
          'ul.note-list',
          null,
          h('li', { text: 'After YES this order never adds coins to anyone. It cannot be undone.' }),
          o.return_credit ? h('li', { text: 'Until then the player gets its COINS when the same phone opens the game again.' }) : null,
        ),
      ],
      fields: [fNote],
      submit: 'YES, I WILL SEND IT BACK',
      check() {
        const n = note.value.trim();
        return { payload: { oid: o.oid, note: n }, sig: n };
      },
      run: (p, op) => api('POST', 'orders/upi_refunded', { ...p, op }),
      fieldOf: { note: fNote },
      conflict(e, sheet) {
        if (!(e instanceof ApiError) || e.status !== 409 || e.body.err !== 'state') return false;
        sheet.close(true);
        toast(errText(e), 'bad');
        route(true);
        return true;
      },
      done(r) {
        route(true);
        return r.again ? 'Marked already: nothing more changed.' : `Marked. Now send ${rupees(o.inr)} back by UPI.`;
      },
    });
  }

  // The coins added to an order's player by hand since it was made (the server's adds: {n, list}):
  // one of them may be how the order was settled before CREDIT THIS ORDER existed.
  const addsLines = (o) =>
    o.adds.list.map((a) =>
      h('li', null, h('b', { text: `+${num(a.coins)} COINS` }), h('span.dotsep', { text: when(a.at) }), a.by ? h('span.dotsep', { text: `by ${a.by}` }) : null, a.note ? h('span.dotsep', { text: `“${a.note}”` }) : null),
    );
  const addsHead = (o) =>
    `Coins were added to this player by hand ${o.adds.n === 1 ? 'once' : `${num(o.adds.n)} times`} since this order was made${o.adds.n > o.adds.list.length ? ` (the newest ${o.adds.list.length} below)` : ''}:`;
  function addsWarn(o) {
    return h(
      'div.warn-line',
      null,
      icon('alert'),
      h(
        'div',
        null,
        h('span', { text: addsHead(o) }),
        h('ul.adds', null, addsLines(o)),
        h('span', { text: 'If one was for this order, it is settled: press SETTLED WITH ADD, never CREDIT THIS ORDER.' }),
      ),
    );
  }

  // CREDIT THIS ORDER (money v3 B4): the coins of an order the owner saw paid, once; the order closes
  // so a late payment message adds nothing (the server checks it all again).
  function creditSheet(o) {
    const note = textInput({ maxLength: 120, placeholder: 'e.g. Seen paid in the payment dashboard', enterKeyHint: 'next' });
    const fNote = field('HOW YOU KNOW IT WAS PAID', note, { hint: 'Kept in the audit log.' });
    const utr = textInput({ maxLength: 30, placeholder: 'e.g. 412345678901', enterKeyHint: 'done' });
    const fUtr = field('UTR (IF YOU HAVE IT)', utr, { hint: 'The bank reference: 6 to 30 letters and digits. One payment credits one order.' });
    // ADDs since the order: the owner says none of them settled it (the server checks the count)
    const adds = o.adds ? o.adds.n : 0;
    const none = h('input', { type: 'checkbox' });
    const fNone = adds
      ? group('THE ADDS SINCE THIS ORDER', [
          h('p.help', { text: addsHead(o) }),
          h('ul.adds', null, addsLines(o)),
          h('label.check', null, none, h('span', null, 'None of these ADDs was for this order', h('small', { text: 'If one was, CANCEL and press SETTLED WITH ADD instead.' }))),
        ])
      : null;
    changeSheet({
      title: 'CREDIT THIS ORDER',
      oneStep: true,
      key: `credit:${o.oid}`,
      top: [
        h(
          'div.receipt',
          null,
          h('div.receipt-big', { cls: 'plus' }, icon('coin'), `+${num(o.coins)}`, h('small', { text: 'COINS (DEPOSIT)' })),
          h('dl', null, h('dt', { text: 'ORDER' }), h('dd', { text: `${o.oid} · ${rupees(o.inr)}` }), h('dt', { text: 'PLAYER' }), h('dd', null, who(o.pid, o.name))),
        ),
        h('p.help', { text: 'Its COINS go to the player once and the order closes: a later payment message adds nothing.' }),
      ],
      fields: [fNone, fNote, fUtr],
      submit: 'YES, CREDIT IT',
      focus: note,
      check() {
        if (adds && !none.checked) throw new Problem('Say that none of these ADDs was for this order, or press SETTLED WITH ADD instead.', fNone);
        const t = note.value.trim();
        if (!t) throw new Problem('Write how you know it was paid.', fNote);
        const u = utr.value.trim();
        if (u && !/^[0-9A-Za-z]{6,30}$/.test(u)) throw new Problem('The UTR: 6 to 30 letters and digits, or nothing.', fUtr);
        return { payload: { oid: o.oid, note: t, utr: u, adds }, sig: `${t}|${u}|${adds}` };
      },
      run: (p, op) => api('POST', 'orders/credit', { ...p, op }),
      fieldOf: { note: fNote, utr: fUtr },
      conflict(e, sheet) {
        if (!(e instanceof ApiError) || e.status !== 409) return false;
        if (e.body.err === 'utr') {
          // (the UTR is on another order: fix it here, nothing was credited)
          fUtr.setErr(errText(e));
          utr.focus();
          return true;
        }
        if (e.body.err !== 'state' && e.body.err !== 'adds') return false;
        sheet.close(true);
        toast(errText(e), 'bad');
        route(true);
        return true;
      },
      done(res) {
        route(true);
        return res.again ? 'Credited already: nothing more was added.' : `Credited: ${num(res.coins)} COINS to ${res.to_name || 'the player'}. The order is closed.`;
      },
    });
  }

  // SETTLED WITH ADD (money v3 B4): an order the owner already settled with an ADD closes as paid,
  // with no coins now, so neither CREDIT THIS ORDER nor a late payment message adds them again.
  function settledSheet(o) {
    const note = textInput({ maxLength: 120, placeholder: 'e.g. Settled with the ADD of 4 Dec', enterKeyHint: 'done' });
    const fNote = field('WHICH ADD SETTLED IT', note, { hint: 'Kept in the audit log.' });
    changeSheet({
      title: 'SETTLED WITH ADD',
      oneStep: true,
      key: `settled:${o.oid}`,
      top: [
        h(
          'div.receipt',
          null,
          h('div.receipt-big', null, icon('check'), 'NO COINS NOW', h('small', { text: 'THE ADD GAVE THEM' })),
          h('dl', null, h('dt', { text: 'ORDER' }), h('dd', { text: `${o.oid} · ${rupees(o.inr)} · ${num(o.coins)} COINS` }), h('dt', { text: 'PLAYER' }), h('dd', null, who(o.pid, o.name))),
        ),
        h('p.help', { text: addsHead(o) }),
        h('ul.adds', null, addsLines(o)),
        h('p.help', { text: 'The order closes as paid. No coins move now; its price counts toward BOUGHT.' }),
        h('p.help', { text: 'A later payment message for it adds nothing.' }),
      ],
      fields: [fNote],
      submit: 'YES, CLOSE IT',
      focus: note,
      check() {
        const t = note.value.trim();
        if (!t) throw new Problem('Write which ADD settled it.', fNote);
        return { payload: { oid: o.oid, note: t }, sig: t };
      },
      run: (p, op) => api('POST', 'orders/settled', { ...p, op }),
      fieldOf: { note: fNote },
      conflict(e, sheet) {
        if (!(e instanceof ApiError) || e.status !== 409 || e.body.err !== 'state') return false;
        sheet.close(true);
        toast(errText(e), 'bad');
        route(true);
        return true;
      },
      done(res) {
        route(true);
        return res.again ? 'Closed already: nothing changed.' : 'Closed as settled with the ADD: a later payment message adds nothing.';
      },
    });
  }

  // ---------------------------------------------------------------- SETTINGS
  const GROUPS = [
    ['THE GAME', ['maintenance', 'notice', 'features', 'match_open', 'bay_open', 'match_host', 'match_friends_only', 'paid_same_app', 'match_integrity_refuse']],
    ['MONEY', ['packs', 'fees', 'paid_sizes', 'paid_rooms_day_max', 'withdraw_amounts', 'withdraw_min_bought', 'gift_amounts', 'gift_daily_max', 'signup_bonus']],
    ['GIFT RULES', ['gift_hold_h', 'gift_min_age_d', 'gift_restore_wait_h', 'gift_receive_max']],
    ['MONEY SAFETY', ['withdraw_restore_wait_h', 'paid_restore_wait_h', 'recovery_keyed']],
    ['OWNER RULES', ['paid_min_version', 'adult_only', 'reserved_names', 'buy_day_max_inr']],
    ['PLAYERS AND UPDATES', ['max_accounts', 'min_version_code', 'update_url']],
    ['CHAT', ['chat_keep_h']],
    ['THE RELAY', ['relay_exact_subs', 'relay_replay_check', 'relay_signed_door']],
    ['CUPS', ['cups', 'cups_paid', 'cups_teams', 'cup_house', 'calendar', 'calendar_skip']],
    ['SUPPORT', ['support']],
    ['INBOX', ['notes']],
    ['ONLINE MATCHES ON CLOUDFLARE', ['room_pass', 'net_stats', 'paid_rtt_cap_ms']],
  ];
  const SERVER_SIDE = 'Works for every game version: the server does it.';
  // (match/src/node reads none of the runtime settings; design MATCH_SERVER.txt ROUND TRIPS)
  const CF_ONLY = 'Only for rooms on Cloudflare (wa-match): our own match server does not know this setting.';
  const SET = {
    maintenance: {
      title: 'MAINTENANCE',
      type: 'text',
      max: 120,
      what: 'Text here closes the coin parts and new online matches, and players see it. Running matches go on.',
      empty: 'Empty: nothing is closed',
      old: `${OLD} say SERVER NOT REACHABLE, not the text. The Godot versions keep their free matches.`,
    },
    notice: { title: 'NOTICE', type: 'text', max: 120, what: 'One line every phone shows on the main screen. Empty: no notice.', empty: 'Empty: no notice', old: `${OLD} do not show it.` },
    features: { title: 'SWITCHES', type: 'features', what: 'Parts of the game, on or off for everybody.', old: `${OLD} still show the buttons of a part that is off; they say SERVER NOT REACHABLE.` },
    packs: {
      title: 'COIN PACKS',
      type: 'packs',
      what: 'The packs BUY COINS sells: an id, its COINS and its price, ₹1 a coin or more.',
      old: `${OLD} show their own old packs; buying one fails until the player updates.`,
    },
    fees: { title: 'ROOM FEES', type: 'list', unit: 'coin', what: 'The entry fees (COINS) a player can pick for a PAID ROOM.', old: `${OLD} offer 5, 10, 20, 30, 40 and 50; a fee missing here fails (SERVER NOT REACHABLE).` },
    paid_sizes: {
      title: 'PAID ROOM SIZES',
      type: 'list',
      unit: 'user',
      label: 'PLAYERS A SIDE',
      hint: 'One or more of 1, 2 and 4, with commas.',
      what: 'How many players a side a new PAID ROOM can have. A room that is open already goes on.',
      old: 'The Godot versions still offer 1, 2 and 4; for a missing one 1.14.1 says NOT AVAILABLE RIGHT NOW.',
    },
    paid_rooms_day_max: {
      title: 'PAID ROOMS A DAY',
      type: 'int',
      min: 0,
      max: 1000,
      unit: 'rooms',
      zero: 'no limit',
      what: 'The most PAID ROOMS one player can make in 24 hours; he can join twice as many. 0: no limit.',
      old: 'Past it the new game says TOO MANY PAID ROOMS TODAY, Godot versions TOO MANY REQUESTS, TRY LATER.',
    },
    withdraw_amounts: { title: 'WITHDRAWAL AMOUNTS', type: 'list', unit: 'gem', what: 'How many DIAMONDS a player can withdraw at a time (1 diamond = ₹1).', old: `${OLD} offer 50 and 100; an amount missing here fails (they say CHECK UPI ID).` },
    withdraw_min_bought: {
      title: 'BUY BEFORE WITHDRAW',
      type: 'int',
      min: 0,
      max: 100000,
      unit: 'rupees',
      zero: 'no purchase needed',
      what: 'A player must have spent this many rupees on coins before WITHDRAW. 0: no purchase needed.',
      old: SERVER_SIDE,
    },
    gift_amounts: { title: 'GIFT AMOUNTS', type: 'list', unit: 'coin', what: 'How many COINS a player can send in one gift.', old: `${OLD} have no gifts.` },
    gift_daily_max: { title: 'GIFTS A DAY', type: 'int', min: 1, max: 100000, unit: 'coins', what: 'The most COINS one player can send in one day (India time).', old: `${OLD} have no gifts.` },
    gift_hold_h: {
      title: 'BOUGHT COINS WAIT',
      type: 'int',
      min: 0,
      max: 720,
      unit: 'hours',
      zero: 'no wait',
      what: 'Coins bought less than this long ago cannot be sent yet. 0: no wait.',
      old: SERVER_SIDE,
    },
    gift_min_age_d: {
      title: 'NEW ACCOUNT WAIT',
      type: 'int',
      min: 0,
      max: 365,
      unit: 'days',
      zero: 'at once',
      what: 'An account can send coins this many days after it was made. 0: at once.',
      old: SERVER_SIDE,
    },
    gift_restore_wait_h: {
      title: 'GIFT WAIT AFTER RESTORE',
      type: 'int',
      min: 0,
      max: 720,
      unit: 'hours',
      zero: 'at once',
      what: 'After RESTORE COINS moved DEPOSIT coins in, the account can send coins after this long. 0: at once.',
      old: SERVER_SIDE,
    },
    gift_receive_max: {
      title: 'MOST COINS A PLAYER GETS A DAY',
      type: 'int',
      min: 0,
      max: 100000,
      unit: 'coins',
      zero: 'no limit',
      what: 'As gifts, per IST day. 0: no limit. Below the largest gift amount, that amount is always refused.',
      old: SERVER_SIDE,
    },
    signup_bonus: {
      title: 'WELCOME BONUS',
      type: 'int',
      min: 0,
      max: 10000,
      unit: 'coins',
      zero: 'none',
      what: 'The COINS a new player gets on joining. 0: none. One per player, even after RESTORE COINS.',
      old: SERVER_SIDE,
    },
    max_accounts: { title: 'PLAYER LIMIT', type: 'int', min: 0, max: 1000000, unit: 'accounts', zero: 'no new players', what: 'The most players the server takes; then new players are refused. 0: no new players.', old: `${OLD} show SERVER FULL to a new player.` },
    min_version_code: {
      title: 'MINIMUM GAME VERSION',
      type: 'int',
      min: 0,
      max: 1000000,
      zero: 'no minimum',
      what: 'An older game (its version code) has to update before it plays online. 0: no minimum.',
      old: `${OLD} do not read it, so they are never asked.`,
    },
    update_url: {
      title: 'UPDATE LINK',
      type: 'url',
      max: 200,
      what: 'Where an old game gets the update: an https address. Only a link on the download site is taken.',
      empty: 'Empty: no link',
      old: `${OLD} do not read it.`,
    },
    chat_keep_h: { title: 'CHAT KEPT FOR', type: 'int', min: 1, max: 168, unit: 'hours', what: 'How long chat messages are kept: 1 to 168 hours. Applied within an hour.', old: SERVER_SIDE },
    withdraw_restore_wait_h: {
      title: 'WITHDRAWAL WAIT AFTER RESTORE',
      type: 'int',
      min: 0,
      max: 720,
      unit: 'hours',
      zero: 'no wait',
      what: 'Withdrawals of an account wait this long after RESTORE COINS brought coins into it. 0: no wait.',
      old: SERVER_SIDE,
    },
    paid_restore_wait_h: {
      title: 'PAID ROOM WAIT AFTER RESTORE',
      type: 'int',
      min: 0,
      max: 720,
      unit: 'hours',
      zero: 'no wait',
      what: 'No PAID ROOM for this long after RESTORE COINS. Free matches go on. 0: no wait.',
      old: SERVER_SIDE,
    },
    recovery_keyed: {
      title: 'KEYED RECOVERY CODES',
      type: 'flag',
      what: 'New and renewed recovery codes are stored with the key REC_KEY. Keep a copy: it can never change.',
      old: SERVER_SIDE,
    },
    paid_min_version: {
      title: 'PAID ROOMS NEED VERSION',
      type: 'text',
      max: 19,
      what: 'Paid rooms only for this game version or newer, such as 1.14.1. Empty: every version.',
      empty: 'Empty: every version',
      // (the version NAME each phone gave at its hello; a phone below it gets UPDATE NEEDED)
      old: "Never higher than the newest game's own version: that would keep everybody out.",
    },
    adult_only: {
      title: '18+ FOR MONEY',
      type: 'flag',
      what: 'Paid rooms, BUY and WITHDRAW only for players who said in the game they are 18 or older.',
      old: 'Turn on only once the games ask the 18+ question; until then every player is refused.',
    },
    buy_day_max_inr: {
      title: 'DAILY SPENDING LIMIT',
      type: 'int',
      min: 0,
      max: 100000,
      unit: 'rupees',
      zero: 'no limit',
      what: 'The most rupees one player can spend on coins in 24 hours (paid and open orders). 0: no limit.',
      old: 'Past it the new game says what the limit is, the Godot versions TOO MANY ORDERS TODAY.',
    },
    notes: {
      title: 'INBOX MESSAGES',
      type: 'flag',
      what: 'Each coin move also leaves a message in the INBOX of the player it reached.',
      old: 'Only the new game has the page. On any money error turn it off at once.',
    },
    cups: {
      title: 'CUPS IN THE GAME',
      type: 'flag',
      what: 'Players sign up, check in and play cups that run by themselves. You make them on the page CUPS.',
      old: 'Off: the page is hidden. A cup under way goes on to its end.',
    },
    cups_paid: {
      title: 'CUPS WITH AN ENTRY',
      type: 'flag',
      what: 'Also cups with an entry of 10, 20 or 50. Off: only free cups take players.',
      old: 'PAID ROOMS, 18+ and the least version for paid rooms count for these cups too.',
    },
    cups_teams: {
      title: 'CUPS OF 4 AGAINST 4',
      type: 'flag',
      what: 'NEW CUP on the page CUPS can also make cups for teams of four friends.',
      old: 'An app from before these cups shows one as a cup of single players: turn it on once the new app is out.',
    },
    cup_house: {
      title: 'THE GAME\'S PART OF A CUP',
      type: 'int',
      min: 0,
      max: 30,
      unit: '%',
      zero: 'all of it goes to the players',
      what: 'How much of the entries a new cup keeps. The rest is prizes. A cup that exists keeps its own number.',
      old: SERVER_SIDE,
    },
    calendar: {
      title: 'A FREE CUP EVERY EVENING',
      type: 'flag',
      what: 'The server makes them by itself, three days ahead: at 10 PM, on Sunday at 9 PM. You can call each one off on the page CUPS.',
      old: 'CUPS IN THE GAME must be on too. Off: no new one is made; those that are there stay.',
    },
    calendar_skip: {
      title: 'EVENINGS WITHOUT A CUP',
      type: 'text',
      max: 380,
      what: 'Dates on which no cup is made by itself, such as 2026-12-31, 2027-01-01. A cup that is there already stays.',
      empty: 'Empty: every evening',
      old: SERVER_SIDE,
    },
    support: {
      title: 'SUPPORT IN THE GAME',
      type: 'flag',
      what: 'Players write to you from the game, and you answer them on the SUPPORT page.',
      old: 'Only the new game has the page: players of older versions cannot write to you.',
    },
    reserved_names: {
      title: 'RESERVED NAMES',
      type: 'flag',
      what: 'Names with admin, support, official, staff, owner or wolf arena, also look-alikes, are refused.',
      old: 'A player with such a name cannot go online until he picks another name.',
    },
    room_pass: {
      title: 'ROOM PASS',
      type: 'flag',
      what: 'wa-match makes matches only while this is on: its room links carry a pass. Off: no new match there.',
      old: CF_ONLY,
    },
    match_open: {
      title: 'NEW ONLINE MATCHES',
      type: 'flag',
      what: 'OFF: no new match in the new game, free or paid: NOT AVAILABLE RIGHT NOW. Running ones go on.',
      old: 'The Godot versions play phone to phone: nothing changes for them.',
    },
    bay_open: {
      title: 'MONSOON BAY ONLINE',
      type: 'flag',
      what: 'MONSOON BAY looks for real players first and offers the match against bots after 20 seconds.',
      old: 'Turn on only once our own match server has the map open (MATCH_MAPS with 3). Off: bots at once.',
    },
    match_friends_only: {
      title: 'FRIENDS ONLY IN MATCHMAKING',
      type: 'flag',
      what: 'Quick matches obey DUEL CHALLENGES FROM: FRIENDS meets friends only, NOBODY cannot search.',
      old: 'Only the new game sends it; Godot versions search as before. A BLOCKED list always counts.',
    },
    paid_same_app: {
      title: 'PAID ROOMS: SAME APP ONLY',
      type: 'flag',
      what: 'A Godot phone cannot join a paid room of the Unity game. The other way is always refused.',
      old: 'Godot versions send no app: their rooms, and rooms made before this, count as the Godot game\'s.',
    },
    match_integrity_refuse: {
      title: 'REFUSE RE-SIGNED GAMES',
      type: 'flag',
      what: 'A game that reports a signature that is not ours gets no quick match and no custom room.',
      old: 'Only a game that sends the report is refused; paid rooms too, once games send it there.',
    },
    relay_exact_subs: {
      title: 'RELAY: NO WIDE LISTENING',
      type: 'flag',
      what: 'A phone may listen with a wildcard only as the games do: cards, room cards, its own letters.',
      old: 'Every game version listens only so, the new game too: nothing changes for them.',
    },
    relay_replay_check: {
      title: 'RELAY: NO REPEATED LOGIN',
      type: 'flag',
      what: 'A relay login whose signed time was used before, or is 5 minutes behind the newest, is refused.',
      old: 'Every login of the games signs a new time: phones sign in as before.',
    },
    relay_signed_door: {
      title: 'RELAY: SIGNED LINES ONLY',
      type: 'flag',
      what: 'The relay opens a line only when its request brings the account\'s sign-in, as the new game does.',
      old: 'Versions up to 1.14.1 bring none: with it on they get no line. Turn on once the new game is out.',
    },
    match_host: {
      title: 'MATCH SERVER',
      type: 'choice',
      options: [['cf', 'CLOUDFLARE'], ['node', 'OWN MACHINE']],
      what: 'Where new matches are made. Running matches, lobbies and started paid rooms stay where they are.',
      old: SERVER_SIDE,
    },
    net_stats: {
      title: 'ROUND-TRIP COUNTS',
      type: 'flag',
      what: 'wa-match counts round trips by Cloudflare data centre and day. Nothing of a player is kept.',
      old: CF_ONLY,
    },
    paid_rtt_cap_ms: {
      title: 'PAID ROOM LAG LIMIT',
      type: 'int',
      min: 0,
      max: 1000,
      unit: 'ms',
      zero: 'off',
      what: 'A paid room keeps out round trips over this; not full in 60 s, it is called off. 0: off. Plan: 150.',
      old: CF_ONLY,
    },
  };
  const OLD_PACKS = ['c10', 'c100', 'c500', 'c1000'];

  // A setting's value in words (a receipt, the audit log).
  function settingPlain(key, v) {
    if (v === null || v === undefined) return '-';
    if (key === 'features') return FEATURES.map(([k, t]) => `${t} ${v[k] === false ? 'OFF' : 'ON'}`).join(', ');
    if (key === 'packs') return Array.isArray(v) ? v.map((p) => `${p.id}: ${num(p.coins)} coins for ${rupees(p.inr)}`).join('; ') : '-';
    if (Array.isArray(v)) return v.map(num).join(', ');
    if (typeof v === 'number') return v === 0 && SET[key] && SET[key].zero ? `0 (${SET[key].zero})` : num(v);
    const choice = SET[key] && SET[key].options && SET[key].options.find(([o]) => o === v);
    if (choice) return choice[1];
    if (typeof v === 'string') return v === '' ? '(empty)' : v;
    if (typeof v === 'boolean') return v ? 'ON' : 'OFF';
    return JSON.stringify(v);
  }

  // A setting's value as the page shows it.
  function settingView(key, v, m) {
    if (m.type === 'text' || m.type === 'url') return h('div.set-text', { cls: v ? '' : 'none', text: v || m.empty });
    if (m.type === 'features') return h('div.pills', null, FEATURES.map(([k, t]) => pill(t, { off: v[k] === false, ico: v[k] === false ? 'x' : 'check', sr: v[k] === false ? ' off' : ' on' })));
    if (m.type === 'packs' && Array.isArray(v)) return h('div.pills', null, v.map((p) => pill(p.id, { sub: `${num(p.coins)} coins · ${rupees(p.inr)}` })));
    if (m.type === 'list' && Array.isArray(v)) return h('div.pills', null, v.map((n) => h('span.pill', null, icon(m.unit), h('b', { text: num(n) }))));
    if (m.type === 'int') return h('div.set-num', null, num(v), m.unit ? h('small', { text: ` ${m.unit}` }) : null, v === 0 && m.zero ? h('small', { text: ` · ${m.zero}` }) : null);
    if (m.type === 'flag') return h('div.pills', null, pill(v === true ? 'ON' : 'OFF', { off: v !== true, ico: v === true ? 'check' : 'x' }));
    return h('div.set-text', { text: settingPlain(key, v) });
  }

  async function pageSettings(view, params) {
    const d = await api('GET', 'settings');
    if (!view.live()) return;
    const byKey = new Map(d.list.map((s) => [s.key, s]));
    const known = new Set(GROUPS.flatMap(([, keys]) => keys));
    const groups = GROUPS.map(([title, keys]) => [title, keys.filter((k) => byKey.has(k))]);
    const rest = d.list.filter((s) => !known.has(s.key)).map((s) => s.key);
    if (rest.length) groups.push(['OTHER', rest]);
    view.show(
      // (the server reads the settings at least every 30 s; a game asks again every 5 minutes while
      // its lobby shows: src/config.js SETTINGS_TTL, scripts/server_api.gd CFG_REFRESH_S)
      h('p.lede', null, 'No game update needed: the server follows a change within a minute, phones within 5 minutes.', ' ', 'CHANGE says what old games do.'),
      groups.filter(([, keys]) => keys.length).map(([title, keys]) => h('section.section', null, sectionHead(title), h('div.sets', null, keys.map((k) => settingRow(byKey.get(k)))))),
    );
    const key = params.get('key');
    const row = key && Object.hasOwn(SET, key) ? document.getElementById(`set-${key}`) : null;
    if (row && !view.soft) {
      row.scrollIntoView({ block: 'center' });
      const b = row.querySelector('button');
      if (b) setTimeout(() => b.focus({ preventScroll: true }), 0);
    }
  }

  function settingRow(s) {
    const m = SET[s.key] || { title: s.key.toUpperCase(), type: 'json', what: '' };
    const on = s.key === 'maintenance' && !!s.value;
    // (packs saved before the API refused them: admin/src/runtime.js cheapPack)
    const cheap = m.type === 'packs' && Array.isArray(s.value) && s.value.some((p) => Number(p.inr) < p.coins);
    const change = h('button.btn.btn-sm', { type: 'button', 'aria-label': `Change ${m.title}` }, 'CHANGE');
    change.addEventListener('click', () => settingSheet(s, m));
    // (a setting at its default says nothing more: only a changed one has its CHANGED and who did
    // it; what old games do comes with CHANGE)
    let meta = null;
    if (s.bad) meta = `Not valid, so the default is used: ${settingPlain(s.key, s.def)}.`;
    else if (s.stored) meta = `Default: ${settingPlain(s.key, s.def)} · changed by ${s.by || '-'}${s.at ? `, ${when(s.at)}` : ''}`;
    return h(
      'div.set',
      { id: `set-${s.key}`, cls: s.bad ? 'bad-set' : on || cheap ? 'hot-set' : '' },
      h('h3.set-title', null, m.title, s.bad ? badge('NOT VALID', 'bad') : on ? badge('ON', 'bad') : cheap ? badge('WITHDRAW OFF', 'bad') : s.stored ? badge('CHANGED', 'info') : null),
      change,
      h('p.set-what', { text: m.what }),
      cheap ? h('div.msg.msg-bad', null, icon('alert'), h('span', { text: 'A pack sells a coin for less than ₹1: every phone has turned WITHDRAW off.' })) : null,
      h('div.set-now', null, settingView(s.key, s.value, m)),
      meta ? h('p.set-meta', { text: meta }) : null,
    );
  }

  // The editor of one setting: {field (with setErr), read() -> the value (a Problem when not right)}.
  function editorFor(s, m) {
    const v = s.value;
    if (m.type === 'text' || m.type === 'url') {
      const url = m.type === 'url';
      const input = textInput({ value: v, maxLength: m.max, inputMode: url ? 'url' : null, autocapitalize: url ? 'none' : null, enterKeyHint: 'done' });
      const count = h('span.count-line');
      const empty = h('button.btn.btn-ghost.btn-sm', { type: 'button', text: 'EMPTY IT', hidden: !v });
      const paint = () => {
        count.textContent = `${[...input.value].length} / ${m.max}`;
        empty.hidden = !input.value;
      };
      paint();
      input.addEventListener('input', paint);
      empty.addEventListener('click', () => {
        input.value = '';
        paint();
        input.focus();
      });
      const f = field(url ? 'NEW ADDRESS' : 'NEW TEXT', input, { hint: `${m.empty}.`, after: h('div.field-row', null, empty, count) });
      return {
        field: f,
        read() {
          const t = input.value.trim();
          if (url && t && !/^https:\S+$/i.test(t)) throw new Problem('An https address, or leave it empty.', f);
          return t;
        },
      };
    }
    if (m.type === 'int') {
      const input = numInput({ value: String(v), maxLength: 7, enterKeyHint: 'done' });
      const range = `A whole number from ${num(m.min)} to ${num(m.max)}.`;
      const f = field(`NEW VALUE${m.unit ? ` (${m.unit.toUpperCase()})` : ''}`, input, { hint: range });
      return {
        field: f,
        read() {
          const n = intOf(input.value, m.min, m.max);
          if (n === null) throw new Problem(rangeErr(input.value, m.min, m.max), f);
          return n;
        },
      };
    }
    if (m.type === 'list') {
      const input = textInput({ value: v.join(', '), placeholder: 'e.g. 5, 10, 20', enterKeyHint: 'done' });
      const preview = h('div.pills', { 'aria-hidden': 'true' });
      const parts = () => input.value.split(/[\s,]+/).filter(Boolean);
      const paint = () => preview.replaceChildren(...parts().map((p) => (/^[0-9]{1,6}$/.test(p) ? h('span.pill', null, icon(m.unit), h('b', { text: num(Number(p)) })) : h('span.pill.off', null, h('b', { text: p })))));
      paint();
      input.addEventListener('input', paint);
      const f = field(m.label || 'NEW AMOUNTS', input, { hint: m.hint || `Up to 8 different whole numbers from 1 to ${num(100000)}, with commas.`, after: preview });
      return {
        field: f,
        read() {
          const ps = parts();
          if (!ps.length) throw new Problem('Type at least one amount.', f);
          if (ps.some((p) => !/^[0-9]{1,6}$/.test(p))) throw new Problem('Whole numbers only, with commas between them.', f);
          const ns = ps.map(Number);
          if (ns.length > 8) throw new Problem('At most 8 amounts.', f);
          if (ns.some((n) => n < 1 || n > 100000)) throw new Problem(`Each amount from 1 to ${num(100000)}.`, f);
          if (new Set(ns).size !== ns.length) throw new Problem('Each amount only once.', f);
          return ns.sort((x, y) => x - y);
        },
      };
    }
    if (m.type === 'flag') {
      const r = switchRow(m.title, '', v === true);
      return { field: group('SWITCH', h('div', null, r.el)), read: () => r.input.checked };
    }
    if (m.type === 'choice') {
      const box = selectBox(m.options, v);
      return { field: field('NEW VALUE', box), read: () => box.value };
    }
    if (m.type === 'features') {
      const rows = FEATURES.map(([k, t, sub]) => [k, switchRow(t, sub, v[k] !== false)]);
      const g = group('SWITCHES', h('div', null, rows.map(([, r]) => r.el)));
      return { field: g, read: () => Object.fromEntries(rows.map(([k, r]) => [k, r.input.checked])) };
    }
    if (m.type === 'packs') {
      const list = h('div.packs-ed');
      const add = h('button.btn.btn-sm', { type: 'button' }, icon('plus'), 'ADD A PACK');
      const rows = [];
      const paint = () => {
        add.hidden = rows.length >= 8;
      };
      const addRow = (p) => {
        const id = textInput({ value: p.id || '', maxLength: 12, autocapitalize: 'none' });
        const coins = numInput({ value: p.coins === undefined ? '' : String(p.coins), maxLength: 7 });
        const inr = textInput({ value: p.inr || '', maxLength: 9, inputMode: 'decimal' });
        const fId = field('ID', id);
        const fCoins = field('COINS', coins);
        const fInr = field('PRICE ₹', inr);
        const del = h('button.icon-btn', { type: 'button', title: 'Remove this pack', 'aria-label': 'Remove this pack' }, icon('trash'));
        const row = { el: h('div.pack-ed', null, fId, fCoins, fInr, del, fId.err, fCoins.err, fInr.err), id, coins, inr, fId, fCoins, fInr };
        del.addEventListener('click', () => {
          rows.splice(rows.indexOf(row), 1);
          row.el.remove();
          paint();
        });
        rows.push(row);
        list.append(row.el);
        paint();
        return row;
      };
      for (const p of v) addRow(p);
      add.addEventListener('click', () => addRow({}).id.focus());
      const g = group('PACKS', h('div', null, list, h('div.btns.packs-add', null, add)), {
        hint: 'Up to 8 packs. Id: a-z and 0-9, up to 12. Price in rupees, e.g. 50 or 12.50.',
      });
      return {
        field: g,
        read() {
          if (!rows.length) throw new Problem('At least one pack.', g);
          const seen = new Set();
          return rows.map((r) => {
            const id = r.id.value.trim().toLowerCase();
            if (!/^[a-z0-9]{1,12}$/.test(id)) throw new Problem('Only a-z and 0-9, up to 12.', r.fId);
            if (OLD_PACKS.includes(id)) throw new Problem('An id of the old games: use another one.', r.fId);
            if (seen.has(id)) throw new Problem('This id is used twice.', r.fId);
            seen.add(id);
            const c = intOf(r.coins.value, 1, 1000000);
            if (c === null) throw new Problem(`1 to ${num(1000000)}.`, r.fCoins);
            const p = r.inr.value.trim();
            if (!/^[0-9]{1,6}(\.[0-9]{1,2})?$/.test(p) || Number(p) < 1 || Number(p) > 100000) throw new Problem('₹1 to ₹1,00,000.', r.fInr);
            if (Number(p) < c) throw new Problem('A coin costs ₹1 or more: with a cheaper one every phone turns WITHDRAW off.', r.fInr);
            return { id, coins: c, inr: p };
          });
        },
      };
    }
    const input = textInput({ value: JSON.stringify(v) });
    const f = field('NEW VALUE (JSON)', input);
    return {
      field: f,
      read() {
        try {
          return JSON.parse(input.value);
        } catch {
          throw new Problem('Not valid JSON.', f);
        }
      },
    };
  }

  // What the games do with a setting, above all those that do not read it (1.13.0 and older read
  // none): said in its CHANGE sheet, at once and again before YES, not on every row of SETTINGS.
  const oldLine = (m) => h('p.set-old', null, icon('phone'), h('span', { text: m.old }));

  // Another value came in since this page was loaded: nothing was saved, and the page shows what is there now.
  function settingChanged(e, sheet) {
    if (!(e instanceof ApiError) || e.status !== 409 || e.body.err !== 'changed') return false;
    sheet.close(true);
    route(true);
    toast(errText(e), 'bad');
    return true;
  }

  // CHANGE: the editor, then NOW and NEW, then YES.
  function settingSheet(s, m) {
    const ed = editorFor(s, m);
    const note = textInput({ maxLength: 120, enterKeyHint: 'done' });
    const fNote = field('NOTE FOR THE AUDIT LOG', note, { opt: 'OPTIONAL' });
    // (a choice is changed back by choosing: the server keeps when, src/match.js AFTER A SWITCH)
    const reset = s.stored && m.type !== 'choice' ? h('button.btn.btn-ghost.btn-sm', { type: 'button' }, icon('refund'), 'RESET TO DEFAULT') : null;
    const now = (v) => h('div', null, h('span.lbl', { text: 'NOW' }), settingView(s.key, v, m));
    changeSheet({
      title: m.title,
      key: `set:${s.key}`,
      fresh: true,
      top: [h('p.help', { text: m.what }), h('div.diff', null, now(s.value)), m.old && oldLine(m)],
      fields: [ed.field, fNote, reset ? h('div.btns', null, reset) : null],
      submit: 'REVIEW',
      focus: ed.field.querySelector('input:not([type=checkbox])'),
      check() {
        const value = ed.read();
        const reason = note.value.trim();
        if (!s.bad && settingPlain(s.key, value) === settingPlain(s.key, s.value)) throw new Problem('Nothing to save: that is the value now.', ed.field);
        const closes = s.key === 'maintenance' && !!value && !s.value;
        const opens = s.key === 'maintenance' && !value && !!s.value;
        const review = [h('div.diff', null, now(s.value), h('div.new', null, h('span.lbl', { text: 'NEW' }), settingView(s.key, value, m)))];
        if (closes) review.push(h('div.msg.msg-bad', null, icon('alert'), h('span', { text: 'Coins and new online matches close within a minute. Matches under way go on.' })));
        // (the server opens them within a minute; a phone in a maintenance asks again every minute)
        if (opens) review.push(h('div.msg.msg-good', null, icon('check'), h('span', { text: 'Coins and online matches open again within 2 minutes.' })));
        if (m.old) review.push(oldLine(m));
        if (reason) review.push(h('p.help', { text: `Note: ${reason}` }));
        return { payload: { key: s.key, value, was: s.value, reason }, sig: JSON.stringify([value, reason]), review, yes: 'YES, SAVE', danger: closes };
      },
      run: (p, op) => api('POST', 'settings', { ...p, op }),
      fieldOf: { value: ed.field, reason: fNote },
      conflict: settingChanged,
      done(r) {
        route(true);
        if (r.other) return `${m.title} was saved, and changed since: look at its value now.`;
        return r.again ? 'Saved already: nothing more changed.' : `${m.title} saved. Phones follow within 5 minutes.`;
      },
    });
    if (reset) reset.addEventListener('click', () => resetSheet(s, m));
  }

  function resetSheet(s, m) {
    changeSheet({
      title: `RESET ${m.title}`,
      oneStep: true,
      key: `reset:${s.key}`,
      fresh: true,
      top: [h('div.diff', null, h('div', null, h('span.lbl', { text: 'NOW' }), settingView(s.key, s.value, m)), h('div.new', null, h('span.lbl', { text: 'DEFAULT' }), settingView(s.key, s.def, m)))],
      submit: 'YES, RESET',
      check: () => ({ payload: { key: s.key, was: s.value }, sig: '' }),
      run: (p, op) => api('POST', 'settings/reset', { ...p, op }),
      conflict: settingChanged,
      done(r) {
        route(true);
        if (r.other) return `${m.title} was reset, and changed since: look at its value now.`;
        return `${m.title} is back to its default.`;
      },
    });
  }

  // ---------------------------------------------------------------- ADMIN
  async function pageAdmin(view) {
    const [me, ss, tf] = await Promise.all([api('GET', 'me'), api('GET', 'sessions'), api('GET', 'totp')]);
    if (!view.live()) return;
    state.expires = me.expires;
    const everywhere = button('LOG OUT EVERYWHERE', 'logout', 'btn-soft-bad', logoutAllSheet);
    view.show(
      h(
        'div.grid.grid-2',
        null,
        h(
          'div.stack',
          null,
          card(
            'YOU',
            'user',
            kv([
              ['NAME', me.user],
              ['THIS LOGIN ENDS', `${when(me.expires)} at the latest, or after 2 hours without use`],
              ['FAILED LOGINS', `${num(ss.fails)} in the last hour (all names)`],
              ['LOGINS LOCKED', ss.locked ? `Yes, until ${when(ss.locked)} (too many wrong passwords)` : 'No'],
            ]),
            h('div.btns', null, button('LOG OUT', 'logout', '', logOut), h('a.btn', { href: '#/log' }, icon('log'), 'AUDIT LOG')),
          ),
          totpCard(tf),
          passwordCard(),
        ),
        h(
          'div.stack',
          null,
          card(
            'YOUR LOGINS',
            'monitor',
            h('p.help', { text: 'Every browser logged in with your name. END logs one out.' }),
            h('div.rows', null, ss.list.map(sessionRow)),
            h('div.btns', null, everywhere),
          ),
        ),
      ),
    );
  }

  function sessionRow(s) {
    const phone = /android|iphone|ipad|mobile/i.test(s.agent || '');
    const name = s.agent || 'A browser';
    const el = h(
      'div.session',
      null,
      icon(phone ? 'phone' : 'monitor'),
      h('div', null, h('div.name', null, name, s.current ? [' ', badge('THIS ONE', 'info')] : null), h('div.meta', { text: `Logged in ${when(s.created)} · used ${ago(s.seen)} · ends ${when(s.expires)}` })),
    );
    if (!s.current) {
      const end = h('button.btn.btn-sm', { type: 'button', 'aria-label': `End the login of ${name}` }, 'END');
      end.addEventListener('click', async () => {
        if (end.disabled) return;
        end.disabled = true;
        end.classList.add('busy');
        try {
          await api('POST', 'sessions/end', { sid: s.sid });
          el.replaceChildren(icon('check'), h('div.meta', { text: `${name}: ended.` }));
          toast('That login has ended.');
        } catch (e) {
          end.disabled = false;
          end.classList.remove('busy');
          if (!isAuthEnd(e)) toast(errText(e), 'bad');
        }
      });
      el.append(end);
    }
    return el;
  }

  function logoutAllSheet() {
    changeSheet({
      title: 'LOG OUT EVERYWHERE',
      danger: true,
      oneStep: true,
      key: 'logout_all',
      fresh: true,
      top: [h('p.help', { text: 'Logs you out on every phone and computer, this one too.' })],
      submit: 'YES, LOG OUT EVERYWHERE',
      check: () => ({ payload: {}, sig: '' }),
      run: () => api('POST', 'logout_all', {}),
      done() {
        loggedOut('You are logged out everywhere.');
        return null;
      },
    });
  }

  // TWO-STEP LOGIN (GET totp): on or off, TURN ON / TURN OFF. Both ask for the password again.
  function totpCard(t) {
    let text = 'Not set up on the server yet (the secret ADMIN_TOTP_KEY).';
    if (t.on) text = t.ready ? 'Every login asks for the code from your authenticator app after the password.' : 'Codes cannot be checked now: the server has no usable ADMIN_TOTP_KEY.';
    else if (t.ready) text = 'Turn it on: every login then also asks for a code from an app on your phone.';
    let act = null;
    if (t.on && t.ready) act = button('TURN OFF', 'power', 'btn-soft-bad', totpOffSheet);
    else if (!t.on && t.ready) act = button('TURN ON', 'lock', 'btn-primary', totpOnSheet);
    return card(
      'TWO-STEP LOGIN',
      'lock',
      kv([['STATE', t.on ? `ON since ${when(t.at)}` : 'OFF']]),
      h('p.help', { text }),
      act ? h('div.btns', null, act) : null,
    );
  }

  // TURN ON: the password again (POST password/check), then the new key (POST totp/start, shown
  // this once), then the first code from the app (POST totp/on).
  function totpOnSheet() {
    const s = openSheet('TURN ON TWO-STEP LOGIN');
    const msg = msgBox();
    const cancel = h('button.btn.btn-ghost', { type: 'button', text: 'CANCEL' });
    cancel.addEventListener('click', () => s.close());
    const pw = pwInput('current-password');
    const fPw = field('YOUR PASSWORD', pw);
    const code = numInput({ autocomplete: 'one-time-code', maxLength: 7, enterKeyHint: 'go' });
    const fCode = field('CODE FROM THE APP', code, { hint: 'The 6 digits the app shows for Wolf Arena Admin.' });
    let next = h('button.btn.btn-primary', { type: 'submit', text: 'NEXT' });
    let stage = 1;
    s.body.replaceChildren(h('p.help', { text: 'First your password, then a key for your authenticator app.' }), fPw, msg.el);
    s.foot.replaceChildren(cancel, next);
    pw.focus();
    s.form.addEventListener('submit', async (ev) => {
      ev.preventDefault();
      if (s.busy) return;
      msg.clear();
      if (stage === 1) {
        if (!pw.value) return fPw.setErr('Type your password.');
        s.setBusy(true, next);
        try {
          await api('POST', 'password/check', { password: pw.value });
          const k = await api('POST', 'totp/start', {});
          pw.value = '';
          stage = 2;
          next = h('button.btn.btn-primary', { type: 'submit', text: 'TURN ON' });
          s.body.replaceChildren(
            h('p.help', { text: 'In your authenticator app: add an account, enter a setup key.' }),
            kv([
              ['ACCOUNT', 'Wolf Arena Admin'],
              ['KEY (TIME BASED)', copyBox(k.key, 'the key')],
              ['OR THIS LINK', copyBox(k.uri, 'the link')],
            ]),
            h('p.help', { text: 'The key shows only this once: add it to the app now.' }),
            fCode,
            h('p.help', { text: 'TURN ON also ends your logins on other phones and computers.' }),
            msg.el,
          );
          s.foot.replaceChildren(cancel, next);
          code.focus();
        } catch (e) {
          if (!isAuthEnd(e)) fPw.setErr(errText(e));
        } finally {
          s.setBusy(false, next);
        }
        return undefined;
      }
      if (!code.value.trim()) return fCode.setErr('Type the code from the app.');
      s.setBusy(true, next);
      try {
        const r = await api('POST', 'totp/on', { code: code.value.trim() });
        s.close(true);
        toast(`Two-step login is on: every login asks for a code.${r.ended > 0 ? ` ${plural(r.ended, 'other login', 'other logins')} ended.` : ''}`);
        route(true);
      } catch (e) {
        code.value = '';
        if (!isAuthEnd(e)) fCode.setErr(errText(e));
        s.setBusy(false, next);
      }
      return undefined;
    });
  }

  // TURN OFF: the password again and a code from the app (POST password/check, POST totp/off).
  function totpOffSheet() {
    const s = openSheet('TURN OFF TWO-STEP LOGIN', { danger: true });
    const msg = msgBox();
    const cancel = h('button.btn.btn-ghost', { type: 'button', text: 'CANCEL' });
    cancel.addEventListener('click', () => s.close());
    const pw = pwInput('current-password');
    const fPw = field('YOUR PASSWORD', pw);
    const code = numInput({ autocomplete: 'one-time-code', maxLength: 7, enterKeyHint: 'go' });
    const fCode = field('CODE FROM THE APP', code);
    const yes = h('button.btn.btn-danger', { type: 'submit', text: 'YES, TURN OFF' });
    s.body.replaceChildren(h('p.help', { text: 'Then the password alone logs in again.' }), fPw, fCode, msg.el);
    s.foot.replaceChildren(cancel, yes);
    pw.focus();
    s.form.addEventListener('submit', async (ev) => {
      ev.preventDefault();
      if (s.busy) return undefined;
      msg.clear();
      if (!pw.value) return fPw.setErr('Type your password.');
      if (!code.value.trim()) return fCode.setErr('Type the code from the app.');
      s.setBusy(true, yes);
      try {
        await api('POST', 'password/check', { password: pw.value });
      } catch (e) {
        s.setBusy(false, yes);
        if (!isAuthEnd(e)) fPw.setErr(errText(e));
        return undefined;
      }
      try {
        await api('POST', 'totp/off', { code: code.value.trim() });
        s.close(true);
        toast('Two-step login is off.');
        route(true);
      } catch (e) {
        code.value = '';
        s.setBusy(false, yes);
        if (!isAuthEnd(e)) fCode.setErr(errText(e));
      }
      return undefined;
    });
  }

  function passwordCard() {
    const now = pwInput('current-password');
    const pw1 = pwInput('new-password');
    const pw2 = pwInput('new-password');
    const fNow = field('CURRENT PASSWORD', now);
    const f1 = field('NEW PASSWORD', pw1, { hint: 'At least 12 characters. A few words work well. Not your name.' });
    const f2 = field('NEW PASSWORD AGAIN', pw2);
    const btn = h('button.btn.btn-primary', { type: 'submit' }, icon('key'), 'CHANGE PASSWORD');
    const form = h('form.form', { noValidate: true }, fNow, f1, f2, h('div.btns', null, btn));
    const lock = (on) => {
      for (const c of [now, pw1, pw2, btn]) c.disabled = on;
      btn.classList.toggle('busy', on);
    };
    const fail = (f, text) => {
      f.setErr(text);
      f.querySelector('input').focus();
    };
    form.addEventListener('submit', async (ev) => {
      ev.preventDefault();
      if (btn.disabled) return;
      for (const f of [fNow, f1, f2]) f.setErr('');
      if (!now.value) return fail(fNow, 'Type the current password.');
      if ([...pw1.value].length < 12) return fail(f1, 'At least 12 characters.');
      if (pw1.value !== pw2.value) return fail(f2, 'This is not the same as the new password.');
      lock(true);
      try {
        await api('POST', 'password/check', { password: now.value });
      } catch (e) {
        lock(false);
        if (!isAuthEnd(e)) fail(fNow, errText(e));
        return undefined;
      }
      try {
        await api('POST', 'password', { password: pw1.value });
        for (const c of [now, pw1, pw2]) c.value = '';
        toast('Password changed. Your other logins have ended.');
        route(true);
      } catch (e) {
        if (!isAuthEnd(e)) fail(f1, errText(e));
      } finally {
        lock(false);
      }
      return undefined;
    });
    return card('CHANGE PASSWORD', 'key', form);
  }

  // ---------------------------------------------------------------- AUDIT LOG
  const ACTIONS = [
    ['bonus_all', 'BONUS TO ALL'],
    ['coins_add', 'ADD coins'],
    ['coins_minus', 'MINUS coins'],
    ['order_credit', 'Order CREDITED'],
    ['order_settled', 'Order SETTLED WITH ADD'],
    ['order_upi_refunded', 'Order REFUNDED BY UPI'],
    ['order_same_utr', 'ONE BANK REFERENCE ON TWO ORDERS'],
    ['withdrawal_claimed', 'I AM PAYING THIS NOW'],
    ['withdrawal_paid', 'Withdrawal PAID'],
    ['withdrawal_bounced', 'Withdrawal BOUNCED'],
    ['withdrawal_rejected', 'Withdrawal REJECTED'],
    ['block', 'BLOCK'],
    ['unblock', 'UNBLOCK'],
    ['delete', 'DELETE'],
    ['room_refund', 'FORCE REFUND'],
    ['cup_make', 'NEW CUP'],
    ['cup_off', 'CUP CALLED OFF'],
    ['cup_out', 'TAKEN OUT OF A CUP'],
    ['cup_hold', 'PRIZE HELD'],
    ['cup_free', 'PRIZE LET GO'],
    ['cup_pay', 'CUP PRIZES PAID'],
    ['gift_back', 'GIFT REVERSED'],
    ['gift_block', 'GIFT SWITCHES'],
    ['setting', 'Setting changed'],
    ['setting_reset', 'Setting reset'],
    ['password', 'Password changed'],
    ['totp_setup', 'Two-step login: new key shown'],
    ['totp_on', 'Two-step login ON'],
    ['totp_off', 'Two-step login OFF'],
    ['totp_void', 'Two-step login reset'],
    ['code_wrong', 'Wrong login code'],
    ['login', 'Logged in'],
    ['logout', 'Logged out'],
    ['logout_all', 'Logged out everywhere'],
    ['session_end', 'Ended a login'],
    ['reports_clear', 'NO VIOLATION'],
    ['reports_ban', 'BAN'],
    ['bans_lift', 'Ban LIFTED'],
    ['support_answer', 'Support ticket ANSWERED'],
    ['support_close', 'Support ticket CLOSED'],
    ['crash_state', 'Crash state'],
  ];
  const ACTION_TEXT = Object.fromEntries(ACTIONS);
  const ACTION_LOOK = {
    bonus_all: ['gift', 'money'],
    coins_add: ['plus', 'money'],
    coins_minus: ['minus', 'money'],
    order_credit: ['coin', 'money'],
    order_settled: ['check', 'money'],
    order_upi_refunded: ['refund', 'good'],
    order_same_utr: ['alert', 'bad'],
    withdrawal_claimed: ['withdraw', 'info'],
    withdrawal_paid: ['check', 'good'],
    withdrawal_bounced: ['refund', 'bad'],
    withdrawal_rejected: ['x', 'bad'],
    block: ['block', 'bad'],
    unblock: ['unlock', 'good'],
    delete: ['trash', 'bad'],
    room_refund: ['refund', 'money'],
    cup_make: ['cup', ''],
    cup_off: ['refund', 'money'],
    cup_out: ['block', ''],
    cup_hold: ['lock', 'money'],
    cup_free: ['unlock', 'money'],
    cup_pay: ['cup', 'money'],
    gift_back: ['refund', 'money'],
    gift_block: ['toggle', 'info'],
    setting: ['settings', 'info'],
    setting_reset: ['settings', 'info'],
    password: ['key', 'info'],
    totp_setup: ['lock', 'info'],
    totp_on: ['lock', 'good'],
    totp_off: ['unlock', 'bad'],
    totp_void: ['unlock', 'bad'],
    code_wrong: ['alert', 'bad'],
    login: ['lock', ''],
    logout: ['logout', ''],
    logout_all: ['logout', 'bad'],
    session_end: ['logout', ''],
    reports_clear: ['check', 'good'],
    reports_ban: ['block', 'bad'],
    bans_lift: ['unlock', 'good'],
    support_answer: ['chat', 'info'],
    support_close: ['check', ''],
    crash_state: ['alert', 'info'],
  };
  const DETAIL_KEYS = {
    name: 'Player',
    wallet: 'Wallet',
    amount: 'Amount',
    deposit: 'COINS',
    winning: 'DIAMONDS',
    state: 'State',
    upi: 'UPI',
    player: 'Player',
    back_to: 'DIAMONDS back to',
    accounts: 'Players',
    total: 'Total',
    once: 'Only once',
    room: 'Room',
    code: 'Code',
    fee: 'Fee',
    players: 'Players',
    coins_back: 'Entry fees back',
    cup: 'Cup',
    cid: 'Its page',
    start: 'Start',
    entry: 'Entry',
    house: 'The game\'s part, %',
    least: 'Least players',
    most: 'Places',
    prize: 'Prize',
    agent: 'Browser',
    sid: 'Login',
    created: 'Joined',
    paid_coins: 'Coins bought',
    withdrawals_rejected: 'Withdrawals rejected',
    written_off: 'Written off',
    in_room: 'In a room',
    reports: 'Reports',
    days: 'Length',
    ends: 'Ends',
    ban_reason: 'For',
    kind: 'Kind',
    ban: 'Ban id',
    given: 'Given',
    told: 'Reports cleared',
    crash: 'Crash',
    fixed_in: 'Fixed in code',
    back_again: 'Was BACK AGAIN',
    note: 'Note',
    gift: 'Gift',
    taken_from: 'Taken from',
    given_to: 'Given to',
    to: 'COINS went to',
    inr: 'Paid',
    coins: 'COINS',
    utr: 'UTR',
    other: 'Other order',
    other_player: 'Other player',
    adds: 'ADDs of this amount since the order',
    paid_at: 'Payment came',
    until: 'Goes back by itself',
    paid: 'Was paid',
    ticket: 'Ticket',
    topic: 'About',
    closed: 'Closed with it',
    answered: 'Had an answer',
  };
  const WD_WORD = { requested: 'WAITING', paid: 'PAID', rejected: 'REJECTED' };
  // the state of an order or a withdrawal in the words of its own page
  function stateWord(l, st, isAfter) {
    if (l.action === 'withdrawal_bounced' && isAfter) return 'BOUNCED';
    if (l.action.startsWith('withdrawal_')) return WD_WORD[st] || st;
    return l.action.startsWith('order_') && ORDER_LOOK[st] ? ORDER_LOOK[st][0] : plain(st);
  }

  function plain(v) {
    if (v === null || v === undefined) return '-';
    if (typeof v === 'number') return num(v);
    if (typeof v === 'boolean') return v ? 'yes' : 'no';
    if (typeof v === 'string') return v || '(empty)';
    if (Array.isArray(v)) return v.map(plain).join(', ');
    return Object.entries(v)
      .map(([k, x]) => `${DETAIL_KEYS[k] || k} ${plain(x)}`)
      .join(', ');
  }

  function detailList(l) {
    const d = l.detail || {};
    const isSetting = l.action === 'setting' || l.action === 'setting_reset';
    if (isSetting && 'after' in d) {
      return h('ul.facts', null, h('li', null, 'Value ', h('b', { text: `${settingPlain(l.target, d.before)} → ${settingPlain(l.target, d.after)}` })));
    }
    if (l.action === 'gift_back' && d.gift && d.taken_from && d.given_to) {
      const side = (x) => [who(x.id, x.name), `: ${num(x.before)} → ${num(x.after)} COINS`];
      return h(
        'ul.facts',
        null,
        h('li.fact-a', null, 'Gift ', h('b', null, who(d.gift.from), ' → ', who(d.gift.to), `: ${num(d.gift.amount)} COINS, ${when(d.gift.at)}`)),
        h('li', null, 'Given back ', h('b', { text: `${num(d.amount)} COINS` })),
        h('li.fact-a', null, 'Taken from ', h('b', null, side(d.taken_from))),
        h('li.fact-a', null, 'Given to ', h('b', null, side(d.given_to))),
      );
    }
    if (l.action === 'gift_block' && 'after' in d) {
      return h('ul.facts', null, h('li', null, 'Player ', h('b', { text: d.name || '-' })), h('li', null, 'Switches ', h('b', { text: `${giftSwitchText(d.before)} → ${giftSwitchText(d.after)}` })));
    }
    const rows = [];
    const player = typeof d.player === 'string' && ID_RE.test(d.player) ? d.player : '';
    for (const [k, v] of Object.entries(d)) {
      if (v === null || v === undefined || v === '') continue;
      // (one line for who it is about, with the name on it; where an order's COINS went only when
      // that is another account: the one RESTORE COINS moved the player to)
      if ((k === 'name' && player) || (k === 'to' && v === player) || (k === 'adds' && v === 0)) continue;
      if (k === 'until' && !v.before && !v.after) continue;
      let text;
      if (k === 'player' && player) text = who(v, d.to && d.to !== v ? undefined : d.name);
      else if (k === 'to') text = who(v, d.name);
      else if (k === 'other') text = h('a.mono.ref', { href: hrefOf('tx', { tab: 'orders', q: v }), text: v });
      else if (k === 'other_player') text = who(v);
      else if (k === 'ticket') text = h('a.ref', { href: ticketHref(v), text: `#${v}` });
      else if (k === 'topic') text = TOPIC_TEXT[v] || v;
      else if (k === 'cid') text = h('a.ref', { href: cupHref(v), text: 'OPEN' });
      else if (k === 'start') text = when(v);
      else if (k === 'kind' && CUP_KIND[v]) text = CUP_KIND[v];
      else if (k === 'inr') text = rupees(v);
      else if (k === 'paid_at') text = when(v);
      else if (k === 'until') text = v.before === v.after ? when(v.after) : [v.before, v.after].map((x) => (x ? when(x) : 'never')).join(' → ');
      else if (k === 'paid' && v.at) text = `by ${v.by || '-'}, ${when(v.at)}${v.note ? `: ${v.note}` : ''}`;
      else if (k === 'state' && typeof v === 'object' && 'before' in v && 'after' in v) text = `${stateWord(l, v.before)} → ${stateWord(l, v.after, true)}`;
      else if (k === 'wallet') text = v === 'winning' ? 'DIAMONDS (WINNING)' : 'COINS (DEPOSIT)';
      else if (k === 'once') text = v ? 'yes' : 'no';
      else if (k === 'created' || k === 'given') text = when(v);
      // (a ban: its end in unix s, 0 for good; its length in days; its reason; whose it was)
      else if (k === 'ends' && typeof v === 'number') text = v === 0 ? 'never: for good' : when(v * 1000);
      else if (k === 'days' && typeof v === 'number') text = v === 0 ? 'for good' : plural(v, 'day', 'days');
      else if (k === 'ban_reason' && typeof v === 'string') text = reasonText(v);
      else if (k === 'kind' && l.action === 'bans_lift') text = v === 'auto' ? 'automatic' : 'given here';
      else if (v && typeof v === 'object' && !Array.isArray(v) && 'before' in v && 'after' in v) text = `${plain(v.before)} → ${plain(v.after)}`;
      else if (k === 'back_to' && typeof v === 'string' && ID_RE.test(v)) text = v === player ? who(v, d.name) : who(v);
      else text = plain(v);
      rows.push(h('li', { cls: text instanceof Element && text.matches('a') ? 'fact-a' : '' }, `${DETAIL_KEYS[k] || k} `, h('b', null, text)));
    }
    return rows.length ? h('ul.facts', null, rows) : null;
  }

  function targetOf(l) {
    if (!l.target) return null;
    if (ID_RE.test(l.target)) return who(l.target, l.name === undefined ? null : l.name);
    if (l.action === 'setting' || l.action === 'setting_reset') return h('a.ref', { href: hrefOf('settings', { key: Object.hasOwn(SET, l.target) ? l.target : '' }), text: (SET[l.target] || { title: l.target }).title });
    // (a room, a withdrawal: its coin moves; an order: its row in COIN ORDERS)
    if (l.action === 'room_refund' || l.action.startsWith('withdrawal_')) return h('a.mono.ref', { href: hrefOf('tx', { ref: l.target }), text: l.target });
    if (l.action === 'cup_make' || l.action === 'cup_off' || l.action === 'cup_pay') return h('a.mono.ref', { href: cupHref(l.target), text: l.target });
    if (l.action.startsWith('order_')) return h('a.mono.ref', { href: hrefOf('tx', { tab: 'orders', q: l.target }), text: l.target });
    if (l.action === 'crash_state' && HASH_RE.test(l.target)) return h('a.mono.ref', { href: crashHref(l.target), text: l.target });
    return h('span.mono.dim', { text: l.target });
  }

  // full: the day too (a list that is not under day headings)
  function logRow(l, full) {
    const [ico, tone] = ACTION_LOOK[l.action] || ['info', ''];
    return h(
      'div.row.logrow',
      null,
      h('span.log-ico', { cls: tone ? `t-${tone}` : '' }, icon(ico)),
      h('div.log-title', null, h('span', { text: ACTION_TEXT[l.action] || l.action }), targetOf(l)),
      h('div.meta', null, `${full ? when(l.at) : timeOf(l.at)} by `, h('b', { text: l.user })),
      l.reason ? h('div.log-why', { text: `Reason: ${l.reason}` }) : null,
      detailList(l),
    );
  }

  async function pageLog(view, params) {
    const f = {
      action: ACTIONS.some(([k]) => k === params.get('action')) ? params.get('action') : '',
      target: /^[0-9A-Za-z_.-]{1,64}$/.test(params.get('target') || '') ? params.get('target') : '',
    };
    const first = await api('GET', 'log', f);
    if (!view.live()) return;
    const action = selectBox([['', 'EVERY ACTION'], ...ACTIONS], f.action);
    const target = textInput({ value: f.target, maxLength: 64, placeholder: 'A player id, WA…, WD…, a room, a setting', enterKeyHint: 'search' });
    const fTarget = field('ON', target);
    const form = h(
      'form.filters.filters-2',
      { noValidate: true, role: 'search' },
      field('ACTION', action),
      fTarget,
      h('div.btns', null, h('button.btn.btn-primary', { type: 'submit' }, icon('search'), 'SEARCH'), f.action || f.target ? h('a.btn.btn-ghost', { href: '#/log', text: 'CLEAR' }) : null),
    );
    form.addEventListener('submit', (ev) => {
      ev.preventDefault();
      const t = target.value.trim();
      if (t && !/^[0-9A-Za-z_.-]{1,64}$/.test(t)) {
        fTarget.setErr('An id: letters, digits and _ . - only.');
        target.focus();
        return;
      }
      go(hrefOf('log', { action: action.value, target: t }));
    });
    action.addEventListener('change', () => form.requestSubmit());
    const [list, more] = pager({
      first,
      more: (before) => api('GET', 'log', { ...f, before }),
      row: (l) => logRow(l, false),
      group: (l) => dayOf(l.at),
      groupHead: (l) => h('h2.day', { text: dayLabel(l.at) }),
      empty: emptyBox('log', 'NOTHING HERE', f.action || f.target ? 'Change the search.' : ''),
    });
    view.show(h('p.lede', { text: 'Every change and login in this panel, newest first. The panel never edits or deletes it.' }), form, list, more);
  }

  // ---------------------------------------------------------------- REPORTS
  // REPORT A PLAYER (README.txt REPORTS; the API: src/reports.js): the players other players
  // reported, what the server's referee saw in their matches, their bans; NO VIOLATION, BAN and
  // LIFT. A report's words and the chat lines its reporter copied are a player's text: put in as
  // text, like every name here.
  const REPORT_TABS = [
    ['needs', 'NEEDS YOU'],
    ['auto', 'AUTOMATIC'],
    ['all', 'ALL'],
  ];
  const REPORTS_LEDE = {
    needs: 'Reported players with reports that wait for you, the newest report first.',
    auto: 'Reported players whose reports the server decided by itself.',
    all: 'Every reported player, the newest report first. A report is kept 90 days.',
  };
  // the reasons, in the words of the game's REPORT sheet (the server's REPORT_REASONS)
  const REASON_TEXT = {
    cheat: 'CHEATING OR HACKS',
    abuse_chat: 'ABUSIVE CHAT',
    abuse_voice: 'ABUSIVE VOICE CHAT',
    name: 'OFFENSIVE NAME',
    leaving: 'QUITTING MATCHES ON PURPOSE',
    other: 'SOMETHING ELSE',
  };
  const reasonText = (r) => REASON_TEXT[r] || r;
  // a report: WAITING for you, or what its reporter reads in MY REPORTS
  const REPORT_LOOK = { open: ['WAITING', 'warm'], owner: ['WAITING', 'warm'], action: ['ACTION TAKEN', 'good'], clear: ['NO VIOLATION FOUND', 'info'], closed: ['CLOSED', ''] };
  const waits = (r) => r.state === 'open' || r.state === 'owner';
  // where the reporter was
  const CTX_TEXT = { match: 'after a match', room: 'in a room', history: 'from HISTORY', card: 'from a player card', chat: 'from the chat' };
  // the automatic check (src/reportcheck.js); in shadow it only says what it would do
  const VERDICT_LOOK = { ban: ['BAN', 'bad'], clear: ['CLEAR', 'good'], unsure: ['UNSURE', 'warm'], nodata: ['TOO FEW MATCHES', ''] };
  const verdictWord = (v) => (VERDICT_LOOK[v] || [v])[0];
  // why a report waits for you: the rule that sent it here (the server's why)
  const WAITS = {
    kind: 'The server never decides this kind of report: you do.',
    off: 'The automatic check is off (the REPORT_RULES secret).',
    weight: 'It does not count, so the server left it to you.',
    shadow: 'The check runs in shadow: it shows what it would do and leaves it to you.',
    breaker: 'The AIM breaker was on: no automatic ban then.',
    reporters: 'The check said BAN, but too few players who count reported it.',
    many: 'The check found nothing, but many players reported it.',
    banned: 'A ban held already.',
    paid: 'They were in a paid room: no automatic ban during it.',
    held: 'The automatic ban was held back: a ban, a paid room or the breaker came first.',
    nodata: 'Too few refereed matches to check.',
    unsure: 'The check could not say: neither a ban nor a clear.',
    leave: 'Not cleared: too few refereed matches, or they left too many of them.',
    error: 'The automatic check failed: the logs of wa-api say why.',
  };
  // what a ban here does: the ticket of an online match of the new game reads it; the Godot
  // versions ask for no ticket, so only BLOCK keeps their players out
  const BAN_SCOPE = ['A ban here stops online matches in the new game only.', 'For players of the Godot versions (1.14.1 and older), use BLOCK on PLAYERS.'];
  // a ban's length (the server's BAN_DAYS; 0: for good)
  const BAN_LENGTHS = [
    ['1', '1 DAY'],
    ['3', '3 DAYS'],
    ['7', '7 DAYS'],
    ['30', '30 DAYS'],
    ['0', 'FOR GOOD'],
  ];
  // what the referee counts in a match (match/src/core/anticheat.js): of a kind's events, how many
  // look like aim help; a FLAG: enough of them (in one match the referee's flag; in the check the
  // pooled one)
  const AIM_KINDS = [
    ['r', 'R', 'FAST REACTIONS', 'REACT'],
    ['s', 'S', 'SNAPS', 'SNAP'],
    ['h', 'H', 'HEADSHOTS', 'HEAD'],
    ['a', 'A', 'LONG-RANGE HITS', 'LONG'],
  ];
  const IST_DAY_RE = /^\d{4}-\d{2}-\d{2}$/;

  const reportHref = (id) => `#/report/${encodeURIComponent(id)}`;
  // the end of a ban (unix s; 0: for good)
  const endText = (s) => (s === 0 ? 'for good' : `${s * 1000 > Date.now() ? 'until' : 'ended'} ${when(s * 1000)}`);
  // the latest end of the bans that hold now (unix s; 0: for good; null: none holds)
  function banEnd(ends) {
    const e = ends.filter((v) => typeof v === 'number');
    return !e.length ? null : e.includes(0) ? 0 : Math.max(...e);
  }

  function bannerBox(tone, ico, title, lines) {
    return h('div.banner', { cls: `banner-${tone}` }, icon(ico), h('div.banner-body', null, h('b', { text: title }), lines.map((t) => h('p', { text: t }))));
  }

  // someone decided first (409 "state"): the page shows what is true now
  function decidedMeanwhile(e, s) {
    if (!(e instanceof ApiError) || e.status !== 409 || e.body.err !== 'state') return false;
    s.close(true);
    toast(errText(e), 'bad');
    route(true);
    return true;
  }

  async function pageReports(view, params) {
    const v = REPORT_TABS.some(([k]) => k === params.get('view')) ? params.get('view') : 'needs';
    const first = await api('GET', 'reports', { view: v });
    if (!view.live()) return;
    const [list, more] = pager({
      first,
      more: (after) => api('GET', 'reports', { view: v, after }),
      row: reportedRow,
      empty: emptyBox('alert', v === 'needs' ? 'NOTHING WAITS FOR YOU' : 'NOBODY HERE', ''),
    });
    view.show(
      h(
        'nav.seg',
        { 'aria-label': 'Reported players' },
        REPORT_TABS.map(([k, label]) =>
          h(
            'a.seg-a',
            { href: hrefOf('reports', { view: k === 'needs' ? '' : k }), cls: k === v ? 'on' : '', 'aria-current': k === v ? 'page' : null },
            label,
            k === 'needs' && first.needs ? h('span.seg-n', { text: num(first.needs) }) : null,
          ),
        ),
      ),
      h('p.lede', { text: REPORTS_LEDE[v] }),
      list,
      more,
      h('p.help.more', { text: BAN_SCOPE.join(' ') }),
    );
  }

  // one reported player of the list (a link to his page)
  function reportedRow(x) {
    const gone = x.state === null;
    const name = gone ? `deleted player ${short(x.target)}` : x.name || '(no name)';
    const ban = banEnd([x.auto_ban, x.owner_ban]);
    const counts = Object.entries(x.counts || {})
      .sort((m, n) => n[1] - m[1])
      .map(([r, n]) => `${num(n)} ${reasonText(r)}`);
    return h(
      'a.row.orow',
      { href: reportHref(x.target) },
      h(
        'div.who',
        null,
        avatar(x.target, gone ? '' : x.name),
        h('div', null, h('div.name.one', { text: name }), h('div.meta', null, h('span.mono', { text: short(x.target) }), h('span.dotsep', { text: `reported ${ago(x.last)}` }))),
      ),
      h('div.cell-r', null, x.waiting ? badge(`${num(x.waiting)} WAITING`, 'warm') : null, ban !== null ? [' ', badge('BANNED', 'bad')] : null),
      h(
        'div.o-meta.meta',
        null,
        counts.join(' · '),
        h('span.dotsep', { text: `${plural(x.reporters, 'reporter', 'reporters')} (${num(x.weighted)} count)` }),
        x.verdict ? h('span.dotsep', { text: `check said ${verdictWord(x.verdict)}` }) : null,
        ban !== null ? h('span.dotsep', { text: `banned ${endText(ban)}` }) : null,
      ),
    );
  }

  let reportTab = { id: '', key: '' };

  async function pageReport(view, params, id) {
    if (!ID_RE.test(id)) throw new ApiError(400, { msg: 'That is not a player id (32 characters 0-9 a-f).' });
    const d = await api('GET', 'report', { target: id });
    if (!view.live()) return;
    const a = d.account;
    const name = a ? a.name || '(no name)' : `deleted player ${short(id)}`;
    view.title('REPORT', name);
    const reload = () => route(true);
    const chipOf = () => playerChip({ id, name });
    const bans = [...d.bans.auto.map((b) => ({ ...b, kind: 'auto' })), ...d.bans.owner.map((b) => ({ ...b, kind: 'owner' }))].sort((x, y) => y.at - x.at);
    const ban = banEnd(bans.filter((b) => b.holds).map((b) => b.until));
    const banners = [];
    if (!a) banners.push(bannerBox('bad', 'trash', 'DELETED', ['This account is not there any more.', 'If its phone comes back, it has the same id: a ban given here holds.']));
    if (d.breaker) banners.push(bannerBox('info', 'power', 'AIM BREAKER ON', [`Until ${when(d.breaker)}, AIM only kicks: too many players were banned for it at once.`]));
    if (d.shadow) banners.push(bannerBox('info', 'eye', 'SHADOW', ['The automatic check only says what it would do (WOULD BAN, WOULD CLEAR): you decide.']));

    const hero = h(
      'section.card.hero',
      null,
      avatar(id, a ? a.name : '', true),
      h(
        'div.hero-text',
        null,
        h('h2.hero-name', { text: name }),
        h('div.hero-badges', null, stateBadge(a ? a.state : 'deleted'), ban !== null ? badge('BANNED', 'bad') : null, d.paid ? badge('IN A PAID ROOM NOW', 'warm') : null),
        h(
          'p.meta',
          null,
          plural(d.total, 'report', 'reports'),
          d.waiting ? h('span.dotsep', { text: `${num(d.waiting)} waiting` }) : null,
          ban !== null ? h('span.dotsep', { text: `banned ${endText(ban)}` }) : null,
        ),
        copyBox(id, 'the player id'),
        h('div.btns', null, h('a.btn.btn-sm', { href: userHref(id) }, icon('user'), 'PLAYER PAGE')),
      ),
    );
    const acts = [];
    if (d.waiting) acts.push(button('NO VIOLATION', 'check', '', () => clearSheet(d, chipOf, reload)));
    acts.push(button('BAN', 'block', 'btn-soft-bad', () => banSheet(d, chipOf, reload)));
    const main = [hero, h('div.acts', null, acts)];
    if (d.paid) main.push(paidLine(d.paid));
    main.push(h('p.help', { text: BAN_SCOPE.join(' ') }), checkCard(d));

    const items = [
      {
        key: 'reports',
        text: 'REPORTS',
        n: d.total,
        build: () =>
          h(
            'div.stack',
            null,
            h('p.help', { text: 'A report COUNTS when the server saw both players in a match and the reporter is trusted.' }),
            rowsOf(d.reports, reportRow, emptyBox('alert', 'NO REPORTS', 'Nobody reported this player in the last 90 days.')),
            d.total > d.reports.length ? h('p.help', { text: `Showing the newest ${num(d.reports.length)}.` }) : null,
          ),
      },
      { key: 'matches', text: 'MATCHES', n: d.matches.length, build: () => matchesTab(d) },
      { key: 'bans', text: 'BANS', n: bans.length, build: () => rowsOf(bans, (b) => banRow(b, d, chipOf, reload), emptyBox('block', 'NO BANS', 'None automatic, none given here.')) },
      {
        key: 'log',
        text: 'DECISIONS',
        n: d.log.length,
        build: () => [
          rowsOf(d.log, (l) => logRow({ ...l, target: id, name: a ? a.name : null }, true), emptyBox('log', 'NO DECISION YET', 'NO VIOLATION, BAN and LIFT made here show here.')),
          h('div.more', null, h('a.btn.btn-sm', { href: hrefOf('log', { target: id }) }, icon('log'), 'ALL OF THEM IN THE AUDIT LOG')),
        ],
      },
    ];
    const startKey = reportTab.id === id ? reportTab.key : 'reports';
    const tabs = tabsBox('Reports of this player', items, startKey, (k) => {
      reportTab = { id, key: k };
    });
    view.show(...banners, h('div.player', null, h('div.player-main', null, main), h('div.player-side', null, tabs)));
  }

  // a live paid entry: an automatic ban waits for its end; one given here leaves that room as it is (his
  // fee is paid, so his seat stays his: ../../src/match.js ticket, ../../src/challenges.js A BANNED
  // PLAYER). FORCE REFUND ends the room: nobody wins, and a match under way pays nobody. BLOCK refuses
  // every coin action (WITHDRAW, GIFT, another paid room) and every new ticket
  const paidLine = (tid) =>
    h(
      'div.warn-line',
      null,
      icon('alert'),
      h(
        'div',
        null,
        'IN A PAID ROOM NOW: a ban does not stop this match, and a prize they win stays theirs. ',
        'To stop it: FORCE REFUND on ROOMS (every fee goes back). BLOCK stops their WITHDRAW too. ',
        h('a.mono.ref', { href: hrefOf('tx', { ref: tid }), text: tid }),
        h('div.btns', null, h('a.btn.btn-sm', { href: hrefOf('rooms', { state: 'running' }) }, icon('rooms'), 'RUNNING ROOMS')),
      ),
    );

  // one report: who, why, where, the words and copied lines as typed, and what became of it
  function reportRow(r) {
    const [st, tone] = REPORT_LOOK[r.state] || [r.state, ''];
    const place = r.ctx_id && !IST_DAY_RE.test(r.ctx_id) ? r.ctx_id : '';
    return h(
      'div.room',
      null,
      h('div.room-top', null, h('span.name', null, who(r.reporter, r.reporter_name || undefined)), badge(st, tone)),
      h(
        'div.meta',
        null,
        h('b', { text: reasonText(r.reason) }),
        h('span.dotsep', { text: when(r.at) }),
        h('span.dotsep', { text: CTX_TEXT[r.ctx] || r.ctx }),
        place ? [h('span.dotsep'), r.ctx === 'room' ? h('a.mono.ref', { href: hrefOf('tx', { ref: place }), text: place }) : h('span.mono', { text: place })] : null,
      ),
      h('div', null, badge(r.seen ? 'SEEN TOGETHER' : 'NOT SEEN TOGETHER', r.seen ? 'info' : ''), ' ', badge(r.weight ? 'COUNTS' : 'DOES NOT COUNT', r.weight ? 'info' : '')),
      r.words ? h('p.log-why', { text: `“${r.words}”` }) : null,
      r.lines.length
        ? [h('div.meta', { text: 'Copied by the reporter: the server cannot check chat.' }), h('div.entries', null, r.lines.map((t) => h('div.entry', null, h('span.log-why', { text: t }))))]
        : null,
      waits(r) ? (r.why ? h('p.help', { text: WAITS[r.why] || r.why }) : null) : h('div.meta', { text: outcomeOf(r) }),
    );
  }

  function outcomeOf(r) {
    if (r.state === 'closed') return `Closed ${when(r.decided)}: nobody decided it in time.`;
    const by = r.decider === 'auto' ? 'the server' : r.decider || '-';
    return `Decided by ${by}, ${when(r.decided)}${r.shown > Date.now() ? `; the reporter reads it from ${when(r.shown)}` : ''}.`;
  }

  // the sums of matches: of each kind, the events that look like aim help, of all of them
  function sumsBox(s, flags) {
    return h(
      'div.room-nums',
      null,
      fig('MATCHES', num(s.matches)),
      AIM_KINDS.map(([k, K, label]) => fig(label, [`${num(s[k][1])} of ${num(s[k][0])}`, flags && flags[K] ? [' ', badge('FLAG', 'bad')] : null])),
      fig('LEFT', num(s.left)),
    );
  }

  function checkCard(d) {
    const c = d.check;
    if (!c) return card('THE AUTOMATIC CHECK', 'spark', h('p.help', { text: 'No check yet: the server checks a CHEATING report that counts.' }));
    const [word, tone] = VERDICT_LOOK[c.verdict] || [c.verdict, ''];
    const would = d.shadow && (c.verdict === 'ban' || c.verdict === 'clear');
    const x = c.detail || {};
    return card(
      'THE AUTOMATIC CHECK',
      'spark',
      h('div.room-top', null, badge(would ? `WOULD ${word}` : word, tone), h('span.meta', { text: `${when(c.at)} · ${plural(c.matches, 'match', 'matches')}` })),
      x.r ? sumsBox(x, x.flags) : null,
      x.since ? h('p.help', { text: `Only matches after ${when(x.since)}: their newest ban, or the AIM breaker.` }) : null,
      would ? h('p.help', { text: 'In shadow: nothing happens by itself, the reports wait for you.' }) : null,
    );
  }

  function matchesTab(d) {
    if (!d.matches.length) return rowsOf([], null, emptyBox('rooms', 'NO REFEREED MATCHES', 'Only matches the server referees leave data: not relay, P2P or LAN ones.'));
    return h(
      'div.stack',
      null,
      h('section.card', null, h('div.card-head', null, h('h2.card-title', { text: 'THEIR NEWEST REFEREED MATCHES' })), h('div.card-body', null, sumsBox(d.sums, null))),
      h('p.help', { text: AIM_KINDS.map(([, , label, abbr]) => `${abbr}: ${label}`).join(' · ') }),
      rowsOf(d.matches, matchRow, null),
    );
  }

  // one refereed match: each kind's events that look like aim help, of all of them; a red mark:
  // the referee's flag
  function matchRow(m) {
    return h(
      'div.row.orow',
      null,
      h('div', null, h('div.name.mono.one', { text: m.room }), h('div.meta', { text: AIM_KINDS.map(([k, , , abbr]) => `${abbr} ${num(m[k][1])}/${num(m[k][0])}`).join(' · ') })),
      h('div.cell-r', null, AIM_KINDS.filter(([, K]) => m.flags[K]).map(([, , , abbr]) => [badge(abbr, 'bad'), ' ']), m.left ? badge('LEFT', 'warm') : null),
      h('div.o-meta.meta', { text: when(m.at) }),
    );
  }

  // one ban: the server's (the referee's kicks and AIM, match_actions) or one given here
  function banRow(b, d, chipOf, reload) {
    const auto = b.kind === 'auto';
    return h(
      'div.room',
      null,
      h('div.room-top', null, h('span.name', { text: auto ? `AUTOMATIC: ${b.reason}` : reasonText(b.reason) }), b.lifted ? badge('LIFTED', '') : b.holds ? badge('HOLDS NOW', 'bad') : badge('ENDED', '')),
      h('div.meta', null, auto ? `Ban ${num(b.level)} by the server` : `By ${b.admin}`, h('span.dotsep', { text: when(b.at) }), h('span.dotsep', { text: endText(b.until) })),
      auto && b.evidence ? h('div.log-why', { text: b.evidence }) : null,
      !auto && b.note ? h('div.log-why', { text: `Note: ${b.note}` }) : null,
      !auto && b.lifted ? h('div.meta', { text: `Lifted by ${b.lifted_by}, ${when(b.lifted_at)}` }) : null,
      b.lifted ? null : h('div.btns', null, button('LIFT', 'unlock', 'btn-sm', () => liftSheet(d, b, chipOf, reload))),
    );
  }

  function clearSheet(d, chipOf, reload) {
    const note = textInput({ maxLength: 120, enterKeyHint: 'done' });
    const fNote = field('NOTE', note, { opt: 'OPTIONAL', hint: 'Kept in the audit log.' });
    changeSheet({
      title: 'NO VIOLATION',
      oneStep: true,
      key: `clear:${d.target}`,
      fresh: true,
      top: [
        chipOf(),
        h(
          'ul.note-list',
          null,
          h('li', { text: `${plural(d.waiting, 'waiting report', 'waiting reports')}: NO VIOLATION FOUND.` }),
          h('li', { text: 'Their reporters read it in MY REPORTS at once. The reported player is never told.' }),
          h('li', { text: 'A reporter whose reports you often clear stops counting.' }),
          h('li', { text: 'No ban changes: LIFT is on BANS.' }),
        ),
      ],
      fields: [fNote],
      submit: 'YES, NO VIOLATION',
      check: () => ({ payload: { target: d.target, note: note.value.trim() }, sig: note.value.trim() }),
      run: (p, op) => api('POST', 'reports/clear', { ...p, op }),
      fieldOf: { note: fNote },
      conflict: decidedMeanwhile,
      done(r) {
        reload();
        return r.again ? 'Done already: nothing more changed.' : `${plural(r.reports, 'report reads', 'reports read')} NO VIOLATION FOUND now.`;
      },
    });
  }

  // BAN: the length, the reason their game shows, the owner's note; then what will happen, then YES
  function banSheet(d, chipOf, reload) {
    const most = (list) => {
      const n = {};
      for (const r of list) n[r.reason] = (n[r.reason] || 0) + 1;
      return Object.keys(n).sort((x, y) => n[y] - n[x])[0];
    };
    const len = choice('LENGTH', BAN_LENGTHS, '1');
    const why = choice('REASON (THEIR GAME SHOWS IT)', Object.entries(REASON_TEXT), most(d.reports.filter(waits)) || most(d.reports) || 'other');
    const note = textInput({ maxLength: 120, enterKeyHint: 'done' });
    const fNote = field('NOTE', note, { hint: 'Why you ban them. Kept in the audit log; the player never reads it.' });
    changeSheet({
      title: 'BAN FROM ONLINE MATCHES',
      danger: true,
      key: `ban:${d.target}`,
      top: [chipOf(), d.paid ? paidLine(d.paid) : null],
      fields: [len.el, why.el, fNote],
      submit: 'REVIEW',
      check() {
        const n = note.value.trim();
        if (!n) throw new Problem('Write a note: why you ban them.', fNote);
        const days = Number(len.value);
        const p = { target: d.target, days, reason: why.value, note: n };
        return {
          payload: p,
          sig: JSON.stringify(p),
          yes: 'YES, BAN',
          danger: true,
          review: [
            chipOf(),
            h(
              'div.receipt',
              null,
              h('div.receipt-big', { cls: 'minus' }, icon('block'), days ? plural(days, 'DAY', 'DAYS') : 'FOR GOOD', h('small', { text: 'NO ONLINE MATCHES' })),
              h(
                'dl',
                null,
                h('dt', { text: 'ENDS' }),
                h('dd', { text: days ? when(Date.now() + days * DAY_MS) : 'Never' }),
                h('dt', { text: 'REASON' }),
                h('dd', { text: reasonText(p.reason) }),
                h('dt', { text: 'REPORTS' }),
                h('dd', { text: d.waiting ? `${plural(d.waiting, 'waiting report', 'waiting reports')}: ACTION TAKEN` : 'None waits.' }),
              ),
            ),
            d.paid ? paidLine(d.paid) : null,
            h('p.help', { text: BAN_SCOPE.join(' ') }),
          ],
        };
      },
      run: (p, op) => api('POST', 'reports/ban', { ...p, op }),
      fieldOf: { note: fNote },
      done(r) {
        reload();
        if (r.again) return r.lifted ? 'That ban was given, and lifted since: press BAN again to ban once more.' : 'Banned already: nothing more changed.';
        const told = r.reports ? ` ${plural(r.reports, 'report reads', 'reports read')} ACTION TAKEN now.` : '';
        return `Banned ${r.until ? `until ${when(r.until * 1000)}` : 'for good'}.${told}`;
      },
    });
  }

  function liftSheet(d, b, chipOf, reload) {
    const auto = b.kind === 'auto';
    const tell = switchRow('TELL THE REPORTERS NO VIOLATION', 'The reports this ban decided then read NO VIOLATION FOUND. Reports another ban decided stay.', false);
    const note = textInput({ maxLength: 120, enterKeyHint: 'done' });
    const fNote = field('NOTE', note, { opt: 'OPTIONAL', hint: 'Kept in the audit log.' });
    changeSheet({
      title: 'LIFT THIS BAN',
      oneStep: true,
      key: `lift:${b.kind}:${b.id}`,
      top: [
        chipOf(),
        h(
          'div.receipt',
          null,
          h(
            'dl',
            null,
            h('dt', { text: 'BAN' }),
            h('dd', { text: auto ? `AUTOMATIC: ${b.reason}` : `GIVEN HERE: ${reasonText(b.reason)}` }),
            h('dt', { text: 'GIVEN' }),
            h('dd', { text: when(b.at) }),
            h('dt', { text: 'ENDS' }),
            h('dd', { text: b.until ? when(b.until * 1000) : 'Never' }),
          ),
        ),
        h(
          'ul.note-list',
          null,
          h('li', { text: 'Their next online match is allowed at once, unless another ban holds.' }),
          auto ? h('li', { text: 'A lifted automatic ban counts for nothing in the length of a later one.' }) : null,
        ),
      ],
      fields: [tell.el, fNote],
      submit: 'YES, LIFT',
      check() {
        const p = { target: d.target, kind: b.kind, id: b.id, tell: tell.input.checked, note: note.value.trim() };
        return { payload: p, sig: JSON.stringify(p) };
      },
      run: (p, op) => api('POST', 'bans/lift', { ...p, op }),
      fieldOf: { note: fNote },
      conflict: decidedMeanwhile,
      done(r) {
        // (the same BAN again is a new one now)
        opDone(`ban:${d.target}`);
        reload();
        if (r.again) return 'Lifted already: nothing more changed.';
        return r.told ? `Lifted. ${plural(r.told, 'report reads', 'reports read')} NO VIOLATION FOUND now.` : 'Lifted.';
      },
    });
  }

  // ---------------------------------------------------------------- CRASHES
  // The crash reports of the Unity game, which wa-diag keeps in a database of its own (old Godot
  // games send none). Every field of a report comes from an address anyone can send to: like
  // everything else here it goes into the page as text only, never as markup.
  const CRASH_TABS = [
    ['new', 'NEW'],
    ['all', 'ALL'],
    ['fixed', 'FIXED'],
    ['ignored', 'IGNORED'],
  ];
  const CRASH_LOOK = { new: ['NEW', 'bad'], fixed: ['FIXED', 'good'], ignored: ['IGNORED', ''] };
  const CRASH_KIND = {
    exception: 'Script error',
    crash: 'Crash',
    native: 'Native crash',
    anr: 'Froze (ANR)',
    oom: 'Out of memory',
    killed: 'Closed by Android',
    start_fail: 'Did not start',
  };
  const HASH_RE = /^[0-9a-f]{16}$/;
  const CODE_MAX = 1000000;
  const crashHref = (hash) => `#/crash/${encodeURIComponent(hash)}`;
  const crashBadge = (st) => badge(...(CRASH_LOOK[st] || [st, '']));
  const kindText = (k) => CRASH_KIND[k] || k;
  const crashName = (g) => g.type || kindText(g.kind);
  const stateText = (g) => (g.state === 'fixed' ? `FIXED in code ${g.fixed_in}` : (CRASH_LOOK[g.state] || [g.state])[0]);
  // a tab's number: the server counts up to 10,001
  const countText = (n) => (n > 10000 ? '10,000+' : num(n));
  const linesBox = (list) => h('ol.crash-lines', null, list.map((t) => h('li', { text: t })));

  const crashOff = () => emptyBox('alert', 'CRASH SERVER NOT SET UP', 'The crash database is not connected to this panel yet.');

  async function pageCrashes(view, params) {
    const v = CRASH_TABS.some(([k]) => k === params.get('view')) ? params.get('view') : 'new';
    const first = await api('GET', 'crashes', { view: v });
    if (!view.live()) return;
    if (first.off) {
      view.show(crashOff());
      return;
    }
    const c = { ...first.counts, all: first.counts.new + first.counts.fixed + first.counts.ignored };
    const [list, more] = pager({
      first,
      more: (after) => api('GET', 'crashes', { view: v, after }),
      row: crashRow,
      empty: emptyBox(v === 'new' ? 'check' : 'alert', 'NO CRASHES HERE', v === 'new' ? 'Nothing new to look at.' : ''),
    });
    view.show(
      h(
        'nav.seg',
        { 'aria-label': 'Crashes by state' },
        CRASH_TABS.map(([k, label]) => h('a.seg-a', { href: hrefOf('crashes', { view: k === 'new' ? '' : k }), cls: k === v ? 'on' : '', 'aria-current': k === v ? 'page' : null }, label, h('span.seg-n', { text: countText(c[k]) }))),
      ),
      h('p.lede', { text: 'Crash reports from the Unity game, the most in the last 7 days first.' }),
      h('p.help', { text: 'Counts are lower bounds (per-address daily caps).' }),
      list,
      more,
    );
  }

  function crashRow(g) {
    return h(
      'a.row.crow',
      { href: crashHref(g.hash) },
      h('div.c-what', null, h('div.name', { text: crashName(g) }), h('div.meta.mono', { text: g.top || '-' })),
      h('div.cell-r', null, h('div.c-week', { text: num(g.week) }), h('div.meta', { text: 'in 7 days' })),
      h(
        'div.c-meta.meta',
        null,
        crashBadge(g.state),
        g.back ? [' ', badge('BACK AGAIN', 'bad')] : null,
        h('span.dotsep', { text: kindText(g.kind) }),
        h('span.dotsep', { text: `${num(g.total)} in all` }),
        h('span.dotsep', { text: `first ${dateOf(g.first_at)}` }),
        h('span.dotsep', { text: `last ${when(g.last_at)}` }),
        h('span.dotsep', { text: `code ${(g.codes.length ? g.codes : [g.last_code]).join(', ')}` }),
        g.state === 'fixed' ? h('span.dotsep', { text: `fixed in ${g.fixed_in}` }) : null,
      ),
    );
  }

  async function pageCrash(view, params, id) {
    if (!HASH_RE.test(id)) throw new ApiError(400, { msg: 'That is not a crash id (16 characters 0-9 a-f).' });
    const d = await api('GET', 'crash', { hash: id });
    if (!view.live()) return;
    if (d.off) {
      view.show(crashOff());
      return;
    }
    const g = d.group;
    view.title('CRASH', crashName(g));
    const reload = () => route(true);
    const hero = h(
      'section.card.hero',
      null,
      h(
        'div.hero-text',
        null,
        h('h2.hero-name', { text: crashName(g) }),
        h('div.hero-badges', null, crashBadge(g.state), g.back ? badge('BACK AGAIN', 'bad') : null, badge(kindText(g.kind), 'info')),
        h('div.meta.mono', { text: g.top || '-' }),
      ),
    );
    const about = card(
      'THIS CRASH',
      'info',
      kv([
        ['REPORTS', `${num(g.total)} in all`],
        ['FIRST SEEN', `${when(g.first_at)}, code ${g.first_code}`],
        ['LAST SEEN', `${when(g.last_at)}, code ${g.last_code}`],
        ['STATE', stateText(g)],
        ['NOTE', g.note || h('span.dim', { text: 'No note' })],
        ['ID', h('span.mono', { text: g.hash })],
      ]),
      h('p.help', { text: 'Counts are lower bounds (per-address daily caps).' }),
      h('div.btns', null, button('CHANGE STATE', 'settings', 'btn-sm', () => crashSheet(g, reload))),
    );
    const days = card(
      'LAST 30 DAYS',
      'calendar',
      d.days.length ? kv(d.days.map((x) => [dayText(x.day), plural(x.n, 'report', 'reports')])) : h('p.help', { text: 'No reports in the last 30 days.' }),
    );
    const codes = card(
      'BY VERSION',
      'tag',
      d.codes.length
        ? kv(d.codes.map((x) => [`CODE ${x.code}`, `${plural(x.n, 'report', 'reports')}, ${x.first === x.last ? dayText(x.first) : `${dayText(x.first)} to ${dayText(x.last)}`}`]))
        : h('p.help', { text: 'No counts kept (they go after 90 days).' }),
    );
    const sample = (s, i) =>
      h(
        'section.card',
        null,
        h('div.card-head', null, h('h2.card-title', { text: `REPORT ${i + 1} OF ${d.samples.length}` }), h('span.meta', { text: when(s.got) })),
        h(
          'div.card-body',
          null,
          kv([
            ['GAME', `v${s.ver}, code ${s.code}`],
            ['PHONE', s.model],
            ['ANDROID', `${s.os}, API ${s.api}`],
            ['GRAPHICS', s.gfx],
            ['MEMORY', `${num(s.mem)} MB`],
            ['SCENE', s.scene],
            ['PHONE CLOCK', when(s.at)],
            s.reason ? ['ANDROID SAID', s.reason] : null,
          ]),
          s.frames.length ? [h('div.lbl', { text: 'TOP FRAMES' }), linesBox(s.frames)] : null,
          s.log.length ? [h('div.lbl', { text: `LAST LOG LINES (${s.log.length})` }), linesBox(s.log)] : null,
        ),
      );
    view.show(
      h(
        'div.player',
        null,
        h('div.player-main', null, hero, about, days, codes),
        h(
          'div.player-side',
          null,
          sectionHead('REPORTS KEPT', h('span.meta', { text: 'A few whole reports, the newest first' })),
          d.samples.length ? h('div.stack', null, d.samples.map(sample)) : emptyBox('info', 'NO REPORT KEPT', 'Whole reports go after 30 days.'),
          d.log.length ? [sectionHead('CHANGES'), rowsOf(d.log, (l) => logRow({ ...l, target: '' }, true), null)] : null,
        ),
      ),
    );
  }

  // NEW, FIXED in a versionCode (a report from it or a later one makes it NEW again, BACK AGAIN),
  // or IGNORED (still counted, never in NEW); a note.
  function crashSheet(g, after) {
    const state = choice(
      'STATE',
      [
        ['new', 'NEW', 'Shown under NEW'],
        ['fixed', 'FIXED', 'NEW again if it comes from that code or later'],
        ['ignored', 'IGNORED', 'Still counted, never under NEW'],
      ],
      g.state,
    );
    const code = numInput({ maxLength: 7, value: g.state === 'fixed' ? String(g.fixed_in) : '', placeholder: `e.g. ${num(g.last_code + 1)}`, enterKeyHint: 'next' });
    const fCode = field('FIXED IN (VERSIONCODE)', code, { hint: `The first build with the fix. The newest report came from code ${g.last_code}.` });
    const note = textInput({ maxLength: 200, value: g.note, enterKeyHint: 'done' });
    const fNote = field('NOTE', note, { opt: 'OPTIONAL', hint: 'Kept with the crash and in the audit log.' });
    const showCode = () => {
      fCode.hidden = state.value !== 'fixed';
    };
    state.el.addEventListener('change', showCode);
    showCode();
    changeSheet({
      title: 'CRASH STATE',
      oneStep: true,
      key: `crash:${g.hash}`,
      fresh: true,
      top: [h('p.help', { text: crashName(g) })],
      fields: [state.el, fCode, fNote],
      submit: 'SAVE',
      check() {
        const p = { hash: g.hash, state: state.value, note: note.value.trim() };
        if (p.state === 'fixed') {
          const v = intOf(code.value, 1, CODE_MAX);
          if (v === null) throw new Problem(rangeErr(code.value, 1, CODE_MAX), fCode);
          p.fixed_in = v;
        }
        return { payload: p, sig: JSON.stringify(p) };
      },
      run: (p, op) => api('POST', 'crash/state', { ...p, op }),
      fieldOf: { fixed_in: fCode, note: fNote },
      done(res) {
        after();
        return res.again ? 'Saved already: nothing more changed.' : `Saved: ${stateText(res)}.`;
      },
    });
  }

  // ---------------------------------------------------------------- SUPPORT
  // What players write to the team from the game, and the team's answers (README.txt SUPPORT; the
  // API: src/support.js). A player's words are a player's text: put in as text, like every name here.
  const SUPPORT_TABS = [
    ['waiting', 'WAITING'],
    ['answered', 'ANSWERED'],
    ['closed', 'CLOSED'],
  ];
  const SUPPORT_LEDE = {
    waiting: 'Players who wait for an answer, the longest wait first.',
    answered: 'The newest answer first. With no word from the player a ticket closes by itself after 7 days.',
    closed: 'The newest first. A closed ticket is deleted after 90 days.',
  };
  // the topics, in the words of the game's SUPPORT page (the server's TOPICS)
  const TOPIC_TEXT = {
    payment: 'PAYMENT',
    withdraw: 'WITHDRAWAL',
    room: 'PAID ROOM',
    account: 'ACCOUNT',
    bug: 'BUG',
    privacy: 'DATA & PRIVACY',
    idea: 'IDEA',
    other: 'SOMETHING ELSE',
  };
  const TICKET_RE = /^[1-9][0-9]{0,15}$/;
  const ticketHref = (id) => `#/ticket/${encodeURIComponent(id)}`;
  const supportOff = () => emptyBox('chat', 'SUPPORT IS NOT SET UP', 'Apply migration 0022 first: it makes the tables for the tickets.');
  // how long a player waits (red after a day), or what became of the ticket
  const waitBadge = (t) => {
    const age = Date.now() - t.since;
    return h('span.badge', { cls: age > DAY_MS ? 'b-bad' : 'b-warm', title: 'Waiting for' }, icon('clock', 'ico-sm'), lasted(age));
  };
  const ticketBadge = (t) => (t.state === 'open' ? waitBadge(t) : t.state === 'answered' ? badge('ANSWERED', 'info') : badge('CLOSED'));
  const closedText = (t) => (t.closed_by ? `Closed by ${t.closed_by}` : 'Closed by itself');
  const sinceText = (t) => `${t.state === 'open' ? 'Waiting since' : t.state === 'answered' ? 'Answered' : closedText(t)} ${when(t.since)}`;
  // the players see no SUPPORT page while the setting is off
  const supportOffBanner = () =>
    h(
      'div.banner.banner-info',
      null,
      icon('info'),
      h(
        'div.banner-body',
        null,
        h('b', { text: 'SUPPORT IS OFF IN THE GAME' }),
        h('p', { text: 'Players cannot write now. They read an answer only once it is on again.' }),
        h('div.btns', null, h('a.btn.btn-sm', { href: hrefOf('settings', { key: 'support' }) }, icon('settings'), 'CHANGE IN SETTINGS')),
      ),
    );

  async function pageSupport(view, params) {
    const v = SUPPORT_TABS.some(([k]) => k === params.get('view')) ? params.get('view') : 'waiting';
    const topic = Object.hasOwn(TOPIC_TEXT, params.get('topic') || '') ? params.get('topic') : '';
    const first = await api('GET', 'support', { view: v, topic });
    if (!view.live()) return;
    if (first.off) {
      view.show(supportOff());
      return;
    }
    const c = first.counts;
    setWaiting(c.waiting, 'asking');
    const [list, more] = pager({
      first,
      more: (after) => api('GET', 'support', { view: v, topic, after }),
      row: ticketRow,
      empty: topic
        ? emptyBox('chat', 'NONE ABOUT THIS', 'Pick another topic, or ALL.')
        : v === 'waiting'
          ? emptyBox('check', 'NOBODY IS WAITING', 'What players write to the team shows up here.')
          : emptyBox('chat', v === 'answered' ? 'NO ANSWERED TICKETS' : 'NO CLOSED TICKETS', ''),
    });
    view.show(
      first.on ? null : supportOffBanner(),
      h(
        'nav.seg',
        { 'aria-label': 'Tickets by state' },
        SUPPORT_TABS.map(([k, label]) =>
          h(
            'a.seg-a',
            { href: hrefOf('support', { view: k === 'waiting' ? '' : k, topic }), cls: k === v ? 'on' : '', 'aria-current': k === v ? 'page' : null },
            label,
            k === 'closed' ? null : h('span.seg-n', { cls: k === 'waiting' && c.waiting ? 'warm' : '', text: num(c[k]) }),
          ),
        ),
      ),
      h(
        'nav.chips',
        { 'aria-label': 'Topic' },
        [['', 'ALL'], ...Object.entries(TOPIC_TEXT)].map(([k, label]) =>
          h('a.chip', { href: hrefOf('support', { view: v === 'waiting' ? '' : v, topic: k }), cls: k === topic ? 'on' : '', 'aria-current': k === topic ? 'true' : null, text: label }),
        ),
      ),
      h('p.lede', { text: SUPPORT_LEDE[v] }),
      list,
      more,
    );
  }

  // one ticket of the list (a link to its page): who, what about, how long he waits, the newest words
  function ticketRow(t) {
    const gone = t.name === null;
    return h(
      'a.row.orow',
      { href: ticketHref(t.id) },
      h(
        'div.who',
        null,
        avatar(t.pid, gone ? '' : t.name),
        h(
          'div',
          null,
          h('div.name.one', { text: gone ? `deleted player ${short(t.pid)}` : t.name || '(no name)' }),
          h('div.meta', null, TOPIC_TEXT[t.topic] || t.topic, h('span.dotsep', { text: `#${t.id}` })),
        ),
      ),
      h('div.cell-r', null, t.state === 'open' ? waitBadge(t) : t.unread ? badge('NOT READ YET') : null),
      h('div.o-meta.say-line', { dir: 'auto', text: t.text || '-' }),
      h('div.o-meta.meta', { text: `${sinceText(t)}${t.msgs > 1 && t.state !== 'closed' ? `, ${num(t.msgs)} messages` : ''}` }),
    );
  }

  // The words typed for a ticket and not sent yet: kept while the admin looks at the player or the
  // order and comes back, and when a refused answer loads the talk again.
  const drafts = new Map();
  const oneLine = (t) => t.replace(/\s+/g, ' ').trim();

  async function pageTicket(view, params, id) {
    if (!TICKET_RE.test(id)) throw new ApiError(400, { msg: 'That is not the number of a ticket.' });
    const d = await api('GET', 'ticket', { id });
    if (!view.live()) return;
    if (d.off) {
      view.show(supportOff());
      return;
    }
    const t = d.ticket;
    const a = d.player;
    const name = a ? a.name || '(no name)' : `deleted player ${short(t.pid)}`;
    view.title('TICKET', `Ticket ${t.id}, ${name}`);
    setWaiting(d.waiting, 'asking');
    // (an answer that went out although its reply got lost: here it is, so the box needs its words no
    // more, and the same words sent again later are a new answer)
    const ours = d.msgs.filter((m) => m.who === 'team');
    const last = ours.at(-1);
    if (last && last.admin === state.user && oneLine(last.text) === oneLine(drafts.get(t.id) || '')) {
      drafts.delete(t.id);
      opDone(`ticket:${t.id}`);
    }

    // who cannot read an answer, and why
    const banners = [d.on ? null : supportOffBanner()];
    if (!a) banners.push(bannerBox('bad', 'trash', 'DELETED', ['This account is not there any more: nobody reads an answer.']));
    else if (a.state === 'blocked') banners.push(bannerBox('bad', 'block', 'BLOCKED', ['A blocked player cannot open SUPPORT in the game: they read no answer until you UNBLOCK them.']));
    else if (a.state === 'moved') banners.push(bannerBox('info', 'phone', 'MOVED TO A NEW PHONE', ['The ticket goes along: they read an answer when they open SUPPORT on the new phone.']));

    // the talk
    const notRead = ours.slice(-t.unread || Infinity);
    const talk = h(
      'section.card',
      null,
      h('div.card-head', null, icon('chat'), h('h2.card-title', { text: TOPIC_TEXT[t.topic] || t.topic }), ticketBadge(t)),
      h(
        'div.card-body',
        null,
        h('p.meta', null, `Ticket #${t.id} of `, who(t.pid, a ? a.name : null)),
        h('p.meta', { text: t.state === 'answered' ? `Closes by itself on ${dateOf(t.closes_at)} if the player writes no more.` : `${sinceText(t)}.` }),
        d.older > 0 ? h('p.help', { text: `${plural(d.older, 'older message is', 'older messages are')} not shown.` }) : null,
        h(
          'ol.talk',
          { 'aria-label': 'Messages, the oldest first' },
          d.msgs.map((m) =>
            h(
              'li.say',
              { cls: m.who === 'team' ? 'say-team' : '' },
              h('div.say-words', { dir: 'auto', text: m.text }),
              h('div.meta', null, h('b', { text: m.who === 'team' ? m.admin || 'the team' : name }), h('span.dotsep', { text: when(m.at) }), notRead.includes(m) ? h('span.dotsep', { text: 'not read yet' }) : null),
            ),
          ),
        ),
      ),
    );

    // the player, as on the page PLAYER
    const ban = a ? banEnd([a.auto_ban, a.owner_ban]) : null;
    const main = [
      h(
        'section.card.hero',
        null,
        avatar(t.pid, a ? a.name : '', true),
        h(
          'div.hero-text',
          null,
          h('h2.hero-name', { text: name }),
          h('div.hero-badges', null, stateBadge(a ? a.state : 'deleted'), ban !== null ? badge('BANNED', 'bad') : null),
          copyBox(t.pid, 'the player id'),
          h('div.btns', null, h('a.btn.btn-sm', { href: userHref(t.pid) }, icon('user'), 'PLAYER PAGE')),
        ),
      ),
    ];
    if (a) {
      main.push(
        h(
          'div.wallets',
          null,
          h('div.wallet', null, h('div.wallet-label', null, icon('coin'), 'COINS'), fit(h('div.wallet-value', { text: num(a.deposit) }))),
          h('div.wallet', null, h('div.wallet-label', null, icon('gem'), 'DIAMONDS'), fit(h('div.wallet-value', { text: num(a.winning) }))),
        ),
      );
    }
    main.push(
      card(
        'DETAILS',
        '',
        kv([
          ['PHONE', t.device],
          ['GAME', t.ver ? verText(String(t.ver)) : a ? verText(a.ver) : '-'],
          a ? ['JOINED', when(a.created)] : null,
          a ? ['LAST SEEN', `${when(a.seen)} (${ago(a.seen)})`] : null,
          a ? ['SPENT ON COINS', rupees(a.bought_inr)] : null,
          a && a.state === 'moved' ? ['MOVED TO', who(a.moved_to)] : null,
          ['BANS', ban === null ? 'None now' : h('a.ref', { href: reportHref(t.pid), text: `Banned ${endText(ban)}` })],
        ]),
      ),
    );
    if (d.others.length) {
      main.push(
        h(
          'div',
          null,
          sectionHead('OTHER TICKETS OF THIS PLAYER'),
          rowsOf(d.others, (o) =>
            h('a.row.orow', { href: ticketHref(o.id) }, h('div', null, h('div.name', { text: TOPIC_TEXT[o.topic] || o.topic }), h('div.meta', { text: `#${o.id}, ${when(o.upd)}` })), h('div.cell-r', null, badge({ open: 'WAITING', answered: 'ANSWERED', closed: 'CLOSED' }[o.state] || o.state, o.state === 'open' ? 'warm' : ''))),
          ),
        ),
      );
    }
    const next = d.next ? h('div.more', null, h('a.btn', { href: ticketHref(d.next) }, icon('clock'), 'NEXT TICKET THAT WAITS')) : null;
    view.show(...banners, h('div.player.ticket', null, h('div.player-side', null, h('div.stack', null, talk, aboutCard(d), answerCard(d, name), next)), h('div.player-main', null, main)));
  }

  // What the ticket is about: the order, the withdrawal or the room as it stands now, in plain words.
  function aboutCard(d) {
    const b = d.about;
    const link = (href, ico, text) => h('a.btn.btn-sm', { href }, icon(ico), text);
    if (!b) {
      // (about a payment, a withdrawal or a room, but he picked none in the game)
      const tab = { payment: ['orders', 'COIN ORDERS'], withdraw: ['withdrawals', 'WITHDRAWALS'], room: ['rooms', 'ROOMS'] }[d.ticket.topic];
      if (!tab) return null;
      const a = link(userHref(d.ticket.pid), 'user', `THEIR ${tab[1]}`);
      a.addEventListener('click', () => {
        lastTab = { id: d.ticket.pid, key: tab[0] };
      });
      return card('WHAT IT IS ABOUT', 'search', h('p.help', { text: 'The player picked no certain one in the game.' }), h('div.btns', null, a));
    }
    if (b.gone) return card('WHAT IT IS ABOUT', 'search', h('p.help', null, h('span.mono', { text: b.ref }), ' is not there any more.'));
    const about = (title, ico, name, mark, words, rows, ...links) =>
      card(title, ico, h('div.room-top', null, h('span.name', { text: name }), mark), words, h('div', null, kv(rows)), h('div.btns', null, links));
    if (b.kind === 'order') {
      const words = b.reason ? h('p', { text: `The player reads: “${b.reason}”` }) : null;
      return about(
        'THE COIN ORDER', 'receipt', rupees(b.inr), badge(...(ORDER_LOOK[b.state] || [b.state, ''])), words,
        [['COINS', money(b.coins, 'deposit')], ['MADE', when(b.created)], b.paid_at ? ['PAID', when(b.paid_at)] : null, b.utr ? ['UTR', h('span.mono', { text: b.utr })] : null],
        link(hrefOf('tx', { tab: 'orders', q: b.ref }), 'receipt', 'OPEN THE ORDER'),
      );
    }
    if (b.kind === 'withdrawal') {
      const waits = b.state === 'requested';
      const held = b.claimed_at > 0 && Date.now() - b.claimed_at < CLAIM_HOLDS_MS;
      const words = held ? `${b.claimed_by} is paying it (since ${when(b.claimed_at)}).` : `Nobody pays it yet.${b.until ? ` Not paid by ${when(b.until)}: the DIAMONDS go back by themselves.` : ''}`;
      return about(
        'THE WITHDRAWAL', 'withdraw', rupees(b.amount), waits ? badge('WAITING', 'warm') : b.state === 'paid' ? badge('PAID', 'good') : badge(...WD_BACK[wdBack(b)]),
        waits ? h('p', { text: words }) : wdDone(b),
        [['DIAMONDS', money(b.amount, 'winning')], ['ASKED', when(b.created)]],
        waits ? link('#/withdrawals', 'withdraw', 'OPEN WITHDRAWALS') : link(hrefOf('tx', { ref: b.ref }), 'tx', 'ITS COIN MOVES'),
      );
    }
    if (b.kind === 'cup') {
      const did = b.his ? CUP_LEFT[b.his] || b.his : CUP_ST[b.st] || 'not in it';
      return about(
        'THE CUP', 'cup', b.name, badge(...(CUP_STATE[b.state === 'open' ? 'sign' : b.state] || [b.state, ''])),
        h('p', { text: `This player: ${did}${b.place ? `, place ${b.place}` : ''}${b.prize ? `, prize ${num(b.prize)}` : ''}.${b.why ? ` Called off: ${CUP_WHY[b.why] || b.why}.` : ''}` }),
        [['ENTRY', b.entry ? num(b.entry) : 'FREE'], ['KIND', CUP_KIND[b.cup] || b.cup], ['STARTS', when(b.start)], b.ended ? ['ENDED', when(b.ended)] : null],
        link(cupHref(b.ref), 'cup', 'OPEN THE CUP'), link(hrefOf('tx', { ref: b.ref }), 'tx', 'ITS COIN MOVES'),
      );
    }
    const words = `This player: ${ENTRY_TEXT[b.st] || 'no entry found'}${b.prize ? `, prize ${num(b.prize)}` : ''}.${b.why ? ` No winner: ${WHY[b.why] || b.why}.` : ''}`;
    return about(
      'THE PAID ROOM', 'rooms', b.name || 'Room', roomBadge(b.state), h('p', { text: words }),
      [['FEE', `${num(b.fee)}, ${b.size} v ${b.size}`], ['CODE', b.code], ['MADE', when(b.created)], b.ended ? ['ENDED', when(b.ended)] : null],
      link(hrefOf('tx', { ref: b.ref }), 'tx', 'ITS COIN MOVES'),
      b.state === 'open' || b.state === 'running' ? link(hrefOf('rooms', { state: b.state }), 'rooms', 'OPEN ROOMS') : null,
    );
  }

  // The answer: a ready one to start with, the box, SEND ANSWER, SEND AND CLOSE, CLOSE (each asks
  // once more, in a sheet that shows the words as the player reads them).
  function answerCard(d, name) {
    const t = d.ticket;
    if (t.state === 'closed') {
      return h('p.help', { text: `Closed: nobody writes in it any more. The player can write a new one. Deleted on ${dateOf(t.deleted_at)}.` });
    }
    // (it takes more than may be sent: a long text pasted into it is said to be too long, and does not
    // go out without its end)
    const box = h('textarea.textarea', { rows: 6, maxLength: 4 * d.max, dir: 'auto', value: drafts.get(t.id) || '' });
    const left = h('span.count-line');
    const count = () => {
      const n = [...box.value.trim()].length;
      left.textContent = `${num(n)} of ${num(d.max)}`;
      left.classList.toggle('minus', n > d.max);
      if (box.value.trim()) drafts.set(t.id, box.value);
      else drafts.delete(t.id);
    };
    const fBox = field('YOUR ANSWER', box, { hint: 'The player reads it in the game, from THE TEAM.', after: h('div.field-row', null, left) });
    box.addEventListener('input', count);
    count();
    const note = msgBox();
    const ready = selectBox([['', 'PICK ONE, THEN CHANGE IT'], ...d.ready.map((r) => [r.key, r.title])], '');
    ready.addEventListener('change', () => {
      const r = d.ready.find((x) => x.key === ready.value);
      if (!r) return;
      // (beside words of his own: below them; in place of another ready one nobody changed)
      const now = box.value.trim();
      box.value = now && !d.ready.some((x) => x.text === now) ? `${now}\n\n${r.text}` : r.text;
      ready.value = '';
      fBox.setErr('');
      count();
      if (r.note) note.info(r.note);
      else note.clear();
    });
    const send = (how) => () => {
      const text = box.value.trim();
      const n = [...text].length;
      if (how !== 'close' && (!n || n > d.max)) {
        fBox.setErr(n ? `${num(n)} characters are too many: at most ${num(d.max)}.` : 'Write the answer first, or pick a ready one.');
        box.focus();
        return;
      }
      ticketSheet(d, name, how, text);
    };
    return card(
      'ANSWER',
      'chat',
      h(
        'div.form',
        null,
        field('READY ANSWERS', ready),
        note.el,
        fBox,
        h('div.say-acts', null, button('SEND ANSWER', 'check', 'btn-primary', send('answer')), button('SEND AND CLOSE', 'lock', '', send('both')), button('CLOSE', 'x', 'btn-ghost', send('close'))),
      ),
    );
  }

  // YES on an answer or a close. It goes through only while the talk is the one on the page: what
  // another admin answered or the player wrote meanwhile is shown first, the typed words stay.
  function ticketSheet(d, name, how, text) {
    const t = d.ticket;
    const [title, yes, line] = {
      answer: ['SEND ANSWER', 'YES, SEND', 'The ticket stays open for a reply. It closes by itself after 7 days without one.'],
      both: ['SEND AND CLOSE', 'YES, SEND AND CLOSE', 'The ticket is closed with it. For anything more the player writes a new one.'],
      close: ['CLOSE THE TICKET', 'YES, CLOSE', t.state === 'open' ? 'The player gets no answer: they only see that it is closed. SEND AND CLOSE tells them why.' : 'The player sees that it is closed. For anything more they write a new one.'],
    }[how];
    const closing = how !== 'answer';
    changeSheet({
      title,
      oneStep: true,
      key: `ticket:${t.id}`,
      top: [playerChip({ id: t.pid, name }), how === 'close' ? null : h('div.say-words', { dir: 'auto', text }), h('p.help', { text: line })],
      submit: yes,
      // (the op goes with the words, not with the talk they are sent over: a send whose reply got lost
      // and that is pressed again after the page loaded anew goes out once all the same)
      check: () => ({ payload: how === 'close' ? { id: t.id, seen: d.seen } : { id: t.id, text, close: closing, seen: d.seen }, sig: JSON.stringify([how, how === 'close' ? '' : text]) }),
      run: (p, op) => api('POST', how === 'close' ? 'support/close' : 'support/answer', { ...p, op }),
      conflict: decidedMeanwhile,
      done(res) {
        if (how !== 'close') drafts.delete(t.id);
        route(true);
        if (res.again) return 'Done already: nothing was sent twice.';
        return how === 'close' ? 'Closed.' : closing ? 'Sent, and the ticket is closed.' : 'Sent: the player reads it in the game.';
      },
    });
  }

  // ---------------------------------------------------------------- GIFTS
  // The coins players sent each other (GET gifts: newest first; one player's: the ones it sent and
  // the ones it got, with its totals) and who got and who sent the most (GET gifts/top).
  const TOP_DAYS = 31; // the most days GET gifts/top reads at a time (admin/src/gifts.js)
  const GIFTS_SEEN_D = 30; // the days the gift and win lines of a withdrawal look back (admin/src/withdrawals.js)
  const CLAIM_HOLDS_MS = DAY_MS; // how long I AM PAYING THIS NOW keeps the others off a request (src/config.js CLAIM_WAIT)

  // One side of a gift: a link to the player, and its state when it is not open (a later life of
  // the same id reads as the deleted player the gift was about).
  const giftSide = (id, name, st) => [who(id, st === 'deleted' ? null : name), st === 'open' ? null : [' ', stateBadge(st)]];

  // A gift of GET gifts; reload: the page again after a REVERSE.
  function giftRow(g, reload) {
    const back = g.back ? (g.left ? `${num(g.back)} given back` : 'All given back') : '';
    const rev = g.left > 0 ? button('REVERSE', 'refund', 'btn-sm', (ev) => openReverse(g, ev.currentTarget, reload)) : null;
    return h(
      'div.row.orow',
      null,
      h('div', null, giftSide(g.pid, g.name, g.from_state), h('span.dim', { text: ' → ' }), giftSide(g.rid, g.rname, g.to_state)),
      h('div.cell-r', null, money(g.amount, 'deposit')),
      h(
        'div.o-meta.meta',
        null,
        when(g.at),
        back ? h('span.dotsep', { text: back }) : null,
        g.to_state === 'deleted' && g.name_then ? h('span.dotsep', { text: `sent to ${g.name_then}` }) : null,
      ),
      rev ? h('div.o-meta', null, rev) : null,
    );
  }

  // A sheet that only tells something (a REVERSE that cannot be done).
  function noteSheet(title, text) {
    const s = openSheet(title);
    const close = h('button.btn.btn-primary', { type: 'button', text: 'CLOSE' });
    close.addEventListener('click', () => s.close());
    s.body.replaceChildren(h('p.help', { text }));
    s.foot.replaceChildren(close);
    close.focus();
  }

  // REVERSE: reads where both sides of the gift are now (GET gifts/back), then the sheet.
  async function openReverse(g, btn, reload) {
    if (btn.disabled) return;
    btn.disabled = true;
    btn.classList.add('busy');
    let p;
    try {
      p = await api('GET', 'gifts/back', { pid: g.pid, gop: g.op });
    } catch (e) {
      if (!isAuthEnd(e)) toast(loadErr(e, 'press REVERSE again'), 'bad');
      return;
    } finally {
      btn.disabled = false;
      btn.classList.remove('busy');
    }
    btn.focus();
    reverseSheet(g, p, reload);
  }

  // REVERSE (POST gifts/back): all or part of a gift back, from the COINS of the account the
  // receiver's coins are in now (p.from) to the one the sender's are in (p.to).
  function reverseSheet(g, p, reload) {
    const title = 'REVERSE A GIFT';
    if (!p.from || !p.to) return noteSheet(title, 'GONE: a player of this gift was deleted, or moved to an account that was.');
    if (p.from.id === p.to.id) return noteSheet(title, 'Both sides of this gift are one account now: nothing to give back.');
    if (p.left <= 0) return noteSheet(title, 'All of this gift was given back already.');
    const fromName = p.from.name || short(p.from.id);
    const toName = p.to.name || short(p.to.id);
    const most = Math.min(p.left, p.from.deposit);
    const amount = numInput({ maxLength: 6, value: most > 0 ? String(most) : '', enterKeyHint: 'next' });
    const fAmount = field('AMOUNT', amount, { hint: `At most ${num(p.left)}: what is left of this gift.` });
    const reason = textInput({ maxLength: 120, enterKeyHint: 'next' });
    const fReason = field('REASON (BOTH PLAYERS READ IT)', reason);
    const typed = textInput({ maxLength: 80, autocapitalize: 'none', enterKeyHint: 'done' });
    const fTyped = field('TYPE THE NAME OF THE PLAYER IT IS TAKEN FROM', typed, { hint: `${fromName}, or the first 8 characters of the id: ${short(p.from.id)}` });
    const moved = p.from.id !== p.gift.rid || p.to.id !== p.gift.pid;
    changeSheet({
      title,
      danger: true,
      oneStep: true,
      key: `gift_back:${g.pid}:${g.op}`,
      top: [
        h(
          'div.receipt',
          null,
          h(
            'dl',
            null,
            h('dt', { text: 'GIFT' }),
            h('dd', null, who(g.pid, g.name), ' → ', who(g.rid, g.rname), ': ', money(p.gift.amount, 'deposit'), `, ${when(p.gift.at)}`),
            h('dt', { text: 'LEFT' }),
            h('dd', { text: p.left < p.gift.amount ? `${num(p.left)} of ${num(p.gift.amount)}` : num(p.left) }),
            h('dt', { text: 'TAKEN FROM' }),
            h('dd', null, who(p.from.id, p.from.name), ' has ', money(p.from.deposit, 'deposit'), p.from.state === 'blocked' ? [' ', stateBadge('blocked')] : null),
            h('dt', { text: 'GIVEN TO' }),
            h('dd', null, who(p.to.id, p.to.name)),
          ),
        ),
        h(
          'ul.note-list',
          null,
          h('li', { text: `Takes the amount from ${fromName}'s COINS (never DIAMONDS) and gives it to ${toName}.` }),
          moved ? h('li', { text: 'RESTORE COINS moved a player to a new phone: the new account is used.' }) : null,
          h('li', { text: 'Both see it in their coin history with your reason.' }),
          h('li', { text: 'The panel cannot undo a REVERSE.' }),
        ),
      ],
      fields: [fAmount, fReason, fTyped],
      submit: 'REVERSE',
      focus: amount,
      check() {
        const n = intOf(amount.value, 1, 100000);
        if (n === null) throw new Problem(rangeErr(amount.value, 1, 100000), fAmount);
        if (n > p.left) throw new Problem(`Only ${num(p.left)} of this gift is left.`, fAmount);
        if (n > p.from.deposit) throw new Problem(`${fromName} has only ${num(p.from.deposit)} COINS.`, fAmount);
        const r = reason.value.trim();
        if (!r) throw new Problem('Write the reason: both players read it.', fReason);
        if (!nameMatches(p.from, typed.value)) throw new Problem("That is not this player's name or the first 8 characters of the id.", fTyped);
        const x = { pid: g.pid, gop: g.op, amount: n, reason: r, confirm: typed.value.trim() };
        // (what was left goes in too: the same part once more, after it went down, is a new change)
        return { payload: x, sig: JSON.stringify([x, p.left]) };
      },
      run: (x, op) => api('POST', 'gifts/back', { ...x, op }),
      fieldOf: { amount: fAmount, reason: fReason, confirm: fTyped },
      done(r, x) {
        reload();
        if (r.again) return 'Done already: nothing more changed.';
        return `Given back: ${num(x.amount)}. ${fromName} has ${num(r.from.deposit)} COINS now, ${toName} ${num(r.to.deposit)}.`;
      },
    });
  }

  // What the GIFT SWITCHES of an account (gift_block: 1 no sending, 2 no getting) say.
  function giftSwitchText(bits) {
    const on = [bits & 1 ? 'NO GIFT SENDING' : '', bits & 2 ? 'NO GIFT GETTING' : ''].filter(Boolean);
    return on.length ? on.join(' + ') : 'none';
  }

  // GIFT SWITCHES (POST user/gift_block): this player may not send gifts, or get them. a: the
  // account; g: its gift card (GET user: block_send, block_receive).
  function giftSwitchesSheet(a, g, reload) {
    const send = switchRow('NO GIFT SENDING', 'The game refuses the gifts this player sends.', g.block_send);
    const receive = switchRow('NO GIFT GETTING', 'Nobody can send this player a gift.', g.block_receive);
    const reason = textInput({ maxLength: 120, enterKeyHint: 'done' });
    const fReason = field('REASON', reason, { hint: 'Kept in the audit log.' });
    changeSheet({
      title: 'GIFT SWITCHES',
      oneStep: true,
      key: `gift_block:${a.id}`,
      fresh: true,
      top: [playerChip(a), h('ul.note-list', null, h('li', { text: 'RESTORE COINS takes them to the new account.' }))],
      fields: [group('GIFTS', [send.el, receive.el]), fReason],
      submit: 'SAVE',
      focus: send.input,
      check() {
        const x = { id: a.id, block_send: send.input.checked, block_receive: receive.input.checked, reason: reason.value.trim() };
        if (x.block_send === !!g.block_send && x.block_receive === !!g.block_receive) throw new Problem('Change a switch first.');
        if (!x.reason) throw new Problem('Write the reason.', fReason);
        return { payload: x, sig: JSON.stringify(x) };
      },
      run: (x, op) => api('POST', 'user/gift_block', { ...x, op }),
      fieldOf: { reason: fReason },
      done(r) {
        reload();
        if (r.again) return 'Done already: nothing more changed.';
        const b = r.gift_block || { send: false, receive: false };
        return `Saved. Gift switches: ${giftSwitchText((b.send ? 1 : 0) | (b.receive ? 2 : 0))}.`;
      },
    });
  }

  // A player's GIFT SWITCHES as badges by its name (GET user: gift).
  const giftBadges = (g) => (g ? [g.block_send ? badge('NO GIFT SENDING', 'warm') : null, g.block_receive ? badge('NO GIFT GETTING', 'warm') : null] : null);

  // the player page's GIFTS card: open or folded as the owner left it (null: by the screen's width)
  let giftsOpen = null;

  // The GIFTS card of a player (GET user: gift): what it may still send of the coins it bought on
  // this account, what the game lets it send now, its bought coins that still wait, what it sent
  // and got (this account).
  function giftCard(g) {
    const det = h(
      'details.card.fold',
      null,
      h('summary.fold-head', null, h('h2.card-title', { text: 'GIFTS' }), h('span.fold-sum', { text: `Can send ${num(g.can_send_now)} now · sent ${num(g.sent)} · got ${num(g.got)}` }), icon('chev', 'fold-chev')),
      h(
        'div.card-body',
        null,
        kv([
          ['CAN STILL SEND', money(Math.max(0, g.may), 'deposit')],
          ['CAN SEND NOW', money(g.can_send_now, 'deposit')],
          ['WAITING', money(g.held, 'deposit')],
          ['SENT', money(g.sent, 'deposit')],
          ['GOT', money(g.got, 'deposit')],
        ]),
        h(
          'ul.note-list',
          null,
          h('li', { text: 'Only coins bought on this account can be sent.' }),
          h('li', { text: 'WAITING: bought less than BOUGHT COINS WAIT ago (SETTINGS).' }),
          h('li', { text: 'MINUS does not change what this player can send. To stop gifts, use GIFT SWITCHES.' }),
        ),
      ),
    );
    det.open = giftsOpen === null ? window.matchMedia('(min-width: 1000px)').matches : giftsOpen;
    det.addEventListener('toggle', () => {
      giftsOpen = det.open;
    });
    return det;
  }

  function topRow(id, name, coins, line) {
    return h('div.row.orow', null, h('div', null, who(id, name)), h('div.cell-r', null, money(coins, 'deposit')), h('div.o-meta.meta', { text: line }));
  }

  async function pageGifts(view, params) {
    const top = params.get('tab') === 'top';
    const day = (k) => (/^\d{4}-\d{2}-\d{2}$/.test(params.get(k) || '') ? params.get(k) : '');
    const f = { pid: !top && ID_RE.test(params.get('pid') || '') ? params.get('pid') : '', from: day('from'), to: day('to') };
    const first = await api('GET', top ? 'gifts/top' : 'gifts', top ? { from: f.from, to: f.to } : f);
    if (!view.live()) return;
    const seg = h(
      'nav.seg',
      { 'aria-label': 'Gifts' },
      [
        [false, 'LIST', hrefOf('gifts', { pid: f.pid, from: f.from, to: f.to })],
        [true, 'TOP', hrefOf('gifts', { tab: 'top', from: f.from, to: f.to })],
      ].map(([k, label, href]) => h('a.seg-a', { href, cls: k === top ? 'on' : '', 'aria-current': k === top ? 'page' : null, text: label })),
    );
    const today = dayOf(Date.now());
    const pid = textInput({ value: f.pid, maxLength: 32, placeholder: '32 characters 0-9 a-f', enterKeyHint: 'search' });
    const from = h('input.input', { type: 'date', value: f.from, max: today });
    const to = h('input.input', { type: 'date', value: f.to, max: today });
    const fPid = field('PLAYER ID', pid, { opt: 'OPTIONAL' });
    const fTo = field('TO (DAY)', to);
    const form = h(
      'form.filters',
      { noValidate: true, role: 'search' },
      top ? null : fPid,
      field('FROM (DAY)', from),
      fTo,
      h(
        'div.btns',
        null,
        h('button.btn.btn-primary', { type: 'submit' }, icon('search'), 'SHOW'),
        f.pid || f.from || f.to ? h('a.btn.btn-ghost', { href: hrefOf('gifts', { tab: top ? 'top' : '' }), text: 'CLEAR' }) : null,
      ),
    );
    form.addEventListener('submit', (ev) => {
      ev.preventDefault();
      const p = pid.value.trim().toLowerCase();
      if (!top && p && !ID_RE.test(p)) {
        fPid.setErr('A full player id: 32 characters 0-9 a-f.');
        pid.focus();
        return;
      }
      // (TOP without a TO day reads until today, as the server does)
      const end = to.value || (top ? today : '');
      let err = '';
      if (from.value && end && from.value > end) err = 'TO must not be before FROM.';
      else if (top && from.value && (Date.parse(end) - Date.parse(from.value)) / DAY_MS + 1 > TOP_DAYS) err = `At most ${TOP_DAYS} days.`;
      if (err) {
        fTo.setErr(err);
        to.focus();
        return;
      }
      go(hrefOf('gifts', { tab: top ? 'top' : '', pid: top ? '' : p, from: from.value, to: to.value }));
    });
    if (top) {
      const last = first.to - 1;
      const span = dayOf(first.from) === dayOf(last) ? dateOf(first.from) : `${dateOf(first.from)} to ${dateOf(last)}`;
      const list = (rows, row) => rowsOf(rows, row, emptyBox('gift', 'NO GIFTS', ''));
      view.show(
        seg,
        form,
        h('p.lede', { text: `Gifts of ${span}, India time. At most ${TOP_DAYS} days at a time.` }),
        h(
          'div.grid.grid-2',
          null,
          h(
            'section',
            null,
            sectionHead('GOT THE MOST'),
            list(first.receivers, (r) => topRow(r.rid, r.name, r.coins, `${plural(r.gifts, 'gift', 'gifts')} from ${plural(r.senders, 'player', 'players')}`)),
          ),
          h(
            'section',
            null,
            sectionHead('SENT THE MOST'),
            list(first.senders, (s) => topRow(s.pid, s.name, s.coins, `${plural(s.gifts, 'gift', 'gifts')} to ${plural(s.receivers, 'player', 'players')}`)),
          ),
        ),
      );
      return;
    }
    const t = first.totals;
    const [list, more] = pager({
      first,
      more: (after) => api('GET', 'gifts', { ...f, after }),
      row: (g) => giftRow(g, () => route(true)),
      empty: emptyBox('gift', 'NO GIFTS', f.pid || f.from || f.to ? 'Change the player or the days.' : ''),
    });
    view.show(
      seg,
      form,
      t
        ? card(
            'THIS PLAYER',
            'gift',
            kv([
              ['PLAYER', who(f.pid)],
              ['SENT', `${plural(t.sent, 'coin', 'coins')} in ${plural(t.sent_n, 'gift', 'gifts')} to ${plural(t.receivers, 'player', 'players')}`],
              ['GOT', `${plural(t.got, 'coin', 'coins')} in ${plural(t.got_n, 'gift', 'gifts')} from ${plural(t.senders, 'player', 'players')}`],
            ]),
          )
        : null,
      h('p.lede', { text: f.pid ? 'The gifts this player sent and got, newest first.' : 'Every gift, newest first.' }),
      list,
      more,
    );
  }

  // ---------------------------------------------------------------- start
  // tab: a page of the phone's bottom bar (no back arrow); parent: where the back arrow goes when
  // the panel was opened on this page
  const ROUTES = {
    home: { title: 'HOME', nav: 'home', tab: true, skel: 'home', page: pageHome },
    withdrawals: { title: 'WITHDRAWALS', nav: 'withdrawals', tab: true, skel: 'queue', page: pageWithdrawals },
    support: { title: 'SUPPORT', nav: 'support', skel: 'queue', page: pageSupport },
    ticket: { title: 'TICKET', nav: 'support', parent: '#/support', skel: 'player', page: pageTicket },
    users: { title: 'PLAYERS', nav: 'users', tab: true, skel: 'users', page: pageUsers },
    user: { title: 'PLAYER', nav: 'users', parent: '#/users', skel: 'player', page: pageUser },
    tx: { title: 'TRANSACTIONS', nav: 'tx', skel: 'tx', page: pageTx },
    rooms: { title: 'ROOMS', nav: 'rooms', skel: 'queue', page: pageRooms },
    cups: { title: 'CUPS', nav: 'cups', skel: 'queue', page: pageCups },
    cup: { title: 'CUP', nav: 'cups', parent: '#/cups', skel: 'player', page: pageCup },
    settings: { title: 'SETTINGS', nav: 'settings', skel: 'cards', page: pageSettings },
    admin: { title: 'ADMIN', nav: 'admin', skel: 'cards', page: pageAdmin },
    log: { title: 'AUDIT LOG', nav: 'log', parent: '#/admin', skel: 'log', page: pageLog },
    reports: { title: 'REPORTS', nav: 'reports', skel: 'queue', page: pageReports },
    report: { title: 'REPORT', nav: 'reports', parent: '#/reports', skel: 'player', page: pageReport },
    crashes: { title: 'CRASHES', nav: 'crashes', skel: 'queue', page: pageCrashes },
    crash: { title: 'CRASH', nav: 'crashes', parent: '#/crashes', skel: 'player', page: pageCrash },
    gifts: { title: 'GIFTS', nav: 'gifts', skel: 'tx', page: pageGifts },
  };

  document.body.append(toastBox);
  window.addEventListener('hashchange', () => {
    noteTrail();
    route();
  });

  // While a box on the page has the keyboard, the bottom bar steps aside (CSS .typing). It comes
  // back a moment after the box is left: at once, it could slide under a finger that is pressing
  // a button near the bottom, and the tap would land on the bar instead.
  const typingIn = (el) => !!el && el instanceof Element && !!el.closest('.main') && el.matches('input:not([type=checkbox]):not([type=radio]), select, textarea');
  let typingTimer = 0;
  document.addEventListener('focusin', (ev) => {
    if (!typingIn(ev.target)) return;
    clearTimeout(typingTimer);
    root.classList.add('typing');
  });
  document.addEventListener('focusout', () => {
    clearTimeout(typingTimer);
    typingTimer = setTimeout(() => root.classList.toggle('typing', typingIn(document.activeElement)), 400);
  });

  (async () => {
    try {
      await start(true);
    } catch (e) {
      if (e instanceof ApiError && e.status === 401) {
        showLogin('');
        return;
      }
      const retry = h('button.btn.btn-primary', { type: 'button' }, icon('refresh'), 'TRY AGAIN');
      retry.addEventListener('click', () => location.reload());
      clear(app).append(h('main.login', null, h('div.login-card.problem', { role: 'alert' }, icon('alert'), h('b', { text: 'THE PANEL DID NOT LOAD' }), h('p.help', { text: loadErr(e, 'press TRY AGAIN') }), retry)));
    }
  })();
})();
