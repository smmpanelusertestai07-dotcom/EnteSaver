// Squad lane STEP 1: tests/team_rules_unit.gd's checks of TeamRules' side (the knock numbers, the rosters, the round
// goal), engine-free; the spawns' are TeamRulesGoldenTests' (on the map's spawns), the fighters' FighterTeamTests'.
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;

namespace WolfArena.Core.Rules.Tests
{
    [TestFixture]
    [Category("Golden")]
    public sealed class TeamRulesTests
    {
        static readonly string[] BotNames = { "KAI", "REX", "VIPER", "NOVA", "BLAZE", "GHOST", "RAPTOR", "ONYX", "TITAN", "ZED" };

        static GDict Host() => new GDict { { "id", "AAAA" }, { "name", "HOSTY" }, { "bundle", "neon" } };
        static GDict Guest() => new GDict { { "id", "BBBB" }, { "name", "GUESTY" }, { "bundle", "royal" } };
        static List<object> Roster(GDict m) => (List<object>)m["roster"];
        static GDict Entry(GDict m, int i) => (GDict)Roster(m)[i];

        [Test]
        public void TheKnockBleedAndReviveNumbers()
        {
            Assert.That(TeamRules.KNOCK_HP == 100.0 && TeamRules.BLEED_S == 30.0 && TeamRules.KNOCK_SPEED == 0.8
                && TeamRules.REVIVE_S == 5.0 && TeamRules.REVIVE_HP == 50.0 && TeamRules.REVIVE_RANGE == 2.0, Is.True,
                "knock / bleed / revive numbers");
        }

        [Test]
        public void TheBleedTakesKnockHpOverBleedSAndStopsAtZero()
        {
            Assert.That(TeamRules.Bleed(TeamRules.KNOCK_HP, TeamRules.BLEED_S), Is.EqualTo(0.0));
            Assert.That(TeamRules.Bleed(TeamRules.KNOCK_HP, TeamRules.BLEED_S * 0.5), Is.EqualTo(TeamRules.KNOCK_HP * 0.5).Within(1e-12));
            Assert.That(TeamRules.Bleed(1.0, 10.0), Is.EqualTo(0.0), "never below 0");
        }

        [Test]
        public void TrainingSquadIsThePlayerAndSevenBotsFourATeam()
        {
            GDict m = TeamRules.OfflineMatch(4, "training", 1, "ME", "neon");
            List<object> roster = Roster(m);
            int team0 = 0;
            foreach (object e in roster)
            {
                if (GV.Int(((GDict)e)["team"]) == 0)
                    team0++;
            }
            Assert.That(roster.Count == 8 && team0 == 4 && !(bool)Entry(m, 0)["bot"] && (bool)Entry(m, 1)["bot"]
                && GV.Int(m["my_slot"]) == 0 && !(bool)m["online"] && (string)m["mode_id"] == "training", Is.True,
                "TRAINING SQUAD: the player and 7 bots, 4 a team");
            Assert.That(Entry(m, 0)["name"], Is.EqualTo("ME"));
            Assert.That(Entry(m, 1)["name"], Is.EqualTo(""), "a bot's name is the arena's to pick");
        }

        [TestCase(true)]
        [TestCase(false)]
        public void TwoPhonesBuildTheSameRoster(bool coop)
        {
            GDict a = TeamRules.LinkMatch(2, coop, Host(), Guest(), true, 1234, BotNames);
            GDict b = TeamRules.LinkMatch(2, coop, Host(), Guest(), false, 1234, BotNames);
            int gs = coop ? 1 : 2;
            Assert.That(GV.Equal(a["roster"], b["roster"]), Is.True, "the same roster on both phones");
            Assert.That(GV.Int(a["my_slot"]), Is.EqualTo(0));
            Assert.That(GV.Int(b["my_slot"]), Is.EqualTo(gs));
            Assert.That(Entry(b, gs)["name"], Is.EqualTo("GUESTY"));
            Assert.That(GV.Int(Entry(b, gs)["team"]), Is.EqualTo(coop ? 0 : 1));
            Assert.That((string)Entry(a, 3)["name"], Does.StartWith("BOT "));
        }

        [Test]
        public void TeamMatchesHaveARoundGoal()
        {
            Assert.That(TeamRules.TeamRoundsToWin(null, false), Is.EqualTo(TeamRules.TEAM_ROUNDS_TO_WIN));
            Assert.That(TeamRules.TeamRoundsToWin(null, false), Is.GreaterThanOrEqualTo(1), "team matches have a round goal");
            Assert.That(TeamRules.TeamRoundsToWin("2", false), Is.EqualTo(2), "LW_ROUNDS_TO_WIN in a test run");
            Assert.That(TeamRules.TeamRoundsToWin("0", false), Is.EqualTo(1), "at least 1");
            Assert.That(TeamRules.TeamRoundsToWin("2", true), Is.EqualTo(TeamRules.TEAM_ROUNDS_TO_WIN), "never in a release build");
        }

        [Test]
        public void LinkRosterRefusesWhatCannotBePlayed()
        {
            List<object> Two(int teamB) => new List<object>
            {
                new GDict { { "slot", 0L }, { "id", "A" }, { "name", "PA" }, { "bundle", "neon" }, { "team", 0L } },
                new GDict { { "slot", 1L }, { "id", "B" }, { "name", "PB" }, { "bundle", "neon" }, { "team", (long)teamB } },
            };
            GDict ok = TeamRules.LinkRoster(2, Two(1), "B", "A", 7);
            Assert.That(GV.Int(ok["my_slot"]), Is.EqualTo(1));
            Assert.That(ok["host"], Is.EqualTo(false));
            Assert.That(ok["multi"], Is.EqualTo(true));
            Assert.That(TeamRules.LinkRoster(3, Two(1), "B", "A", 7).IsEmpty(), Is.True, "a size other than 2 / 4");
            Assert.That(TeamRules.LinkRoster(2, Two(0), "B", "A", 7).IsEmpty(), Is.True, "a team empty");
            Assert.That(TeamRules.LinkRoster(2, Two(1), "Z", "A", 7).IsEmpty(), Is.True, "this phone not in it");
        }

        // STEP 2: the team arena's own numbers (team_arena.gd's, and arena.gd's DEATH_SETTLE_S it settles a round with)
        [Test]
        public void TheTeamArenasNumbers()
        {
            Assert.That(TeamRules.TEAM_PREP_S == 10.0 && TeamRules.REVIVE_CANCEL_M == 2.5 && TeamRules.SHADOW_CUT_M == 15.0
                && TeamRules.SHADOW_CUT_S == 0.25 && TeamRules.DEATH_SETTLE_S == 0.35, Is.True,
                "prep / revive cancel / shadow cut / settle numbers");
            Assert.That(TeamRules.REVIVE_CANCEL_M, Is.GreaterThan(TeamRules.REVIVE_RANGE), "a revive started in range holds a step away");
        }

        [Test]
        public void TheBiggestTeamMatchFitsTheArena()
        {
            Assert.That(Roster(TeamRules.OfflineMatch(4, "training", 1, "ME", "neon")).Count, Is.EqualTo(TeamRules.MAX_FIGHTERS),
                "TRAINING SQUAD: two teams of 4");
            Assert.That(Roster(TeamRules.LinkMatch(4, false, Host(), Guest(), true, 99, BotNames)).Count,
                Is.LessThanOrEqualTo(TeamRules.MAX_FIGHTERS), "a linked SQUAD");
        }
    }
}
