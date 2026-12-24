// Looks lane: the gun's kick (CharacterModel.Kick.cs) on the game's own body and guns, its frames played by hand: how far the gun
// goes back and its muzzle up with a shot, that both hands stay on it, that it is over before the next shot, and that nothing a
// shot is reckoned from moves with it.
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    public class GunKickTests
    {
        const double Dt = 1.0 / 100.0;
        GameObject parent;
        readonly List<CharacterModel> models = new List<CharacterModel>();
        Func<double> clock;
        double now;

        public static IEnumerable<string> Guns() => GunHold.Shapes.Select(s => s.Model);

        [SetUp]
        public void HoldTheClock()
        {
            clock = FighterBase.Clock;
            now = 100.0;
            FighterBase.Clock = () => now;
            parent = new GameObject(nameof(GunKickTests));
        }

        [TearDown]
        public void RemoveThem()
        {
            foreach (CharacterModel m in models)
                m.ReleaseGraph();
            models.Clear();
            Object.DestroyImmediate(parent);
            FighterBase.Clock = clock;
        }

        CharacterModel Make(string gun)
        {
            CharacterModel m = CharacterModel.Create(parent.transform, "default");
            Assert.That(m, Is.Not.Null, "the character model (Resources/Art/character)");
            models.Add(m);
            m.SetLoadout(gun);
            return m;
        }

        // one frame of all of them at the same time of the clock, aiming at the shoulder
        void Frame()
        {
            now += Dt;
            foreach (CharacterModel m in models)
            {
                m.RaiseGun();
                m.Tick(new GVec2(0f, 0f), Stance.Stand, true, false, true, Dt);
                m.SetAim(0f, Vector3.forward);
                m.Animate((float)Dt);
                m.EvaluateGraph();
                m.UpdateSkeleton();
            }
        }

        // the gun's drawn place against where it is without the kick: how far its butt (a handgun: its grip) went back along the
        // barrel (m), and how far up it points (degrees)
        static void Off(CharacterModel m, out float back, out float up)
        {
            GunShape s = m.Shape;
            Vector3 butt = s.Stock ? new Vector3(0f, s.ButtY, -s.ButtBack) : Vector3.zero;
            // (they aim level, along Unity's +z: the gun lies there as in its own space)
            Vector3 still = m.MuzzlePosition() - (m.MuzzleLocal - butt), drawn = m.Weapon.TransformPoint(butt);
            up = Mathf.Asin(m.Weapon.forward.y) * Mathf.Rad2Deg;
            back = still.z - drawn.z;
        }

        [TestCaseSource(nameof(Guns))]
        public void AShotKicksTheGunBackAndUp_BothHandsWithIt(string gun)
        {
            CharacterModel m = Make(gun);
            for (int i = 0; i < 80; i++)
                Frame();
            Assert.That(m.ArmsUp(), Is.True, "the gun is up");
            Off(m, out float back0, out float up0);
            Assert.That(back0, Is.EqualTo(0f).Within(1e-5f), "no shot, no kick");
            Assert.That(up0, Is.EqualTo(0f).Within(1e-3f), "he aims level");
            float right0 = m.HoldErrorRight, left0 = m.HoldErrorLeft;
            bool big = CharacterModel.KicksBig(gun);
            float wantBack = CharacterModel.KICK_BACK;
            float wantUp = big ? CharacterModel.KICK_UP_BIG : CharacterModel.KICK_UP;
            float whole = big ? CharacterModel.KICK_S_BIG : CharacterModel.KICK_S;
            m.OnFire();
            float mostBack = 0f, mostUp = 0f, lastUp = float.MaxValue;
            int seen = 0;
            for (int i = 1; i * Dt < whole + 0.03; i++)
            {
                Frame();
                Off(m, out float back, out float up);
                float turned = up - up0;
                mostBack = Mathf.Max(mostBack, back);
                mostUp = Mathf.Max(mostUp, turned);
                if (back > 0.004f)
                    seen++;
                Assert.That(m.HoldErrorRight, Is.LessThan(right0 + 0.004f), "frame " + i + ": the firing hand on the grip");
                Assert.That(m.HoldErrorLeft, Is.LessThan(left0 + 0.012f), "frame " + i + ": the other hand on the gun");
                Assert.That(turned, Is.LessThanOrEqualTo(lastUp + 0.05f), "it comes down evenly");
                lastUp = turned;
                if (i * Dt >= whole)
                    Assert.That(back, Is.EqualTo(0f).Within(1e-5f), "over " + whole + " s after the shot");
            }
            Assert.That(mostBack, Is.InRange(wantBack * 0.9f, wantBack * 1.001f), "back");
            Assert.That(mostUp, Is.InRange(wantUp * 0.9f, wantUp * 1.001f), "up");
            Assert.That(seen * Dt, Is.GreaterThanOrEqualTo(big ? 0.1 : 0.05), "seen in two pictures of 1/30 s");
        }

        [Test]
        public void AShotgunAndASniperKickHarder()
        {
            var big = Guns().Where(CharacterModel.KicksBig).ToArray();
            Assert.That(big, Does.Contain("weapon_sg").And.Contain("weapon_sniper"));
            Assert.That(big, Does.Not.Contain("weapon_ar").And.Not.Contain("weapon_smg").And.Not.Contain("weapon_pistol"));
            foreach (string gun in Guns())
            {
                string c = Weapons.DefOrDefault(gun.Substring("weapon_".Length)).Class;
                Assert.That(CharacterModel.KicksBig(gun), Is.EqualTo(c == "SG" || c == "SNIPER"), gun);
            }
            Assert.That(CharacterModel.KicksBig(null) || CharacterModel.KicksBig("") || CharacterModel.KicksBig("fists"), Is.False);
        }

        // the muzzle a shot leaves from is where it is on a twin whose gun does not kick
        [Test]
        public void WhereAShotLeavesFromDoesNotMoveWithTheKick()
        {
            CharacterModel fires = Make("weapon_ar"), still = Make("weapon_ar");
            for (int i = 0; i < 80; i++)
                Frame();
            fires.Locomotion.OnFire(now);          // (the man's own part of a shot, his chest's: on both of them alike)
            still.Locomotion.OnFire(now);
            fires.OnFire();
            still.Locomotion.OnFire(now);
            for (int i = 0; i < 12; i++)
            {
                Frame();
                Assert.That((fires.MuzzlePosition() - still.MuzzlePosition()).magnitude, Is.LessThan(1e-4f), "frame " + i);
            }
        }

        [Test]
        public void AKickAllocatesNothing()
        {
            CharacterModel m = Make("weapon_ar");
            for (int i = 0; i < 80; i++)
                Frame();
            m.OnFire();
            Frame();
            QuietFrame.AllocatesNothing(() =>
            {
                m.OnFire();
                m.EvaluateGraph();
                m.UpdateSkeleton();
                m.MuzzlePosition();
            }, "a shot's kick");
        }
    }
}
