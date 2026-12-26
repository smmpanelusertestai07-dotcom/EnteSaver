// Help (/support): what to do when the phone says something the steps on the home page do not know,
// the common questions, and how to reach us. The phone's messages stand here in its own words
// (test/phone.test.mjs says where they were read).
// Help for more makers' phones is added when it was tried on a real one, not before.
import { stepList } from './home.mjs';
import { crest, esc, mail, nb, page, short } from './layout.mjs';

const hand = (s) => (s.telegram ? `<a href="${esc(s.telegram.url)}" rel="noopener">${esc(short(s.telegram))}</a>` : mail(s));

// [what the phone says or does, what to do]
export const PHONE_SAYS = (s) => [
  ['Chrome asks: "File might be harmful"', `Chrome asks this about every app file that Google does not know yet, and ours is new. Look at the address bar, or at the site in the question: if it is <b>${esc(s.domain)}</b>, go on. If it is anything else, tap <b>Cancel</b>. A file that Google knows gets the question "Download from this site?": the same rule.`],
  ['Your phone "isn\'t allowed to install unknown apps from this source"', 'This is about your browser, not about the game. Tap <b>Settings</b>, turn on <b>Allow from this source</b>, go back and install the game. Then turn it off again. The newest phones give three answers instead: choose <b>Only this time</b>. Android 7 says it is "set to block installation of apps obtained from unknown sources": there the switch is called <b>Unknown sources</b>.'],
  ['Play Protect "hasn\'t seen this app before"', 'That is right for a new game. Choose <b>Scan app</b>. When the scan has found nothing, install the game. If it asks to send the app to Google for a security check, choose <b>Send this time</b>.'],
  ['Play Protect "hasn\'t seen an app from this developer before"', `This is about us: we are new, and Google does not know us yet. It does not say that something was found in the game. Go on only if the file came from <b>${esc(s.domain)}</b>. If you are not sure, compare it before you install it: <a href="/check">Check your file</a>.`],
  ['"Harmful app blocked", "App blocked to protect your device" or "Dangerous download blocked"', `<b>Stop.</b> Do not install it, wherever the file came from. Send us a picture of the message: ${hand(s)}.`],
  ['Samsung: Auto Blocker stops it', 'Auto Blocker stops every app that comes from a website. Open Settings, Security and privacy, Auto Blocker and switch it off. Install the game. Then switch Auto Blocker on again: it does not touch a game that is already there.'],
  ['Nothing happens when you tap Install', 'Are you on a phone call? Android 16 and newer do not install a new app from a website during a call. End the call and open the file again.'],
  ['You are inside Instagram or Facebook', 'Those apps open pages in a small browser of their own, which often cannot save files. Tap DOWNLOAD there and we show you the button <b class="nb">OPEN IN CHROME</b>. Or tap the three dots, then <b class="nb">Open in browser</b>.'],
  ['Nothing happens when you tap DOWNLOAD', `You may be in the small browser of another app, such as Telegram. Tap the three dots, then <b class="nb">Open in browser</b>. Or open Chrome yourself and type <b>${esc(s.domain)}</b>. If you are in Chrome already, look into its list of downloads: the file may be there.`],
  ['The download stopped in the middle', 'Open the list of downloads in your browser and go on with it: it continues where it stopped. If it cannot, tap DOWNLOAD again.'],
  ['App not installed', `Look at the reason beside it. "Isn't compatible with your phone": the game needs Android ${esc(s.app.android)} or newer (Settings, About phone). "Conflicts with an existing package": there is a copy of the game on the phone that is not ours: uninstall it, then try again. No reason at all: make about ${esc(s.app.free_mb)} MB of free space, delete the file and download it again, it may not have arrived whole. <a href="/check">Check your file</a> shows how to tell.`],
];

