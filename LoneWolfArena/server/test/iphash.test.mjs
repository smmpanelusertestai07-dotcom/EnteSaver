// THE IP AS A KEYED HASH (src/iphash.js; SERVER.txt hello and RESTORE; README PRIVACY): what ip_days
// keeps of an IP is HMAC-SHA256 under the Worker secret IP_KEY, a counter per use and IST day, and
// nothing that trying every IP could undo; without the key the calls that count per IP fail closed.
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { createHash, createHmac, randomBytes } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { after, before, describe, test } from 'node:test';
import { DAY, RESTORE_FINDS_PER_IP } from '../src/config.js';
import { IP_USES, ipDayHash, netOf } from '../src/iphash.js';
import { istDay } from '../src/util.js';
import { IP_KEY, MIN, Player, T0, audit, clock, get, hello, ipDayOf, makeEnv, makeKeys, post, q, q1, send, sweep } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(8);
});
after(() => clock.restore());

const IP = '203.0.113.77';
// T0 (11:30 IST on 17 Dec 2026) and the first and last moments of its IST day (UTC+5:30)
const DATE = '2026-12-17';
const FIRST = Date.UTC(2026, 11, 16, 18, 30);
const LAST = Date.UTC(2026, 11, 17, 18, 30) - 1;
const hmac = (key, text) => createHmac('sha256', Buffer.from(key, 'base64')).update(text).digest('hex');
const sha256 = (text) => createHash('sha256').update(text).digest('hex');
// what wa-api stored before, with the salts that are in the public repository
const OLD = { accounts: 'wolf-arena/ip-day/v1', restore: 'wolf-arena/restore-find/v1' };
const oldHash = (use, ip, date) => sha256(`${ip}|${date}|${OLD[use]}`);
const newKey = () => randomBytes(32).toString('base64');
const README = readFileSync(new URL('../README.txt', import.meta.url), 'utf8');

