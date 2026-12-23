#!/usr/bin/env node
// The pictures of the site: what each must show, how big it is, and which are still the drawings we
// put there ourselves.
//
//   node site/tools/pictures.mjs        prints the list "pictures to replace"
//
// To replace one: save the new picture over the old one in site/pictures/ under the same name, with
// the same size in pixels and not heavier than max_kb of pictures/list.json. Nothing else to change:
// list.json knows our drawing by its hash ("drawn"), so another file is no longer one. A drawing that
// shall stay for good: take its "drawn" away. A part we do not have yet can stay away from the page
// with "leave_out": true (the trailer, one of the shots).
import { fileURLToPath } from 'node:url';
import { pictures } from './files.mjs';

const u24 = (b, o) => b.readUIntLE(o, 3);

function boxes(b, from, to) { // an MP4's boxes: [type, start of its content, end]
  const out = [];
  for (let o = from; o + 8 <= to;) {
    let size = b.readUInt32BE(o);
    let head = 8;
    if (size === 1) { size = Number(b.readBigUInt64BE(o + 8)); head = 16; } else if (size === 0) size = to - o;
    if (size < head || o + size > to) break;
    out.push([b.toString('latin1', o + 4, o + 8), o + head, o + size]);
    o += size;
  }
  return out;
}

// What a file really is: {type, width, height, notes (hidden notes such as the place of a photo),
// and for a video: early (it can play while it loads), codec}. null: none of these.
export function sizeOf(b) {
  const latin = (o, n) => b.toString('latin1', o, o + n);
  if (latin(1, 3) === 'PNG') return { type: 'png', width: b.readUInt32BE(16), height: b.readUInt32BE(20), notes: /eXIf|iTXt|tEXt|zTXt/.test(b.toString('latin1')) };
  if (b[0] === 0xff && b[1] === 0xd8) {
    let notes = false;
    for (let o = 2; o + 9 < b.length;) {
      if (b[o] !== 0xff) return null;
      const m = b[o + 1];
      if (m >= 0xc0 && m <= 0xcf && ![0xc4, 0xc8, 0xcc].includes(m)) return { type: 'jpg', width: b.readUInt16BE(o + 7), height: b.readUInt16BE(o + 5), notes };
      if (m === 0xe1) notes = true;
      o += 2 + b.readUInt16BE(o + 2);
    }
    return null;
  }
  if (latin(0, 4) === 'RIFF' && latin(8, 4) === 'WEBP') {
    const kind = latin(12, 4);
    const notes = kind === 'VP8X' && (b[20] & 0x0c) !== 0;
    if (kind === 'VP8X') return { type: 'webp', width: u24(b, 24) + 1, height: u24(b, 27) + 1, notes };
    if (kind === 'VP8 ') return { type: 'webp', width: b.readUInt16LE(26) & 0x3fff, height: b.readUInt16LE(28) & 0x3fff, notes };
    if (kind === 'VP8L') { const v = b.readUInt32LE(21); return { type: 'webp', width: (v & 0x3fff) + 1, height: ((v >> 14) & 0x3fff) + 1, notes }; }
    return null;
  }
  if (b.length > 22 && b.readUInt32LE(0) === 0x00010000) {
    const sides = Array.from({ length: b.readUInt16LE(4) }, (_, i) => b[6 + i * 16] || 256);
    return { type: 'ico', width: Math.max(...sides), height: Math.max(...sides), notes: false };
  }
  if (latin(4, 4) === 'ftyp') {
    const top = boxes(b, 0, b.length);
    const moov = top.find(([t]) => t === 'moov');
    if (!moov) return null;
    let size = [0, 0];
    for (const [t, from, to] of boxes(b, moov[1], moov[2])) {
      const tkhd = t === 'trak' && boxes(b, from, to).find(([k]) => k === 'tkhd');
      if (tkhd) size = [Math.max(size[0], b.readUInt16BE(tkhd[2] - 8)), Math.max(size[1], b.readUInt16BE(tkhd[2] - 4))];
    }
    return {
      type: 'mp4', width: size[0], height: size[1], notes: false,
      early: top.findIndex(([t]) => t === 'moov') < top.findIndex(([t]) => t === 'mdat'),
      codec: b.subarray(moov[1], moov[2]).includes('avc1') ? 'h264' : 'another',
    };
  }
  const svg = /^<svg[^>]* viewBox="0 0 (\d+) (\d+)"/.exec(b.toString('utf8', 0, 300));
  return svg ? { type: 'svg', width: +svg[1], height: +svg[2], notes: /<script|\son\w+=|(?:href|src)="(?!#)/.test(b.toString('utf8')) } : null;
}

// What is wrong with the file of one picture, in words ([] when nothing is; p: files.mjs pictures()).
export function pictureFaults(p) {
  if (!p.bytes) return [`${p.file} is not in site/pictures/`];
  const is = sizeOf(p.bytes);
  if (!is || is.type !== p.file.split('.').pop()) return [`${p.file} is not a picture of that kind`];
  const faults = [];
  if (p.file === 'trailer.mp4') {
    if (is.width * 9 !== is.height * 16) faults.push(`${p.file} is ${is.width} x ${is.height}, not 16:9`);
    if (is.codec !== 'h264') faults.push(`${p.file} is not H.264: old phones cannot play it`);
    if (!is.early) faults.push(`${p.file} plays only once all of it is there (ffmpeg -i in.mp4 -c copy -movflags +faststart out.mp4)`);
  } else if (is.width !== p.width || is.height !== p.height) faults.push(`${p.file} is ${is.width} x ${is.height}, not ${p.width} x ${p.height}`);
  if (p.bytes.length > p.max_kb * 1000) faults.push(`${p.file} weighs ${Math.ceil(p.bytes.length / 1000)} KB, at most ${p.max_kb}`);
  if (is.notes) faults.push(`${p.file} carries hidden notes (place, program): save it without them`);
  return faults;
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  const all = pictures();
  const left = all.filter((p) => p.drawn && !p.leave_out);
  console.log(`PICTURES TO REPLACE: ${left.length} of ${all.length} are still our own drawings (site/pictures/)\n`);
  for (const p of all) {
    const state = p.leave_out ? 'LEFT OUT' : p.drawn ? 'TO REPLACE' : 'there';
    console.log(`${state.padEnd(10)}  ${p.file.padEnd(20)}  ${`${p.width} x ${p.height}`.padEnd(11)}  at most ${p.max_kb} KB\n            ${p.shows}`);
    for (const f of pictureFaults(p)) console.log(`            WRONG: ${f}`);
  }
}
