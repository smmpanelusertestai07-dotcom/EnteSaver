// The generated tables (src/core/gen/, made by tools/match/gen_tables.py and make_match_data.gd from
// the Godot game, and COACH SHED's list by the Unity game's own exporter): what the room relies on is
// there and sane, so a re-run that goes wrong stops here and not in a match.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import CARGO from '../src/core/gen/map_cargo.js';
import COACH from '../src/core/gen/map_coach.js';
import HIT from '../src/core/gen/hit_shapes.js';
import {
  ARENA, ARMOUR, FIGHTER, GRENADE, KIT, NUMBERS_V, PLAYER, ROOM, ROUND, SHIELD, TEAM, WEAPONS, WEAPON_IDS,
} from '../src/core/gen/weapons.js';

const dot = (a, b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
const cross = (a, b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];

test('weapons: one row per id in the protocol\'s order, every number the room reads', () => {
  assert.ok(Number.isInteger(NUMBERS_V) && NUMBERS_V > 0);
  assert.deepEqual(WEAPONS.map((w) => w.id), WEAPON_IDS);
  assert.equal(new Set(WEAPON_IDS).size, WEAPON_IDS.length);
  assert.ok(WEAPON_IDS.length <= 255);
  assert.deepEqual(WEAPON_IDS.slice(0, KIT.PICKABLE.length), KIT.PICKABLE);
  assert.equal(WEAPON_IDS.at(-2), KIT.SIDEARM);
  assert.equal(WEAPON_IDS.at(-1), 'fists');
  assert.ok(KIT.PICKABLE.includes(KIT.DEFAULT_PICK));
  for (const w of WEAPONS) {
    for (const f of ['damage', 'min_damage', 'falloff_start', 'range', 'head_mult', 'head_far_mult', 'limb_mult',
      'pen', 'interval', 'mag', 'reserve', 'reload', 'pellets', 'spread_hip', 'spread_ads', 'spread_move',
      'spread_air', 'spread_per_shot', 'spread_max', 'spread_free', 'spread_recover', 'recoil_v', 'recoil_h', 'recoil_ramp',
      'fire_move', 'equip', 'assist']) {
      assert.equal(typeof w[f], 'number', `${w.id}.${f}`);
      const noAmmo = w.melee && (f === 'mag' || f === 'reserve');
      assert.ok(Number.isFinite(w[f]) && (w[f] >= 0 || (noAmmo && w[f] === -1)), `${w.id}.${f}`);
    }
    assert.ok(w.damage > 0 && w.interval > 0 && w.range > 0 && w.pellets >= 1, w.id);
    assert.ok(w.min_damage <= w.damage, w.id);
    assert.equal(typeof w.auto, 'boolean', w.id);
    assert.equal(typeof w.melee, 'boolean', w.id);
    assert.ok(w.melee ? w.mag === -1 : w.mag > 0, w.id);
  }
  assert.ok(ARMOUR.HELMET_REDUCTION > 0 && ARMOUR.HELMET_REDUCTION < 1);
  assert.ok(ARMOUR.VEST_REDUCTION > 0 && ARMOUR.VEST_REDUCTION < 1);
  // an explosion: the vest stops less of it than of a bullet (weapons.gd VEST_EXPLOSION)
  assert.ok(ARMOUR.VEST_EXPLOSION > 0 && ARMOUR.VEST_EXPLOSION <= ARMOUR.VEST_REDUCTION);
});

test('the fighter, camera, kit and round numbers are all there', () => {
  for (const [group, keys] of [
    [FIGHTER, ['MAX_HP', 'GRAVITY', 'JUMP_V', 'RUN_SPEED', 'SPRINT_SPEED', 'CROUCH_SPEED', 'PRONE_SPEED',
      'STAND_HEIGHT', 'CROUCH_HEIGHT', 'PRONE_HEIGHT', 'EYE_HEIGHT', 'CROUCH_EYE', 'PRONE_EYE', 'MELEE_RANGE',
      'KNOCK_HP', 'BLEED_S', 'REVIVE_S', 'REVIVE_HP', 'REVIVE_RANGE', 'HEAD_RADIUS']],
    [PLAYER, ['CAM_HEIGHT', 'CAM_SHOULDER', 'CAM_DIST', 'PITCH_MIN', 'PITCH_MAX']],
    [GRENADE, ['FUSE', 'RADIUS', 'MAX_DAMAGE', 'MIN_DAMAGE']],
    [SHIELD, ['MAX_HP', 'LIFETIME', 'BEND', 'THICK']],
    [ROUND, ['STAGE1_S', 'STAGE2_S', 'SQUAD_STAGE2_S', 'ZONE_FINAL_R', 'BREAK_S']],
    [ARENA, ['PREP_TIME', 'MAX_ROUNDS', 'DEATH_SETTLE_S']],
    [TEAM, ['TEAM_ROUNDS_TO_WIN', 'TEAM_PREP_S', 'SPAWN_SIDE', 'SPAWN_BACK']],
  ]) {
    for (const k of keys) assert.ok(Number.isFinite(group[k]), k);
  }
  assert.equal(FIGHTER.STANCE_TIME.length, 3);
  assert.equal(SHIELD.SIZE.length, 3);
  assert.ok(ROOM.ROUNDS.includes(ROOM.DEFAULTS.rounds));
  assert.ok(ROOM.HP.includes(ROOM.DEFAULTS.hp));
});

for (const [name, map] of [['CARGO CAGE', CARGO], ['COACH SHED', COACH]]) {
  test(`${name}: boxes with unit, square, right-handed axes and two spawn barriers`, () => {
    assert.equal(map.map_name, name);
    assert.equal(map.barriers.length, 2);
    assert.ok(map.boxes.length > 50);
    for (const b of [...map.boxes, ...map.barriers]) {
      assert.equal(b.c.length, 3);
      for (const h of b.h) assert.ok(h > 0);
      for (const a of [b.ax, b.ay, b.az]) assert.ok(Math.abs(Math.hypot(...a) - 1) < 1e-6);
      assert.ok(Math.abs(dot(b.ax, b.ay)) < 1e-6 && Math.abs(dot(b.ay, b.az)) < 1e-6 && Math.abs(dot(b.az, b.ax)) < 1e-6);
      const z = cross(b.ax, b.ay);
      assert.ok(Math.abs(dot(z, b.az) - 1) < 1e-6);
    }
    assert.equal(map.map_rect.length, 4);
    assert.equal(map.spawn_a.length, 3);
    assert.equal(map.spawn_b.length, 3);
    // what a round's last circle reads (rules.js)
    assert.ok(map.constants.HX > 10 && map.constants.HZ > 10);
    assert.equal(map.zone_center.length, 3);
    assert.ok(map.obstacles.length > 10);
    for (const o of map.obstacles) assert.ok(o.length === 4 && o[2] > 0 && o[3] > 0);
  });
}

test('hit zones: the three stances, a head on each, every shape a head, body or limb', () => {
  assert.deepEqual(Object.keys(HIT.stances), ['STAND', 'CROUCH', 'PRONE']);
  for (const [name, s] of Object.entries(HIT.stances)) {
    assert.ok(s.shapes.length >= 10, name);
    assert.equal(s.shapes.filter((h) => h.zone === 'head').length, 1, name);
    for (const h of s.shapes) {
      assert.ok(['head', 'body', 'limb'].includes(h.zone), `${name} ${h.key}`);
      assert.ok(h.r > 0 && h.r < 0.5, `${name} ${h.key}`);
      for (const p of [...h.a, ...h.b]) assert.ok(Number.isFinite(p));
    }
    assert.ok(s.capsule_height > 0 && s.capsule_radius > 0 && s.eye_height > 0, name);
  }
  const heads = ['STAND', 'CROUCH', 'PRONE'].map((k) => HIT.stances[k].head[1]);
  assert.ok(heads[0] > heads[1] && heads[1] > heads[2], 'the head drops with the stance');
});

test('a crouching man kneels: all of him from the hips up is low, his legs reach his feet', () => {
  const s = HIT.stances.CROUCH, up = HIT.stances.STAND, of = (key, from = s) => from.shapes.find((h) => h.key === key);
  const far = (a, b) => Math.hypot(a[0] - b[0], a[1] - b[1], a[2] - b[2]);
  const top = s.head[1] + of('head').r, standing = up.head[1] + of('head').r;
  assert.ok(top / standing > 0.64 && top / standing < 0.69, `his head's top ${top.toFixed(3)} m, two thirds of standing`);
  assert.ok(Math.abs(of('hips').a[1] - 0.365) < 0.002, 'the hips');
  for (const side of ['l', 'r']) {
    const thigh = of(`thigh_${side}`), calf = of(`calf_${side}`), foot = of(`foot_${side}`);
    assert.ok(far(thigh.a, of('hips')[side === 'l' ? 'a' : 'b']) < 0.001 && far(thigh.b, calf.a) < 0.001 && far(calf.b, foot.a) < 0.001,
      `the ${side} leg hangs together`);
    for (const bone of [thigh, calf]) {
      const same = of(bone.key, up);
      assert.ok(Math.abs(far(bone.a, bone.b) - far(same.a, same.b)) < 0.001, `${bone.key} is as long as standing`);
    }
    assert.ok(calf.a[1] > calf.r, `the ${side} knee is over the floor`);
  }
  assert.ok(s.eye_height > top - 0.1, 'the eye stays: he looks over what he looked over');
});
