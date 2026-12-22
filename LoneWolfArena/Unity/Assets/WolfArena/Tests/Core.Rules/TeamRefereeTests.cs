// Foundation lane: tests/team_rules_unit.gd's referee checks (_test_referee, _test_referee_out), ported for
// WolfArena.Core.Rules.TeamReferee (its spawn, fighter and roster checks belong to the lanes that port
// team_arena.gd, fighter.gd and bot.gd); then what the C# API adds.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Core.Rules.Tests
{
    [TestFixture]
    [Category("Golden")]
    public sealed class TeamRefereeTests
    {
        RulesLog log;

        [SetUp]
        public void SetUp()
        {
            log = new RulesLog();
            Services.Reset();
            Services.Register<ILog>(log);
        }

        [TearDown]
        public void TearDown()
        {
            Assert.That(log.Take(), Is.Empty, "what the referee reported");
            Services.Reset();
        }

        /// _ref(size): slots 0 .. size-1 against size .. 2 size-1.
        static TeamReferee Ref(int size)
        {
            var r = new TeamReferee();
            var teams = new List<KeyValuePair<long, long>>();
            for (long i = 0; i < size * 2; i++)
                teams.Add(new KeyValuePair<long, long>(i, i < size ? 0 : 1));
            r.Setup(teams);
            return r;
        }

        static TeamReferee.Decision D(string kind, long slot, long killer, bool headshot, string cause) =>
            new TeamReferee.Decision(kind, slot, killer, headshot, cause);

        static Dictionary<long, double> Hp(params double[] bySlot)
        {
            var hp = new Dictionary<long, double>();
            for (int i = 0; i < bySlot.Length; i++)
                hp[i] = bySlot[i];
            return hp;
        }

        [Test]
        public void KnocksFinishesWipesAndDraws()
        {
            // SQUAD: slots 0-3 against 4-7.
            TeamReferee r = Ref(4);
            List<TeamReferee.Decision> d = r.Down(1, 4, true, "gun", false);
            Assert.That(d, Is.EqualTo(new[] { D("ko", 1, 4, true, "gun") }), "a fighter downed with a teammate UP is KNOCKED");
            Assert.That(r.Status[1], Is.EqualTo(TeamReferee.KNOCKED));
            Assert.That(r.Winner() == -1 && r.UpCount(0) == 3, Is.True, "a knock does not end the round");
            Assert.That(r.Revive(4, 1), Is.False, "an enemy cannot revive");
            Assert.That(r.Revive(1, 1), Is.False, "nobody revives themselves");
            Assert.That(r.Revive(0, 2), Is.False, "an UP fighter needs no revive");
            Assert.That(r.Revive(0, 1) && r.Status[1] == TeamReferee.UP && r.Knocker[1] == -1, Is.True, "a teammate revives a KNOCKED fighter");
            Assert.That(r.Down(1, 4, false, "gun", false)[0].Kind == "ko" && r.Down(2, 5, false, "frag", false)[0].Kind == "ko", Is.True,
                "knocked again, and a second teammate");
            Assert.That(r.Revive(2, 1), Is.False, "a KNOCKED fighter cannot revive");
            // finished off: by an enemy (their kill), by the zone and by bleeding out (the knocker's kill)
            Assert.That(r.Down(1, 6, true, "gun", true), Is.EqualTo(new[] { D("el", 1, 6, true, "gun") }),
                "a knocked fighter finished by an enemy is that enemy's kill");
            Assert.That(r.Down(2, -1, false, "bleed", true), Is.EqualTo(new[] { D("el", 2, 5, false, "bleed") }), "bleeding out is the knocker's kill");
            Assert.That(r.Down(2, 4, false, "gun", true), Is.Empty, "an OUT fighter goes down no more");
            Assert.That(r.Down(3, 7, false, "gun", false)[0].Kind, Is.EqualTo("ko"), "slot 3 knocked: slot 0 is the last one UP");
            Assert.That(r.Down(3, 0, false, "gun", true), Is.EqualTo(new[] { D("el", 3, 7, false, "gun") }),
                "a teammate finishing is no kill of theirs (the knocker's)");
            // the last one standing goes out and nobody is left KNOCKED
            TeamReferee r2 = Ref(2);
            r2.Down(1, 2, false, "frag", false);
            List<TeamReferee.Decision> wipe = r2.Down(0, 3, true, "gun", false);
            Assert.That(wipe, Is.EqualTo(new[] { D("el", 0, 3, true, "gun"), D("el", 1, 2, false, "frag") }),
                "the last one UP down: out, and the knocked teammate with it, the knocker's kill");
            Assert.That(r2.Winner(), Is.EqualTo(1), "a team with nobody UP loses the round");
            r2.ResetRound();
            Assert.That(r2.Winner() == -1 && r2.UpCount(0) == 2 && r2.UpCount(1) == 2, Is.True, "a new round: everyone UP again");
            r2.Down(0, 2, false, "gun", false);
            r2.Down(1, 2, false, "gun", false);
            r2.Down(2, 0, false, "zone", false);
            r2.Down(3, -1, false, "zone", false);
            Assert.That(r2.Winner(), Is.EqualTo(2), "both teams down: a draw");
            // time-out: the UP fighters' HP in all (knocked count 0); within 0.5 a draw
            TeamReferee r3 = Ref(2);
            Assert.That(r3.TimeoutWinner(Hp(50.0, 30.0, 70.0, 0.0)), Is.EqualTo(0), "time-out: more HP in all wins");
            r3.Down(0, 2, false, "gun", false);
            Assert.That(r3.TimeoutWinner(Hp(100.0, 30.0, 20.0, 20.0)), Is.EqualTo(1), "time-out: a knocked fighter's HP counts 0");
            Assert.That(r3.TimeoutWinner(Hp(0.0, 40.2, 20.0, 20.0)), Is.EqualTo(-1), "time-out: within 0.5 HP a draw");
        }

        [Test]
        public void AMemberWhoLeftIsOutEveryRound()
        {
            TeamReferee r = Ref(2);
            Assert.That(r.Leave(1), Is.EqualTo(new[] { D("el", 1, -1, false, "left") }), "a member who left is out");
            r.ResetRound();
            Assert.That(r.Status[1] == TeamReferee.OUT && r.UpCount(0) == 1, Is.True, "and stays out in the next round");
            Assert.That(r.Leave(1), Is.Empty, "leaving twice changes nothing");
            TeamReferee r2 = Ref(2);
            r2.Down(0, 2, false, "gun", false);
            List<TeamReferee.Decision> d = r2.Leave(1);
            Assert.That(d, Is.EqualTo(new[] { D("el", 1, -1, false, "left"), D("el", 0, 2, false, "gun") }),
                "the last one UP leaving wipes the knocked teammate");
        }

        // --- the C# API ------------------------------------------------------------------------------------------------

        [Test]
        public void SetupKeepsTheRostersOrderAndASlotsFirstPlace()
        {
            var r = new TeamReferee();
            r.Setup(new[] {
                new KeyValuePair<long, long>(2, 1), new KeyValuePair<long, long>(0, 0), new KeyValuePair<long, long>(2, 0),
                new KeyValuePair<long, long>(1, 1),
            });
            Assert.That(r.Slots, Is.EqualTo(new[] { 2L, 0L, 1L }), "Godot's dictionary: the first place, the last team");
            Assert.That(r.Team[2], Is.EqualTo(0L));
            Assert.That(r.Team.Count, Is.EqualTo(3));
            Assert.That(r.Team, Is.EqualTo(new[] {
                new KeyValuePair<long, long>(2, 0), new KeyValuePair<long, long>(0, 0), new KeyValuePair<long, long>(1, 1),
            }), "Team enumerates in the roster's order");
            Assert.That(r.Team.Keys, Is.EqualTo(r.Slots));
            Assert.That(r.Team.Values, Is.EqualTo(new[] { 0L, 0L, 1L }));
            Assert.That(r.Status[2] == TeamReferee.UP && r.Knocker[2] == -1 && r.KnockCause[2] == "", Is.True);
            r.Setup(r.Team);
            Assert.That(r.Slots, Is.EqualTo(new[] { 2L, 0L, 1L }), "setup(team) keeps the roster (Godot duplicates it first)");
            Assert.That(r.Team.ContainsKey(1) && !r.Team.ContainsKey(3) && r.Team.TryGetValue(1, out long t1) && t1 == 1, Is.True);
            // the KNOCKED teammates of a wipe go OUT in the roster's order
            r.Setup(new[] {
                new KeyValuePair<long, long>(3, 0), new KeyValuePair<long, long>(1, 0), new KeyValuePair<long, long>(2, 0),
                new KeyValuePair<long, long>(0, 1),
            });
            r.Down(3, 0, false, "gun", false);
            r.Down(1, 0, true, "frag", false);
            Assert.That(r.Down(2, 0, false, "zone", false), Is.EqualTo(new[] {
                D("el", 2, 0, false, "zone"), D("el", 3, 0, false, "gun"), D("el", 1, 0, false, "frag"),
            }));
            Assert.Throws<ArgumentNullException>(() => r.Setup(null));
            Assert.Throws<ArgumentNullException>(() => r.TimeoutWinner(null));
        }

        [Test]
        public void TheTeamIsReadOnlyAndTheResumedHostsWritesStay()
        {
            TeamReferee r = Ref(1);
            Assert.That(r.Team, Is.Not.InstanceOf<Dictionary<long, long>>(), "Team cannot be cast back and changed");
            // team_arena_net.gd's resumed host: left, status and knocker written directly, then a wipe
            r.Left.Add(1);
            r.Status[0] = TeamReferee.KNOCKED;
            r.Knocker[0] = 1;
            Assert.That(r.UpCount(0), Is.EqualTo(0));
            Assert.That(r.Wipe(0), Is.EqualTo(new[] { D("el", 0, 1, false, "") }), "the knock cause a reset left (\"\")");
            r.ResetRound();
            Assert.That(r.Status[0] == TeamReferee.UP && r.Status[1] == TeamReferee.OUT, Is.True, "one who left stays OUT");
        }

        [Test]
        public void ADecisionPrintsAsGodotsArray()
        {
            Assert.That(D("ko", 1, 4, true, "gun").ToString(), Is.EqualTo("[\"ko\", 1, 4, true, \"gun\"]"));
            Assert.That(D("el", 1, -1, false, "left"), Is.EqualTo(D("el", 1, -1, false, "left")));
            Assert.That(D("el", 1, -1, false, "left").Equals(D("el", 1, -1, false, "gun")), Is.False);
            Assert.That(D("el", 1, -1, false, "left").GetHashCode(), Is.EqualTo(D("el", 1, -1, false, "left").GetHashCode()));
        }

        [Test]
        public void ATeamPastOneIsGodotsOutOfBoundsErrorAtTheTimeOut()
        {
            // Godot sums the HP into [team 0, team 1] indexed by the team: -1 and -2 count from the end, 3 is out of
            // bounds (the script error, then 0: team 0 "wins").
            var r = new TeamReferee();
            r.Setup(new[] { new KeyValuePair<long, long>(0, -1), new KeyValuePair<long, long>(1, -2) });
            Assert.That(r.TimeoutWinner(Hp(10.0, 20.0)), Is.EqualTo(0), "team -2 sums as team 0");
            Assert.That(r.TimeoutWinner(Hp(30.0, 20.0)), Is.EqualTo(1), "team -1 sums as team 1");
            r.Setup(new[] { new KeyValuePair<long, long>(0, 0), new KeyValuePair<long, long>(1, 3) });
            Assert.That(r.TimeoutWinner(Hp(10.0, 20.0)), Is.EqualTo(0));
            Assert.That(log.Take(), Is.EqualTo(new[] {
                "error: SCRIPT ERROR: Out of bounds get index '3' (on base: 'Array')\n" +
                "          at: TeamReferee.timeout_winner (res://scripts/team_referee.gd:112)",
            }));
        }
    }
}
