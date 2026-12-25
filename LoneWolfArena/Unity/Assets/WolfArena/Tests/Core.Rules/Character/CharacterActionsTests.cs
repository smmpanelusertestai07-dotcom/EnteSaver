// Chars lane, tests only: character_model.gd's actions on the locomotion (CharacterLocomotion): both hands on the gun
// (the hold's weight), the reload, the heal with the gun on the back, the change of guns over the back, the flinch's gap, the
// throw with the gun in the left hand, the jabs, the death and the revive; the outfits (CharacterBundles).
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using T = WolfArena.Core.Rules.Character.CharacterAnimTree;

namespace WolfArena.Core.Rules.Tests
{
    [Category("Golden")]
    public sealed class CharacterActionsTests
    {
        const double Dt = 1.0 / 60.0;

        sealed class Rig
        {
            public readonly CharacterLocomotion M = new CharacterLocomotion();
            public double Now = 50.0;

            public Rig(string weapon)
            {
                M.WeaponId = weapon;
                M.Setup(Now);
            }

            public T Tree => M.Tree;

            public void Tick(double seconds, Stance stance = Stance.Stand, float vy = 0f)
            {
                int n = (int)Math.Round(seconds / Dt);
                for (int i = 0; i < n; i++)
                {
                    M.UpdateLocomotion(new GVec2(0f, vy), stance, true, Dt, Now, 0.0);
                    M.Tree.Process(Dt);
                    Now += Dt;
                }
            }
        }

        /// (not the Godot game's one hand on a gun carried low: Tools/ported_from/body.txt)
        [Test]
        public void BothHandsStayOnTheGunUpAndLowStandingRunningSprintingAndCrouched()
        {
            var r = new Rig("weapon_ar");
            r.Tick(0.1);
            Assert.That(r.M.HoldWeight, Is.EqualTo(6.0 * Dt * 8.0).Within(1e-9), "eased in at 8/s");
            r.Tick(0.1);
            Assert.That(r.M.HoldWeight, Is.EqualTo(1.0));
            Assert.That(r.M.ArmsUp(), Is.True);
            foreach ((Stance stance, float v, bool sprint) in new[]
                { (Stance.Stand, 0f, false), (Stance.Stand, 1.85f, false), (Stance.Stand, 4.6f, false), (Stance.Stand, 5.5f, true),
                    (Stance.Crouch, 0f, false), (Stance.Crouch, 1.6f, false) })
            {
                r.M.Sprint = sprint;
                for (int i = 0; i < 120; i++)
                {
                    r.Tick(Dt, stance, v);
                    Assert.That(r.M.HoldWeight, Is.EqualTo(1.0), stance + " at " + v + " m/s: both hands");
                    Assert.That(r.M.Loading.Placed, Is.EqualTo(0.0), stance + " at " + v + " m/s: the gun has its own place");
                }
                bool sneaks = stance == Stance.Crouch && v > 0f;        // (at the shoulder)
                Assert.That(r.M.ArmsUp(), Is.EqualTo(sneaks), sneaks ? "up" : "low");
                Assert.That(r.M.Carry, Is.EqualTo(sneaks ? 0.0 : 1.0));
            }
            r.Tick(1.0, Stance.Crouch);
            Assert.That(r.M.ArmsUp(), Is.False, "low as he stops");
            r.M.OnFire(r.Now);
            r.Tick(0.1);
            Assert.That(r.M.ArmsUp(), Is.True, "a shot: up again");
            Assert.That(r.M.HoldWeight, Is.EqualTo(1.0));
        }

        [Test]
        public void NoGunOrAHiddenGunNeverHoldsIt()
        {
            var fists = new Rig("");
            fists.Tick(0.3);
            Assert.That(fists.M.HoldWeight, Is.EqualTo(0.0), "the fists");
            Assert.That(fists.M.GunShown(), Is.False);
            var lobby = new Rig("weapon_ar");
            lobby.M.ShowWeapon = false;
            lobby.Tick(0.3);
            Assert.That(lobby.M.HoldWeight, Is.EqualTo(0.0), "the gun not shown (the lobby, the results)");
        }

