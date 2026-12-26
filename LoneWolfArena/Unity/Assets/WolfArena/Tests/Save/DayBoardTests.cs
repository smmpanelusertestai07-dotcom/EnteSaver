// TODAY (DayBoard.cs): one task for everybody on one day of India's time, counted from matches played to their end, its points given
// once and by themselves; the week line fills with days played and loses nothing on a day without a match; a clock put back gives
// nothing twice, and a saved block that makes no sense begins again.
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Save.Tests
{
    public class DayBoardTests
    {
        // Monday 5 January 2026, 10:00 in India
        const double MONDAY = 1767587400.0;
        const double DAY = 86400.0;

        MemoryFiles files;
        FakeClock clock;
        GameState gs;

        [SetUp]
        public void ANewPlayerOnAMonday()
        {
            files = new MemoryFiles();
            clock = new FakeClock { UnixTime = MONDAY };
            gs = Load();
        }

        GameState Load()
        {
            CarryOver.ResetForTests();
            var g = new GameState(files, clock, ProfileTests.TestGuard(null), null);
            g.LoadProfile();
            return g;
        }

        static GDict Result(string mode = "lonewolf", long kills = 0, long damage = 0, long rounds = 0, long heads = 0, bool won = false, string enemyId = "")
            => new GDict
            {
                ["mode_id"] = mode, ["kills"] = kills, ["damage"] = damage, ["score_player"] = rounds, ["score_bot"] = 0L, ["headshots"] = heads,
                ["hits"] = heads, ["shots"] = heads, ["won"] = won, ["xp"] = 0L, ["enemy_id"] = enemyId, ["enemy"] = "Rex",
            };

        // The task `id` for today, whatever the day has.
        void Give(string id)
        {
            gs.Today();
            var b = (GDict)gs.Profile["day"];
            b["task"] = id;
            b["have"] = 0L;
        }

        long Xp => (long)gs.Profile["xp"];

        // ---------------------------------------------------------------- the day

        [Test]
        public void ADayBeginsAtMidnightInIndia()
        {
            Assert.That(DayBoard.DayOf(1767551399), Is.EqualTo(20457), "Sunday 4 January 2026, 23:59:59");
            Assert.That(DayBoard.DayOf(1767551400), Is.EqualTo(20458), "Monday 5 January, 00:00");
            Assert.That(DayBoard.PlaceOf(20458), Is.EqualTo(0));
            Assert.That(DayBoard.PlaceOf(20457), Is.EqualTo(6));
            Assert.That(DayBoard.WeekOf(20458), Is.EqualTo(DayBoard.WeekOf(20457) + 1));
            Assert.That(DayBoard.WeekOf(20464), Is.EqualTo(DayBoard.WeekOf(20458)), "Monday to Sunday");
            Assert.That(DayBoard.PlaceOf(0), Is.EqualTo(3), "1 January 1970 was a Thursday");
            Assert.That(DayBoard.DayOf(-19801), Is.EqualTo(-1), "a clock before 1970 still names a day");
        }

        [Test]
        public void EverybodyHasTheSameTaskAndTheNextDayAnotherOne()
        {
            for (long day = 20458; day < 20458 + 70; day++)
            {
                string id = DayBoard.TaskOf(day, true).Id;
                Assert.That(DayBoard.TaskOf(day + 1, true).Id, Is.Not.EqualTo(id), "day " + day);
                Assert.That(DayBoard.TaskOf(day + 7, true).Id, Is.Not.EqualTo(id), "nor is it Monday's task for ever");
                Assert.That(DayBoard.TaskOf(day, false).Id, Is.Not.EqualTo("friend"), "nobody is sent to a friend he does not have");
            }
            var month = Enumerable.Range(20458, 28).Select(d => DayBoard.TaskOf(d, true).Id).Distinct();
            Assert.That(month, Is.EquivalentTo(DayBoard.TASKS.Select(t => t.Id)), "all of them come round");
        }

        [Test]
        public void TheFirstDayIsAnEasyOneAndTheTasksAreShort()
        {
            DayView v = gs.Today();
            Assert.That(v.Task.Id, Is.EqualTo("round"));
            Assert.That((v.Have, v.Done, v.Mask, v.Today, v.Days), Is.EqualTo((0L, false, 0, 0, 0)));
            foreach (DayTask t in DayBoard.TASKS.Append(DayBoard.FIRST))
            {
                Assert.That(t.Words.Length, Is.LessThanOrEqualTo(18), t.Words);
                Assert.That(t.Goal, Is.GreaterThan(0));
                Assert.That(DayBoard.Named(t.Id).Value.Words, Is.EqualTo(t.Words));
            }
            Assert.That(DayBoard.Named("gems"), Is.Null);
        }

        // ---------------------------------------------------------------- the task

        [Test]
        public void ARoundWonOnTheFirstDayGivesItsPointsOnceAndByItself()
        {
            gs.Today();
            GDict lost = Result();
            gs.RecordMatch(lost);
            Assert.That(gs.Today().Done, Is.False);
            Assert.That(lost.Has("day_xp"), Is.False);
            GDict round = Result(rounds: 2);
            gs.RecordMatch(round);
            Assert.That(gs.Today().Done, Is.True);
            Assert.That(gs.Today().Have, Is.EqualTo(1L), "never more than all of it");
            Assert.That(round["day_xp"], Is.EqualTo(DayBoard.TASK_XP));
            Assert.That(Xp, Is.EqualTo(DayBoard.TASK_XP));
            GDict more = Result(rounds: 5, won: true);
            gs.RecordMatch(more);
            Assert.That(more.Has("day_xp"), Is.False);
            Assert.That(Xp, Is.EqualTo(DayBoard.TASK_XP), "once a day");

            GameState again = Load();
            Assert.That(again.Today().Done, Is.True, "after a restart");
            Assert.That(again.Profile["xp"], Is.EqualTo(DayBoard.TASK_XP));
        }

        [Test]
        public void EachTaskCountsWhatItSays()
        {
            var one = new Dictionary<string, (GDict match, long have)>
            {
                ["matches"] = (Result(), 1), ["kills"] = (Result(kills: 3), 3), ["damage"] = (Result(damage: 250), 250),
                ["rounds"] = (Result(rounds: 2), 2), ["heads"] = (Result(heads: 1), 1), ["modes"] = (Result(), 1),
                ["friend"] = (Result(enemyId: "abcdefghijkl"), 0),
            };
            foreach (DayTask t in DayBoard.TASKS)
            {
                Give(t.Id);
                gs.RecordMatch(one[t.Id].match);
                Assert.That(gs.Today().Have, Is.EqualTo(one[t.Id].have), t.Words);
                Assert.That(gs.Today().Task.Id, Is.EqualTo(t.Id));
                Assert.That(gs.Today().Done, Is.False, t.Words);
            }
        }

        [Test]
        public void TwoModesAreTwoDifferentOnes()
        {
            Give("modes");
            gs.RecordMatch(Result("lonewolf"));
            gs.RecordMatch(Result("lonewolf"));
            Assert.That(gs.Today().Have, Is.EqualTo(1L));
            gs.RecordMatch(Result("no such mode"));
            Assert.That(gs.Today().Have, Is.EqualTo(1L));
            GameState again = Load();
            again.RecordMatch(Result("lonewolf"));
            Assert.That(again.Today().Have, Is.EqualTo(1L), "it is remembered over a restart");
            again.RecordMatch(Result("training"));
            Assert.That(again.Today().Done, Is.True);
        }

        [Test]
        public void AFriendIsOneInTheListAgainstOrBesideHim()
        {
            const string id = "abcdefghijkl";
            Give("friend");
            gs.Profile["friends"] = new GDict { [id] = new GDict { ["name"] = "Asha" } };
            gs.RecordMatch(Result(enemyId: "zzzzzzzzzzzz"));
            Assert.That(gs.Today().Done, Is.False);
            GDict team = Result();
            team["rows"] = new List<object> { new GDict { ["id"] = "", ["me"] = true }, new GDict { ["id"] = id } };
            gs.RecordMatch(team);
            Assert.That(gs.Today().Done, Is.True);
            Give("friend");
            gs.RecordMatch(Result(enemyId: id));
            Assert.That(gs.Today().Done, Is.True);
        }

        [TestCase("left")]
        [TestCase("ended")]
        public void AMatchNotPlayedToItsEndCountsForNothing(string how)
        {
            gs.Today();
            GDict r = Result(rounds: 3, kills: 9);
            r[how] = true;
            gs.RecordMatch(r);
            Assert.That((gs.Today().Have, gs.Today().Mask), Is.EqualTo((0L, 0)));
            Assert.That(Xp, Is.Zero);
        }

        [Test]
        public void WhoHasNeverSeenTheBoardKeepsTheProfileHeHad()
        {
            gs.RecordMatch(Result(rounds: 5, won: true));
            Assert.That(gs.Profile.Has("day"), Is.False);
            Assert.That(Xp, Is.Zero);
        }

        // ---------------------------------------------------------------- the week

        [Test]
        public void FourDaysOfSevenFillTheWeekAndAMissedOneTakesNothingAway()
        {
            gs.Today();
            var days = new[] { 0, 2, 3, 6 };                    // Monday, Wednesday, Thursday, Sunday
            for (int i = 0; i < days.Length; i++)
            {
                clock.UnixTime = MONDAY + days[i] * DAY;
                Assert.That(gs.Today().Days, Is.EqualTo(i), "the days before are still there");
                Assert.That(gs.Today().Today, Is.EqualTo(days[i]));
                GDict r = Result();
                gs.RecordMatch(r);
                Assert.That(gs.Today().Played(days[i]), Is.True);
                Assert.That(r.Has("week_xp"), Is.EqualTo(i == 3), "on the fourth");
                gs.RecordMatch(Result());
                Assert.That(gs.Today().Days, Is.EqualTo(i + 1), "a day counts once");
            }
            Assert.That(gs.Today().Played(1), Is.False);
            clock.UnixTime = MONDAY + 7 * DAY;
            Assert.That((gs.Today().Mask, gs.Today().Today), Is.EqualTo((0, 0)), "a new week on Monday");
        }

        [Test]
        public void TheWeeksPointsComeOnce()
        {
            gs.Today();
            long week = 0;
            for (int d = 0; d < 7; d++)
            {
                clock.UnixTime = MONDAY + d * DAY;
                GDict r = Result();
                gs.RecordMatch(r);
                week += r.Get("week_xp") is long xp ? xp : 0;
            }
            Assert.That(week, Is.EqualTo(DayBoard.WEEK_XP));
            Assert.That(gs.Today().Days, Is.EqualTo(7));
            for (int d = 7; d < 11; d++)
            {
                clock.UnixTime = MONDAY + d * DAY;
                GDict r = Result();
                gs.RecordMatch(r);
                week += r.Get("week_xp") is long xp ? xp : 0;
            }
            Assert.That(week, Is.EqualTo(2 * DayBoard.WEEK_XP), "and the next week's again");
        }

        // ---------------------------------------------------------------- clocks

        [Test]
        public void APhonesClockPutBackBringsNoNewTask()
        {
            gs.Today();
            gs.RecordMatch(Result(rounds: 1));
            clock.UnixTime = MONDAY - 3 * DAY;
            Assert.That(gs.Today().Done, Is.True, "still the day it was");
            clock.UnixTime = MONDAY + DAY;
            Assert.That(gs.Today().Done, Is.False, "the next real day has its own");
        }

        [Test]
        public void TheServersClockCountsOnceItIsKnown()
        {
            clock.UnixTime = MONDAY + 400 * DAY;                // the phone's date runs a year ahead
            gs.Today();
            gs.RecordMatch(Result(rounds: 1));
            long xp = Xp;
            gs.ServerClock = (long)(-400 * DAY);
            DayView v = gs.Today();
            Assert.That(v.Today, Is.EqualTo(0), "Monday, as the server says");
            Assert.That(v.Done, Is.True, "nothing a second time on the day it goes back");
            for (int d = 0; d < 4; d++)
            {
                clock.UnixTime = MONDAY + (400 + d) * DAY;
                gs.Today();
                GDict r = Result();
                gs.RecordMatch(r);
                Assert.That(r.Has("week_xp"), Is.False, "nor the week's points");
            }
            Assert.That(gs.Today().Days, Is.EqualTo(4));
            clock.UnixTime = MONDAY + 401 * DAY;
            Assert.That(Xp, Is.GreaterThanOrEqualTo(xp));
            clock.UnixTime = MONDAY + 407 * DAY;
            Assert.That((gs.Today().Done, gs.Today().Days), Is.EqualTo((false, 0)), "from the next week on all is as ever");
        }

        // The app starts again: the profile from its file, and the server has not answered yet.
        void Start(double now)
        {
            gs.SaveProfile();
            clock.UnixTime = now;
            gs = Load();
        }

        [Test]
        public void ADateThatRunsADayAheadGetsTheTrueDayInEveryStart()
        {
            clock.UnixTime = MONDAY + DAY;                      // it is Monday, the phone says Tuesday
            gs = Load();
            Assert.That(gs.Today().Today, Is.EqualTo(1), "a guess");
            gs.ServerClock = (long)-DAY;
            Assert.That((gs.Today().Today, gs.Today().Have, gs.Today().Done), Is.EqualTo((0, 0L, false)), "Monday's task, not done for nothing");
            gs.RecordMatch(Result(rounds: 1));
            Assert.That(gs.Today().Done, Is.True);
            Assert.That(gs.Profile[GameState.CLOCK_KEY], Is.EqualTo((long)-DAY));
            long xp = Xp;
            Start(MONDAY + DAY + 3600);                         // the same day once more, without a network
            Assert.That((gs.Today().Today, gs.Today().Done), Is.EqualTo((0, true)), "it knows its clock by now");
            gs.ServerClock = (long)-DAY;
            Assert.That((gs.Today().Today, gs.Today().Done, Xp), Is.EqualTo((0, true, xp)));
            Start(MONDAY + 2 * DAY);                            // Tuesday, the phone says Wednesday
            Assert.That((gs.Today().Today, gs.Today().Have), Is.EqualTo((1, 0L)));
            gs.ServerClock = (long)-DAY;
            Assert.That((gs.Today().Today, gs.Today().Days, gs.Today().Task.Id), Is.EqualTo((1, 1, DayBoard.TaskOf(DayBoard.DayOf((long)MONDAY) + 1, false).Id)));
            gs.ServerClock = 2;
            Assert.That(gs.Profile.Has(GameState.CLOCK_KEY), Is.False, "the date was put right: nothing to keep");
        }

        [Test]
        public void ADateMovedByHandBringsBackTheDayItWas()
        {
            gs.ServerClock = 0;
            gs.Today();
            gs.RecordMatch(Result(rounds: 1));
            long xp = Xp;
            string monday = GodotJson.Stringify(gs.Profile["day"]);
            Start(MONDAY + DAY);
            Assert.That(gs.Today().Done, Is.False, "Tuesday, as the phone says");
            Start(MONDAY + 2 * DAY);
            Assert.That(gs.Today().Today, Is.EqualTo(2));
            gs.ServerClock = (long)(-2 * DAY);
            Assert.That((gs.Today().Done, GodotJson.Stringify(gs.Profile["day"])), Is.EqualTo((true, monday)), "Monday is done, and stays as it was");
            GDict r = Result(rounds: 3);
            gs.RecordMatch(r);
            Assert.That((r.Has("day_xp"), Xp), Is.EqualTo((false, xp)));
        }

        [Test]
        public void AMatchOnTheWrongDayIsCountedAndTheTrueDayGivesNothingMore()
        {
            gs.ServerClock = 0;
            gs.Today();
            Start(MONDAY + DAY);
            gs.Today();
            gs.RecordMatch(Result("training"));
            gs.ServerClock = (long)-DAY;
            Assert.That((gs.Today().Today, gs.Today().Done), Is.EqualTo((0, true)));
        }

        [Test]
        public void TheWeeksDaysAndItsPointsStayWithTheTrueWeek()
        {
            gs.ServerClock = 0;
            for (int d = 0; d < 3; d++)
            {
                clock.UnixTime = MONDAY + d * DAY;
                gs.Today();
                gs.RecordMatch(Result("training"));
            }
            Start(MONDAY + 8 * DAY);                            // Thursday; the phone says the Tuesday after
            Assert.That(gs.Today().Days, Is.EqualTo(0));
            gs.ServerClock = (long)(-5 * DAY);
            Assert.That((gs.Today().Today, gs.Today().Days, gs.Today().Have), Is.EqualTo((3, 3, 0L)));
            GDict r = Result("training");
            gs.RecordMatch(r);
            Assert.That(r["week_xp"], Is.EqualTo(DayBoard.WEEK_XP), "the fourth day of the week");
        }

        [Test]
        public void ASavedOffsetThatMakesNoSenseIsForgotten()
        {
            foreach (object bad in new object[] { "x", 12L, 9e18, true })
            {
                gs.Today();
                gs.Profile[GameState.CLOCK_KEY] = bad;
                gs.SaveProfile();
                Assert.That(Load().Profile.Has(GameState.CLOCK_KEY), Is.False, GV.Str(bad));
            }
        }

        // ---------------------------------------------------------------- the saved block

        [Test]
        public void ASavedBlockComesBackAsItWas()
        {
            Give("kills");
            gs.RecordMatch(Result("training", kills: 2));
            string before = GodotJson.Stringify(gs.Profile["day"]);
            GameState again = Load();
            Assert.That(again.ProfileVerified && !again.ProfileReadOnly, Is.True);
            Assert.That(GodotJson.Stringify(again.Profile["day"]), Is.EqualTo(before));
        }

        [Test]
        public void ABlockThatMakesNoSenseBeginsAgain()
        {
            foreach (object bad in new object[] { null, 5L, "day", new List<object>(), new GDict(), new GDict { ["day"] = "x", ["task"] = "kills" },
                new GDict { ["day"] = 20458L, ["task"] = "gems" } })
            {
                gs.Profile["day"] = bad;
                gs.SanitizeProfile();
                Assert.That(gs.Profile.Has("day"), Is.False);
                Assert.That(gs.Today().Task.Id, Is.EqualTo("round"));
            }
        }

        [Test]
        public void ItsNumbersStayInTheirRoom()
        {
            gs.Profile["day"] = new GDict
            {
                ["day"] = 20458L, ["task"] = "kills", ["have"] = 99999L, ["seen"] = "lonewolf,x,lonewolf,training", ["week"] = DayBoard.WeekOf(20458),
                ["mask"] = 4095L, ["full"] = 99999999L, ["more"] = "text",
            };
            gs.SanitizeProfile();
            var b = (GDict)gs.Profile["day"];
            Assert.That(b["have"], Is.EqualTo(5L));
            Assert.That(b["seen"], Is.EqualTo("lonewolf,training"));
            Assert.That(b["mask"], Is.EqualTo(127L));
            Assert.That(b["full"], Is.EqualTo(DayBoard.WeekOf(20458)));
            Assert.That(b.Has("more"), Is.False);
            b["week"] = 7L;
            gs.SanitizeProfile();
            Assert.That(((GDict)gs.Profile["day"])["mask"], Is.EqualTo(0L), "another week's days are not this week's");
        }
    }
}
