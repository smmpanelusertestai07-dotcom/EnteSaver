// "Ready for live?" (tools/ready.mjs): a finished site is, and every single thing that is missing
// makes it say NO with the reason.
import test from 'node:test';
import assert from 'node:assert/strict';
import { existsSync } from 'node:fs';
import { drawnHash, readFile, readJson, siteFiles } from '../tools/files.mjs';
import { factsOf, withFacts } from '../tools/apk.mjs';
import { claim, fileChecks, folderChecks, pageFaults, placeChecks, report, said, siteChecks } from '../tools/ready.mjs';
import { PART_BYTES, moneyWord } from '../../dl/src/build.js';
import { makeApk } from './apk-maker.mjs';
import { Assets, FINAL, RAW, SITE, client, envWith, finished, sha } from './helpers.mjs';
import { PAGE_HEADERS } from '../src/headers.js';

const APK = makeApk();
const done = (o = {}) => withFacts(finished(o), factsOf(APK), '2026-12-26');
const film = existsSync(new URL('pictures/trailer.mp4', SITE)); // (the trailer may be left out)
const list = readJson('pictures/list.json').map((p) => ({ ...p, drawn: undefined, leave_out: (p.file === 'trailer.mp4' && !film) || undefined })); // as if every picture were the real one
const ours = (p) => (p.leave_out ? p : { ...p, drawn: drawnHash(readFile(`pictures/${p.file}`)) }); // and as if it were still our drawing
const ask = (raw, o = {}) => folderChecks(raw, { list, legal: FINAL, ...o });
const no = (checks) => checks.filter((c) => c.faults.length).map((c) => `${c.title}: ${c.faults.join(' / ')}`);

test('a finished site is ready, and says so on one page', () => {
  assert.deepEqual(no(ask(done())), []);
  assert.deepEqual(no(fileChecks(done(), factsOf(APK))), []);
  assert.deepEqual(pageFaults(done(), { list, legal: FINAL }), []);
  const { text, ready } = report([...ask(done()), ...fileChecks(done(), factsOf(APK))], 'READY FOR LIVE?');
  assert.equal(ready, true);
  assert.match(text, /^READY FOR LIVE\?\n\nYES  1  no placeholder/);
  assert.match(text, /READY: all 11 are YES$/);
  assert.ok(text.split('\n').length < 40);
});

test('the site of the repository is not ready while a placeholder is left', () => {
  if (!JSON.stringify(RAW).includes('"NAME"')) return; // brand.json has its real values now
  const { text, ready } = report(folderChecks(RAW), 'READY FOR LIVE?');
  assert.equal(ready, false);
  assert.match(text, /NO   1  no placeholder is left in brand\.json\n         - still to fill in: name, short_name, studio, domain/);
  assert.match(text, /NOT READY: \d+ of \d+ are NO$/);
});