        /// (not the Godot game's gun in the hand of one clip for every gun, half in the chest: Tools/ported_from/body.txt)
        [Test]
        public void AReloadTakesTheWeaponsTimeTheGunBeforeHimInItsOwnHands()
        {
            var r = new Rig("weapon_ar");
            r.Tick(0.2);
            double length = r.Tree.ClipLength(T.Reload);
            r.M.PlayReload(2.5, r.Now);
            Assert.That(r.Tree.ShotScale[T.ShotReload], Is.EqualTo(GMath.Clampf(length / 2.5, 0.4, 3.0)));
            r.Tick(0.3);
            Assert.That(r.Tree.ShotActive(T.ShotReload), Is.True, "the reload plays");
            Assert.That(r.M.Loading.On, Is.True);
            Assert.That(r.M.Loading.Load.Model, Is.EqualTo("weapon_ar"), "in its own way");
            Assert.That(r.M.Loading.Placed, Is.InRange(0.8, 1.0), "the gun goes to its loading place");
            Assert.That(r.M.HoldWeight, Is.EqualTo(1.0), "his hands have it all the time");
            Assert.That(r.M.ArmsUp(), Is.False);
            r.Tick(2.1);
            Assert.That(r.M.Loading.On, Is.True, "for as long as the gun takes");
            r.Tick(0.2);
            Assert.That(r.M.Loading.On, Is.False);
            Assert.That(r.M.Loading.Placed, Is.EqualTo(0.0), "held as always after the reload's time");
            r.Tick(0.2);
            r.M.PlayReload(0.1, r.Now);
            Assert.That(r.Tree.ShotScale[T.ShotReload], Is.EqualTo(GMath.Clampf(length / 0.3, 0.4, 3.0)), "at least 0.3 s");
        }

        /// (not the Godot game's gun hanging from the healing hand, through the thigh: Tools/ported_from/body.txt)
        [Test]
        public void AHealEndsTheReloadAndPutsTheGunOnTheBackUntilItIsOver()
        {
            var r = new Rig("weapon_ar");
            r.Tick(0.2);
            r.M.PlayReload(2.0, r.Now);
            r.Tick(0.1);
            r.M.PlayHeal(true, r.Now);
            for (int i = 0; i < 36; i++)
            {
                r.Tick(Dt);
                Assert.That(r.M.GunShown(), Is.True, "never hidden");
            }
            Assert.That(r.Tree.ShotActive(T.ShotReload), Is.False, "the reload faded out");
            Assert.That(r.M.HealAmount, Is.EqualTo(1.0), "the heal's loop over 0.25 s");
            Assert.That(r.Tree.LayerWeight(T.LayerHeal), Is.EqualTo(1f));
            Assert.That(r.M.Loading.On, Is.False, "nothing is loaded");
            Assert.That(r.M.Loading.Placed, Is.EqualTo(0.0));
            Assert.That(r.M.Work.Stow, Is.EqualTo(1.0), "it is on the back");
            Assert.That(r.M.Work.FiringHand, Is.EqualTo(0.0), "and the hand at the kit");
            Assert.That(r.M.ArmsUp(), Is.False);
            r.M.PlayHeal(false, r.Now);
            r.Tick(0.6);
            Assert.That(r.M.HealAmount, Is.EqualTo(0.0));
            Assert.That(r.M.Work.InHands, Is.True, "in both hands again");
            Assert.That(r.M.Work.FiringHand, Is.EqualTo(1.0));
        }

        /// (not the Godot game's gun that became another one in the middle of a clip: Tools/ported_from/body.txt)
        [Test]
        public void ASwapTakesTheNewGunOnceTheOldOneIsOnTheBack()
        {
            var r = new Rig("weapon_ar");
            r.Tick(0.2);
            double there = 0.6 * GunWork.CHANGE_AT;
            Assert.That(r.M.PlaySwap("weapon_pistol", 0.6, r.Now), Is.False, "the new gun waits until the old one is on the back");
            Assert.That(r.M.PendingEquip, Is.EqualTo("weapon_pistol"));
            Assert.That(r.M.TakeDueEquip(r.Now + there - 0.01, out _), Is.False, "not yet");
            Assert.That(r.M.TakeDueEquip(r.Now + there + 1e-9, out string model), Is.True);
            Assert.That(model, Is.EqualTo("weapon_pistol"));
            Assert.That(r.M.TakeDueEquip(r.Now + 1.0, out _), Is.False, "taken once");
            r.M.Equip(model);
            Assert.That(r.M.WeaponId, Is.EqualTo("weapon_pistol"));
            Assert.That(r.M.Work.Stow, Is.EqualTo(1.0), "it comes from where a gun is carried");
            Assert.That(r.M.PlaySwap("", 0.4, r.Now), Is.False, "to the fists: the gun goes to its place too");
            r.M.Equip("");
            Assert.That(r.M.PendingEquip, Is.Null, "a gun put in the hands cancels a swap on its way");
            Assert.That(r.M.PlaySwap("", 0.4, r.Now), Is.True, "fists to fists: nothing to wait for");
            Assert.That(r.M.PlaySwap("weapon_ar", 0.6, r.Now), Is.True, "from the fists the hand takes the gun from the back at once");
        }

