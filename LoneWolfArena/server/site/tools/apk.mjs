#!/usr/bin/env node
// What an APK says about itself, read from the file with nothing but Node: package, version, size,
// the oldest Android, the rights, the name under its icon, the certificate it is signed with, and
// its SHA-256. The site shows these facts, so they come from the file and never from memory.
//
//   node site/tools/apk.mjs <file.apk>            prints them
//   node site/tools/apk.mjs <file.apk> --write    and writes them into brand.json ("app")
//          --write refuses a file signed with a debug key, one with another key than before (phones
//          would not install it over the old game; --new-key only if nobody has the old one), an
//          older version (--back for going back on purpose), and a right that /check cannot explain
import { createHash, X509Certificate } from 'node:crypto';
import { readFileSync, writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { inflateRawSync } from 'node:zlib';
import { VERSION_RE } from '../../dl/src/build.js';
import { ANDROID } from '../src/brand.js';
import { RIGHTS } from '../pages/check.mjs';
import { SITE, readJson } from './files.mjs';

const sha256 = (b) => createHash('sha256').update(b).digest('hex');
const fail = (why) => { throw new Error(`not an APK that can be read: ${why}`); };

// ---- the zip around it: its table of contents and one file

export function zipOf(b) {
  let end = b.length - 22;
  while (end >= 0 && b.readUInt32LE(end) !== 0x06054b50) end--;
  if (end < 0) fail('no end of a zip');
  const count = b.readUInt16LE(end + 10);
  const start = b.readUInt32LE(end + 16);
  const entries = new Map();
  for (let i = 0, o = start; i < count; i++) {
    if (b.readUInt32LE(o) !== 0x02014b50) fail('a broken table of contents');
    const [name, extra, note] = [28, 30, 32].map((k) => b.readUInt16LE(o + k));
    entries.set(b.toString('utf8', o + 46, o + 46 + name), { method: b.readUInt16LE(o + 10), packed: b.readUInt32LE(o + 20), at: b.readUInt32LE(o + 42) });
    o += 46 + name + extra + note;
  }
  const get = (name) => {
    const e = entries.get(name);
    if (!e) return null;
    const from = e.at + 30 + b.readUInt16LE(e.at + 26) + b.readUInt16LE(e.at + 28);
    const raw = b.subarray(from, from + e.packed);
    return e.method === 0 ? raw : inflateRawSync(raw);
  };
  return { names: [...entries.keys()], start, get };
}

// ---- Android's binary XML and its table of texts (frameworks/base ResourceTypes.h)

function stringsOf(b, at) { // a pool of texts
  const count = b.readUInt32LE(at + 8);
  const utf8 = (b.readUInt32LE(at + 16) & 0x100) !== 0;
  const texts = at + b.readUInt32LE(at + 20);
  return (i) => {
    if (i >= count) return null;
    let o = texts + b.readUInt32LE(at + b.readUInt16LE(at + 2) + i * 4);
    if (!utf8) {
      let n = b.readUInt16LE(o); o += 2;
      if (n & 0x8000) { n = ((n & 0x7fff) << 16) | b.readUInt16LE(o); o += 2; }
      return b.toString('utf16le', o, o + n * 2);
    }
    const length = () => { const n = b[o++]; return n & 0x80 ? ((n & 0x7f) << 8) | b[o++] : n; };
    length(); // in letters
    const n = length(); // in bytes
    return b.toString('utf8', o, o + n);
  };
}

const chunks = function* chunks(b, from, to) {
  for (let o = from; o + 8 <= to; o += b.readUInt32LE(o + 4)) {
    if (b.readUInt32LE(o + 4) < 8) fail('a broken part');
    yield [b.readUInt16LE(o), o];
  }
};

const ATTRIBUTE = { 0x01010003: 'name', 0x01010001: 'label', 0x0101000f: 'debuggable', 0x0101020c: 'minSdkVersion', 0x0101021b: 'versionCode', 0x0101021c: 'versionName', 0x01010270: 'targetSdkVersion' };

export function elementsOf(xml) { // every element of a binary XML: [name, {attribute: value}]
  let text = null;
  let ids = [];
  const out = [];
  for (const [type, at] of chunks(xml, xml.readUInt16LE(2), xml.length)) {
    if (type === 0x0001) text = stringsOf(xml, at);
    if (type === 0x0180) ids = Array.from({ length: (xml.readUInt32LE(at + 4) - 8) / 4 }, (_, i) => xml.readUInt32LE(at + 8 + i * 4));
    if (type !== 0x0102) continue;
    const body = at + 16;
    const attributes = {};
    for (let i = 0; i < xml.readUInt16LE(body + 12); i++) {
      const o = body + xml.readUInt16LE(body + 8) + i * xml.readUInt16LE(body + 10);
      const key = xml.readUInt32LE(o + 4);
      const kind = xml[o + 15];
      const data = xml.readUInt32LE(o + 16);
      attributes[ATTRIBUTE[ids[key]] || text(key)] = kind === 0x03 ? text(data) : kind === 0x12 ? data !== 0 : kind === 0x01 ? { ref: data } : data;
    }
    out.push([text(xml.readUInt32LE(body + 4)), attributes]);
  }
  return out;
}

export function resourceText(table, id) { // the text of @string/..., in the default language
  let text = null;
  let found = null;
  for (const [type, at] of chunks(table, table.readUInt16LE(2), table.length)) {
    if (type === 0x0001 && !text) text = stringsOf(table, at);
    if (type !== 0x0200 || table.readUInt32LE(at + 8) !== id >>> 24) continue;
    for (const [kind, o] of chunks(table, at + table.readUInt16LE(at + 2), at + table.readUInt32LE(at + 4))) {
      if (kind !== 0x0201 || table[o + 8] !== ((id >>> 16) & 0xff)) continue;
      const n = id & 0xffff;
      const offsets = o + table.readUInt16LE(o + 2);
      let where = null;
      if (table[o + 9] & 1) { // only the entries that exist
        for (let i = 0; i < table.readUInt32LE(o + 12); i++) if (table.readUInt16LE(offsets + i * 4) === n) where = table.readUInt16LE(offsets + i * 4 + 2) * 4;
      } else if (n < table.readUInt32LE(o + 12)) where = table.readUInt32LE(offsets + n * 4);
      if (where === null || where === 0xffffffff) continue;
      const value = o + table.readUInt32LE(o + 16) + where + 8;
      if (table[value + 3] !== 0x03) continue;
      const config = table.subarray(o + 24, o + 20 + table.readUInt32LE(o + 20));
      if (found === null || config.every((x) => x === 0)) found = text(table.readUInt32LE(value + 4));
    }
  }
  return found;
}

// ---- the signature block in front of the table of contents (Android's scheme 2 and 3)

export function signersOf(b, start) {
  if (start < 32 || b.toString('latin1', start - 16, start) !== 'APK Sig Block 42') return {};
  const list = (at) => { // things with their length in front, one after the other
    const out = [];
    for (let o = at + 4; o < at + 4 + b.readUInt32LE(at); o += 4 + b.readUInt32LE(o)) out.push(o);
    return out;
  };
  const out = {};
  const size = Number(b.readBigUInt64LE(start - 24));
  for (let o = start - size; o < start - 24;) {
    const length = Number(b.readBigUInt64LE(o));
    const scheme = { 0x7109871a: 2, 0xf05368c0: 3, 0x1b93ad61: 3.1 }[b.readUInt32LE(o + 8)];
    if (scheme) {
      out[scheme] = list(o + 12).map((signer) => {
        const digests = signer + 8; // (the signer's length, then the length of what is signed)
        const [certificate] = list(digests + 4 + b.readUInt32LE(digests));
        return b.subarray(certificate + 4, certificate + 4 + b.readUInt32LE(certificate));
      });
    }
    o += 8 + length;
  }
  return out;
}

export function factsOf(b) {
  if (b.length < 100 || b.readUInt32LE(0) !== 0x04034b50) fail('it does not begin like a zip');
  const zip = zipOf(b);
  const manifest = zip.get('AndroidManifest.xml') || fail('no manifest');
  const elements = elementsOf(manifest);
  const one = (name) => elements.find(([n]) => n === name)?.[1] || {};
  const signers = signersOf(b, zip.start);
  const [certificate] = signers[3] || signers[2] || [];
  let label = one('application').label;
  if (label?.ref) label = resourceText(zip.get('resources.arsc') || fail('no resources'), label.ref);
  return {
    package: one('manifest').package,
    version: one('manifest').versionName,
    version_code: one('manifest').versionCode,
    min_sdk: one('uses-sdk').minSdkVersion,
    target_sdk: one('uses-sdk').targetSdkVersion,
    label: label ?? '',
    rights: [...new Set(elements.filter(([n]) => n.startsWith('uses-permission')).map(([, a]) => String(a.name).replace(/^android\.permission\./, '')))].sort(),
    debuggable: one('application').debuggable === true,
    processors: [...new Set(zip.names.map((n) => /^lib\/([^/]+)\//.exec(n)?.[1]).filter(Boolean))].sort(),
    bytes: b.length,
    sha256: sha256(b),
    schemes: Object.keys(signers).map(Number).sort(),
    certificate_sha256: certificate ? sha256(certificate) : '',
    signed_by: certificate ? new X509Certificate(certificate).subject.replace(/\n/g, ', ') : '',
  };
}

// A right that belongs to the app itself (Android's own tools add one: <package>.DYNAMIC_RECEIVER_...)
// is nothing a player could be asked for.
export const shownRights = (f) => f.rights.filter((r) => !r.startsWith(`${f.package}.`));

// What stands against giving this file to people ([] when nothing does).
export function fileFaults(f) {
  const faults = [];
  if (!f.certificate_sha256) faults.push('the file is not signed for today\'s Android (scheme 2 or 3)');
  if (/CN=Android Debug/i.test(f.signed_by)) faults.push('the file is signed with a debug key, not with our release key');
  if (f.debuggable) faults.push('the file is a debug build');
  if (f.processors.length && !f.processors.includes('arm64-v8a')) faults.push('the file has no 64-bit part: new phones do not run it');
  if (f.processors.length && !f.processors.includes('armeabi-v7a')) faults.push(`the file has no 32-bit part: many simple phones cannot install it, and /support says that every phone with Android ${ANDROID[f.min_sdk]} or newer can play`);
  if (!VERSION_RE.test(f.version)) faults.push(`the version is "${f.version}", not like 1.0.0`);
  if (!ANDROID[f.min_sdk]) faults.push(`its oldest Android is API ${f.min_sdk}, which src/brand.js does not know`);
  for (const r of shownRights(f)) if (!RIGHTS[r]) faults.push(`the file asks for ${r}, and /check has no reason for it (pages/check.mjs RIGHTS)`);
  return faults;
}

// brand.json with this file's facts. today: "2026-12-28" (India), the day it is given out from.
export function withFacts(raw, f, today) {
  const app = {
    ...raw.app, package: f.package, version: f.version, version_code: f.version_code, bytes: f.bytes, about_mb: Math.round(f.bytes / 1e6),
    min_sdk: f.min_sdk, sha256: f.sha256, certificate_sha256: f.certificate_sha256, rights: shownRights(f),
  };
  if (raw.app.sha256 !== f.sha256) app.released = today > raw.launch.day ? today : raw.launch.day;
  return { ...raw, app, updated: raw.app.sha256 === f.sha256 ? raw.updated : today };
}

export const today = (now = Date.now()) => new Date(now + 5.5 * 3600e3).toISOString().slice(0, 10); // in India
export const writeBrand = (raw) => writeFileSync(new URL('brand.json', SITE), `${JSON.stringify(raw, null, 2)}\n`);

export function writeFaults(raw, f, { back = false, newKey = false } = {}) {
  const faults = fileFaults(f);
  const known = /^[0-9a-f]{64}$/.test(raw.app.certificate_sha256);
  if (known && !newKey && raw.app.certificate_sha256 !== f.certificate_sha256) faults.push('the file is signed with another key than the one before: phones would not install it over the old game');
  if (known && !newKey && raw.app.package !== f.package) faults.push(`the package is ${f.package}, it was ${raw.app.package}: phones would see another app`);
  if (!back && f.version_code < raw.app.version_code) faults.push(`its version code ${f.version_code} is older than ${raw.app.version_code} (--back to go back on purpose)`);
  if (!back && f.version_code === raw.app.version_code && known && f.sha256 !== raw.app.sha256) faults.push(`another file with the same version code ${f.version_code}: phones would not see it as new`);
  return faults;
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  const args = process.argv.slice(2);
  const [path] = args.filter((a) => !a.startsWith('--'));
  if (!path) { console.error('node site/tools/apk.mjs <file.apk> [--write [--back] [--new-key]]'); process.exit(2); }
  const f = factsOf(readFileSync(path));
  for (const [k, v] of Object.entries(f)) console.log(`${k.padEnd(20)} ${Array.isArray(v) ? v.join(', ') : v}`);
  if (args.includes('--write')) {
    const raw = readJson('brand.json');
    const faults = writeFaults(raw, f, { back: args.includes('--back'), newKey: args.includes('--new-key') });
    if (faults.length) {
      console.error(`\nbrand.json NOT changed:\n${faults.map((x) => `  - ${x}`).join('\n')}`);
      process.exit(1);
    }
    writeBrand(withFacts(raw, f, today()));
    console.log('\nwritten into brand.json ("app"). Next: tools/load_apk.mjs with the same file, then tools/ready.mjs.');
  }
}