export const QUESTIONS = (s) => [
  ['Which phones can play?', `Phones with Android ${esc(s.app.android)} or newer. The download is ${esc(s.app.size)}; keep about ${esc(s.app.free_mb)} MB free. There is no version for iPhone.`],
  ['Is it free?', 'Yes. The download is free, and you can play for free.'],
  ['How do I get a new version?', 'The game tells you: it shows UPDATE and opens this website. Download the new file and install it over the old one, your account stays as it is. The game never installs anything by itself.'],
  ['My friends do not hear me', 'Turn the microphone on in the game: it is off until you do. If the phone refuses, open Settings, Apps, the game, Permissions, Microphone, and allow it while you use the app.'],
  ['May I send the file to a friend?', `Please send the address instead: <b>${esc(s.domain)}</b>. A file that comes through a chat could be anybody's, and nobody can see from the outside what was changed in it.`],
  ['I installed the game again. Is my progress gone?', 'Not on the same phone with Android 8 or newer: your name, your look and your level come back by themselves as soon as you are online. You get a new player ID, so add your friends again. On an older phone they do not come back. The number with the plus beside your name comes back only with your code: see the next question.'],
  ['I have a new phone, or I played the old test game', `Your account lives on one phone, without a password. The number with the plus beside your name comes over with a code; your name, your look and your level start new. On the old phone, or in the old test game: in the lobby, tap that number, go down to ACCOUNT and write down the <b class="nb">RECOVERY CODE</b>. Show it to nobody. In the new game go to the same place and type it in. Keep the old game until that has worked. No code there? Tap <b class="nb">GET A NEW CODE</b>. No such button? Write to ${mail(s)} with your old player ID.`],
  ['How do I delete my account?', `${s.inGame ? `Ask for it in the game: Settings, ACCOUNT, <b>SUPPORT</b>, <b class="nb">MY DATA &amp; PRIVACY</b>. Without the game write to ${mail(s)} with your player ID and something that shows it is yours. We answer you, and we delete the account within 7 days, with all you own in the game. When you have our answer, tap <b class="nb">DELETE MY DATA</b> (Settings, ACCOUNT)`
    : `Write to ${mail(s)} with your player ID (Settings, ACCOUNT shows it) and something that shows it is yours. We delete the account within 7 days, with all you own in the game, and tell you when it is done. Then tap <b class="nb">DELETE MY DATA</b> in the same place`}: it clears your phone, your player card, waiting messages and the copy of your progress, and it asks twice. That button alone does not delete the account. Some records stay, for fairness and our books: <a href="/privacy#delete-my-account">Privacy, Delete my account</a>, says which.`],
  ['My child plays. What can I do?', `The game is for players from 16. The microphone is off until somebody turns it on. Chat and friend requests: Settings, ONLINE. Other players' voices: Settings, SOUND. MUTE, BLOCK and REPORT are in the game. To close an account, write to ${mail(s)} with its player ID.`],
];

// [the ways to reach us, the quickest first]
export const CONTACT = (s) => [
  ...(s.inGame ? ['The quickest way is in the game: Settings, ACCOUNT, <b>SUPPORT</b>. Our answer comes to the same place.'] : []),
  ...(s.telegram ? [`${s.inGame ? 'On Telegram' : 'The quickest way is Telegram'}: ${hand(s)}.`] : []),
  `By mail: ${mail(s)}. It is one address for everything: problems, questions about your data, deleting your account, the press. You need no account for it. If no answer comes, look into your spam folder.`,
];

const fold = (rows) => `<div class="folds">${rows.map(([q, a]) => `<details><summary>${nb(q)}</summary><div><p>${nb(a)}</p></div></details>`).join('\n')}</div>`;

// THE FORM WITHOUT LOGIN comes here in a later step (server/SITE.txt, NOT BUILT YET): a page of the
// Worker under /support/form, with form-action 'self' in src/headers.js for that page alone.
const LATER_FORM = '';

// Who sells what is sold in the game (contact.seller in site/private.json; nobody while nothing is
// sold): name, place and a telephone number, as the rules for online shops in India ask.
export const telephone = (s) => `tel:${String(s.seller.phone).replace(/[^+\d]/g, '')}`;
const seller = (s) => (s.seller ? `<h3>Seller</h3>
<p>What is sold in the game is sold by <b>${esc(s.seller.name)}</b>, ${esc(s.seller.address)}. Customer care: <a class="nb" href="${esc(telephone(s))}">${esc(s.seller.phone)}</a>, ${nb(esc(s.seller.hours))}, or ${mail(s)}. What holds for it, also when something goes wrong, stands in the <a href="/terms">Terms</a>.</p>
` : '');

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
<p>${CONTACT(s).join(' ')}</p>
${LATER_FORM}<h3>Complaints</h3>
<p>${s.officer ? `Our grievance officer is <b>${esc(s.officer)}</b>: ${mail(s)}` : `Write to ${mail(s)}`}. Tell us what happened, when, and the name or player ID of the other person; a picture of the screen helps. Anybody can complain, also without the game.</p>
<ul class="times">
<li><b>24 hours</b> until you know that we have your complaint</li>
<li><b>7 days</b> at most until it is settled</li>
</ul>
<p>Naked pictures of you, or somebody posing as you: tell us at once, these go before everything else.</p>
${seller(s)}</section>
</div>`;
  return page(s, {
    path: '/support',
    kind: 'plain',
    title: `Help with installing ${s.name}, questions and contact`,
    description: `What to do when Chrome, Android or Play Protect asks something while you install ${s.name}, common questions, and how to reach us.`,
    main,
  });
}
