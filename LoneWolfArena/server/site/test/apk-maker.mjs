// An APK for tests, made here from nothing: a zip with Android's binary manifest, a table of texts
// with the name of the app, one library, and the signature block of scheme 2 or 3 around an
// invented certificate. It holds what tools/apk.mjs reads, nothing else.
import { deflateRawSync } from 'node:zlib';

export const CERTIFICATES = {
  release: 'MIIBjTCCATOgAwIBAgIUVGXs4vrT4AwTu7NLklNttPz5R4IwCgYIKoZIzj0EAwIwGzEZMBcGA1UEAwwQS2VscHZhcm4gUmVsZWFzZTAgFw0yNjEyMjMxNDEzNTNaGA8yMDUxMDgxNDE0MTM1M1owGzEZMBcGA1UEAwwQS2VscHZhcm4gUmVsZWFzZTBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABKJ7q0Q9RLmbRV1Rq7XxNhcQomDepYLsEiOQYoHxH0wJa6Y/HYKxpytR8H/H66cq8aLVS5FROwNfC3R+EhFMNT2jUzBRMB0GA1UdDgQWBBSB7vAtAEiqqR+2NpUgjFEfxyHipTAfBgNVHSMEGDAWgBSB7vAtAEiqqR+2NpUgjFEfxyHipTAPBgNVHRMBAf8EBTADAQH/MAoGCCqGSM49BAMCA0gAMEUCIB+dYGMBeMcoM2H/z/cS1i0RkrzuQ9KJrRrR/8XYWL49AiEAubAuhRwtrFtlZC2SBbkhPLfKf9M+n+ddlHE3XTTeNxA=',
  other: 'MIIBiDCCAS2gAwIBAgIUEwt9r5MoiVbKoA+zowd8YR39wUUwCgYIKoZIzj0EAwIwGDEWMBQGA1UEAwwNU29tZWJvZHkgRWxzZTAgFw0yNjEyMjMxNDEzNTNaGA8yMDUxMDgxNDE0MTM1M1owGDEWMBQGA1UEAwwNU29tZWJvZHkgRWxzZTBZMBMGByqGSM49AgEGCCqGSM49AwEHA0IABBZDiVbqxGNQ1nce8jPn3go2kvbhKN21yXzSKrmZAbCOm0bZEs6M/PQOdQ3WGzbzreGq/yds9UXCIH63MzOhhWujUzBRMB0GA1UdDgQWBBRBbtaqUiL0T42I/ORzT/Nffvs3NDAfBgNVHSMEGDAWgBRBbtaqUiL0T42I/ORzT/Nffvs3NDAPBgNVHRMBAf8EBTADAQH/MAoGCCqGSM49BAMCA0kAMEYCIQDEkN34XP3JfLFC0O6uhLtaFfzczoeTDD7TwFIrTfwy0QIhAIMGojgE807UuC4HP3k5ZT4xcSUQBd7fRqfbMwmF3mU7',
  debug: 'MIIBxTCCAWugAwIBAgIUOk1V8tQcA4MueRV7giFjeikLt8IwCgYIKoZIzj0EAwIwNzELMAkGA1UEBhMCVVMxEDAOBgNVBAoMB0FuZHJvaWQxFjAUBgNVBAMMDUFuZHJvaWQgRGVidWcwIBcNMjYxMjIzMTQxMzUzWhgPMjA1MTA4MTQxNDEzNTNaMDcxCzAJBgNVBAYTAlVTMRAwDgYDVQQKDAdBbmRyb2lkMRYwFAYDVQQDDA1BbmRyb2lkIERlYnVnMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEjUvln3BNNQWgxr3RvStrnmUza24NfDwQBeHfu/C9hThhVDK0XY64IAjfCyJD3i0FpYRZB+/f0tQe1EpdJOp0rKNTMFEwHQYDVR0OBBYEFEyo3t7ybY4wfpiwwuZLhUyTAYCRMB8GA1UdIwQYMBaAFEyo3t7ybY4wfpiwwuZLhUyTAYCRMA8GA1UdEwEB/wQFMAMBAf8wCgYIKoZIzj0EAwIDSAAwRQIhAJpyfj39zwkT9i6u9LFThmjc4WL/y97Xo0Asno3VdcHVAiBRLbx+lpZqKmgerN7falkxnsgkoEX08LoYvZ3kcd6B9w==',
};

