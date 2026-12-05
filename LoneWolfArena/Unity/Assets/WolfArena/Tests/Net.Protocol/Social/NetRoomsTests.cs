// Social lane: Assets/WolfArena/Tests/Net.Protocol/Social/NetRoomsTests.cs (NUnit; dotnet and Unity).
// NetRooms (scripts/net_rooms.gd at the pin 19eeff1) against Goldens/Social/net_rooms.txt, which the real Godot
// 4.7.2 made from the game's own net_rooms.gd (Goldens/Social/make_social.gd), and the checks of
// tests/menus_unit.gd's _rooms that need no room card.
using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;

namespace WolfArena.Net.Protocol.Tests.Social
{
    public class NetRoomsTests
    {
        const string FILE = "net_rooms.txt";

        /// The functions of net_rooms.txt the port does not run yet, each with what it waits for: the
        /// list shrinks as NetRooms grows, and a function new in the golden fails here until it is placed.
        static readonly Dictionary<string, string> WAITING = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["card_text"] = "GDict and GV (foundation)",
            ["ext_text"] = "GDict and GV (foundation)",
            ["shown"] = "GDict and GV (foundation)",
            ["is_full"] = "GDict and GV (foundation)",
            ["joinable"] = "GDict and GV (foundation)",
            ["card_json"] = "GodotJson and GStr (foundation), GCrypto's signatures (relay)",
            ["gone_json"] = "GodotJson and GStr (foundation), GCrypto's signatures (relay)",
            ["summary"] = "RoomRules (foundation)",
            ["rank_of"] = "GameState.IsFriend (data), Cloud.peers (relay)",
            ["my_fields"] = "RoomRules (foundation), Cloud's room fields (relay), GameState.Profile (data)",
        };

        static readonly string[] PORTED = { "const", "_whole", "fresh", "_in_window", "gone_text" };

        [Test]
        public void TheGoldensAreGodotsAtThePin()
        {
            List<string> files = SocialGolden.Files();
            Assert.That(files, Is.SupersetOf(new[] { "cloud_social.txt", "net_chat.txt", "net_group.txt", "net_match.txt",
                "net_rooms.txt", "net_team_match.txt", "signed.txt" }));
            foreach (string file in files)
            {
                string head = SocialGolden.Head(file);
                Assert.That(head, Does.StartWith("# Wolf Arena social goldens: "), file);
                Assert.That(head, Does.Contain(" at the Godot pin " + SocialGolden.PIN + ", "), file + " names the pin");
                Assert.That(head, Does.Contain("(Godot 4.7.2-stable"), file + " was made by Godot 4.7.2");
                Assert.That(SocialGolden.Cases(file), Is.Not.Empty, file);      // (and every line of it reads)
            }
        }

        [Test]
        public void EveryNetRoomsFunctionIsPortedOrWaits()
        {
            var fns = new SortedSet<string>(StringComparer.Ordinal);
            foreach (GoldenCase c in SocialGolden.Cases(FILE))
                fns.Add(c.Fn);
            var placed = new SortedSet<string>(PORTED, StringComparer.Ordinal);
            placed.UnionWith(WAITING.Keys);
            Assert.That(fns, Is.EquivalentTo(placed), "every function of " + FILE + " is ported or waits for something named here");
            foreach (string fn in PORTED)
                Assert.That(WAITING.ContainsKey(fn), Is.False, fn + " is ported: it waits no more");
        }

        // net_rooms.gd's constants: the same names, values and kinds (an int is a long, a float a double).
        [Test]
        public void Constants()
        {
            int n = SocialGolden.Check(FILE, "const", c =>
            {
                FieldInfo f = typeof(NetRooms).GetField((string)c.Args[0], BindingFlags.Public | BindingFlags.Static);
                Assert.That(f, Is.Not.Null, "NetRooms." + c.Args[0]);
                Assert.That(f.IsLiteral, Is.True, "NetRooms." + c.Args[0] + " is a const");
                return f.GetRawConstantValue();
            });
            Assert.That(n, Is.EqualTo(16));
        }

        [Test]
        public void Whole()
        {
            int n = SocialGolden.Check(FILE, "_whole", c => NetRooms.Whole(c.Args[0], (long)c.Args[1], (long)c.Args[2]));
            Assert.That(n, Is.EqualTo(72));
        }

        // make_social.gd writes the goldens with full precision: Godot's default keeps 15 significant digits,
        // and 0.1 + 0.2 would read back as 0.3, another double than the one Godot computed, so a case could
        // pass or fail for a value Godot never had.
        [Test]
        public void TheGoldensKeepEveryDigitOfAFloat()
        {
            const double sum = 0.1 + 0.2;
            Assert.That(sum, Is.Not.EqualTo(0.3));
            bool found = false;
            foreach (GoldenCase c in SocialGolden.Of(FILE, "_whole"))
                found |= c.Args[0] is double d && d.Equals(sum);
            Assert.That(found, Is.True, FILE + " has _whole cases of 0.1 + 0.2 with all its digits (0.30000000000000004)");
        }

        [Test]
        public void Fresh()
        {
            int n = SocialGolden.Check(FILE, "fresh", c => NetRooms.Fresh((long)c.Args[0], (long)c.Args[1]));
            Assert.That(n, Is.EqualTo(9));
        }

