// The test world's one command (README.txt in this folder; the settings: world.mjs configOf):
//
//   ORIGIN=https://<host> DATA=<folder> KEYS=<folder> node world/main.mjs
//
// SIGTERM or SIGINT stops it cleanly. Everything it keeps is in the two folders.
import { clean, configOf, startWorld } from './world.mjs';

try {
  const world = await startWorld(configOf(process.env));
  for (const signal of ['SIGTERM', 'SIGINT']) {
    process.once(signal, async () => {
      await world.stop();
      process.exit(0);
    });
  }
} catch (e) {
  console.error(clean(e && e.stack ? e.stack : e));
  process.exit(1);
}
