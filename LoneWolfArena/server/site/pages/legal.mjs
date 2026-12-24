// Privacy (/privacy) and Terms (/terms): they show ../legal/<name>.txt, whatever stands there. The
// file is plain text:
//
//   status: draft          or  status: final 2026-12-26  (the day it applies from)
//   title: Privacy
//                          then the text: a line "# ..." is a heading, "- ..." a point of a list,
//                          an empty line ends a paragraph. "# Delete my account" has the address
//                          /privacy#delete-my-account
//   {name} {studio} {domain} {mail} {officer}
//                          are filled in from brand.json; a {word} it does not know stops the build
//
// Only a final text can go live (tools/ready.mjs).
import { dayText } from '../src/brand.js';
import { crest, esc, mail, nb, page } from './layout.mjs';

export function legalText(file) {
  const [, head, body] = /^((?:[a-z]+: [^\n]*\n)+)\n([\s\S]+)$/.exec(file.replace(/\r/g, '')) || [];
  if (!head) throw new Error('a legal text begins with "status: ..." and "title: ...", then an empty line');
  const o = Object.fromEntries(head.trim().split('\n').map((l) => [l.slice(0, l.indexOf(': ')), l.slice(l.indexOf(': ') + 2).trim()]));
  const final = /^final (\d{4}-\d{2}-\d{2})$/.exec(o.status || '');
  if (!o.title || !(final || o.status === 'draft')) throw new Error('a legal text needs a title and the status "draft" or "final <day>"');
  return { title: o.title, from: final ? final[1] : null, body: body.trim() };
}

// The heading's own words as its address on the page (its name in {} left out); "" for one without a
// Latin letter or a digit.
const address = (head) => (head.toLowerCase().replace(/\{[a-z_]+\}/g, ' ').match(/[a-z0-9]+/g) || []).join('-');

export function legalHtml(s, text) {
  const known = { name: esc(s.name), studio: esc(s.studio), domain: esc(s.domain), mail: mail(s), officer: s.officer ? esc(s.officer) : '(the name follows with the launch)' };
  const line = (t) => esc(t).replace(/\{([a-z_]+)\}/g, (_, k) => {
    if (!Object.hasOwn(known, k)) throw new Error(`a legal text names {${k}}, which brand.json does not know`);
    return known[k];
  });
  const used = new Set();
  const heading = (words) => {
    const id = address(words);
    if (id && used.has(id)) throw new Error(`a legal text has two parts called "${words}"`);
    used.add(id);
    return `<h2${id ? ` id="${id}"` : ''}>${line(words)}</h2>`;
  };
  const parts = [[]]; // what stands before the first heading, then each heading with its text
  for (const block of text.split(/\n{2,}/)) {
    const lines = block.split('\n').map((l) => l.trim()).filter(Boolean);
    if (lines[0].startsWith('# ')) parts.push([heading(lines.shift().slice(2))]);
    if (!lines.length) continue;
    const list = lines.every((l) => l.startsWith('- '));
    parts.at(-1).push(list ? `<ul>${lines.map((l) => `<li>${line(l.slice(2))}</li>`).join('')}</ul>` : `<p>${line(lines.join(' '))}</p>`);
  }
  return parts.filter((x) => x.length).map((x) => `<section>\n${x.join('\n')}\n</section>`).join('\n');
}

export function legal(s, path, file) {
  const t = legalText(file);
  return page(s, {
    path,
    kind: 'plain',
    title: `${t.title}: ${s.name}`,
    description: `${t.title} of ${s.name} and its website.`,
    main: `${crest(esc(t.title), t.from ? nb(`In force from ${esc(dayText(t.from))}.`) : '')}
<div class="wrap text legal">
${legalHtml(s, t.body)}
</div>`,
  });
}
