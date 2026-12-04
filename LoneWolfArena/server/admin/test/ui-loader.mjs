// A module hook for the tests: the panel's own files (admin/ui/*) load as text modules, the way
// wrangler bundles them (wrangler.toml [rules] type "Text").
import { readFile } from 'node:fs/promises';

const UI = /\/admin\/ui\/[^/]+\.(html|css|js|svg)$/;

export async function load(url, context, next) {
  if (url.startsWith('file:') && UI.test(new URL(url).pathname)) {
    const text = await readFile(new URL(url), 'utf8');
    return { format: 'module', source: `export default ${JSON.stringify(text)};`, shortCircuit: true };
  }
  return next(url, context);
}
