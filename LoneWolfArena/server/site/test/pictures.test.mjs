// The pictures of the site and their list (pictures/list.json, tools/pictures.mjs).
import test from 'node:test';
import assert from 'node:assert/strict';
import { readdirSync } from 'node:fs';
import { pictures, readJson } from '../tools/files.mjs';
import { pictureFaults, sizeOf } from '../tools/pictures.mjs';
import { SITE } from './helpers.mjs';

const LIST = readJson('pictures/list.json');

test('every picture of the list is there, in its size and not too heavy', () => {
  for (const p of pictures()) assert.deepEqual(pictureFaults(p), [], p.file);
  const files = readdirSync(new URL('pictures/', SITE)).sort();
  assert.deepEqual(files, [...LIST.map((p) => p.file), 'list.json', 'sea.svg'].sort(), 'no picture that the list does not name');
  for (const p of LIST) assert.ok(p.shows.length > 30, `${p.file}: what must it show?`);
});

test('a picture is ours until another file lies in its place', () => {
  const [first] = pictures([{ ...LIST[0] }]);
  assert.equal(first.drawn, pictures()[0].drawn);
  assert.equal(pictures([{ ...LIST[0], drawn: '0'.repeat(12) }])[0].drawn, false);
  assert.equal(pictures([{ ...LIST[0], file: 'nothing.webp' }])[0].bytes, null);
  assert.deepEqual(pictureFaults(pictures([{ ...LIST[0], file: 'nothing.webp' }])[0]), ['nothing.webp is not in site/pictures/']);
});

test('a picture of the wrong size, weight or kind is named with what is wrong', () => {
  const share = pictures().find((p) => p.file === 'share-1200x630.jpg');
  assert.match(pictureFaults({ ...share, width: 1000 })[0], /1200 x 630, not 1000 x 630/);
  assert.match(pictureFaults({ ...share, max_kb: 10 })[0], /weighs \d+ KB, at most 10/);
  assert.match(pictureFaults({ ...share, file: 'share.webp' })[0], /not a picture of that kind/);
  assert.match(pictureFaults({ ...share, bytes: Buffer.from('hello, this is not a picture at all') })[0], /not a picture/);
  // a photo with its notes (APP1 straight after the start)
  const noted = Buffer.concat([share.bytes.subarray(0, 2), Buffer.from([0xff, 0xe1, 0, 8, 69, 120, 105, 102, 0, 0]), share.bytes.subarray(2)]);
  assert.match(pictureFaults({ ...share, bytes: noted })[0], /hidden notes/);
});

test('a trailer must play on old phones, and while it loads', () => {
  const t = pictures().find((p) => p.file === 'trailer.mp4');
  assert.deepEqual(sizeOf(t.bytes), { type: 'mp4', width: 640, height: 360, notes: false, early: true, codec: 'h264' });
  const late = [];
  for (let o = 0; o < t.bytes.length;) { const n = t.bytes.readUInt32BE(o); late.push(t.bytes.subarray(o, o + n)); o += n; }
  late.sort((a, b) => (a.toString('latin1', 4, 8) === 'moov') - (b.toString('latin1', 4, 8) === 'moov'));
  assert.match(pictureFaults({ ...t, bytes: Buffer.concat(late) })[0], /faststart/);
  assert.match(pictureFaults({ ...t, bytes: Buffer.from(t.bytes.toString('latin1').replaceAll('avc1', 'hvc1'), 'latin1') })[0], /H\.264/);
});