test('each missing thing is a NO with its reason', () => {
  const one = (raw, o, title, why) => {
    const found = no(ask(raw, o));
    assert.equal(found.length, 1, found.join('\n'));
    assert.match(found[0], title);
    assert.match(found[0], why);
  };
  const contact = (c) => ({ ...done(), contact: { ...done().contact, ...c } });
  one({ ...done(), studio: 'STUDIO' }, {}, /no placeholder/, /studio/);
  one(contact({ complaints_officer: 'Support Team' }), {}, /contact/, /first name and family name/);
  one(contact({ complaints_officer: 'Asha' }), {}, /contact/, /first name and family name/);
  one(contact({ complaints_officer: 'OFFICER' }), {}, /contact/, /site\/private\.json/);
  one(contact({ mail: 'support@another.example' }), {}, /pages can be made/, /what stands before the "@"/);
  one({ ...done(), launch: { day: '2026-12-27', hour: null } }, {}, /contact/, /hour of the launch/);
  one({ ...done(), launch: { day: '', hour: 18 } }, {}, /contact/, /day of the launch/);
  one({ ...done(), handles: { telegram: '' } }, {}, /contact/, /no Telegram handle/);
  one(done(), { legal: (n) => FINAL(n).replace('final 2026-12-26', 'draft') }, /Privacy and Terms/, /is a draft.*owner's yes/);
  one(done(), { legal: (n) => `${FINAL(n)} TODO` }, /Privacy and Terms/, /not finished/);
  one(done(), { legal: (n) => FINAL(n).replace('This is the text', 'This is a short note about this website. The full text') }, /Privacy and Terms/, /still the short note from before the launch/);
  one(done(), { list: list.map(ours) }, /real pictures/, /still our own drawings: hero-phone\.webp/);
  one(done(), { list: list.map((p) => ({ ...p, max_kb: p.file === 'shot-1.webp' ? 5 : p.max_kb })) }, /real pictures/, /shot-1\.webp weighs/);
  one(done(), { list: list.map((p) => ({ ...p, leave_out: p.file === 'hero-phone.webp' || undefined })) }, /pages can be made/, /no file hero-phone\.webp/);
  one(done(), { list: list.map((p) => ({ ...p, leave_out: /^shot-[123]/.test(p.file) || undefined })) }, /real pictures/, /fewer than three/);
  one({ ...done(), app: { ...done().app, rights: [...done().app.rights, 'CAMERA'] } }, {}, /every right/, /CAMERA/);
  one({ ...done(), studio: 'Prize Pool Games' }, {}, /money list/, /says "Prize"/);
  one({ ...done(), studio: 'Best Ever Works' }, {}, /cannot prove/, /says "Best"/);
  // left out on purpose is fine
  assert.deepEqual(no(ask(done(), { list: list.map((p) => (p.file.startsWith('trailer') ? { ...ours(p), leave_out: p.file === 'trailer.mp4' || undefined } : p)) })), []);
});

test('who sells: nothing to fill in while nothing is sold, and then a name, a place and a telephone number', () => {
  const SELLER = { name: 'Asha Example', address: '12 Shop Street, Example Town, Example State 100001', phone: '+91 00000 00000', hours: '10 AM to 6 PM' };
  const sold = (o) => ({ ...done(), contact: { ...done().contact, seller: { ...SELLER, ...o } } });
  assert.deepEqual(no(ask(sold({}))), [], 'a word of the money list in an address is no offer');
  const asked = ask(done()).find((c) => /contact/.test(c.title));
  assert.deepEqual(asked.faults, []);
  assert.match(asked.look.join(), /no seller stands on \/support: right while nothing is sold in the game/);
  for (const [o, why] of [[{ name: ' ' }, /name/], [{ name: 'Support Team' }, /name/], [{ address: 'Example Town' }, /address.*PIN code/], [{ phone: '12345' }, /telephone/], [{ hours: '' }, /hours/]]) {
    const found = no(ask(sold(o)));
    assert.equal(found.length, 1, found.join('\n'));
    assert.match(found[0], /^contact.*seller: /);
    assert.match(found[0], why);
  }
});

test('a word to whoever goes live: whether the help names SUPPORT in the game', () => {
  const look = (in_game) => ask({ ...done(), contact: { ...done().contact, in_game } }).find((c) => /contact/.test(c.title));
  assert.match(look(false).look.join('\n'), /the help does not name SUPPORT in the game: right as long as the game or the server does not have it/);
  assert.match(look(true).look.join('\n'), /the help names SUPPORT in the game: is it on, on the server too\?/);
  assert.deepEqual([...look(false).faults, ...look(true).faults], []);
});

test('the facts on the site must be the facts of the file', () => {
  const f = factsOf(APK);
  for (const [k, v, why] of [['version', '1.0.1', /version: brand\.json says 1\.0\.1, the file says 1\.0\.0/], ['bytes', 5, /size/], ['min_sdk', 26, /oldest Android/], ['sha256', 'f'.repeat(64), /SHA-256/], ['certificate_sha256', 'e'.repeat(64), /certificate/], ['package', 'a.b', /package/], ['rights', ['INTERNET'], /rights/], ['about_mb', 150, /about 150 MB/]]) {
    const raw = done();
    raw.app = { ...raw.app, [k]: v };
    assert.match(no(fileChecks(raw, f)).join(), why, k);
  }
  assert.match(no(fileChecks({ ...done(), name: 'Zumbrota', short_name: 'Zumbrota' }, f)).join(), /under its icon the app is called "Kelpvarn"/);
  assert.match(no(fileChecks(done(), factsOf(makeApk({ certificate: 'debug' })))).join(), /debug key/);
});

test('words: what a page says, the money list with its one exception, and claims', () => {
  assert.equal(said('<title>T</title><meta name="description" content="D &amp; d"><img alt="A"><p>one <b>two</b></p><script type="application/ld+json">{"price":0}</script><!-- c -->').replace(/\s+/g, ' ').trim(), 'T one two D & d A');
  assert.equal(moneyWord(said('<p>The game never asks for your OTP, UPI PIN, SMS, contacts.</p>')), '');
  assert.equal(moneyWord(said('<p>Send your UPI PIN</p>')), 'UPI');
  for (const t of ['for 10 years', 'millions of', 'the first game', 'best gun game', '50,000 players', '1M+ downloads', 'number one', '#1 in', 'top rated', '100% safe', 'trusted by']) assert.notEqual(claim(t), '', t);
  for (const t of ['4 vs 4', 'two players aim', 'about 90 MB', 'Android 7.1 or newer', 'at the top of the page', 'within 24 hours']) assert.equal(claim(t), '', t);
});

test('our pages elsewhere: a name that is still a placeholder is not asked for, because that page is somebody else\'s', async () => {
  const seen = [];
  const answer = async (url) => { seen.push(url); return { status: 200, text: async () => 'tgme_page_title' }; };
  const [r] = await placeChecks({ ...done(), handles: { telegram: 'TELEGRAM', youtube: 'kelpvarn_yt', instagram: 'INSTAGRAM', whatsapp: '' } }, answer);
  assert.deepEqual(seen, ['https://www.youtube.com/@kelpvarn_yt']);
  assert.deepEqual(r.faults, ['Telegram: our name there is not filled in yet', 'Instagram: our name there is not filled in yet']);
});

test('our pages elsewhere: a name that nobody has is found', async () => {
  const answer = (status, text = 'tgme_page_title') => ({ status, text: async () => text });
  const web = (o) => async (url) => { for (const [k, v] of Object.entries(o)) if (url.includes(k)) return v; return answer(200); };
  const [fine] = await placeChecks(done(), web({}));
  assert.deepEqual(fine.faults, []);
  assert.deepEqual(fine.look, ['https://www.instagram.com/kelpvarn_ig (200): please open it once yourself']);
  const [gone] = await placeChecks(done(), web({ 't.me': answer(200, 'If you have Telegram'), youtube: answer(404) }));
  assert.deepEqual(gone.faults, ['https://t.me/kelpvarn_tg: nobody has this name on Telegram', 'https://www.youtube.com/@kelpvarn_yt answers 404']);
  const [dead] = await placeChecks(done(), async () => { throw new TypeError('fetch failed'); });
  assert.equal(dead.faults.length, 4);
});

// The Worker behind the domain, with Cloudflare's static files in front, as ready.mjs --after asks it.
// apk: the file in the store; spoil: what is wrong with the store; change: ... with an answer.
async function world(raw, { apk = APK, spoil = () => {}, change = (r) => r } = {}) {
  const env = await envWith(apk);
  spoil(env.KV.map, `s:${sha(apk).slice(0, 12)}`);
  const { files } = siteFiles(raw, { list });
  env.ASSETS = new Assets(Object.fromEntries([...files].filter(([a]) => a.endsWith('.html')).map(([a, c]) => [a === '/index.html' ? '/' : a.slice(0, -5), c])));
  for (const [a, c] of files) if (!a.endsWith('.html')) env.ASSETS.pages[a] = c;
  const ask = client(raw, env);
  const web = async (url, o = {}) => {
    const u = new URL(url);
    assert.equal(u.host, 'kelpvarn.example');
    const r = await ask(u.pathname + u.search, o.headers || {}, o.method || 'GET');
    const own = /^\/(?:get|dl)/.test(u.pathname) ? {} : PAGE_HEADERS;
    return change({ status: r.status, headers: new Headers({ ...Object.fromEntries(r.headers), ...own }), text: async () => r.text, arrayBuffer: async () => r.body.buffer.slice(r.body.byteOffset, r.body.byteOffset + r.body.length) }, u);
  };
  return { env, checks: await siteChecks(raw, web) };
}

test('after the deploy: the real site is asked page by page, and nothing of it is counted', async () => {
  const { env, checks } = await world(done());
  assert.deepEqual(no(checks), []);
  assert.deepEqual(checks.map((c) => c.title), ['every page of the real site answers', 'with our strict headers', 'the file is handed over whole and in pieces']);
  assert.equal(env.DB.db.prepare('SELECT COUNT(*) AS n FROM site_days').get().n, 0, 'the check is no visitor');

  assert.deepEqual(no((await world({ ...done(), state: 'soon' })).checks), []);
  const other = await world(done(), { change: (r, u) => (u.pathname === '/' ? { ...r, text: async () => '<html>parked</html>' } : r) });
  assert.match(no(other.checks).join(), /is not the page we made.*DOWNLOAD is not there/);
  const script = await world(done(), { change: (r, u) => (u.pathname === '/support' ? { ...r, text: async () => `${await r.text()}<script src="/cdn-cgi/scripts/x/email-decode.min.js"></script>` } : r) });
  assert.match(no(script.checks).join(), /\/support: Cloudflare has put a script into it/);
  const bare = await world(done(), { change: (r) => { r.headers.delete('content-security-policy'); return r; } });
  assert.match(no(bare.checks).join(), /content-security-policy is missing/);
  const none = await siteChecks(done(), async () => { throw Object.assign(new TypeError('fetch failed'), { cause: { code: 'ENOTFOUND' } }); });
  assert.match(no(none).join(), /answers no answer \(ENOTFOUND\)/);
});

test('after the deploy: DOWNLOAD itself is asked, and a piece of every part of the file', async () => {
  const big = makeApk({ library: Buffer.alloc(PART_BYTES + 5000, 7) }); // (twice in the file: three parts)
  const raw = withFacts(finished(), factsOf(big), '2026-12-26');
  const found = async (spoil) => {
    const { env, checks } = await world(raw, { apk: big, spoil });
    assert.equal(env.DB.db.prepare('SELECT COUNT(*) AS n FROM site_days').get().n, 0, 'nothing of it is counted, not even the end of the file');
    return no(checks);
  };
  assert.deepEqual(await found(() => {}), []);
  const log = console.error;
  console.error = () => {};
  try {
    for (const i of [1, 2]) {
      const faults = await found((store, id) => store.delete(`${id}:00${i}`));
      assert.equal(faults.length, 1);
      assert.match(faults[0], new RegExp(`handed over whole.*: part ${i + 1} of 3 does not come: .*load_apk\\.mjs`));
    }
    assert.match((await found((store) => store.clear())).join(), /DOWNLOAD says "not ready".*load_apk\.mjs.* part 1 of 3 does not come/);
  } finally {
    console.error = log;
  }
  const { checks } = await world({ ...done(), state: 'soon' }, { change: (r, u) => { if (u.pathname === '/get') r.headers.set('location', '/dl/Kelpvarn-1.0.0.apk?s=direct'); return r; } });
  assert.match(no(checks).join(), /nobody gets the file yet: DOWNLOAD leads to \/dl\//);
});

test('the name of the game is not a claim, whatever it is; a claim beside it still is', () => {
  const claims = (name) => ask(finished({ name, short_name: name })).find((c) => /cannot prove/.test(c.title)).faults;
  for (const name of ['Zo 9', 'First Zo', 'Zo-100', 'Zo Year']) assert.deepEqual(claims(name), [], name);
  assert.equal(claim('Zo 9 has 9 players'), '9 players');
});