        /// The old gun goes to the back and the new one comes from there, in the time the weapon needs to be ready.
        [TestCase("weapon_ar", "weapon_pistol", 0.3, 0.3)]
        [TestCase("weapon_ar", "weapon_sidearm", 0.15, 0.25)]
        [TestCase("weapon_pistol", "weapon_sniper", 0.6, 0.6)]
        [TestCase("weapon_smg", "", 0.2, 0.25)]
        [TestCase("", "weapon_ar", 0.35, 0.35)]
        public void AChangeOfGunsIsOneWayToTheBackAndOneFromThere(string from, string to, double equip, double takes)
        {
            var r = new Rig(from);
            r.Tick(1.0);
            if (r.M.PlaySwap(to, equip, r.Now))
                r.M.Equip(to);
            double was = r.M.Work.Stow, done = -1.0;
            int turns = 0, way = was > 0.0 ? -1 : 1;
            for (int i = 1; i <= 60; i++)
            {
                if (r.M.TakeDueEquip(r.Now, out string model))
                {
                    Assert.That(r.M.Work.Stow, Is.GreaterThan(0.9), "the old gun is on the back");
                    Assert.That(model, Is.EqualTo(to));
                    r.M.Equip(model);
                    Assert.That(r.M.Work.Stow, Is.EqualTo(1.0));
                    was = 1.0;
                }
                r.Tick(Dt);
                double stow = r.M.Work.Stow;
                Assert.That(Math.Abs(stow - was), Is.LessThan(0.16), "no jump on the way");
                if (stow != was && Math.Sign(stow - was) != way)
                {
                    way = -way;
                    turns++;
                }
                was = stow;
                if (done < 0.0 && r.M.WeaponId == to && (to.Length == 0 || r.M.Work.InHands))
                    done = i * Dt;
                if (to.Length > 0)
                    Assert.That(r.M.GunShown(), Is.True);
            }
            Assert.That(turns, Is.EqualTo(from.Length > 0 && to.Length > 0 ? 1 : 0), "there and back once");
            Assert.That(done, Is.EqualTo(to.Length > 0 ? takes : takes * GunWork.CHANGE_AT).Within(2.1 * Dt), "s until it is in both hands");
            Assert.That(r.M.HoldWeight, Is.EqualTo(to.Length > 0 ? 1.0 : 0.0));
        }

        /// No gun shoots before it is in both his hands, and none is there long before it can: each of them, from a gun and from
        /// his fists.
        [Test]
        public void AGunIsInHisHandsWhenItMayShoot([Values("weapon_ar", "weapon_sidearm", "")] string from)
        {
            foreach (string id in Weapons.PICKABLE.Concat(new[] { Weapons.SIDEARM }))
            {
                WeaponDef d = Weapons.Def(id);
                if (d.Model == from)
                    continue;
                var r = new Rig(from);
                r.Tick(1.0);
                if (r.M.PlaySwap(d.Model, d.Equip, r.Now))
                    r.M.Equip(d.Model);
                double there = -1.0;
                for (int i = 1; i <= 60 && there < 0.0; i++)
                {
                    if (r.M.TakeDueEquip(r.Now, out string model))
                        r.M.Equip(model);
                    r.Tick(Dt);
                    if (r.M.WeaponId == d.Model && r.M.Work.InHands && r.M.Work.FiringHand >= 1.0 && r.M.HoldWeight >= 1.0)
                        there = i * Dt;
                }
                Assert.That(there, Is.EqualTo(d.Equip).Within(2.1 * Dt), id + ": s until both hands have it");
            }
        }

        /// The gun in hand is ready in under half a second, a long one a little later, by its kind.
        [Test]
        public void HowLongAChangeTakesGoesByTheKindOfGun()
        {
            foreach (string id in Weapons.PICKABLE.Concat(new[] { Weapons.SIDEARM }))
            {
                WeaponDef d = Weapons.Def(id);
                double takes = d.Class switch { "PISTOL" => 0.30, "SMG" => 0.38, "SG" => 0.45, "AR" => 0.45, "DMR" => 0.50, "SNIPER" => 0.60, _ => -1.0 };
                Assert.That(d.Equip, Is.EqualTo(takes), id);
            }
        }

