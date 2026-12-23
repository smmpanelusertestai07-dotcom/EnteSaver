// Privacy (/privacy) and Terms (/terms): they show ../legal/<name>.txt, whatever stands there. The
// file is plain text:
//
//   status: draft          or  status: final 2026-12-26  (the day it applies from)
//   title: Privacy
//                          then the text: a line "# ..." is a heading, "- ..." a point of a list,
//                          an empty line ends a paragraph
//   {name} {studio} {domain} {mail} {officer}
//                          are filled in from brand.json; a {word} it does not know stops the build
//
// Only a final text can go live (tools/ready.mjs).
import { dayText } from '../src/brand.js';
import { crest, esc, mail, page } from './layout.mjs';

export function legalText(file) {
  const [, head, body] = /^((?:[a-z]+: [^\n]*\n)+)\n([\s\S]+)$/.exec(file.replace(/\r/g, '')) || [];
  if (!head) throw new Error('a legal text begins with "status: ..." and "title: ...", then an empty line');
  const o = Object.fromEntries(head.trim().split('\n').map((l) => [l.slice(0, l.indexOf(': ')), l.slice(l.indexOf(': ') + 2).trim()]));
  const final = /^final (\d{4}-\d{2}-\d{2})$/.exec(o.status || '');
  if (!o.title || !(final || o.status === 'draft')) throw new Error('a legal text needs a title and the status "draft" or "final <day>"');
  return { title: o.title, from: final ? final[1] : null, body: body.trim() };
}

function html(s, text) {
  const known = { name: esc(s.name), studio: esc(s.studio), domain: esc(s.domain), mail: mail(s), officer: esc(s.officer) };
  const line = (t) => esc(t).replace(/\{([a-z_]+)\}/g, (_, k) => {
    if (!Object.hasOwn(known, k)) throw new Error(`a legal text names {${k}}, which brand.json does not know`);
    return known[k];
  });
  return text.split(/\n{2,}/).map((block) => {
    const lines = block.split('\n').map((l) => l.trim()).filter(Boolean);
    if (lines.every((l) => l.startsWith('- '))) return `<ul>${lines.map((l) => `<li>${line(l.slice(2))}</li>`).join('')}</ul>`;
    if (lines[0].startsWith('# ')) return `<h2>${line(lines[0].slice(2))}</h2>${lines.length > 1 ? `<p>${line(lines.slice(1).join(' '))}</p>` : ''}`;
    return `<p>${line(lines.join(' '))}</p>`;
  }).join('\n');
}

export function legal(s, path, file) {
  const t = legalText(file);
  return page(s, {
    path,
    kind: 'plain',
    title: `${t.title}: ${s.name}`,
    description: `${t.title} of ${s.name} and its website.`,
    main: `${crest(esc(t.title), t.from ? `In force from ${esc(dayText(t.from))}.` : '')}
<div class="wrap text legal">
${html(s, t.body)}
</div>`,
  });
}
