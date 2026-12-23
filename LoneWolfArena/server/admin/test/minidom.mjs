// A small stand-in for the browser's document, enough to run the panel's own script (ui/panel.js)
// in node:vm against the Worker's own API: elements, text nodes, attributes, classes, events, the
// simple selectors the panel uses (tag, .class, #id, [attr], [attr=value], :not(...), lists), focus,
// a dialog's showModal. It has no HTML parser at all: every way to put markup into a page
// (innerHTML, outerHTML, insertAdjacentHTML, document.write, createContextualFragment, DOMParser)
// is recorded in `sinks` and throws, so a page that renders here put everything in as nodes and text.
import vm from 'node:vm';
import { webcrypto } from 'node:crypto';
import { readFileSync } from 'node:fs';

export class Node {
  static ELEMENT_NODE = 1;
  static TEXT_NODE = 3;

  constructor(doc) {
    this.ownerDocument = doc;
    this.parentNode = null;
    this.childNodes = [];
  }

  get firstChild() {
    return this.childNodes[0] ?? null;
  }

  get lastChild() {
    return this.childNodes.at(-1) ?? null;
  }

  get isConnected() {
    let n = this;
    while (n.parentNode) n = n.parentNode;
    return n === this.ownerDocument.documentElement;
  }

  contains(other) {
    for (let n = other; n; n = n.parentNode) if (n === this) return true;
    return false;
  }

  append(...items) {
    for (const it of items) {
      const n = it instanceof Node ? it : new Text(this.ownerDocument, String(it));
      if (n.parentNode) n.remove();
      n.parentNode = this;
      this.childNodes.push(n);
    }
  }

  appendChild(n) {
    this.append(n);
    return n;
  }

  prepend(...items) {
    const old = this.childNodes.splice(0);
    this.append(...items);
    for (const n of old) this.childNodes.push(n);
  }

  remove() {
    if (!this.parentNode) return;
    const list = this.parentNode.childNodes;
    list.splice(list.indexOf(this), 1);
    this.parentNode = null;
  }

  replaceChildren(...items) {
    for (const n of this.childNodes.splice(0)) n.parentNode = null;
    this.append(...items);
  }

  get textContent() {
    return this.childNodes.map((n) => n.textContent).join('');
  }

  set textContent(v) {
    this.replaceChildren();
    if (v !== null && v !== undefined && v !== '') this.append(String(v));
  }
}

export class Text extends Node {
  constructor(doc, data) {
    super(doc);
    this.nodeType = Node.TEXT_NODE;
    this.data = data;
  }

  get textContent() {
    return this.data;
  }

  set textContent(v) {
    this.data = String(v);
  }

  cloneNode() {
    return new Text(this.ownerDocument, this.data);
  }
}

// ---- selectors: a list of compound selectors, no combinators
function splitList(sel) {
  const out = [];
  let depth = 0;
  let cur = '';
  for (const ch of sel) {
    if (ch === '(' || ch === '[') depth++;
    if (ch === ')' || ch === ']') depth--;
    if (ch === ',' && depth === 0) {
      out.push(cur.trim());
      cur = '';
    } else cur += ch;
  }
  out.push(cur.trim());
  return out;
}

