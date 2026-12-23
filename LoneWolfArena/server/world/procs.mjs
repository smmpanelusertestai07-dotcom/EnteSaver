// --procs N, THE KIT'S ONE SETTING for a machine with more than two cores (README.txt, MORE CORES): N
// processes hold the rooms of the match server, each on a core of its own.
//
//   rightFor(cores)                          the right N: three quarters of the cores. The front, which every
//                                            player's data goes through, and the system need the rest
//   numbersOf({ procs, cores, compose })     the variables of many.yaml: how much of the machine the match
//                                            server and the front may take then, never less than they had
//   envOf({ commit, compose, procs, cores }) all that goes into world.env for it (cloudinit.mjs)
//   saidOf(numbers, cores)                   the same for the one who reads what a tool prints
//   loadOf({ commit, cores })                what goes into world.env for load.yaml, a machine that is there
//                                            for the load test only: all of it for the test
//   merged(text, numbers, over)              the overlay (many.yaml) laid into the compose text itself, for
//                                            the provider that takes one text only (vps.mjs)

export const rightFor = (cores) => Math.max(1, Math.floor(cores * 3 / 4));

/** What is wrong with this N on a machine with so many cores; '' when nothing is. */
export function wrongN(procs, cores) {
  if (!Number.isInteger(procs) || procs < 1 || procs > 32) return '--procs needs a whole number from 1 to 32: how many processes hold the rooms';
  if (!(cores >= 1)) return `--procs ${procs}: it is not known how many cores this machine has, and what it may take depends on that`;
  return procs > cores ? `--procs ${procs} is too much for a machine with ${cores} core${cores === 1 ? '' : 's'}: ${rightFor(cores)} is right for it (three quarters of its cores)` : '';
}

// where a service's lines are in a compose text of the kit: [the first, the one after the last]
function placeOf(lines, service) {
  const from = lines.indexOf(`  ${service}:`) + 1;
  if (!from) throw new Error(`the compose text has no service ${service}`);
  const rest = lines.slice(from).findIndex((l) => /^(?: {2})?[a-z]/.test(l) || /^ {2}#/.test(l));
  return [from, rest < 0 ? lines.length : from + rest];
}

/** What a service of a compose text has for a key that is one line. */
function ownOf(compose, service, key) {
  const lines = compose.split('\n');
  const [from, to] = lines.includes(`  ${service}:`) ? placeOf(lines, service) : [0, 0];
  const line = lines.slice(from, to).find((l) => l.startsWith(`    ${key}: `));
  const n = parseFloat(line?.slice(key.length + 6) ?? '');
  if (!(n > 0)) throw new Error(`the compose text has no ${key} for ${service}`);
  return /\dg\b/.test(line) ? n * 1024 : n;
}

export function numbersOf({ procs, cores, compose }) {
  const no = wrongN(procs, cores);
  if (no) throw new Error(no);
  const most = (n) => String(Math.round(Math.min(cores, n) * 100) / 100);   // (Docker refuses more than there are)
  return {
    MATCH_PROCS: String(procs),
    MATCH_CPUS: most(procs + 0.5),
    MATCH_MEM: `${Math.max(ownOf(compose, 'match', 'mem_limit'), 384 + 340 * procs)}m`,
    MATCH_PIDS: String(64 + 36 * procs),
    FRONT_CPUS: most(Math.max(ownOf(compose, 'front', 'cpus'), 0.35 * procs)),
  };
}

export function saidOf(numbers, cores) {
  const n = Number(numbers.MATCH_PROCS);
  const line = `PROCESSES   ${n} hold${n === 1 ? 's' : ''} the rooms, on ${cores} core${cores === 1 ? '' : 's'}: the match server may take ${numbers.MATCH_CPUS} of them and ${parseInt(numbers.MATCH_MEM, 10)} MB, the front ${numbers.FRONT_CPUS}`;
  return n > rightFor(cores) ? `${line}\nNOTE        the front and the system need the last quarter of the cores: ${rightFor(cores)} is right for ${cores}` : line;
}

export const envOf = ({ commit, compose, procs, cores }) => ({ OVER: 'many.yaml', BASE: commit, ...numbersOf({ procs, cores, compose }) });

export const loadOf = ({ commit, cores }) => ({ OVER: 'load.yaml', BASE: commit, MATCH_CPUS: String(cores), MATCH_MEM: `${1536 * cores}m`, MATCH_PIDS: '512', FRONT_CPUS: String(cores) });

export function merged(text, numbers, over) {
  const lines = text.split('\n');
  let service = '';
  const filled = over.replace(/^ *#.*\n/gm, '').replace(/\$\{([A-Z_]+):([?-])\}/g, (_, name, op) => {
    if (numbers[name] === undefined && op === '?') throw new Error(`the overlay asks for ${name}`);
    return numbers[name] ?? '';
  });
  for (const line of filled.split('\n')) {
    const [, name, key] = /^ {2}([a-z]+):$|^ {4}([a-z_]+): /.exec(line) ?? [];
    if (name) service = name;
    if (!key) continue;
    const [from, to] = placeOf(lines, service);
    const at = lines.findIndex((l, i) => i >= from && i < to && l.startsWith(`    ${key}:`));
    if (key !== 'environment') lines.splice(...(at < 0 ? [to, 0] : [at, 1]), line);
    else {                                          // (what is there stays, and these come after it)
      const more = line.slice(line.indexOf('{') + 1, line.lastIndexOf('}')).split(',').map((v) => `      ${v.trim()}`);
      const last = lines.findIndex((l, i) => i > at && !l.startsWith('      '));
      if (at < 0 || last === at + 1) throw new Error(`the compose text has no environment of its own lines for ${service}`);
      lines.splice(last, 0, ...more);
    }
  }
  return lines.join('\n');
}
