// The facts of the game's file, read from the file itself (tools/apk.mjs).
import test from 'node:test';
import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { factsOf, fileFaults, today, withFacts, writeFaults } from '../tools/apk.mjs';
import { CERTIFICATES, makeApk } from './apk-maker.mjs';
import { RAW, finished } from './helpers.mjs';

const RIGHTS = ['ACCESS_NETWORK_STATE', 'ACCESS_WIFI_STATE', 'CHANGE_WIFI_MULTICAST_STATE', 'INTERNET', 'RECORD_AUDIO', 'VIBRATE'];
const print = (name) => createHash('sha256').update(Buffer.from(CERTIFICATES[name], 'base64')).digest('hex');

test('package, version, size, oldest Android, rights, name, certificate and SHA-256 come from the file', () => {
  for (const utf8 of [true, false]) {
    const apk = makeApk({ utf8 });
    assert.deepEqual(factsOf(apk), {
      package: 'org.example.kelpvarn', version: '1.0.0', version_code: 7, min_sdk: 25, target_sdk: 36, label: 'Kelpvarn',
      rights: [...RIGHTS, 'org.example.kelpvarn.DYNAMIC_RECEIVER_NOT_EXPORTED_PERMISSION'], debuggable: false, processors: ['arm64-v8a', 'armeabi-v7a'],
      bytes: apk.length, sha256: createHash('sha256').update(apk).digest('hex'), schemes: [2, 3], certificate_sha256: print('release'), signed_by: 'CN=Kelpvarn Release',
    });
  }
  assert.deepEqual(factsOf(makeApk({ schemes: [2] })).certificate_sha256, print('release'));
  assert.equal(factsOf(makeApk({ label: 'Kelpvärn 2' })).label, 'Kelpvärn 2', 'the default language, not the first one');
});

test('a file that must not go out is named with the reason', () => {
  const why = (o) => fileFaults(factsOf(makeApk(o)));
  assert.deepEqual(why({}), []);
  assert.match(why({ certificate: 'debug' })[0], /debug key/);
  assert.match(why({ debuggable: true })[0], /debug build/);
  assert.match(why({ schemes: [] })[0], /not signed/);
  assert.match(why({ processors: ['armeabi-v7a'] })[0], /no 64-bit part/);
  assert.match(why({ processors: ['arm64-v8a'] })[0] || '', /no 32-bit part.*every phone with Android 7\.1/, 'a quick test build has only one of the two');
  assert.match(why({ version: 'test' })[0], /not like 1\.0\.0/);
  assert.match(why({ min_sdk: 99 })[0], /API 99/);
  assert.match(why({ rights: ['INTERNET', 'READ_CONTACTS'] })[0], /READ_CONTACTS.*no reason/);
  for (const b of [Buffer.alloc(200), Buffer.from('PK\x03\x04' + 'x'.repeat(200), 'latin1')]) assert.throws(() => factsOf(b), /not an APK that can be read/);
});

test('--write takes the facts over, and nothing else', () => {
  const f = factsOf(makeApk());
  const before = { ...RAW, launch: { day: '2026-12-27', hour: 18 } }; // (the real day may move, or not be known yet)
  const raw = withFacts(before, { ...f, bytes: 91_234_567 }, '2026-12-26');
  assert.deepEqual(raw.app, {
    package: 'org.example.kelpvarn', version: '1.0.0', version_code: 7, bytes: 91_234_567, about_mb: 91, free_mb: RAW.app.free_mb, min_sdk: 25, sha256: f.sha256,
    certificate_sha256: print('release'), rights: RIGHTS, released: '2026-12-27',
  }, 'before the launch the file counts as given out on that day');
  assert.deepEqual({ ...raw, app: null, updated: null }, { ...before, app: null, updated: null });
  assert.equal(withFacts({ ...before, launch: { day: '', hour: 18 } }, f, '2026-12-26').app.released, '2026-12-26', 'while no day is known: today');
  assert.equal(raw.updated, '2026-12-26');
  const later = withFacts(raw, factsOf(makeApk({ version: '1.0.1', version_code: 8 })), '2027-01-05');
  assert.deepEqual([later.app.released, later.updated], ['2027-01-05', '2027-01-05']);
  assert.deepEqual(withFacts(later, factsOf(makeApk({ version: '1.0.1', version_code: 8 })), '2027-02-01').updated, '2027-01-05', 'the same file again changes no day');
  assert.equal(today(Date.UTC(2026, 11, 26, 19, 0)), '2026-12-27', 'the day in India');
});

test('phones could not install another key, an older or a renamed app over the game: --write says so', () => {
  const now = withFacts(finished(), factsOf(makeApk()), '2026-12-27');
  const why = (o, flags) => writeFaults(now, factsOf(makeApk(o)), flags);
  assert.deepEqual(why({ version: '1.0.1', version_code: 8 }), []);
  assert.deepEqual(why({}), [], 'the same file again is fine');
  assert.match(why({ version_code: 8, certificate: 'other' })[0], /another key/);
  assert.match(why({ version_code: 8, package: 'org.example.other', rights: ['INTERNET'] })[0], /another app/);
  assert.match(why({ version_code: 6 })[0], /older than 7/);
  assert.deepEqual(why({ version_code: 6 }, { back: true }), []);
  assert.match(why({ version: '1.0.1' })[0], /same version code 7/);
  assert.deepEqual(why({ version_code: 8, certificate: 'other' }, { newKey: true }), []);
  const none = finished({ app: { package: 'PACKAGE', version: 'VERSION', version_code: 0, sha256: 'SHA256', certificate_sha256: 'CERTIFICATE' } });
  assert.deepEqual(writeFaults(none, factsOf(makeApk())), [], 'and the first file of all');
});