describe('the hash', () => {
  test('the same IP, counter and IST day give the same h, from the first to the last moment of that day, in every isolate', async () => {
    const env = { IP_KEY };
    const h = await ipDayHash(env, 'accounts', IP, T0);
    assert.match(h, /^[0-9a-f]{64}$/);
    assert.equal(h, hmac(IP_KEY, `wolf-arena/ip-day/v2|accounts|${DATE}|${IP}`), 'HMAC-SHA256 under the key\'s 32 bytes');
    assert.equal(h, ipDayOf('accounts', IP, T0));
    for (const ms of [FIRST, T0 - 5 * 60 * MIN, T0 + 6 * 60 * MIN, LAST]) assert.equal(await ipDayHash(env, 'accounts', IP, ms), h, new Date(ms).toISOString());
    // another isolate (a second copy of the module: nothing cached) with the same secret counts the same IP as one
    const other = await import('../src/iphash.js?another-isolate');
    assert.equal(await other.ipDayHash({ IP_KEY }, 'accounts', IP, T0), h);
    assert.deepEqual(IP_USES, ['accounts', 'restore']);
  });

  test('another IST day, another counter, another key or another IP give another h', async () => {
    const env = { IP_KEY };
    const h = await ipDayHash(env, 'accounts', IP, T0);
    const others = {
      'the next IST day (its first moment)': await ipDayHash(env, 'accounts', IP, LAST + 1),
      'the IST day before (its last moment)': await ipDayHash(env, 'accounts', IP, FIRST - 1),
      'two days later': await ipDayHash(env, 'accounts', IP, T0 + 2 * DAY),
      'the restore counter': await ipDayHash(env, 'restore', IP, T0),
      'another key': await ipDayHash({ IP_KEY: newKey() }, 'accounts', IP, T0),
      'another IP': await ipDayHash(env, 'accounts', '203.0.113.78', T0),
    };
    for (const [why, x] of Object.entries(others)) assert.notEqual(x, h, why);
    assert.equal(new Set(Object.values(others)).size, Object.keys(others).length, 'all unrelated to each other too');
    assert.equal(others['the restore counter'], hmac(IP_KEY, `wolf-arena/ip-day/v2|restore|${DATE}|${IP}`));
    assert.equal(others['the next IST day (its first moment)'], hmac(IP_KEY, `wolf-arena/ip-day/v2|accounts|2026-12-18|${IP}`));
    // back on the first key: the same h again (the key cached per isolate follows IP_KEY)
    assert.equal(await ipDayHash(env, 'accounts', IP, T0), h);
  });

  test('the key in either base64 alphabet, padded or not, with whitespace around it: the same 32 bytes, the same h', async () => {
    // this run's random key, and a fixed one that always has both characters the two alphabets
    // spell differently ("+" and "/"; "-" and "_" in base64url): about 1 random key in 4 has neither
    const both = Buffer.concat([Buffer.alloc(16, 0xfb), Buffer.alloc(16, 0xff)]).toString('base64');
    const bothUrl = Buffer.from(both, 'base64').toString('base64url');
    assert.ok(both.includes('+') && both.includes('/') && bothUrl.includes('-') && bothUrl.includes('_'), `${both} ${bothUrl}`);
    for (const key of [IP_KEY, both]) {
      const h = await ipDayHash({ IP_KEY: key }, 'restore', IP, T0);
      assert.equal(h, hmac(key, `wolf-arena/ip-day/v2|restore|${DATE}|${IP}`), key);
      const url = Buffer.from(key, 'base64').toString('base64url');
      for (const k of [key.replace(/=$/, ''), url, `${url}=`, `  ${key}\n`, `\t${url}= `]) assert.equal(await ipDayHash({ IP_KEY: k }, 'restore', IP, T0), h, k);
    }
  });

  test('the key is imported once per isolate, not on every call: again only when IP_KEY changes, and not at all without one', async (t) => {
    const importKey = t.mock.method(globalThis.crypto.subtle, 'importKey');
    const fresh = await import('../src/iphash.js?import-count'); // an isolate of its own: no key imported yet
    const env = { IP_KEY };
    const calls = async (n) => {
      for (let i = 0; i < n; i++) {
        const use = IP_USES[i % 2];
        const ip = `203.0.113.${i}`;
        assert.equal(await fresh.ipDayHash(env, use, ip, T0), hmac(env.IP_KEY, `wolf-arena/ip-day/v2|${use}|${DATE}|${ip}`));
      }
    };
    await calls(50);
    assert.equal(importKey.mock.callCount(), 1, '50 calls, one import');
    env.IP_KEY = newKey(); // a new value of the secret: imported once more, then kept
    await calls(50);
    assert.equal(importKey.mock.callCount(), 2, 'a new IP_KEY, one more import');
    delete env.IP_KEY; // no key: nothing to import, and that answer is kept too
    for (let i = 0; i < 50; i++) await assert.rejects(fresh.ipDayHash(env, IP_USES[i % 2], IP, T0), /^Error: IP_KEY is not set: /);
    assert.equal(importKey.mock.callCount(), 2, 'no IP_KEY, no import');
  });

  test('no IP in what is kept: 64 hex digits, never the IP, and trying every IP without the key finds nothing', async () => {
    const env = { IP_KEY };
    for (const ip of [IP, '2001:db8:85a3::8a2e:370:7334', 'none']) {
      for (const use of IP_USES) {
        const h = await ipDayHash(env, use, ip, T0);
        assert.match(h, /^[0-9a-f]{64}$/);
        for (const part of [ip, Buffer.from(ip).toString('hex'), DATE, IP_KEY]) assert.ok(!h.includes(part), `${use} ${ip}: no ${part}`);
        assert.notEqual(h, oldHash(use, ip, DATE), `${use} ${ip}: not the old public hash`);
      }
    }
    // every public way to make a counter's h from an IP, tried on each address of 203.0.113.0/24 (the hash
    // from before IP_KEY shows that the search itself works)
    const stored = { old: oldHash('accounts', IP, DATE), now: await ipDayHash(env, 'accounts', IP, T0) };
    const label = `wolf-arena/ip-day/v2|accounts|${DATE}|`;
    const guesses = (ip) => [
      oldHash('accounts', ip, DATE),
      sha256(label + ip),
      hmac('', label + ip),
      createHmac('sha256', 'wolf-arena/ip-day/v2').update(`accounts|${DATE}|${ip}`).digest('hex'),
      createHmac('sha256', OLD.accounts).update(`${ip}|${DATE}`).digest('hex'),
    ];
    const found = (h) => Array.from({ length: 256 }, (_, i) => `203.0.113.${i}`).filter((ip) => guesses(ip).includes(h));
    assert.deepEqual(found(stored.old), [IP], 'the search finds the hash made without a key');
    assert.deepEqual(found(stored.now), [], 'the keyed one does not');
  });

  test('no usable IP_KEY: it throws and says which, never with the IP; an unknown counter throws too', async () => {
    const bytes = (n) => randomBytes(n).toString('base64');
    const cases = [
      [{}, 'IP_KEY is not set'],
      [{ IP_KEY: '' }, 'IP_KEY is not set'],
      [{ IP_KEY: ' \n' }, 'IP_KEY is not set'],
      [{ IP_KEY: 'wolf-arena/ip-day/v1' }, 'IP_KEY is not 32 bytes in base64'],
      [{ IP_KEY: bytes(31) }, 'IP_KEY is not 32 bytes in base64'],
      [{ IP_KEY: bytes(33) }, 'IP_KEY is not 32 bytes in base64'],
      [{ IP_KEY: bytes(64) }, 'IP_KEY is not 32 bytes in base64'],
      [{ IP_KEY: randomBytes(32).toString('hex') }, 'IP_KEY is not 32 bytes in base64'],
      [{ IP_KEY: `${IP_KEY.slice(0, 20)}!${IP_KEY.slice(21)}` }, 'IP_KEY is not 32 bytes in base64'],
      [{ IP_KEY: 42 }, 'IP_KEY is not 32 bytes in base64'],
      [{ IP_KEY: null }, 'IP_KEY is not set'],
    ];
    for (const [env, why] of cases) {
      for (const use of IP_USES) {
        await assert.rejects(ipDayHash(env, use, IP, T0), (e) => {
          assert.ok(e.message.startsWith(`${why}: new accounts and restore look-ups are refused`), e.message);
          assert.ok(!e.message.includes(IP), e.message);
          return true;
        }, JSON.stringify(env));
      }
    }
    await assert.rejects(ipDayHash({ IP_KEY }, 'login', IP, T0), /no such counter "login"/);
  });

  test('the key is a secret: never a variable in wrangler.toml; the README\'s commands make keys the server takes', async () => {
    const toml = readFileSync(new URL('../wrangler.toml', import.meta.url), 'utf8');
    assert.doesNotMatch(toml, /^\s*IP_KEY\s*=/m);
    // DEPLOY step 3 pipes a new key of 32 bytes straight into the secret (never on the screen);
    // RUN LOCALLY appends one to .dev.vars on a line of its own
    const deploy = /^ {7}node -e "(process\.stdout\.write\(require\('crypto'\)\.randomBytes\(32\)\.toString\('base64'\)\))" \| npx wrangler secret put IP_KEY$/m.exec(README)?.[1];
    const local = /^ {2}node -e "(console\.log\('\\nIP_KEY=' \+ require\('crypto'\)\.randomBytes\(32\)\.toString\('base64'\)\))" >> \.dev\.vars$/m.exec(README)?.[1];
    assert.ok(deploy && local, 'README has both commands');
    const run = (js) => execFileSync(process.execPath, ['-e', js], { encoding: 'utf8' });
    const piped = [run(deploy), run(deploy)];
    for (const k of piped) assert.match(k, /^[A-Za-z0-9+/]{43}=$/, 'only the key, nothing else on the pipe');
    // appended to a .dev.vars whose last line has no new line, and to one that has
    const added = run(local);
    const lines = (vars) => vars.split('\n').filter((line) => line.trim());
    for (const vars of ['FOO=bar', 'FOO=bar\n']) assert.deepEqual(lines(vars + added), ['FOO=bar', added.trim()], JSON.stringify(vars));
    const keys = [...piped, added.trim().replace(/^IP_KEY=/, '')];
    assert.equal(new Set(keys).size, 3);
    for (const k of keys) {
      assert.match(k, /^[A-Za-z0-9+/]{43}=$/);
      assert.equal(await ipDayHash({ IP_KEY: k }, 'accounts', IP, T0), hmac(k, `wolf-arena/ip-day/v2|accounts|${DATE}|${IP}`));
    }
  });
});

