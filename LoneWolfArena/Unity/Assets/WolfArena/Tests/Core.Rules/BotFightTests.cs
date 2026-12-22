// Brain lane: WolfArena.Core.Rules.BotFight beyond the golden's aim sums (BotFightGoldenTests): _choose_arm's every
// branch (the gun, the sidearm drawn up close for an empty magazine but not for a reload past 60 %, back to the gun, the
// fists for a dry kit, a kit with no sidearm), the aim error's shape and the goal under the neck.
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;

namespace WolfArena.Core.Rules.Tests
{
    [TestFixture]
    [Category("Golden")]
    public sealed class BotFightTests
    {
        static readonly BotFight.Arm Full = new BotFight.Arm(30, 90, false, 0.0);
        static readonly BotFight.Arm EmptyMag = new BotFight.Arm(0, 90, false, 0.0);
        static readonly BotFight.Arm Dry = new BotFight.Arm(0, 0, false, 0.0);
        static readonly BotFight.Arm SideFull = new BotFight.Arm(12, 24, false, 0.0);
        static readonly BotFight.Arm SideEmptyMag = new BotFight.Arm(0, 24, false, 0.0);

        [Test]
        public void TheGunStaysWhileItHasRounds()
        {
            Assert.That(BotFight.ChooseArm(Weapons.GUN, Full, SideFull, 3.0), Is.EqualTo(-1));
            Assert.That(BotFight.ChooseArm(Weapons.GUN, EmptyMag, SideFull, 8.5), Is.EqualTo(-1), "past SIDEARM_DRAW_M: a reload");
        }

        [Test]
        public void AnEmptyMagazineUpCloseDrawsTheSidearm()
        {
            Assert.That(BotFight.ChooseArm(Weapons.GUN, EmptyMag, SideFull, 8.0), Is.EqualTo(Weapons.SIDE), "within 8 m, included");
            var reloadingEarly = new BotFight.Arm(0, 60, true, 0.6);
            Assert.That(BotFight.ChooseArm(Weapons.GUN, reloadingEarly, SideFull, 2.0), Is.EqualTo(Weapons.SIDE), "60 %: not past it");
            var reloadingLate = new BotFight.Arm(0, 60, true, 0.61);
            Assert.That(BotFight.ChooseArm(Weapons.GUN, reloadingLate, SideFull, 2.0), Is.EqualTo(-1), "past 60 %: the reload ends");
            Assert.That(BotFight.ChooseArm(Weapons.GUN, EmptyMag, SideEmptyMag, 2.0), Is.EqualTo(-1), "an empty sidearm stays put");
            Assert.That(BotFight.ChooseArm(Weapons.GUN, EmptyMag, null, 2.0), Is.EqualTo(-1), "no sidearm in the kit");
        }

        [Test]
        public void ADryGunGoesForTheSidearmOrTheFists()
        {
            Assert.That(BotFight.ChooseArm(Weapons.GUN, Dry, SideFull, 30.0), Is.EqualTo(Weapons.SIDE));
            Assert.That(BotFight.ChooseArm(Weapons.GUN, Dry, Dry, 30.0), Is.EqualTo(Weapons.FISTS));
            Assert.That(BotFight.ChooseArm(Weapons.GUN, Dry, null, 30.0), Is.EqualTo(Weapons.FISTS));
            var lastReload = new BotFight.Arm(0, 0, true, 0.2);
            Assert.That(BotFight.ChooseArm(Weapons.GUN, lastReload, Dry, 30.0), Is.EqualTo(-1), "a reload coming: not dry");
        }

