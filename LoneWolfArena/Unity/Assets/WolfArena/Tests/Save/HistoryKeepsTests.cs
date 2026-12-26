// What HISTORY keeps of a match beside its result (GameState.HistoryEntry): where it was played, and in a team how many mates he got up.
// Both only when they are known: a match from before has neither, and an old profile stays as it is.
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Save.Tests
{
    public class HistoryKeepsTests
    {
        MemoryFiles files;
        FakeClock clock;
        GameState gs;

        [SetUp]
        public void ANewPlayer()
        {
            files = new MemoryFiles();
            clock = new FakeClock { UnixTime = 1767587400.0 };
            gs = Load();
        }

        GameState Load()
        {
            CarryOver.ResetForTests();
            var g = new GameState(files, clock, ProfileTests.TestGuard(null), null);
            g.LoadProfile();
            return g;
        }

        static GDict Result(string mode, object map, object revives = null)
        {
            var r = new GDict
            {
                ["mode_id"] = mode, ["won"] = true, ["kills"] = 5L, ["damage"] = 900L, ["headshots"] = 2L, ["deaths"] = 1L, ["xp"] = 100L,
                ["enemy"] = "Rex", ["enemy_id"] = "", ["score_player"] = 5L, ["score_bot"] = 2L,
            };
            if (map != null)
                r["map"] = map;
            if (revives != null)
                r["revives"] = revives;
            if (mode == "duo")
            {
                r["team"] = true;
                r["team_size"] = 2L;
            }
            return r;
        }

        static GDict Last(GameState g) => (GDict)((List<object>)g.Profile["history"])[0];

        [Test]
        public void AMatchKeepsWhereItWasPlayed()
        {
            gs.RecordMatch(Result("training", "Cargo Cage"));
            Assert.AreEqual("CARGO CAGE", Last(gs)["map"]);
            Assert.AreEqual("CARGO CAGE", Last(Load())["map"], "after the next start");
        }

        [Test]
        public void WithoutANameNothingIsWritten()
        {
            foreach (object map in new object[] { null, "", "   ", 7L })
            {
                gs.RecordMatch(Result("training", map));
                Assert.IsFalse(Last(gs).Has("map"), "map " + map);
            }
            Assert.IsFalse(Last(Load()).Has("map"));
            Assert.AreEqual(GameState.MAP_NAME_MAX,
                ((string)GameState.HistoryEntry(new GDict { ["result"] = "won", ["map"] = new string('A', 90) })["map"]).Length, "a damaged one");
        }

        [Test]
        public void InATeamTheMatesHeGotUpAreKept()
        {
            gs.RecordMatch(Result("duo", "Coach Shed", 3L));
            Assert.AreEqual(3L, Last(gs)["revives"]);
            Assert.AreEqual(3L, Last(Load())["revives"]);
            gs.RecordMatch(Result("duo", "Coach Shed", 0L));
            Assert.IsFalse(Last(gs).Has("revives"), "nobody was down");
            gs.RecordMatch(Result("lonewolf", "Coach Shed", 3L));
            Assert.IsFalse(Last(gs).Has("revives"), "alone there is no mate");
        }
    }
}