        /// A hand has a long way between his fists and a gun on his back, round his side: a sixth of a second there and back.
        [Test]
        public void TheHandTakesAsLongToAGunOnHisBackAsFromItToHisFists([Values("weapon_ar", "weapon_sidearm")] string gun, [Values(0.35, 0.75)] double takes)
        {
            var r = new Rig("");
            r.Tick(1.0);
            Assert.That(r.M.PlaySwap(gun, takes, r.Now), Is.True);
            r.M.Equip(gun);
            r.Tick(0.1);
            Assert.That(r.M.HoldWeight, Is.EqualTo(0.6).Within(1e-9), "to the gun");
            r.Tick(0.1);
            Assert.That(r.M.HoldWeight, Is.EqualTo(1.0));
            r.Tick(1.0);
            Assert.That(r.M.Work.InHands, Is.True);
            Assert.That(r.M.PlaySwap("", 0.2, r.Now), Is.False);
            for (int i = 0; i < 60 && !r.M.TakeDueEquip(r.Now, out _); i++)
                r.Tick(Dt);
            r.M.Equip("");
            double had = r.M.HoldWeight;
            r.Tick(0.1);
            Assert.That(had - r.M.HoldWeight, Is.EqualTo(0.6).Within(1e-9), "and to his fists");
        }

        [Test]
        public void AShotAfterAHealBringsTheGunFromTheBackAtOnce()
        {
            var r = new Rig("weapon_ar");
            r.Tick(1.0);
            r.M.PlayHeal(true, r.Now);
            r.Tick(1.0);
            r.M.PlayHeal(false, r.Now);
            r.M.OnFire(r.Now);
            r.Tick(0.15);
            Assert.That(r.M.ArmsUp(), Is.True, "at the shoulder after 0.15 s");
            Assert.That(r.M.Work.FiringHand, Is.EqualTo(1.0));
        }

        [Test]
        public void ADeadFighterTakesNoSwappedGun()
        {
            var r = new Rig("weapon_ar");
            r.M.PlaySwap("weapon_sg", 0.6, r.Now);
            r.M.Die();
            Assert.That(r.M.TakeDueEquip(r.Now + 5.0, out _), Is.False);
        }

        [Test]
        public void TheFlinchComesAtMostOnceAGap()
        {
            var r = new Rig("weapon_ar");
            Assert.That(r.M.PlayHit(r.Now), Is.True);
            Assert.That(r.M.PlayHit(r.Now + CharacterGait.FLINCH_GAP - 0.02), Is.False, "within FLINCH_GAP");
            Assert.That(r.M.PlayHit(r.Now + CharacterGait.FLINCH_GAP + 1e-9), Is.True);
            r.M.Die();
            Assert.That(r.M.PlayHit(r.Now + 5.0), Is.False, "not dead");
        }

        /// (not the Godot game's flinch, which threw both arms off the gun: Tools/ported_from/body.txt)
        [TestCase(1.0, 0.0)]
        [TestCase(-1.0, 0.0)]
        [TestCase(0.0, 1.0)]
        [TestCase(-0.6, -0.8)]
        public void AHitIsAShortFlinchAwayFromTheShotWithBothHandsOnTheGun(double ahead, double right)
        {
            var r = new Rig("weapon_ar");
            r.Tick(1.0);
            Assert.That(r.M.PlayHit(r.Now, ahead, right), Is.True);
            double most = 0.0, at = 0.0, along = 0.0;
            for (int i = 1; i <= 24; i++)
            {
                r.Tick(Dt);
                double f = r.M.Flinch.Forward, s = r.M.Flinch.Right, deg = GMath.RadToDeg(Math.Sqrt(f * f + s * s));
                if (deg > most)
                {
                    most = deg;
                    at = i * Dt;
                    along = (f * ahead + s * right) / Math.Sqrt(f * f + s * s);
                }
                Assert.That(r.M.HoldWeight, Is.EqualTo(1.0), "both hands on the gun");
                Assert.That(r.Tree.ShotActive(T.ShotHitReact), Is.False, "no clip that takes the arms off it");
                if (i * Dt > 0.34)
                    Assert.That(deg, Is.LessThan(0.7), "over within a third of a second");
            }
            Assert.That(most, Is.InRange(6.0, 8.0), "degrees");
            Assert.That(at, Is.InRange(0.03, 0.09), "s after the hit");
            Assert.That(along, Is.EqualTo(1.0).Within(1e-6), "the way the shot flies");
            for (int i = 0; i < 12; i++)                                    // (automatic fire)
            {
                r.M.PlayHit(r.Now, ahead, right);
                r.Tick(0.1);
                double f = r.M.Flinch.Forward, s = r.M.Flinch.Right;
                Assert.That(GMath.RadToDeg(Math.Sqrt(f * f + s * s)), Is.LessThan(8.1), "never more");
            }
        }

