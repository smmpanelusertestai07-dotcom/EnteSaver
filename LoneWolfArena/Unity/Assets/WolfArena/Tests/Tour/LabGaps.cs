// The qa lane (STEP 3): what the thumb model (Thumb.cs, tests/thumb.gd) and AIM LAB (AimLab.cs, tests/aim_lab.gd; pin
// 0f78631) need from the rest of the game (as TourGaps for the harness's runs): the guns and their numbers, the aim
// assist, the shots and the hits, the bot's stance and its velocity, the HUD's processing, and the player placed without
// the rest of a round's reset. The tours lane (STEP 1) put main's members in the places of the stubs of the lanes main
// has (combat, hud2) and Player.Place in PlacePlayer's; a member the game keeps to itself is reached by its name, as
// the Godot lab reaches it (TourGaps.cs ByName). What main does not have yet is still a stub, named after its Godot
// counterpart and marked with the lane that brings it: the integration pass puts the lane's member in its place (and
// deletes the stub). A stub that throws stops the lab there with a SCRIPT ERROR naming the lane: AIM LAB can only
// measure once those lanes are in.
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game;
using WolfArena.UI.Hud;

namespace WolfArena.Tour.Tests
{
    public static class LabGaps
    {
        // ------------------------------------------------------------------ the guns

        /// <summary>Weapons.PICKABLE: the guns a player can pick.</summary>
        public static IEnumerable<string> Pickable() => Weapons.PICKABLE;

        /// <summary>Weapons.DEFAULT_PICK.</summary>
        public const string DEFAULT_PICK = Weapons.DEFAULT_PICK;

        /// <summary>Weapons.DEFS.has(id).</summary>
        public static bool IsWeapon(string id) => id != null && Weapons.DEFS.ContainsKey(id);

        /// <summary>Weapons.DEFS.keys(), in their order (Weapons.DEF_ORDER).</summary>
        public static IEnumerable<string> WeaponIds() => Weapons.DEF_ORDER;

        /// <summary>p.weapon().def.auto.</summary>
        public static bool GunAuto(Player p) => p.Weapon().Def.Auto;

        /// <summary>p.weapon().def.interval (s between shots).</summary>
        public static double GunInterval(Player p) => p.Weapon().Def.Interval;

        /// <summary>
        /// _theory's numbers of the gun in hand at distance `d` on `zone` ("body", "head"): Weapons.damage_at(def,
        /// def.damage, d), Weapons.zone_mult(def, zone, d), Weapons.pen_mult(def, zone), the armour's cut
        /// (HELMET_REDUCTION on the head, VEST_REDUCTION on the body) and def's pellets, mag, interval and reload.
        /// </summary>
        public static void GunTheory(Player p, double d, string zone, out double damageAt, out double zoneMult, out double penMult,
            out double cut, out long pellets, out long mag, out double interval, out double reload)
        {
            WeaponDef def = p.Weapon().Def;
            damageAt = Weapons.DamageAt(def, def.Damage, d);
            zoneMult = Weapons.ZoneMult(def, zone, d);
            penMult = Weapons.PenMult(def, zone);
            cut = zone == "head" ? Weapons.HELMET_REDUCTION : Weapons.VEST_REDUCTION;
            pellets = def.Pellets;
            mag = def.Mag;
            interval = def.Interval;
            reload = def.Reload;
        }

        /// <summary>Weapons.move_mult(b.weapon().def): the gun's share of the run's speed.</summary>
        public static double MoveMult(IFighterView f) => Weapons.MoveMult(TourGaps.Fighter(f).Weapon().Def);

        /// <summary>
        /// _ready_press: the last climb gone (p.recoil_pitch = 0, p.recoil_yaw = 0) and the gun full and cool
        /// (w.cancel_reload(), ammo = def.mag, cooldown 0, since_shot 99, bloom 0, burst 0).
        /// </summary>
        public static void ReadyGun(Player p)
        {
            p.Recoil.Pitch = 0.0;
            p.Recoil.Yaw = 0.0;
            WeaponState w = p.Weapon();
            w.CancelReload();
            w.Ammo = w.Def.Mag;
            w.Cooldown = 0.0;
            w.SinceShot = 99.0;
            w.Bloom = 0.0;
            w.Burst = 0;
        }

        /// <summary>p.rng.seed = seed: the gun's spread's numbers (and the recoil's), the fighter's own generator
        /// (FighterBase's rng, which it keeps to itself: by its name). Godot's seed is the int's 64 bits.</summary>
        public static void SeedSpread(Player p, long seed)
        {
            rngField ??= ByName.Field(typeof(FighterBase), "rng", typeof(Pcg32));
            ((Pcg32)rngField.GetValue(p)).Seed = unchecked((ulong)seed);
        }

