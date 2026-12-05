// A module hook for the tests: the site's own files (dl/site/*) load the way wrangler bundles them
// (dl/wrangler.toml [rules]): pictures and fonts as "Data" (an ArrayBuffer), text as "Text".
import { readFile } from 'node:fs/promises';

const SITE = /\/dl\/site\/[^/]+\.([a-z0-9]+)$/;
const DATA = new Set(['webp', 'png', 'woff2']);

export async function load(url, context, next) {
  const m = url.startsWith('file:') ? SITE.exec(new URL(url).pathname) : null;
  if (m) {
    const bytes = await readFile(new URL(url));
    const source = DATA.has(m[1])
      ? `const b = Buffer.from(${JSON.stringify(bytes.toString('base64'))}, 'base64'); export default b.buffer.slice(b.byteOffset, b.byteOffset + b.byteLength);`
      : `export default ${JSON.stringify(bytes.toString('utf8'))};`;
    return { format: 'module', source, shortCircuit: true };
  }
  return next(url, context);
}