function parseCompound(sel) {
  const parts = [];
  let i = 0;
  const word = () => {
    const m = /^[A-Za-z0-9_-]+/.exec(sel.slice(i));
    if (!m) throw new Error(`minidom: selector not understood: ${sel}`);
    i += m[0].length;
    return m[0];
  };
  const m0 = /^([a-z][a-z0-9]*|\*)/i.exec(sel);
  if (m0) {
    if (m0[1] !== '*') parts.push({ tag: m0[1].toLowerCase() });
    i = m0[0].length;
  }
  while (i < sel.length) {
    const c = sel[i];
    if (c === '.') {
      i++;
      parts.push({ cls: word() });
    } else if (c === '#') {
      i++;
      parts.push({ id: word() });
    } else if (c === '[') {
      const end = sel.indexOf(']', i);
      const m = /^\[([a-z-]+)(?:=(?:"([^"]*)"|'([^']*)'|([^\]]*)))?\]$/i.exec(sel.slice(i, end + 1));
      if (!m) throw new Error(`minidom: selector not understood: ${sel}`);
      parts.push({ attr: m[1].toLowerCase(), value: m[2] ?? m[3] ?? m[4] });
      i = end + 1;
    } else if (sel.startsWith(':not(', i)) {
      let depth = 0;
      let j = i + 4;
      for (; j < sel.length; j++) {
        if (sel[j] === '(') depth++;
        if (sel[j] === ')' && --depth === 0) break;
      }
      parts.push({ not: parseCompound(sel.slice(i + 5, j)) });
      i = j + 1;
    } else {
      throw new Error(`minidom: selector not understood: ${sel}`);
    }
  }
  return parts;
}

const REFLECTED = new Set(['type', 'name', 'value', 'href', 'open', 'hidden', 'disabled', 'checked', 'title']);

function attrOf(el, name) {
  if (name === 'class') return el.className;
  if (el._attrs.has(name)) return el._attrs.get(name);
  if (REFLECTED.has(name)) {
    const v = el[name];
    if (v === true) return '';
    if (v === false || v === null || v === undefined || v === '') return null;
    return String(v);
  }
  return null;
}

function matchesCompound(el, parts) {
  for (const p of parts) {
    if (p.tag !== undefined && el.localName !== p.tag) return false;
    if (p.cls !== undefined && !el.classList.contains(p.cls)) return false;
    if (p.id !== undefined && el.id !== p.id) return false;
    if (p.attr !== undefined) {
      const v = attrOf(el, p.attr);
      if (v === null || (p.value !== undefined && v !== p.value)) return false;
    }
    if (p.not !== undefined && matchesCompound(el, p.not)) return false;
  }
  return true;
}

const compiled = new Map();
function compile(sel) {
  if (!compiled.has(sel)) compiled.set(sel, splitList(sel).map(parseCompound));
  return compiled.get(sel);
}

function* elementsUnder(node) {
  for (const n of node.childNodes) {
    if (n instanceof Element) {
      yield n;
      yield* elementsUnder(n);
    }
  }
}

class ClassList {
  constructor() {
    this.set = new Set();
  }

  add(...c) {
    for (const x of c) if (x) this.set.add(x);
  }

  remove(...c) {
    for (const x of c) this.set.delete(x);
  }

  toggle(c, force) {
    const on = force === undefined ? !this.set.has(c) : !!force;
    if (on) this.set.add(c);
    else this.set.delete(c);
    return on;
  }

  contains(c) {
    return this.set.has(c);
  }
}

export class Element extends Node {
  constructor(doc, tag) {
    super(doc);
    this.nodeType = Node.ELEMENT_NODE;
    this.localName = tag.toLowerCase();
    this.tagName = tag.toUpperCase();
    this._attrs = new Map();
    this.classList = new ClassList();
    this.style = {
      setProperty(k, v) {
        this[k] = v;
      },
      removeProperty(k) {
        delete this[k];
      },
    };
    this.dataset = {};
    this._on = new Map();
    this.scrollWidth = 0;
    this.clientWidth = 0;
    this.scrollLeft = 0;
  }

  get className() {
    return [...this.classList.set].join(' ');
  }

  set className(v) {
    this.classList.set = new Set(String(v).split(/\s+/).filter(Boolean));
  }

  get id() {
    return this._attrs.get('id') ?? '';
  }

  set id(v) {
    this._attrs.set('id', String(v));
  }

  setAttribute(k, v) {
    const name = String(k).toLowerCase();
    if (name === 'class') this.className = v;
    else this._attrs.set(name, String(v));
  }

  getAttribute(k) {
    return attrOf(this, String(k).toLowerCase());
  }

  hasAttribute(k) {
    return attrOf(this, String(k).toLowerCase()) !== null;
  }

  removeAttribute(k) {
    this._attrs.delete(String(k).toLowerCase());
  }

  get attributeNames() {
    return [...this._attrs.keys()];
  }

  addEventListener(type, fn) {
    if (!this._on.has(type)) this._on.set(type, []);
    this._on.get(type).push(fn);
  }

  removeEventListener(type, fn) {
    const l = this._on.get(type);
    if (l && l.includes(fn)) l.splice(l.indexOf(fn), 1);
  }

  dispatchEvent(ev) {
    if (!ev.target) ev.target = this;
    ev.currentTarget = this;
    for (const fn of [...(this._on.get(ev.type) || [])]) fn.call(this, ev);
    return !ev.defaultPrevented;
  }

  // A tap: the element's own click handlers, then what a browser does with a tap on a submit button
  // (a disabled one does nothing, as in a browser).
  click() {
    if (this.disabled) return;
    const go = this.dispatchEvent({ type: 'click', defaultPrevented: false, preventDefault() { this.defaultPrevented = true; } });
    if (go && this.localName === 'button' && this.type === 'submit') this.closest('form')?.requestSubmit(this);
  }

  focus() {
    this.ownerDocument.activeElement = this;
  }

  blur() {
    if (this.ownerDocument.activeElement === this) this.ownerDocument.activeElement = this.ownerDocument.body;
  }

  select() {}

  scrollIntoView() {}

  getBoundingClientRect() {
    return { left: 0, top: 0, right: 0, bottom: 0, width: 0, height: 0, x: 0, y: 0 };
  }

  matches(sel) {
    return compile(sel).some((c) => matchesCompound(this, c));
  }

  closest(sel) {
    for (let n = this; n instanceof Element; n = n.parentNode) if (n.matches(sel)) return n;
    return null;
  }

  querySelectorAll(sel) {
    const list = compile(sel);
    return [...elementsUnder(this)].filter((el) => list.some((c) => matchesCompound(el, c)));
  }

  querySelector(sel) {
    return this.querySelectorAll(sel)[0] ?? null;
  }

  getElementById(id) {
    return [...elementsUnder(this)].find((el) => el.id === id) ?? null;
  }

  cloneNode(deep) {
    const el = this.ownerDocument.createElement(this.localName);
    for (const [k, v] of this._attrs) el._attrs.set(k, v);
    el.className = this.className;
    if (deep) for (const n of this.childNodes) el.append(n.cloneNode(true));
    return el;
  }

  // the markup sinks: never used by the panel (access.test.mjs reads the source; this checks the run)
  set innerHTML(v) {
    this.ownerDocument.sinks.push(['innerHTML', String(v)]);
    throw new Error('minidom: innerHTML');
  }

  get innerHTML() {
    return '';
  }

  set outerHTML(v) {
    this.ownerDocument.sinks.push(['outerHTML', String(v)]);
    throw new Error('minidom: outerHTML');
  }

  insertAdjacentHTML(where, v) {
    this.ownerDocument.sinks.push(['insertAdjacentHTML', String(v)]);
    throw new Error('minidom: insertAdjacentHTML');
  }
}

export class HTMLElement extends Element {}
export class HTMLButtonElement extends HTMLElement {}

class HTMLDialogElement extends HTMLElement {
  showModal() {
    this.open = true;
  }

  close() {
    if (!this.open) return;
    this.open = false;
    this.dispatchEvent({ type: 'close', preventDefault() {} });
  }
}

class HTMLFormElement extends HTMLElement {
  requestSubmit(submitter) {
    this.dispatchEvent({
      type: 'submit',
      submitter: submitter ?? null,
      defaultPrevented: false,
      preventDefault() {
        this.defaultPrevented = true;
      },
    });
  }
}

class HTMLTemplateElement extends HTMLElement {
  constructor(doc, tag) {
    super(doc, tag);
    this.content = new HTMLElement(doc, 'fragment');
  }
}

// (an empty box holds '', as in a browser)
class HTMLInputElement extends HTMLElement {
  value = '';
  checked = false;
}

const KINDS = {
  button: HTMLButtonElement,
  dialog: HTMLDialogElement,
  form: HTMLFormElement,
  template: HTMLTemplateElement,
  input: HTMLInputElement,
  textarea: HTMLInputElement,
};

export class Document {
  constructor() {
    this.sinks = [];
    this.title = '';
    this._on = new Map();
    this.documentElement = this.createElement('html');
    this.body = this.createElement('body');
    this.documentElement.append(this.body);
    this.activeElement = this.body;
  }

  createElement(tag) {
    const K = KINDS[String(tag).toLowerCase()] || HTMLElement;
    return new K(this, String(tag));
  }

  createTextNode(t) {
    return new Text(this, String(t));
  }

  getElementById(id) {
    return this.documentElement.getElementById(id);
  }

  querySelector(sel) {
    return this.documentElement.matches(sel) ? this.documentElement : this.documentElement.querySelector(sel);
  }

  querySelectorAll(sel) {
    return this.documentElement.querySelectorAll(sel);
  }

  addEventListener(type, fn) {
    if (!this._on.has(type)) this._on.set(type, []);
    this._on.get(type).push(fn);
  }

  removeEventListener() {}

  execCommand() {
    return false;
  }

  write(v) {
    this.sinks.push(['document.write', String(v)]);
    throw new Error('minidom: document.write');
  }

  createRange() {
    return {
      createContextualFragment: (v) => {
        this.sinks.push(['createContextualFragment', String(v)]);
        throw new Error('minidom: createContextualFragment');
      },
    };
  }
}

// Every element and text node of the document.
export function* everything(doc) {
  yield doc.documentElement;
  for (const el of elementsUnder(doc.documentElement)) yield el;
}

export function textsOf(doc) {
  const out = [];
  const walk = (n) => {
    for (const k of n.childNodes) {
      if (k instanceof Text) out.push(k.data);
      else walk(k);
    }
  };
  walk(doc.documentElement);
  return out;
}

// Runs the panel's script on a new document at `hash`, its fetch() answered by `fetch(url, init)`
// (the panel's relative "api/<name>"). Returns {doc, window, settle()}: settle() waits until no
// request is open and nothing more happens. now: what the panel's clock says (a function; the real
// time when left out).
export function runPanel({ hash, fetch, now }) {
  const doc = new Document();
  doc.body.append(doc.createElement('div'));
  doc.body.firstChild.id = 'app';
  let open = 0;
  const listeners = new Map();
  const win = {
    document: doc,
    location: {
      hash,
      replace(h) {
        this.hash = h;
      },
      reload() {},
    },
    history: { back() {} },
    navigator: { clipboard: { writeText: async () => {} } },
    console,
    crypto: webcrypto,
    URL,
    URLSearchParams,
    Headers,
    Request,
    Response,
    setTimeout,
    clearTimeout,
    setInterval,
    clearInterval,
    queueMicrotask,
    requestAnimationFrame: (fn) => setTimeout(() => fn(Date.now()), 0),
    matchMedia: () => ({ matches: false, addEventListener() {}, removeEventListener() {} }),
    getComputedStyle: () => ({ getPropertyValue: () => '' }),
    scrollTo() {},
    scrollY: 0,
    addEventListener(type, fn) {
      if (!listeners.has(type)) listeners.set(type, []);
      listeners.get(type).push(fn);
    },
    removeEventListener() {},
    Node,
    Text,
    Element,
    HTMLElement,
    HTMLButtonElement,
    DOMParser: class {
      parseFromString(v) {
        doc.sinks.push(['DOMParser', String(v)]);
        throw new Error('minidom: DOMParser');
      }
    },
    fetch: async (url, init) => {
      open++;
      try {
        return await fetch(url, init);
      } finally {
        open--;
      }
    },
  };
  win.window = win;
  win.self = win;
  const ctx = vm.createContext(win);
  if (now) vm.runInContext('(f) => { Date.now = f; }', ctx)(now);
  vm.runInContext(readFileSync(new URL('../ui/panel.js', import.meta.url), 'utf8'), ctx, { filename: 'panel.js' });
  const settle = async () => {
    let quiet = 0;
    for (let i = 0; i < 2000 && quiet < 5; i++) {
      await new Promise((r) => setTimeout(r, 1));
      quiet = open === 0 ? quiet + 1 : 0;
    }
  };
  return { doc, window: win, settle };
}
