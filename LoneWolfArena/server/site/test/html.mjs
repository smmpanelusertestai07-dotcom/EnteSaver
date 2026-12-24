// Reading our own pages in tests: every tag of a kind, its attributes, the text a person sees.
const ENTITY = { amp: '&', lt: '<', gt: '>', quot: '"', '#39': "'" };
export const plain = (v) => v.replace(/&(amp|lt|gt|quot|#39);/g, (_, k) => ENTITY[k]);

export const elements = (page, tag) => page.match(new RegExp(`<${tag}(?=[\\s>])[^>]*>`, 'g')) || [];

export function attributes(tag) {
  const o = {};
  for (const [, k, , v] of tag.slice(1).replace(/^[a-z0-9]+/, '').matchAll(/([a-z][a-z-]*)(="([^"]*)")?/g)) o[k] = plain(v ?? '');
  return o;
}

export const textOf = (page) => plain(page.replace(/<head>[\s\S]*<\/head>/, ' ').replace(/<script[\s\S]*?<\/script>/g, ' ').replace(/<!--[\s\S]*?-->/g, ' ')
  .replace(/<\/?(?:b|a|strong|code|span)(?:\s[^>]*)?>/g, '').replace(/<[^>]+>/g, ' ')).replace(/\s+/g, ' ').replace(/ ([.,:;])/g, '$1').trim();

// the page of an address, as Cloudflare finds it
export function pageOf(files, path) {
  const file = files.get(path === '/' ? '/index.html' : `${path}.html`);
  if (!file) throw new Error(`the site has no page ${path}`);
  return file;
}
