'use strict';
// Wolf Arena admin panel: one small page, no framework and no outside file. It talks only to its
// own API (api/<name>, next to this file), with the header X-WA-Admin: 1 on every call and JSON on
// every change. Everything a player or an admin typed is put into the page as text (textContent,
// text nodes), never as markup; links only ever point at the panel's own pages (#/...).
//
// Pages (the part after # in the address):
//   #/home  #/withdrawals?state=  #/users?q=&sort=  #/user/<id>  #/tx?tab=&q=&kind=&from=&to=&ref=
//   #/rooms?state=  #/settings  #/admin  #/log?action=&target=
// Every change goes through a form that shows what will happen and asks YES first; each form keeps
// one op token (a random id the server uses to do a change once) until it succeeds, so a double tap
// or a retry after a lost answer never does a change twice.
(() => {
  const app = document.getElementById('app');
  const DEP = 'DEPOSIT (COINS)';
  const WIN = 'WINNING (DIAMONDS)';
  const ID_RE = /^[0-9a-f]{32}$/;

  // ---------------------------------------------------------------- the page's elements
  const PROPS = new Set([
    'value', 'checked', 'disabled', 'hidden', 'type', 'name', 'min', 'max', 'step', 'placeholder', 'autocomplete', 'required',
    'readOnly', 'maxLength', 'tabIndex', 'id', 'htmlFor', 'title', 'inputMode', 'spellcheck', 'autocapitalize', 'noValidate',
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

  // ---------------------------------------------------------------- numbers, times, names
  const fmtN = new Intl.NumberFormat('en-IN');
  const num = (x) => (typeof x === 'number' && Number.isFinite(x) ? fmtN.format(x) : '-');
  const signed = (x) => (x > 0 ? `+${num(x)}` : x < 0 ? `-${num(-x)}` : '0');
  const TZ = 'Asia/Kolkata';
  const fmtDay = new Intl.DateTimeFormat('en-IN', { timeZone: TZ, day: 'numeric', month: 'short' });
  const fmtDayYear = new Intl.DateTimeFormat('en-IN', { timeZone: TZ, day: 'numeric', month: 'short', year: 'numeric' });
  const fmtTime = new Intl.DateTimeFormat('en-IN', { timeZone: TZ, hour: 'numeric', minute: '2-digit', hour12: true });
  const fmtYear = new Intl.DateTimeFormat('en-IN', { timeZone: TZ, year: 'numeric' });

  // A moment as India time: "4 Dec, 11:30 am" (with the year when it is not this year).
  function when(ms) {
    if (!ms) return '-';
    const d = new Date(ms);
    const day = fmtYear.format(d) === fmtYear.format(new Date()) ? fmtDay : fmtDayYear;
    return `${day.format(d)}, ${fmtTime.format(d)}`;
  }

  function ago(ms) {
    if (!ms) return 'never';
    const s = Math.round((Date.now() - ms) / 1000);
    if (s < 60) return 'just now';
    const m = Math.round(s / 60);
    if (m < 60) return `${m} min ago`;
    const hours = Math.round(m / 60);
    if (hours < 48) return `${hours} h ago`;
    return `${Math.round(hours / 24)} days ago`;
  }

  const short = (id) => (typeof id === 'string' ? id.slice(0, 8) : '-');
  const walletName = (w) => (w === 'winning' ? WIN : DEP);
  const plural = (n, one, many) => `${num(n)} ${n === 1 ? one : many}`;

  // A whole number typed in a box, from lo to hi, or null.
  function intOf(text, lo, hi) {
    const t = String(text).trim();
    if (!/^[0-9]{1,9}$/.test(t)) return null;
    const v = Number(t);
    return v >= lo && v <= hi ? v : null;
  }

  // ---------------------------------------------------------------- the API
  class ApiError extends Error {
    constructor(status, body) {
      super(body && typeof body.msg === 'string' ? body.msg : `HTTP ${status}`);
      this.status = status;
      this.body = body && typeof body === 'object' ? body : {};
    }
  }

  // A problem found in a form before anything is sent.
  class Problem extends Error {}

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
      loggedOut('Your login has ended (after 12 hours, after 2 hours without use, or by LOG OUT EVERYWHERE). Log in again.');
    }
    throw e;
  }

  const isAuthEnd = (e) => e instanceof ApiError && e.status === 401 && e.body.err === 'auth';

  function errText(e) {
    if (e instanceof Problem) return e.message;
    if (!(e instanceof ApiError)) return 'Something went wrong on this page. Reload it and try again.';
    const b = e.body;
    if (typeof b.msg === 'string' && b.msg) return b.msg;
    switch (b.err) {
      case 'net':
        return 'No answer from the server (no internet?). Try again: a change is never done twice.';
      case 'auth':
        return 'Your login has ended. Log in again.';
      case 'csrf':
        return 'The browser sent this from somewhere else, so it was refused. Reload the page.';
      case 'slow':
        return `Too many wrong passwords. Wait ${Math.max(1, Math.ceil((b.wait || 60) / 60))} minutes, then try again.`;
      case 'login':
        return 'Wrong name or password.';
      case 'big':
        return 'Too much text.';
      case 'gone':
        return "The panel's address has changed: open the new link.";
      case 'server':
        return 'The server had a problem. Try again in a minute.';
      case 'none':
        return 'Not found (deleted?).';
      case 'bad':
        return 'Something in the form is not right. Check it and try again.';
      default:
        return `The server said no (${e.status}${b.err ? `, ${b.err}` : ''}).`;
    }
  }

  function newOp() {
    const b = new Uint8Array(16);
    crypto.getRandomValues(b);
    return Array.from(b, (x) => x.toString(16).padStart(2, '0')).join('');
  }

  // ---------------------------------------------------------------- small parts
  function setMsg(el, text, kind) {
    el.className = `msg msg-${kind || 'info'}`;
    el.textContent = text || '';
  }

  const msgLine = () => h('p.msg', { role: 'status', 'aria-live': 'polite' });

  // A labelled control (its hint read out with it, not as part of its name).
  function field(label, control, hint) {
    if (!control.id) control.id = uid('f');
    const hintEl = hint ? h('small', { id: `${control.id}-hint`, text: hint }) : null;
    if (hintEl) control.setAttribute('aria-describedby', hintEl.id);
    return h('div.field', null, h('label', { htmlFor: control.id, text: label }), control, hintEl);
  }

  function select(options, value) {
    const s = h('select', null, options.map(([v, t]) => h('option', { value: v, text: t })));
    s.value = value;
    if (s.selectedIndex < 0) s.selectedIndex = 0;
    return s;
  }

  // A row of radio buttons: {box, value}.
  function radios(label, options, value) {
    const name = uid('r');
    const inputs = options.map(([v]) => h('input', { type: 'radio', name, value: v, checked: v === value }));
    const box = h(
      'div.field',
      { role: 'radiogroup', 'aria-label': label },
      h('span', { text: label }),
      h('div.radios', null, options.map(([, text], i) => h('label.radio', null, inputs[i], h('span', { text })))),
    );
    return {
      box,
      get value() {
        const c = inputs.find((x) => x.checked);
        return c ? c.value : '';
      },
    };
  }

  const textBox = (o = {}) => h('input', { type: 'text', autocomplete: 'off', spellcheck: false, ...o });
  const numberBox = (o = {}) => h('input', { type: 'text', inputMode: 'numeric', autocomplete: 'off', ...o });

  const STATE_TEXT = { open: 'open', blocked: 'blocked', moved: 'moved', deleted: 'deleted' };
  const badge = (key, text) => h('span.badge', { cls: `b-${key}`, text: text || STATE_TEXT[key] || key });

  const card = (title, ...kids) => h('section.card', null, title ? h('h3', { text: title }) : null, ...kids);

  function kv(rows) {
    return h('dl.kv', null, rows.filter(Boolean).map(([k, v]) => [h('dt', { text: k }), h('dd', null, v === null || v === undefined || v === '' ? '-' : v)]));
  }

  const userHref = (id) => `#/user/${encodeURIComponent(id)}`;

  // A player: a link to their page (a deleted one's page shows its history too).
  // name: the player's name; null: the account is deleted; undefined: not known here.
  function who(id, name) {
    if (!id) return h('span.dim', { text: '-' });
    const text = name === undefined ? `player ${short(id)}` : name === null ? `deleted player ${short(id)}` : name || `(no name) ${short(id)}`;
    return h('a', { href: userHref(id), text });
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
    if (location.hash === hash) route();
    else location.hash = hash;
  }

  function copyButton(text, label) {
    const b = h('button.btn.btn-small', { type: 'button', text: label });
    b.addEventListener('click', async () => {
      let done = false;
      try {
        await navigator.clipboard.writeText(text);
        done = true;
      } catch {
        const t = h('textarea.offscreen', { readOnly: true });
        t.value = text;
        document.body.append(t);
        t.select();
        try {
          done = document.execCommand('copy');
        } catch {
          done = false;
        }
        t.remove();
      }
      b.textContent = done ? 'COPIED' : 'COPY FAILED: SELECT IT';
      setTimeout(() => {
        b.textContent = label;
      }, 2000);
    });
    return b;
  }

  // A list that loads PAGE rows at a time: [the list, the MORE button's place].
  function pager(first, more, row, empty, head) {
    const list = h('div.list', null, head || null);
    const moreBox = h('div.more');
    let rows = 0;
    const add = (p) => {
      for (const x of p.list) {
        list.append(row(x));
        rows++;
      }
      if (!rows) list.append(h('div.list-empty', { text: empty }));
      clear(moreBox);
      if (p.next) {
        const btn = h('button.btn', { type: 'button', text: 'MORE' });
        const out = msgLine();
        btn.addEventListener('click', async () => {
          btn.disabled = true;
          btn.textContent = 'LOADING...';
          try {
            add(await more(p.next));
          } catch (e) {
            btn.disabled = false;
            btn.textContent = 'MORE';
            if (!isAuthEnd(e)) setMsg(out, errText(e), 'bad');
          }
        });
        moreBox.append(btn, out);
      }
    };
    add(first);
    return [list, moreBox];
  }

  // Disables (or enables again) every control of a form.
  function lock(form, on) {
    for (const c of form.querySelectorAll('button, input, select, textarea')) {
      if (on) {
        if (!c.disabled) {
          c.disabled = true;
          c.dataset.locked = '1';
        }
      } else if (c.dataset.locked) {
        c.disabled = false;
        delete c.dataset.locked;
      }
    }
  }

  // A form whose submit shows what will happen and asks YES first.
  //   check(): {lines, yes, danger} (may be async; throws a Problem to say what is wrong)
  //   run(op): the change (an API call); done(result): after it worked. The op stays the same until
  //   a change worked, so pressing YES again after a lost answer cannot do it twice.
  function confirmFlow({ form, submit, out, check, run, done }) {
    let op = newOp();
    let working = false;
    let shown = null;
    const box = h('div.confirm', { hidden: true, role: 'group', 'aria-label': 'Confirm' });
    submit.after(box);
    form.noValidate = true;

    function show(c) {
      shown = c;
      box.className = c.danger ? 'confirm confirm-danger' : 'confirm';
      const yes = h(c.danger ? 'button.btn.btn-danger' : 'button.btn.btn-primary', { type: 'button', text: c.yes || 'YES' });
      const back = h('button.btn', { type: 'button', text: 'BACK' });
      yes.addEventListener('click', go2);
      back.addEventListener('click', hide);
      clear(box).append(h('div.confirm-text', null, c.lines.map((l) => h('p', null, l))), h('div.btns', null, yes, back));
      box.hidden = false;
      submit.hidden = true;
      yes.focus();
    }

    function hide() {
      shown = null;
      box.hidden = true;
      submit.hidden = false;
    }

    async function step(fn) {
      if (working) return;
      working = true;
      lock(form, true);
      try {
        await fn();
      } catch (e) {
        if (isAuthEnd(e)) return;
        if (e && e.again) show(e.again);
        else if (!(e instanceof ApiError && e.status === 0)) hide();
        setMsg(out, errText(e), 'bad');
      } finally {
        working = false;
        lock(form, false);
      }
    }

    form.addEventListener('submit', (ev) => {
      ev.preventDefault();
      setMsg(out, '', 'info');
      step(async () => show(await check()));
    });
    form.addEventListener('input', () => {
      if (shown && !working) hide();
    });

    function go2() {
      setMsg(out, '', 'info');
      step(async () => {
        const r = await run(op);
        op = newOp();
        hide();
        if (done) done(r);
      });
    }

    return { hide };
  }

  // A message for the next page shown (after a change: the page is read again with it on top).
  let flash = null;
  const setFlash = (text, kind = 'good') => {
    flash = { text, kind };
  };

  // ---------------------------------------------------------------- the frame, the menu, the login
  const state = { user: null, expires: 0, waiting: null };
  let frameEls = null;

  const PAGES = [
    ['home', 'HOME'],
    ['withdrawals', 'WITHDRAWALS'],
    ['users', 'USERS'],
    ['tx', 'TRANSACTIONS'],
    ['rooms', 'ROOMS'],
    ['settings', 'SETTINGS'],
    ['admin', 'ADMIN'],
    ['log', 'AUDIT LOG', true],
  ];

  function frame() {
    const menuBtn = h('button.btn.menu-btn', { type: 'button', 'aria-expanded': 'false', 'aria-controls': 'nav' });
    const nav = h('nav.nav', { id: 'nav', 'aria-label': 'Pages' });
    const page = h('main.page', { id: 'page', tabIndex: -1 });
    const shell = h(
      'div.shell',
      null,
      h('header.top', null, menuBtn, h('div.top-brand', null, 'WOLF ARENA', h('small', { text: 'ADMIN' }))),
      nav,
      page,
      h('footer.foot', { text: 'All times are India time (IST). Wolf Arena admin panel.' }),
    );
    menuBtn.addEventListener('click', () => setMenu(!shell.classList.contains('menu-open')));
    clear(app).append(shell);
    frameEls = { shell, nav, page, menuBtn };
    setMenu(false);
  }

  function setMenu(open) {
    if (!frameEls) return;
    frameEls.shell.classList.toggle('menu-open', open);
    const b = frameEls.menuBtn;
    b.setAttribute('aria-expanded', open ? 'true' : 'false');
    clear(b).append(open ? 'CLOSE' : 'MENU');
    if (!open && state.waiting) b.append(h('span.nav-count', { text: num(state.waiting), title: 'withdrawals waiting' }));
  }

  function drawNav(active) {
    if (!frameEls) return;
    const items = PAGES.map(([path, label, sub]) => {
      const a = h('a.nav-item', { href: `#/${path}`, cls: `${active === path ? 'on' : ''} ${sub ? 'nav-sub' : ''}` }, h('span', { text: label }));
      if (active === path) a.setAttribute('aria-current', 'page');
      // (the page already shown: no hashchange comes, so the menu closes here)
      a.addEventListener('click', () => setMenu(false));
      if (path === 'withdrawals' && state.waiting) a.append(h('span.nav-count', { text: num(state.waiting), title: 'waiting' }));
      return a;
    });
    const out = h('button.btn.btn-small', { type: 'button', text: 'LOG OUT' });
    out.addEventListener('click', logOut);
    clear(frameEls.nav).append(
      h('div.nav-brand', null, 'WOLF ARENA', h('small', { text: 'ADMIN' })),
      ...items,
      h('div.nav-foot', null, 'Logged in as ', h('b', { text: state.user || '' }), out),
    );
    setMenu(frameEls.shell.classList.contains('menu-open'));
  }

  async function logOut() {
    try {
      await api('POST', 'logout', {});
    } catch (e) {
      if (isAuthEnd(e)) return;
    }
    loggedOut('You are logged out.');
  }

  function loggedOut(message) {
    state.user = null;
    frameEls = null;
    showLogin(message);
  }

  function showLogin(message) {
    document.title = 'Log in - Wolf Arena Admin';
    const name = textBox({ autocomplete: 'username', autocapitalize: 'none', maxLength: 64, id: 'login-name' });
    const pw = h('input', { type: 'password', autocomplete: 'current-password', maxLength: 512, id: 'login-pw' });
    const out = msgLine();
    if (message) setMsg(out, message, 'info');
    const btn = h('button.btn.btn-primary.btn-wide', { type: 'submit', text: 'LOG IN' });
    const form = h('form.card.form', { noValidate: true }, field('NAME', name), field('PASSWORD', pw), out, btn);
    form.addEventListener('submit', async (ev) => {
      ev.preventDefault();
      if (!name.value.trim() || !pw.value) {
        setMsg(out, 'Type the name and the password.', 'bad');
        return;
      }
      lock(form, true);
      btn.textContent = 'CHECKING...';
      try {
        const r = await api('POST', 'login', { name: name.value.trim(), password: pw.value });
        pw.value = '';
        state.user = r.user;
        await start();
      } catch (e) {
        pw.value = '';
        setMsg(out, errText(e), 'bad');
        lock(form, false);
        btn.textContent = 'LOG IN';
        (name.value ? pw : name).focus();
      }
    });
    clear(app).append(h('main.login', null, h('div.login-brand', null, h('b', { text: 'WOLF ARENA' }), h('span', { text: 'ADMIN' })), form));
    name.focus();
  }

  async function start(quiet) {
    const me = await api('GET', 'me', null, quiet);
    state.user = me.user;
    state.expires = me.expires;
    frame();
    await route();
  }

  // ---------------------------------------------------------------- the router
  let gen = 0;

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

  async function route() {
    if (!state.user) return;
    if (!frameEls) frame();
    const { path, id, params } = parseHash();
    const fn = Object.hasOwn(ROUTES, path) ? ROUTES[path] : ROUTES.home;
    const navKey = path === 'user' ? 'users' : Object.hasOwn(ROUTES, path) ? path : 'home';
    setMenu(false);
    drawNav(navKey);
    const my = ++gen;
    const page = frameEls.page;
    clear(page).append(h('p.boot', { text: 'Loading...' }));
    const view = {
      live: () => my === gen && frameEls !== null && frameEls.page === page,
      show(title, ...kids) {
        document.title = `${title} - Wolf Arena Admin`;
        const f = flash;
        flash = null;
        const refresh = h('button.btn.btn-small', { type: 'button', text: 'REFRESH', title: 'Read this page again' });
        refresh.addEventListener('click', () => route());
        put(clear(page), [h('div.page-head', null, h('h2', { text: title }), refresh), f ? h('p.msg.flash', { cls: `msg-${f.kind}`, role: 'status', text: f.text }) : null, kids]);
        drawNav(navKey);
      },
    };
    try {
      await fn(view, params, id);
    } catch (e) {
      if (!view.live() || isAuthEnd(e)) return;
      const again = h('button.btn.btn-primary', { type: 'button', text: 'TRY AGAIN' });
      again.addEventListener('click', () => route());
      view.show('PROBLEM', card(null, h('p.msg.msg-bad', { text: errText(e) }), h('div.btns', null, again)));
    }
    if (view.live()) {
      page.focus({ preventScroll: true });
      window.scrollTo(0, 0);
    }
  }

  // ---------------------------------------------------------------- HOME
  function tile(label, value, sub, href, hot) {
    return h(href ? 'a.tile' : 'div.tile', { href, cls: hot ? 'tile-hot' : '' }, h('div.tile-label', { text: label }), h('div.tile-value', { text: value }), sub ? h('div.tile-sub', { text: sub }) : null);
  }

  const onOff = (v) => badge(v ? 'good' : 'blocked', v ? 'on' : 'off');

  async function pageHome(view) {
    const d = await api('GET', 'home');
    if (!view.live()) return;
    state.waiting = d.withdrawals.n;
    const f = d.features || {};
    const status = h(
      'section.card',
      { cls: d.maintenance ? 'card-warn' : '' },
      h('h3', { text: d.maintenance ? 'MAINTENANCE IS ON: THE GAME IS CLOSED' : 'THE GAME IS OPEN' }),
      d.maintenance ? h('p', { text: `Players see: ${d.maintenance}` }) : null,
      kv([
        ['NOTICE', d.notice || '(none)'],
        ['BUY COINS', onOff(f.buy)],
        ['PAID ROOMS', onOff(f.paid)],
        ['WITHDRAWALS', onOff(f.withdraw)],
        ['GIFTS', onOff(f.gift)],
      ]),
      h('div.btns.section-gap', null, h('a.btn.btn-small', { href: '#/settings', text: 'CHANGE IN SETTINGS' })),
    );
    view.show(
      'HOME',
      h(
        'div.tiles',
        null,
        tile('WITHDRAWALS WAITING', num(d.withdrawals.n), `${num(d.withdrawals.coins)} coins to pay`, '#/withdrawals', d.withdrawals.n > 0),
        tile('PLAYERS', num(d.accounts), `limit ${num(d.limit)}, ${num(d.blocked)} blocked, ${num(d.moved)} moved`, '#/users'),
        tile('PLAYING NOW', num(d.seen5m), `last 5 minutes; ${num(d.seen24h)} in 24 hours`, '#/users'),
        tile('NEW TODAY', num(d.new_today), 'accounts made today', hrefOf('users', { sort: 'created' })),
        tile(DEP, num(d.deposit), 'in all wallets', hrefOf('users', { sort: 'deposit' })),
        tile(WIN, num(d.winning), 'in all wallets', hrefOf('users', { sort: 'winning' })),
        tile('IN ROOMS NOW', num(d.escrow), 'coins held by open and running rooms', '#/rooms'),
        tile('ROOMS', `${num(d.rooms.open)} open`, `${num(d.rooms.running)} running`, '#/rooms'),
        tile('PAID TODAY', `₹${d.orders_today.inr}`, plural(d.orders_today.n, 'coin order', 'coin orders'), hrefOf('tx', { tab: 'orders', state: 'paid' })),
        d.orphans && d.orphans.n > 0
          ? tile('TO REFUND BY UPI', `₹${d.orphans.inr}`, `${plural(d.orphans.n, 'payment', 'payments')} after a delete: no coins went anywhere`, hrefOf('tx', { tab: 'orders', state: 'orphan' }), true)
          : null,
      ),
      h('div.grid2', null, status, bonusCard()),
    );
  }

  // BONUS TO ALL: amount, wallet, reason; PREVIEW shows how many players get it and the total, YES
  // gives it (the server pays only if the number of players is still the one shown).
  function bonusCard() {
    const amount = numberBox({ maxLength: 5, placeholder: 'e.g. 10' });
    const wallet = radios('WALLET', [['deposit', DEP], ['winning', WIN]], 'deposit');
    const reason = textBox({ maxLength: 80, placeholder: 'e.g. Welcome bonus' });
    const once = h('input', { type: 'checkbox', checked: true });
    const out = msgLine();
    const submit = h('button.btn.btn-primary', { type: 'submit', text: 'PREVIEW' });
    const form = h(
      'form.form',
      null,
      field('COINS FOR EACH PLAYER', amount, 'A whole number from 1 to 10,000.'),
      wallet.box,
      field('REASON (PLAYERS READ IT)', reason, 'Each player reads "Bonus: <reason>" in the coin history. The reason "Welcome bonus" (any case) is the player\'s welcome bonus: one per player, so if they later bring this account onto a new phone (RESTORE COINS), the new account\'s own welcome bonus goes back.'),
      h(
        'label.check',
        null,
        once,
        h('span', null, 'Only players who never had a bonus with this reason. For the reason "Welcome bonus" this also leaves out players who got the welcome bonus when they joined.'),
      ),
      out,
      submit,
    );
    let ask = null;
    const lines = (count, total) => [
      `Give ${num(ask.amount)} ${walletName(ask.wallet)} to ${plural(count, 'player', 'players')}?`,
      `${num(total)} coins in all. Reason: ${ask.reason}`,
      ask.once ? 'Players who had this bonus already are left out.' : 'Every open account gets it, even if it had this bonus before.',
    ];
    confirmFlow({
      form,
      submit,
      out,
      async check() {
        const a = intOf(amount.value, 1, 10000);
        if (a === null) throw new Problem('The coins: a whole number from 1 to 10,000.');
        const r = reason.value.trim();
        if (!r) throw new Problem('Write the reason: the players read it.');
        ask = { amount: a, wallet: wallet.value, reason: r, once: once.checked };
        const p = await api('GET', 'bonus/preview', { amount: a, wallet: ask.wallet, reason: r, once: ask.once ? 1 : 0 });
        if (p.count < 1) throw new Problem('No player would get it: every open account had this bonus already, or there are none.');
        ask.expect = p.count;
        return { lines: lines(p.count, p.total), yes: 'YES, GIVE IT', danger: false };
      },
      async run(op) {
        try {
          return await api('POST', 'bonus', { ...ask, op });
        } catch (e) {
          if (e instanceof ApiError && e.status === 409 && e.body.err === 'count' && e.body.count > 0) {
            ask.expect = e.body.count;
            e.again = { lines: lines(e.body.count, e.body.total), yes: 'YES, GIVE IT', danger: false };
          }
          throw e;
        }
      },
      done(r) {
        setMsg(
          out,
          r.again
            ? 'This bonus was given already (the same press arrived twice): nothing more was paid.'
            : `Done: ${plural(r.count, 'player', 'players')} got ${num(ask.amount)} ${walletName(ask.wallet)} each, ${num(r.total)} in all.`,
          'good',
        );
        amount.value = '';
        reason.value = '';
      },
    });
    return card('BONUS TO ALL', h('p.help', { text: 'Gives coins to every open account at once. Blocked and moved accounts get nothing.' }), form);
  }

  // ---------------------------------------------------------------- WITHDRAWALS
  const WD_STATES = [
    ['requested', 'WAITING'],
    ['paid', 'DONE'],
    ['rejected', 'REJECTED'],
    ['all', 'ALL'],
  ];
  const WD_TEXT = { requested: 'waiting', paid: 'done', rejected: 'rejected' };

  function tabs(items, active) {
    return h(
      'div.tabs',
      { role: 'navigation' },
      items.map(([key, label, href, count]) =>
        h('a.tab', { href, cls: key === active ? 'on' : '', 'aria-current': key === active ? 'page' : null }, label, count !== undefined && count !== null ? h('small', { text: num(count) }) : null),
      ),
    );
  }

  async function pageWithdrawals(view, params) {
    const st = WD_STATES.some(([k]) => k === params.get('state')) ? params.get('state') : 'requested';
    const first = await api('GET', 'withdrawals', { state: st });
    if (!view.live()) return;
    state.waiting = first.counts.requested.n;
    const c = first.counts;
    const [list, more] = pager(
      first,
      (after) => api('GET', 'withdrawals', { state: st, after }),
      withdrawalItem,
      st === 'requested' ? 'Nothing is waiting.' : 'None.',
    );
    view.show(
      'WITHDRAWALS',
      tabs(WD_STATES.map(([k, label]) => [k, label, hrefOf('withdrawals', { state: k }), k === 'all' ? null : c[k].n]), st),
      st === 'requested'
        ? h('p.help', {
            text: `${num(c.requested.n)} waiting, ${num(c.requested.coins)} coins in all, oldest first. Pay each one from your UPI app to the UPI id shown, then mark it DONE. REJECT gives the coins back to the player's ${WIN}.`,
          })
        : null,
      list,
      more,
    );
  }

  function withdrawalItem(w) {
    const item = h(
      'div.item',
      null,
      h('div.item-top', null, h('span.item-name.big', { text: `${num(w.amount)} coins` }), badge(w.state === 'requested' ? 'waiting' : w.state === 'paid' ? 'done' : 'rejected', WD_TEXT[w.state]), w.player !== 'open' ? badge(w.player) : null),
      h('div.item-line', null, h('span.lbl', { text: 'PLAYER' }), who(w.pid, w.name)),
      h('div.copy-row.item-line', null, h('span.lbl', { text: 'UPI' }), h('span.mono', { text: w.upi }), copyButton(w.upi, 'COPY UPI')),
      h('div.item-line', null, `Asked ${when(w.created)}`),
      h('div.item-line', null, h('span.lbl', { text: 'ID' }), h('span.mono', { text: w.wid })),
    );
    if (w.state === 'requested') item.append(answerForm(w, item));
    else {
      item.append(
        h(
          'div.item-line',
          null,
          h('b', { text: w.state === 'paid' ? 'DONE' : 'REJECTED' }),
          ` by ${w.by || '-'}, ${when(w.done_at)}`,
          w.note ? [h('span.sep', { text: '·' }), w.state === 'paid' ? 'Note: ' : 'Reason: ', w.note] : null,
        ),
      );
    }
    return item;
  }

  function answerForm(w, item) {
    const pick = select(
      [
        ['', 'Choose: DONE or REJECT'],
        ['paid', 'DONE: I have paid it'],
        ['rejected', 'REJECT: coins go back to the player'],
      ],
      '',
    );
    const note = textBox({ maxLength: 120, id: uid('f') });
    const noteLabel = h('label', { htmlFor: note.id, text: 'NOTE (OPTIONAL), E.G. THE BANK REFERENCE' });
    pick.addEventListener('change', () => {
      noteLabel.textContent = pick.value === 'rejected' ? 'REASON (THE PLAYER READS IT)' : 'NOTE (OPTIONAL), E.G. THE BANK REFERENCE';
    });
    const out = msgLine();
    const submit = h('button.btn.btn-primary', { type: 'submit', text: 'SAVE' });
    const form = h('form.form.item-actions', null, field('ANSWER', pick), h('div.field', null, noteLabel, note), out, submit);
    let action = '';
    confirmFlow({
      form,
      submit,
      out,
      check() {
        action = pick.value;
        if (!action) throw new Problem('Choose DONE or REJECT.');
        if (action === 'rejected' && !note.value.trim()) throw new Problem('Write the reason: the player reads it.');
        return action === 'paid'
          ? { lines: [`Mark ${num(w.amount)} coins to ${w.upi} as DONE?`, 'Only after the money has really been sent.'], yes: 'YES, DONE' }
          : { lines: [`REJECT ${num(w.amount)} coins to ${w.upi}?`, `The coins go back to the player's ${WIN}.`], yes: 'YES, REJECT', danger: true };
      },
      run: (op) => api('POST', 'withdrawals/answer', { wid: w.wid, action, note: note.value.trim(), op }),
      done(r) {
        if (state.waiting) state.waiting = Math.max(0, state.waiting - (r.again ? 0 : 1));
        drawNav('withdrawals');
        const text = r.state === 'paid' ? 'Marked DONE.' : `Rejected: ${num(w.amount)} coins went back to the player's ${WIN}.`;
        const moved = r.back_to && r.back_to !== w.pid ? [' (to the account the player moved to: ', who(r.back_to), ')'] : null;
        form.replaceWith(h('p.msg.msg-good', null, r.again ? 'This was answered already by the same press: nothing more changed. ' : '', text, moved));
        const b = item.querySelector('.badge');
        if (b) b.replaceWith(badge(r.state === 'paid' ? 'done' : 'rejected', WD_TEXT[r.state]));
      },
    });
    return form;
  }

  // ---------------------------------------------------------------- USERS
  const SORTS = [
    ['seen', 'LAST SEEN, NEWEST FIRST'],
    ['deposit', `MOST ${DEP}`],
    ['winning', `MOST ${WIN}`],
    ['created', 'NEWEST ACCOUNTS'],
  ];

  async function pageUsers(view, params) {
    const q = (params.get('q') || '').trim().slice(0, 40);
    const sort = SORTS.some(([k]) => k === params.get('sort')) ? params.get('sort') : 'seen';
    const first = await api('GET', 'users', { q, sort });
    if (!view.live()) return;
    const search = h('input', { type: 'search', value: q, maxLength: 40, placeholder: 'A name, or the start of an id', autocomplete: 'off', spellcheck: false });
    const order = select(SORTS, sort);
    const form = h('form.filters', { noValidate: true, role: 'search' }, field('SEARCH', search), field('ORDER', order), h('button.btn.btn-primary', { type: 'submit', text: 'SEARCH' }));
    form.addEventListener('submit', (ev) => {
      ev.preventDefault();
      go(hrefOf('users', { q: search.value.trim(), sort: order.value === 'seen' ? '' : order.value }));
    });
    order.addEventListener('change', () => form.requestSubmit());
    const head = h('div.uhead', null, ['NAME', 'ID', DEP, WIN, 'LAST SEEN', 'VERSION', 'STATE'].map((t) => h('span', { text: t })));
    const [list, more] = pager(first, (after) => api('GET', 'users', { q, sort, after }), userRow, q ? 'No player has this name or id.' : 'No players yet.', head);
    view.show('USERS', form, h('p.help', { text: q ? `${plural(first.count, 'player', 'players')} found.` : `${plural(first.count, 'player', 'players')} in all.` }), list, more);
  }

  function userRow(u) {
    return h(
      'a.item.urow',
      { href: userHref(u.id) },
      h('span.u-name', { text: u.name || '(no name)' }),
      h('span.u-state', null, badge(u.state)),
      h('span.u-dep', null, h('span.lbl', { text: 'DEPOSIT' }), num(u.deposit)),
      h('span.u-win', null, h('span.lbl', { text: 'WINNING' }), num(u.winning)),
      h('span.u-idver', null, h('span.u-id.mono', { text: short(u.id) }), h('span.u-sep', { text: ' · ' }), h('span.u-ver', { text: u.ver ? `v${u.ver}` : 'v-' })),
      h('span.u-seen', { text: ago(u.seen) }),
    );
  }

  // ---------------------------------------------------------------- one player
  async function pageUser(view, params, id) {
    if (!ID_RE.test(id)) throw new ApiError(400, { msg: 'That is not a player id (32 characters 0-9 a-f).' });
    const [d, gifts] = await Promise.all([api('GET', 'user', { id }), api('GET', 'ledger', { pid: id, kind: 'gift' })]);
    if (!view.live()) return;
    const a = d.account;
    const reload = () => route();
    const name = a ? a.name || '(no name)' : d.deleted && d.deleted.name ? d.deleted.name : `deleted player ${short(id)}`;
    const top = [];
    if (!a) {
      top.push(
        card(
          null,
          h('p', null, badge('deleted'), ' ', d.deleted ? `Deleted ${when(d.deleted.at)} by ${d.deleted.by}. Reason: ${d.deleted.reason || '-'}` : 'This account is not there any more.'),
          h('p.help', { text: 'Its history stays below.' }),
        ),
      );
    } else {
      if (a.state === 'blocked') {
        top.push(
          h(
            'section.card.card-warn',
            null,
            h('h3', { text: 'BLOCKED' }),
            h('p', { text: d.block ? `Blocked ${when(d.block.at)} by ${d.block.by}. Reason: ${d.block.reason || '-'}` : 'Blocked.' }),
            h('p.help', { text: 'The game refuses this account: no matches, coins or chat. Its coins stay. UNBLOCK opens it again.' }),
          ),
        );
      }
      if (a.state === 'moved') {
        top.push(
          card(
            'MOVED TO ANOTHER PHONE',
            h('p', null, 'A recovery moved this player to a new account: ', who(a.moved_to, a.moved_to_name), `, ${when(a.closed_at)}. Its coins are there now; change them there.`),
          ),
        );
      }
      top.push(
        h(
          'div.wallets',
          null,
          h('div.wallet.wallet-dep', null, h('span', { text: DEP }), h('b', { text: num(a.deposit) })),
          h('div.wallet.wallet-win', null, h('span', { text: WIN }), h('b', { text: num(a.winning) })),
        ),
      );
    }
    const info = a
      ? card(
          'PLAYER',
          kv([
            ['NAME', a.name || '(no name)'],
            ['STATE', badge(a.state)],
            ['ID', h('span.copy-row', null, h('span.mono', { text: a.id }), copyButton(a.id, 'COPY ID'))],
            ['VERSION', a.ver ? `v${a.ver}` : '-'],
            ['JOINED', when(a.created)],
            ['LAST SEEN', `${when(a.seen)} (${ago(a.seen)})`],
            ['COINS BOUGHT', num(a.paid_coins)],
            ['RECOVERY CODE', a.has_code ? 'set' : 'not set'],
            ['CLOUD SAVE', a.restore_at ? when(a.restore_at) : 'none'],
            ['IN A ROOM NOW', a.active ? ['yes: ', h('a.mono', { href: hrefOf('tx', { ref: a.active }), text: a.active })] : 'no'],
            d.moved_from.length ? ['MOVED FROM', d.moved_from.map((m, i) => [i ? ', ' : '', who(m.id, m.name)])] : null,
          ]),
        )
      : card('PLAYER', kv([['ID', h('span.copy-row', null, h('span.mono', { text: id }), copyButton(id, 'COPY ID'))]]));
    const actions = [];
    if (a) {
      if (a.state !== 'moved') actions.push(coinsCard(a, reload));
      if (a.state === 'open') actions.push(blockCard(a, reload));
      if (a.state === 'blocked') actions.push(unblockCard(a, reload));
      // never DELETE a blocked player: its phone would be back at once as a new player
      if (a.state !== 'blocked') actions.push(deleteCard(a, reload));
    }
    const [ledgerList, ledgerMore] = pager(d.ledger, (before) => api('GET', 'ledger', { pid: id, before }), (r) => ledgerRow(r, false), 'No coin history.');
    const [giftList, giftMore] = pager(gifts, (before) => api('GET', 'ledger', { pid: id, kind: 'gift', before }), (r) => ledgerRow(r, false), 'No gifts sent or received.');
    view.show(
      name,
      ...top,
      h('div.grid2', null, info, actions.length ? h('div', null, actions) : null),
      h('h3.card-title.section-gap', { text: 'COIN HISTORY' }),
      ledgerList,
      ledgerMore,
      h('h3.card-title', { text: 'GIFTS' }),
      giftList,
      giftMore,
      h('h3.card-title', { text: 'WITHDRAWALS' }),
      simpleList(d.withdrawals, (w) => withdrawalItem({ ...w, pid: id, name: a ? a.name : null, player: a ? a.state : 'deleted' }), 'No withdrawals.'),
      h('h3.card-title', { text: 'ROOMS' }),
      simpleList(d.rooms, (r) => playerRoomRow(r), 'No paid rooms.'),
      h('h3.card-title', { text: 'COIN ORDERS' }),
      simpleList(d.orders, orderRow, 'No coin orders.'),
      h('h3.card-title', { text: 'ADMIN ACTIONS' }),
      simpleList(d.log, (l) => logRow({ ...l, target: id, name: a ? a.name : null }), 'No admin action on this player.'),
      h('div.btns', null, h('a.btn.btn-small', { href: hrefOf('log', { target: id }), text: 'ALL OF THEM IN THE AUDIT LOG' })),
    );
  }

  const simpleList = (rows, row, empty) => h('div.list', null, rows.length ? rows.map(row) : h('div.list-empty', { text: empty }));

  function confirmName(a) {
    return textBox({ maxLength: 80, placeholder: `${a.name || ''} or ${short(a.id)}`, autocapitalize: 'none' });
  }

  function nameMatches(a, typed) {
    const t = typed.trim();
    return !!t && ((a.name && t.toLowerCase() === a.name.toLowerCase()) || t.toLowerCase() === short(a.id));
  }

  function coinsCard(a, reload) {
    const action = radios('ADD OR MINUS', [['add', 'ADD'], ['minus', 'MINUS']], 'add');
    const wallet = radios('WALLET', [['deposit', DEP], ['winning', WIN]], 'deposit');
    const amount = numberBox({ maxLength: 6, placeholder: 'e.g. 50' });
    const reason = textBox({ maxLength: 120 });
    const out = msgLine();
    const submit = h('button.btn.btn-primary', { type: 'submit', text: 'CHECK' });
    const form = h('form.form', null, action.box, wallet.box, field('AMOUNT', amount, 'A whole number from 1 to 100,000.'), field('REASON (THE PLAYER READS IT)', reason), out, submit);
    let ask = null;
    confirmFlow({
      form,
      submit,
      out,
      check() {
        const n = intOf(amount.value, 1, 100000);
        if (n === null) throw new Problem('The amount: a whole number from 1 to 100,000.');
        const r = reason.value.trim();
        if (!r) throw new Problem('Write the reason: the player reads it.');
        ask = { id: a.id, action: action.value, wallet: wallet.value, amount: n, reason: r };
        const add = ask.action === 'add';
        return {
          lines: [`${add ? 'ADD' : 'MINUS'} ${num(n)} ${walletName(ask.wallet)} ${add ? 'to' : 'from'} ${a.name || short(a.id)}?`, `The player reads "${add ? 'Added' : 'Removed'} by admin: ${r}".`],
          yes: add ? 'YES, ADD' : 'YES, MINUS',
          danger: !add,
        };
      },
      run: (op) => api('POST', 'user/coins', { ...ask, op }),
      done(r) {
        setFlash(r.again ? 'This was done already (the same press arrived twice): nothing more changed.' : `Done. Now ${DEP} ${num(r.deposit)}, ${WIN} ${num(r.winning)}.`);
        reload();
      },
    });
    return card('ADD OR MINUS COINS', form);
  }

  function blockCard(a, reload) {
    const reason = textBox({ maxLength: 120 });
    const typed = confirmName(a);
    const out = msgLine();
    const submit = h('button.btn.btn-danger', { type: 'submit', text: 'BLOCK' });
    const form = h(
      'form.form',
      null,
      h('p.help', { text: 'The game refuses a blocked player at once: no matches, coins or chat logins. The coins stay. You can UNBLOCK later.' }),
      field('REASON', reason),
      field("TYPE THE PLAYER'S NAME TO CONFIRM", typed, `Or the first 8 characters of the id: ${short(a.id)}`),
      out,
      submit,
    );
    confirmFlow({
      form,
      submit,
      out,
      check() {
        if (!reason.value.trim()) throw new Problem('Write the reason.');
        if (!nameMatches(a, typed.value)) throw new Problem("That is not this player's name (or the first 8 characters of the id).");
        return { lines: [`BLOCK ${a.name || short(a.id)}?`, `Reason: ${reason.value.trim()}`], yes: 'YES, BLOCK', danger: true };
      },
      run: (op) => api('POST', 'user/block', { id: a.id, reason: reason.value.trim(), confirm: typed.value.trim(), op }),
      done(r) {
        setFlash(r.again ? 'Blocked already by the same press.' : 'Blocked. The game refuses this player now.');
        reload();
      },
    });
    return h('section.card.card-danger', null, h('h3', { text: 'BLOCK' }), form);
  }

  function unblockCard(a, reload) {
    const reason = textBox({ maxLength: 120 });
    const out = msgLine();
    const submit = h('button.btn.btn-primary', { type: 'submit', text: 'UNBLOCK' });
    const form = h(
      'form.form',
      null,
      h('p.help', {
        text: 'A blocked player cannot be deleted: its phone would start again at once as a new player, with the welcome bonus. To keep the player out, keep the block. To let the phone start again, UNBLOCK, then DELETE.',
      }),
      field('REASON (OPTIONAL)', reason),
      out,
      submit,
    );
    confirmFlow({
      form,
      submit,
      out,
      check: () => ({ lines: [`UNBLOCK ${a.name || short(a.id)}? The player can play again at once.`], yes: 'YES, UNBLOCK' }),
      run: (op) => api('POST', 'user/unblock', { id: a.id, reason: reason.value.trim(), op }),
      done(r) {
        setFlash(r.again ? 'Unblocked already by the same press.' : 'Unblocked. The player can play again.');
        reload();
      },
    });
    return card('UNBLOCK', form);
  }

  function deleteCard(a, reload) {
    const reason = textBox({ maxLength: 120 });
    const typed = confirmName(a);
    const out = msgLine();
    const submit = h('button.btn.btn-danger', { type: 'submit', text: 'DELETE' });
    const form = h(
      'form.form',
      null,
      h('p.help', {
        text: `Removes the account, so its phone starts again as a new player (to keep someone out, BLOCK instead). Waiting withdrawals are rejected (the coins back to ${WIN}), then the coins left are written off. Not while the player is in a paid room, or started a payment in the last 24 hours that has not come in. A payment that still arrives after the delete adds no coins: it shows under COIN ORDERS as PAID, PLAYER DELETED, to refund by UPI. The history stays: the same phone comes back with the same id, and its coin history still shows the old rows, with this reason and the rejected withdrawals.`,
      }),
      field('REASON (THE PLAYER MAY READ IT)', reason),
      field("TYPE THE PLAYER'S NAME TO CONFIRM", typed, `Or the first 8 characters of the id: ${short(a.id)}`),
      out,
      submit,
    );
    confirmFlow({
      form,
      submit,
      out,
      check() {
        if (!reason.value.trim()) throw new Problem('Write the reason.');
        if (!nameMatches(a, typed.value)) throw new Problem("That is not this player's name (or the first 8 characters of the id).");
        return {
          lines: [`DELETE ${a.name || short(a.id)} for ever?`, `${num(a.deposit)} ${DEP} and ${num(a.winning)} ${WIN} are written off. This cannot be undone.`],
          yes: 'YES, DELETE',
          danger: true,
        };
      },
      run: (op) => api('POST', 'user/delete', { id: a.id, reason: reason.value.trim(), confirm: typed.value.trim(), op }),
      done(r) {
        setFlash(r.again ? 'Deleted already by the same press.' : 'Deleted. Its history stays on this page.');
        reload();
      },
    });
    return h('section.card.card-danger', null, h('h3', { text: 'DELETE' }), form);
  }

  function playerRoomRow(r) {
    return h(
      'div.item',
      null,
      h('div.item-top', null, h('span.item-name', { text: r.name || 'Room' }), roomBadge(r.state), r.host ? badge('this', 'host') : null),
      h(
        'div.item-line',
        null,
        `Fee ${num(r.fee)}`,
        h('span.sep', { text: '·' }),
        `${r.size} v ${r.size}`,
        h('span.sep', { text: '·' }),
        `team ${teamOf(r.team)}`,
        h('span.sep', { text: '·' }),
        `entry ${r.st}`,
        r.prize ? [h('span.sep', { text: '·' }), `prize ${num(r.prize)}`] : null,
      ),
      h('div.item-line', null, when(r.created), h('span.sep', { text: '·' }), h('span.mono', { text: r.tid })),
    );
  }

  // ---------------------------------------------------------------- TRANSACTIONS
  const KINDS = [
    ['gift', 'Gifts'],
    ['admin_bonus', 'BONUS TO ALL'],
    ['admin', 'ADD / MINUS by admin'],
    ['buy', 'Coins bought'],
    ['withdraw', 'Withdrawals'],
    ['withdraw_back', 'Withdrawals rejected (coins back)'],
    ['fee', 'Room fees'],
    ['prize', 'Prizes'],
    ['refund', 'Room refunds'],
    ['bonus', 'Welcome bonus (one per player)'],
    ['recover_out', 'Moved to a new phone'],
    ['recover_in', 'Moved from an old phone'],
    ['writeoff', 'Written off (deleted)'],
    ['start', 'Start coins (test)'],
    ['daily', 'Daily coins (test)'],
    ['test', 'Test coins'],
  ];
  const KIND_TEXT = Object.fromEntries(KINDS);

  function amountSpan(label, v) {
    return h('span.nowrap', null, h('span.lbl', { text: label }), h('b', { cls: v > 0 ? 'plus' : v < 0 ? 'minus' : '', text: signed(v) }));
  }

  // A reference: a link to what it is (the other player of a gift, the orders, or every row with it).
  function refLink(r) {
    if (!r.ref) return null;
    if (r.kind === 'gift' && ID_RE.test(r.ref)) return ['with ', h('a', { href: userHref(r.ref), text: r.note || `player ${short(r.ref)}` })];
    // a welcome bonus taken back (one per player): the old account restored onto this one
    if (r.kind === 'bonus' && ID_RE.test(r.ref)) return ['restored from ', who(r.ref)];
    if (r.kind === 'buy') return h('a.mono', { href: hrefOf('tx', { tab: 'orders', q: r.ref }), text: r.ref });
    return h('a.mono', { href: hrefOf('tx', { ref: r.ref }), text: r.ref });
  }

  function ledgerRow(r, showWho = true) {
    return h(
      'div.item',
      null,
      h('div.item-top', null, h('span.item-name.lrow-reason', { text: r.reason }), badge('kind', KIND_TEXT[r.kind] || r.kind)),
      h('div.lrow-amounts', null, amountSpan('DEPOSIT', r.deposit), amountSpan('WINNING', r.w), h('span.nowrap', null, h('span.lbl', { text: 'COINS AFTER' }), num(r.bal))),
      h(
        'div.item-line',
        null,
        when(r.at),
        showWho ? [h('span.sep', { text: '·' }), who(r.pid, r.name)] : null,
        r.ref ? [h('span.sep', { text: '·' }), refLink(r)] : null,
      ),
    );
  }

  const ORDER_STATES = [
    ['', 'ALL'],
    ['paid', 'PAID'],
    ['pending', 'PENDING'],
    ['failed', 'FAILED'],
    ['expired', 'EXPIRED'],
    ['orphan', 'PAID, PLAYER DELETED'],
  ];

  function orderRow(o) {
    return h(
      'div.item',
      null,
      h('div.item-top', null, h('span.item-name.big', { text: `₹${o.inr}` }), badge(o.state, o.state === 'orphan' ? 'paid, player deleted' : o.state)),
      h('div.item-line', null, `${num(o.coins)} coins (pack ${o.pack})`, h('span.sep', { text: '·' }), who(o.pid, o.name)),
      o.state === 'orphan'
        ? h('div.item-line.warn-line', { text: `Paid after this player was deleted: no coins went anywhere. Refund ₹${o.inr} by UPI (the UTR below is the payment).` })
        : null,
      h(
        'div.item-line',
        null,
        `Made ${when(o.created)}`,
        o.paid_at ? [h('span.sep', { text: '·' }), `paid ${when(o.paid_at)}`] : null,
        o.utr ? [h('span.sep', { text: '·' }), 'UTR ', h('span.mono', { text: o.utr })] : null,
        h('span.sep', { text: '·' }),
        h('span.mono', { text: o.oid }),
      ),
    );
  }

  async function pageTx(view, params) {
    const tab = params.get('tab') === 'orders' ? 'orders' : 'ledger';
    const tabBar = tabs(
      [
        ['ledger', 'COIN HISTORY', '#/tx'],
        ['orders', 'COIN ORDERS', hrefOf('tx', { tab: 'orders' })],
      ],
      tab,
    );
    if (tab === 'orders') {
      const f = { state: ORDER_STATES.some(([k]) => k === params.get('state')) ? params.get('state') || '' : '', q: (params.get('q') || '').trim().slice(0, 40) };
      const first = await api('GET', 'orders', f);
      if (!view.live()) return;
      const st = select(ORDER_STATES, f.state);
      const q = h('input', { type: 'search', value: f.q, maxLength: 40, placeholder: 'Order id, UTR, or a player', autocomplete: 'off', spellcheck: false });
      const form = h('form.filters', { noValidate: true, role: 'search' }, field('STATE', st), field('SEARCH', q), h('button.btn.btn-primary', { type: 'submit', text: 'SEARCH' }));
      form.addEventListener('submit', (ev) => {
        ev.preventDefault();
        go(hrefOf('tx', { tab: 'orders', state: st.value, q: q.value.trim() }));
      });
      const [list, more] = pager(first, (after) => api('GET', 'orders', { ...f, after }), orderRow, 'No coin orders.');
      view.show('TRANSACTIONS', tabBar, form, list, more);
      return;
    }
    const f = {
      q: (params.get('q') || '').trim().slice(0, 40),
      kind: KINDS.some(([k]) => k === params.get('kind')) ? params.get('kind') : '',
      from: /^\d{4}-\d{2}-\d{2}$/.test(params.get('from') || '') ? params.get('from') : '',
      to: /^\d{4}-\d{2}-\d{2}$/.test(params.get('to') || '') ? params.get('to') : '',
      ref: (params.get('ref') || '').trim().slice(0, 64),
    };
    const first = await api('GET', 'ledger', f);
    if (!view.live()) return;
    const q = h('input', { type: 'search', value: f.q, maxLength: 40, placeholder: 'A name, or the start of an id', autocomplete: 'off', spellcheck: false });
    const kind = select([['', 'ALL KINDS'], ...KINDS], f.kind);
    const from = h('input', { type: 'date', value: f.from });
    const to = h('input', { type: 'date', value: f.to });
    const ref = textBox({ value: f.ref, maxLength: 64, placeholder: 'WA..., WD..., a room, L12' });
    const clearBtn = h('a.btn', { href: '#/tx', text: 'CLEAR' });
    const form = h(
      'form.filters',
      { noValidate: true, role: 'search' },
      field('PLAYER', q),
      field('KIND', kind),
      field('FROM (DAY)', from),
      field('TO (DAY)', to),
      field('REFERENCE', ref),
      h('div.btns', null, h('button.btn.btn-primary', { type: 'submit', text: 'SEARCH' }), clearBtn),
    );
    form.addEventListener('submit', (ev) => {
      ev.preventDefault();
      go(hrefOf('tx', { q: q.value.trim(), kind: kind.value, from: from.value, to: to.value, ref: ref.value.trim() }));
    });
    kind.addEventListener('change', () => form.requestSubmit());
    const [list, more] = pager(first, (before) => api('GET', 'ledger', { ...f, before }), (r) => ledgerRow(r, true), 'No rows match.');
    view.show('TRANSACTIONS', tabBar, form, h('p.help', { text: `Every coin that moved, newest first. ${DEP} and ${WIN} show the change of each wallet; COINS AFTER is the player's total after it.` }), list, more);
  }

  // ---------------------------------------------------------------- ROOMS
  const ROOM_STATES = [
    ['all', 'ALL'],
    ['open', 'OPEN'],
    ['running', 'RUNNING'],
    ['done', 'PAID OUT'],
    ['refunded', 'REFUNDED'],
  ];
  const ROOM_TEXT = { open: 'open', running: 'running', done: 'paid out', refunded: 'refunded' };
  const roomBadge = (s) => {
    const k = s === 'started' ? 'running' : s;
    return badge(k === 'done' ? 'done' : k === 'open' ? 'waiting' : k, ROOM_TEXT[k] || k);
  };
  const WHY = {
    cancel: 'host closed the room',
    timeout: 'match did not start in time',
    noreport: 'no result was reported',
    novotes: 'no result was agreed',
    split: 'players did not agree on the result',
    draw: 'draw',
    nowinner: 'no winner',
    admin: 'refunded by admin',
  };

  // a team as the game numbers them (1, 2); none before the start
  const teamOf = (t) => (Number.isInteger(t) && t >= 0 ? String(t + 1) : '-');

  // what an entry paid: held now (and how much of it came from WINNING), or not taken yet (a host
  // pays at the start), or given back / paid out
  function feeText(e) {
    const live = e.st === 'paid' || e.st === 'in';
    if (live && !e.held) return `${num(e.amt)}, not taken yet`;
    return `${num(e.amt)}${e.win_amt ? ` (${num(e.win_amt)} from WINNING)` : ''}`;
  }

  async function pageRooms(view, params) {
    const st = ROOM_STATES.some(([k]) => k === params.get('state')) ? params.get('state') : 'all';
    const first = await api('GET', 'rooms', { state: st });
    if (!view.live()) return;
    const c = first.counts;
    const [list, more] = pager(first, (after) => api('GET', 'rooms', { state: st, after }), roomItem, 'No rooms here.');
    view.show(
      'ROOMS',
      tabs(ROOM_STATES.map(([k, label]) => [k, label, hrefOf('rooms', { state: k === 'all' ? '' : k }), k === 'all' ? null : c[k]]), st),
      h('p.help', { text: 'Paid rooms, newest first. STUCK: past its time and not settled yet. FORCE REFUND gives every held fee back to the wallet it came from.' }),
      list,
      more,
    );
  }

  function roomItem(r) {
    const name = (pid) => {
      const e = r.entries.find((x) => x.pid === pid);
      return e ? e.name : short(pid);
    };
    const out = r.outcome;
    const item = h(
      'div.item',
      null,
      h('div.item-top', null, h('span.item-name', { text: r.name || 'Room' }), roomBadge(r.state), r.stuck ? badge('stuck') : null),
      h(
        'div.item-line',
        null,
        h('b', { text: `Fee ${num(r.fee)}` }),
        h('span.sep', { text: '·' }),
        `${r.size} v ${r.size}`,
        h('span.sep', { text: '·' }),
        `code ${r.code}`,
        h('span.sep', { text: '·' }),
        r.public ? 'public' : 'private',
        r.pw ? ' with password' : '',
      ),
      h('div.item-line', null, 'Host ', who(r.host, r.host_name), h('span.sep', { text: '·' }), `made ${when(r.created)}`, r.ended ? [h('span.sep', { text: '·' }), `ended ${when(r.ended)}`] : null),
      h(
        'div.item-line',
        null,
        h('span.lbl', { text: 'COINS HELD' }),
        h('b', { text: num(r.escrow) }),
        h('span.sep', { text: '·' }),
        h('span.lbl', { text: 'POT' }),
        h('b', { text: num(r.pot) }),
        out
          ? [
              h('span.sep', { text: '·' }),
              out.win_team >= 0
                ? `Won by team ${out.win_team + 1}: ${(out.winners || []).map(name).join(', ') || '-'}, ${num(out.prize_each)} each`
                : `No winner: ${WHY[out.why] || out.why || '-'}`,
            ]
          : null,
      ),
      r.entries.length
        ? h(
            'table.entries',
            null,
            h('thead', null, h('tr', null, ['PLAYER', 'TEAM', 'FEE PAID', 'ENTRY'].map((t) => h('th', { text: t })))),
            h(
              'tbody',
              null,
              r.entries.map((e) =>
                h(
                  'tr',
                  null,
                  h('td', null, who(e.pid, e.name)),
                  h('td', { text: teamOf(e.team) }),
                  h('td', { text: feeText(e) }),
                  h('td', { text: `${e.st}${e.prize ? `, prize ${num(e.prize)}` : ''}` }),
                ),
              ),
            ),
          )
        : null,
    );
    if (r.state === 'open' || r.state === 'running') item.append(refundForm(r, item));
    return item;
  }

  function refundForm(r, item) {
    const reason = textBox({ maxLength: 120 });
    const out = msgLine();
    const submit = h('button.btn.btn-danger', { type: 'submit', text: 'FORCE REFUND' });
    const form = h('form.form.item-actions', null, field('REASON FOR A FORCE REFUND', reason), out, submit);
    const held = r.entries.filter((e) => (e.st === 'paid' || e.st === 'in') && e.held).length;
    confirmFlow({
      form,
      submit,
      out,
      check() {
        if (!reason.value.trim()) throw new Problem('Write the reason.');
        return {
          lines: [`FORCE REFUND "${r.name || 'Room'}"?`, `${num(r.escrow)} coins go back to ${plural(held, 'player', 'players')}, each to the wallet it came from. The room ends.`],
          yes: 'YES, REFUND',
          danger: true,
        };
      },
      run: (op) => api('POST', 'rooms/refund', { tid: r.tid, reason: reason.value.trim(), op }),
      done(res) {
        form.replaceWith(h('p.msg.msg-good', { text: res.again ? 'Refunded already by the same press.' : 'Refunded: every held fee went back. The room has ended.' }));
        const b = item.querySelector('.badge');
        if (b) b.replaceWith(roomBadge('refunded'));
      },
    });
    return form;
  }

  // ---------------------------------------------------------------- SETTINGS
  // (OLD: what phones on game 1.13.0 or older do: they read none of these settings, keep their own
  // fixed lists, and show a refused request as SERVER NOT REACHABLE; the server checks every
  // request against the settings all the same)
  const OLD = 'Phones on game 1.13.0 or older';
  const SET = {
    maintenance: ['MAINTENANCE', `When this has text, the game is CLOSED for everybody and shows this text. Empty: the game is open. ${OLD} do not show the text: their coin actions say SERVER NOT REACHABLE.`, 'text'],
    notice: ['NOTICE', `One line every phone shows on the main screen. Empty: no notice. ${OLD} do not show it.`, 'text'],
    features: ['SWITCHES', `Parts of the game, on or off for everybody. ${OLD} still show the buttons of a part that is off: pressing one says SERVER NOT REACHABLE.`, 'features'],
    fees: ['ROOM FEES', `The entry fees (coins) a player can choose for a paid room: 1 to 8 different numbers. ${OLD} always offer 5, 10, 20, 30, 40 and 50: a room with a fee that is not here fails there (SERVER NOT REACHABLE).`, 'list'],
    packs: ['COIN PACKS', `What BUY COINS sells: a short id (a-z 0-9), the coins, the price in rupees. 1 to 8 packs. The default: p10, p50, p100 and p500, 1 coin = ₹1 (as 1 diamond pays ₹1). ${OLD} always show c10 (10 coins for ₹1), c100 (100 for ₹10), c500 (500 for ₹50) and c1000 (1000 for ₹100): those are no longer sold, so BUY fails there (SERVER NOT REACHABLE) until the player updates the game. Those 4 ids are refused here (an old phone's button would sell that pack at the coins and price set here while it shows its old ones); a value saved with one before shows as not valid, and the default is in force.`, 'packs'],
    withdraw_amounts: ['WITHDRAWAL AMOUNTS', `The amounts of ${WIN} a player can withdraw: 1 to 8 different numbers. ${OLD} always offer 50 and 100: an amount that is not here fails there (they say CHECK UPI ID).`, 'list'],
    gift_amounts: ['GIFT AMOUNTS', `The amounts of ${DEP} a player can gift to another: 1 to 8 different numbers.`, 'list'],
    gift_daily_max: ['GIFTS A DAY', 'The most coins one player can gift in one day (India time).', 'int'],
    signup_bonus: ['WELCOME BONUS', `The ${DEP} a new player gets on joining. 0: none. One per player: when a player brings an old account that had a welcome bonus onto a new phone (RESTORE COINS), the new account's own bonus goes back, from ${DEP} only, never from ${WIN}.`, 'int'],
    max_accounts: ['PLAYER LIMIT', 'The most accounts the server takes; new players are refused once it is full. 0: no new players.', 'int'],
    min_version_code: ['MINIMUM GAME VERSION', `Phones with an older game (its version code) are asked to update. 0: no minimum. Only a game that reads this setting can ask: ${OLD} never do, so this cannot move them.`, 'int'],
    update_url: ['UPDATE LINK', `Where an old phone gets the new game: an address that starts with https. Empty: none. ${OLD} do not read it.`, 'text'],
    chat_keep_h: ['CHAT KEPT FOR (HOURS)', 'How long chat messages are kept: 1 to 168 hours.', 'int'],
  };
  const FEATURE_TEXT = [
    ['buy', 'BUY COINS'],
    ['paid', 'PAID ROOMS'],
    ['withdraw', 'WITHDRAWALS'],
    ['gift', 'GIFTS'],
  ];

  // A setting's value in words.
  function settingText(key, v) {
    if (v === null || v === undefined) return '-';
    if (key === 'features') return FEATURE_TEXT.map(([k, t]) => `${t} ${v[k] === false ? 'OFF' : 'ON'}`).join(', ');
    if (key === 'packs') return Array.isArray(v) ? v.map((p) => `${p.id}: ${num(p.coins)} coins for ₹${p.inr}`).join('; ') : '-';
    if (Array.isArray(v)) return v.map(num).join(', ');
    if (typeof v === 'number') return num(v);
    if (typeof v === 'string') return v === '' ? '(empty)' : v;
    return JSON.stringify(v);
  }

  async function pageSettings(view) {
    const d = await api('GET', 'settings');
    if (!view.live()) return;
    const order = Object.keys(SET).filter((k) => d.list.some((x) => x.key === k));
    const rest = d.list.filter((x) => !Object.hasOwn(SET, x.key)).map((x) => x.key);
    view.show(
      'SETTINGS',
      h('p.help', {
        text: `The game server follows a change within about a minute, and so does every phone with a game that reads these settings, with no update. ${OLD} read none of them and keep their own room fees, coin packs and withdrawal amounts: before you remove or change one of those, read its note below.`,
      }),
      h('div.grid2', null, [...order, ...rest].map((k) => settingCard(d.list.find((x) => x.key === k)))),
    );
  }

  function settingCard(s) {
    const [title, help, type] = SET[s.key] || [s.key.toUpperCase(), '', 'json'];
    const out = msgLine();
    let editor;
    let read;
    if (type === 'text') {
      editor = textBox({ value: s.value, maxLength: s.key === 'update_url' ? 200 : 120 });
      read = () => editor.value.trim();
    } else if (type === 'int') {
      editor = numberBox({ value: String(s.value), maxLength: 7 });
      read = () => {
        const v = intOf(editor.value, 0, 1000000);
        if (v === null) throw new Problem('A whole number.');
        return v;
      };
    } else if (type === 'list') {
      editor = textBox({ value: s.value.join(', '), placeholder: 'e.g. 5, 10, 20' });
      read = () => {
        const parts = editor.value.split(/[\s,]+/).filter(Boolean);
        if (!parts.length || parts.some((p) => !/^[0-9]{1,7}$/.test(p))) throw new Problem('Whole numbers, with commas between them.');
        return parts.map(Number);
      };
    } else if (type === 'features') {
      const boxes = FEATURE_TEXT.map(([k, t]) => [k, h('input', { type: 'checkbox', checked: s.value[k] !== false }), t]);
      editor = h('div.switches', null, boxes.map(([, box, t]) => h('label.check', null, box, h('span', { text: t }))));
      read = () => Object.fromEntries(boxes.map(([k, box]) => [k, box.checked]));
    } else if (type === 'packs') {
      const rows = h('div.packs');
      const addRow = (p) => {
        const id = textBox({ value: p.id || '', maxLength: 12, 'aria-label': 'Pack id' });
        const coins = numberBox({ value: p.coins === undefined ? '' : String(p.coins), maxLength: 7, 'aria-label': 'Coins' });
        const inr = textBox({ value: p.inr || '', maxLength: 9, inputMode: 'decimal', 'aria-label': 'Price in rupees' });
        const del = h('button.btn', { type: 'button', text: 'REMOVE', title: 'Remove this pack', 'aria-label': 'Remove this pack' });
        const row = h('div.pack', null, field('ID', id), field('COINS', coins), field('PRICE ₹', inr), del);
        row.read = () => ({ id: id.value.trim().toLowerCase(), coins: intOf(coins.value, 1, 1000000) ?? -1, inr: inr.value.trim() });
        del.addEventListener('click', () => {
          row.remove();
          rows.dispatchEvent(new Event('input', { bubbles: true }));
        });
        rows.append(row);
      };
      for (const p of s.value) addRow(p);
      const add = h('button.btn.btn-small', { type: 'button', text: 'ADD A PACK' });
      add.addEventListener('click', () => {
        addRow({});
        rows.dispatchEvent(new Event('input', { bubbles: true }));
      });
      editor = h('div', null, rows, h('div.btns.section-gap', null, add));
      read = () => [...rows.children].map((r) => r.read());
    } else {
      editor = textBox({ value: JSON.stringify(s.value) });
      read = () => {
        try {
          return JSON.parse(editor.value);
        } catch {
          throw new Problem('Not valid JSON.');
        }
      };
    }
    const reason = textBox({ maxLength: 120 });
    const submit = h('button.btn.btn-primary', { type: 'submit', text: 'SAVE' });
    const form = h('form.form', null, type === 'features' || type === 'packs' ? h('div.field', null, editor) : field('NEW VALUE', editor), field('NOTE FOR THE AUDIT LOG (OPTIONAL)', reason), out, submit);
    let value;
    confirmFlow({
      form,
      submit,
      out,
      check() {
        value = read();
        const lines = [`Change ${title}?`, `Now: ${settingText(s.key, s.value)}`, `New: ${settingText(s.key, value)}`];
        if (s.key === 'maintenance' && value) lines.push('The game CLOSES for everybody within a minute.');
        if (s.key === 'maintenance' && !value && s.value) lines.push('The game OPENS again within a minute.');
        return { lines, yes: 'YES, SAVE', danger: s.key === 'maintenance' && !!value };
      },
      run: (op) => api('POST', 'settings', { key: s.key, value, reason: reason.value.trim(), op }),
      done(r) {
        setFlash(r.again ? `${title}: saved already by the same press.` : `${title} saved. Phones follow within about a minute.`);
        route();
      },
    });
    // the form opens with CHANGE (the page stays short on a phone); a bad stored value opens it
    const edit = h('div.set-edit', { hidden: !s.bad }, form);
    const toggle = h('button.btn.btn-small', { type: 'button', text: s.bad ? 'CLOSE' : 'CHANGE', 'aria-expanded': s.bad ? 'true' : 'false' });
    toggle.addEventListener('click', () => {
      const open = edit.hidden;
      edit.hidden = !open;
      toggle.textContent = open ? 'CLOSE' : 'CHANGE';
      toggle.setAttribute('aria-expanded', open ? 'true' : 'false');
      if (open) {
        const first = edit.querySelector('input, select, textarea');
        if (first) first.focus();
      }
    });
    const parts = [
      h('p.help', { text: help }),
      h('div.set-now', null, h('span.lbl', { text: 'NOW' }), settingText(s.key, s.value)),
      s.bad ? h('p.msg.msg-bad', { text: 'The stored value is not valid, so the default is in force. Save a new value.' }) : null,
      h('div.btns', null, toggle),
      edit,
    ];
    if (s.stored) {
      const rOut = msgLine();
      const rSubmit = h('button.btn.btn-small', { type: 'submit', text: 'RESET TO DEFAULT' });
      const rForm = h('form.form.section-gap', null, rOut, rSubmit);
      confirmFlow({
        form: rForm,
        submit: rSubmit,
        out: rOut,
        check: () => ({ lines: [`Put ${title} back to its default?`, `Default: ${settingText(s.key, s.def)}`], yes: 'YES, RESET' }),
        run: (op) => api('POST', 'settings/reset', { key: s.key, op }),
        done() {
          setFlash(`${title} is back to its default.`);
          route();
        },
      });
      edit.append(rForm);
      parts.push(h('p.set-meta', { text: `Changed by ${s.by || '-'}, ${when(s.at)}. Default: ${settingText(s.key, s.def)}` }));
    } else {
      parts.push(h('p.set-meta', { text: 'The default is in force.' }));
    }
    return h('section.card', { id: `set-${s.key}`, cls: s.key === 'maintenance' && s.value ? 'card-warn' : '' }, h('h3', { text: title }), parts);
  }

  // ---------------------------------------------------------------- ADMIN
  async function pageAdmin(view) {
    const [me, ss] = await Promise.all([api('GET', 'me'), api('GET', 'sessions')]);
    if (!view.live()) return;
    state.expires = me.expires;
    const sessionList = h(
      'div.list',
      null,
      ss.list.map((s) => {
        const item = h(
          'div.item',
          null,
          h('div.item-top', null, h('span.item-name', { text: s.agent || 'A browser' }), s.current ? badge('this', 'this one') : null),
          h('div.item-line', { text: `Logged in ${when(s.created)}, last used ${ago(s.seen)}, ends ${when(s.expires)} at the latest.` }),
        );
        if (!s.current) {
          const end = h('button.btn.btn-small', { type: 'button', text: 'END IT' });
          const out = msgLine();
          end.addEventListener('click', async () => {
            end.disabled = true;
            try {
              await api('POST', 'sessions/end', { sid: s.sid });
              item.replaceWith(h('div.item.dim', { text: `${s.agent || 'A browser'}: ended.` }));
            } catch (e) {
              end.disabled = false;
              if (!isAuthEnd(e)) setMsg(out, errText(e), 'bad');
            }
          });
          item.append(h('div.btns.item-actions', null, end), out);
        }
        return item;
      }),
    );
    const outAll = msgLine();
    const allSubmit = h('button.btn.btn-danger', { type: 'submit', text: 'LOG OUT EVERYWHERE' });
    const allForm = h('form.form', null, outAll, allSubmit);
    confirmFlow({
      form: allForm,
      submit: allSubmit,
      out: outAll,
      check: () => ({ lines: ['End every login of yours, on every phone and computer, this one too?'], yes: 'YES, LOG OUT EVERYWHERE', danger: true }),
      run: () => api('POST', 'logout_all', {}),
      done: () => loggedOut('You are logged out everywhere.'),
    });
    const logout = h('button.btn', { type: 'button', text: 'LOG OUT' });
    logout.addEventListener('click', logOut);
    view.show(
      'ADMIN',
      h(
        'div.grid2',
        null,
        h(
          'div',
          null,
          card(
            'YOU',
            kv([
              ['NAME', me.user],
              ['THIS LOGIN ENDS', `${when(me.expires)} at the latest, or after 2 hours without use`],
              ['FAILED LOGINS', `${num(ss.fails)} in the last hour (all names)`],
              ['LOGINS LOCKED', ss.locked ? `yes, until ${when(ss.locked)} (too many wrong passwords)` : 'no'],
            ]),
            h('div.btns.section-gap', null, logout, h('a.btn', { href: '#/log', text: 'AUDIT LOG' })),
          ),
          passwordCard(),
        ),
        h('div', null, card('YOUR LOGINS', h('p.help', { text: 'Every browser logged in with your name. END IT logs one out; LOG OUT EVERYWHERE ends them all.' }), sessionList, allForm)),
      ),
    );
  }

  function passwordCard() {
    const now = h('input', { type: 'password', autocomplete: 'current-password', maxLength: 512 });
    const pw1 = h('input', { type: 'password', autocomplete: 'new-password', maxLength: 512 });
    const pw2 = h('input', { type: 'password', autocomplete: 'new-password', maxLength: 512 });
    const out = msgLine();
    const submit = h('button.btn.btn-primary', { type: 'submit', text: 'CHANGE PASSWORD' });
    const form = h(
      'form.form',
      { noValidate: true },
      field('CURRENT PASSWORD', now),
      field('NEW PASSWORD', pw1, 'At least 12 characters; a few words are good. Not your name.'),
      field('NEW PASSWORD AGAIN', pw2),
      out,
      submit,
    );
    form.addEventListener('submit', async (ev) => {
      ev.preventDefault();
      setMsg(out, '', 'info');
      if (!now.value) return setMsg(out, 'Type the current password.', 'bad');
      if ([...pw1.value].length < 12) return setMsg(out, 'The new password: at least 12 characters.', 'bad');
      if (pw1.value !== pw2.value) return setMsg(out, 'The two new passwords are not the same.', 'bad');
      lock(form, true);
      try {
        await api('POST', 'password/check', { password: now.value });
        await api('POST', 'password', { password: pw1.value });
        now.value = '';
        pw1.value = '';
        pw2.value = '';
        setFlash('Password changed. Every other login of yours has ended; this browser stays logged in.');
        route();
      } catch (e) {
        if (!isAuthEnd(e)) setMsg(out, errText(e), 'bad');
      } finally {
        lock(form, false);
      }
      return undefined;
    });
    return card('CHANGE PASSWORD', form);
  }

  // ---------------------------------------------------------------- AUDIT LOG
  const ACTIONS = [
    ['bonus_all', 'BONUS TO ALL'],
    ['coins_add', 'ADD coins'],
    ['coins_minus', 'MINUS coins'],
    ['withdrawal_paid', 'Withdrawal DONE'],
    ['withdrawal_rejected', 'Withdrawal REJECTED'],
    ['block', 'BLOCK'],
    ['unblock', 'UNBLOCK'],
    ['delete', 'DELETE'],
    ['room_refund', 'FORCE REFUND'],
    ['setting', 'Setting changed'],
    ['setting_reset', 'Setting reset'],
    ['password', 'Password changed'],
    ['login', 'Logged in'],
    ['logout', 'Logged out'],
    ['logout_all', 'Logged out everywhere'],
    ['session_end', 'Ended a login'],
  ];
  const ACTION_TEXT = Object.fromEntries(ACTIONS);
  const DETAIL_KEYS = {
    name: 'Player',
    wallet: 'Wallet',
    amount: 'Amount',
    deposit: DEP,
    winning: WIN,
    state: 'State',
    upi: 'UPI',
    player: 'Player id',
    back_to: 'Coins back to',
    accounts: 'Players',
    total: 'Total',
    once: 'Only once',
    room: 'Room',
    code: 'Code',
    fee: 'Fee',
    players: 'Players',
    coins_back: 'Coins back',
    agent: 'Browser',
    sid: 'Login',
    created: 'Joined',
    paid_coins: 'Coins bought',
    withdrawals_rejected: 'Withdrawals rejected',
    written_off: 'Written off',
    in_room: 'In a room',
  };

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
    if ((l.action === 'setting' || l.action === 'setting_reset') && 'after' in d) {
      return h('ul.detail', null, h('li', null, h('b', { text: 'Value: ' }), `${settingText(l.target, d.before)} → ${settingText(l.target, d.after)}`));
    }
    const rows = [];
    for (const [k, v] of Object.entries(d)) {
      if (v === null || v === undefined || v === '') continue;
      let text;
      if (k === 'wallet') text = walletName(v);
      else if (k === 'once') text = v ? 'yes' : 'no';
      else if (k === 'created') text = when(v);
      else if (v && typeof v === 'object' && !Array.isArray(v) && 'before' in v && 'after' in v) {
        text = l.action === 'setting' || l.action === 'setting_reset' ? `${settingText(l.target, v.before)} → ${settingText(l.target, v.after)}` : `${plain(v.before)} → ${plain(v.after)}`;
      } else if ((k === 'back_to' || k === 'player') && typeof v === 'string' && ID_RE.test(v)) text = who(v);
      else text = plain(v);
      rows.push(h('li', null, h('b', { text: `${DETAIL_KEYS[k] || k}: ` }), text));
    }
    return rows.length ? h('ul.detail', null, rows) : null;
  }

  function targetOf(l) {
    if (!l.target) return null;
    if (ID_RE.test(l.target)) return who(l.target, l.name === undefined ? null : l.name);
    if (l.action === 'setting' || l.action === 'setting_reset') return h('a', { href: '#/settings', text: (SET[l.target] || [l.target])[0] });
    return h('span.mono', { text: l.target });
  }

  function logRow(l) {
    return h(
      'div.item',
      null,
      h('div.item-top', null, h('span.item-name', { text: ACTION_TEXT[l.action] || l.action }), targetOf(l)),
      h('div.item-line', null, `${when(l.at)} by `, h('b', { text: l.user }), l.reason ? [h('span.sep', { text: '·' }), `Reason: ${l.reason}`] : null),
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
    const action = select([['', 'EVERY ACTION'], ...ACTIONS], f.action);
    const target = textBox({ value: f.target, maxLength: 64, placeholder: 'A player id, WD..., a room, a setting' });
    const form = h(
      'form.filters',
      { noValidate: true, role: 'search' },
      field('ACTION', action),
      field('ON', target),
      h('div.btns', null, h('button.btn.btn-primary', { type: 'submit', text: 'SEARCH' }), h('a.btn', { href: '#/log', text: 'CLEAR' })),
    );
    form.addEventListener('submit', (ev) => {
      ev.preventDefault();
      go(hrefOf('log', { action: action.value, target: target.value.trim() }));
    });
    action.addEventListener('change', () => form.requestSubmit());
    const [list, more] = pager(first, (before) => api('GET', 'log', { ...f, before }), logRow, 'Nothing yet.');
    view.show('AUDIT LOG', h('p.help', { text: 'Every change made in this panel and every login, newest first. Nothing can edit or delete it.' }), form, list, more);
  }

  // ---------------------------------------------------------------- start
  const ROUTES = {
    home: pageHome,
    withdrawals: pageWithdrawals,
    users: pageUsers,
    user: pageUser,
    tx: pageTx,
    rooms: pageRooms,
    settings: pageSettings,
    admin: pageAdmin,
    log: pageLog,
  };

  window.addEventListener('hashchange', () => route());
  document.addEventListener('keydown', (ev) => {
    if (ev.key === 'Escape') setMenu(false);
  });

  (async () => {
    try {
      await start(true);
    } catch (e) {
      if (e instanceof ApiError && e.status === 401) {
        showLogin('');
        return;
      }
      const retry = h('button.btn.btn-primary', { type: 'button', text: 'TRY AGAIN' });
      retry.addEventListener('click', () => location.reload());
      clear(app).append(h('main.login', null, h('p.msg.msg-bad', { text: errText(e) }), h('div.btns.section-gap', null, retry)));
    }
  })();
})();
