// WHAT ONLY THE OPERATOR CAN OPEN, AND WHAT ONLY THE OPERATOR CAN HAVE WRITTEN (HOUSE.txt in this folder).
//
//   seal(pub, about, text)      a text that only the holder of the private key opens, in base64
//   open(key, about, sealed)    the same text again, or an error that never says why in detail
//   sign(key, text), verify(pub, text, signature)
//
// Sealed is with a new X25519 pair for every text: the secret both sides find is stretched (HKDF-SHA256) into
// one key for AES-256-GCM, which is used once. about says what the text is for ("keys of <machine>"): one that
// is opened as something else does not open. Signed is with Ed25519. A key is 32 bytes in base64, so a public
// one fits into a line of the start text.
//
// It needs nothing but node, so the machine runs it in the match server's own image, in a container without a
// network, and hands it everything on its input, where no list of processes shows it:
//
//   <public key> \n <about> \n <the text ...>        node seal.mjs seal
//   <private key> \n <about> \n <the sealed text>    node seal.mjs open
import { createCipheriv, createDecipheriv, createPrivateKey, createPublicKey, diffieHellman, generateKeyPairSync, hkdfSync, sign as signed, verify as verified } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

const KIND = { seal: 'x25519', sign: 'ed25519' };
// (what stands before the 32 bytes of a key in its usual form)
const BEFORE = {
  x25519: { spki: '302a300506032b656e032100', pkcs8: '302e020100300506032b656e04220420' },
  ed25519: { spki: '302a300506032b6570032100', pkcs8: '302e020100300506032b657004220420' },
};
const TAG = 16;

const bytesOf = (text, what) => {
  const b = Buffer.from(String(text ?? ''), 'base64');
  if (b.length !== 32) throw new Error(`seal: a ${what} key has 32 bytes in base64`);
  return b;
};
const publicOf = (kind, text) => createPublicKey({ key: Buffer.concat([Buffer.from(BEFORE[kind].spki, 'hex'), bytesOf(text, 'public')]), format: 'der', type: 'spki' });
const privateOf = (kind, text) => createPrivateKey({ key: Buffer.concat([Buffer.from(BEFORE[kind].pkcs8, 'hex'), bytesOf(text, 'private')]), format: 'der', type: 'pkcs8' });
const rawOf = (key) => key.export({ format: 'der', type: 'spki' }).subarray(-32);

/** A new pair for 'seal' or 'sign': { pub, key }. */
export function newPair(use) {
  if (!Object.hasOwn(KIND, use)) throw new Error('seal: a pair is for seal or for sign');
  const p = generateKeyPairSync(KIND[use]);
  return { pub: rawOf(p.publicKey).toString('base64'), key: p.privateKey.export({ format: 'der', type: 'pkcs8' }).subarray(-32).toString('base64') };
}

function onceOf(secret, from, to, about) {
  const k = Buffer.from(hkdfSync('sha256', secret, Buffer.concat([from, to]), `house 1 ${about}`, 44));
  return [k.subarray(0, 32), k.subarray(32)];
}

export function seal(pub, about, text) {
  const to = publicOf('x25519', pub);
  const own = generateKeyPairSync('x25519');
  const from = rawOf(own.publicKey);
  const [key, iv] = onceOf(diffieHellman({ privateKey: own.privateKey, publicKey: to }), from, rawOf(to), about);
  const c = createCipheriv('aes-256-gcm', key, iv, { authTagLength: TAG });
  const body = Buffer.concat([c.update(text), c.final()]);
  return Buffer.concat([from, c.getAuthTag(), body]).toString('base64');
}

export function open(key, about, sealed) {
  const own = privateOf('x25519', key);
  const b = Buffer.from(String(sealed ?? ''), 'base64');
  try {
    if (b.length < 32 + TAG) throw new Error('short');
    const from = b.subarray(0, 32);
    const [k, iv] = onceOf(diffieHellman({ privateKey: own, publicKey: publicOf('x25519', from.toString('base64')) }), from, rawOf(createPublicKey(own)), about);
    const d = createDecipheriv('aes-256-gcm', k, iv, { authTagLength: TAG });
    d.setAuthTag(b.subarray(32, 32 + TAG));
    return Buffer.concat([d.update(b.subarray(32 + TAG)), d.final()]);
  } catch {
    throw new Error(`seal: this does not open as "${about}" with this key`);
  }
}

export const sign = (key, text) => signed(null, Buffer.from(text), privateOf('ed25519', key)).toString('base64');

export function verify(pub, text, signature) {
  const s = Buffer.from(String(signature ?? ''), 'base64');
  return s.length === 64 && verified(null, Buffer.from(text), publicOf('ed25519', pub), s);
}

function main([what]) {
  if (what !== 'seal' && what !== 'open') {
    console.error('seal: node seal.mjs seal | open (the head of this file says what it reads)');
    return 2;
  }
  const all = readFileSync(0);
  const a = all.indexOf(10), b = all.indexOf(10, a + 1);
  const [key, about, rest] = [all.subarray(0, a).toString(), all.subarray(a + 1, b).toString(), all.subarray(b + 1)];
  try {
    if (a < 0 || b < 0) throw new Error('seal: the key, what it is for and the text, each from a new line');
    process.stdout.write(what === 'seal' ? `${seal(key, about, rest)}\n` : open(key, about, rest.toString()));
    return 0;
  } catch (e) {
    console.error(e.message);
    return 1;
  }
}

if (process.argv[1] === fileURLToPath(import.meta.url)) process.exitCode = main(process.argv.slice(2));
