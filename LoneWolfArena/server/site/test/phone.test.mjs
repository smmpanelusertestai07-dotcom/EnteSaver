// The words a phone shows between DOWNLOAD and the first match. They were read at their source on
// 23 December 2026: Chrome 159 for Android (android_chrome_strings.grd), Android's own installer
// and settings from 7.1 to 16 (strings.xml), and Google's two pages about the warnings of Play
// Protect. Every new game from a website meets the questions; only a message that something was
// blocked is a reason to stop. A page that mixes the two up either frightens everybody away or
// teaches people to tap a real warning away.
import test from 'node:test';
import assert from 'node:assert/strict';
import { PHONE_SAYS } from '../pages/help.mjs';
import { steps } from '../pages/home.mjs';
import { siteFiles } from '../tools/files.mjs';
import { finished } from './helpers.mjs';
import { pageOf, textOf } from './html.mjs';

const QUESTIONS = [
  'File might be harmful', // Chrome, about an app file that Google does not know yet
  'Download from this site?', // Chrome, about one it knows
  'isn\'t allowed to install unknown apps from this source', // Android 8 and newer
  'set to block installation of apps obtained from unknown sources', // Android 7
  'hasn\'t seen this app before', // Play Protect
  'hasn\'t seen an app from this developer before', // Play Protect
];
const STOPS = ['Harmful app blocked', 'App blocked to protect your device', 'Dangerous download blocked'];

const { site, files } = siteFiles(finished());
const pages = ['/', '/support', '/check', '/open'];
const text = (path) => textOf(pageOf(files, path));
const rows = PHONE_SAYS(site).map((r) => r.map(textOf));

test('the steps name the buttons as the phone does, in the order they come', () => {
  const said = steps(site).map(textOf).join(' ');
  let at = -1;
  for (const word of ['DOWNLOAD', 'File might be harmful', site.domain, 'Open', 'Settings', 'Allow from this source', 'Install', 'Scan app', 'Open the game']) {
    const next = said.indexOf(word, at + 1);
    assert.ok(next > at, `"${word}" is missing, or comes too early`);
    at = next;
  }
});

test('the help explains every question a phone asks, and says stop at every message that it blocked something', () => {
  for (const words of QUESTIONS) {
    const row = rows.find((r) => r.join(' ').includes(words));
    assert.ok(row, `no answer for "${words}"`);
    assert.doesNotMatch(row[1], /^Stop\./, words);
  }
  for (const words of STOPS) assert.match(rows.find((r) => r[0].includes(words))?.[1] || '', /^Stop\. Do not install it/, words);
  for (const button of ['Cancel', 'Settings', 'Allow from this source', 'Unknown sources', 'Only this time', 'Scan app', 'Send this time']) assert.ok(text('/support').includes(button), button);
});

test('the warning box stops people at a real alarm, never at a question that every new game gets', () => {
  const [, stop] = /If your phone says ([^<]*?), stop and send us a picture/.exec(text('/')) || assert.fail('no warning box');
  assert.equal(stop, '"Harmful app blocked" or "App blocked"');
  for (const words of QUESTIONS) for (const alarm of stop.match(/"[^"]+"/g)) assert.ok(!words.toLowerCase().includes(alarm.slice(1, -1).toLowerCase()), `${alarm} is in "${words}"`);
});

test('no page talks anybody past a warning', () => {
  for (const p of pages) assert.doesNotMatch(text(p), /(?:install|download|keep) anyway|ignore (?:the|this) warning|switch(?:ing)? off Play Protect/i, p);
});
