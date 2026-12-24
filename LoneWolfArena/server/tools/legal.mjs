#!/usr/bin/env node
// The game's PRIVACY POLICY and TERMS OF USE: one source (LoneWolfArena/legal/*.txt, its README.txt has the rules), three
// places that show it. Run in the folder server/:
//
//   node tools/legal.mjs            writes the made files
//   node tools/legal.mjs --check    writes nothing; exit code 1 when one of them is not what it would write
//
//   the game         ../Unity/.../Login/LegalTexts.cs, and the one line CONTACT of CoinsTexts.cs
//   the website      site/legal/privacy.txt and terms.txt (a draft: its short notes instead)
//   the old link     dl/src/legal_texts.js (a draft: nothing)
//
// The names come from site/brand.json. The name of the grievance officer never does: every made file keeps {OFFICER}, so no
// file of this repository, which is public, can hold it (legal/README.txt).
import { readFileSync, writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { isPlaceholder } from '../site/src/brand.js';

const ROOT = new URL('../../', import.meta.url); // LoneWolfArena/
const SCRIPTS = 'Unity/Assets/WolfArena/Scripts/';
export const GAME_FILE = `${SCRIPTS}UI/Screens/Login/LegalTexts.cs`;
export const COINS_FILE = `${SCRIPTS}Server/Coins/CoinsTexts.cs`;
export const DL_FILE = 'server/dl/src/legal_texts.js';
export const siteFile = (name) => `server/site/legal/${name}.txt`;
const read = (path) => readFileSync(new URL(path, ROOT), 'utf8').replace(/\r/g, '');

// name -> [most words, parts]: title and date line not counted, every name filled in with its longest
export const LIMITS = { privacy: [768, 8], terms: [500, 9] };
export const TEXTS = Object.keys(LIMITS);
const MARKS = ['NAME', 'DOMAIN', 'CONTACT', 'MATCH_HOST', 'OFFICER'];
const MONTHS = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December'];
const dayWords = (day) => `${+day.slice(8)} ${MONTHS[+day.slice(5, 7) - 1]} ${day.slice(0, 4)}`;

// The source as {from, title, note, parts: [[heading, [line, ...]], ...]}; from: the day it applies from, null for a draft.
export function parse(text, file = 'the text') {
  const fail = (why) => { throw new Error(`${file}: ${why}`); };
  const m = /^status: (?:draft|final (\d{4}-\d{2}-\d{2}))\n\n([\s\S]+[^\n])\n$/.exec(text);
  if (!m) fail('the first line is "status: draft" or "status: final <day>" (2026-12-27), then an empty line, then the text with one newline at its end');
  const [head, ...blocks] = m[2].split('\n\n').map((b) => b.split('\n'));
  for (const b of [head, ...blocks]) if (b.length < 2 || b.some((l) => !l || l !== l.trim() || /\s{2}/.test(l)) || b[0] !== b[0].toUpperCase()) fail(`a part is a heading in capitals and its lines, one empty line between parts: "${b[0]}"`);
  if (head.length !== 2) fail('the first part is the title and the line with the date');
  for (const [mark] of m[2].matchAll(/\{[^{}]*\}?|\}/g)) if (!MARKS.some((k) => mark === `{${k}}`)) fail(`no word is known for ${mark}`);
  if (m[1] && !head[1].includes(dayWords(m[1]))) fail(`the status says ${dayWords(m[1])}, the line under the title another day`);
  return { from: m[1] ?? null, title: head[0], note: head[1], parts: blocks.map(([h, ...lines]) => [h, lines]) };
}
export const source = (name) => parse(read(`legal/${name}_en.txt`), `legal/${name}_en.txt`);

// The names of brand.json, "" for one that is not known yet.
export function namesOf(brand) {
  const known = (v) => (typeof v === 'string' && !isPlaceholder(v) ? v : '');
  const domain = known(brand.domain);
  return { NAME: known(brand.name), DOMAIN: domain, CONTACT: domain && brand.contact.mail ? `${brand.contact.mail}@${domain}` : '', MATCH_HOST: known(brand.match_host) };
}

// What a text says while a name is not known: [its words, the words in their place]. A line that is left empty goes.
export const WITHOUT = {
  NAME: [[/^\{NAME\}/g, 'This game'], [/\{NAME\}/g, 'this game']],
  DOMAIN: [[/\{DOMAIN\}/g, 'our website']],
  CONTACT: [
    [/^Without the game: write to \{CONTACT\} .*$/g, ''],
    [/ Mails to \{CONTACT\}: [^.]*\./g, ''],
    [/SUPPORT or \{CONTACT\}/g, 'SUPPORT'],
    [/\bWrite to \{CONTACT\}\./g, 'Write to SUPPORT.'],
  ],
  MATCH_HOST: [[/, \{MATCH_HOST\} the match server;/g, ';']],
};
const say = (line, names) => Object.entries(WITHOUT).reduce(
  (l, [k, others]) => (names[k] ? l.replaceAll(`{${k}}`, names[k]) : others.reduce((x, [from, to]) => x.replace(from, to), l)), line);

// The text with its names in; only {OFFICER} is left.
export function filled(t, names) {
  const line = (l) => {
    const s = say(l, names);
    if (/\{(?!OFFICER\})/.test(s)) throw new Error(`no words for this line while a name of it is not known: ${l}`);
    return s;
  };
  return { ...t, note: line(t.note), parts: t.parts.map(([h, ls]) => [h, ls.map(line).filter(Boolean)]) };
}

