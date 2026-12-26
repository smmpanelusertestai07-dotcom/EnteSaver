// Combat lane: hand-worked numbers of the guns and the damage (the goldens, WeaponsGoldenTests, have Godot's own): a
// hit through the level 2 armour, a magazine through a reload, the fists, the Guard the combat falls back on, and the
// recoil's cases the golden's burst does not reach (a held target, the pitch clamp).
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Core.Rules.Tests
{
    [TestFixture]
    [Category("Golden")]
    public sealed class WeaponsTests
    {
        [SetUp]
        public void SetUp() => Services.Reset();

        [TearDown]
        public void TearDown() => Services.Reset();

        /// What one bullet of `id` takes at `dist` m in `zone`: damage_at x zone_mult x pen_mult, then hit_points.
        static double Hit(string id, string zone, double dist)
        {
            WeaponDef d = Weapons.Def(id);
            double raw = Weapons.DamageAt(d, d.Damage, dist) * Weapons.ZoneMult(d, zone, dist) * Weapons.PenMult(d, zone);
            return FighterRules.HitPoints(raw, zone);
        }

        [Test]
        public void ABulletThroughTheLevelTwoArmour()
        {
            // M4A1: 36, the vest stops 0.35 of what pen 0.08 leaves to it: 24.41 -> 24
            Assert.That(Hit("ar", "body", 10.0), Is.EqualTo(24.0));
            // the head: 36 x 3.6 x (1 - 0.45 x 0.92) = 75.95 -> 76
            Assert.That(Hit("ar", "head", 10.0), Is.EqualTo(76.0));
            // legs count as the body (limb_mult 1)
            Assert.That(Hit("ar", "limb", 10.0), Is.EqualTo(24.0));
            // at the end of its range: 21.6 -> 14.64 -> 15 (roundf)
            Assert.That(Hit("ar", "body", 200.0), Is.EqualTo(15.0));
            // FALCON SR: 241 x (1 - 0.35 x 0.9) = 165.09 -> 165 a body shot, the head 2.5 x 241 x (1 - 0.45 x 0.9) = 358.49 -> 358
            Assert.That(Hit("sniper", "body", 30.0), Is.EqualTo(165.0));
            Assert.That(Hit("sniper", "head", 30.0), Is.EqualTo(358.0));
            // a punch: 31, 65 % through the vest: 20.15 -> 20
            Assert.That(Hit("fists", "body", 1.0), Is.EqualTo(20.0));
            // the zone and falls keep their fractions and ignore the armour
            Assert.That(FighterRules.HitPoints(2.5, "zone"), Is.EqualTo(2.5));
            Assert.That(FighterRules.HitPoints(0.75, "fall"), Is.EqualTo(0.75));
        }

        [Test]
        public void TheHeadshotBonusOfAShotgunFadesWithDistance()
        {
            WeaponDef sg = Weapons.Def("sg");
            Assert.That(Weapons.ZoneMult(sg, "head", 0.0), Is.EqualTo(2.0));
            Assert.That(Weapons.ZoneMult(sg, "head", sg.Range), Is.EqualTo(2.0 * 0.8).Within(1e-12));
            Assert.That(Weapons.ZoneMult(sg, "arm", 3.0), Is.EqualTo(1.0));
        }

        [Test]
        public void AMagazineThroughAReload()
        {
            var w = new WeaponState("ar");
            Assert.That(w.Ammo, Is.EqualTo(30));
            Assert.That(w.Reserve, Is.EqualTo(120));
            Assert.That(w.CanFire(), Is.True);
            Assert.That(w.CanReload(), Is.False, "a full magazine");
            w.OnFire();
            Assert.That(w.Ammo, Is.EqualTo(29));
            Assert.That(w.CanFire(), Is.False, "the interval");
            Assert.That(w.Tick(0.17), Is.False);
            Assert.That(w.CanFire(), Is.True);
            Assert.That(w.StartReload(), Is.True);
            Assert.That(w.CanFire(), Is.False, "reloading");
            Assert.That(w.Tick(0.608), Is.False);
            Assert.That(w.ReloadProgress(), Is.EqualTo(0.5), "rounds left: 1.216 s of its 1.6");
            Assert.That(w.Tick(0.608), Is.True, "the reload ends");
            Assert.That(w.Ammo, Is.EqualTo(30));
            Assert.That(w.Reserve, Is.EqualTo(119));
            Assert.That(w.ReloadProgress(), Is.EqualTo(0.0));
            w.Ammo = 0;
            Assert.That(w.StartReload(), Is.True);
            Assert.That(w.Tick(0.8), Is.False);
            Assert.That(w.ReloadProgress(), Is.EqualTo(0.5), "an empty magazine: the whole of it");
            Assert.That(w.Tick(0.8), Is.True);
            Assert.That(w.Reserve, Is.EqualTo(89));
        }

        /// With rounds left in the magazine a new one is all it needs: 0.76 of the reload, for guns that have one. Those loaded
        /// shell by shell, with a clip or by the bolt take the same time always.
        [Test]
        public void AReloadWithRoundsLeftIsShorterForAGunWithAMagazine()
        {
            foreach (string id in Weapons.PICKABLE.Concat(new[] { Weapons.SIDEARM }))
            {
                WeaponDef d = Weapons.Def(id);
                double takes = id switch
                {
                    "ar" or "smg" or "groza" => 1.216, "ak" or "bizon" => 1.368, "pistol" => 1.0868, "sniper" => 2.052, "sidearm" => 0.874,
                    _ => d.Reload,
                };
                foreach (int left in new[] { 0, 1, d.Mag - 1 })
                {
                    var w = new WeaponState(id) { Ammo = left };
                    Assert.That(w.ReloadTakes, Is.EqualTo(left > 0 ? takes : d.Reload), id + " with " + left);
                    Assert.That(w.StartReload(), Is.True);
                    Assert.That(w.Tick(w.ReloadTakes - 0.001), Is.False, id + " with " + left);
                    Assert.That(w.CanFire(), Is.False, id + " with " + left);
                    Assert.That(w.Tick(0.0011), Is.True, id + " with " + left);
                    Assert.That(w.Ammo, Is.EqualTo(d.Mag), id);
                    Assert.That(w.Reserve, Is.EqualTo(d.Reserve - (d.Mag - left)), id);
                }
            }
        }

        [Test]
        public void TheFistsNeverRunOut()
        {
            var w = new WeaponState("fists");
            Assert.That(w.Infinite(), Is.True);
            for (int i = 0; i < 5; i++)
            {
                Assert.That(w.CanFire(), Is.True);
                w.OnFire();
                w.Tick(0.45);
            }
            Assert.That(w.Ammo, Is.EqualTo(-1));
            Assert.That(w.StartReload(), Is.False);
        }

        [Test]
        public void TheCombatGuardWithoutTheGame()
        {
            // No IGuardLink registered (a test's world: no data step): the numbers stay unmasked, in thousandths.
            Assert.That(Services.TryGet<IGuardLink>(out _), Is.False);
            var w = new WeaponState("sniper", CombatGuard.Current);
            Assert.That(w.Ammo, Is.EqualTo(7));
            w.Reserve = 3;
            Assert.That(w.Reserve, Is.EqualTo(3));
        }

        [Test]
        public void UnknownWeapons()
        {
            Assert.Throws<KeyNotFoundException>(() => Weapons.Def("nope"));
            Assert.That(Weapons.DefOrDefault("nope").Id, Is.EqualTo("ar"));
            Assert.That(Weapons.StatBars("nope")["MAGAZINE"], Is.EqualTo(30L));
        }

        [Test]
        public void ACopyLeavesTheTableAlone()
        {
            WeaponDef c = Weapons.Def("sniper").Copy();
            c.Attach[0] = "LASER";
            c.Mag = 1;
            Assert.That(Weapons.Def("sniper").Attach[0], Is.EqualTo("SCOPE 8X"));
            Assert.That(Weapons.Def("sniper").Mag, Is.EqualTo(7));
        }

        [Test]
        public void NoConeKeepsTheDirectionAndDrawsNothing()
        {
            var rng = new Pcg32(7);
            ulong before = rng.State;
            GVec3 fwd = new GVec3(0.6f, 0f, -0.8f);
            Assert.That(Weapons.SpreadDir(fwd, 0.001, rng), Is.EqualTo(fwd));
            Assert.That(rng.State, Is.EqualTo(before));
            GVec3 d = Weapons.SpreadDir(fwd, 6.0, rng);
            double off = Math.Acos(Math.Min(1.0, d.Dot(fwd))) * 180.0 / Math.PI;
            Assert.That(off, Is.LessThanOrEqualTo(6.0001));
            Assert.That(d.Length(), Is.EqualTo(1f).Within(1e-6));
        }

        [Test]
        public void HeldRecoilShowsLessAndStaysUnderTheCap()
        {
            var w = new WeaponState("groza");       // (the rifle that climbs)
            var free = new PlayerRecoil();
            var held = new PlayerRecoil();
            double aimFree = 0.0, aimHeld = 0.0;
            for (int i = 0; i < 10; i++)
            {
                w.OnFire();
                free.Apply(w, false, Stance.Stand, new Pcg32(1), false, double.NaN, ref aimFree);
                held.Apply(w, false, Stance.Stand, new Pcg32(1), true, 1.5, ref aimHeld);
            }
            Assert.That(held.Pitch, Is.EqualTo(1.5), "the body hold's cap");
            Assert.That(free.Pitch, Is.GreaterThan(1.5));
            Assert.That(aimHeld, Is.EqualTo(0.0), "a held target keeps the aim");
            Assert.That(aimFree, Is.GreaterThan(0.0), "RECOIL_KEEP stays in the aim");
            Assert.That(held.Punch, Is.EqualTo(free.Punch), "the kick shows all the same");
        }

        [Test]
        public void TheKeptRecoilStopsAtTheTopOfThePitch()
        {
            var w = new WeaponState("sniper");
            var r = new PlayerRecoil();
            double aim = GMath.DegToRad(61.99);
            w.OnFire();
            r.Apply(w, false, Stance.Stand, new Pcg32(3), false, double.NaN, ref aim);
            Assert.That(aim, Is.EqualTo(GMath.DegToRad(PlayerRecoil.PITCH_MAX)));
        }

        [Test]
        public void ThePlayersFirstBulletAfterAPause()
        {
            var w = new WeaponState("ar") { SinceShot = 0.5 };
            Assert.That(PlayerRecoil.PlayerSpread(1.1, w, false, 0.9), Is.EqualTo(0.55));
            w.SinceShot = 0.2;
            w.Bloom = 0.4;
            // on a target with the assist at full strength: (1.5 - 0.3) x 0.35
            Assert.That(PlayerRecoil.PlayerSpread(1.5, w, true, 1.0), Is.EqualTo((1.5 - 0.3) * 0.35).Within(1e-12));
            var sg = new WeaponState("sg") { SinceShot = 5.0 };
            Assert.That(PlayerRecoil.PlayerSpread(2.8, sg, false, 0.0), Is.EqualTo(2.8), "pellets keep their cone");
        }

        [Test]
        public void AShotPastAHeadIsHeard()
        {
            GVec3 from = GVec3.ZERO;
            GVec3 dir = GVec3.FORWARD;
            Assert.That(FighterRules.WhizPoint(new GVec3(1f, 0f, -10f), from, dir, out GVec3 at), Is.True);
            Assert.That(at, Is.EqualTo(new GVec3(0f, 0f, -10f)));
            Assert.That(FighterRules.WhizPoint(new GVec3(0.1f, 0f, -10f), from, dir, out _), Is.False, "too close: a hit or a graze");
            Assert.That(FighterRules.WhizPoint(new GVec3(2f, 0f, -10f), from, dir, out _), Is.False, "too far");
            Assert.That(FighterRules.WhizPoint(new GVec3(1f, 0f, -1f), from, dir, out _), Is.False, "behind the muzzle's first 2 m");
        }
    }
}
