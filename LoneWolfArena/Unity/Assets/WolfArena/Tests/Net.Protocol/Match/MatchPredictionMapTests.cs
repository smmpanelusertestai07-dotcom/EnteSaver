// mapslot lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Match/MatchPredictionMapTests.cs. The prediction's world is the
// map the room's WELCOME names (MatchPrediction.OnMap): its boxes and its spawn barriers, and the first arena's again in a
// room that plays that one.
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules.Map;
using WolfArena.Core.Rules.Motion;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Net.Protocol.Tests.Match
{
    [Category("Golden")]
    public class MatchPredictionMapTests
    {
        const byte YARD = 250;
        const sbyte Full = 127;
        const double PlusX = -1.5707963267948966;       // the look of side A's spawn: into the hall, along +X
        const double Half = 0.36;                       // the body's half width (fighter.gd's box: 0.72 m)

        // a floor, a barrier's face at x = 2 and its turned copy, a wall's face at x = 4
        static MapData Yard()
        {
            MapBox Box(int i, double x, double y, double z, double hx, double hy, double hz, bool barrier = false) =>
                new MapBox(i, x, y, z, hx, hy, hz, 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, false, barrier);
            return new MapData(YARD, "YARD", 30f, 12f, new GVec3(0f, 0f, 0f), PlusX, new GVec3(0f, 0f, 0f), -PlusX,
                new GVec3(0f, 0f, 0f), 40f, new GRect2(-30f, -15f, 60f, 30f), new[]
                {
                    Box(0, 0, -0.5, 0, 40, 0.5, 40), Box(1, 2.25, 2, 0, 0.25, 2, 3, true), Box(2, -2.25, 2, 0, 0.25, 2, 3, true),
                    Box(3, 4.5, 2, 0, 0.5, 2, 3),
                });
        }

        static MatchWelcome Welcome(byte map) => new MatchWelcome {
            Proto = 1, Map = map, TickHz = 60, SnapEvery = 2, InputBatch = 2, Hp = 200, Speed = 100, Jump = 100,
        };

        static MatchSelf At(double x) => new MatchSelf {
            X = x, FloorNy = 1, Stance = MatchStance.Stand, Flags = MeFlags.Alive | MeFlags.OnFloor, SinceShotS = double.NaN, Hp = 200,
            Hand = MatchKit.Gun, Gun = 0, GunMag = 30, GunReserve = -1, SideMag = 12, SideReserve = -1, Medkits = 2,
            Partner = MatchProtocol.None,
        };

        // where a run along +X ends that starts at (x, 0, 0), in a room of `map` that is in `phase`, `ticks` ticks on
        static double Run(MatchPrediction p, byte map, double x, MatchPhase phase, int ticks)
        {
            var own = new MatchOwnFighter(p);
            own.OnWelcome(Welcome(map));
            uint seq = 0;
            void Send(sbyte stick) => own.Sent(seq++, new MatchInputTick {
                MoveY = stick, Yaw = MatchQuant.Yaw16(PlusX), Hand = (byte)MatchKit.Gun, Stance = (byte)MatchStance.Stand,
            }, 0);
            for (int i = 0; i < 4; i++) Send(0);
            own.OnSnapshot(At(x), 1, phase, 0);
            Assert.That(own.Predicted, Is.True, "map " + map + ", " + phase);
            for (int i = 0; i < ticks; i++)
            {
                Send(Full);
                own.OnSnapshot(At(x), 1, phase, 0);     // (the room's word stands still: the run is the phone's own)
            }
            Assert.That(own.Predicted, Is.True);
            return own.TruthX;
        }

        [Test]
        public void TheFighterMovesThroughTheRoomsOwnMapAndItsOwnBarriers()
        {
            using (Maps.WithForTests(Yard()))
            {
                MatchPrediction p = MatchPrediction.OnMap();
                Assert.That(p.Map, Is.EqualTo(Maps.First), "the first arena until a room says");

                Assert.That(Run(p, YARD, 0, MatchPhase.Fight, 80), Is.EqualTo(4 - Half).Within(0.02), "the yard's wall");
                Assert.That(p.OnTheMap, Is.True);
                Assert.That(p.Map, Is.EqualTo(YARD));
                Assert.That(Run(p, YARD, 0, MatchPhase.Prep, 80), Is.EqualTo(2 - Half).Within(0.02), "its barrier, up in the PREP");
                Assert.That(Run(p, YARD, 0, MatchPhase.Fight, 80), Is.EqualTo(4 - Half).Within(0.02), "and down in the fight");

                // the first arena's room again: its start and its barrier (its face at x = -21.05)
                double wall = Run(p, MatchProtocol.MapCargoCage, -23, MatchPhase.Prep, 80);
                Assert.That(p.Map, Is.EqualTo(Maps.CargoCage));
                Assert.That(wall, Is.EqualTo(-21.05 - Half).Within(0.02));
                Assert.That(Run(p, MatchProtocol.MapCargoCage, -23, MatchPhase.Fight, 80), Is.GreaterThan(-20.0), "through it in the fight");
            }
        }

        [Test]
        public void ARoomsNewMapHasItsBarriersDownUntilItsPrepAndNoWallOfTheMapBefore()
        {
            using (Maps.WithForTests(Yard()))
            {
                MatchPrediction p = MatchPrediction.OnMap();
                Assert.That(Run(p, MatchProtocol.MapCargoCage, -23, MatchPhase.Prep, 80), Is.LessThan(-21.0));
                p.WallUp(3, 2.0, 0.0, 0.0, PlusX);      // a shield wall of that match, where the yard's run goes
                Assert.That(Run(p, YARD, 0, MatchPhase.Fight, 80), Is.EqualTo(4 - Half).Within(0.02));
                p.WallGone(3);                          // (a word about a wall that is not there: nothing)
                Assert.That(Run(p, YARD, 0, MatchPhase.Fight, 80), Is.EqualTo(4 - Half).Within(0.02));
            }
        }

        [Test]
        public void ARoomOnAMapThisGameHasNotGotIsNotPredicted()
        {
            MatchPrediction p = MatchPrediction.OnMap();
            var own = new MatchOwnFighter(p);
            own.OnWelcome(Welcome(YARD));
            Assert.That(p.OnTheMap, Is.False);
            Assert.That(p.Map, Is.EqualTo(Maps.First), "the world it has");
            own.OnWelcome(Welcome(MatchProtocol.MapCargoCage));
            Assert.That(p.OnTheMap, Is.True);
        }
    }
}