// restore find as a fresh install calls it: unsigned, from an IP
const find = (env, dev, ip) =>
  send(env, new Request('http://wa.test/v1/restore/find', { method: 'POST', headers: { 'content-type': 'application/json', 'cf-connecting-ip': ip }, body: JSON.stringify({ dev }) }));
const DEV = 'c3'.repeat(32);

// the lines console.error gets while fn runs
async function logged(fn) {
  const lines = [];
  const real = console.error;
  console.error = (...a) => lines.push(a.map(String).join(' '));
  try {
    await fn();
  } finally {
    console.error = real;
  }
  return lines;
}

describe('one network, one count (netOf)', () => {
  test('netOf: IPv4 unchanged', async () => {
    for (const ip of ['203.0.113.7', '100.64.12.34', '0.0.0.0', '255.255.255.255']) assert.equal(netOf(ip), ip);
    assert.equal(await ipDayHash({ IP_KEY }, 'accounts', IP, T0), hmac(IP_KEY, `wolf-arena/ip-day/v2|accounts|${DATE}|${IP}`), 'the same h as before');
  });

  test('IPv6 cut to its /64 (short and long forms give one key)', async () => {
    const key = '2001:db8:1:2::/64';
    for (const ip of [
      '2001:db8:1:2:3:4:5:6',
      '2001:0db8:0001:0002:0003:0004:0005:0006',
      '2001:db8:1:2::',
      '2001:db8:1:2::9',
      '2001:db8:1:2:ffff::1',
      '2001:db8:1:2:0:0:0:1',
      '2001:db8:1:2:3:4:5::',
      ' 2001:db8:1:2::9 ',
    ]) {
      assert.equal(netOf(ip), key, ip);
    }
    assert.equal(netOf('2001:db8::1'), '2001:db8:0:0::/64');
    assert.equal(netOf('::1'), '0:0:0:0::/64');
    for (const other of ['2001:db8:1:3::1', '2001:db8:2:2::1', '2001:db9:1:2::1']) assert.notEqual(netOf(other), key, other);
    const h = (ip) => ipDayHash({ IP_KEY }, 'accounts', ip, T0);
    assert.equal(await h('2001:db8:1:2:3:4:5:6'), await h('2001:0db8:1:2::abcd'));
    assert.equal(await h('2001:db8:1:2:3:4:5:6'), ipDayOf('accounts', key, T0));
    assert.notEqual(await h('2001:db8:1:2::1'), await h('2001:db8:1:3::1'));
  });

  test('upper and lower case give one key', () => {
    assert.equal(netOf('2001:DB8:ABCD:12::1'), '2001:db8:abcd:12::/64');
    assert.equal(netOf('2001:Db8:aBcD:0012:FFFF::'), netOf('2001:db8:abcd:12::1'));
  });

  test('a zone id is ignored', () => {
    assert.equal(netOf('fe80::1%eth0'), 'fe80:0:0:0::/64');
    assert.equal(netOf('fe80::1%25'), netOf('fe80::2'));
    assert.equal(netOf('2001:db8:1:2::1%wlan0'), '2001:db8:1:2::/64');
  });

  test('an IPv4-mapped IPv6 counts as its IPv4', async () => {
    for (const ip of ['::ffff:203.0.113.77', '::FFFF:203.0.113.77', '::ffff:cb00:714d', '0:0:0:0:0:ffff:203.0.113.77', '0000:0000:0000:0000:0000:ffff:cb00:714d']) {
      assert.equal(netOf(ip), IP, ip);
    }
    assert.equal(await ipDayHash({ IP_KEY }, 'restore', '::ffff:203.0.113.77', T0), await ipDayHash({ IP_KEY }, 'restore', IP, T0));
  });

  test('an address that does not parse is kept as it is', () => {
    for (const ip of ['none', '', '1::2::3', '1:2:3', ':1:2:3:4:5:6:7', '2001:db8:1:2:3:4:5:6:7', '2001:db8::1.2.3', '1.2.3.4:80', 'x:y', '::ffff:300.1.1.1', 'gggg::1']) {
      assert.equal(netOf(ip), ip, JSON.stringify(ip));
    }
  });
});

