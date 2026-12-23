// What this Worker answers over the web: next to nothing. Only /ok/<word> (ok.js) and /numbers (numbers.js), each with a
// secret of its own; everything else, and both without their secret, is the same bare 404.
export const answer = (status, body, type = 'text/plain; charset=utf-8') => new Response(body, {
  status, headers: { 'content-type': type, 'cache-control': 'no-store', 'x-content-type-options': 'nosniff', 'x-robots-tag': 'noindex' },
});

export const nothing = () => answer(404, 'Not found\n');

/** What a secret may look like: long, and nothing that an address would change. */
const SECRET = /^[A-Za-z0-9_-]{16,128}$/;

/**
 * Whether what somebody gave is the secret, in a time that depends only on the secret's length. No secret set, or one that
 * is shorter than `least`: no.
 */
export function isSecret(given, secret, least = 16) {
  if (typeof secret !== 'string' || !SECRET.test(secret) || secret.length < least || typeof given !== 'string') return false;
  let d = given.length ^ secret.length;
  for (let i = 0; i < secret.length; i++) d |= given.charCodeAt(i) ^ secret.charCodeAt(i);
  return d === 0;
}
