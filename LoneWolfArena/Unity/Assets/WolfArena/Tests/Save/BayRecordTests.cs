// A match on MONSOON BAY in the profile (GameState.BAY_MODE): counted in the totals and in a row of its own, which an old profile
// has not; HISTORY keeps the place and how many they were; today's task goes on with it.
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Save.Tests
{
    public class BayRecordTests
    {
        MemoryFiles files;
        FakeClock clock;
        GameState gs;

        [SetUp]
        public void ANewPlayer()
        {
            files = new MemoryFiles();
            clock = new FakeClock { UnixTime = 1767587400.0 };       // Monday 5 January 2026, 10:00 in India
            gs = Load();
        }

        GameState Load()
        {
            CarryOver.ResetForTests();
            var g = new GameState(files, clock, ProfileTests.TestGuard(null), null);
            g.LoadProfile();
            return g;
        }

        static GDict Result(long place, long kills = 0, bool left = false, string enemy = "Rex")
        {
            var r = new GDict
            {
                ["mode_id"] = GameState.BAY_MODE, ["won"] = place == 1 && !left, ["place"] = place, ["men"] = 20L, ["kills"] = kills,
                ["damage"] = 320L, ["headshots"] = 1L, ["shots"] = 40L, ["hits"] = 12L, ["deaths"] = place == 1 || left ? 0L : 1L, ["time"] = 190.0,
                ["xp"] = left ? 0L : 186L, ["enemy"] = enemy, ["enemy_id"] = "", ["score_player"] = 0L, ["score_bot"] = 0L,
            };
            if (left)
                r["left"] = true;
            return r;
        }

        GDict Row(GameState g) => ((GDict)g.Profile["modes"]).Get(GameState.BAY_MODE) as GDict;
        GDict Last(GameState g) => (GDict)((List<object>)g.Profile["history"])[0];

        [Test]
        public void AProfileFromBeforeHasNoSuchRowAndLoads()
        {
            Assert.IsNull(Row(gs));
            gs.CountMatch("training");
            GameState again = Load();
            Assert.IsNull(Row(again), "a row nobody played");
            Assert.AreEqual(1L, again.Profile["matches"]);
        }

        [Test]
        public void AMatchCountsInTheTotalsAndInItsOwnRow()
        {
            gs.CountMatch(GameState.BAY_MODE);
            gs.RecordMatch(Result(1, 4));
            foreach (GameState g in new[] { gs, Load() })
            {
                Assert.AreEqual(1L, g.Profile["matches"]);
                Assert.AreEqual(1L, g.Profile["wins"]);
                Assert.AreEqual(4L, g.Profile["kills"]);
                Assert.AreEqual(186L, g.Profile["xp"]);
                Assert.AreEqual(0L, g.Profile["deaths"]);
                Assert.AreEqual(1L, Row(g)["matches"]);
                Assert.AreEqual(1L, Row(g)["wins"]);
                Assert.AreEqual(4L, Row(g)["kills"]);
                Assert.AreEqual(0L, ((GDict)((GDict)g.Profile["modes"])["training"])["matches"], "it is no TRAINING GROUND");
                Assert.AreEqual("won", Last(g)["result"]);
                Assert.AreEqual(1L, Last(g)["place"]);
                Assert.AreEqual(20L, Last(g)["men"]);
            }
            Assert.AreEqual("MONSOON BAY", gs.ModeName(GameState.BAY_MODE));
        }

        [Test]
        public void WhoIsOutKeepsHisPlaceAndWhoLeavesIsLeft()
        {
            gs.CountMatch(GameState.BAY_MODE);
            gs.RecordMatch(Result(4, 2));
            Assert.AreEqual("lost", Last(gs)["result"]);
            Assert.AreEqual(4L, Last(gs)["place"]);
            Assert.AreEqual("REX", Last(gs)["enemy"], "as the page writes names");
            Assert.AreEqual(1L, gs.Profile["deaths"]);
            gs.CountMatch(GameState.BAY_MODE);
            gs.RecordMatch(Result(11, 0, true, ""));
            Assert.AreEqual("left", Last(gs)["result"]);
            Assert.AreEqual(11L, Last(gs)["place"]);
            Assert.AreEqual(186L, gs.Profile["xp"], "a match left gives nothing");
            Assert.AreEqual(2L, Row(gs)["matches"]);
            Assert.AreEqual(0L, Row(gs)["wins"]);
        }

        [Test]
        public void APlaceThatMakesNoSenseStaysInItsRoom()
        {
            GDict h = GameState.HistoryEntry(new GDict { ["result"] = "lost", ["mode"] = "bay", ["place"] = 55L, ["men"] = 20L });
            Assert.AreEqual(20L, h["place"]);
            h = GameState.HistoryEntry(new GDict { ["result"] = "lost", ["mode"] = "bay", ["place"] = "x" });
            Assert.AreEqual(1L, h["place"]);
            Assert.AreEqual(2L, h["men"]);
            Assert.IsFalse(GameState.HistoryEntry(new GDict { ["result"] = "won", ["mode"] = "duo", ["place"] = 3L }).Has("place"));
        }

        [Test]
        public void TodaysTaskGoesOnWithItAndSaysHowFar()
        {
            gs.Today();
            var b = (GDict)gs.Profile["day"];
            b["task"] = "kills";
            GDict r = Result(9, 3);
            gs.RecordMatch(r);
            var t = (GDict)r["today"];
            Assert.AreEqual("GET 5 KILLS", t["words"]);
            Assert.AreEqual(0L, t["before"]);
            Assert.AreEqual(3L, t["have"]);
            Assert.AreEqual(5L, t["goal"]);
            Assert.AreEqual(1L, t["days"]);
            Assert.IsFalse(r.Has("day_xp"));
            r = Result(7, 4);
            gs.RecordMatch(r);
            t = (GDict)r["today"];
            Assert.AreEqual(3L, t["before"]);
            Assert.AreEqual(5L, t["have"]);
            Assert.AreEqual(DayBoard.TASK_XP, r["day_xp"]);
            r = Result(7, 0, true);
            gs.RecordMatch(r);
            Assert.IsFalse(r.Has("today"), "a match left says nothing of today");
        }

        [Test]
        public void AWinThereIsARoundWonAndAModeOfItsOwn()
        {
            gs.Today();
            Assert.AreEqual("round", ((GDict)gs.Profile["day"])["task"]);
            GDict r = Result(1, 1);
            gs.RecordMatch(r);
            Assert.AreEqual(DayBoard.TASK_XP, r["day_xp"]);
            var b = (GDict)gs.Profile["day"];
            b["task"] = "modes";
            b["have"] = 0L;
            gs.RecordMatch(Result(5));
            gs.RecordMatch(Result(6));
            Assert.AreEqual(1L, b["have"]);
            Assert.AreEqual("bay", ((GDict)Load().Profile["day"])["seen"]);
        }
    }
}
