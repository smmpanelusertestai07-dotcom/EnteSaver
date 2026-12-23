// EVERY CHECK, the ones that matter most first. A new one is a file here, a line in this list, its test, and its messages
// in README.txt (test/readme.test.mjs asks for them).
import accounts from './accounts.js';
import api from './api.js';
import backup from './backup.js';
import coins from './coins.js';
import crashes from './crashes.js';
import domain from './domain.js';
import eyes from './eyes.js';
import file from './file.js';
import ledger from './ledger.js';
import login from './login.js';
import machine from './machine.js';
import match from './match.js';
import matchfull from './matchfull.js';
import matchlate from './matchlate.js';
import matchouts from './matchouts.js';
import networks from './networks.js';
import night from './night.js';
import orphans from './orphans.js';
import pay from './pay.js';
import payments from './payments.js';
import relay from './relay.js';
import requests from './requests.js';
import rooms from './rooms.js';
import searches from './searches.js';
import site from './site.js';
import tickets from './tickets.js';
import withdrawals from './withdrawals.js';

export const CHECKS = [
  // is it there?
  api, login, match, relay, pay, site, file,
  // the money
  ledger, coins, payments, rooms, orphans, withdrawals,
  // can they play?
  accounts, networks, matchfull, matchlate, matchouts, searches, machine, crashes,
  // what runs out, what waits, what should have run
  requests, tickets, backup, night, domain,
  // and the watch itself
  eyes,
];
