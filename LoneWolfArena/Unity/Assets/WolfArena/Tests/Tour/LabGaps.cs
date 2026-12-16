// The qa lane (STEP 3): what the thumb model (Thumb.cs, tests/thumb.gd) and AIM LAB (AimLab.cs, tests/aim_lab.gd; pin
// 0f78631) need from parts of the game that other lanes bring and that are not in this lane's base yet (as TourGaps for
// the harness's runs): the guns and their numbers, the aim assist, the shots and the hits (combat), the bot's stance and
// its velocity (combat, brain), the HUD's processing (hud2); and the player placed without the rest of a round's reset
// (PlacePlayer: a Player.Place, TODO(integration)). Each is named after its Godot counterpart and marked with
// the lane that brings it: the integration pass puts the lane's member in its place (and deletes the stub). A stub that
// throws stops the lab there with a SCRIPT ERROR naming the lane: AIM LAB can only measure once those lanes are in.
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Tour.Tests
{
    public static class LabGaps
    {
        // ------------------------------------------------------------------ the guns, TODO(combat)

        /// <summary>Weapons.PICKABLE: the guns a player can pick (the data lane's table, as the combat lane's Weapons
        /// reads it).</summary>
        public static IEnumerable<string> Pickable() => SaveTables.PICKABLE;

        /// <summary>Weapons.DEFAULT_PICK.</summary>
        public const string DEFAULT_PICK = SaveTables.DEFAULT_PICK;

        /// <summary>Weapons.DEFS.has(id). TODO(combat): the combat lane's Weapons.DEFS; until it is in, the weapon ids
        /// the match protocol names (MatchProtocol.WeaponIds: weapons.gd's DEFS keys in their order, PICKABLE then the
        /// sidearm and the fists), so that the lab's refusals run in this base.</summary>
        public static bool IsWeapon(string id) => id != null && MatchProtocol.WeaponIds.Contains(id);

        /// <summary>Weapons.DEFS.keys(), in their order. TODO(combat): the combat lane's Weapons.DEFS
        /// (MatchProtocol.WeaponIds until then, as IsWeapon).</summary>
        public static IEnumerable<string> WeaponIds() => MatchProtocol.WeaponIds;

        /// <summary>p.weapon().def.auto. TODO(combat): the gun in hand's def.</summary>
        public static bool GunAuto(Player p) => throw Missing("combat", "WeaponState.def.auto");

        /// <summary>p.weapon().def.interval (s between shots). TODO(combat): the gun in hand's def.</summary>
        public static double GunInterval(Player p) => throw Missing("combat", "WeaponState.def.interval");

        /// <summary>
        /// _theory's numbers of the gun in hand at distance `d` on `zone` ("body", "head"): Weapons.damage_at(def,
        /// def.damage, d), Weapons.zone_mult(def, zone, d), Weapons.pen_mult(def, zone), the armour's cut
        /// (HELMET_REDUCTION on the head, VEST_REDUCTION on the body) and def's pellets, mag, interval and reload.
        /// TODO(combat): the combat lane's Weapons.
        /// </summary>
        public static void GunTheory(Player p, double d, string zone, out double damageAt, out double zoneMult, out double penMult,
            out double cut, out long pellets, out long mag, out double interval, out double reload) =>
            throw Missing("combat", "Weapons.damage_at(), zone_mult(), pen_mult() and the armour's reductions");

        /// <summary>Weapons.move_mult(b.weapon().def): the gun's share of the run's speed. TODO(combat).</summary>
        public static double MoveMult(IFighterView f) => throw Missing("combat", "Weapons.move_mult()");

        /// <summary>
        /// _ready_press: the gun full and cool (w.cancel_reload(), ammo = def.mag, cooldown 0, since_shot 99, bloom 0,
        /// burst 0) and the last climb gone (p.recoil_pitch = 0, p.recoil_yaw = 0). TODO(combat): the WeaponState and the
        /// player's recoil.
        /// </summary>
        public static void ReadyGun(Player p) => throw Missing("combat", "WeaponState (ammo, cooldown, bloom ...) and the recoil");

        /// <summary>p.rng.seed = seed: the gun's spread's numbers. TODO(combat): Player.rng.</summary>
        public static void SeedSpread(Player p, long seed) => throw Missing("combat", "Player.rng (the spread)");

        /// <summary>p._punch (degrees): the kick the camera draws. TODO(combat): the player's recoil (main:
        /// p.Recoil.Punch); it throws, as TourGaps.RecoilPitch (a lab with no kick would measure as if none came).</summary>
        public static double Punch(Player p) => throw Missing("combat", "Player._punch");

        /// <summary>arena._apply_pick(id): both fighters take the prep's pick. TODO(combat): the arena's pick.</summary>
        public static void ApplyPick(Arena arena, string id) => throw Missing("combat", "arena._apply_pick()");

        // ------------------------------------------------------------------ the aim assist, TODO(combat)

        /// <summary>p.assist_on (the setting's "on": the default settings; "off": FULL MANUAL). TODO(combat).</summary>
        public static bool AssistOn(Player p) => throw Missing("combat", "Player.assist_on");

        /// <summary>p._assist_active(): the assist works now (on, a target near the crosshair). TODO(combat).</summary>
        public static bool AssistActive(Player p) => throw Missing("combat", "Player._assist_active()");

        /// <summary>p._assist_strength(): the gun's assist. TODO(combat).</summary>
        public static double AssistStrength(Player p) => throw Missing("combat", "Player._assist_strength()");

        // ------------------------------------------------------------------ the player

        /// <summary>p.global_position = pos; p.velocity = ZERO (Unity space, the arena's own): the body moved outside a
        /// tick and the rest of the player as it was (its look, stance, hands and camera), as Bot.Place does for the bot;
        /// Player.ResetForRound would set those too. TODO(integration): a Player.Place of the game's in its place (main has
        /// none yet); until then the player's motion state is set by its field's name, and a renamed field stops the lab
        /// here.</summary>
        public static void PlacePlayer(Player p, Vector3 pos)
        {
            FieldInfo field = typeof(Player).GetField(MOTION_FIELD, BindingFlags.Instance | BindingFlags.NonPublic);
            if (field == null || field.FieldType != typeof(FighterMotionState))
                throw new InvalidOperationException("WolfArena: the player has no field " + MOTION_FIELD
                    + " to place it by (Tests/Tour/LabGaps.cs PlacePlayer)");
            var motion = (FighterMotionState)field.GetValue(p);
            motion.Position = GodotSpace.ToGodot(pos);
            motion.Velocity = new GVec3(0f, 0f, 0f);
            field.SetValue(p, motion);
            p.transform.localPosition = GodotSpace.ToUnity(motion.Position);
        }

        /// <summary>The player's (FighterBase's on main) movement state.</summary>
        const string MOTION_FIELD = "motion";

        // ------------------------------------------------------------------ the target

        /// <summary>b.set_stance(CROUCH or STAND, true): instantly (no stance lock). TODO(combat): the fighter's
        /// set_stance (nothing to do when the bot already stands so).</summary>
        public static void SetBotStance(Bot b, bool crouch)
        {
            if (b.Motion.Stance == (crouch ? Stance.Crouch : Stance.Stand))
                return;
            throw Missing("combat", "Fighter.set_stance(s, instant)");
        }

        /// <summary>b.velocity.x / .z = vx / vz (Godot space): a strafing target's run, a standing one's 0. TODO(brain):
        /// the bot's velocity as its CharacterBody3D's (the brain lane's Bot moves it).</summary>
        public static void SetBotVelocity(Bot b, double vx, double vz) => throw Missing("brain", "the bot's velocity");

        // ------------------------------------------------------------------ the HUD, TODO(hud2)

        /// <summary>
        /// hud.process_mode = DISABLED (its stick would reset move_dir). This base has no HUD: the arena's temporary touch
        /// driver, which moves the player from its own stick, is switched off instead. TODO(hud2): the HUD's processing.
        /// </summary>
        public static void StopHud(Arena arena)
        {
            if (arena.Hud != null)
                throw Missing("hud2", "the HUD's process_mode");
            foreach (TempTouchDriver driver in UnityEngine.Object.FindObjectsByType<TempTouchDriver>(FindObjectsSortMode.None))
                driver.enabled = false;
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