        [Test]
        public void TheSidearmGoesBackForTheGun()
        {
            Assert.That(BotFight.ChooseArm(Weapons.SIDE, EmptyMag, SideFull, 5.0), Is.EqualTo(-1), "the gun's reserve waits");
            Assert.That(BotFight.ChooseArm(Weapons.SIDE, EmptyMag, SideFull, 12.5), Is.EqualTo(Weapons.GUN), "past SIDEARM_KEEP_M");
            Assert.That(BotFight.ChooseArm(Weapons.SIDE, EmptyMag, SideFull, 12.0), Is.EqualTo(-1), "12 m: kept");
            Assert.That(BotFight.ChooseArm(Weapons.SIDE, EmptyMag, SideEmptyMag, 3.0), Is.EqualTo(Weapons.GUN), "its magazine empty");
            var sideReloading = new BotFight.Arm(0, 12, true, 0.5);
            Assert.That(BotFight.ChooseArm(Weapons.SIDE, Full, sideReloading, 3.0), Is.EqualTo(Weapons.GUN), "even with its reload begun");
            Assert.That(BotFight.ChooseArm(Weapons.SIDE, Dry, SideEmptyMag, 3.0), Is.EqualTo(-1), "its reload is all that is left");
            Assert.That(BotFight.ChooseArm(Weapons.SIDE, Dry, Dry, 3.0), Is.EqualTo(Weapons.FISTS));
        }

        [Test]
        public void TheFistsTakeWhateverHasRounds()
        {
            Assert.That(BotFight.ChooseArm(Weapons.FISTS, EmptyMag, SideFull, 3.0), Is.EqualTo(Weapons.GUN));
            Assert.That(BotFight.ChooseArm(Weapons.FISTS, Dry, SideEmptyMag, 3.0), Is.EqualTo(Weapons.SIDE));
            Assert.That(BotFight.ChooseArm(Weapons.FISTS, Dry, Dry, 3.0), Is.EqualTo(-1));
            Assert.That(BotFight.ChooseArm(Weapons.FISTS, Dry, null, 3.0), Is.EqualTo(-1));
        }

        [Test]
        public void TheErrorWidensForANewMovingCrouchingTarget()
        {
            Assert.That(BotFight.ErrorDeg(2.0, 1e9, 0.0, false), Is.EqualTo(2.0 * 0.75), "tracked long, standing still");
            Assert.That(BotFight.ErrorDeg(2.0, 0.0, 0.0, false), Is.EqualTo(2.0 * 2.4 * 0.75).Within(1e-12), "a new sight");
            Assert.That(BotFight.ErrorDeg(2.0, 1e9, 5.0, false), Is.EqualTo(2.0 * 1.35).Within(1e-12), "5 m/s");
            Assert.That(BotFight.ErrorDeg(2.0, 1e9, 0.0, true), Is.EqualTo(2.0 * 0.75 * 1.1).Within(1e-12), "crouching");
        }

        [Test]
        public void TheAimErrorDrawsFourTimesAndStaysWithinItsWidth()
        {
            var rng = new Pcg32(7);
            var copy = new Pcg32(7);
            GVec3 err = BotFight.NextAimErr(GVec3.ZERO, 5.0, 20f, rng);
            for (int i = 0; i < 4; i++)
                copy.Randf();
            Assert.That(rng.State, Is.EqualTo(copy.State));
            // from zero, 0.6 of the way to a vector no longer than tan(5 deg) x 20 m
            Assert.That(err.Length(), Is.LessThanOrEqualTo(0.6 * System.Math.Tan(5.0 * System.Math.PI / 180.0) * 20.0 + 1e-5));
            float w = BotFight.ERR_LERP;
            float back = 1f + (0f - 1f) * w;            // Godot's lerp in float32
            Assert.That(BotFight.NextAimErr(new GVec3(1f, 0f, 0f), 0.0, 20f, new Pcg32(1)), Is.EqualTo(new GVec3(back, 0f, 0f)),
                "no width: 0.6 of the way back to the point");
        }

        [Test]
        public void EasyAndNormalChestAimStaysUnderTheNeck()
        {
            GVec3 chest = new GVec3(0f, 1.3f, 0f), up = new GVec3(0f, 0.5f, 0f);
            Assert.That(BotFight.AimGoal(chest, up, 0, false).y, Is.EqualTo((float)(1.3f + 0.12)));
            Assert.That(BotFight.AimGoal(chest, up, 1, false).y, Is.EqualTo((float)(1.3f + 0.12)));
            Assert.That(BotFight.AimGoal(chest, up, 2, false).y, Is.EqualTo(1.8f), "HARD: anywhere");
            Assert.That(BotFight.AimGoal(chest, up, 0, true).y, Is.EqualTo(1.8f), "a head burst: anywhere");
            Assert.That(BotFight.AimGoal(chest, -up, 0, false).y, Is.EqualTo((chest - up).y), "under it: as it is");
        }
    }
}