export const words = (t) => t.parts.flatMap(([h, ls]) => [h, ...ls]).join(' ').split(/\s+/).length;

// ---------------------------------------------------------------- the game
const cs = (s) => `"${s.replace(/\\/g, '\\\\').replace(/"/g, '\\"').replace(/\n/g, '\\n')}"`;
export function gameFile(texts, names) {
  const list = (name, t) => `        public static readonly (string title, string text)[] ${name} =
        {
            ("", ${cs(t.note)}),
${t.parts.map(([h, ls]) => `            (${cs(h)},\n${ls.map((l, i) => `                ${i ? '+ "\\n" + ' : ''}${cs(l)}`).join('\n')}),`).join('\n')}
        };`;
  const T = Object.fromEntries(TEXTS.map((n) => [n, filled(texts[n], names)]));
  const day = TEXTS.every((n) => texts[n].from) ? texts.privacy.from : '';
  return `// MADE by LoneWolfArena/server/tools/legal.mjs from LoneWolfArena/legal/ and server/site/brand.json: never by hand
// (legal/README.txt). A test on each side holds the two together.
namespace WolfArena.UI
{
    /// <summary>The PRIVACY POLICY and the TERMS OF USE as this build shows them (Login.PrivacySections and TermsSections: a
    /// "\\n" is a new paragraph; {OFFICER} is filled in by Login.Officer).</summary>
    public static class LegalTexts
    {
        /// The day from which its maker's yes to both texts holds; "" while they are a draft: no release is made of one.
        public const string FINAL = ${cs(day)};
        /// The names in the texts, "" for one that is not known yet (its sentences then say it in other words).
        public const string NAME = ${cs(names.NAME)};
        public const string DOMAIN = ${cs(names.DOMAIN)};

${list('PRIVACY', T.privacy)}

${list('TERMS', T.terms)}
    }
}
`;
}

// The one line of CoinsTexts.cs with the mail address (every other page of the game asks for it there).
const CONTACT_RE = /^( *public const string CONTACT = )"[^"\n]*";(.*)$/gm;
export function coinsFile(now, names) {
  if ([...now.matchAll(CONTACT_RE)].length !== 1) throw new Error(`${COINS_FILE}: exactly one line "public const string CONTACT = ...;" is expected`);
  return now.replace(CONTACT_RE, (_, a, b) => `${a}${cs(names.CONTACT)};${b}`);
}

// ---------------------------------------------------------------- the website
// Its own form (site/pages/legal.mjs), with its own brackets: there the mail address is a link, and the builder puts the
// officer's name in.
const OWN = { NAME: 'name', DOMAIN: 'domain', CONTACT: 'mail', OFFICER: 'officer' };
export function websiteFile(name, t, names) {
  const title = name === 'privacy' ? 'Privacy' : 'Terms';
  if (!t.from) return `status: draft\ntitle: ${title}\n\n${read(`legal/site/${name}_note.txt`)}`;
  const s = filled(t, { ...names, ...Object.fromEntries(Object.entries(OWN).filter(([k]) => k !== 'OFFICER').map(([k, v]) => [k, `<${v}>`])) });
  const own = (l) => l.replace(/<(name|domain|mail)>/g, '{$1}').replaceAll('{OFFICER}', '{officer}');
  const part = ([h, ls]) => `# ${h[0]}${h.slice(1).toLowerCase()}\n${ls.map(own).join('\n\n')}`;
  return `status: final ${t.from}\ntitle: ${title}\n\n${own(s.note)}\n\n${s.parts.map(part).join('\n\n')}\n\n${read(`legal/site/${name}_more.txt`)}`;
}

// ---------------------------------------------------------------- the old link
export function oldLinkFile(texts, names) {
  const all = TEXTS.every((n) => texts[n].from);
  const value = all ? Object.fromEntries(TEXTS.map((n) => { const { from, title, note, parts } = filled(texts[n], names); return [n, { from, title, note, parts }]; })) : null;
  return `// MADE by server/tools/legal.mjs from LoneWolfArena/legal/: never by hand (legal/README.txt).
// null: the texts are a draft, and this page shows none.
export const LEGAL = ${JSON.stringify(value, null, 2)};
`;
}

// Every made file, path -> content.
export function made(texts = Object.fromEntries(TEXTS.map((n) => [n, source(n)])), brand = JSON.parse(read('server/site/brand.json')), coins = read(COINS_FILE)) {
  const names = namesOf(brand);
  return new Map([
    [GAME_FILE, gameFile(texts, names)],
    [COINS_FILE, coinsFile(coins, names)],
    ...TEXTS.map((n) => [siteFile(n), websiteFile(n, texts[n], names)]),
    [DL_FILE, oldLinkFile(texts, names)],
  ]);
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  const check = process.argv.includes('--check');
  const off = [];
  try {
    for (const [path, content] of made()) {
      let now = null;
      try { now = read(path); } catch { /* not there yet */ }
      if (now === content) continue;
      off.push(path);
      if (!check) writeFileSync(new URL(path, ROOT), content);
    }
  } catch (e) {
    console.error(`legal: ${e.message}`);
    process.exit(1);
  }
  const state = TEXTS.map((n) => `${n} ${source(n).from ? `final ${source(n).from}` : 'draft'}`).join(', ');
  if (check && off.length) {
    console.error(`legal: ${off.join(', ')} differ(s) from the source. In LoneWolfArena/server: node tools/legal.mjs`);
    process.exit(1);
  }
  console.log(`legal: ${state}; ${off.length ? `written: ${off.join(', ')}` : 'every made file is up to date'}`);
}
