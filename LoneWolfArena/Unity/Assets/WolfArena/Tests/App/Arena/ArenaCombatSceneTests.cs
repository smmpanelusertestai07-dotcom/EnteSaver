// Combat lane STEP 2: the player's shots at the TRAINING GROUND's target dummy in the Arena scene's own frame loop.
using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// PlayMode (unity/combat STEP 2): in the TRAINING GROUND, a shot of the M4A1 (the default pick) through its sight on
    /// the target dummy's chest, 8 to 14 m away (dummy_spot()), takes Godot's 29: damage_at 54 (no falloff before 45.1
    /// m) x zone_mult 1 x pen_mult 1.08 through the level 2 vest's 0.5, in whole points (Goldens/Combat/combat.json's
    /// rows). The dummy's HP never drops there (arena.gd: endless_hp, "TARGET DUMMY: IT NEVER GOES DOWN"): the hit is
    /// reported (hit_landed), counted on both sides and the dummy flinches (play_hit). Without the endless HP (the
    /// switch Godot's own aim checks turn off, autotest.gd) the same shot takes the 29 off its 200 HP.
    /// </summary>
    public class ArenaCombatSceneTests
    {
        const double GodotBodyHit = 29.0;

        ArenaEntry entry;

        readonly struct Hit
        {
            public readonly IFighterView Target;
            public readonly float Amount;
            public readonly bool Head, Killed;

            public Hit(IFighterView target, float amount, bool head, bool killed)
            {
                Target = target;
                Amount = amount;
                Head = head;
                Killed = killed;
            }
        }

        IEnumerator LoadTheArenaScene()
        {
            yield return SceneManager.LoadSceneAsync(SceneNames.Arena, LoadSceneMode.Single);
            float until = Time.realtimeSinceStartup + 10f;
            while (true)
            {
                entry = Object.FindAnyObjectByType<ArenaEntry>();
                if (entry != null && entry.Arena != null)
                    break;
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), "ArenaEntry builds the TRAINING GROUND");
                yield return null;
            }
        }

        // The aim that puts the camera's crosshair line on `target` (the recoil's climb and sideways part counted).
        static void AimAt(Player p, Vector3 target)
        {
            p.Rig.CameraRay(out Vector3 camera, out _);
            Vector3 d = (target - camera).normalized;
            p.AimYaw = Math.Atan2(-d.x, d.z) - p.Recoil.Yaw * Math.PI / 180.0;
            p.AimPitch = Math.Asin(Math.Max(-1f, Math.Min(1f, d.y))) - p.Recoil.Pitch * Math.PI / 180.0;
            p.ForgetAimHold();
        }

        // Aims at the dummy's chest for a few fixed steps (the camera follows the aim), then holds FIRE until one shot
        // went off and lets go.
        static IEnumerator OneShotAtTheChest(Player player, Bot dummy)
        {
            for (int i = 0; i < 8; i++)
            {
                AimAt(player, dummy.ChestPosition());
                yield return new WaitForFixedUpdate();
            }
            AimAt(player, dummy.ChestPosition());
            int shots = player.Stats.Shots;
            player.SetFiring(true);
            for (int i = 0; i < 30 && player.Stats.Shots == shots; i++)
                yield return new WaitForFixedUpdate();
            player.SetFiring(false);
            Assert.That(player.Stats.Shots, Is.EqualTo(shots + 1), "one shot went off");
        }

        [UnityTest]
        public IEnumerator AShotAtTheDummyTakesGodotsDamage()
        {
            yield return LoadTheArenaScene();
            Arena arena = entry.Arena;
            Player player = arena.Player;
            Bot dummy = arena.Bot;
            Assert.That(arena.Practice, Is.True, "the TRAINING GROUND");
            float until = Time.realtimeSinceStartup + 30f;
            while (!arena.NavReady && Time.realtimeSinceStartup < until)
                yield return null;
            Assert.That(arena.NavReady, Is.True, "the navigation baked within 30 s (dummy_spot() stands the dummy on it)");
            arena.PrepLeft = 0.5 * FighterMotion.Dt;
            for (int i = 0; i < 10 && arena.Phase == ArenaPhase.Prep; i++)
                yield return new WaitForFixedUpdate();
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight));
            for (int i = 0; i < 10; i++)
                yield return new WaitForFixedUpdate();
            Assert.That(dummy.EndlessHp, Is.True, "practice: endless_hp");
            Assert.That(player.HoldFire, Is.False, "the player may fire");

            // the M4A1 in hand whatever the last pick was, drawn; its sight up
            player.SetLoadout(Weapons.DEFAULT_PICK);
            Assert.That(Weapons.DEFAULT_PICK, Is.EqualTo("ar"));
            for (int i = 0; i < 30; i++)
                yield return new WaitForFixedUpdate();
            player.ToggleAds();
            Assert.That(player.Ads, Is.True);
            for (int i = 0; i < 40; i++)
            {
                AimAt(player, dummy.ChestPosition());          // (the camera eases in to the sight meanwhile)
                yield return new WaitForFixedUpdate();
            }
            float dist = Vector3.Distance(player.transform.position, dummy.transform.position);
            Assert.That(dist, Is.InRange(7f, 15f), "dummy_spot(): 8 to 14 m ahead");
            WeaponDef ar = Weapons.DEFS["ar"];
            double want = FighterRules.HitPoints(Weapons.DamageAt(ar, ar.Damage, dist) * Weapons.ZoneMult(ar, "body", dist)
                * Weapons.PenMult(ar, "body"), "body");
            Assert.That(want, Is.EqualTo(GodotBodyHit), "the rules give Godot's body hit");

            var hits = new List<Hit>();
            player.HitLanded += (target, amount, head, pos, killed) => hits.Add(new Hit(target, amount, head, killed));
            int reacts = dummy.HitReacts;
            double taken = dummy.Stats.Taken;
            yield return OneShotAtTheChest(player, dummy);
            Assert.That(hits, Has.Count.EqualTo(1), "hit_landed once: a body hit");
            Assert.That(hits[0].Target, Is.SameAs(dummy));
            Assert.That(hits[0].Amount, Is.EqualTo((float)GodotBodyHit), "Godot's 29");
            Assert.That(hits[0].Head, Is.False);
            Assert.That(hits[0].Killed, Is.False);
            Assert.That(dummy.Stats.Taken - taken, Is.EqualTo(GodotBodyHit), "the dummy counts it taken");
            Assert.That(dummy.HpValue, Is.EqualTo(FighterRules.MAX_HP), "IT NEVER GOES DOWN: its HP stays");
            Assert.That(dummy.HitReacts, Is.EqualTo(reacts + 1), "it flinches (play_hit)");
            Assert.That(player.Stats.Hits, Is.EqualTo(1));
            Assert.That(player.Stats.Damage, Is.EqualTo(GodotBodyHit));

            // without the endless HP the same shot takes the 29 off its HP
            dummy.EndlessHp = false;
            for (int i = 0; i < 30; i++)
                yield return new WaitForFixedUpdate();          // the gun's interval, the climb eases back
            yield return OneShotAtTheChest(player, dummy);
            Assert.That(hits, Has.Count.EqualTo(2));
            Assert.That(hits[1].Amount, Is.EqualTo((float)GodotBodyHit), "Godot's 29 again");
            Assert.That(hits[1].Head, Is.False);
            Assert.That(dummy.HpValue, Is.EqualTo(FighterRules.MAX_HP - GodotBodyHit), "200 - 29");
            Assert.That(dummy.Hp, Is.EqualTo(171f), "the HUD's number");
            Assert.That(dummy.LastAttacker, Is.SameAs(player));
            Assert.That(dummy.IsAlive, Is.True);
            Assert.That(dummy.Stats.Taken - taken, Is.EqualTo(2 * GodotBodyHit));
            Assert.That(player.Stats.Damage, Is.EqualTo(2 * GodotBodyHit));
        }
    }
}
