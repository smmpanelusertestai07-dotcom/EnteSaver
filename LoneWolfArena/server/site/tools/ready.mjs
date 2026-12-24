#!/usr/bin/env node
// READY FOR LIVE? One command, one page: every line says YES or NO, a NO says what is missing.
//
//   node site/tools/ready.mjs <file.apk>             before the state is set to "live"
//   node site/tools/ready.mjs <file.apk> --offline   the same without asking the internet
//   node site/tools/ready.mjs --after                after the deploy: asks the real site
//
// Exit code 0: all YES. tools/build.mjs asks the same questions, as far as they need neither the
// file nor the internet, before every deploy in state "live": without all of them YES nothing goes
// out.
import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { PART_BYTES, moneyWord } from '../../dl/src/build.js';
import { isPlaceholder, placeholdersOf, siteOf } from '../src/brand.js';
import { PAGE_HEADERS } from '../src/headers.js';
import { legalText } from '../pages/legal.mjs';
import { RIGHTS } from '../pages/check.mjs';
import { telephone } from '../pages/help.mjs';
import { factsOf, fileFaults, shownRights } from './apk.mjs';
import { OPEN_PAGES, readBrand, readFile, siteFiles } from './files.mjs';
import { pictureFaults } from './pictures.mjs';

const PAGES = [...OPEN_PAGES, '/404', '/open', '/busy'];
const LEGAL = ['/privacy', '/terms'];

// What we could not prove to anybody who asks: a new game has no years, no millions, no rank and no
// number of players.
const CLAIM_RE = /\b(?:years?|decades?|millions?|billions?|lakhs?|crores?|thousands?|first|best|no\.? ?1|number one|leading|biggest|largest|greatest|fastest|most (?:popular|played|loved)|top[- ](?:rated|game|10)|award\w*|trusted|guarantee\w*|rated|ratings?|reviews?)\b|100 ?%|#1\b|\b\d[\d,.]*[km]?\+? (?:players|downloads|users|fans|gamers)\b/i;
export const claim = (text) => (CLAIM_RE.exec(text) || [''])[0];