        /// (not the Godot game's gun hidden for most of a throw: Tools/ported_from/body.txt)
        [Test]
        public void AThrowLeavesTheGunInTheLeftHand()
        {
            var r = new Rig("weapon_ar");
            r.Tick(1.0);
            double length = r.Tree.ClipLength(T.Throw);
            r.M.PlayThrow(r.Now);
            for (double t = 0.0; t < 2.0; t += Dt)
            {
                r.Tick(Dt);
                Assert.That(r.M.GunShown(), Is.True, "never hidden");
                Assert.That(r.M.HoldWeight, Is.EqualTo(1.0), "the left hand on it");
                if (t > 0.12 && t < length * 0.8)
                    Assert.That(r.M.Work.FiringHand, Is.EqualTo(0.0), "the right one throws");
            }
            Assert.That(r.M.Work.InHands, Is.True, "in both again");
            Assert.That(r.M.Work.FiringHand, Is.EqualTo(1.0));
        }

        [Test]
        public void AReloadGoesOnAfterAThrowInItsMiddle()
        {
            var r = new Rig("weapon_ar");
            r.Tick(1.0);
            r.M.PlayReload(3.0, r.Now);
            r.Tick(0.6);
            r.M.PlayThrow(r.Now);
            r.Tick(0.4);
            Assert.That(r.M.Loading.Placed, Is.EqualTo(0.0), "the throw has the gun");
            r.Tick(0.8);
            Assert.That(r.Tree.ShotActive(T.ShotReload), Is.True);
            Assert.That(r.M.Loading.On, Is.True);
            Assert.That(r.M.Loading.Placed, Is.GreaterThan(0.9), "back at the reload");
        }

        [Test]
        public void JabsTakeTurnsAndKick()
        {
            var r = new Rig("");
            r.M.OnPunch(r.Now);
            Assert.That(r.M.PunchLeft, Is.False, "the right first");
            Assert.That(r.M.Kick, Is.EqualTo(0.08).Within(1e-12));
            r.M.OnPunch(r.Now);
            Assert.That(r.M.PunchLeft, Is.True, "then the left");
            Assert.That(r.M.Kick, Is.EqualTo(0.14).Within(1e-12), "at most 0.14");
            Assert.That(r.M.GunUp(r.Now), Is.True);
        }

        [Test]
        public void ADeathStopsTheTreeAndAReviveStartsItAgainFromItsClipsStarts()
        {
            var r = new Rig("weapon_ar");
            r.Tick(1.0, Stance.Stand, 4.6f);
            r.M.OnFire(r.Now);
            r.Tick(0.1);
            r.M.Die();
            Assert.That(r.M.TreeActive, Is.False);
            Assert.That(r.M.HoldWeight, Is.EqualTo(0.0));
            Assert.That(r.M.AimKick, Is.EqualTo(0.0), "aim_mod.kick = 0");
            Assert.That(r.M.GunShown(), Is.False);
            r.M.Revive(r.Now);
            Assert.That(r.M.TreeActive, Is.True);
            Assert.That(r.M.GunUp(r.Now), Is.True, "up for half a second");
            r.M.UpdateLocomotion(GVec2.ZERO, Stance.Stand, true, Dt, r.Now, 0.0);
            r.Tree.Process(Dt);
            Assert.That(r.Tree.ClipTime(T.Idle), Is.EqualTo(0.0), "the tree starts over (AnimationTree._set_active)");
        }