        [Test]
        public void InWindow()
        {
            int n = SocialGolden.Check(FILE, "_in_window", c => NetRooms.InWindow((long)c.Args[0], (long)c.Args[1], (bool)c.Args[2]));
            Assert.That(n, Is.EqualTo(18));
        }

        [Test]
        public void GoneText()
        {
            int n = SocialGolden.Check(FILE, "gone_text", c => NetRooms.GoneText((string)c.Args[0], (string)c.Args[1], (long)c.Args[2]));
            Assert.That(n, Is.EqualTo(3));
        }

        // tests/menus_unit.gd _rooms: "MAX_AGE_S outlasts three cards of this version and two of the last one"
        // (1.10.0 sent its card every 30 s).
        [Test]
        public void MaxAgeOutlastsThreeCardsOfThisVersionAndTwoOfTheLastOne()
        {
            Assert.That(NetRooms.CARD_EVERY_S * 3.0 <= NetRooms.MAX_AGE_S && 30.0 * 2.0 <= NetRooms.MAX_AGE_S, Is.True);
        }

        // The window of a card its host sends now reaches further back than a kept card's, never further
        // ahead (the time rules of the header: LIVE_AGE_S for a slow host's clock, FUTURE_S both ways).
        [Test]
        public void ALiveCardMayBeOlderThanAKeptOneNeverNewer()
        {
            const long now = 1793800000;
            Assert.That(NetRooms.InWindow(now - NetRooms.LIVE_AGE_S, now, false) && !NetRooms.InWindow(now - NetRooms.LIVE_AGE_S, now, true), Is.True);
            Assert.That(NetRooms.InWindow(now + NetRooms.FUTURE_S, now, true) && NetRooms.InWindow(now + NetRooms.FUTURE_S, now, false), Is.True);
            Assert.That(NetRooms.InWindow(now + NetRooms.FUTURE_S + 1, now, true) || NetRooms.InWindow(now + NetRooms.FUTURE_S + 1, now, false), Is.False);
            for (long ts = now - 200; ts <= now + 100; ts++)
                Assert.That(NetRooms.InWindow(ts, now, true), Is.EqualTo(NetRooms.Fresh(ts, now)), "a kept card's window is fresh()'s, ts " + ts);
        }

        // The golden reader itself: Godot's JSON as make_social.gd writes it.
        [Test]
        public void TheGoldenReaderKeepsGodotsKindsAndOrder()
        {
            var v = (List<object>)SocialGolden.Parse("[1,1.0,-0.5,1e99999,-1e99999,9007199254740993,\"a\\\"\\\\\\n\\t\\u00e9\",true,null,{\"b\":1,\"a\":[]}]");
            Assert.That(v[0], Is.TypeOf<long>().And.EqualTo(1L));
            Assert.That(v[1], Is.TypeOf<double>().And.EqualTo(1.0));
            Assert.That(v[2], Is.EqualTo(-0.5));
            Assert.That(v[3], Is.EqualTo(double.PositiveInfinity));
            Assert.That(v[4], Is.EqualTo(double.NegativeInfinity));
            Assert.That(v[5], Is.EqualTo(9007199254740993L), "an int past 2^53 stays exact");
            Assert.That(v[6], Is.EqualTo("a\"\\\n\té"));
            Assert.That(v[7], Is.EqualTo(true));
            Assert.That(v[8], Is.Null);
            var o = (GoldenObject)v[9];
            Assert.That(o.Keys, Is.EqualTo(new[] { "b", "a" }), "Godot's order, not sorted");
            Assert.That(SocialGolden.Show(v), Is.EqualTo("[1,1.0,-0.5,1e99999,-1e99999,9007199254740993,\"a\\\"\\\\\\n\\té\",true,null,{\"b\":1,\"a\":[]}]"));
            Assert.That(SocialGolden.Same(1L, 1.0), Is.False, "an int is not a float");
            Assert.That(SocialGolden.Same(SocialGolden.Parse("{\"a\":1,\"b\":2}"), SocialGolden.Parse("{\"b\":2,\"a\":1}")), Is.False, "the order counts");
            // What Godot 4.7.2 writes beyond JSON: a control character raw but the six it escapes, U+000B as
            // "\v"; and full precision's floats.
            Assert.That(SocialGolden.Parse("\"a\u0001\u001f\u007fb\\v\\b\\f\""), Is.EqualTo("a\u0001\u001f\u007fb\v\b\f"));
            Assert.That(SocialGolden.Show("a\u0001\v"), Is.EqualTo("\"a\\u0001\\v\""));
            Assert.That(SocialGolden.Parse("[9.000000000000001e+15,1.5e-07,0.30000000000000004]"),
                Is.EqualTo(new List<object> { 9000000000000001.0, 1.5e-7, 0.1 + 0.2 }));
            foreach (string bad in new[] { "", "[1,]", "{\"a\":1,\"a\":2}", "01", "1.", "\"x", "[1] 2", "tru", "\"\t\"", "\"\n\"", "\"\r\"",
                         "\"\v\"", "\"\b\"", "\"\f\"", "\"\0\"", "\"\\x\"" })
                Assert.Throws<FormatException>(() => SocialGolden.Parse(bad), bad);
        }
    }
}
