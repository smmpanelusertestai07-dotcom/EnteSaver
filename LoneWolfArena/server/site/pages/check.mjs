// Check your file (/check): the numbers of the game's file, taken from the file itself
// (tools/apk.mjs writes them into brand.json, tools/ready.mjs compares them again), how to compare
// them, and every right the game has on a phone with the reason for it.
import { crest, esc, page } from './layout.mjs';

// Android's name of a right -> what it is for, as the app uses it today. A right that is not in
// this list cannot go live (tools/ready.mjs): the page must be able to say why it is there.
export const RIGHTS = {
  INTERNET: ['Internet', 'to sign in, find opponents and play online'],
  ACCESS_NETWORK_STATE: ['Network state', 'to see whether you are online'],
  ACCESS_WIFI_STATE: ['Wi-Fi state', 'for games between two phones on the same Wi-Fi, which are not open yet'],
  CHANGE_WIFI_MULTICAST_STATE: ['Wi-Fi multicast', 'for the same games: so that one phone can find the other'],
  RECORD_AUDIO: ['Microphone', 'for voice chat; Android asks you when you turn it on'],
  VIBRATE: ['Vibration', 'to let you feel a hit'],
};

const pairs = (hex) => hex.toUpperCase().match(/.{2}/g).join(':');
// a command as it is typed: a line never breaks inside a word of it ("-hashfile")
const command = (t) => `<code>${esc(t).split(' ').map((w) => `<span>${w}</span>`).join(' ')}</code>`;
const SHA = '<span class="nb">SHA-256</span>';

export function check(s) {
  const a = s.app;
  const known = s.state === 'live' && s.build;
  const numbers = known
    ? `<dl class="numbers">
<div><dt>Version</dt><dd>${esc(a.version)}</dd></div>
<div><dt>Size</dt><dd>${esc(a.bytes.toLocaleString('en-IN'))} bytes</dd></div>
<div><dt>Android</dt><dd>${esc(a.android)} or newer</dd></div>
<div><dt>Name of the app inside Android</dt><dd class="code">${esc(a.package)}</dd></div>
<div><dt>SHA-256 of the file</dt><dd class="code sha">${esc(a.sha256)}</dd></div>
<div><dt>SHA-256 of our signature</dt><dd class="code key">${esc(pairs(a.certificate_sha256))}</dd></div>
</dl>`
    : `<p>The numbers of the file stand here as soon as the download is open${s.state === 'soon' && s.launch.text ? `: ${esc(s.launch.text)}` : ''}.</p>`;
  const main = `${crest('Check your file', `Is the file on your phone really ours? These numbers tell you.`)}
<div class="wrap text">
<section aria-labelledby="numbers">
<h2 id="numbers">The numbers of our file</h2>
${numbers}
</section>
<section aria-labelledby="compare">
<h2 id="compare">How to compare</h2>
<p>A single changed letter in the file gives a completely different ${SHA}. If yours is the same as ours, the file is ours and it arrived whole.</p>
<ul class="how">
<li><b>On the phone:</b> some file apps show the ${SHA} or "checksum" of a file in its details.</li>
<li><b>On Windows:</b> ${command(`certutil -hashfile ${a.file} SHA256`)}</li>
<li><b>On a Mac:</b> ${command(`shasum -a 256 ${a.file}`)}</li>
<li><b>On Linux:</b> ${command(`sha256sum ${a.file}`)}</li>
<li><b>Our signature</b> stays the same in every version: ${command(`apksigner verify --print-certs ${a.file}`)}</li>
</ul>
<p>Android compares the signature by itself: a file that somebody else has signed does not install over our game.</p>
</section>
<section aria-labelledby="rights">
<h2 id="rights">What the game may do on your phone</h2>
<dl class="numbers">
${a.rights.map((r) => `<div><dt>${esc((RIGHTS[r] || [r])[0])}</dt><dd>${esc((RIGHTS[r] || ['', ''])[1])}</dd></div>`).join('\n')}
</dl>
<p>That is the whole list. It has no right to your SMS, contacts, photos, place or accessibility.</p>
</section>
</div>`;
  return page(s, {
    path: '/check',
    kind: 'plain',
    title: `Check your ${s.name} file: version, SHA-256, signature`,
    description: `The version, size, SHA-256 and signature of the official ${s.name} file, how to compare them, and what the game may do on your phone.`,
    main,
  });
}
