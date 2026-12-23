// wolf-world-relay: the relay as it is (../relay/src/index.js), its hub counted for the world's day.
import relay, { Hub as Plain } from '../relay/src/index.js';
import { counted } from './cf_count.js';

export default relay;

export class Hub extends counted(Plain) {}
