// THE KEEPER (HOUSE.txt, THE STATE; the service keeper in house.yaml): the one program of the machine that may speak
// about it. Every five seconds it asks the match server how it is, and every half minute it puts that, and what
// machine/minute.sh wrote about the machine, sealed into the box, which the front hands to everybody and only the
// operator can open. It has no key: the two of the match server come to it sealed already.
//
//   /facts (reads)   host, words, check, load: texts of the machine; keys: sealed, for a day
//   /seen (writes)   match: "<unix s> <rooms> <players> <reports that wait>"; load: the load test's lines
//   /box (writes)    box: { v, name, at, keys, state }; well: there only while nothing is wrong; idle:
//                    there only while nobody plays and no result waits, new every five seconds
import { existsSync, readFileSync, renameSync, rmSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { seal } from './seal.mjs';
import { look } from './state.mjs';

const EVERY_MS = 5000;
const BOX_MS = 30000;
const DAY_S = 86400;
const GONE_MS = 60000;

export class Keeper {
  /** dirs: { facts, seen, box }; url: the match server's GET /state; to: the operator's public key for sealing. */
  constructor({ name, to, url, dirs, now = Date.now }) {
    Object.assign(this, { name, to, url, dirs, now });
    this.most = null;                          // the most players at one time, in a day at most
    this.last = -Infinity;                     // when the box was written
    this.gone = null;                          // since when no match server is there
    this.had = null;                           // whether the keys were in it
  }

  read(name) {
    try {
      return readFileSync(join(this.dirs.facts, name), 'utf8');
    } catch {
      return '';
    }
  }

  write(dir, name, text) {
    const file = join(this.dirs[dir], name);
    writeFileSync(`${file}.new`, text, { mode: 0o644 });
    renameSync(`${file}.new`, file);
  }

  /** The match server's own words, or null and why not. */
  async ask() {
    try {
      const r = await fetch(this.url, { signal: AbortSignal.timeout(4000) });
      if (r.ok) return [await r.json(), ''];
      return [null, `HTTP ${r.status}`];
    } catch (e) {
      return [null, e.cause?.code ?? e.name];
    }
  }

  async once() {
    const [match, why] = await this.ask();
    const at = Math.floor(this.now() / 1000);
    if (Array.isArray(match?.procs)) {
      const sum = (k) => match.procs.reduce((t, p) => t + (Number(p[k]) || 0), 0);
      const players = sum('players');
      this.write('seen', 'match', `${at} ${sum('rooms')} ${players} ${sum('outbox')}\n`);
      if (!this.most || at - this.most.since > DAY_S) this.most = { players, at, since: at };
      else if (players > this.most.players) Object.assign(this.most, { players, at });
    } else if (match?.load) {
      const l = match.load;
      const how = l.failed ? 'failed' : l.done ? 'done' : 'runs';
      const plain = (t) => String(t).replace(/[^\n\x20-\x7e]/g, '?').slice(0, 400);
      this.write('seen', 'load', `${at} ${how} ${plain(l.failed || l.at).split('\n')[0]}\n${(l.lines ?? []).slice(-60).map(plain).join('\n')}\n`);
    }
    // (a match server that is not there at all, for a minute, holds no match. One that only does not answer may)
    if (!/^(?:ECONNREFUSED|ENOTFOUND|EAI_AGAIN)$/.test(why)) this.gone = null;
    else this.gone ??= this.now();
    const none = Array.isArray(match?.procs) ? match.procs.every((p) => !Number(p.rooms) && !Number(p.players) && !Number(p.outbox)) : this.gone !== null && this.now() - this.gone >= GONE_MS;
    if (none) this.write('box', 'idle', 'idle\n');
    else rmSync(join(this.dirs.box, 'idle'), { force: true });
    const keys = this.read('keys').trim();
    if (Math.abs(this.now() - this.last) < BOX_MS && this.had === (keys !== '')) return; // (abs: a clock may be put back)
    this.last = this.now();
    this.had = keys !== '';
    const state = { v: 1, name: this.name, at, host: this.read('host'), match, why, most: this.most, check: this.read('check'), load: this.read('load'), words: this.read('words') };
    this.write('box', 'box', `${JSON.stringify({ v: 1, name: this.name, at, keys: keys || null, state: seal(this.to, `state of ${this.name}`, JSON.stringify(state)) })}\n`);
    const well = !look(state, this.now()).some(([level]) => level === 'bad');
    if (well) this.write('box', 'well', 'well\n');
    else if (existsSync(join(this.dirs.box, 'well'))) rmSync(join(this.dirs.box, 'well'), { force: true });
  }
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  const k = new Keeper({ name: process.env.NAME, to: process.env.SEAL, url: 'http://match:8080/state', dirs: { facts: '/facts', seen: '/seen', box: '/box' } });
  for (const s of ['SIGTERM', 'SIGINT']) process.on(s, () => process.exit(0));
  let said = '';
  for (;;) {
    try {
      await k.once();
      said = '';
    } catch (e) {
      const why = `keeper: ${e.code ?? e.message}`;
      if (why !== said) console.error(why);
      said = why;
    }
    await new Promise((r) => setTimeout(r, EVERY_MS));
  }
}
