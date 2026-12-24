// Foundation lane: WolfArena.Core.Rules.RoomRules against Goldens/Rules/room_rules.json, which
// Goldens/Rules/make_rules.gd wrote with the Godot game's own scripts/room_rules.gd at the pin 19eeff1 (Godot 4.7.2):
// every function on rules a host, an older build, a hand-typed text or a broken phone could send, value for value
// and type for type, with the errors Godot reported while computing them.
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Core.Rules.Tests
{
    [TestFixture]
    [Category("Golden")]
    public sealed class RoomRulesGoldenTests
    {
        const string FILE = "room_rules.json";
        const string SCRIPT = "res://scripts/room_rules.gd";

        static readonly string[] Sections = {
            "consts", "sanitize", "text", "parse", "needs_new", "is_classic", "classic", "table", "summary", "clean_name",
            "default_name", "instance", "forced_gun", "active",
        };

        RulesLog log;

        [SetUp]
        public void SetUp()
        {
            log = new RulesLog();
            Services.Reset();
            Services.Register<ILog>(log);
        }

        [TearDown]
        public void TearDown() => Services.Reset();

        [Test]
        public void EveryRowOfTheGoldenIsATestCase()
        {
            // A section make_rules.gd adds (a new pin: PLAN 0.1) fails here until a test below checks it.
            Dictionary<string, object> top = RulesGolden.Load(FILE);
            var keys = new List<string>(top.Keys);
            keys.Sort(StringComparer.Ordinal);
            var want = new List<string>(Sections) { "about", "godot", "pin", "maker" };
            want.Sort(StringComparer.Ordinal);
            Assert.That(keys, Is.EqualTo(want));
            Assert.That(top["pin"], Is.EqualTo("19eeff1"));
            Assert.That(top["maker"], Is.EqualTo("Goldens/Rules/make_rules.gd"));
            long rows = 0;
            foreach (string s in Sections)
                rows += RulesGolden.Rows(FILE, s).Count;
            Assert.That(rows, Is.EqualTo(RulesGolden.IndexCount(FILE)), "index.json's count of " + FILE);
        }

        [Test]
        public void TheGoldenHoldsZeroAndMinusZeroApart()
        {
            // The rules {"rounds": 0.0} and {"rounds": -0.0}, both (RulesGolden.ZeroSigns: GDScript would have made
            // the two one constant).
            foreach (string section in new[] { "sanitize", "text", "needs_new", "is_classic", "summary" })
                Assert.That(RulesGolden.ZeroSigns(FILE, section, 0), Is.EqualTo("+-"), section + "'s argument");
        }

        [Test]
        public void ScriptErrorsComeOnlyFromRulesNoBuildWrites()
        {
            // The rows where Godot's builds part ways (ScriptError.cs): the editor the goldens come from, and a debug
            // build, stop a function at a GDScript runtime error, as the port does; a release export goes on past it.
            // Each such row has rules whose ammo, walls or frags is not a bool (in a Dictionary, or in a rules text's
            // fields 2 to 4), which no build of the game writes (Text() writes true / false): only a changed client
            // sends them. A row whose error comes from anything else would make the reference build matter for every
            // player (the integrator's open point): this fails then, and so it does when the count changes (a new
            // golden: compare it with a release export again).
            int errors = 0;
            var others = new List<string>();
            foreach (string s in Sections)
            {
                if (s == "consts")
                    continue;
                List<List<object>> rows = RulesGolden.Rows(FILE, s);
                for (int i = 0; i < rows.Count; i++)
                {
                    if (!HasScriptError(rows[i]))
                        continue;
                    errors++;
                    if (!HasNonBoolToggle(rows[i]))
                        others.Add(s + " row " + i.ToString(CultureInfo.InvariantCulture));
                }
            }
            Assert.That(others, Is.Empty, "GDScript runtime errors from rules a build of the game writes");
            Assert.That(errors, Is.EqualTo(211), "rows with a GDScript runtime error");
        }

        // A ["script", text, function, line] log entry anywhere in a golden row.
        static bool HasScriptError(object node)
        {
            if (!(node is List<object> list))
                return false;
            if (list.Count == 4 && list[0] is string kind && kind == "script")
                return true;
            foreach (object item in list)
            {
                if (HasScriptError(item))
                    return true;
            }
            return false;
        }

        // Rules with an "ammo", "walls" or "frags" that is not a bool anywhere in a golden row: a Dictionary's
        // value, or a rules text ([TEXT_V, rounds, ammo, walls, frags, ...]).
        static bool HasNonBoolToggle(object node)
        {
            if (!(node is List<object> v) || v.Count == 0)
                return false;
            if (v.Count == 2 && v[0] is string kind)
            {
                if (kind == "dict")
                {
                    foreach (object pair in (List<object>)v[1])
                    {
                        var kv = (List<object>)pair;
                        if (RulesGolden.Value(kv[0]) is string key && (key == "ammo" || key == "walls" || key == "frags")
                            && !(RulesGolden.Value(kv[1]) is bool))
                            return true;
                        if (HasNonBoolToggle(kv[1]))
                            return true;
                    }
                    return false;
                }
                if (kind == "str")
                {
                    object fields;
                    try
                    {
                        fields = RulesJson.Parse(RulesGolden.Text(v[1]));
                    }
                    catch (FormatException)
                    {
                        return false;
                    }
                    return fields is List<object> f && f.Count > 4 && !(f[2] is bool && f[3] is bool && f[4] is bool);
                }
            }
            foreach (object item in v)
            {
                if (HasNonBoolToggle(item))
                    return true;
            }
            return false;
        }

        [Test]
        public void ConstantsAreGodots()
        {
            var m = new RulesMismatches(FILE);
            var rows = RulesGolden.Rows(FILE, "consts");
            var ours = new Dictionary<string, object>(StringComparer.Ordinal) {
                { "DEFAULTS", RoomRules.DEFAULTS }, { "ROUNDS", Boxed(RoomRules.ROUNDS) }, { "HP", Boxed(RoomRules.HP) },
                { "SPEED", Boxed(RoomRules.SPEED) }, { "JUMP", Boxed(RoomRules.JUMP) }, { "GUNS", Boxed(RoomRules.GUNS) },
                { "TEXT_V", RoomRules.TEXT_V }, { "NAME_MAX", RoomRules.NAME_MAX }, { "NEW_KEYS", Boxed(RoomRules.NEW_KEYS) },
            };
            foreach (List<object> row in rows)
            {
                string name = (string)row[0];
                Assert.That(ours.ContainsKey(name), Is.True, "a constant the port does not have: " + name);
                m.Value(name, "value", RulesGolden.Value(row[1]), ours[name]);
            }
            Assert.That(rows.Count, Is.EqualTo(ours.Count));
            m.AssertNone(rows.Count, rows.Count);
        }

        [Test]
        public void SanitizeKeepsKnownKeysAndChoicesOnly()
        {
            var m = new RulesMismatches(FILE);
            var rows = RulesGolden.Rows(FILE, "sanitize");
            int n = 0;
            foreach (List<object> row in rows)
            {
                object input = RulesGolden.Value(row[0]);
                string label = "sanitize(" + RulesGolden.Show(input) + ")";
                m.Value(label, "out", RulesGolden.Value(row[1]), RoomRules.Sanitize(input));
                m.Log(label, RulesGolden.Log(row[2], SCRIPT), log.Take());
                n++;
            }
            m.AssertNone(n, rows.Count);
        }

        [Test]
        public void TextIsGodotsLine()
        {
            var m = new RulesMismatches(FILE);
            var rows = RulesGolden.Rows(FILE, "text");
            int n = 0;
            foreach (List<object> row in rows)
            {
                var input = (GDict)RulesGolden.Value(row[0]);
                string label = "text(" + RulesGolden.Show(input) + ")";
                m.Value(label, "text", RulesGolden.Text(row[1]), RoomRules.Text(input));
                m.Log(label, RulesGolden.Log(row[2], SCRIPT), log.Take());
                n++;
            }
            m.AssertNone(n, rows.Count);
        }

        [Test]
        public void ParseReadsTextBackOrGivesNoRules()
        {
            var m = new RulesMismatches(FILE);
            var rows = RulesGolden.Rows(FILE, "parse");
            int n = 0;
            foreach (List<object> row in rows)
            {
                object input = RulesGolden.Value(row[0]);
                string label = "parse(" + RulesGolden.Show(input) + ")";
                m.Value(label, "out", RulesGolden.Value(row[1]), RoomRules.Parse(input));
                m.Log(label, RulesGolden.Log(row[2], SCRIPT), log.Take());
                n++;
            }
            m.AssertNone(n, rows.Count);
        }

        [Test]
        public void NeedsNewIsGodots()
        {
            var m = new RulesMismatches(FILE);
            var rows = RulesGolden.Rows(FILE, "needs_new");
            int n = 0;
            foreach (List<object> row in rows)
            {
                var input = (GDict)RulesGolden.Value(row[0]);
                string label = "needs_new(" + RulesGolden.Show(input) + ")";
                m.Value(label, "out", (bool)row[1], RoomRules.NeedsNew(input));
                m.Log(label, RulesGolden.Log(row[2], SCRIPT), log.Take());
                n++;
            }
            m.AssertNone(n, rows.Count);
        }

        [Test]
        public void IsClassicIsGodots()
        {
            var m = new RulesMismatches(FILE);
            var rows = RulesGolden.Rows(FILE, "is_classic");
            int n = 0;
            foreach (List<object> row in rows)
            {
                var input = (GDict)RulesGolden.Value(row[0]);
                bool team = (bool)row[1];
                string label = "is_classic(" + RulesGolden.Show(input) + ", " + (team ? "true" : "false") + ")";
                m.Value(label, "out", (bool)row[2], RoomRules.IsClassic(input, team));
                m.Log(label, RulesGolden.Log(row[3], SCRIPT), log.Take());
                n++;
            }
            m.AssertNone(n, rows.Count);
        }

        [Test]
        public void ClassicIsTodaysRulesForTheRoomsSize()
        {
            var m = new RulesMismatches(FILE);
            var rows = RulesGolden.Rows(FILE, "classic");
            int n = 0;
            foreach (List<object> row in rows)
            {
                long size = (long)row[0];
                string label = "classic(" + size.ToString(CultureInfo.InvariantCulture) +
                               (row[1] == null ? "" : ", " + RulesGolden.Quote(RulesGolden.Text(row[1]))) + ")";
                GDict actual = row[1] == null ? RoomRules.Classic(size) : RoomRules.Classic(size, RulesGolden.Text(row[1]));
                m.Value(label, "out", RulesGolden.Value(row[2]), actual);
                m.Log(label, RulesGolden.Log(row[3], SCRIPT), log.Take());
                n++;
            }
            m.AssertNone(n, rows.Count);
        }

        [Test]
        public void TableIsTheRuleTablesRowsAndColours()
        {
            var m = new RulesMismatches(FILE);
            var rows = RulesGolden.Rows(FILE, "table");
            int n = 0;
            foreach (List<object> row in rows)
            {
                var input = (GDict)RulesGolden.Value(row[0]);
                bool team = (bool)row[1];
                string label = "table(" + RulesGolden.Show(input) + ", " + (team ? "true" : "false") + ")";
                var actual = new List<object>();
                foreach (RoomRules.TableRow r in RoomRules.Table(input, team))
                    actual.Add(new List<object> { r.Key, r.Label, r.Value, r.Differs });
                m.Value(label, "rows", Flooded(RulesGolden.Value(row[2])), actual);
                m.Log(label, RulesGolden.Log(row[3], SCRIPT), log.Take());
                n++;
            }
            m.AssertNone(n, rows.Count);
        }

        /// The rows and lines of the closing zone, a flood here (Tools/ported_from/flood_ring.txt), in this game's words; the
        /// rule's own name stays "zone".
        static object Flooded(object godot)
        {
            foreach (object row in (List<object>)godot)
                if (row is List<object> r && (string)r[0] == "zone")
                {
                    Assert.That(r[1], Is.EqualTo("SAFE ZONE"));
                    r[1] = "FLOOD";
                    if ((string)r[2] == "CLOSES")
                        r[2] = "COMES";
                }
            int i = ((List<object>)godot).IndexOf("NO ZONE");
            if (i >= 0)
                ((List<object>)godot)[i] = "NO FLOOD";
            return godot;
        }

        [Test]
        public void SummaryIsTheLobbysLines()
        {
            var m = new RulesMismatches(FILE);
            var rows = RulesGolden.Rows(FILE, "summary");
            int n = 0;
            foreach (List<object> row in rows)
            {
                var input = (GDict)RulesGolden.Value(row[0]);
                bool team = (bool)row[1];
                string label = "summary(" + RulesGolden.Show(input) + ", " + (team ? "true" : "false") + ")";
                m.Value(label, "lines", Flooded(RulesGolden.Value(row[2])), Boxed(RoomRules.Summary(input, team)));
                m.Log(label, RulesGolden.Log(row[3], SCRIPT), log.Take());
                n++;
            }
            m.AssertNone(n, rows.Count);
        }

        [Test]
        public void CleanNameIsGodots()
        {
            // Game.clean_text's letters (accents folded, other scripts dropped) and the apostrophe, 24 at most.
            var m = new RulesMismatches(FILE);
            var rows = RulesGolden.Rows(FILE, "clean_name");
            int n = 0;
            foreach (List<object> row in rows)
            {
                string input = RulesGolden.Text(row[0]);
                string label = "clean_name(" + RulesGolden.Quote(input) + ")";
                m.Value(label, "out", RulesGolden.Text(row[1]), RoomRules.CleanName(input));
                m.Log(label, RulesGolden.Log(row[2], SCRIPT), log.Take());
                n++;
            }
            m.AssertNone(n, rows.Count);
        }

        [Test]
        public void DefaultNameIsGodots()
        {
            var m = new RulesMismatches(FILE);
            var rows = RulesGolden.Rows(FILE, "default_name");
            int n = 0;
            foreach (List<object> row in rows)
            {
                string input = RulesGolden.Text(row[0]);
                string label = "default_name(" + RulesGolden.Quote(input) + ")";
                m.Value(label, "out", RulesGolden.Text(row[1]), RoomRules.DefaultName(input));
                m.Log(label, RulesGolden.Log(row[2], SCRIPT), log.Take());
                n++;
            }
            m.AssertNone(n, rows.Count);
        }

        [Test]
        public void AnInstanceReadsWhatTheArenasRead()
        {
            // RoomRules.new(from), then every method the arenas call, in order, each with what Godot reported.
            var m = new RulesMismatches(FILE);
            var rows = RulesGolden.Rows(FILE, "instance");
            int n = 0;
            foreach (List<object> row in rows)
            {
                object from = RulesGolden.Value(row[0]);
                string label = "RoomRules.new(" + RulesGolden.Show(from) + ")";
                var r = from != null ? new RoomRules(from) : new RoomRules();
                m.Value(label, "custom", (bool)row[1], r.Custom);
                m.Value(label, "rules", RulesGolden.Value(row[2]), r.Rules);
                m.Log(label, RulesGolden.Log(row[3], SCRIPT), log.Take());
                foreach (List<object> call in (List<object>)row[4])
                {
                    string method = (string)call[0];
                    var args = (List<object>)RulesGolden.Value(call[1]);
                    string callLabel = label + "." + method + RulesGolden.Show(args);
                    m.Value(callLabel, "result", RulesGolden.Value(call[2]), Call(r, method, args));
                    m.Log(callLabel, RulesGolden.Log(call[3], SCRIPT), log.Take());
                }
                n++;
            }
            m.AssertNone(n, rows.Count);
        }

        static object Call(RoomRules r, string method, List<object> args)
        {
            switch (method)
            {
                case "get_rounds": return r.GetRounds();
                case "speed_mult": return r.SpeedMult();
                case "jump_mult": return r.JumpMult();
                case "hp": return r.Hp();
                case "throwables": return r.Throwables();
                case "zone": return r.Zone();
                case "aim_assist": return r.AimAssist();
                case "unlimited_ammo": return r.UnlimitedAmmo();
                case "throw_cap": return r.ThrowCap((string)args[0], (long)args[1], (long)args[2]);
                case "gun_forced": return r.GunForced();
                case "forced_gun": return r.ForcedGun((long)args[0]);
                default: throw new NotSupportedException("a RoomRules method the test does not know: " + method);
            }
        }

        [Test]
        public void RandomDrawsGodotsGunForEveryDraw()
        {
            // The draw is Cloud.match_seed's (the same on every phone) or the arena's own randi(): the seed of
            // Godot's RandomNumberGenerator, negative ones and those past 32 bits included.
            var m = new RulesMismatches(FILE);
            var rows = RulesGolden.Rows(FILE, "forced_gun");
            var r = new RoomRules(new GDict { { "gun", "random" } });
            int n = 0;
            foreach (List<object> row in rows)
            {
                long draw = long.Parse((string)row[0], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
                string label = "forced_gun(" + (string)row[0] + ")";
                m.Value(label, "gun", (string)row[1], r.ForcedGun(draw));
                m.Log(label, new List<string>(), log.Take());
                n++;
            }
            m.AssertNone(n, rows.Count);
        }

        [Test]
        public void ActiveIsTheRoomsRulesOnlineOnly()
        {
            var m = new RulesMismatches(FILE);
            var rows = RulesGolden.Rows(FILE, "active");
            int n = 0;
            foreach (List<object> row in rows)
            {
                bool online = (bool)row[0];
                var roomRules = (GDict)RulesGolden.Value(row[1]);
                string label = "active() online " + (online ? "true" : "false") + ", room_rules " + RulesGolden.Show(roomRules);
                RoomRules r = RoomRules.Active(online, roomRules);
                m.Value(label, "custom", (bool)row[2], r.Custom);
                m.Value(label, "rules", RulesGolden.Value(row[3]), r.Rules);
                m.Log(label, RulesGolden.Log(row[4], SCRIPT), log.Take());
                n++;
            }
            m.AssertNone(n, rows.Count);
        }

        static List<object> Boxed<T>(IEnumerable<T> items)
        {
            var list = new List<object>();
            foreach (T item in items)
                list.Add(item);
            return list;
        }
    }
}
