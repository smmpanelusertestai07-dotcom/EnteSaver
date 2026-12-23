// Help (/support): what to do when the phone says something the steps on the home page do not know,
// the common questions, and how to reach us. The phone's own messages stand here in its own words.
// Help for more makers' phones is added when it was tried on a real one, not before.
import { stepList } from './home.mjs';
import { crest, esc, mail, nb, page, short } from './layout.mjs';

const hand = (s) => (s.telegram ? `<a href="${esc(s.telegram.url)}" rel="noopener">${esc(short(s.telegram))}</a>` : mail(s));

// [what the phone says or does, what to do]
export const PHONE_SAYS = (s) => [
  ['Chrome says the file is uncommon, or may be harmful to download', `The game is new, so Google has not seen its file often yet. Look at the address bar: if it shows <b>${esc(s.domain)}</b>, keep the file. If it shows anything else, delete it.`],
  ['Android asks if your browser may install apps', 'Allow it for this time. Android 17 gives three answers: Only this time, Always allow, Don\'t allow. Choose <b>Only this time</b>. An older phone opens a page with a switch: turn it on, go back, install the game, and turn it off again afterwards.'],
  ['Play Protect hasn\'t seen this app before', 'That is right for a new game. Choose <b>SCAN</b>. When the scan has found nothing, choose <b>INSTALL</b>.'],
  ['App blocked, or Harmful app', `<b>Stop.</b> Do not install it, wherever the file came from. Send us a picture of the message: ${hand(s)}.`],
  ['Samsung: Auto Blocker stops it', 'Auto Blocker stops every app that comes from a website. Open Settings, Security and privacy, Auto Blocker and switch it off. Install the game. Then switch Auto Blocker on again: it does not touch a game that is already there.'],
  ['Nothing happens when you tap INSTALL', 'Are you on a phone call? Android 16 and newer do not install a new app from a website during a call. End the call and open the file again.'],
  ['DOWNLOAD does nothing inside Instagram or Facebook', 'Those apps open pages in a small browser of their own, which often cannot save files. Tap the three dots, then Open in browser, and tap DOWNLOAD there.'],
  ['The download stopped in the middle', 'Open the list of downloads in your browser and go on with it: it continues where it stopped. If it cannot, tap DOWNLOAD again.'],
  ['App not installed', `Look at two things. The phone needs Android ${esc(s.app.android)} or newer (Settings, About phone), and about ${esc(s.app.free_mb)} MB of free space. If both are fine, delete the file and download it again: it may not have arrived whole. <a href="/check">Check your file</a> shows how to tell.`],
];

export const QUESTIONS = (s) => [
  ['Which phones can play?', `Phones with Android ${esc(s.app.android)} or newer. The download is ${esc(s.app.size)}; keep about ${esc(s.app.free_mb)} MB free. There is no version for iPhone.`],
  ['Is it free?', 'Yes. The download is free, and you can play for free.'],
  ['How do I get a new version?', 'The game tells you: it shows UPDATE and opens this website. Download the new file and install it over the old one, your account stays as it is. The game never installs anything by itself.'],
  ['My friends do not hear me', 'Turn the microphone on in the game: it is off until you do. If the phone refuses, open Settings, Apps, the game, Permissions, Microphone, and allow it while you use the app.'],
  ['May I send the file to a friend?', `Please send the address instead: <b>${esc(s.domain)}</b>. A file that comes through a chat could be anybody's, and nobody can see from the outside what was changed in it.`],
  ['I installed the game again. Is my progress gone?', 'Not on the same phone with Android 8 or newer: your name, your look and your level come back by themselves as soon as you are online. You get a new player ID, so add your friends again. On an older phone they do not come back.'],
  ['I have a new phone, or I played the old test game', `Your account lives on one phone, without a password. What you own in the game comes over with a code; your name and your level start new. On the old phone, or in the old test game: in the lobby, tap the number with the plus beside your name, go down to ACCOUNT and write down the <b>RECOVERY CODE</b>. Show it to nobody. In the new game go to the same place and type it in. Keep the old game until that has worked. No code there? Write to ${mail(s)} with your old player ID.`],
  ['How do I delete my account?', `In the game: Settings, ACCOUNT, DELETE MY DATA. It deletes your profile, friends, chats and settings, on your phone and on our servers, and it asks twice. Some records stay for fair play, such as match results. If you want to know what we still have, or want it gone too, write to ${mail(s)} with your player ID (it stands in your profile).`],
];

const fold = (rows) => `<div class="folds">${rows.map(([q, a]) => `<details><summary>${nb(q)}</summary><div><p>${nb(a)}</p></div></details>`).join('\n')}</div>`;

// THE FORM WITHOUT LOGIN comes here in a later step (server/SITE.txt, NOT BUILT YET): a page of the
// Worker under /support/form, with form-action 'self' in src/headers.js for that page alone.
const LATER_FORM = '';

export function help(s) {
  const main = `${crest('Help', `Installing, common questions, and how to reach ${esc(s.studio)}.`)}
<div class="wrap text">
<section aria-labelledby="installing">
<h2 id="installing">Installing</h2>
${stepList(s)}
<h3>What your phone may say</h3>
${fold(PHONE_SAYS(s))}
</section>
<section aria-labelledby="questions">
<h2 id="questions">Common questions</h2>
${fold(QUESTIONS(s))}
</section>
<section aria-labelledby="contact">
<h2 id="contact">Contact and complaints</h2>
<p>${s.telegram ? `The quickest way is Telegram: ${hand(s)}. ` : ''}By mail: ${mail(s)}. It is one address for everything: problems, questions about your data, deleting your account, the press. You need no account for it. If no answer comes, look into your spam folder.</p>
${LATER_FORM}<h3>Complaints</h3>
<p>Our grievance officer is <b>${esc(s.officer)}</b>: ${mail(s)}. Tell us what happened, when, and the name or player ID of the other person; a picture of the screen helps. Anybody can complain, also without the game.</p>
<ul class="times">
<li><b>24 hours</b> until you know that we have your complaint</li>
<li><b>7 days</b> at most until it is settled</li>
<li><b>36 hours</b> for content that is against the law</li>
<li><b>2 hours</b> for nude pictures of you, or somebody who pretends to be you</li>
</ul>
</section>
</div>`;
  return page(s, {
    path: '/support',
    kind: 'plain',
    title: `Help with installing ${s.name}, questions and contact`,
    description: `What to do when Chrome, Android or Play Protect asks something while you install ${s.name}, common questions, and how to reach us.`,
    main,
  });
}