        /// (not the Godot game's: its model got up from the floor again, healed on and threw once more in the next round)
        [Test]
        public void ANewRoundBeginsLikeTheFirstOneWhateverHeDiedIn([Values("standing", "lying", "getting up", "crouched", "sprinting",
            "in the air", "landing", "healing", "loading", "throwing", "changing guns", "hit", "with his fists")] string how)
        {
            var r = new Rig("weapon_ar");
            r.Tick(1.0);
            switch (how)
            {
                case "lying": r.Tick(1.0, Stance.Prone); break;
                case "getting up": r.Tick(1.0, Stance.Prone); r.Tick(0.2); break;
                case "crouched": r.Tick(1.0, Stance.Crouch, 1.6f); break;
                case "sprinting": r.M.Sprint = true; r.Tick(1.0, Stance.Stand, 5.5f); r.M.Sprint = false; break;
                case "in the air": r.M.OnJump(); Fall(r, 0.35); break;
                case "landing": r.M.OnJump(); Fall(r, 0.6); r.Tick(0.05); break;
                case "healing": r.M.PlayHeal(true, r.Now); r.Tick(1.0); break;
                case "loading": r.M.PlayReload(2.5, r.Now); r.Tick(1.0); break;
                case "throwing": r.M.PlayThrow(r.Now); r.Tick(0.3); break;
                case "changing guns": r.M.PlaySwap("weapon_sidearm", 0.5, r.Now); r.Tick(0.1); break;
                case "hit": r.M.PlayHit(r.Now, -1.0); r.M.OnFire(r.Now); r.Tick(0.05); break;
                case "with his fists": r.M.Equip(""); r.Tick(1.0); r.M.OnPunch(r.Now); r.Tick(0.1); break;
            }
            r.M.Die();
            r.Tick(3.0);
            var first = new Rig("weapon_ar") { Now = r.Now };
            first.M.Setup(first.Now);
            r.M.Revive(r.Now);
            r.M.Equip("weapon_ar");
            Assert.That(r.M.Healing, Is.False);
            for (int i = 0; i < 90; i++)
            {
                r.Tick(Dt);
                first.Tick(Dt);
                string at = how + ", picture " + i + ": ";
                Assert.That(r.M.StandingUp(r.Now), Is.False, at + "on his feet");
                Assert.That(r.M.ProneAmount, Is.EqualTo(0.0), at + "lying");
                Assert.That(r.M.CrouchAmount, Is.EqualTo(0.0), at + "crouched");
                Assert.That(r.M.HealAmount, Is.EqualTo(0.0), at + "healing");
                Assert.That(r.M.SprintAmount, Is.EqualTo(0.0), at + "sprinting");
                Assert.That(r.M.LandDip(), Is.EqualTo(0.0), at + "the landing");
                Assert.That(r.M.GunRaised, Is.EqualTo(first.M.GunRaised).Within(1e-9), at + "the gun");
                Assert.That(r.M.HoldWeight, Is.EqualTo(first.M.HoldWeight).Within(1e-9), at + "both hands");
                Assert.That(r.M.PitchScale, Is.EqualTo(first.M.PitchScale).Within(1e-9), at + "the chest and the view");
                Assert.That(r.M.AimKick, Is.EqualTo(0.0), at + "the kick");
                for (int l = 0; l < T.LayerCount; l++)
                    Assert.That(r.Tree.LayerWeight(l), Is.EqualTo(first.Tree.LayerWeight(l)).Within(1e-6f), at + "layer " + l);
                for (int c = 0; c < T.ClipCount; c++)
                    if (first.Tree.ClipWeight(c) > 0f || r.Tree.ClipWeight(c) > 0f)
                    {
                        Assert.That(r.Tree.ClipWeight(c), Is.EqualTo(first.Tree.ClipWeight(c)).Within(1e-6f), at + T.ClipNames[c]);
                        Assert.That(r.Tree.ClipTime(c), Is.EqualTo(first.Tree.ClipTime(c)).Within(1e-9), at + T.ClipNames[c] + "'s time");
                    }
            }

            static void Fall(Rig r, double seconds)
            {
                for (int i = 0; i < (int)Math.Round(seconds / Dt); i++)
                {
                    r.M.UpdateLocomotion(new GVec2(0f, 4.6f), Stance.Stand, false, Dt, r.Now, 0.0);
                    r.Tree.Process(Dt);
                    r.Now += Dt;
                }
            }
        }

