// What only the operator can open, and what only the operator can have written (../seal.mjs).
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { newPair, open, seal, sign, verify } from '../seal.mjs';

const PROGRAM = fileURLToPath(new URL('../seal.mjs', import.meta.url));

test('only the holder of the key opens a sealed text, and only as what it was sealed for', () => {
  const me = newPair('seal'), other = newPair('seal');
  const text = Buffer.from('two keys and a line of state '.repeat(400));
  const s = seal(me.pub, 'keys of h-1', text);
  assert.match(s, /^[A-Za-z0-9+/]+={0,2}$/);
  assert.deepEqual(open(me.key, 'keys of h-1', s), text);
  assert.notEqual(s, seal(me.pub, 'keys of h-1', text), 'every sealing has a key of its own');
  for (const [key, about, what] of [
    [other.key, 'keys of h-1', s], [me.key, 'state of h-1', s], [me.key, 'keys of h-2', s], [me.key, 'keys of h-1', ''], [me.key, 'keys of h-1', s.slice(0, 40)],
    [me.key, 'keys of h-1', `${s.slice(0, -8)}AAAAAAA=`], [me.key, 'keys of h-1', `${s[0] === 'B' ? 'C' : 'B'}${s.slice(1)}`], [me.key, 'keys of h-1', 'not even base64 !'],
  ]) assert.throws(() => open(key, about, what), /^Error: seal: /);
});

test('a signature holds for these bytes and this key alone', () => {
  const me = newPair('sign'), other = newPair('sign');
  const s = sign(me.key, 'do restart\n');
  assert.equal(Buffer.from(s, 'base64').length, 64);
  assert.equal(verify(me.pub, 'do restart\n', s), true);
  assert.equal(verify(me.pub, 'do restart', s), false);
  assert.equal(verify(other.pub, 'do restart\n', s), false);
  assert.equal(verify(me.pub, 'do restart\n', s.slice(4)), false);
  assert.equal(verify(me.pub, 'do restart\n', ''), false);
});

test('a key of another length, or for the other use, is said and not used', () => {
  assert.throws(() => seal('AAAA', 'x', 'y'), /seal: a public key has 32 bytes/);
  assert.throws(() => sign('', 'y'), /seal: a private key has 32 bytes/);
  assert.throws(() => newPair('both'), /seal: /);
});

test('as a program in the machine\'s container: it takes all from its input and never says a key', () => {
  const me = newPair('seal');
  const run = (args, input) => spawnSync(process.execPath, [PROGRAM, ...args], { input, encoding: 'utf8' });
  const made = run(['seal'], `${me.pub}\nkeys of h-1\nline one\nline two\n`);
  assert.equal(made.status, 0, made.stderr);
  assert.equal(open(me.key, 'keys of h-1', made.stdout.trim()).toString(), 'line one\nline two\n');
  const back = run(['open'], `${me.key}\nkeys of h-1\n${made.stdout}`);
  assert.equal(back.stdout, 'line one\nline two\n');
  const wrong = run(['open'], `${newPair('seal').key}\nkeys of h-1\n${made.stdout}`);
  assert.equal(wrong.status, 1);
  assert.equal(wrong.stdout, '');
  assert.match(wrong.stderr, /^seal: /);
  assert.equal(run([], '').status, 2);
});

test('the machine\'s openssl reads the same keys and signatures', () => {
  const dir = mkdtempSync(join(tmpdir(), 'house-seal-'));
  try {
    const me = newPair('sign');
    writeFileSync(join(dir, 'pub'), `-----BEGIN PUBLIC KEY-----\nMCowBQYDK2VwAyEA${me.pub}\n-----END PUBLIC KEY-----\n`);
    writeFileSync(join(dir, 'text'), 'do restart\n');
    writeFileSync(join(dir, 'sig'), Buffer.from(sign(me.key, 'do restart\n'), 'base64'));
    const ask = () => spawnSync('openssl', ['pkeyutl', '-verify', '-pubin', '-inkey', join(dir, 'pub'), '-rawin', '-in', join(dir, 'text'), '-sigfile', join(dir, 'sig')], { encoding: 'utf8' });
    assert.equal(ask().status, 0, ask().stderr);
    writeFileSync(join(dir, 'text'), 'do stop\n');
    assert.notEqual(ask().status, 0);
    // a pair that openssl made on the machine opens what node sealed for it
    const der = spawnSync('openssl', ['genpkey', '-algorithm', 'X25519', '-outform', 'DER']).stdout;
    const pub = spawnSync('openssl', ['pkey', '-inform', 'DER', '-pubout', '-outform', 'DER'], { input: der }).stdout;
    assert.equal(open(der.subarray(-32).toString('base64'), 'limits', seal(pub.subarray(-32).toString('base64'), 'limits', 'a number')).toString(), 'a number');
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});