const u8 = (...v) => Buffer.from(v);
const u16 = (...v) => { const b = Buffer.alloc(v.length * 2); v.forEach((x, i) => b.writeUInt16LE(x, i * 2)); return b; };
const u32 = (...v) => { const b = Buffer.alloc(v.length * 4); v.forEach((x, i) => b.writeUInt32LE(x >>> 0, i * 4)); return b; };
const u64 = (v) => { const b = Buffer.alloc(8); b.writeBigUInt64LE(BigInt(v)); return b; };
const chunk = (type, header, body) => Buffer.concat([u16(type, 8 + header.length), u32(8 + header.length + body.length), header, body]);

function pool(texts, utf8) { // a pool of texts, in one of its two forms
  const parts = texts.map((t) => {
    if (!utf8) return Buffer.concat([u16(t.length), Buffer.from(t, 'utf16le'), u16(0)]);
    const b = Buffer.from(t, 'utf8');
    const n = (x) => (x < 0x80 ? u8(x) : u8(0x80 | (x >> 8), x & 0xff));
    return Buffer.concat([n(t.length), n(b.length), b, u8(0)]);
  });
  const offsets = [];
  let at = 0;
  for (const p of parts) { offsets.push(at); at += p.length; }
  const body = Buffer.concat([u32(...offsets), ...parts, Buffer.alloc((4 - (at % 4)) % 4)]);
  return chunk(0x0001, u32(texts.length, 0, utf8 ? 0x100 : 0, 28 + texts.length * 4, 0), body);
}

const NAMES = [['versionCode', 0x0101021b], ['versionName', 0x0101021c], ['minSdkVersion', 0x0101020c], ['targetSdkVersion', 0x01010270], ['name', 0x01010003], ['label', 0x01010001], ['debuggable', 0x0101000f]];

function manifest(o) {
  const texts = NAMES.map(([n]) => n);
  const t = (s) => { let i = texts.indexOf(s); if (i < 0) i = texts.push(s) - 1; return i; };
  const text = (k, v) => [t(k), 0x03, t(v), t(v)];
  const number = (k, v) => [t(k), 0x10, v];
  const element = (name, attributes) => {
    const body = Buffer.concat(attributes.map(([key, kind, data, raw = 0xffffffff]) => Buffer.concat([u32(0xffffffff, key, raw), u16(8), u8(0, kind), u32(data)])));
    return chunk(0x0102, u32(1, 0xffffffff), Buffer.concat([u32(0xffffffff, t(name)), u16(20, 20, attributes.length, 0, 0, 0), body]));
  };
  const parts = [
    element('manifest', [number('versionCode', o.version_code), text('versionName', o.version), text('package', o.package)]),
    element('uses-sdk', [number('minSdkVersion', o.min_sdk), number('targetSdkVersion', o.target_sdk)]),
    ...o.rights.map((r) => element('uses-permission', [text('name', r.includes('.') ? r : `android.permission.${r}`)])),
    element('application', [[t('label'), 0x01, 0x7f020001], ...(o.debuggable ? [[t('debuggable'), 0x12, 0xffffffff]] : [])]),
  ];
  return chunk(0x0003, Buffer.alloc(0), Buffer.concat([pool(texts, o.utf8), chunk(0x0180, Buffer.alloc(0), u32(...NAMES.map(([, id]) => id))), ...parts]));
}

