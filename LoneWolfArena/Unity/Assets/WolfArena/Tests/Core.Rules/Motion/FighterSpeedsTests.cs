// The speeds a fighter moves at in the game (FighterMotion's own; the recorded runs in Goldens/ are played at the speeds of the day
// they were recorded: FighterMotion.Speeds). The room's table has the same numbers (server/match/src/core/gen/weapons.js, made from
// scripts/fighter.gd by tools/match/gen_tables.py): MatchPredictionGoldenTests moves a phone beside the room with them.
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using WolfArena.Core.Rules.Net;

namespace WolfArena.Core.Rules.Tests
{
    public sealed class FighterSpeedsTests
    {
        static readonly MotionWorld NoWorld = new MotionWorld();

        static FighterMotionState At(Stance stance = Stance.Stand, float ahead = 1f, bool sprint = false, bool sight = false, bool heals = false)
        {
            FighterMotionState s = FighterMotion.Spawn(new GVec3(0f, 0f, 0f), 0.0, NoWorld);
            s.Stance = stance;
            s.MoveDir = new GVec2(0f, ahead);
            s.Sprinting = sprint;
            s.Ads = sight;
            s.Healing = heals;
            return s;
        }

        [Test]
        public void AFighterRunsCrouchesAndCrawlsAtTheGamesSpeeds()
        {
            Assert.That(FighterMotion.MoveSpeed(At()), Is.EqualTo(4.05), "the run");
            Assert.That(FighterMotion.MoveSpeed(At(sprint: true)), Is.EqualTo(5.65), "the sprint");
            Assert.That(FighterMotion.MoveSpeed(At(Stance.Crouch)), Is.EqualTo(2.35), "crouched");
            Assert.That(FighterMotion.MoveSpeed(At(Stance.Prone)), Is.EqualTo(1.17), "the crawl");
            Assert.That(FighterMotion.MoveSpeed(At(sight: true)), Is.EqualTo(4.05 * 0.4).Within(1e-9), "the sight open");
            Assert.That(FighterMotion.MoveSpeed(At(heals: true)), Is.EqualTo(4.05 * 0.6).Within(1e-9), "a med kit in the hands");
            Assert.That(FighterMotion.MoveSpeed(At(ahead: 0.2199f)), Is.EqualTo(1.85).Within(1e-3), "the walk of a light push");
            Assert.That(FighterMotion.MoveSpeed(At(ahead: 0.15f)), Is.EqualTo(1.26).Within(0.002), "a lighter one: slower");
            Assert.That(FighterMotion.MoveSpeed(At(ahead: 0.25f)), Is.EqualTo(4.05), "a quarter of the stick already runs");
            FighterMotionState down = At();
            down.Knocked = true;
            Assert.That(FighterMotion.MoveSpeed(down), Is.EqualTo(0.8), "knocked");
        }

        [Test]
        public void TheFastestStepOfAllStaysUnderWhatASmoothedOpponentMayRun()
        {
            double hands = Weapons.MoveMult(Weapons.DEFS["fists"]);
            FighterMotionState s = At(sprint: true);
            s.MoveMult = hands;
            Assert.That(FighterMotion.MoveSpeed(s), Is.EqualTo(6.78).Within(1e-9), "the sprint with empty hands");
            Assert.That(FighterMotion.MoveSpeed(s), Is.LessThan(NetSmoother.AHEAD_SPEED));
            foreach (WeaponDef d in Weapons.DEFS.Values)
                Assert.That(Weapons.MoveMult(d), Is.LessThanOrEqualTo(hands), d.Name + ": nobody is faster than with empty hands");
        }

        [Test]
        public void ARecordedRunsSpeedsAreGivenBack()
        {
            using (FighterMotion.Speeds(4.6, 5.5, 1.6, 0.7, 0.7))
            {
                Assert.That(FighterMotion.MoveSpeed(At()), Is.EqualTo(4.6));
                Assert.That(FighterMotion.MoveSpeed(At(Stance.Prone, sight: true)), Is.EqualTo(0.7 * 0.7).Within(1e-9));
                Assert.That(FighterMotion.MoveSpeed(At(ahead: 0.4499f)), Is.EqualTo(1.85).Within(1e-3), "he walked up to here then");
            }
            Assert.That(FighterMotion.MoveSpeed(At()), Is.EqualTo(4.05));
        }
    }
}
