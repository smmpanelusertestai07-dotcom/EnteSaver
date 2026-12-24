// Combat lane: the engine-free rules of scripts/fighter.gd's combat half on main (041233d; the file's last commit
// 65f9cbc): its combat constants, hit_points(), armor_mult(), current_spread(), horizontal_speed(), the hit zones'
// table (HITBOX_DEFS) and whiz_point(); and CombatGuard, the Guard the combat's masked numbers use. The fighter itself
// (take_damage, die, the shots) is Scripts/Game/Fighters/FighterBase.cs. Golden: Goldens/Combat/combat.json; tests:
// Tests/Core.Rules/Combat/WeaponsGoldenTests.cs, WeaponsTests.cs. Lane sp-zones: the zones' places on the bones
// (_update_hitboxes: PlaceZone) and the capsules' heights (_build_hitboxes: ZoneHeight), checked against
// Goldens/Combat/zones.json (make_zones.gd) and combat.json's skeleton (Tests/Core.Rules/Combat/ZonePlaceGoldenTests.cs).
using System;
using System.Collections.Generic;
using WolfArena.Core;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Core.Rules.Combat
{
    /// <summary>One of fighter.gd HITBOX_DEFS: zone, end A, end B ("" = a sphere at A), radius, extension past B (m).</summary>
    public readonly struct HitboxDef
    {
        public readonly string Key, Zone, BoneA, BoneB;
        public readonly double Radius, Extend;

        public HitboxDef(string key, string zone, string boneA, string boneB, double radius, double extend)
        {
            Key = key;
            Zone = zone;
            BoneA = boneA;
            BoneB = boneB;
            Radius = radius;
            Extend = extend;
        }

        public bool Sphere => BoneB == "";
    }

    /// <summary>fighter.gd's combat numbers and the rules that need no engine.</summary>
    public static class FighterRules
    {
        public const double MAX_HP = 200.0;
        public const double HEAL_WINDUP = 1.0;
        public const double HEAL_RATE = 25.0;          // HP/s after the wind-up
        public const double HEAL_AMOUNT = 75.0;
        public const double HEAL_TIME = HEAL_WINDUP + HEAL_AMOUNT / HEAL_RATE;
        public const double MELEE_RANGE = 2.0;
        /// A shot's way from the gun to the point under the crosshair is checked against the map and the walls alone; true: a
        /// fighter in it stops the shot too, as in the Godot game (the match server's combat.js has the same switch).
        public const bool COVER_RAY_MEETS_FIGHTERS = false;
        public const double THROW_RELEASE = 0.43;      // s from the throw input to the grenade leaving the hand
        public const int START_MEDKITS = 2;            // the items every round starts with (2 med kits, 2 walls, a grenade)
        public const int START_SHIELDS = 2;
        public const int START_GRENADES = 1;
        public const double KNOCK_HP = 100.0;
        public const double BLEED_S = 30.0;
        public const double REVIVE_S = 5.0;
        public const double REVIVE_HP = 50.0;
        public const double REVIVE_RANGE = 2.0;
        /// <summary>is_firing_recently(): a shot in the last this many seconds slows the fighter (fire_move).</summary>
        public const double FIRING_RECENTLY_S = 0.2;

        /// <summary>
        /// The head's hit zone: a sphere of HEAD_RADIUS (the aim's head band too) HEAD_LIFT m above the head bone along
        /// the head's up, fitted to the head the mesh has.
        /// </summary>
        public const double HEAD_RADIUS = 0.12;
        public const double HEAD_LIFT = 0.025;

        /// <summary>
        /// HITBOX_DEFS, in their order: "a sphere on the head and capsules along the bones (torso, shoulders, hips, arms
        /// with the hands, legs with the feet), so a shot that lands on any visible part of the body counts". Zones:
        /// "head", "body" (the arms too) and "limb" (legs and feet).
        /// </summary>
        public static readonly IReadOnlyList<HitboxDef> HITBOX_DEFS = new[]
        {
            new HitboxDef("head", "head", "head", "", HEAD_RADIUS, 0.0),
            new HitboxDef("neck", "body", "neck", "head", 0.075, 0.0),
            new HitboxDef("chest", "body", "spine2", "spine3", 0.18, 0.0),
            new HitboxDef("belly", "body", "spine1", "pelvis", 0.165, 0.0),
            new HitboxDef("shoulders", "body", "upperarm_l", "upperarm_r", 0.085, 0.0),
            new HitboxDef("hips", "body", "thigh_l", "thigh_r", 0.12, 0.0),
            new HitboxDef("upperarm_l", "body", "upperarm_l", "lowerarm_l", 0.062, 0.0),
            new HitboxDef("upperarm_r", "body", "upperarm_r", "lowerarm_r", 0.062, 0.0),
            new HitboxDef("forearm_l", "body", "lowerarm_l", "hand_l", 0.052, 0.09),
            new HitboxDef("forearm_r", "body", "lowerarm_r", "hand_r", 0.052, 0.09),
            new HitboxDef("thigh_l", "limb", "thigh_l", "calf_l", 0.088, 0.0),
            new HitboxDef("thigh_r", "limb", "thigh_r", "calf_r", 0.088, 0.0),
            new HitboxDef("calf_l", "limb", "calf_l", "foot_l", 0.066, 0.0),
            new HitboxDef("calf_r", "limb", "calf_r", "foot_r", 0.066, 0.0),
            new HitboxDef("foot_l", "limb", "foot_l", "ball_l", 0.055, 0.06),
            new HitboxDef("foot_r", "limb", "foot_r", "ball_r", 0.055, 0.06),
        };

        /// <summary>
        /// fighter.gd _build_hitboxes(): a capsule's height (its whole length with the caps) from the distance between its
        /// two bones when the zones are built ("bone lengths are constant: the capsule is sized once from the current
        /// pose"): that distance, the extension past B and twice the radius, added in GDScript's doubles and kept as the
        /// shape's float32. (The head's sphere has none.)
        /// </summary>
        public static float ZoneHeight(in HitboxDef def, float boneDistance) =>
            (float)(boneDistance + def.Extend + 2.0 * def.Radius);

        /// <summary>
        /// fighter.gd _update_hitboxes() for one zone, in Godot's float32: where `def` goes on the bones at `a` (its end A)
        /// and `b` (its end B; not read for a sphere), `headUp` being the head's up (model.head_up()). A sphere sits on A,
        /// the head's HEAD_LIFT along the head's up over it; a capsule runs along its local Y (`axis`, a unit vector) from
        /// A to `Extend` past B, its middle the centre. False when the zone keeps the turn it has (`axis` not set): a
        /// sphere, and a capsule whose bones are closer than 1 mm (then on A).
        /// </summary>
        public static bool PlaceZone(in HitboxDef def, GVec3 a, GVec3 b, GVec3 headUp, out GVec3 centre, out GVec3 axis)
        {
            axis = GVec3.ZERO;
            if (def.Sphere)
            {
                centre = def.Key == "head" ? a + headUp * (float)HEAD_LIFT : a;
                return false;
            }
            GVec3 along = b - a;
            float length = along.Length();
            if (length < 0.001)
            {
                centre = a;
                return false;
            }
            along /= length;
            b += along * (float)def.Extend;
            centre = (a + b) * 0.5f;
            axis = along;
            return true;
        }

        /// <summary>
        /// armor_mult(zone): the share of a hit's damage that gets through the level 2 helmet and vest both fighters wear
        /// every round (read from the constants).
        /// </summary>
        public static double ArmorMult(string zone) =>
            Weapons.AfterArmor(1.0, zone, Weapons.VEST_REDUCTION, Weapons.HELMET_REDUCTION);

        /// <summary>
        /// hit_points(amount, zone) with this armour share (`armorMult`): what a hit of `amount` (before armour) takes,
        /// a bullet, pellet, punch or frag in whole points (roundf), so the numbers shown add up to the HP lost; the zone
        /// and falls keep their fractions.
        /// </summary>
        public static double HitPoints(double amount, string zone, double armorMult)
        {
            double dmg = amount * armorMult;
            return zone == "zone" || zone == "fall" ? dmg : GMath.Roundf(dmg);
        }

        /// <summary>hit_points(amount, zone) through the level 2 armour (ArmorMult).</summary>
        public static double HitPoints(double amount, string zone) => HitPoints(amount, zone, ArmorMult(zone));

        /// <summary>horizontal_speed(): Vector2(velocity.x, velocity.z).length(), in float32 as Godot's.</summary>
        public static double HorizontalSpeed(GVec3 velocity) => new GVec2(velocity.x, velocity.z).Length();

        /// <summary>
        /// fighter.gd current_spread() (degrees) of weapon `d` with `bloom`: the sight's or the hip's cone, + spread_move
        /// at the run's speed (horizontal_speed / RUN_SPEED, up to 1), + spread_air off the floor, x 0.75 crouched, x 0.6
        /// prone, + the bloom.
        /// </summary>
        public static double CurrentSpread(WeaponDef d, double bloom, bool ads, double horizontalSpeed, bool onFloor, Stance stance)
        {
            double s = ads ? d.SpreadAds : d.SpreadHip;
            s += d.SpreadMove * GMath.Clampf(horizontalSpeed / FighterMotion.RUN_SPEED, 0.0, 1.0);
            if (!onFloor)
                s += d.SpreadAir;
            if (stance == Stance.Crouch)
                s *= 0.75;
            else if (stance == Stance.Prone)
                s *= 0.6;
            return s + bloom;
        }

        /// <summary>
        /// whiz_point(head, from, dir): where a shot from `from` along `dir` (unit) passes a head close enough to be heard
        /// (0.25 to 1.5 m beside it, at least 2 m down the barrel); false when it does not.
        /// </summary>
        public static bool WhizPoint(GVec3 head, GVec3 from, GVec3 dir, out GVec3 at)
        {
            at = default;
            double along = (head - from).Dot(dir);
            if (along < 2.0)
                return false;
            GVec3 closest = from + dir * (float)along;
            double d = closest.DistanceTo(head);
            if (d <= 1.5 && d > 0.25)
            {
                at = closest;
                return true;
            }
            return false;
        }
    }

    /// <summary>
    /// The Guard the combat's masked numbers (HP, ammo, the items: SecureNum) use: Services' IGuardLink, the game's Guard
    /// autoload (WolfArena.Save.Guard), which the App's data step registers before any scene (DataStart), so every
    /// fighter and weapon of a match has it from its start (a number keeps the Guard it was made with). Without one, a
    /// test's world that starts no data step, a stand-in that keeps each number unmasked, in the same thousandths, so
    /// the numbers read back as Godot's do; never in the game (Godot always has its Guard): a built game's fighter made
    /// without one reports it as an error (FighterBase).
    /// </summary>
    public static class CombatGuard
    {
        static readonly IGuardLink Unmasked = new UnmaskedGuard();

        public static IGuardLink Current => Services.TryGet<IGuardLink>(out var guard) ? guard : Unmasked;

        /// <summary>Whether Current is a real Guard (Services holds an IGuardLink), not the tests' unmasked stand-in.</summary>
        public static bool Masked => Services.TryGet<IGuardLink>(out _);

        sealed class UnmaskedGuard : IGuardLink
        {
            public long NextMask() => 0;
            public long Checksum(long raw, long mask) => 0;
            public void Flag(string reason)
            {
            }
        }
    }
}