function resources(label) { // @string/app_name = 0x7f020001, once in a second language, once by default
  const type = (config, text) => {
    const entry = Buffer.concat([u16(8, 0), u32(0), u16(8), u8(0, 0x03), u32(text)]);
    return chunk(0x0201, Buffer.concat([u8(2, 0), u16(0), u32(2, 20 + 28 + 8), u32(28), config]), Buffer.concat([u32(0xffffffff, 0), entry]));
  };
  const hindi = Buffer.alloc(24); hindi.write('hi', 4);
  const name = Buffer.alloc(256);
  const inside = Buffer.concat([pool(['attr', 'string'], true), pool(['app_name'], true), chunk(0x0202, Buffer.concat([u8(2, 0), u16(0), u32(2)]), u32(0, 0)), type(hindi, 1), type(Buffer.alloc(24), 0)]);
  return chunk(0x0002, u32(1), Buffer.concat([pool([label, 'another language'], true), chunk(0x0200, Buffer.concat([u32(0x7f), name, u32(288, 2, 0, 1, 0)]), inside)]));
}

const sized = (b) => Buffer.concat([u32(b.length), b]);

function signatures(o) {
  const one = (certificate) => {
    const data = Buffer.concat([sized(sized(Buffer.concat([u32(0x0201), sized(Buffer.alloc(32))]))), sized(sized(Buffer.from(CERTIFICATES[certificate], 'base64'))), sized(Buffer.alloc(0))]);
    return sized(sized(Buffer.concat([sized(data), sized(Buffer.alloc(0)), sized(Buffer.alloc(0))])));
  };
  const pairs = Buffer.concat([[0x42726577, Buffer.alloc(40)], ...o.schemes.map((s) => [s === 2 ? 0x7109871a : 0xf05368c0, one(o.certificate)])]
    .map(([id, value]) => Buffer.concat([u64(4 + value.length), u32(id), value])));
  const size = pairs.length + 24;
  return Buffer.concat([u64(size), pairs, u64(size), Buffer.from('APK Sig Block 42')]);
}

export function makeApk(options = {}) {
  const o = {
    package: 'org.example.kelpvarn', version: '1.0.0', version_code: 7, min_sdk: 25, target_sdk: 36, label: 'Kelpvarn', debuggable: false, utf8: true,
    rights: ['INTERNET', 'VIBRATE', 'RECORD_AUDIO', 'ACCESS_NETWORK_STATE', 'ACCESS_WIFI_STATE', 'CHANGE_WIFI_MULTICAST_STATE', 'org.example.kelpvarn.DYNAMIC_RECEIVER_NOT_EXPORTED_PERMISSION'],
    processors: ['arm64-v8a', 'armeabi-v7a'], library: Buffer.alloc(200, 7), certificate: 'release', schemes: [2, 3], ...options,
  };
  const files = [['AndroidManifest.xml', manifest(o), 8], ['resources.arsc', resources(o.label), 0], ...o.processors.map((p) => [`lib/${p}/libgame.so`, o.library, o.library.length > 1000 ? 0 : 8])];
  const locals = [];
  const table = [];
  let at = 0;
  for (const [name, content, method] of files) {
    const packed = method === 8 ? deflateRawSync(content) : content;
    const local = Buffer.concat([u32(0x04034b50), u16(20, 0, method, 0, 0), u32(0, packed.length, content.length), u16(name.length, 0), Buffer.from(name), packed]);
    table.push(Buffer.concat([u32(0x02014b50), u16(20, 20, 0, method, 0, 0), u32(0, packed.length, content.length), u16(name.length, 0, 0, 0, 0), u32(0, at), Buffer.from(name)]));
    locals.push(local);
    at += local.length;
  }
  const signed = o.schemes.length ? signatures(o) : Buffer.alloc(0);
  const directory = Buffer.concat(table);
  return Buffer.concat([...locals, signed, directory, u32(0x06054b50), u16(0, 0, files.length, files.length), u32(directory.length, at + signed.length), u16(0)]);
}