describe('the Worker', () => {
  test('without IP_KEY the calls that count per IP fail closed: a new account and restore find get 500 "server", write nothing and log why (no IP); the rest works', async () => {
    clock.set(T0);
    const env = makeEnv();
    const a = new Player('KEPT', { ip: '198.51.100.20' });
    assert.equal((await hello(env, a)).status, 200);
    assert.equal((await post(env, a, '/v1/restore/save', { dev: DEV, blob: 'QUJDRA==' })).status, 200);
    const rows = q(env, 'SELECT * FROM ip_days ORDER BY h');
    const fresh = new Player('NEW', { ip: IP });

    for (const [value, why] of [[undefined, 'IP_KEY is not set'], ['not-a-key', 'IP_KEY is not 32 bytes in base64']]) {
      env.IP_KEY = value;
      clock.add(MIN);
      const lines = await logged(async () => {
        const r = await hello(env, fresh);
        assert.deepEqual([r.status, r.body.err], [500, 'server'], 'no account without the key');
        const f = await find(env, DEV, IP);
        assert.deepEqual([f.status, f.body.err], [500, 'server'], 'no look-up without the key: the blob is not read');
        // everything else as ever: an account that exists says hello, reads its wallet, saves its copy
        assert.equal((await hello(env, a)).status, 200);
        assert.equal((await get(env, a, '/v1/me')).status, 200);
        assert.equal((await post(env, a, '/v1/restore/save', { dev: DEV, blob: 'QUJDRA==' })).status, 200);
      });
      assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM accounts WHERE id = ?', fresh.id).n, 0);
      assert.deepEqual(q(env, 'SELECT * FROM ip_days ORDER BY h'), rows, 'no counter written');
      assert.equal(lines.length, 2, lines.join('\n'));
      for (const line of lines) {
        assert.ok(line.startsWith(`wa-api: internal error: ${why}: new accounts and restore look-ups are refused`), line);
        for (const secret of [IP, a.ip, DEV, fresh.id]) assert.ok(!line.includes(secret), line);
      }
    }

    // the secret set: both work again
    env.IP_KEY = IP_KEY;
    clock.add(MIN);
    const r = await hello(env, fresh);
    assert.deepEqual([r.status, r.body.fresh], [200, true]);
    const f = await find(env, DEV, IP);
    assert.deepEqual([f.status, f.body.blob], [200, 'QUJDRA==']);
    assert.deepEqual(q1(env, 'SELECT n FROM ip_days WHERE h = ?', ipDayOf('accounts', IP, T0)), { n: 1 });
    assert.deepEqual(q1(env, 'SELECT n FROM ip_days WHERE h = ?', ipDayOf('restore', IP, T0)), { n: 1 });
    audit(env);
  });

  test('the rows of the old hash count for nothing (the day of the deploy starts afresh) and go with the cron as before; a new key starts afresh too', async () => {
    clock.set(T0);
    const env = makeEnv();
    // the old wa-api counted this IP to its limit today, for both counters
    const old = [oldHash('accounts', IP, DATE), oldHash('restore', IP, DATE)];
    for (const h of old) q(env, "INSERT INTO ip_days (h, day, n, op) VALUES (?, ?, 20, 'old')", h, istDay(T0));
    assert.equal((await hello(env, new Player('AFTER', { ip: IP }))).status, 200);
    assert.equal((await find(env, DEV, IP)).status, 404);
    assert.deepEqual(q(env, "SELECT h, n FROM ip_days WHERE op = 'old' ORDER BY h"), old.sort().map((h) => ({ h, n: 20 })), 'left as they were');
    // the counters go on under the key: RESTORE_FINDS_PER_IP look-ups today, then 429
    assert.deepEqual(q1(env, 'SELECT n FROM ip_days WHERE h = ?', ipDayOf('restore', IP, T0)), { n: 1 });
    q(env, 'UPDATE ip_days SET n = ? WHERE h = ?', RESTORE_FINDS_PER_IP - 1, ipDayOf('restore', IP, T0));
    assert.equal((await find(env, DEV, IP)).status, 404);
    assert.equal((await find(env, DEV, IP)).status, 429);
    assert.deepEqual(q1(env, 'SELECT n FROM ip_days WHERE h = ?', ipDayOf('restore', IP, T0)), { n: RESTORE_FINDS_PER_IP });
    // a new IP_KEY (a key that leaked): the same IP is counted afresh
    env.IP_KEY = newKey();
    assert.equal((await find(env, DEV, IP)).status, 404);
    // two days on, the cron deletes every row of that day: the old ones, and those of both keys
    clock.add(2 * DAY);
    await sweep(env);
    assert.deepEqual(q(env, 'SELECT * FROM ip_days'), []);
    clock.set(T0);
  });

  test("README DEPLOY's optional DELETE drops the old rows at once: it only starts the day's counts afresh once more", async () => {
    clock.set(T0);
    const env = makeEnv();
    const del = /--command "(DELETE FROM ip_days)"/.exec(README)?.[1];
    assert.ok(del, 'README DEPLOY step 3 has it');
    q(env, "INSERT INTO ip_days (h, day, n, op) VALUES (?, ?, 20, 'old')", oldHash('restore', IP, DATE), istDay(T0));
    assert.equal((await find(env, DEV, IP)).status, 404);
    q(env, 'UPDATE ip_days SET n = ? WHERE h = ?', RESTORE_FINDS_PER_IP, ipDayOf('restore', IP, T0));
    assert.equal((await find(env, DEV, IP)).status, 429);
    env.DB.db.exec(del);
    assert.deepEqual(q(env, 'SELECT * FROM ip_days'), []);
    assert.equal((await find(env, DEV, IP)).status, 404);
    assert.deepEqual(q(env, 'SELECT h, n FROM ip_days'), [{ h: ipDayOf('restore', IP, T0), n: 1 }]);
  });
});
