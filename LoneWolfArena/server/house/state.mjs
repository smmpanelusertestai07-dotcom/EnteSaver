// WHAT A MACHINE SAYS OF ITSELF, IN PLAIN WORDS (HOUSE.txt, THE STATE). The keeper on the machine asks the same
// question (is anything wrong?) for /house/well as house.mjs does here for the operator, so both use this file.
//
//   look(state, now)    [[level, what, words], ...]: level is 'ok', 'look' (know it) or 'bad' (do something)
//
// state is what keeper.mjs seals: { v, name, at, host, match, why, most, check, load, words }. host is the text
// machine/minute.sh writes, a word and its values on each line; match is the match server's own GET /state.

/** The lines of the machine's text: { at: ['176...'], part: [['match', 'healthy', ...], ...], order: [...] }. */
export function factsOf(text) {
  const f = { part: [], order: [] };
  for (const line of String(text ?? '').split('\n')) {
    const [word, ...rest] = line.trim().split(' ');
    if (!word) continue;
    if (Array.isArray(f[word]) && (word === 'part' || word === 'order')) f[word].push(rest);
    else f[word] = rest;
  }
  return f;
}

/** Seconds as people say them. */
export function long(s) {
  const n = Math.max(0, Math.round(s));
  if (n < 120) return `${n} s`;
  if (n < 7200) return `${Math.round(n / 60)} min`;
  return n < 172800 ? `${Math.floor(n / 3600)} h ${Math.round((n % 3600) / 60)} min` : `${Math.floor(n / 86400)} days`;
}
const day = (s) => (s > 0 ? `${new Date(s * 1000).toISOString().slice(0, 16).replace('T', ' ')} UTC` : 'no time');
const n1 = (x) => (Math.round(x * 10) / 10).toString();
const level = (bad, look) => (bad ? 'bad' : look ? 'look' : 'ok');

