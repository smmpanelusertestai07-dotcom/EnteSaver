// Foundation lane: the Godot game's own checks of a room's rules, ported for WolfArena.Core.Rules.RoomRules:
// tests/room_rules_unit.gd's checks of RoomRules itself (its fighter, arena, player and Cloud.rules_from checks
// belong to the lanes that port those classes; the numbers they pass in are fighter.gd's and arena.gd's at the
// pin), menus_unit.gd's room-name check and ui3_unit.gd's WALLS AND FRAGS rows; then what the C# API adds.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Core.Rules.Tests
{
    [TestFixture]
    [Category("Golden")]
    public sealed class RoomRulesTests
    {
        // fighter.gd / arena.gd / game.gd at the pin (19eeff1), the numbers room_rules_unit.gd reads there.
        const long START_SHIELDS = 3;        // Fighter.START_SHIELDS
        const long START_GRENADES = 1;       // Fighter.START_GRENADES
        const long ROOM_SPAWN_CAP = 30;      // Arena.ROOM_SPAWN_CAP
        const long ROUNDS_TO_WIN = 5;        // Game.ROUNDS_TO_WIN
        const double MAX_HP = 200.0;         // Fighter.MAX_HP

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
            // None of these rules is one Godot reports an error on.
            Assert.That(log.Take(), Is.Empty, "what the rules reported");
            Services.Reset();
        }

        /// Arena.spawn_cap(kind): the walls or frags one fighter may use in a round.
        static long SpawnCap(RoomRules rules, string kind) =>
            rules.ThrowCap(kind, kind == "wall" ? START_SHIELDS : START_GRENADES, ROOM_SPAWN_CAP);

        // --- room_rules_unit.gd ---------------------------------------------------------------------------------

        [Test]
        public void TheDefaultsAreTodaysRules()
        {
            var d = new RoomRules();
            Assert.That(!d.Custom && d.GetRounds() == ROUNDS_TO_WIN && d.Hp() == MAX_HP && d.SpeedMult() == 1.0 && d.JumpMult() == 1.0
                        && d.Throwables() && d.Zone() && d.AimAssist() && !d.UnlimitedAmmo() && !d.GunForced(), Is.True,
                "room rules: the defaults are today's rules (5 rounds, 200 HP, 100% speed and jump, walls and frags, the zone, aim assist, the pick)");
            Assert.That(d.ThrowCap("wall", START_SHIELDS, 30) == START_SHIELDS && d.ThrowCap("grenade", START_GRENADES, 30) == START_GRENADES
                        && d.ForcedGun(1234) == "", Is.True, "room rules: the defaults keep today's walls, frags and the pick panel");
        }

        [Test]
        public void AGoalThatMayNotBeReachedSaysHowManyRoundsThereAre()
        {
            // a match never goes past round 9: first to 7 can end 5-4 there, every other goal of a room is played out
            foreach (long goal in RoomRules.ROUNDS)
            {
                bool early = false;
                for (long mine = 0; mine < goal; mine++)
                    for (long theirs = 0; theirs < goal; theirs++)
                        early |= mine + theirs > 0 && ArenaRules.MatchOverAfter(mine + theirs, mine, theirs, goal);
                Assert.That(early, Is.EqualTo(goal == 7), "first to " + goal + " over before a side has its wins, with no round a draw");
                Assert.That(RoomRules.MostRounds(goal), Is.EqualTo(goal == 7 ? 9 : 0), "first to " + goal);
                foreach (bool team in new[] { false, true })
                {
                    GDict r = RoomRules.Classic(team ? 2 : 1);
                    r["rounds"] = goal;
                    List<string> godots = RoomRules.Summary(r, team), shown = RoomRules.Lines(r, team);
                    Assert.That(godots[0], Is.EqualTo("FIRST TO " + goal), "a room's card: Godot's words");
                    Assert.That(shown[0], Is.EqualTo(goal == 7 ? "FIRST TO 7 (AT MOST 9 ROUNDS)" : "FIRST TO " + goal), "this phone's pages");
                    Assert.That(shown.GetRange(1, shown.Count - 1), Is.EqualTo(godots.GetRange(1, godots.Count - 1)), "the other rules");
                }
            }
        }

        [Test]
        public void OnlyARoomsSessionPlaysByItsRules()
        {
            Assert.That(RoomRules.Active(false, new GDict { { "hp", 50L } }).Custom, Is.False,
                "room rules: a match that is not online plays by today's rules whatever Game.room_rules holds");
            Assert.That(RoomRules.Active(true, new GDict()).Custom, Is.False,
                "room rules: an online match that is not a room's (no rules) plays by today's rules");
            Assert.That(RoomRules.Active(true, new GDict { { "hp", 50L } }).Custom && RoomRules.Active(true, new GDict { { "hp", 50L } }).Hp() == 50.0,
                Is.True, "room rules: a room's session plays by its rules");
            Assert.That(RoomRules.Active(true, null).Custom, Is.False, "room rules: no rules at all are today's (C#: null)");
        }

        [Test]
        public void ClassicIsTodaysRules()
        {
            Assert.That(RoomRules.IsClassic(RoomRules.Classic(1)) && RoomRules.IsClassic(RoomRules.Classic(4), true)
                        && GV.Int(RoomRules.Classic(4)["rounds"]) == 4 && GV.Int(RoomRules.Classic(1)["rounds"]) == 5, Is.True,
                "room rules: CLASSIC is today's rules (SOLO first to 5, DUO / SQUAD first to 4)");
        }

        [Test]
        public void UntrustedRulesAreCleaned()
        {
            GDict s = RoomRules.Sanitize(new GDict {
                { "rounds", 99L }, { "hp", 1000L }, { "speed", 300L }, { "jump", 77L }, { "gun", "laser" }, { "gun_id", "rocket" },
                { "zone", "no" }, { "evil", true }, { "name", "A\nVERY LONG ROOM NAME THAT GOES ON AND ON" },
            });
            Assert.That(GV.Int(s["rounds"]) == 7 && GV.Int(s["hp"]) == 200 && GV.Int(s["speed"]) == 100 && GV.Int(s["jump"]) == 100
                        && GV.Str(s["gun"]) == "pick" && GV.Str(s["gun_id"]) == SaveTables.DEFAULT_PICK && GV.Truthy(s["zone"])
                        && !s.Has("evil") && GStr.Length(GV.Str(s["name"])) <= RoomRules.NAME_MAX, Is.True,
                "room rules: untrusted rules are cleaned (values off their choices, unknown keys, long names)");
        }

        [Test]
        public void TextReadsBackTheSameRules()
        {
            var r = new GDict {
                { "rounds", 3L }, { "ammo", true }, { "walls", false }, { "frags", true }, { "throw", true }, { "hp", 100L },
                { "speed", 125L }, { "jump", 200L }, { "gun", "fixed" }, { "gun_id", "sniper" }, { "zone", false }, { "aim", false },
                { "name", "FRIDAY CUP" },
            };
            GDict back = RoomRules.Parse(RoomRules.Text(r));
            Assert.That(GV.Equal(back, RoomRules.Sanitize(r)), Is.True, "room rules: text() reads back the same rules (" + RoomRules.Text(r) + ")");
            Assert.That(RoomRules.Parse("[9,1]").IsEmpty() && RoomRules.Parse(42L).IsEmpty() && RoomRules.Parse(new string('x', 500)).IsEmpty(),
                Is.True, "room rules: a text of another layout, type or size is no rules");
        }

        [Test]
        public void AnOlderBuildIsKeptOutOnlyOfARoomItWouldPlayDifferently()
        {
            Assert.That(!RoomRules.NeedsNew(RoomRules.Classic(1))
                        && !RoomRules.NeedsNew(new GDict { { "rounds", 3L }, { "ammo", true }, { "walls", true }, { "frags", true } }), Is.True,
                "room rules: a room with only today's four rules lets an older build in");
            Assert.That(RoomRules.NeedsNew(new GDict { { "hp", 100L } }) && RoomRules.NeedsNew(new GDict { { "gun", "random" } })
                        && RoomRules.NeedsNew(new GDict { { "zone", false } }), Is.True,
                "room rules: a room whose other rules differ keeps an older build out (it would play them as today's)");
        }

        [Test]
        public void SpeedJumpAndHpAreWhatTheFighterTakes()
        {
            // _fighter_rules: Fighter.rule_speed, rule_jump and hp_max come from these (the fighter's own checks
            // belong to the lane that ports fighter.gd).
            Assert.That(new RoomRules(new GDict { { "speed", 150L } }).SpeedMult(), Is.EqualTo(1.5),
                "room rules: MOVEMENT SPEED 150% moves a fighter half as fast again");
            double j = new RoomRules(new GDict { { "jump", 200L } }).JumpMult();
            Assert.That(GMath.IsEqualApprox(j * j, 2.0), Is.True, "room rules: JUMP HEIGHT 200% takes off sqrt(2) as fast (twice as high)");
            Assert.That(new RoomRules(new GDict { { "hp", 100L } }).Hp(), Is.EqualTo(100.0), "room rules: HP 100 is the most a fighter has");
        }

        [Test]
        public void WallsFragsAndThePickRoundsGun()
        {
            // _arena_rules: Arena.spawn_cap and forced_pick read these.
            var walls = new RoomRules(new GDict { { "walls", true } });
            Assert.That(SpawnCap(walls, "wall") == ROOM_SPAWN_CAP && SpawnCap(walls, "grenade") == START_GRENADES, Is.True,
                "room rules: UNLIMITED WALLS raises the walls' cap only");
            var none = new RoomRules(new GDict { { "throw", false }, { "walls", true } });
            Assert.That(SpawnCap(none, "wall") == 0 && SpawnCap(none, "grenade") == 0, Is.True,
                "room rules: without throwables no wall or frag is allowed");
            var normal = new RoomRules();
            Assert.That(SpawnCap(normal, "wall") == START_SHIELDS && !normal.Custom, Is.True,
                "room rules: a normal match keeps the walls' cap and the pick (forced_pick asks only a room's rules)");
            Assert.That(new RoomRules(new GDict { { "gun", "fixed" }, { "gun_id", "sniper" } }).ForcedGun(7), Is.EqualTo("sniper"),
                "room rules: ONE GUN gives that gun at every pick round");
            var r = new RoomRules(new GDict { { "gun", "random" } });
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (long i = 0; i < 40; i++)
                seen.Add(r.ForcedGun(i));
            Assert.That(r.ForcedGun(77) == r.ForcedGun(77) && seen.Count > 3 && SaveTables.PICKABLE.Contains(r.ForcedGun(5)), Is.True,
                "room rules: RANDOM draws a pickable gun, the same for the same draw (every phone alike)");
            Assert.That(new RoomRules(new GDict { { "zone", false } }).Zone(), Is.False, "room rules: without the zone it never closes");
            Assert.That(new RoomRules(new GDict { { "aim", false } }).AimAssist(), Is.False, "room rules: NO AIM ASSIST turns the assist off");
        }

        // --- menus_unit.gd 459-463: room names ---------------------------------------------------------------------

        [Test]
        public void ARoomNameKeepsItsCharactersAndItsApostrophe()
        {
            string longName = RoomRules.DefaultName("ABCDEFGHIJKL");
            Assert.That(RoomRules.NAME_MAX == 24 && RoomRules.CleanName(longName) == longName && longName == "ABCDEFGHIJKL'S ROOM"
                        && GStr.Length(RoomRules.CleanName(new string('X', 40))) == RoomRules.NAME_MAX
                        && GV.Str(RoomRules.Sanitize(new GDict { { "name", longName } })["name"]) == longName, Is.True,
                "a room name keeps 24 characters and its apostrophe (" + RoomRules.CleanName(longName) + ")");
        }

        // --- ui3_unit.gd 338-353: VIEW DETAILS' rules ----------------------------------------------------------------

        [Test]
        public void WithoutWallsAndFragsTheTableSaysNoneOnWallsAndFragsToo()
        {
            Dictionary<string, RoomRules.TableRow> RowsOf(GDict r)
            {
                var found = new Dictionary<string, RoomRules.TableRow>(StringComparer.Ordinal);
                foreach (RoomRules.TableRow row in RoomRules.Table(r))
                    found[row.Key] = row;
                return found;
            }
            GDict noThrow = RoomRules.Classic(1);
            noThrow["throw"] = false;
            noThrow["walls"] = true;
            noThrow["frags"] = true;
            var noneRows = RowsOf(noThrow);
            GDict unl = RoomRules.Classic(1);
            unl["walls"] = true;
            var unlRows = RowsOf(unl);
            Assert.That(noneRows["throw"].Value == "NONE" && noneRows["walls"].Value == "NONE" && noneRows["frags"].Value == "NONE"
                        && noneRows["walls"].Differs && noneRows["frags"].Differs && noneRows.Count == RoomRules.Table(new GDict()).Count
                        && unlRows["walls"].Value == "UNLIMITED" && unlRows["walls"].Differs && unlRows["frags"].Value == "NORMAL"
                        && !unlRows["frags"].Differs && !RowsOf(RoomRules.Classic(1))["walls"].Differs, Is.True,
                "rules: no walls and frags: WALLS and FRAGS say NONE too (" + noneRows["walls"].Value + ", " + noneRows["frags"].Value +
                "); with them, their own values");
        }

        // --- the C# API ------------------------------------------------------------------------------------------------

        [Test]
        public void DefaultsAreANewCopyAtEveryRead()
        {
            // Godot's const Dictionary is read-only: nobody can change today's rules for everyone.
            GDict d = RoomRules.DEFAULTS;
            d["hp"] = 50L;
            d.Erase("zone");
            Assert.That(GV.Int(RoomRules.DEFAULTS["hp"]), Is.EqualTo(200));
            Assert.That(RoomRules.DEFAULTS.Has("zone"), Is.True);
            var a = new RoomRules();
            var b = new RoomRules();
            a.Rules["hp"] = 50L;
            Assert.That(b.Hp(), Is.EqualTo(200.0), "each RoomRules has its own rules");
            Assert.That(RoomRules.Classic(1)["hp"], Is.EqualTo(200L));
        }

        [Test]
        public void TableRowsCompareAndPrintAsGodotsRows()
        {
            List<RoomRules.TableRow> rows = RoomRules.Table(new GDict { { "hp", 50L } });
            Assert.That(rows[1], Is.EqualTo(new RoomRules.TableRow("hp", "HP", "50", true)));
            Assert.That(rows[1].ToString(), Is.EqualTo("[\"hp\", \"HP\", \"50\", true]"));
            Assert.That(rows[1].Equals(new RoomRules.TableRow("hp", "HP", "50", false)), Is.False);
            Assert.That(rows[1].GetHashCode(), Is.EqualTo(new RoomRules.TableRow("hp", "HP", "50", true).GetHashCode()));
        }

        [Test]
        public void ARulesTextIsWhatTheRoomsMessagesCarry()
        {
            // What Cloud tags: today's rules as one line, every phone alike (no culture in it: de-DE writes no 1,5).
            Assert.That(RoomRules.Text(RoomRules.Classic(1)), Is.EqualTo("[1,5,false,false,false,true,200,100,100,\"pick\",\"ar\",true,true,\"\"]"));
            Assert.That(RoomRules.Text(RoomRules.Classic(4, "SQUAD NIGHT")),
                Is.EqualTo("[1,4,false,false,false,true,200,100,100,\"pick\",\"ar\",true,true,\"SQUAD NIGHT\"]"));
        }

        [Test]
        public void TheHallARoomsHostPickedIsTheLastWordOfItsRules()
        {
            GDict r = RoomRules.Classic(1, "DEN");
            string plain = RoomRules.Text(r);
            Assert.That(RoomRules.Parse(plain).Has(RoomRules.MAP), Is.False, "the first hall is not said: the line is every build's");
            r[RoomRules.MAP] = 2L;
            string picked = RoomRules.Text(r);
            Assert.That(picked, Is.EqualTo(plain.Substring(0, plain.Length - 1) + ",2]"));
            GDict read = RoomRules.Parse(picked);
            Assert.That(read[RoomRules.MAP], Is.EqualTo(2L));
            Assert.That(GV.Str(read["name"]), Is.EqualTo("DEN"));
            Assert.That((RoomRules.IsClassic(r), RoomRules.NeedsNew(r)), Is.EqualTo((true, false)), "the rules of the fight are the same");
            foreach (object bad in new object[] { 1L, 0L, -2L, 256L, 2.5, "2", true, null })
                Assert.That(RoomRules.Sanitize(new GDict { [RoomRules.MAP] = bad }).Has(RoomRules.MAP), Is.False, bad + " names no other hall");
            Assert.That(RoomRules.Sanitize(new GDict { [RoomRules.MAP] = 2.0 })[RoomRules.MAP], Is.EqualTo(2L), "a number as JSON has it");
        }
    }
}