const ENTITY = { amp: '&', lt: '<', gt: '>', quot: '"', '#39': "'" };
const plain = (t) => t.replace(/&(amp|lt|gt|quot|#39);/g, (_, k) => ENTITY[k]).replace(/\s+/g, ' ');

// Everything a page says to people and to search engines: its text, its title, the words for its
// pictures and in its tags. The warning "The game never asks for your OTP, UPI PIN, SMS" is the one
// place where a word of the money list may stand (it protects people); the price 0 for search
// engines stands in no text.
export const said = (page) => plain([
  page.replace(/<script[\s\S]*?<\/script>|<!--[\s\S]*?-->/g, ' ').replace(/<\/?(?:b|a|strong|code|span)(?:\s[^>]*)?>/g, '').replace(/<[^>]+>/g, ' '),
  ...[...page.matchAll(/ (?:content|alt|aria-label)="([^"]*)"/g)].map((m) => m[1]),
].join(' ')).replace('OTP, UPI PIN, SMS', '');

const NOT_A_PERSON = /\b(?:team|support|help|company|pvt|ltd|llp|private|limited|officer|admin|staff|studio|games?|grievance|complaints?|desk|care)\b/i;

// A person's first name and family name.
const isPerson = (who) => /^\p{L}[\p{L}.'-]*(?: \p{L}[\p{L}.'-]*)+$/u.test(who) && !NOT_A_PERSON.test(who);

// What is missing of the seller (contact.seller in site/private.json; none: nothing is sold).
export function sellerFaults({ contact: { seller } }) {
  if (!seller) return [];
  const has = (k, re) => re.test(String(seller[k] ?? '').trim());
  return [
    ...(has('name', /^\p{L}.{4,}$/u) && !has('name', /\b(?:team|support|help|desk)\b/i) ? [] : ['the full name of who sells is missing']),
    ...(has('address', /^.{15,}\b\d{3} ?\d{3}\b/) ? [] : ['the full address with its PIN code is missing']),
    ...(has('phone', /^\+91(?:[ -]?\d){10}$/) ? [] : ['the telephone number is not like +91 and ten digits']),
    ...(has('hours', /\d/) ? [] : ['the hours when somebody answers the telephone are missing']),
  ].map((f) => `seller: ${f}`);
}

// The questions that need only this folder. list: other lines for pictures/list.json (tests).
export function folderChecks(raw, { list, legal = (n) => readFile(`legal/${n}.txt`).toString('utf8') } = {}) {
  const out = [];
  const ask = (title, faults, look) => out.push({ title, faults, look });
  const left = placeholdersOf(raw).filter((k) => k !== 'contact.complaints_officer'); // (the next question's; it stands elsewhere)
  ask('no placeholder is left in brand.json', left.length ? [`still to fill in: ${left.join(', ')}`] : []);

  const contact = [];
  if (!isPerson(String(raw.contact.complaints_officer).trim())) contact.push('the grievance officer must be a person with first name and family name ("complaints_officer" in site/private.json, never in brand.json: this repository is public)');
  if (!raw.handles.telegram) contact.push('no Telegram handle: the warning and the paused page lead there');
  if (!raw.launch.day) contact.push('the day of the launch is not set ("launch" in brand.json)');
  if (!Number.isInteger(raw.launch.hour)) contact.push('the hour of the launch is not set (0 to 23)');
  contact.push(...sellerFaults(raw));
  ask('contact, complaints and the hour of the launch are filled in', contact, [
    ...(raw.contact.seller ? [] : ['no seller stands on /support: right while nothing is sold in the game (SITE.txt, section 3)']),
    raw.contact.in_game === true ? 'the help names SUPPORT in the game: is it on, on the server too?' : 'the help does not name SUPPORT in the game: right as long as the game or the server does not have it (SITE.txt, section 3)',
  ]);

  const texts = [];
  for (const name of ['privacy', 'terms']) {
    try {
      const t = legalText(legal(name));
      if (!t.from) texts.push(`legal/${name}.txt is a draft: the final text needs the owner's yes ("status: final <day>")`);
      else if (/\bshort note about this website\b/i.test(t.body)) texts.push(`legal/${name}.txt is still the short note from before the launch: the full text belongs in its place`);
      if (/\b(?:TODO|TBD|XXX|draft|placeholder)\b/i.test(`${t.title}\n${t.body}`)) texts.push(`legal/${name}.txt still says that it is not finished`);
    } catch (e) { texts.push(`legal/${name}.txt: ${e.message}`); }
  }
  ask('the texts of Privacy and Terms are final', texts);

  let made = null;
  try { made = siteFiles(raw, { list }); } catch (e) { ask('the pages can be made', [e.message]); return out; }
  const { files, pics, site } = made;
  const page = (p) => files.get(p === '/' ? '/index.html' : `${p}.html`);

  const pictures = [];
  const drawn = [];
  for (const p of pics) {
    if (p.leave_out && !/^(?:trailer\.mp4|shot-\d\.webp)$/.test(p.file)) pictures.push(`${p.file} cannot be left out`);
    if (p.leave_out || (p.file === 'trailer-poster.webp' && pics.find((x) => x.file === 'trailer.mp4')?.leave_out)) continue;
    if (p.drawn) drawn.push(p.file);
    pictures.push(...pictureFaults(p));
  }
  if (drawn.length) pictures.push(`still our own drawings: ${drawn.join(', ')} (node site/tools/pictures.mjs says what each must show)`);
  if (pics.filter((p) => /^shot-/.test(p.file) && !p.leave_out).length < 3) pictures.push('fewer than three pictures of the game are left');
  ask('the real pictures are there, in size and weight', pictures);

  const money = [];
  const claims = [];
  for (const p of PAGES) {
    if (LEGAL.includes(p)) continue; // a true legal text calls everything by its name
    // (who sells must stand there with name and address, whatever street that is)
    const text = [site.seller?.name, site.seller?.address].filter(Boolean).reduce((x, n) => x.replaceAll(n, 'it'), said(page(p)));
    if (moneyWord(text)) money.push(`${p} says "${moneyWord(text)}"`);
    // (the name itself is no claim, though it may have a number or a "first" in it)
    const about = [raw.name, raw.short_name].reduce((x, n) => x.replaceAll(n, 'it'), text);
    if (claim(about)) claims.push(`${p} says "${claim(about)}"`);
  }
  ask('no word of the money list on the pages', money);
  ask('nothing is claimed that we cannot prove', claims);

  const links = [];
  const outside = new Set([...site.places.map((x) => x.url), `mailto:${site.mail}`, ...(site.seller ? [telephone(site)] : [])]);
  for (const p of PAGES) {
    const html = page(p);
    if (/\bundefined\b|\bNaN\b|\[object/.test(html)) links.push(`${p} has a hole in it ("undefined")`);
    for (const [, href] of html.matchAll(/<a\b[^>]* href="([^"]*)"/g)) {
      const to = plain(href);
      if (outside.has(to) || files.has(to) || /^\/get(?:\?|$)/.test(to) || to.startsWith(`intent://${site.domain}/`)) continue;
      const [path, anchor] = to.split('#');
      const target = path === '' ? html : PAGES.includes(path) ? page(path) : null;
      if (!target) links.push(`${p} links to ${to}, which does not exist`);
      else if (anchor && !target.includes(`id="${anchor}"`)) links.push(`${p} links to ${to}: there is no such place on that page`);
    }
    for (const [, src] of html.matchAll(/ (?:src|srcset|poster)="([^"]*)"/g)) if (!files.has(src)) links.push(`${p} shows ${src}, which does not exist`);
  }
  ask('every link and every file inside the site exists', links);

  const weight = [];
  const home = page('/');
  const css = [...files.keys()].find((f) => f.endsWith('.css'));
  const parts = new Set([css, ...[...home.matchAll(/ (?:src|srcset|poster|href)="(\/[^"#?]+\.[a-z0-9]+)"/g)].map((m) => m[1]), ...[...files.get(css).toString('utf8').matchAll(/url\(([^)]+)\)/g)].map((m) => m[1])]);
  for (const [screen, other] of [['a phone', 'hero-wide'], ['a computer', 'hero-phone']]) {
    const bytes = [...parts].filter((f) => files.has(f) && !f.includes(other) && !f.endsWith('.mp4')).reduce((n, f) => n + files.get(f).length, Buffer.byteLength(home));
    if (bytes > 400_000) weight.push(`the home page weighs ${Math.round(bytes / 1000)} KB on ${screen}, at most 400`);
  }
  ask('the home page weighs at most 400 KB', weight);
  ask('every right of the app has its reason on /check', raw.app.rights.filter((r) => !RIGHTS[r]).map((r) => `${r}: no reason in pages/check.mjs`));
  return out;
}

// What stops a deploy in state "live" (tools/build.mjs).
export const pageFaults = (raw, o) => folderChecks(raw, o).flatMap((c) => c.faults.map((f) => `${c.title}: ${f}`));

// The question that needs the game's file: are the facts on the site the facts of the file?
export function fileChecks(raw, f) {
  const a = raw.app;
  const off = [];
  for (const [k, words] of [['package', 'package'], ['version', 'version'], ['version_code', 'version code'], ['bytes', 'size in bytes'], ['min_sdk', 'oldest Android'], ['sha256', 'SHA-256'], ['certificate_sha256', 'certificate']]) {
    if (a[k] !== f[k]) off.push(`${words}: brand.json says ${a[k]}, the file says ${f[k]}`);
  }
  const rights = shownRights(f);
  if ([...a.rights].sort().join() !== rights.join()) off.push(`rights: brand.json says ${a.rights.join(', ')}; the file asks for ${rights.join(', ')}`);
  if (Math.abs(a.about_mb - f.bytes / 1e6) > 1) off.push(`the pages say about ${a.about_mb} MB, the file has ${(f.bytes / 1e6).toFixed(1)}`);
  if (off.length) off.push('node site/tools/apk.mjs <file.apk> --write puts the file\'s own facts into brand.json');
  const name = f.label && ![raw.name, raw.short_name].includes(f.label) ? [`under its icon the app is called "${f.label}", the site says "${raw.name}"`] : [];
  return [
    { title: 'the facts on the site are those of the file', faults: off },
    { title: 'the file is a release that may go out', faults: [...fileFaults(f), ...name] },
  ];
}

// The question that needs the internet: do our own pages elsewhere exist? Telegram answers 200 for
// any name; only a channel or a group that exists has a title. Instagram shows a login to programs:
// then only a person can look. A placeholder is not asked for: that page would be somebody else's.
export async function placeChecks(raw, ask = fetch) {
  const faults = [];
  const look = [];
  for (const p of siteOf(raw).places) {
    if (isPlaceholder(p.handle)) { faults.push(`${p.label}: our name there is not filled in yet`); continue; }
    let answer = null;
    try {
      const r = await ask(p.url, { redirect: 'follow', signal: AbortSignal.timeout(15_000), headers: { 'user-agent': 'Mozilla/5.0 (link check)' } });
      answer = { status: r.status, text: await r.text() };
    } catch (e) { faults.push(`${p.url} does not answer (${e.name})`); continue; }
    if (answer.status === 404 || answer.status === 410 || answer.status >= 500) faults.push(`${p.url} answers ${answer.status}`);
    else if (p.key === 'telegram' && !answer.text.includes('tgme_page_title')) faults.push(`${p.url}: nobody has this name on Telegram`);
    else if (answer.status !== 200 || p.key === 'instagram') look.push(`${p.url} (${answer.status}): please open it once yourself`);
  }
  return [{ title: 'our pages elsewhere answer', faults, look }];
}

// After the deploy: the real site, as a visitor meets it. Nothing here is counted as a visit or a
// download.
export async function siteChecks(raw, ask = fetch) {
  const s = siteOf(raw);
  const out = [];
  const get = async (path, o = {}) => {
    try { return await ask(`${s.origin}${path}`, { redirect: 'manual', signal: AbortSignal.timeout(20_000), ...o }); } catch (e) { return { status: `no answer (${e.cause?.code || e.name})`, headers: new Headers(), text: async () => '', arrayBuffer: async () => new ArrayBuffer(0) }; }
  };
  const pages = [];
  const headers = [];
  for (const p of OPEN_PAGES) {
    const r = await get(p);
    const html = await r.text();
    if (r.status !== 200) { pages.push(`${p} answers ${r.status}`); continue; }
    if (!html.includes(`<link rel="canonical" href="${s.origin}${p}">`)) pages.push(`${p} is not the page we made (is the domain in front of the right Worker?)`);
    if (/email-decode|cdn-cgi\/(?!l\/)|<script(?! type="application\/ld\+json")/.test(html)) pages.push(`${p}: Cloudflare has put a script into it (SITE.txt: what to switch off)`);
    for (const [k, v] of Object.entries(PAGE_HEADERS)) if (r.headers.get(k) !== v) headers.push(`${p}: ${k} is ${r.headers.get(k) === null ? 'missing' : 'another one'}`);
    if (p === '/') {
      const live = html.includes('href="/get"');
      if (live !== (s.state === 'live')) pages.push(`the button DOWNLOAD is ${live ? 'there' : 'not there'}, but brand.json says "${s.state}"`);
    }
  }
  const lost = await get('/this-page-does-not-exist');
  if (lost.status !== 404) pages.push(`a page that does not exist answers ${lost.status}, not 404`);
  for (const f of ['/robots.txt', '/sitemap.xml', '/share-1200x630.jpg', '/favicon.ico']) { const r = await get(f); if (r.status !== 200) pages.push(`${f} answers ${r.status}`); }
  out.push({ title: 'every page of the real site answers', faults: pages }, { title: 'with our strict headers', faults: headers });

  const file = [];
  const robot = { 'user-agent': 'link check bot' }; // (the Worker counts no robot)
  const start = await get('/get', { headers: robot });
  const to = start.headers.get('location') || '';
  if (s.state === 'live') {
    const path = `/dl/${s.app.file}?s=direct`;
    if (start.status === 503) file.push('DOWNLOAD says "not ready": node site/tools/load_apk.mjs <file.apk> puts the file into the store');
    else if (start.status !== 302 || to !== path) file.push(`DOWNLOAD does not lead to the file (${start.status} ${to})`);
    const head = await get(path, { method: 'HEAD' });
    const tag = head.headers.get('etag') || '';
    if (head.status !== 200) file.push(`the file answers ${head.status}`);
    else {
      if (+head.headers.get('content-length') !== s.app.bytes) file.push(`the file has ${head.headers.get('content-length')} bytes, not ${s.app.bytes}`);
      if (!tag.includes(s.app.sha256.slice(0, 12))) file.push('the file is another one than brand.json says');
      if (head.headers.get('content-type') !== 'application/vnd.android.package-archive') file.push(`the file is sent as ${head.headers.get('content-type')}`);
      // a piece out of every part of the store: where one is missing, every download would break off
      const parts = Math.ceil(s.app.bytes / PART_BYTES);
      for (let i = 0; i < parts; i++) {
        const from = i * PART_BYTES;
        const last = Math.min(from + 1023, s.app.bytes - 1);
        const r = await get(path, { headers: { ...robot, range: `bytes=${from}-${last}` } });
        const bytes = Buffer.from(await r.arrayBuffer().catch(() => new ArrayBuffer(0)));
        if (r.status !== 206 || bytes.length !== last - from + 1 || (!i && bytes.toString('latin1', 0, 2) !== 'PK')) file.push(`part ${i + 1} of ${parts} does not come: node site/tools/load_apk.mjs <file.apk> again`);
      }
    }
  } else if (start.status !== 302 || to !== '/') file.push(`DOWNLOAD leads to ${to || start.status}, but nobody should get a file in state "${s.state}"`);
  out.push({ title: s.state === 'live' ? 'the file is handed over whole and in pieces' : 'nobody gets the file yet', faults: file });
  return out;
}

// The page of output, and whether all is YES.
export function report(checks, title) {
  const lines = [title, ''];
  checks.forEach((c, i) => {
    lines.push(`${c.faults.length ? 'NO ' : 'YES'} ${String(i + 1).padStart(2)}  ${c.title}`);
    for (const f of c.faults) lines.push(`         - ${f}`);
    for (const l of c.look || []) lines.push(`         look: ${l}`);
  });
  const no = checks.filter((c) => c.faults.length).length;
  lines.push('', no ? `NOT READY: ${no} of ${checks.length} are NO` : `READY: all ${checks.length} are YES`);
  return { text: lines.join('\n'), ready: no === 0 };
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  const args = process.argv.slice(2);
  const [path] = args.filter((a) => !a.startsWith('--'));
  const raw = readBrand();
  let checks;
  if (args.includes('--after')) checks = [...await siteChecks(raw), ...await placeChecks(raw)];
  else {
    checks = folderChecks(raw);
    if (path) checks.push(...fileChecks(raw, factsOf(readFileSync(path))));
    else checks.push({ title: 'the facts on the site are those of the file', faults: ['no file was given: node site/tools/ready.mjs <file.apk>'] });
    if (!args.includes('--offline')) checks.push(...await placeChecks(raw));
  }
  const { text, ready } = report(checks, args.includes('--after') ? `THE REAL SITE, ${siteOf(raw).origin}` : 'READY FOR LIVE?');
  console.log(text);
  process.exit(ready ? 0 : 1);
}
