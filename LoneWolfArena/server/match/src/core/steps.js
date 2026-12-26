// Low steps round the low things of a map (a pallet, two pallets on each other). The engine's own movement (motion.js,
// Godot's move_and_slide) climbs an edge up to 0.128 m: a capsule of 0.36 m meets a higher one steeper than FLOOR_MAX, a
// wall, and a run ended dead at a pallet 0.144 or 0.288 m high, where only a jump went on. So the map a match plays on
// gets, round every level box on the floor between LEAST and MOST high, broad low steps that lead up to its top on all
// four sides: boxes as the map's own, no higher than RISE each and RUN deep. They are under a fighter's feet alone (world.js
// LAYER_STEP): no shot, view, grenade, push or lying body meets them. The movement stays the engine's to the bit (its
// recorded runs are on the map without them), a higher thing still wants a jump, and nothing is drawn: at a run a step's
// height goes by in two or three ticks.
//
// The phone's own map has the same steps, to the bit (Unity: Core.Rules/Map/MapSteps.cs; held together by
// Unity/Goldens/Match/map_steps.json).

const f32 = Math.fround;

export const RISE = 0.1;     // m: a step's height, at most (0.128 is what the movement climbs)
export const RUN = 0.17;     // m: a step's depth: with RISE a slope of 30 degrees under the capsule
export const LEAST = 0.1286; // m: lower things are walked over as they are
export const MOST = 0.4;     // m: higher things are jumped on

/** The steps of these boxes ({c, h, ax, ay, az}), as boxes: the lowest and broadest of a thing first. */
export function stepsOf(boxes) {
  const out = [];
  for (const b of boxes) {
    const high = b.h[1] * 2, foot = b.c[1] - b.h[1];
    if (b.ay[1] < 0.9999 || Math.abs(foot) > 0.01 || high <= LEAST || high > MOST) continue;
    const n = Math.ceil(high / RISE - 1e-6);
    for (let k = 1; k < n; k++) {
      const top = high * k / n, wide = RUN * (n - k);
      out.push({ c: [b.c[0], f32(foot + top * 0.5), b.c[2]], h: [f32(b.h[0] + wide), f32(top * 0.5), f32(b.h[2] + wide)], ax: b.ax, ay: b.ay, az: b.az });
    }
  }
  return out;
}

/** The map as a match plays on it: with its steps. */
export const withSteps = (map) => ({ ...map, steps: stepsOf(map.boxes) });
