// Social lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Social/CloudRoomsMainGoldenTests.cs (NUnit; dotnet and Unity).
// Cloud.Rooms.cs's custom rooms ON THE WIRE, held to the Godot game's own answers ON MAIN (rooms_main.txt, made at main
// ead26469 by Goldens/Social/make_rooms.gd with Godot 4.7.2: the port follows main, and a Godot phone and a Unity phone
// share a custom room while both builds exist, so each must read the other's asks and answers byte for byte): the
// versions the rooms' messages carry and the rooms' timings (const 19: the topics' root, the card's "sv" SIGNS, the
// rules' "rv" TEXT_V, the gun numbers' "wv" NUMBERS_V, the join's waits, the room groups' beats and timeouts), the
// password's key and tags (room_key 6; room_tag 6, an empty key or message making no tag as Godot's HMAC answers it),
// what a host signs in its answer with main's gun numbers (room_answer_text 7), the gun numbers' checks of what comes
// off the wire (same_numbers, answer_other_numbers: 18 each), a host's answer with its gun numbers (answer_wv 4), the
// ask a joiner publishes (ask 4: _tick_room's, topic and payload as they go to the relay) and what a host publishes to
// an ask (answer 15: _on_room_ask's, the ask handed over as the relay hands it). A signed answer's signature is checked
// here against the host's key over room_answer_text, then written as make_rooms.gd writes it ("<signs: TEXT>", its key
// "<pk>"): the rest of the payload is compared as it went. CloudRoomsGoldenTests reads the functions main shares with
// the pin (cloud_social.txt).
// [Category("Golden")]: plain .NET and files under Goldens/ only.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Net.Protocol.Tests.Relay;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.Social
{
    [Category("Golden")]
    public class CloudRoomsMainGoldenTests
    {
        const string FILE = "rooms_main.txt";

        /// The functions of rooms_main.txt, each checked by a test here.
        static readonly string[] CHECKED =
        {
            "const", "room_key", "room_tag", "room_answer_text", "same_numbers", "answer_other_numbers", "answer_wv", "ask", "answer",
        };

        /// The port's twin of each constant rooms_main.txt holds ("<script> <name>"): the versions a room's messages
        /// carry and the rooms' and room groups' timings and limits.
        static readonly Dictionary<string, object> CONSTS = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            { "cloud.gd ROOT", Cloud.ROOT }, { "net_rooms.gd SIGNS", NetRooms.SIGNS }, { "room_rules.gd TEXT_V", Core.Rules.RoomRules.TEXT_V },
            { "weapons.gd NUMBERS_V", Cloud.NumbersV() }, { "cloud.gd JOIN_TIMEOUT_MS", Cloud.JOIN_TIMEOUT_MS },
            { "cloud.gd ANSWER_WAIT_MS", Cloud.ANSWER_WAIT_MS }, { "cloud.gd ROOM_SIGNED", new List<object>(Cloud.ROOM_SIGNED) },
            { "cloud.gd REJOIN_TIMEOUT_MS", Cloud.REJOIN_TIMEOUT_MS }, { "cloud.gd HELD_GAP_MS", Cloud.HELD_GAP_MS },
            { "cloud.gd AWAY_ASKERS", Cloud.AWAY_ASKERS }, { "cloud.gd AWAY_NEW", Cloud.AWAY_NEW }, { "cloud.gd ROOM_RULES", Cloud.ROOM_RULES },
            { "cloud.gd GROUP_MAX", Cloud.GROUP_MAX }, { "cloud.gd GROUP_BEAT_S", Cloud.GROUP_BEAT_S },
            { "cloud.gd GROUP_TIMEOUT_MS", Cloud.GROUP_TIMEOUT_MS }, { "cloud.gd GROUP_SLOW_BEAT_S", Cloud.GROUP_SLOW_BEAT_S },
            { "cloud.gd GROUP_SLOW_TIMEOUT_MS", Cloud.GROUP_SLOW_TIMEOUT_MS }, { "cloud.gd GROUP_RATE", Cloud.GROUP_RATE },
            { "cloud.gd GROUP_JOIN_S", Cloud.GROUP_JOIN_S },
        };

        [SetUp]
        public void Fresh()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
        }

        [TearDown]
        public void Forget()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
        }

        static FakeClock NewClock() => new FakeClock { TicksUs = 1000L * 1000 * 1000 };

        static string S(GoldenCase c, int i) => (string)c.Args[i];

        /// What a phone published since it forgot: one PUBLISH as [topic, payload text] (a retained one says so in its
        /// topic, which no golden has), none as null, more as the list of them all (each a mismatch that shows).
        static object Said(LobbyPhone p)
        {
            var all = new List<object>();
            foreach ((string topic, bool retained, byte[] payload) in p.AllWrites())
                all.Add(new List<object> { retained ? topic + " (retained)" : topic, GStr.FromUtf8(payload) });
            return all.Count == 0 ? null : all.Count == 1 ? all[0] : all;
        }

        [Test]
        public void EveryFunctionOfRoomsMainIsChecked()
        {
            var fns = new SortedSet<string>(StringComparer.Ordinal);
            foreach (GoldenCase c in SocialGolden.Cases(FILE))
                fns.Add(c.Fn);
            Assert.That(fns, Is.EquivalentTo(CHECKED), "every function of " + FILE + " is checked here");
        }

        /// const: args [script, name]. A dictionary is compared in the golden's key order (the port's is a lookup
        /// table: its own order means nothing).
        [Test]
        public void TheRoomsVersionsAndTimingsAreMains()
        {
            int n = SocialGolden.Check(FILE, "const", c =>
            {
                if (!CONSTS.TryGetValue(S(c, 0) + " " + S(c, 1), out object v))
                    return "<no twin in the port>";
                if (!(c.Out is GoldenObject want) || !(v is IReadOnlyDictionary<string, object> table))
                    return v;
                var got = new GoldenObject();
                foreach (string k in want.Keys)
                {
                    if (table.TryGetValue(k, out object x))
                        got.Add(k, x);
                }
                return table.Count == got.Count ? got : (object)"<other keys>";
            });
            Assert.That(n, Is.EqualTo(CONSTS.Count), "every constant of the port's table is in the golden");
        }

        /// room_key: args [code, pin]; out the key in hex.
        [Test]
        public void ThePasswordsKeyIsGodots()
        {
            Assert.That(SocialGolden.Check(FILE, "room_key", c => GStr.HexEncode(Cloud.RoomKey(S(c, 0), S(c, 1)))), Is.EqualTo(6));
        }

        /// room_tag: args [key in hex ("" for none), what, sender].
        [Test]
        public void ThePasswordsTagsAreGodots()
        {
            Assert.That(SocialGolden.Check(FILE, "room_tag", c => Cloud.RoomTag(RelayGolden.Hex(S(c, 0)), S(c, 1), S(c, 2))), Is.EqualTo(6));
        }

        /// room_answer_text: args [kind, code, to, an, full, sec, hn, wv] (-1: none).
        [Test]
        public void WhatAHostSignsWithItsGunNumbersIsGodots()
        {
            Assert.That(SocialGolden.Check(FILE, "room_answer_text", c => Cloud.RoomAnswerText(S(c, 0), S(c, 1), S(c, 2), S(c, 3),
                (bool)c.Args[4], S(c, 5), (long)c.Args[6], (long)c.Args[7])), Is.EqualTo(7));
        }

        /// same_numbers and answer_other_numbers: args [d], d as it comes off the wire (every number a float).
        [Test]
        public void TheGunNumbersChecksAreGodots()
        {
            Assert.That(Cloud.NumbersV(), Is.EqualTo(4L), "main's Weapons.NUMBERS_V");
            Assert.That(SocialGolden.Check(FILE, "same_numbers", c => Cloud.SameNumbers((GDict)SocialGolden.ToGodot(c.Args[0]))),
                Is.EqualTo(18));
            Assert.That(SocialGolden.Check(FILE, "answer_other_numbers", c => Cloud.AnswerOtherNumbers((GDict)SocialGolden.ToGodot(c.Args[0]))),
                Is.EqualTo(18));
        }

        /// answer_wv: args [msg, says_wv]; out the answer (in its own key order: "wv" last when new, in its place when not).
        [Test]
        public void AnAnswerSaysTheHostsGunNumbersAsGodotsDoes()
        {
            Assert.That(SocialGolden.Check(FILE, "answer_wv", c =>
                SocialGolden.FromGodot(Cloud.AnswerWv((GDict)SocialGolden.ToGodot(c.Args[0]), (bool)c.Args[1]))), Is.EqualTo(4));
        }

        /// ask: args [my_id, pk, name, bundle, code, pin, an]: a joiner asking (its join as JoinRoom makes it, the nonce
        /// given; a new install's profile with that name and outfit); out [topic, payload]: what one frame of its
        /// TickRoom publishes.
        [Test]
        public void TheAskAJoinerPublishesIsGodotsByteForByte()
        {
            FakeClock clock = NewClock();
            Assert.That(SocialGolden.Check(FILE, "ask", c =>
            {
                var p = new LobbyPhone(clock, 2, lobby: false);
                p.Game.Profile["name"] = S(c, 2);
                p.Game.Profile["bundle"] = S(c, 3);
                Assert.That(p.Game.ProfileToShare().Get("bundle"), Is.EqualTo(S(c, 3)), c + ": a new install's profile is shared as it is");
                p.C.MyId = S(c, 0);
                p.C.PkPem = S(c, 1);
                string code = S(c, 4), pin = S(c, 5);
                p.C.Join = new GDict
                {
                    { "code", code }, { "key", Cloud.RoomKey(code, pin) }, { "t", clock.TicksMs }, { "ask_t", 0.0 }, { "pw", pin != "" },
                    { "an", S(c, 6) }, { "host", "" }, { "pk", "" },
                };
                p.C.JoinState = "asking";
                p.Forget();
                p.C.TickRoom(0.016);
                return Said(p);
            }), Is.EqualTo(4));
        }

        /// answer: args [host {id, code, pin, rules, kicked, guest}, ask payload]: a host (no group: the plain "rin" of
        /// a 1 vs 1, so nothing random is in it) hears the ask on its room's topic; out [topic, payload] of what it
        /// publishes, null for nothing. The host's key is a test key (Godot's was made for its run): a signed answer's
        /// signature is checked against it over room_answer_text, its "sig" then written "<signs: TEXT>" and its "pk"
        /// "<pk>" in the payload's own text.
        [Test]
        public void WhatAHostPublishesToAnAskIsGodotsByteForByte()
        {
            FakeClock clock = NewClock();
            int signed = 0;
            Assert.That(SocialGolden.Check(FILE, "answer", c =>
            {
                var h = (GoldenObject)c.Args[0];
                var host = new LobbyPhone(clock, 1, lobby: false);
                host.C.MyId = (string)h["id"];
                host.C.RoomCode = (string)h["code"];
                host.C.RoomPin = (string)h["pin"];
                host.C.RoomRules = (GDict)SocialGolden.ToGodot(h["rules"]);
                host.C.RoomGuest = (GDict)SocialGolden.ToGodot(h["guest"]);
                foreach (object id in (List<object>)h["kicked"])
                    host.C.RoomKicked[(string)id] = true;
                host.Forget();
                host.C.OnPublish(Cloud.ROOT + "/c/" + host.C.RoomCode, GStr.Utf8(S(c, 1)));
                if (!(Said(host) is List<object> said) || !(said[0] is string topic))
                    return Said(host);           // (nothing, or more than one: as it is)
                string raw = (string)said[1];
                var d = GodotJson.ParseString(raw) as GDict ?? new GDict();
                if (d.Get("sig") is string sig)
                {
                    signed++;
                    string text = Cloud.RoomAnswerText(GV.Str(d.Get("t", "")), host.C.RoomCode, topic.Substring(topic.LastIndexOf('/') + 1),
                        GV.Str(d.Get("an", "")), GV.Truthy(d.Get("full", false)), GV.Str(d.Get("sec", "")), Cloud.AnswerCounter(d.Get("hn")),
                        Cloud.AnswerCounter(d.Get("wv")));
                    Assert.That(d.Get("pk"), Is.EqualTo(host.C.PkPem), c + ": the host's key");
                    Assert.That(Cloud.VerifySigned(host.C.PkPem, text, sig), Is.True, c + ": signed over room_answer_text");
                    raw = raw.Replace(GodotJson.Stringify(sig), GodotJson.Stringify("<signs: " + text + ">"));
                    raw = raw.Replace(GodotJson.Stringify(host.C.PkPem), GodotJson.Stringify("<pk>"));
                }
                return new List<object> { topic, raw };
            }), Is.EqualTo(15));
            Assert.That(signed, Is.EqualTo(9), "the signed answers (an ask with a nonce, answered; a full room says nothing to an ask with its own numbers)");
        }
    }
}
