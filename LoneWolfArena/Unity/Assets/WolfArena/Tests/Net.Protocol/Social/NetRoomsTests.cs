// Social lane: Assets/WolfArena/Tests/Net.Protocol/Social/NetRoomsTests.cs (NUnit; dotnet and Unity).
// NetRooms (scripts/net_rooms.gd at the pin 19eeff1) against Goldens/Social/net_rooms.txt and signed.txt, which the
// real Godot 4.7.2 made from the game's own net_rooms.gd (Goldens/Social/make_social.gd): every static of
// net_rooms.gd (my_fields over a Cloud in each state the golden names, since Cloud.Rooms.cs), the card texts Godot
// signed with a real key, and
// NetRooms.check on 67 signed cards (names cleaned and the full rules parsed by the foundation lane's RoomRules).
// tests/menus_unit.gd's list checks are in NetRoomsListTests.cs.
using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Net.Protocol.Tests.Relay;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.Social
{
    [Category("Golden")]
    public class NetRoomsTests
    {
        const string FILE = "net_rooms.txt";

        /// The functions of net_rooms.txt the port does not run yet, each with what it waits for: the
        /// list shrinks as NetRooms grows, and a function new in the golden fails here until it is placed.
        static readonly Dictionary<string, string> WAITING = new Dictionary<string, string>(StringComparer.Ordinal);

        static readonly string[] PORTED = { "const", "_whole", "fresh", "_in_window", "gone_text", "card_text", "ext_text", "card_json",
            "gone_json", "shown", "is_full", "joinable", "rank_of", "summary", "my_fields" };

        const string SIGNED = "signed.txt";

        TestSocialLink link;

        [SetUp]
        public void SetUp() => NetRooms.Link = link = new TestSocialLink();

        [TearDown]
        public void TearDown() => NetRooms.Link = null;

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
                if (SocialGolden.MAIN_MADE.Contains(file))
                    Assert.That(head, Does.Contain(" on main " + SocialGolden.MAIN + ", "), file + " names the main it was made at");
                else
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

        [Test]
        public void CardText()
        {
            int n = SocialGolden.Check(FILE, "card_text", c => NetRooms.CardText((GDict)SocialGolden.ToGodot(c.Args[0])));
            Assert.That(n, Is.EqualTo(7));
        }

        [Test]
        public void ExtText()
        {
            int n = SocialGolden.Check(FILE, "ext_text", c => NetRooms.ExtText((GDict)SocialGolden.ToGodot(c.Args[0])));
            Assert.That(n, Is.EqualTo(6));
        }

        [Test]
        public void Shown()
        {
            int n = SocialGolden.Check(FILE, "shown", c => NetRooms.Shown((GDict)SocialGolden.ToGodot(c.Args[0])));
            Assert.That(n, Is.EqualTo(8));
        }

        // summary's args: [the rules, team]. Godot's answer is the first two of RoomRules.summary over the rules
        // sanitized, joined by " - " (both halves are the foundation lane's Core.Rules RoomRules). A fixed gun's name
        // is weapons.gd's at the pin (SaveTables: CATCH-UP guns). A room without the closing zone says NO FLOOD here
        // (Tools/ported_from/flood_ring.txt).
        [Test]
        public void Summary()
        {
            int n = SocialGolden.Check(FILE, "summary", c => NetRooms.Summary((GDict)SocialGolden.ToGodot(c.Args[0]), (bool)c.Args[1]).Replace("NO FLOOD", "NO ZONE", StringComparison.Ordinal));
            Assert.That(n, Is.EqualTo(24));
        }

        [Test]
        public void IsFullAndJoinable()
        {
            Assert.That(SocialGolden.Check(FILE, "is_full", c => NetRooms.IsFull((GDict)SocialGolden.ToGodot(c.Args[0]))), Is.EqualTo(8));
            Assert.That(SocialGolden.Check(FILE, "joinable", c => NetRooms.Joinable((GDict)SocialGolden.ToGodot(c.Args[0]))), Is.EqualTo(8));
        }

        // rank_of's args: [id, the profile's friends, the ids in Game.cloud's peers (null: no Cloud yet)].
        [Test]
        public void RankOf()
        {
            int n = SocialGolden.Check(FILE, "rank_of", c =>
            {
                NetRooms.Link = link = new TestSocialLink();
                foreach (object id in (List<object>)c.Args[1])
                    link.Friends.Add((string)id);
                if (c.Args[2] is List<object> peers)
                {
                    link.Peers = new HashSet<string>(StringComparer.Ordinal);
                    foreach (object id in peers)
                        link.Peers.Add((string)id);
                }
                return NetRooms.RankOf((string)c.Args[0]);
            });
            Assert.That(n, Is.EqualTo(8));
        }

        // card_json / gone_json signed with a key of the test's own: each signature is checked against that key
        // first and then written "<signs: TEXT>", as make_social.gd wrote Godot's (its _placeholders), so the
        // whole JSON text compares, and so does the text each signature covers.
        [Test]
        public void CardJson()
        {
            CryptoKey key = TestKeys.Get(0);
            int n = SocialGolden.Check(FILE, "card_json", c =>
            {
                string text = NetRooms.CardJson((GDict)SocialGolden.ToGodot(c.Args[0]), (string)c.Args[1], (string)c.Args[2], (long)c.Args[3], key);
                var p = (GDict)GodotJson.ParseString(text);
                var signs = new List<string[]> { new[] { "sig", NetRooms.CardText(p) } };
                if (p.Has("xs"))
                    signs.Add(new[] { "xs", NetRooms.ExtText(p) });
                return Placeholders(text, signs, TestKeys.Pem(key));
            });
            Assert.That(n, Is.EqualTo(7));
        }

        /// my_fields: args [the profile's name, the Cloud's state (null: no Cloud)]: make_social.gd _my_fields sets each
        /// key on a Cloud made there, "in_room" as its _grp's keys (a group room id or none), over a new install's
        /// profile with that name.
        [Test]
        public void MyFields()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            try
            {
                int n = SocialGolden.Check(FILE, "my_fields", c =>
                {
                    if (c.Args[1] == null)
                        return SocialGolden.FromGodot(NetRooms.MyFields(null));
                    var clock = new FakeClock { TicksUs = 1000L * 1000 * 1000 };
                    var log = new RecordingLog();
                    var files = new MemoryFileStore();
                    var game = new GameState(files, clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
                    game.LoadAll();
                    game.Profile["name"] = c.Args[0];
                    var cloud = new Cloud(new FakeNetFactory(), clock, files, game, new FakeServerLink(), log);
                    var st = (GDict)SocialGolden.ToGodot(c.Args[1]);
                    cloud.RoomCode = (string)st["room_code"];
                    cloud.RoomPin = (string)st["room_pin"];
                    cloud.RoomPublic = (bool)st["room_public"];
                    cloud.RoomRules = (GDict)st["room_rules"];
                    cloud.RoomAgain = (GDict)st["room_again"];
                    cloud.Group = (GDict)st["group"];
                    cloud.MyId = (string)st["my_id"];
                    cloud.InSession = (bool)st["in_session"];
                    cloud.SessionMulti = (bool)st["session_multi"];
                    cloud.Grp = (bool)st["in_room"] ? new GDict { { "gid", "00112233445566778899aabbccddeeff" } } : new GDict();
                    return SocialGolden.FromGodot(NetRooms.MyFields(cloud));
                });
                Assert.That(n, Is.EqualTo(24));
            }
            finally
            {
                Services.Reset();
                CarryOver.ResetForTests();
            }
        }

        [Test]
        public void GoneJson()
        {
            CryptoKey key = TestKeys.Get(0);
            int n = SocialGolden.Check(FILE, "gone_json", c =>
            {
                string text = NetRooms.GoneJson((string)c.Args[0], (string)c.Args[1], (string)c.Args[2], (long)c.Args[3], key);
                return Placeholders(text, new List<string[]> { new[] { "sig", NetRooms.GoneText((string)c.Args[0], (string)c.Args[2], (long)c.Args[3]) } },
                    TestKeys.Pem(key));
            });
            Assert.That(n, Is.EqualTo(3));
        }

        // signed.txt's rooms.card_json and rooms.gone_json carry Godot's real signatures (the run's key, its public
        // half in the card): they verify over the texts the port builds, and the port's JSON with its own key is
        // Godot's but for the signatures.
        [Test]
        public void TheCardTextsAreTheOnesGodotSigned()
        {
            CryptoKey key = TestKeys.Get(0);
            GoldenCase card = SocialGolden.Of(SIGNED, "rooms.card_json")[0];
            var godot = (GDict)GodotJson.ParseString((string)card.Out);
            string pk = (string)card.Args[2];
            Assert.That(TestSocialLink.KeyTextOk(pk), Is.True, "the run's key text is one the game takes");
            Assert.That(link.VerifySigned(pk, NetRooms.CardText(godot), (string)godot["sig"]), Is.True, "Godot's sig signs the port's card_text");
            Assert.That(link.VerifySigned(pk, NetRooms.ExtText(godot), (string)godot["xs"]), Is.True, "Godot's xs signs the port's ext_text");
            string mine = NetRooms.CardJson((GDict)SocialGolden.ToGodot(card.Args[0]), (string)card.Args[1], pk, (long)card.Args[3], key);
            var p = (GDict)GodotJson.ParseString(mine);
            var signs = new List<string[]> { new[] { "sig", NetRooms.CardText(p) }, new[] { "xs", NetRooms.ExtText(p) } };
            var theirs = new List<string[]> { new[] { "sig", NetRooms.CardText(godot) }, new[] { "xs", NetRooms.ExtText(godot) } };
            Assert.That(Placeholders(mine, signs, TestKeys.Pem(key)), Is.EqualTo(Placeholders((string)card.Out, theirs, pk)));

            GoldenCase gone = SocialGolden.Of(SIGNED, "rooms.gone_json")[0];
            var g = (GDict)GodotJson.ParseString((string)gone.Out);
            string goneText = NetRooms.GoneText((string)gone.Args[0], (string)gone.Args[2], (long)gone.Args[3]);
            Assert.That(link.VerifySigned((string)gone.Args[1], goneText, (string)g["sig"]), Is.True, "Godot's closing card signs the port's gone_text");
            string myGone = NetRooms.GoneJson((string)gone.Args[0], (string)gone.Args[1], (string)gone.Args[2], (long)gone.Args[3], key);
            Assert.That(Placeholders(myGone, new List<string[]> { new[] { "sig", goneText } }, TestKeys.Pem(key)),
                Is.EqualTo(Placeholders((string)gone.Out, new List<string[]> { new[] { "sig", goneText } }, (string)gone.Args[1])));
        }

        // NetRooms.check of signed.txt's 67 cards (args [name, payload, topic, now, me, any_age]): every rule of
        // _entry at its limit, the extension kept or dropped, the names cleaned, the full rules parsed. The case
        // "blocked host" has the card's host blocked (make_social.gd sets Game.profile.blocked for it alone).
        [Test]
        public void Check()
        {
            int n = SocialGolden.Check(SIGNED, "rooms.check", c =>
            {
                NetRooms.Link = link = new TestSocialLink();
                if ((string)c.Args[0] == "blocked host")
                    link.Blocked.Add((string)c.Args[2]);
                GDict e = NetRooms.Check(GStr.Utf8((string)c.Args[1]), (string)c.Args[2], (long)c.Args[3], (string)c.Args[4], (bool)c.Args[5]);
                return SocialGolden.FromGodot(e);
            });
            Assert.That(n, Is.EqualTo(67));
        }

        // make_social.gd _placeholders: each signature (field -> the text it signs) checked against `pk` first, so
        // the text is the one it signs, then written "<signs: TEXT>" in the JSON text.
        string Placeholders(string json, List<string[]> signs, string pk)
        {
            var d = (GDict)GodotJson.ParseString(json);
            string text = json;
            foreach (string[] s in signs)
            {
                string sig = (string)d[s[0]];
                Assert.That(link.VerifySigned(pk, s[1], sig), Is.True, s[0] + " signs " + s[1]);
                string quoted = GodotJson.Stringify(sig);
                Assert.That(text.IndexOf(quoted, StringComparison.Ordinal), Is.EqualTo(text.LastIndexOf(quoted, StringComparison.Ordinal)),
                    "the signature of " + s[0] + " is in the text once");
                text = text.Replace(quoted, GodotJson.Stringify("<signs: " + s[1] + ">"));
            }
            return text;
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