        /// Up again on the way down, FIRE or a step while he gets up: his pose goes on from where it is, whenever that comes.
        /// (The bent knee he goes down and up over came and went in one picture; the clip that gets him up, cut short while it
        /// was still coming in, stood there whole in one.)
        [Test]
        public void AChangeInTheMiddleOfAnotherGoesOnFromWhereHeIs([Values("up again", "to the crouch", "FIRE as he gets up", "off as he gets up",
            "FIRE as he gets up from a crawl", "down again", "crouched as he gets up", "FIRE as he goes up again")] string change)
        {
            for (int after = 1; after <= 34; after++)
            {
                var r = new Rig("weapon_ar");
                r.Tick(1.0);
                bool goesDown = change == "up again" || change == "to the crouch" || change == "FIRE as he goes up again";
                float v = change == "FIRE as he gets up from a crawl" ? 0.7f : 0f;
                if (!goesDown)
                    r.Tick(2.0, Stance.Prone, v);
                Stance stance = goesDown ? Stance.Prone : Stance.Stand;
                var was = new float[T.ClipCount];
                double most = 0.0;
                for (int i = 0; i < 80; i++)
                {
                    if (i == after)
                        switch (change)
                        {
                            case "up again": case "FIRE as he goes up again": stance = Stance.Stand; break;
                            case "to the crouch": case "crouched as he gets up": stance = Stance.Crouch; break;
                            case "off as he gets up": v = 4.6f; break;
                            case "down again": stance = Stance.Prone; break;
                            default: r.M.OnFire(r.Now); break;
                        }
                    if (i == after + 5 && change == "FIRE as he goes up again")
                        r.M.OnFire(r.Now);
                    r.Tick(Dt, stance, v);
                    double moved = 0.0;
                    for (int c = 0; c < T.ClipCount; c++)
                        if (T.ClipLayer[c] == T.LayerBase)
                        {
                            moved += Math.Abs(r.Tree.ClipWeight(c) - was[c]) * 0.5;
                            was[c] = r.Tree.ClipWeight(c);
                        }
                    if (i > 0)
                        most = Math.Max(most, moved);
                }
                // (into a crouch he goes in a seventh of a second, not a fifth: 0.117 of his pose in a picture by itself)
                Assert.That(most, Is.LessThan(change == "crouched as he gets up" ? 0.21 : 0.2),
                    change + " " + after + " pictures in: the share of his pose that changes in one picture");
            }
        }

        [Test]
        public void WhileAClipOutsideTheTreePlaysNoLandingFallOrStandUpIsAskedOfIt()
        {
            var r = new Rig("weapon_ar");
            r.Tick(0.5);
            r.M.StopTree();                       // play_victory, play_lobby
            for (int i = 0; i < 60; i++)          // a second off the floor: a real fall (and a walk off an edge)
            {
                r.M.UpdateLocomotion(GVec2.ZERO, Stance.Stand, false, Dt, r.Now, 0.0);
                r.Now += Dt;
            }
            r.M.UpdateLocomotion(GVec2.ZERO, Stance.Prone, true, Dt, r.Now, 0.0);    // lands slowly, prone
            r.Now += Dt;
            r.M.UpdateLocomotion(GVec2.ZERO, Stance.Stand, true, Dt, r.Now, 0.0);    // and stands up
            r.Now += Dt;
            Assert.That(r.M.StandingUp(r.Now), Is.False, "_stance_clips: not while tree.active is false");
            r.M.Revive(r.Now);
            r.M.UpdateLocomotion(GVec2.ZERO, Stance.Stand, true, Dt, r.Now, 0.0);
            r.Tree.Process(Dt);
            Assert.That(r.Tree.ShotActive(T.ShotJumpLand), Is.False, "_land_clip needs tree.active");
            Assert.That(r.Tree.ShotActive(T.ShotProneUp), Is.False);
            Assert.That(r.Tree.ClipTime(T.JumpAir), Is.LessThan(CharacterGait.JUMP_FALL), "no fall seek left over");
        }

        [Test]
        public void AClipOutsideTheTreeLeavesItsParametersWhereTheyWere()
        {
            var r = new Rig("weapon_ar");
            r.Tick(1.0, Stance.Stand, 4.6f);
            r.M.StopTree();
            GVec2 loco = r.Tree.LocoPosition;
            r.Tick(0.5);
            Assert.That(r.Tree.LocoPosition, Is.EqualTo(loco));
            r.M.OnJump();
            Assert.That(r.M.Tree.AirBlend, Is.EqualTo(0.0), "no take-off over a clip outside the tree");
        }

        [Test]
        public void ATakeOffIsAJumpWantedOnTheFloorStandingAliveNeitherHealingNorKnocked()
        {
            var s = new FighterMotionState { Alive = true, OnFloor = true, WantJump = true, Stance = Stance.Stand };
            Assert.That(CharacterLocomotion.TakesOff(s), Is.True);
            var dead = s;
            dead.Alive = false;
            var air = s;
            air.OnFloor = false;
            var still = s;
            still.WantJump = false;
            var healing = s;
            healing.Healing = true;
            var knocked = s;
            knocked.Knocked = true;
            var crouched = s;
            crouched.Stance = Stance.Crouch;
            foreach (FighterMotionState no in new[] { dead, air, still, healing, knocked, crouched })
                Assert.That(CharacterLocomotion.TakesOff(no), Is.False);
        }

        // ---------------------------------------------------------------- the outfits

