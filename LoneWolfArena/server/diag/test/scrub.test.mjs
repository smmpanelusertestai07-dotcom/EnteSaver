// THE SCRUB (src/scrub.js): the table of cases, each rule and text that must stay as it is. The
// Unity game's DiagReport.Scrub runs the same cases (its tests copy this table).
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { cut, scrub, scrubCode } from '../src/scrub.js';

// [what the phone wrote, what is stored] for log lines and Android's exit description (every rule)
export const SCRUB_CASES = [
  // e-mail, UPI id
  ['mail a.b-c+x@example.com now', 'mail <email> now'],
  ['from first.last@mail.example.co.in.', 'from <email>.'],
  ['paid to ravi.k@mybank ok', 'paid to <upi> ok'],
  ['upi 5551234@wallet', 'upi <upi>'],
  // IP addresses
  ['connect 203.0.113.7:443 failed', 'connect <ip>:443 failed'],
  ['peer 2001:db8::8a2e:370:7334 gone', 'peer <ip> gone'],
  ['peer [fe80::1]:8080', 'peer [<ip>]:8080'],
  ['mapped ::ffff:198.51.100.4 seen', 'mapped <ip> seen'],
  ['full 2001:0db8:0000:0000:0000:ff00:0042:8329.', 'full <ip>.'],
  // a URL's query
  ['GET https://api.example.net/v1/buy?pack=p10&x=1 200', 'GET https://api.example.net/v1/buy?<q> 200'],
  ['POST /v1/t/abc/join?code=7 409', 'POST /v1/t/abc/join?<q> 409'],
  // the phone's own folders
  ['open /data/user/0/com.wolfarena.game/files/x.json', 'open <app>/files/x.json'],
  ['open /data/user/10/com.wolfarena.game', 'open <app>'],
  ['open /data/data/com.wolfarena.game/cache/a', 'open <app>/cache/a'],
  ['save /storage/emulated/0/Download/a.png', 'save <app>/Download/a.png'],
  ['load /data/app/~~Qx3Ab9==/com.wolfarena.game-Zq7Lm2==/lib/arm64/libmain.so', 'load <app>/lib/arm64/libmain.so'],
  // a recovery code
  ['code ABCD-EFGH-JKLM typed', 'code <code> typed'],
  ['code ABCDEFGHJKLM typed', 'code <code> typed'],
  ['code ABCD EFGH JKLM typed', 'code <code> typed'],
  ['code abcd-efgh-jklm typed', 'code <code> typed'],
  // ids: an account id, a room id (q-/c- and 24 hex), a paid room's, an address
  ['account 0123456789abcdef0123456789abcdef left', 'account <id> left'],
  ['room q-0123456789abcdef01234567 full', 'room q-<id> full'],
  ['room t-0123456789abcdef-fedcba9876543210 started', 'room t-<id>-<id> started'],
  ['at 0x7f12a4b6c8d0', 'at 0x<id>'],
  // tokens: a key (43 base64url characters), a room's pass in a socket url, base64
  ['key Zx9_kQ2-Lm8vN4pR7tY1uW3sA5dF6gH0jK2lC4bV6nM end', 'key <tok> end'],
  ['wss://match.example.net/v1/match/q-0123456789abcdef01234567_Ab3dEf7hIj1kLm5nOp9rSt', 'wss://match.example.net/v1/match/q-<id><tok>'],
  ['sig K7x+Qm2/Zp9Lr4Tn8Wv1Ys6Hb3Jc5Gd0Fe== ok', 'sig <tok> ok'],
  // numbers
  ['order 1234567 failed', 'order <n> failed'],
  ['ms 99999 ok', 'ms 99999 ok'],
  // what does not print
  ['a\u0007b\u202Ec\u200Bd', 'a b c d'],
  // text that stays as it is
  ['NullReferenceException: Object reference not set to an instance of an object', 'NullReferenceException: Object reference not set to an instance of an object'],
  ['+12.3s W Arena: round 3 of 5', '+12.3s W Arena: round 3 of 5'],
  ['Android 13, build 1.15.0, 12:30:45', 'Android 13, build 1.15.0, 12:30:45'],
  ['std::vector and Foo::Bar', 'std::vector and Foo::Bar'],
  ['MatchSessionReconnectCoordinator.HandleSocketClosedUnexpectedly', 'MatchSessionReconnectCoordinator.HandleSocketClosedUnexpectedly'],
  ['(at Assets/WolfArena/Scripts/Server/ServerApi.cs:123)', '(at Assets/WolfArena/Scripts/Server/ServerApi.cs:123)'],
  ['what? yes', 'what? yes'],
];

// [a code name, what is stored]: exception types, frames, models and scenes (the path and hex rules)
export const CODE_CASES = [
  ['WolfArena.Online.MatchSessionReconnectCoordinator.HandleSocketClosedUnexpectedly', 'WolfArena.Online.MatchSessionReconnectCoordinator.HandleSocketClosedUnexpectedly'],
  ['WolfArena.Grid.Vector3IntExtensionsForGridMapping.Snap', 'WolfArena.Grid.Vector3IntExtensionsForGridMapping.Snap'],
  ['System.Collections.Generic.Dictionary`2[TKey,TValue].TryInsert', 'System.Collections.Generic.Dictionary`2[TKey,TValue].TryInsert'],
  ['#00 pc 0000000000a1b2c3 /data/app/~~Qx3Ab9==/com.wolfarena.game-Zq7Lm2==/lib/arm64/libil2cpp.so', '#00 pc <id> <app>/lib/arm64/libil2cpp.so'],
  ['Room q-0123456789abcdef01234567 closed', 'Room q-<id> closed'],
  ['2201117TG', '2201117TG'],
  ['SM-A145F', 'SM-A145F'],
  ['Arena\u0000', 'Arena '],
];

test('every rule, in order: log lines and exit descriptions', () => {
  for (const [input, want] of SCRUB_CASES) assert.equal(scrub(input), want, input);
});

test('code names keep their words: only the path and hex rules', () => {
  for (const [input, want] of CODE_CASES) assert.equal(scrubCode(input), want, input);
  // (the token and digit rules would eat them: the full scrub is for words, never for names)
  assert.equal(scrub('Vector3IntExtensionsForGridMapping'), '<tok>');
  assert.equal(scrub('2201117TG'), '<n>TG');
});

test('a scrubbed text scrubbed again stays the same (the phone scrubs first, the server again)', () => {
  for (const [, once] of SCRUB_CASES) assert.equal(scrub(once), once, once);
  for (const [, once] of CODE_CASES) assert.equal(scrubCode(once), once, once);
});

test('cut: at most max characters, never half of one', () => {
  assert.equal(cut('abc', 5), 'abc');
  assert.equal(cut('abcdef', 3), 'abc');
  assert.equal(cut('😀😀😀', 2), '😀😀');
  assert.equal([...cut('a😀b😀c', 4)].length, 4);
});
