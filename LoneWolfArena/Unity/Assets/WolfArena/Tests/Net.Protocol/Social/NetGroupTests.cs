// Social lane: Assets/WolfArena/Tests/Net.Protocol/Social/NetGroupTests.cs (NUnit; dotnet and Unity).
// NetGroup (scripts/net_group.gd at the pin 19eeff1) against Goldens/Social/net_group.txt, which the real Godot 4.7.2
// made from the game's own net_group.gd (Goldens/Social/make_social.gd): every function of the file, with members
// made in code (ints) and off the wire (floats). Then tests/group_lobby_unit.gd's _room_rules, check by check with
// Godot's words (all but the room tab's seats: LobbyFriends.room_entries and SlotPanel are the lobby screens', STEP 4).
// The rest of group_lobby_unit.gd goes through a Cloud (STEP 2 and 3) or the lobby screens (STEP 4).
using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Net.Protocol.Tests.Social
{
    [Category("Golden")]
    public class NetGroupTests
    {
        const string FILE = "net_group.txt";

        static readonly string[] PORTED = { "const", "per_team", "places", "cap", "first_free", "arrange", "move", "take_empty",
            "room_side", "plan", "match_roster", "pack_members", "pack_roster", "members_from", "roster_from", "_whole", "_name",
            "_bundle", "pick_units", "unit_from" };

        [SetUp]
        public void SetUp() => NetGroup.Link = new TestSocialLink();

        [TearDown]
        public void TearDown() => NetGroup.Link = null;

        static List<object> Members(object golden) => (List<object>)SocialGolden.ToGodot(golden);

        [Test]
        public void EveryNetGroupFunctionIsPorted()
        {
            var fns = new SortedSet<string>(StringComparer.Ordinal);
            foreach (GoldenCase c in SocialGolden.Cases(FILE))
                fns.Add(c.Fn);
            Assert.That(fns, Is.EquivalentTo(PORTED), "every function of " + FILE + " has its test here");
        }

        [Test]
        public void Constants()
        {
            int n = SocialGolden.Check(FILE, "const", c =>
            {
                FieldInfo f = typeof(NetGroup).GetField((string)c.Args[0], BindingFlags.Public | BindingFlags.Static);
                Assert.That(f, Is.Not.Null, "NetGroup." + c.Args[0]);
                Assert.That(f.IsLiteral, Is.True, "NetGroup." + c.Args[0] + " is a const");
                return f.GetRawConstantValue();
            });
            Assert.That(n, Is.EqualTo(1));
        }

        [Test]
        public void PerTeamPlacesAndCap()
        {
            Assert.That(SocialGolden.Check(FILE, "per_team", c => NetGroup.PerTeam((long)c.Args[0])), Is.EqualTo(8));
            Assert.That(SocialGolden.Check(FILE, "places", c => NetGroup.Places((long)c.Args[0], (bool)c.Args[1])), Is.EqualTo(16));
            Assert.That(SocialGolden.Check(FILE, "cap", c => NetGroup.Cap((long)c.Args[0], (bool)c.Args[1])), Is.EqualTo(16));
        }

        // first_free's args: [the taken slots (the keys of Godot's `taken`), team, per, n].
        [Test]
        public void FirstFree()
        {
            int n = SocialGolden.Check(FILE, "first_free", c =>
            {
                var taken = new HashSet<long>();
                foreach (object s in (List<object>)c.Args[0])
                    taken.Add((long)s);
                return NetGroup.FirstFree(taken, (long)c.Args[1], (long)c.Args[2], (long)c.Args[3]);
            });
            Assert.That(n, Is.EqualTo(9));
        }

        // arrange changes the members in place: the golden's out is them after it (keys in Godot's order: a key set
        // again keeps its place, a new one comes last). The last case came off the wire: every number a float, the
        // size too (a typed int parameter takes it as int()).
        [Test]
        public void Arrange()
        {
            int n = SocialGolden.Check(FILE, "arrange", c =>
            {
                List<object> members = Members(c.Args[0]);
                NetGroup.Arrange(members, GV.Int(c.Args[1]), (bool)c.Args[2], (bool)c.Args[3]);
                return SocialGolden.FromGodot(members);
            });
            Assert.That(n, Is.EqualTo(17));
        }

        // move and take_empty: out {"ret": what it returned, "members": the members after it}.
        [Test]
        public void MoveAndTakeEmpty()
        {
            int moves = SocialGolden.Check(FILE, "move", c =>
            {
                List<object> members = Members(c.Args[0]);
                bool ret = NetGroup.Move(members, (string)c.Args[1], (long)c.Args[2], (long)c.Args[3], (long)c.Args[4]);
                return SocialGolden.FromGodot(new GDict { { "ret", ret }, { "members", members } });
            });
            Assert.That(moves, Is.EqualTo(13));
            int takes = SocialGolden.Check(FILE, "take_empty", c =>
            {
                List<object> members = Members(c.Args[0]);
                bool ret = NetGroup.TakeEmpty(members, (string)c.Args[1], (long)c.Args[2], (long)c.Args[3], (long)c.Args[4]);
                return SocialGolden.FromGodot(new GDict { { "ret", ret }, { "members", members } });
            });
            Assert.That(takes, Is.EqualTo(12));
        }

        [Test]
        public void RoomSideAndPlan()
        {
            Assert.That(SocialGolden.Check(FILE, "room_side", c => NetGroup.RoomSide(Members(c.Args[0]))), Is.EqualTo(7));
            Assert.That(SocialGolden.Check(FILE, "plan", c => NetGroup.Plan(Members(c.Args[0]), (long)c.Args[1])), Is.EqualTo(9));
        }

        // match_roster sorts by slot as sort_custom does: two members on one slot stay in their order (the golden's
        // ties case).
        [Test]
        public void RostersAndPacking()
        {
            Assert.That(SocialGolden.Check(FILE, "match_roster", c => SocialGolden.FromGodot(NetGroup.MatchRoster(Members(c.Args[0])))),
                Is.EqualTo(3));
            Assert.That(SocialGolden.Check(FILE, "pack_members", c => SocialGolden.FromGodot(NetGroup.PackMembers(Members(c.Args[0])))),
                Is.EqualTo(1));
            Assert.That(SocialGolden.Check(FILE, "pack_roster", c => SocialGolden.FromGodot(NetGroup.PackRoster(Members(c.Args[0])))),
                Is.EqualTo(1));
        }

        // Off the wire (every number a float; null, {}, "x", short and long entries, a capital id, a bad team or slot,
        // a name or outfit of the wrong type, an emoji name, a room of 8).
        [Test]
        public void MembersFromAndRosterFrom()
        {
            int members = SocialGolden.Check(FILE, "members_from", c =>
                SocialGolden.FromGodot(NetGroup.MembersFrom(SocialGolden.ToGodot(c.Args[0]), (string)c.Args[1], (long)c.Args[2], (bool)c.Args[3])));
            Assert.That(members, Is.EqualTo(27));
            int rosters = SocialGolden.Check(FILE, "roster_from", c =>
                SocialGolden.FromGodot(NetGroup.RosterFrom(SocialGolden.ToGodot(c.Args[0]), (long)c.Args[1])));
            Assert.That(rosters, Is.EqualTo(18));
        }

        [Test]
        public void WholeNameAndBundle()
        {
            Assert.That(SocialGolden.Check(FILE, "_whole", c => NetGroup.Whole(SocialGolden.ToGodot(c.Args[0]))), Is.EqualTo(13));
            Assert.That(SocialGolden.Check(FILE, "_name", c => NetGroup.Name(c.Args[0])), Is.EqualTo(8));
            Assert.That(SocialGolden.Check(FILE, "_bundle", c => NetGroup.Bundle(c.Args[0])), Is.EqualTo(11));
        }

        [Test]
        public void PickUnitsAndUnitFrom()
        {
            int picks = SocialGolden.Check(FILE, "pick_units", c =>
                SocialGolden.FromGodot(NetGroup.PickUnits(Members(c.Args[0]), GV.Int(c.Args[1]))));
            Assert.That(picks, Is.EqualTo(20));
            int units = SocialGolden.Check(FILE, "unit_from", c =>
                SocialGolden.FromGodot(NetGroup.UnitFrom(SocialGolden.ToGodot(c.Args[0]), (string)c.Args[1], (long)c.Args[2])));
            Assert.That(units, Is.EqualTo(13));
        }

        // NetGroup reads Game.clean_name through NetGroup.Link: without one, a call that needs it says so (and the
        // rules that need no name still work).
        [Test]
        public void WithoutItsLinkANameSaysWhatIsMissing()
        {
            NetGroup.Link = null;
            Assert.That(NetGroup.Plan(new List<object>(), 2), Is.EqualTo("search"));
            var ex = Assert.Throws<InvalidOperationException>(() => NetGroup.Name("swift wolf"));
            Assert.That(ex.Message, Does.Contain("NetGroup.Link is not set"));
        }

        static void Ok(bool ok, string what) => Assert.That(ok, Is.True, what);

        static GDict Member(string id, string who, long team, long slot) =>
            new GDict { { "id", id }, { "name", who }, { "bundle", "default" }, { "team", team }, { "slot", slot } };

        // tests/group_lobby_unit.gd ab0fb96 _room_rules: the room's slot rules (NetGroup with room), 13 of its 14 checks
        // (the room tab's seats are the lobby screens': STEP 4).
        [Test]
        public void RoomRules()
        {
            Ok(NetGroup.Places(1, true) == 1 && NetGroup.Places(2, true) == 2 && NetGroup.Places(4, true) == 4 && NetGroup.Places(1) == 2,
                "a room's places a team: SOLO 1, DUO 2, SQUAD 4 (a group's SOLO keeps 2)");
            Ok(NetGroup.Cap(1, true) == 2 && NetGroup.Cap(2, true) == 4 && NetGroup.Cap(4, true) == 8 && NetGroup.Cap(4) == NetGroup.MAX,
                "a room holds 2, 4 or 8 players");
            var ids = new List<string>();
            for (int n = 0; n < 9; n++)
                ids.Add(GStr.Left(GStr.Sha256Text(GStr.Format("room player %d", (long)n)), 32));
            var mem = new List<object> { Member(ids[0], "HOST", 0, 0) };
            for (int n = 1; n < 8; n++)
            {
                mem.Add(Member(ids[n], GStr.Format("P%d", (long)n), NetGroup.RoomSide(mem), -1));
                NetGroup.Arrange(mem, 4, true, true);
            }
            var seen = new HashSet<long>();
            long[] perTeam = { 0, 0 };
            foreach (object o in mem)
            {
                var e = (GDict)o;
                seen.Add(GV.Int(e["slot"]));
                perTeam[GV.Int(e["team"])]++;
            }
            Ok(seen.Count == 8 && perTeam[0] == 4 && perTeam[1] == 4,
                "eight players fill SQUAD's 8 places, newcomers on the smaller team ([" + perTeam[0] + ", " + perTeam[1] + "])");
            var duo = new List<object> { Member(ids[0], "HOST", 0, 0), Member(ids[1], "A", 1, 2) };
            Ok(!NetGroup.TakeEmpty(duo, ids[1], 0, 0, 2), "a taken place cannot be taken");
            Ok(!NetGroup.TakeEmpty(duo, ids[1], 1, 4, 2) && !NetGroup.TakeEmpty(duo, ids[1], 0, 2, 2) && !NetGroup.TakeEmpty(duo, ids[5], 0, 1, 2),
                "a place outside the team, or a player not in the room, changes nothing");
            var a = (GDict)duo[1];
            Ok(NetGroup.TakeEmpty(duo, ids[1], 0, 1, 2) && GV.Int(a["team"]) == 0 && GV.Int(a["slot"]) == 1, "a player takes an empty place");
            Ok(NetGroup.Plan(duo, 2) == "search", "both on BLUE: the room cannot start yet");
            var solo = new List<object> { Member(ids[0], "HOST", 0, 0) };
            solo.Add(Member(ids[1], "B", NetGroup.RoomSide(solo), -1));
            NetGroup.Arrange(solo, 1, true, true);
            var b = (GDict)solo[1];
            Ok(GV.Int(b["team"]) == 1 && GV.Int(b["slot"]) == 2 && !NetGroup.TakeEmpty(solo, ids[1], 1, 3, 1),
                "SOLO: one place a team (ORANGE's is slot 2), no second one");
            List<object> wire = NetGroup.PackMembers(mem);
            Ok(NetGroup.MembersFrom(wire, ids[0], 4, true).Count == 8 && NetGroup.MembersFrom(wire, ids[0], 4).Count == 0,
                "a room's roster of 8 is taken, a group's is never over 4");
            var twoBlue = new List<object>
            {
                new List<object> { ids[0], "H", "default", 0L, 0L }, new List<object> { ids[1], "X", "default", 0L, 1L },
            };
            Ok(NetGroup.MembersFrom(twoBlue, ids[0], 1, true).Count == 0, "SOLO's roster: no second BLUE place");
            Ok(NetGroup.MembersFrom(wire, ids[1], 4, true).Count == 0, "only the host's roster (the host first) counts");
            Ok(NetGroup.RosterFrom(NetGroup.PackRoster(NetGroup.MatchRoster(duo)), 2).Count == 0, "a roster with one team empty never starts");
            var even = new List<object> { Member(ids[0], "HOST", 0, 0), Member(ids[1], "A", 1, 2), Member(ids[2], "B", 1, 3) };
            Ok(NetGroup.RosterFrom(NetGroup.PackRoster(NetGroup.MatchRoster(even)), 2).Count == 3, "1 VS 2 starts the all-human match");
        }
    }
}
