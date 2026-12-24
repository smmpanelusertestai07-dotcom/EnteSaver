// WHAT ONE RUN OF A TOOL SWITCHES ON BY ITS NAME, for test phones (README.txt in this folder, COMPANY FOR TWO
// PHONES). Neither is kept: the next up or update without the word switches it off again.
//
//   --fill            six scripted players who search a 4 V 4 again and again (match/load/fill.mjs), the service fill
//                     of compose.yaml. In world.env that is COMPOSE_PROFILES=fill; without it compose lets them be
//   --gun pick|deal   who says the gun of a quick 1 V 1: one of its two players (as without the word), or the
//                     server. It is the match server's setting DUEL_GUN
//
//   wrongExtras(o)            what is wrong with these words of a run ({command, fill, gun}); '' when nothing is
//   lackingExtras(o, compose) what the compose text of a commit cannot do of it; '' when nothing is missing
//   extrasOf(o)               the lines of world.env for it
//   withFill(compose)         the compose text with the six switched on in itself, for a provider that may read
//                             no COMPOSE_PROFILES
//   saidExtras(o)             what a tool says of it once the world is up
export const EXTRAS = Object.freeze(['COMPOSE_PROFILES', 'DUEL_GUN']);

export function wrongExtras({ command, fill = false, gun }) {
  if (gun !== undefined && !/^(?:pick|deal)$/.test(gun)) return '--gun is pick (one of the two players of a quick 1 V 1 picks the gun) or deal (the server deals it)';
  return (fill || gun !== undefined) && !['plan', 'up', 'update'].includes(command) ? '--fill and --gun go with up and update' : '';
}

const PROFILE = '    profiles: [fill]\n';
export function lackingExtras({ fill = false, gun }, compose) {
  if (fill && !compose.includes(`\n  fill:\n${PROFILE}`)) return 'that commit has no scripted players in its world/compose.yaml: a newer one, or without --fill';
  return gun !== undefined && !compose.includes('${DUEL_GUN:-}') ? 'that commit\'s world/compose.yaml does not hand DUEL_GUN on to its match server: a newer one, or without --gun' : '';
}

export const extrasOf = ({ fill = false, gun }) => ({ ...(fill ? { COMPOSE_PROFILES: 'fill' } : {}), ...(gun === undefined ? {} : { DUEL_GUN: gun }) });

export const withFill = (compose) => compose.replace(PROFILE, '');

export const saidExtras = ({ fill = false, gun }) => [
  ...(fill ? ['COMPANY     six scripted players search a 4 V 4 there now, again and again: two phones that search after them are one side. The next update without --fill takes them away'] : []),
  ...(gun === undefined ? [] : [`THE GUN     of a quick 1 V 1: ${gun === 'deal' ? 'the server deals it. The next update without --gun gives the choice back to a player' : 'one of its two players picks it, as without --gun'}`]),
];