        static FieldInfo rngField;

        /// <summary>p._punch (degrees): the kick the camera draws (the player's recoil).</summary>
        public static double Punch(Player p) => p.Recoil.Punch;

        /// <summary>arena._apply_pick(id): both fighters take the prep's pick (the arena's own, private: by its
        /// name).</summary>
        public static void ApplyPick(Arena arena, string id)
        {
            applyPick ??= ByName.Method<Action<Arena, string>>(typeof(Arena), "ApplyPick", typeof(string));
            applyPick(arena, id);
        }

        static Action<Arena, string> applyPick;

        // ------------------------------------------------------------------ the aim assist

        /// <summary>p.assist_on (the setting's "on": the default settings; "off": FULL MANUAL).</summary>
        public static bool AssistOn(Player p) => p.AssistOn;

        /// <summary>p._assist_active(): the assist works now (on, a target near the crosshair).</summary>
        public static bool AssistActive(Player p) => p.AssistActive();

        /// <summary>p._assist_strength(): the gun's assist.</summary>
        public static double AssistStrength(Player p) => p.AssistStrength();

        // ------------------------------------------------------------------ the player

        /// <summary>p.global_position = pos; p.velocity = ZERO (Unity space, the arena's own): Player.Place, the body
        /// moved outside a tick and the rest of the player as it was (its look, stance, hands and camera);
        /// Player.ResetForRound would set those too.</summary>
        public static void PlacePlayer(Player p, Vector3 pos) => p.Place(pos);

        // ------------------------------------------------------------------ the target

        /// <summary>b.set_stance(CROUCH or STAND, true): instantly (no stance lock). TODO(brain): the fighter's
        /// set_stance, which main's bot does not have (nothing to do when the bot already stands so).</summary>
        public static void SetBotStance(Bot b, bool crouch)
        {
            if (b.Motion.Stance == (crouch ? Stance.Crouch : Stance.Stand))
                return;
            throw Missing("brain", "Fighter.set_stance(s, instant)");
        }

        /// <summary>b.velocity.x / .z = vx / vz (Godot space): a strafing target's run, a standing one's 0: the bot's
        /// movement state (FighterBase's motion, which it keeps to itself: by its name), its fall (y) as it was. The next
        /// tick's FighterMotion.Step eases it as fighter.gd's _physics_process does (frozen: toward 0 by 38 m/s a
        /// second on the floor), then moves the body.</summary>
        public static void SetBotVelocity(Bot b, double vx, double vz)
        {
            motionField ??= ByName.Field(typeof(FighterBase), "motion", typeof(FighterMotionState));
            var m = (FighterMotionState)motionField.GetValue(b);
            m.Velocity = new GVec3((float)vx, m.Velocity.y, (float)vz);
            motionField.SetValue(b, m);
        }

        static FieldInfo motionField;

        // ------------------------------------------------------------------ the HUD

        /// <summary>
        /// hud.process_mode = DISABLED (its stick would reset move_dir): the HUD's component switched off (no frame, no
        /// fingers). An arena made without a HUD has the temporary touch driver, which moves the player from its own
        /// stick: it is switched off instead.
        /// </summary>
        public static void StopHud(Arena arena)
        {
            if (arena.Hud is HUD hud)
            {
                hud.enabled = false;
                return;
            }
            if (arena.Hud != null)
                throw new InvalidOperationException("WolfArena: the arena's HUD is a " + arena.Hud.GetType().Name
                    + ", not the game's HUD (Tests/Tour/LabGaps.cs StopHud)");
            TourGaps.StopTouchDriver();
        }

        // ------------------------------------------------------------------ the round's clock

        /// <summary>
        /// arena.set(name, value) for the round's clock (_ready_press: elapsed 1.0, time_left 100.0: the round goes on, no
        /// zone, no clock): by name, as Godot's set() is (the base's Arena keeps their setters to itself). False when the
        /// arena has no such property.
        /// </summary>
        public static bool SetByName(object target, string name, object value)
        {
            PropertyInfo prop = target.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            MethodInfo set = prop?.GetSetMethod(true);
            if (set == null)
                return false;
            set.Invoke(target, new[] { value });
            return true;
        }

        static NotSupportedException Missing(string lane, string what) =>
            new NotSupportedException("WolfArena: " + what + " comes with the " + lane + " lane (TODO(" + lane
                + ") in Tests/Tour/LabGaps.cs)");
    }
}