export function look(s, now) {
  const out = [];
  const say = (how, what, words) => out.push([how, what, words]);
  const f = factsOf(s.host);
  const at = (now / 1000) - s.at;
  if (at > 180) say('bad', 'age', `this is ${long(at)} old: the machine has stopped saying how it is`);
  else if (at < -15) say('bad', 'age', `its clock is ${long(-at)} ahead of this one`);
  else say('ok', 'age', `said ${long(Math.max(0, at))} ago`);
  if (!f.at) {
    say('look', 'setup', 'it has not written anything about itself yet');
    return out;
  }
  const old = s.at - Number(f.at[0]);
  if (old > 240) say('bad', 'minute', `its look once a minute has not come for ${long(old)}`);
  const step = (f.step ?? []).join(' ');
  const joined = f.joined?.[0] === 'yes';
  const up = s.at - Number(f.boot?.[0] ?? s.at);
  say(level(step.startsWith('FAILED'), !step.startsWith('done')), 'setup', `${step}; on since ${long(up)}; commit ${String(f.commit?.[0]).slice(0, 12)}`);
  say(joined ? 'ok' : 'look', 'joined', joined ? 'yes: players come here' : 'no: no player comes here yet (order join)');

  if (f.ends) say(level(false, Number(f.ends[0]) - s.at < 3600), 'its clock', `it switches itself off in ${long(Number(f.ends[0]) - s.at)}, whoever plays`);

  // the three parts, and what the match server says
  const stopped = f.order.at(-1)?.[3] === 'stop' && f.order.at(-1)?.[2] === 'done';
  for (const [name, how, times, since, full] of f.part) {
    const ran = (Date.parse(since) || 0) / 1000;
    const off = stopped && name === 'match';
    say(level(!off && how !== 'healthy' && how !== 'starting', off || how !== 'healthy' || Number(times) > 0), name, `${off ? 'stopped by an order' : how}${ran > 0 ? ` since ${long(s.at - ran)}` : ''}${Number(times) > 0 ? `, it started again by itself ${times} time${times === '1' ? '' : 's'}` : ''}${full === 'true' ? ', ITS MEMORY RAN OUT' : ''}`);
  }
  const procs = Array.isArray(s.match?.procs) ? s.match.procs : [];
  const sum = (k) => procs.reduce((t, p) => t + (Number(p[k]) || 0), 0);
  const top = (k) => procs.reduce((t, p) => Math.max(t, Number(p[k]) || 0), 0);
  if (s.match?.load) say('look', 'load test', `${s.match.load.done ? 'over' : 'it runs'}: ${s.match.load.failed || s.match.load.at}`);
  else if (!procs.length) say(level(!stopped, true), 'matches', `the match server does not say how it is${s.why ? ` (${s.why})` : ''}`);
  else {
    const start = procs.filter((p) => p.state === 'start').length;
    say(level(start === procs.length, start > 0), 'matches', `${sum('rooms')} rooms, ${sum('players')} players in ${procs.length} process${procs.length === 1 ? '' : 'es'}${start ? `, ${start} not ready` : ''}${s.match.duel_gun === 'deal' ? '; the server deals the gun of a quick 1 v 1' : ''}${s.most ? `; the most since ${day(s.most.since)}: ${s.most.players} players (${day(s.most.at)})` : ''}`);
    // (a process whose timers come late takes no new room until ten calm seconds are over. All of them, and nobody plays: then every phone hears "full")
    const shut = !sum('rooms') && procs.every((p) => p.state === 'late' && Number(p.up_s) >= 60);
    say(level(shut || top('late') >= 5, top('late') >= 1 || procs.some((p) => p.state === 'late')), 'pace', `the busiest process ${n1(top('busy'))} % busy (full at ${s.match.full_at} %), ${n1(top('late'))} % of its ticks late, at worst ${Math.round(top('worst'))} ms${shut ? '. It takes no new match although nobody plays: does that stay for a minute, the order restart ends it' : ''}`);
    if (sum('deaths')) say('look', 'deaths', `a process of the match server ended ${sum('deaths')} times since it started`);
    say(level(sum('outbox') >= 20, sum('outbox') >= 5), 'reports', `${sum('outbox')} results wait for wa-api`);
  }

  // the machine
  const [cores, one] = (f.cores ?? []).map(Number);
  if (cores) say(level(false, one > cores * 1.5), 'processor', `${cores} cores, load ${one}`);
  const [all, free, swap, swapped] = (f.memory ?? []).map(Number);
  if (all) say(level(free < all * 0.08, free < all * 0.2 || swapped > swap / 2), 'memory', `${free} of ${all} MB free${swapped ? `, ${swapped} MB of the reserve in use` : ''}`);
  const [disk, used] = (f.disk ?? []).map(Number);
  if (disk) say(level(used >= 90, used >= 75), 'disk', `${used} % of ${disk} GB in use`);
  // (chrony's words: Normal, Not synchronised; and Insert second, Delete second on the day before a leap second)
  const [off, ...leap] = f.clock ?? [];
  const right = /^(?:Normal|(?:Insert|Delete) second)$/.test(leap.join(' ')) && Math.abs(Number(off)) < 1;
  say(level(!right && (up > 900 || Math.abs(Number(off)) > 10), !right), 'clock', right ? 'right' : leap.length === 0 || leap[0] === '-' ? 'nothing says whether it is right' : `${off} s off, ${leap.join(' ')}`);
  const left = f.cert?.[0];
  say(level(left === '-' || Number(left) < 4, Number(left) < 10), 'certificate', left === '-' ? 'there is none: does the name lead to this machine, and are ports 80 and 443 open?' : `${left} days left`);
  const [, tenths, gb] = f.sent ?? [];
  if (tenths !== undefined) say(level(false, Number(gb) > 0 && Number(tenths) / 10 >= Number(gb) * 0.8), 'sent', `${n1(Number(tenths) / 10)} GB this month${Number(gb) > 0 ? ` of ${gb} that cost nothing more` : ''}`);
  if (f.fire?.join(' ') !== 'set') say('look', 'firewall', `inside the machine: ${(f.fire ?? ['nothing known']).join(' ')}`);
  if (f.restart) say(level(false, s.at - Number(f.restart[0]) > 3 * 86400), 'restart', `an update waits for a restart since ${long(s.at - Number(f.restart[0]))} (between 03:50 and 05:30 in India, when no match runs)`);
  if (f.limits) say('ok', 'limits', `set ${day(Number(f.limits[0]))}`);
  if (f.keys) say(level(false, true), 'keys', `they still lie in the box (for a day from ${day(Number(f.keys[0]))} on, or until the order keys-gone)`);

  // orders, and what was tried here
  for (const [number, when, how, ...what] of f.order) say(how === 'failed' && s.at - Number(when) < 86400 ? 'look' : 'ok', 'order', `${number} ${day(Number(when))}: ${how}: ${what.join(' ')}`);
  if (f.refused && s.at - Number(f.refused[0]) < 3600) say('look', 'order', `one was seen and not taken: ${f.refused.slice(1).join(' ')}`);
  const [first, ...lines] = String(s.check ?? '').trim().split('\n');
  const [when, how] = first.split(' ');
  if (when) say(how === 'good' ? 'ok' : joined ? 'look' : 'bad', 'own match', `${how === 'good' ? 'a whole 1 v 1 ran through it' : `NOT GOOD: ${lines.filter((l) => /^(NOT|FAIL)/.test(l)).join(' | ') || lines.at(-1) || ''}`}, ${day(Number(when))}`);
  else if (step.startsWith('done')) say('look', 'own match', 'it has not played one yet (it does once all of it is up; the order check asks for one)');
  return out;
}
