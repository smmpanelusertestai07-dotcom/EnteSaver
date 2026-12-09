// A module hook for the tests: the panel's own files (admin/ui/*) load as text modules and the
// game's fonts it serves (dl/site/*.woff2) as bytes (an ArrayBuffer), the way wrangler bundles them
// (wrangler.toml [rules] types "Text" and "Data").
import { readFile } from 'node:fs/promises';

const UI = /\/admin\/ui\/[^/]+\.(html|css|js|svg)$/;
const FONT = /\/dl\/site\/[^/]+\.woff2$/;

export async function load(url, context, next) {
  if (!url.startsWith('file:')) return next(url, context);
  const path = new URL(url).pathname;
  if (UI.test(path)) {
    const text = await readFile(new URL(url), 'utf8');
    return { format: 'module', source: `export default ${JSON.stringify(text)};`, shortCircuit: true };
  }
  if (FONT.test(path)) {
    const b64 = (await readFile(new URL(url))).toString('base64');
    const source = `const b = Buffer.from(${JSON.stringify(b64)}, 'base64'); export default b.buffer.slice(b.byteOffset, b.byteOffset + b.byteLength);`;
    return { format: 'module', source, shortCircuit: true };
  }
  return next(url, context);
}