        [Test]
        public void TheOutfitsAreBundleInfosWithTheirBodiesAndTheLegendarysAura()
        {
            Assert.That(CharacterBundles.Ids, Is.EqualTo(new[] { "default", "desert", "neon", "shadow", "royal", "wolf", "blaze", "phantom", "strike",
                "w_jugnu", "w_koel", "m_garaj", "m_cheel" }));
            Assert.That(CharacterBundles.Id("nope"), Is.EqualTo("default"), "an unknown id wears ROOKIE");
            Assert.That(CharacterBundles.Body("wolf"), Is.EqualTo("hero_75"));
            Assert.That(CharacterBundles.Body("blaze"), Is.EqualTo("orange"));
            Assert.That(CharacterBundles.Body("desert"), Is.EqualTo(""));
            Assert.That(CharacterBundles.Body("w_jugnu"), Is.EqualTo("jugnu"));
            Assert.That(CharacterBundles.Body("w_koel"), Is.EqualTo("koel"));
            Assert.That(CharacterBundles.Body("m_garaj"), Is.EqualTo("garaj"));
            Assert.That(CharacterBundles.Body("m_cheel"), Is.EqualTo("cheel"));
            Assert.That(CharacterBundles.HasAura("wolf"), Is.True);
            Assert.That(CharacterBundles.HasAura("neon"), Is.False);
        }

        [Test]
        public void ABotsOutfitIsOneDrawOfTheGraphicsLevelsList()
        {
            Assert.That(CharacterBundles.BotBundlesFor(1), Is.EqualTo(new[] { "desert", "neon", "shadow", "royal", "default" }),
                "below HIGH: the outfits without a body of their own");
            Assert.That(CharacterBundles.BotBundlesFor(2), Is.EqualTo(CharacterBundles.BotBundles));
            Assert.That(CharacterBundles.BotBundles, Does.Not.Contain(CharacterBundles.LEGENDARY_ID));
            var a = new Pcg32(7UL);
            var b = new Pcg32(7UL);
            uint draw = b.Randi();
            Assert.That(CharacterBundles.PickBotBundle(a, 1), Is.EqualTo(CharacterBundles.BotBundlesFor(1)[draw % 5u]));
            Assert.That(a.Randi(), Is.EqualTo(b.Randi()), "one randi");
            var c = new Pcg32(7UL);
            Assert.That(CharacterBundles.BotBundles, Has.Length.EqualTo(12), "the eight of the Godot game, then this game's own");
            Assert.That(CharacterBundles.PickBotBundle(c, 3), Is.EqualTo(CharacterBundles.BotBundles[draw % 12u]));
        }

        [TestCase(1, 1)]
        [TestCase(2, 1)]
        [TestCase(4, 1)]
        [TestCase(1, 2)]
        [TestCase(2, 2)]
        [TestCase(4, 2)]
        public void NoTwoOfATeamAreDressedAlike(int size, int graphics)
        {
            string[] list = CharacterBundles.BotBundlesFor(graphics);
            foreach (string mine in CharacterBundles.Ids)
                for (ulong seed = 1; seed <= 60; seed++)
                {
                    Pcg32 rng = new Pcg32(seed), same = new Pcg32(seed);
                    var worn = new[] { new List<string> { mine }, new List<string>() };
                    for (int slot = 1; slot < size * 2; slot++)
                    {
                        int team = slot < size ? 0 : 1;
                        uint drawn = same.Randi();
                        string look = CharacterBundles.PickBotBundle(rng, graphics, worn[team], worn[1 - team]);
                        Assert.That(list, Does.Contain(look));
                        if (!worn[0].Contains(list[drawn % (uint)list.Length]) && !worn[1].Contains(list[drawn % (uint)list.Length]))
                            Assert.That(look, Is.EqualTo(list[drawn % (uint)list.Length]), "the drawn one as long as nobody wears it");
                        worn[team].Add(look);
                    }
                    Assert.That(rng.Randi(), Is.EqualTo(same.Randi()), "one randi a bot, as before: the arena's other draws stay");
                    string what = size + " a side, level " + graphics + ", seed " + seed + ", the player in " + mine + ": " + string.Join(" ", worn[0]) + " | " + string.Join(" ", worn[1]);
                    Assert.That(new HashSet<string>(worn[0]), Has.Count.EqualTo(worn[0].Count), what);
                    Assert.That(new HashSet<string>(worn[1]), Has.Count.EqualTo(worn[1].Count), what);
                    var all = new HashSet<string>(worn[0]);
                    all.UnionWith(worn[1]);
                    int most = Math.Min(size * 2, list.Length + (Array.IndexOf(list, mine) < 0 ? 1 : 0));
                    Assert.That(all, Has.Count.EqualTo(most), what + ": as many looks as there are, and nobody of the other side in his before they run out");
                }
        }
    }
}
