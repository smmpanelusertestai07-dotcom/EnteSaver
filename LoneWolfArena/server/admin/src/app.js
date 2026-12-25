// wa-admin's router: the secret path, the page's own files, the API (its CSRF rules, the session),
// and the answers to everything else (the bare 404).
//
//   /<ADMIN_PATH>/            the page (ui/index.html), with panel.css, panel.js, icon.svg and the
//                             game's two fonts (the download site's files) next to it
//   /<ADMIN_PATH>/api/<name>  the API: JSON; GET reads, POST changes (http.js guard)
//   anything else             404 "Not found", the same answer for every path
import PAGE_HTML from '../ui/index.html';
import PANEL_CSS from '../ui/panel.css';
import PANEL_JS from '../ui/panel.js';
import ICON_SVG from '../ui/icon.svg';
import TITLE_FONT from '../../dl/site/bebas.woff2';
import UI_FONT from '../../dl/site/rajdhani-700.woff2';
import { HttpError, body, fail, guard, json, notFound, respond, secretOf, within } from './http.js';
import { endSession, login, logout, logoutAll, me, passwordCheck, passwordSet, sessionOf, sessions, totpOff, totpOn, totpStart, totpState } from './session.js';
import { bonusAll, bonusPreview, home } from './home.js';
import { answer, bounced, claim, withdrawals } from './withdrawals.js';
import { block, coins, remove, unblock, user, users } from './users.js';
import { creditOrder, ledger, orders, refundUpi, settleOrder } from './books.js';
import { refundRoom, rooms } from './rooms.js';
import { cup, cups, holdCup, makeCup, offCup, outOfCup, payCup } from './cups.js';
import { getSettings, resetSetting, setSetting } from './runtime.js';
import { log } from './log.js';
import { banPlayer, clearReports, liftBan, report, reports } from './reports.js';
import { answerTicket, closeTicket, support, ticket } from './support.js';
import { crash, crashes, setCrashState } from './crashes.js';
import { giftBack, giftBackPreview, giftBlock, gifts, giftsTop } from './gifts.js';

const FILES = {
  '': ['text/html; charset=utf-8', PAGE_HTML],
  'panel.css': ['text/css; charset=utf-8', PANEL_CSS],
  'panel.js': ['text/javascript; charset=utf-8', PANEL_JS],
  'icon.svg': ['image/svg+xml', ICON_SVG],
  'bebas.woff2': ['font/woff2', TITLE_FONT],
  'rajdhani-700.woff2': ['font/woff2', UI_FONT],
};

// "<METHOD> <name>" -> [handler, open (no session needed)]
const API = new Map([
  ['POST login', [login, true]],
  ['GET me', [me]],
  ['POST logout', [logout]],
  ['POST logout_all', [logoutAll]],
  ['GET sessions', [sessions]],
  ['POST sessions/end', [endSession]],
  ['POST password/check', [passwordCheck]],
  ['POST password', [passwordSet]],
  ['GET totp', [totpState]],
  ['POST totp/start', [totpStart]],
  ['POST totp/on', [totpOn]],
  ['POST totp/off', [totpOff]],
  ['GET home', [home]],
  ['GET bonus/preview', [bonusPreview]],
  ['POST bonus', [bonusAll]],
  ['GET withdrawals', [withdrawals]],
  ['POST withdrawals/claim', [claim]],
  ['POST withdrawals/answer', [answer]],
  ['POST withdrawals/bounced', [bounced]],
  ['GET users', [users]],
  ['GET user', [user]],
  ['POST user/coins', [coins]],
  ['POST user/block', [block]],
  ['POST user/unblock', [unblock]],
  ['POST user/delete', [remove]],
  ['GET ledger', [ledger]],
  ['GET orders', [orders]],
  ['POST orders/upi_refunded', [refundUpi]],
  ['POST orders/credit', [creditOrder]],
  ['POST orders/settled', [settleOrder]],
  ['GET rooms', [rooms]],
  ['POST rooms/refund', [refundRoom]],
  ['GET cups', [cups]],
  ['GET cup', [cup]],
  ['POST cups/make', [makeCup]],
  ['POST cups/off', [offCup]],
  ['POST cups/out', [outOfCup]],
  ['POST cups/hold', [holdCup]],
  ['POST cups/pay', [payCup]],
  ['GET settings', [getSettings]],
  ['POST settings', [setSetting]],
  ['POST settings/reset', [resetSetting]],
  ['GET log', [log]],
  ['GET reports', [reports]],
  ['GET report', [report]],
  ['POST reports/clear', [clearReports]],
  ['POST reports/ban', [banPlayer]],
  ['POST bans/lift', [liftBan]],
  ['GET support', [support]],
  ['GET ticket', [ticket]],
  ['POST support/answer', [answerTicket]],
  ['POST support/close', [closeTicket]],
  ['GET crashes', [crashes]],
  ['GET crash', [crash]],
  ['POST crash/state', [setCrashState]],
  // GIFTS (gifts.js)
  ['GET gifts', [gifts]],
  ['GET gifts/top', [giftsTop]],
  ['GET gifts/back', [giftBackPreview]],
  ['POST gifts/back', [giftBack]],
  ['POST user/gift_block', [giftBlock]],
]);

let warned = false;

export async function handle(req, env, now) {
  const secret = secretOf(env);
  if (!secret) {
    if (!warned) {
      warned = true;
      console.error('wa-admin: the secret ADMIN_PATH is not set (32 to 128 of A-Z a-z 0-9 _ -): every path answers 404');
    }
    return notFound();
  }
  const url = new URL(req.url);
  const rest = within(url.pathname, secret);
  if (rest === null) return notFound();
  if (rest === undefined) return respond(308, '', 'text/plain; charset=utf-8', { location: `/${secret}/` });
  if (Object.hasOwn(FILES, rest)) {
    if (req.method !== 'GET' && req.method !== 'HEAD') return notFound();
    const [type, body] = FILES[rest];
    return respond(200, req.method === 'HEAD' ? null : body, type);
  }
  const route = rest.startsWith('api/') ? API.get(`${req.method} ${rest.slice(4)}`) : undefined;
  if (!route) return notFound();
  try {
    guard(req, url);
    const cx = { req, env, url, now, secret, session: null, body: {} };
    if (!route[1]) {
      cx.session = await sessionOf(cx);
      if (!cx.session) throw new HttpError(401, 'auth');
    }
    if (req.method === 'POST') cx.body = await body(req);
    return await route[0](cx);
  } catch (e) {
    if (e instanceof HttpError) return fail(e);
    // (never the request: no password, cookie or player data reaches the log)
    console.error('wa-admin: internal error:', e && e.message ? e.message : String(e));
    return json(500, { ok: false, err: 'server' });
  }
}
