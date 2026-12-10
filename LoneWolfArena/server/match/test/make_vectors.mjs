// Writes test/vectors/protocol_v1.json from the codec (vectors.mjs says why). From server/:
//   node match/test/make_vectors.mjs
import { writeFileSync } from 'node:fs';
import { buildVectors } from './vectors.mjs';

const out = new URL('./vectors/protocol_v1.json', import.meta.url);
writeFileSync(out, `${JSON.stringify(buildVectors(), null, 1)}\n`);
console.log('wrote vectors/protocol_v1.json');
