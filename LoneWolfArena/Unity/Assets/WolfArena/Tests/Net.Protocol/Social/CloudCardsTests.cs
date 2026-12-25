// Social lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Social/CloudCardsTests.cs (NUnit; dotnet and Unity).
// STEP 2c, Cloud.Cards.cs (cloud.gd "player cards (ALL PLAYERS)", 2880-3217 at the pin 19eeff1, without the identity
// block 2900-2960), held to the Godot tests of the player cards and of the signed friend requests: tests/run_tests.gd
// _test_signed_cards and _test_card_v2, net_feature_check.gd _card_v3 (all but its last check, LobbyNet.career_values:
// STEP 4) and _reach (its friend-request half), net_security_unit.gd _friend_inbox (and the friend-request halves of
// _older_builds and _inbox_classes: CloudLobbyTests.cs), login_check.gd's my_card keys and shots_profile.gd's "the public
// card follows the picks". relay_unit.gd _topics' card and request writes (what the mock relay keeps: its may_retain)
// come with the two phones on the mock relay (STEP 2e). Godot's own values: CloudCardsGoldenTests.cs.
// The phones are LobbyPhone's (CloudLobbyTests.cs); the Godot tests' Cloud.new() (a Cloud with no key: my_id "") is
// Bare's. Their generate_rsa keys are Godot's test keys 1 to 3 here (RelayGolden.Key).
// Unity only: one player's card asked for by the whole ID (AskCard), over the relay in memory (MemRelay).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Net.Protocol.Tests.Relay;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.Social
{
    [Category("Golden")]
    public class CloudCardsTests
    {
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
            NetChat.ResetForTest();
            NetChat.Link = null;
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
        }

        static FakeClock NewClock() => new FakeClock { TicksUs = 1000L * 1000 * 1000 };

        /// Cloud.new() of the Godot tests: a Cloud with the game (a GameState of its own) and no key, so my_id is "".
        static Cloud Bare(FakeClock clock, out GameState game)
        {
            game = new GameState(new MemoryFileStore(), clock, null, new RecordingLog());
            return new Cloud(new FakeNetFactory(), clock, new MemoryFileStore(), game, new FakeServerLink(), new RecordingLog());
        }

        static string Pem(CryptoKey key) => key.SaveToString(true);

        static string IdOf(string pk) => GStr.Left(GStr.Sha256Text(pk), 32);

        static GDict Parse(string json) => GodotJson.ParseString(json) as GDict;

        /// run_tests.gd _card_listed: hands a card to a fresh directory (Cloud._check_card) and tells whether it was listed.
        static bool Listed(Cloud cl, GDict card, string id)
        {
            cl.Directory.Clear();
            cl.CheckCard(GStr.Utf8(GodotJson.Stringify(card)));
            return cl.Directory.Has(id);
        }

        static GDict Entry(Cloud cl, string id) => (GDict)cl.Directory[id];

        /// net_security_unit.gd _hear: `me` hears an announce and runs one frame of signature checks.
        static void Hear(LobbyPhone me, GDict hi)
        {
            me.C.OnLobby(hi);
            me.C.TickHellos();
        }

        /// A friend request or answer of `from` for `to` at time ts, signed with its key (waiting_msg at another time).
        static GDict Waiting(LobbyPhone from, string kind, string to, long ts, string name = "ASKER") =>
            new GDict
            {
                { "t", kind }, { "from", from.Id }, { "to", to }, { "name", name }, { "pk", from.C.PkPem }, { "ts", ts },
                { "sig", Cloud.SignWith(from.C.Key, Cloud.WaitingText(kind, from.Id, to, ts)) },
            };

        /// The relay's copies `p` deleted on `topic` (retained empty payloads).
        static int Deletes(LobbyPhone p, string topic)
        {
            int n = 0;
            foreach ((bool retained, byte[] payload) in p.Writes(topic))
                n += retained && payload.Length == 0 ? 1 : 0;
            return n;
        }

        /// The packets of MQTT type `first` (0x82 SUBSCRIBE, 0xA2 UNSUBSCRIBE) `p` sent so far, on the wire or queued.
        static int Packets(LobbyPhone p, byte first)
        {
            int n = 0;
            foreach (byte[] msg in p.Ws.Sent)
            {
                foreach (byte[] packet in Mqtt.Split(msg))
                    n += packet[0] == first ? 1 : 0;
            }
            foreach (byte[] packet in p.C.OutQ)
                n += packet[0] == first ? 1 : 0;
            return n;
        }

        static string N(long v) => v.ToString(CultureInfo.InvariantCulture);

        // ---------------------------------------------------------------- run_tests.gd _test_signed_cards

        /// tests/run_tests.gd _test_signed_cards: player cards and waiting friend requests are signed with the phone's
        /// own key: a good signature checks out, a changed name, time or key does not.
        [Test]
        public void SignedCards_RunTests()
        {
            CryptoKey key = RelayGolden.Key(1);
            CryptoKey other = RelayGolden.Key(2);
            string pk = Pem(key);
            string id = IdOf(pk);
            string text = Cloud.CardText(id, "SWIFTWOLF42", "default", 1793800000);
            string sig = Cloud.SignWith(key, text);
            Assert.That(Cloud.VerifySigned(pk, text, sig), Is.True, "a player card's signature checks out");
            Assert.That(Cloud.VerifySigned(pk, Cloud.CardText(id, "FAKENAME", "default", 1793800000), sig), Is.False,
                "a card with a changed name is rejected");
            Assert.That(Cloud.VerifySigned(pk, Cloud.CardText(id, "SWIFTWOLF42", "default", 1793800001), sig), Is.False,
                "a card with a changed time is rejected");
            Assert.That(Cloud.VerifySigned(Pem(other), text, sig), Is.False, "a card signed with another key is rejected");
            Assert.That(Cloud.VerifySigned("not a key", text, sig) || Cloud.VerifySigned(pk, text, "AAAA"), Is.False,
                "junk keys and signatures are rejected");
            string req = Cloud.WaitingText("frq", id, "0123456789abcdef0123456789abcdef", 1793800000);
            string rsig = Cloud.SignWith(key, req);
            Assert.That(Cloud.VerifySigned(pk, req, rsig)
                && !Cloud.VerifySigned(pk, Cloud.WaitingText("fra", id, "0123456789abcdef0123456789abcdef", 1793800000), rsig), Is.True,
                "a friend request's signature does not pass as an answer");
        }

        // ---------------------------------------------------------------- run_tests.gd _test_card_v2

        /// tests/run_tests.gd _test_card_v2: player card v2 (Cloud.card_json): the public part of the profile
        /// (Cloud.my_card: name, outfit, picture, banner, level, signature) signed as a whole ("sig2"), still listed by
        /// builds from before (its "sig" signs the v1 text). On arrival (Cloud._check_card) a changed field fails, a card
        /// from an older build (no "v") is still listed, and every field is checked.
        [Test]
        public void CardV2_RunTests()
        {
            FakeClock clock = NewClock();
            CryptoKey key = RelayGolden.Key(1);
            string pk = Pem(key);
            string id = IdOf(pk);
            long now = GV.Int(clock.UnixTime);
            var c = new GDict
            {
                { "name", "SWIFTWOLF42" }, { "bundle", "neon" }, { "avatar", "royal" }, { "banner", "hive" }, { "level", 12L },
                { "signature", "ONE MORE ROUND" },
            };
            GDict card = Parse(Cloud.CardJson(c, id, pk, now, key));
            List<string> keys = card.Keys();
            keys.Sort(StringComparer.Ordinal);
            Assert.That(keys, Is.EqualTo(new[] { "avatar", "banner", "bundle", "id", "level", "name", "pk", "sig", "sig2", "signature", "t", "ts", "v" }),
                "a v2 card carries the shown fields, the id, key, time and signatures, nothing else");
            Cloud cl = Bare(clock, out GameState game);
            List<string> mine = cl.MyCard().Keys();
            mine.Sort(StringComparer.Ordinal);
            Assert.That(mine, Is.EqualTo(new[] { "avatar", "banner", "bundle", "career", "level", "name", "signature" }),
                "my_card() is the whole public part of the profile");
            Assert.That(GV.Int(card["v"]) == 2 && Cloud.VerifySigned(pk, Cloud.Card2Text(id, "SWIFTWOLF42", "neon", "royal", "hive", 12,
                "ONE MORE ROUND", now), (string)card["sig2"]), Is.True, "sig2 signs every field of a v2 card");
            Assert.That(Cloud.VerifySigned(pk, Cloud.CardText(id, "SWIFTWOLF42", "neon", now), (string)card["sig"]), Is.True,
                "a v2 card's sig still signs the v1 text, so older builds keep listing the player");
            int changes = 0;
            cl.DirectoryChanged += () => changes++;
            cl.CheckCard(GStr.Utf8(GodotJson.Stringify(card)));
            GDict e = cl.Directory.Get(id) as GDict ?? new GDict();
            Assert.That(GV.Equal(e, new GDict
            {
                { "name", "SWIFTWOLF42" }, { "bundle", "neon" }, { "pk", pk }, { "ts", now }, { "v", 2L }, { "career", new GDict() },
                { "avatar", "royal" }, { "banner", "hive" }, { "level", 12L }, { "signature", "ONE MORE ROUND" },
            }), Is.True, "a v2 card is listed with every field (" + GV.Str(e) + ")");
            Assert.That(changes, Is.EqualTo(1), "ALL PLAYERS hears of it");
            // A changed field (any player can publish on the relay) fails the signature.
            var changed = new GDict
            {
                { "name", "FAKENAME" }, { "bundle", "royal" }, { "avatar", "shadow" }, { "banner", "scope" }, { "level", 99L },
                { "signature", "SEND ME GOLD" }, { "ts", now - 5 },
            };
            foreach (KeyValuePair<string, object> k in changed)
            {
                GDict t = card.Duplicate();
                t[k.Key] = k.Value;
                Assert.That(Listed(cl, t, id), Is.False, "a v2 card with a changed " + k.Key + " is rejected");
            }
            GDict swapped = card.Duplicate();
            swapped["sig2"] = card["sig"];
            GDict noSig2 = card.Duplicate();
            noSig2.Erase("sig2");
            GDict otherKey = card.Duplicate();
            otherKey["pk"] = Pem(RelayGolden.Key(2));
            Assert.That(Listed(cl, swapped, id) || Listed(cl, noSig2, id) || Listed(cl, otherKey, id), Is.False,
                "a v2 card needs its own sig2 from the key its id comes from");
            // A card from a build before v2 (no "v"): listed, the v2 fields at their defaults.
            var v1 = new GDict
            {
                { "t", "card" }, { "id", id }, { "name", "OLDTIMER" }, { "bundle", "desert" }, { "pk", pk }, { "ts", now },
                { "sig", Cloud.SignWith(key, Cloud.CardText(id, "OLDTIMER", "desert", now)) },
            };
            Assert.That(Listed(cl, v1, id) && GV.Equal(cl.Directory[id], new GDict
            {
                { "name", "OLDTIMER" }, { "bundle", "desert" }, { "pk", pk }, { "ts", now }, { "v", 1L }, { "avatar", "emblem" },
                { "banner", "default" }, { "level", 0L }, { "signature", "" }, { "career", new GDict() },
            }), Is.True, "a v1 card is still listed, with the default picture and banner");
            GDict v1Bad = v1.Duplicate();
            v1Bad["name"] = "FAKENAME";
            Assert.That(Listed(cl, v1Bad, id), Is.False, "a v1 card with a changed name is still rejected");
            // Stripped to v1, a v2 card shows only what its owner signed for v1, with the defaults.
            GDict stripped = card.Duplicate();
            foreach (string k in new[] { "v", "avatar", "banner", "level", "signature", "sig2" })
                stripped.Erase(k);
            Assert.That(Listed(cl, stripped, id) && (string)Entry(cl, id)["avatar"] == "emblem" && (string)Entry(cl, id)["signature"] == ""
                && (string)Entry(cl, id)["name"] == "SWIFTWOLF42", Is.True, "a v2 card stripped to v1 shows only its owner's v1 fields");
            GDict explicitV1 = card.Duplicate();
            explicitV1["v"] = 1L;
            Assert.That(Listed(cl, explicitV1, id), Is.False, "a card that says v 1 is not one (v1 cards carry no v)");
            // Field checks: properly signed values this build cannot show are mapped, malformed ones reject the whole card.
            var shown = new List<object[]>
            {
                new object[] { "avatar", "dragon", "emblem" }, new object[] { "banner", "nope", "default" },
                new object[] { "level", 5000L, Cloud.CARD_LEVEL_MAX }, new object[] { "signature", "gg, wp!", "GG WP" },
            };
            foreach (object[] s in shown)
            {
                GDict bad = c.Duplicate();
                bad[(string)s[0]] = s[1];
                GDict bc = Parse(Cloud.CardJson(bad, id, pk, now, key));
                Assert.That(Listed(cl, bc, id) && GV.Equal(Entry(cl, id)[(string)s[0]], s[2]), Is.True,
                    "a signed card's " + s[0] + " " + GV.Str(s[1]) + " shows as " + GV.Str(s[2]));
            }
            GDict drawn = c.Duplicate();
            drawn["avatar"] = "night_mask";
            drawn["banner"] = "champion";
            Assert.That(Listed(cl, Parse(Cloud.CardJson(drawn, id, pk, now, key)), id) && (string)Entry(cl, id)["avatar"] == "night_mask"
                && (string)Entry(cl, id)["banner"] == "champion", Is.True, "a signed card's drawn picture and new banner are kept");
            GDict zero = c.Duplicate();
            zero["level"] = 0L;
            Assert.That(Listed(cl, Parse(Cloud.CardJson(zero, id, pk, now, key)), id) && GV.Int(Entry(cl, id)["level"]) == 1, Is.True,
                "a level under 1 shows as 1");
            // [field, value, signed]: a signed value can only be stopped by the field check; the others cannot even be
            // signed as they are and go into the JSON after signing.
            var rejected = new List<object[]>
            {
                new object[] { "a negative level", "level", -1L, true }, new object[] { "a level that is not whole", "level", 2.5, false },
                new object[] { "a level as text", "level", "12", false }, new object[] { "an avatar that is not text", "avatar", 42L, false },
                new object[] { "a banner that is not text", "banner", new List<object> { "hive" }, false },
                new object[] { "no signature", "signature", null, false },
                new object[] { "a signature over the field limit", "signature", new string('X', (int)Cloud.CARD_FIELD_MAX + 1), true },
                new object[] { "a | in the signature", "signature", "GG|WP", true }, new object[] { "a | in the banner", "banner", "hive|x", true },
                new object[] { "a | in the name", "name", "SWIFT|WOLF", true },
            };
            foreach (object[] r in rejected)
            {
                GDict bad = c.Duplicate();
                if ((bool)r[3])
                    bad[(string)r[1]] = r[2];
                GDict bc = Parse(Cloud.CardJson(bad, id, pk, now, key));
                if (!(bool)r[3])
                {
                    if (r[2] == null)
                        bc.Erase((string)r[1]);
                    else
                        bc[(string)r[1]] = r[2];
                }
                Assert.That(Listed(cl, bc, id), Is.False, "a card with " + r[0] + " is rejected");
            }
            GDict big = card.Duplicate();
            big["padding"] = new string('X', (int)Cloud.MAX_MESSAGE);
            Assert.That(Listed(cl, big, id), Is.False, "a card over " + N(Cloud.MAX_MESSAGE) + " bytes is rejected");
            // What the card shows in one string (card_key): a change of any field publishes it again.
            GDict saved = game.Profile.Duplicate(true);
            string k0 = Cloud.CardKey(cl.MyCard());
            int changedKeys = 0;
            foreach (object[] change in new[]
                     {
                         new object[] { "name", "NEWNAME" }, new object[] { "bundle", "royal" }, new object[] { "avatar", "shadow" },
                         new object[] { "banner", "scope" }, new object[] { "signature", "HELLO" }, new object[] { "xp", 5000L },
                     })
            {
                game.Profile = saved.Duplicate(true);
                game.Profile[(string)change[0]] = change[1];
                if (Cloud.CardKey(cl.MyCard()) != k0)
                    changedKeys++;
            }
            Assert.That(changedKeys, Is.EqualTo(6), "a new name, outfit, picture, banner, signature or level changes the card");
        }

        // ---------------------------------------------------------------- net_feature_check.gd _card_v3

        /// tests/net_feature_check.gd _card_v3 (but its last check, LobbyNet.career_values: the lobby's screens, STEP 4):
        /// card v3 carries the career summary, signed as "sig3" with every v2 field; a changed or malformed career is
        /// rejected; SHOW MY CAREER off publishes none.
        [Test]
        public void CardV3_NetFeatureCheck()
        {
            FakeClock clock = NewClock();
            CryptoKey key = RelayGolden.Key(1);
            string pk = Pem(key);
            string id = IdOf(pk);
            long now = GV.Int(clock.UnixTime);
            var career = new GDict { { "matches", 40L }, { "wins", 25L }, { "kills", 120L }, { "kd", 315L }, { "hs", 27L } };
            var c = new GDict
            {
                { "name", "SWIFTWOLF42" }, { "bundle", "neon" }, { "avatar", "royal" }, { "banner", "hive" }, { "level", 12L },
                { "signature", "GG" }, { "career", career },
            };
            GDict card = Parse(Cloud.CardJson(c, id, pk, now, key));
            Assert.That(GV.Int(card["v"]) == 3 && card.Has("sig3") && Cloud.VerifySigned(pk, Cloud.Card3Text(id, "SWIFTWOLF42", "neon", "royal",
                "hive", 12, "GG", "40,25,120,315,27", now), (string)card["sig3"]), Is.True, "card v3: sig3 signs every field and the career summary");
            Assert.That(Cloud.VerifySigned(pk, Cloud.Card2Text(id, "SWIFTWOLF42", "neon", "royal", "hive", 12, "GG", now), (string)card["sig2"])
                && Cloud.VerifySigned(pk, Cloud.CardText(id, "SWIFTWOLF42", "neon", now), (string)card["sig"]), Is.True,
                "a v3 card still carries the v2 and v1 signatures: older builds keep listing it");
            Cloud cl = Bare(clock, out GameState game);
            cl.CheckCard(GStr.Utf8(GodotJson.Stringify(card)));
            Assert.That(cl.Directory.Has(id) && GV.Int(Entry(cl, id)["v"]) == 3 && GV.Equal(Entry(cl, id)["career"], career), Is.True,
                "a v3 card is listed with its career");
            foreach (string k in career.Keys())
            {
                GDict bad = card.Duplicate(true);
                ((GDict)bad["career"])[k] = GV.Int(career[k]) + 1;
                Assert.That(Listed(cl, bad, id), Is.False, "a v3 card with a changed career " + k + " is rejected");
            }
            GDict hidden = c.Duplicate();
            hidden["career"] = new GDict();
            cl.Directory.Clear();
            cl.CheckCard(GStr.Utf8(Cloud.CardJson(hidden, id, pk, now, key)));
            Assert.That(cl.Directory.Has(id) && ((GDict)Entry(cl, id)["career"]).IsEmpty(), Is.True, "a hidden career ({}) is listed as hidden");
            var badCareers = new List<object>
            {
                new GDict { { "matches", 1L }, { "wins", 2L }, { "kills", 0L }, { "kd", -1L }, { "hs", -1L } },
                new GDict { { "matches", 1L }, { "wins", 0L }, { "kills", 0L }, { "kd", 0L } },
                new GDict { { "matches", "1" }, { "wins", 0L }, { "kills", 0L }, { "kd", 0L }, { "hs", 0L } },
                new GDict { { "matches", 1L }, { "wins", 0L }, { "kills", 0L }, { "kd", 0L }, { "hs", 101L } },
                new List<object> { 1L, 2L }, null,
            };
            foreach (object badCareer in badCareers)
            {
                GDict signed = Parse(Cloud.CardJson(c, id, pk, now, key));
                signed["career"] = badCareer;
                Assert.That(Listed(cl, signed, id), Is.False, "a malformed career is rejected (" + GV.Str(badCareer) + ")");
            }
            Assert.That(GV.Equal(Cloud.CareerSummary(new GDict { { "matches", 10L }, { "wins", 4L }, { "kills", 10L }, { "deaths", 4L },
                { "headshots", 3L }, { "hits", 12L } }), new GDict { { "matches", 10L }, { "wins", 4L }, { "kills", 10L }, { "kd", 250L }, { "hs", 25L } }),
                Is.True, "the summary: K/D x 100 and headshots per hit in %");
            Assert.That(GV.Int(Cloud.CareerSummary(new GDict { { "kills", 3L } })["kd"]) == 300 && GV.Int(Cloud.CareerSummary(new GDict())["kd"]) == -1
                && GV.Int(Cloud.CareerSummary(new GDict())["hs"]) == -1, Is.True, "before the first death K/D is the kills; with no data it is unknown (-1)");
            game.Settings["show_career"] = false;
            GDict off = cl.MyCard();
            game.Settings["show_career"] = true;
            GDict on = cl.MyCard();
            Assert.That(((GDict)off["career"]).IsEmpty() && ((GDict)on["career"]).Count == 5 && Cloud.CardKey(off) != Cloud.CardKey(on), Is.True,
                "SHOW MY CAREER off publishes no career; turning it on changes the card");
        }

        // ---------------------------------------------------------------- net_security_unit.gd _friend_inbox

        /// tests/net_security_unit.gd _friend_inbox (S-13): friend requests and answers in the inbox were not signed: an
        /// "fra" from anyone turned a request this phone had sent into a friendship, and an "frq" listed a request under
        /// any id and name (a text that is no key at all). [C#: each phone has a GameState of its own, where the Godot
        /// test's two phones share the one Game.]
        [Test]
        public void FriendInbox_NetSecurityUnit()
        {
            FakeClock clock = NewClock();
            var me = new LobbyPhone(clock, 1, lobby: false);
            var star = new LobbyPhone(clock, 2, lobby: false);
            // 1. This phone asked `star`; someone else says "yes" in its name.
            Hear(me, star.C.HelloMsg());
            Assert.That(me.C.RequestFriend(star.Id), Is.True, "a friend request goes out");
            List<GDict> sent = me.Published(Cloud.ROOT + "/u/" + star.Id);
            Assert.That(sent.Count == 1 && sent[0].Has("sig") && GV.Str(sent[0].Get("to", "")) == star.Id
                && Cloud.VerifySigned(me.C.PkPem, Cloud.WaitingText("frq", me.Id, star.Id, GV.Int(sent[0]["ts"])), (string)sent[0]["sig"]), Is.True,
                "the request in the inbox is the signed one");
            me.C.InboxBudget = 8.0;
            me.C.OnInbox(new GDict { { "t", "fra" }, { "from", star.Id }, { "name", "STAR" } });
            Assert.That(me.Game.IsFriend(star.Id), Is.False, "an unsigned \"yes\" makes nobody a friend");
            long now = GV.Int(clock.UnixTime);
            me.C.OnInbox(new GDict
            {
                { "t", "fra" }, { "from", star.Id }, { "to", me.Id }, { "name", "STAR" }, { "pk", star.C.PkPem }, { "ts", now },
                { "sig", me.C.Sign(Cloud.WaitingText("fra", star.Id, me.Id, now)) },
            });
            Assert.That(me.Game.IsFriend(star.Id), Is.False, "nor one signed by another key");
            // 2. A request under a made-up id.
            string[] ghost = NetSecurityUnitTests.Fake("ghostfriend");
            me.C.OnInbox(new GDict { { "t", "frq" }, { "from", ghost[0] }, { "pk", ghost[1] }, { "name", "ADMIN" } });
            Assert.That(me.C.FriendRequests.IsEmpty(), Is.True, "a request whose key is no key is not listed");
            // 3. The real thing: star's request to this phone, and its answer to this phone's request.
            star.C.InboxBudget = 8.0;
            foreach (GDict d in sent)
                star.C.OnInbox(d);
            Assert.That(star.C.FriendRequests.Has(me.Id), Is.True, "the signed request is listed on the other phone");
            Hear(star, me.C.HelloMsg());
            star.C.AnswerFriend(me.Id, true);
            List<GDict> yes = star.Published(Cloud.ROOT + "/u/" + me.Id);
            Assert.That(yes.Count == 1 && GV.Str(yes[0]["t"]) == "fra" && yes[0].Has("sig"), Is.True, "the answer in the inbox is signed too");
            me.C.InboxBudget = 8.0;
            foreach (GDict d in yes)
                me.C.OnInbox(d);
            Assert.That(me.Game.IsFriend(star.Id), Is.True, "the signed \"yes\" makes them friends");
            Assert.That(me.C.FriendAsked(star.Id), Is.False, "... and the request is answered");
        }

        // ---------------------------------------------------------------- net_feature_check.gd _reach

        /// tests/net_feature_check.gd _reach, its friend-request half: friend requests, straight and waiting on the
        /// relay, are ignored while FRIEND REQUESTS is off (the settings' checks on load: the data lane's; the
        /// challenges' half: Cloud.Lobby.cs and STEP 2d's).
        [Test]
        public void Reach_NetFeatureCheck()
        {
            FakeClock clock = NewClock();
            var me = new LobbyPhone(clock, 1, lobby: false);
            var friend = new LobbyPhone(clock, 2, lobby: false);
            var newbie = new LobbyPhone(clock, 3, lobby: false);
            int changed = 0;
            me.C.FriendsChanged += () => changed++;
            string pk = "A NEW PLAYER'S KEY";
            string asker = IdOf(pk);
            me.Game.Settings["friend_requests"] = false;
            Assert.That(me.C.RequestsAllowed(), Is.False);
            me.C.InboxBudget = 8.0;
            me.Forget();
            me.C.OnInbox(new GDict { { "t", "frq" }, { "from", asker }, { "name", "NEWBIE" }, { "pk", pk } });
            Assert.That(me.C.FriendRequests.IsEmpty() && changed == 0 && me.PublishCount() == 0, Is.True,
                "with FRIEND REQUESTS off a request is ignored, unanswered");
            long now = GV.Int(clock.UnixTime);
            GDict waiting = Waiting(friend, "frq", me.Id, now, "WAITER");
            me.C.OnWaiting(true, friend.Id, waiting);
            Assert.That(me.C.FriendRequests.IsEmpty() && changed == 0 && me.PublishCount() == 1
                && Deletes(me, Cloud.ROOT + "/fr/" + me.Id + "/" + friend.Id) == 1, Is.True, "and one waiting on the relay is deleted there unread");
            me.Game.Settings["friend_requests"] = true;
            me.C.TurnAway(true);
            Assert.That(me.C.RequestsAllowed(), Is.False, "DELETE MY DATA waits for the relay: turned away, whatever the setting says");
            me.C.TurnAway(false);
            Assert.That(me.C.RequestsAllowed(), Is.True);
            me.C.InboxBudget = 8.0;
            // (a straight request is the signed message too: an unsigned one, as `asker`'s, is nobody's)
            me.C.OnInbox(new GDict { { "t", "frq" }, { "from", asker }, { "name", "NEWBIE" }, { "pk", pk } });
            Assert.That(!me.C.FriendRequests.Has(asker) && changed == 0, Is.True, "a straight request without a signature is not listed");
            me.C.OnInbox(Waiting(newbie, "frq", me.Id, now, "NEWBIE"));
            me.C.OnWaiting(true, friend.Id, waiting);
            Assert.That(me.C.FriendRequests.Has(newbie.Id) && me.C.FriendRequests.Has(friend.Id) && changed == 2, Is.True,
                "with it on both are listed");
        }

        // ---------------------------------------------------------------- my_card (login_check.gd, shots_profile.gd)

        /// my_card: what login_check.gd checks against the Privacy Notice (its 3 card checks: what the card texts sign, the
        /// keys, career_summary's CAREER_KEYS) and shots_profile.gd's "the public card follows the picks"; read from
        /// GameState.ProfileToShare() (THE RULE, Tools/ported_from/data.txt): a profile that did not verify shows a new
        /// install's card with the player's name, level 1, whatever it holds. (That CardChanged reads that card in every
        /// frame without allocating: the next test, which the goldens app leaves out.)
        [Test]
        public void MyCardIsThePublicPartOfTheProfileItMayShare()
        {
            FakeClock clock = NewClock();
            var files = new MemoryFileStore();
            var log = new RecordingLog();
            var game = new GameState(files, clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            var cl = new Cloud(new FakeNetFactory(), clock, files, game, new FakeServerLink(), log);
            Assert.That(new[] { nameof(Cloud.CardText), nameof(Cloud.Card2Text), nameof(Cloud.Card3Text) }.Select(m => typeof(Cloud).GetMethod(m).GetParameters().Length),
                Is.EqualTo(new[] { 4, 8, 9 }), "the player card carries the ID, name, outfit, name card, level, career and time the Privacy Notice lists");
            List<string> shown = cl.MyCard().Keys();
            shown.Sort(StringComparer.Ordinal);
            Assert.That(shown, Is.EqualTo(new[] { "avatar", "banner", "bundle", "career", "level", "name", "signature" }),
                "the player card shows what the notice lists");
            Assert.That(Cloud.CAREER_KEYS, Is.EqualTo(new[] { "matches", "wins", "kills", "kd", "hs" }), "the career summary is what the notice lists");
            game.Profile["banner"] = "hive";
            game.Profile["avatar"] = "royal";
            game.Profile["xp"] = 5600L;
            game.Profile["kills"] = 3L;
            GDict card = cl.MyCard();
            Assert.That((string)card["banner"] == "hive" && (string)card["avatar"] == "royal", Is.True, "the public card follows the picks");
            Assert.That(GodotJson.Stringify(card, "", false), Is.EqualTo("{\"name\":\"ROOKIE\",\"bundle\":\"default\",\"avatar\":\"royal\",\"banner\":\"hive\","
                + "\"level\":12,\"signature\":\"\",\"career\":{\"matches\":0,\"wins\":0,\"kills\":3,\"kd\":300,\"hs\":-1}}"), "my_card in Godot's order");
            game.Profile["xp"] = 10000000L;
            Assert.That(GV.Int(cl.MyCard()["level"]), Is.EqualTo(Cloud.CARD_LEVEL_MAX), "the level is shown as 1..CARD_LEVEL_MAX");
            // A profile.json whose signature fails (an edited file): the player still sees it; nobody else does.
            LoadAnEditedProfile(files, game);
            Assert.That(game.Level(), Is.GreaterThan(1), "(the player sees what the file holds)");
            Assert.That(GodotJson.Stringify(cl.MyCard(), "", false), Is.EqualTo("{\"name\":\"OLD TIMER\",\"bundle\":\"default\",\"avatar\":\"emblem\","
                + "\"banner\":\"default\",\"level\":1,\"signature\":\"\",\"career\":{\"matches\":0,\"wins\":0,\"kills\":0,\"kd\":-1,\"hs\":-1}}"),
                "what did not verify never leaves the phone: a new install's card with the player's name");
            Assert.That(GV.Str(cl.WaitingMsg("frq", "0123456789abcdef0123456789abcdef").Get("name")), Is.EqualTo("OLD TIMER"),
                "a friend request carries the name only");
            game.Profile["name"] = " old timer ";          // (the profile holds it now: what may leave the phone is cleaned)
            Assert.That(GV.Str(cl.WaitingMsg("fra", "0123456789abcdef0123456789abcdef").Get("name")), Is.EqualTo("OLD TIMER"),
                "... ProfileToShare()'s name, never the profile's own");
            game.Profile["name"] = "OLD TIMER";
            // [C#] CardChanged (every frame) reads that card too.
            foreach (bool show in new[] { true, false })
            {
                game.Settings["show_career"] = show;
                string key = Cloud.CardKey(cl.MyCard());
                foreach (string sig in new[] { key, "", key + "x", key.Replace("OLD TIMER", "OLD TIMES"), key.Replace("|1|", "|2|"),
                             key.Replace("|emblem|", "|royal|"), show ? key.Replace(",-1,-1", ",-1,0") : key.Replace("|-", "|0,0,0,-1,-1") })
                {
                    cl.CardSig = sig;
                    Assert.That(cl.CardChanged(), Is.EqualTo(sig != key), "CardChanged of an unverified profile, _card_sig \"" + sig + "\"");
                }
            }
        }

        static void LoadAnEditedProfile(MemoryFileStore files, GameState game)
        {
            files.Files[GameState.PROFILE_PATH] = GStr.Utf8("{\"name\": \"OLD TIMER\", \"xp\": 999999, \"banner\": \"hive\", \"kills\": 50, "
                + "\"signature\": \"EDITED\", \"profile_version\": 3, \"_sig\": \"0000\"}");
            game.LoadAll();
            Assert.That(game.ProfileVerified, Is.False, "(the edited file did not verify)");
        }

        /// [C#] CardChanged (every frame) allocates nothing for the card of a profile that did not verify either.
        [Test, Category("NotOnThePhone")]   // (IL2CPP counts no thread's allocations)
        public void TheCardOfAProfileThatDidNotVerifyIsReadEveryFrameWithoutAllocating()
        {
            FakeClock clock = NewClock();
            var files = new MemoryFileStore();
            var log = new RecordingLog();
            var game = new GameState(files, clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            var cl = new Cloud(new FakeNetFactory(), clock, files, game, new FakeServerLink(), log);
            LoadAnEditedProfile(files, game);
            foreach (bool show in new[] { true, false })
            {
                game.Settings["show_career"] = show;
                cl.CardSig = Cloud.CardKey(cl.MyCard());
                bool any = false;
                NothingAllocated(() => any |= cl.CardChanged(), "frames' CardChanged() of an unverified profile");
                Assert.That(any, Is.False, "(the card did not change)");
            }
        }

        // ---------------------------------------------------------------- not in the Godot tests

        /// start_directory / stop_directory: the cards are listened to (ROOT/p/+) while anyone wants them, so one
        /// closing does not cut off the other; offline nothing is sent (the CONNACK listens again: Cloud.Mqtt).
        [Test]
        public void TheCardsAreListenedToWhileAnyoneWantsThem()
        {
            FakeClock clock = NewClock();
            var p = new LobbyPhone(clock, 1, lobby: false);
            p.C.StartDirectory();
            Assert.That(p.C.DirWants.Has("window") && Packets(p, 0x82) == 1 && p.C.Subs.Has(Cloud.ROOT + "/p/+"), Is.True,
                "the ONLINE window (the default) listens to the cards");
            p.C.StartDirectory("profile");
            p.C.StartDirectory("window");
            Assert.That(Packets(p, 0x82), Is.EqualTo(1), "a second one wanting them asks the relay nothing more");
            p.C.DirQueue.Add(new byte[] { 1 });
            p.C.StopDirectory("nobody");
            p.C.StopDirectory("window");
            Assert.That(Packets(p, 0xA2) == 0 && p.C.DirQueue.Count == 1 && p.C.Subs.Has(Cloud.ROOT + "/p/+"), Is.True,
                "one closing does not cut off the other");
            p.C.StopDirectory("profile");
            Assert.That(Packets(p, 0xA2) == 1 && p.C.DirQueue.Count == 0 && p.C.DirWants.IsEmpty() && !p.C.Subs.Has(Cloud.ROOT + "/p/+"), Is.True,
                "the last one: the cards are not listened to any more, the queue forgotten");
            p.C.StopDirectory("profile");
            Assert.That(Packets(p, 0xA2), Is.EqualTo(1), "(nobody wants them: nothing)");
            p.C.Connected = false;
            p.Forget();
            p.C.StartDirectory("profile");
            Assert.That(p.C.DirWants.Has("profile") && Packets(p, 0x82) == 0, Is.True, "offline it is only noted");
        }

        /// _on_card: an empty card deletes the player from ALL PLAYERS (a card the relay forgot); a card waits for its
        /// signature check while anyone wants the cards, MAX_DIRECTORY * 2 at most.
        [Test]
        public void ACardWaitsForItsCheckOnlyWhileWantedAndAnEmptyOneDeletes()
        {
            FakeClock clock = NewClock();
            var p = new LobbyPhone(clock, 1, lobby: false);
            int changes = 0;
            p.C.DirectoryChanged += () => changes++;
            string x = IdOf("player-x");
            p.C.OnCard(Cloud.ROOT + "/p/" + x, new byte[] { 1, 2 });
            Assert.That(p.C.DirQueue, Is.Empty, "nobody wants the cards: none is kept");
            p.C.StartDirectory();
            p.C.OnCard(Cloud.ROOT + "/p/" + x, new byte[] { 1, 2 });
            Assert.That(p.C.DirQueue.Count, Is.EqualTo(1), "a card waits for its check");
            while (p.C.DirQueue.Count < Cloud.MAX_DIRECTORY * 2)
                p.C.DirQueue.Add(new byte[] { 3 });
            p.C.OnCard(Cloud.ROOT + "/p/" + x, new byte[] { 1, 2 });
            Assert.That(p.C.DirQueue.Count, Is.EqualTo(Cloud.MAX_DIRECTORY * 2), "at most MAX_DIRECTORY * 2 wait");
            p.C.OnCard(Cloud.ROOT + "/p/" + x, Array.Empty<byte>());
            Assert.That(changes, Is.EqualTo(0), "an empty card of a player not listed: nothing");
            p.C.Directory[x] = new GDict { { "name", "X" }, { "ts", 1L } };
            p.C.OnCard(Cloud.ROOT + "/p/" + x, Array.Empty<byte>());
            Assert.That(!p.C.Directory.Has(x) && changes == 1, Is.True, "an empty card deletes the player from ALL PLAYERS");
        }

        /// _check_card: only a newer card replaces one listed; never this phone's own; at most MAX_DIRECTORY players
        /// (the oldest card goes); a friend's card gives the friend their new name (saved).
        [Test]
        public void TheDirectoryKeepsTheNewestCardsAndAFriendsNewName()
        {
            FakeClock clock = NewClock();
            NetChat.Link = new TestSocialLink { Autotest = "unit" };      // (chat.json is not written)
            NetChat.ResetForTest();
            var me = new LobbyPhone(clock, 1, lobby: false, saves: true);
            CryptoKey key = RelayGolden.Key(2);
            string pk = Pem(key);
            string id = IdOf(pk);
            long now = GV.Int(clock.UnixTime);
            var c = new GDict
            {
                { "name", "SWIFTWOLF42" }, { "bundle", "neon" }, { "avatar", "royal" }, { "banner", "hive" }, { "level", 12L },
                { "signature", "GG" }, { "career", new GDict() },
            };
            int changes = 0;
            me.C.DirectoryChanged += () => changes++;
            me.C.CheckCard(GStr.Utf8(Cloud.CardJson(c, id, pk, now, key)));
            Assert.That(GV.Int(Entry(me.C, id)["ts"]) == now && changes == 1, Is.True, "a card is listed");
            GDict older = c.Duplicate();
            older["name"] = "OLDER";
            me.C.CheckCard(GStr.Utf8(Cloud.CardJson(older, id, pk, now - 1, key)));
            me.C.CheckCard(GStr.Utf8(Cloud.CardJson(older, id, pk, now, key)));
            Assert.That((string)Entry(me.C, id)["name"] == "SWIFTWOLF42" && changes == 1, Is.True, "an older card, or one as old, changes nothing");
            me.C.CheckCard(GStr.Utf8(Cloud.CardJson(older, id, pk, now + 1, key)));
            Assert.That((string)Entry(me.C, id)["name"] == "OLDER" && changes == 2, Is.True, "a newer one replaces it");
            me.C.CheckCard(GStr.Utf8(Cloud.CardJson(c, me.Id, me.C.PkPem, now + 5, me.C.Key)));
            Assert.That(me.C.Directory.Has(me.Id), Is.False, "never this phone's own card");
            Assert.That(NetChat.CachedKey(id), Is.EqualTo(""), "a stranger's key is not kept");
            // A friend's card: the friend's new name, saved.
            me.Game.AddFriend(id, "OLDNAME");
            GDict renamed = c.Duplicate();
            renamed["name"] = "josé wolf";
            me.C.CheckCard(GStr.Utf8(Cloud.CardJson(renamed, id, pk, now + 2, key)));
            Assert.That(GV.Str(((GDict)((GDict)me.Game.Profile["friends"])[id])["name"]), Is.EqualTo("JOSE WOLF"), "a friend's new name");
            me.C.Directory.Erase(id);
            Assert.That(me.C.FriendKey(id), Is.EqualTo(pk), "a friend's key is kept: their chat needs no card any more");
            var saved = (GDict)GodotJson.ParseString(GStr.FromUtf8(me.Files.Files[GameState.PROFILE_PATH]));
            Assert.That(GV.Str(((GDict)((GDict)saved["friends"])[id])["name"]), Is.EqualTo("JOSE WOLF"), "... saved");
            GDict nameless = c.Duplicate();
            nameless["name"] = "😀";
            me.C.CheckCard(GStr.Utf8(Cloud.CardJson(nameless, id, pk, now + 3, key)));
            Assert.That((string)Entry(me.C, id)["name"] == "PLAYER"
                && GV.Str(((GDict)((GDict)me.Game.Profile["friends"])[id])["name"]) == "JOSE WOLF", Is.True,
                "a name that cleans to nothing: listed as PLAYER, the friend's name kept");
            // MAX_DIRECTORY players at most: the oldest card goes (the first of the oldest, in the list's order).
            me.C.Directory.Clear();
            for (long i = 0; i < Cloud.MAX_DIRECTORY; i++)
                me.C.Directory[IdOf("listed-" + N(i))] = new GDict { { "name", "P" }, { "ts", i < 2 ? now - 1000 : now - 999 + i } };
            me.C.CheckCard(GStr.Utf8(Cloud.CardJson(c, id, pk, now + 4, key)));
            Assert.That(me.C.Directory.Count == Cloud.MAX_DIRECTORY && me.C.Directory.Has(id) && !me.C.Directory.Has(IdOf("listed-0"))
                && me.C.Directory.Has(IdOf("listed-1")), Is.True, "a full list drops its oldest card");
        }

        // ---------------------------------------------------------------- [Unity only] one player's card, by the whole ID

        /// Whose cards `p` asked the relay for (its SUBSCRIBEs to ROOT/p/...), from its WebSocket message `from` on.
        static List<string> CardAsks(MemRelay.Phone p, int from)
        {
            string start = Cloud.ROOT + "/p/";
            var asked = new List<string>();
            for (int i = from; i < p.Ws.Sent.Count; i++)
            {
                foreach (byte[] packet in Mqtt.Split(p.Ws.Sent[i]))
                {
                    string s = Encoding.ASCII.GetString(packet);
                    int at = packet[0] == 0x82 ? s.IndexOf(start, StringComparison.Ordinal) : -1;
                    if (at >= 0)
                        asked.Add(s.Substring(at + start.Length).TrimEnd('\0'));
                }
            }
            return asked;
        }

        /// A player this phone does not see (offline, their card not among those it has) is found by the whole ID: the relay is
        /// asked for that one card, nobody else's, and no longer than it takes; they can be asked to be a friend at once.
        [Test]
        public void APlayerIsFoundByTheWholeIdWithoutBeingSeen()
        {
            var r = new MemRelay();
            MemRelay.Phone a = r.Add("A", 1, "ALPHA"), b = r.Add("B", 2, "BRAVO"), c = r.Add("C", 3, "CHARLIE");
            r.Online();
            b.Stopped = c.Stopped = true;
            r.Run(Cloud.PEER_TIMEOUT_MS / 1000.0 + 1.0, 0.1);
            Assert.That(a.C.Peers.IsEmpty() && a.C.Directory.IsEmpty() && !a.C.RequestFriend(b.Id), Is.True, "ALPHA sees nobody");
            int told = 0, heard = a.Heard.Count, sent = a.Ws.Sent.Count;
            a.C.DirectoryChanged += () => told++;
            a.C.AskCard(b.Id);
            Assert.That(a.C.CardAsked(b.Id), Is.EqualTo("asking"));
            Assert.That(a.C.CardAsked(c.Id), Is.EqualTo(""), "nobody else");
            r.Run(0.1);
            Assert.That(a.C.CardAsked(b.Id), Is.EqualTo("here"));
            Assert.That(GV.Str(Entry(a.C, b.Id)["name"]), Is.EqualTo("BRAVO"));
            Assert.That(told, Is.GreaterThan(0), "the page is told");
            Assert.That(a.Heard.GetRange(heard, a.Heard.Count - heard).FindAll(h => h.topic.StartsWith(Cloud.ROOT + "/p/", StringComparison.Ordinal))
                .ConvertAll(h => h.topic), Is.EqualTo(new[] { Cloud.ROOT + "/p/" + b.Id }), "one card came, his");
            Assert.That(a.Filters.Exists(f => f.StartsWith(Cloud.ROOT + "/p/", StringComparison.Ordinal)), Is.False, "and is not listened to any longer");
            a.C.AskCard(b.Id);
            r.Run(0.1);
            Assert.That(CardAsks(a, sent), Is.EqualTo(new[] { b.Id }), "(he is here: nothing more to ask)");
            Assert.That(a.C.RequestFriend(b.Id), Is.True, "ADD FRIEND");
            a.C.AskCard("");
            Assert.That(a.C.CardAsked(b.Id), Is.EqualTo(""));
        }

        /// Nobody has the ID: the relay is asked twice, then the answer is "none" (within a few seconds); asked again later, the
        /// player who came meanwhile is found. Their own ID and what is no ID ask for nothing.
        [Test]
        public void AnIdNobodyHasGetsItsAnswer()
        {
            var r = new MemRelay();
            MemRelay.Phone a = r.Add("A", 1, "ALPHA");
            r.Online();
            int sent = a.Ws.Sent.Count, told = 0;
            a.C.DirectoryChanged += () => told++;
            foreach (string none in new[] { a.Id, "", "abc", GStr.ToUpper(IdOf("somebody")), null })
            {
                a.C.AskCard(none);
                Assert.That(a.C.CardAsked(none), Is.EqualTo(""), none);
            }
            MemRelay.Phone b = r.Add("B", 2, "BRAVO");             // (not started yet)
            b.Stopped = true;
            a.C.AskCard(b.Id);
            r.Run(0.5);
            Assert.That((a.C.CardAsked(b.Id), told), Is.EqualTo(("asking", 0)));
            r.Run(3.0);
            Assert.That((a.C.CardAsked(b.Id), told), Is.EqualTo(("none", 1)), "and the page is told");
            Assert.That(CardAsks(a, sent), Is.EqualTo(new[] { b.Id, b.Id }));
            Assert.That(a.Filters.Exists(f => f.StartsWith(Cloud.ROOT + "/p/", StringComparison.Ordinal)), Is.False);
            b.Stopped = false;
            r.Online();                                            // (BRAVO opens the game for the first time)
            a.C.AskCard(b.Id);
            r.Run(0.1);
            Assert.That(a.C.CardAsked(b.Id), Is.EqualTo("here"), "SEARCH once more");
        }

        /// The link is lost with the ask on its way: it goes out again on the next one. A player found stays in a full directory
        /// for as long as they are the one asked for.
        [Test]
        public void TheAskOutlivesItsLinkAndTheOneFoundStays()
        {
            var r = new MemRelay();
            MemRelay.Phone a = r.Add("A", 1, "ALPHA"), b = r.Add("B", 2, "BRAVO");
            r.Online();
            b.Stopped = true;
            r.Cut(a);
            r.Frame();
            a.C.AskCard(b.Id);
            Assert.That(a.C.Status != "online" && a.C.CardAsked(b.Id) == "asking", Is.True);
            r.Until(() =>
            {
                if (a.Ws.State == WsState.Connecting)
                    a.Ws.State = WsState.Open;
                return a.C.CardAsked(b.Id) != "asking";
            }, 0.05, 2000);
            Assert.That(a.C.CardAsked(b.Id), Is.EqualTo("here"));
            long now = GV.Int(r.Clock.UnixTime);
            CryptoKey key = RelayGolden.Key(3);
            string pk = Pem(key);
            GDict card = b.C.MyCard();
            for (long i = 0; a.C.Directory.Count < Cloud.MAX_DIRECTORY; i++)
                a.C.Directory[IdOf("listed-" + N(i))] = new GDict { { "name", "P" }, { "ts", now + 10 + i } };
            a.C.CheckCard(GStr.Utf8(Cloud.CardJson(card, IdOf(pk), pk, now + 9, key)));
            Assert.That(a.C.Directory.Count == Cloud.MAX_DIRECTORY && a.C.Directory.Has(b.Id) && !a.C.Directory.Has(IdOf(pk)), Is.True,
                "his is the oldest card, and the next oldest goes");
            a.C.AskCard("");
            a.C.CheckCard(GStr.Utf8(Cloud.CardJson(card, IdOf(pk), pk, now + 9, key)));
            Assert.That(a.C.Directory.Has(b.Id), Is.False, "nobody searches for him now: the oldest goes, as ever");
        }

        /// _publish_card: online, with the key, the card (card_json of my_card) is left on the relay (retained, ROOT/p/<id>),
        /// each one at least a second later than the last (others keep the newest); _card_sig is what it shows
        /// (card_key) and the next one is due CARD_REFRESH_S later.
        [Test]
        public void ThePhonesOwnCardIsLeftOnTheRelay()
        {
            FakeClock clock = NewClock();
            var p = new LobbyPhone(clock, 1, lobby: false);
            p.Game.Profile["name"] = "SWIFTWOLF42";
            p.C.CardT = -0.5;
            p.C.Connected = false;
            p.C.PublishCard();
            Assert.That(p.C.CardT == Cloud.CARD_REFRESH_S && p.PublishCount() == 0 && p.C.CardSig == "" && p.C.CardTs == 0, Is.True,
                "offline: nothing goes out, the next try is CARD_REFRESH_S later (the CONNACK makes it at once)");
            p.C.Connected = true;
            clock.UnixTime = 1765000000.75;
            p.C.PublishCard();
            List<(bool retained, byte[] payload)> cards = p.Writes(Cloud.ROOT + "/p/" + p.Id);
            Assert.That(cards.Count == 1 && cards[0].retained, Is.True, "the card is left on the relay (retained)");
            GDict card = Parse(GStr.FromUtf8(cards[0].payload));
            Assert.That(p.C.CardTs == 1765000000 && GV.Int(card["ts"]) == 1765000000 && GV.Int(card["v"]) == 3, Is.True,
                "at the time in whole seconds; v3 (my_card has a career)");
            Assert.That(p.C.CardSig, Is.EqualTo(Cloud.CardKey(p.C.MyCard())), "_card_sig: what it shows");
            Assert.That(GStr.FromUtf8(cards[0].payload), Is.EqualTo(Cloud.CardJson(p.C.MyCard(), p.Id, p.C.PkPem, 1765000000, p.C.Key)),
                "card_json of my_card");
            p.C.PublishCard();
            Assert.That(p.C.CardTs == 1765000001 && GV.Int(Parse(GStr.FromUtf8(p.Writes(Cloud.ROOT + "/p/" + p.Id)[1].payload))["ts"]) == 1765000001,
                Is.True, "the next card in the same second is a second later");
            Cloud other = Bare(clock, out _);
            other.CheckCard(cards[0].payload);
            Assert.That(other.Directory.Has(p.Id) && (string)Entry(other, p.Id)["name"] == "SWIFTWOLF42", Is.True, "another phone lists it");
            Cloud keyless = Bare(clock, out _);
            keyless.Connected = true;
            keyless.PublishCard();
            Assert.That(keyless.CardT == Cloud.CARD_REFRESH_S && keyless.OutQ.Count == 0 && keyless.CardTs == 0, Is.True, "no key yet: no card");
        }

        /// _publish_waiting / waiting_msg: a friend request ("frq") or answer ("fra") waits for its player on the relay
        /// (retained, fr/<them>/<me> or fa/<them>/<me>), and goes to their inbox too while they are in the lobby here;
        /// signed over waiting_text; offline or without the key nothing goes.
        [Test]
        public void AFriendRequestWaitsOnTheRelayAndGoesStraightToAPlayerInTheLobby()
        {
            FakeClock clock = NewClock();
            var me = new LobbyPhone(clock, 1, lobby: false);
            var them = new LobbyPhone(clock, 2, lobby: false);
            me.Game.Profile["name"] = "SWIFTWOLF42";
            GDict msg = me.C.WaitingMsg("frq", them.Id);
            long ts = GV.Int(clock.UnixTime);
            Assert.That(GodotJson.Stringify(msg, "", false), Is.EqualTo("{\"t\":\"frq\",\"from\":\"" + me.Id + "\",\"to\":\"" + them.Id
                + "\",\"name\":\"SWIFTWOLF42\",\"pk\":" + GodotJson.Stringify(me.C.PkPem) + ",\"ts\":" + N(ts) + ",\"sig\":"
                + GodotJson.Stringify(msg["sig"]) + "}"), "waiting_msg's fields");
            Assert.That(Cloud.VerifySigned(me.C.PkPem, Cloud.WaitingText("frq", me.Id, them.Id, ts), (string)msg["sig"]), Is.True,
                "signed over waiting_text");
            me.C.PublishWaiting("frq", them.Id);
            List<(bool retained, byte[] payload)> kept = me.Writes(Cloud.ROOT + "/fr/" + them.Id + "/" + me.Id);
            Assert.That(kept.Count == 1 && kept[0].retained && GStr.FromUtf8(kept[0].payload) == GodotJson.Stringify(msg), Is.True,
                "a request waits on the relay: retained, on fr/<them>/<me>");
            Assert.That(me.Published(Cloud.ROOT + "/u/" + them.Id), Is.Empty, "they are not in the lobby here: only the copy that waits");
            Hear(me, them.C.HelloMsg());
            me.C.PublishWaiting("fra", them.Id);
            List<(bool retained, byte[] payload)> answers = me.Writes(Cloud.ROOT + "/fa/" + them.Id + "/" + me.Id);
            List<GDict> straight = me.Published(Cloud.ROOT + "/u/" + them.Id);
            Assert.That(answers.Count == 1 && answers[0].retained && straight.Count == 1 && GV.Str(straight[0]["t"]) == "fra"
                && GodotJson.Stringify(straight[0]) == GodotJson.Stringify(Parse(GStr.FromUtf8(answers[0].payload))), Is.True,
                "an answer waits on fa/<them>/<me>, and the same signed message goes to their inbox");
            int writes = me.PublishCount();
            me.C.Connected = false;
            me.C.PublishWaiting("frq", them.Id);
            Assert.That(me.PublishCount(), Is.EqualTo(writes), "offline: nothing");
        }

        /// _on_waiting, each rule: the message's own checks (types, kind, from, to, the key its id comes from, at most 10
        /// minutes ahead and REQUEST_MAX_AGE_S old), the inbox budget when it did not come through the inbox, the
        /// signature; then a request is listed (its name cleaned; saved; FRIENDS told), answered yes again (a friend's),
        /// or deleted unanswered (blocked, FRIEND REQUESTS off); an answer is deleted and makes the friend only when
        /// this phone asked.
        [Test]
        public void AWaitingRequestOrAnswerAsCloudGdTakesIt()
        {
            FakeClock clock = NewClock();
            var me = new LobbyPhone(clock, 1, lobby: false, saves: true);
            var them = new LobbyPhone(clock, 2, lobby: false);
            var third = new LobbyPhone(clock, 3, lobby: false);
            int friends = 0;
            me.C.FriendsChanged += () => friends++;
            long now = GV.Int(clock.UnixTime);
            string fr = Cloud.ROOT + "/fr/" + me.Id + "/" + them.Id;
            string fa = Cloud.ROOT + "/fa/" + me.Id + "/" + them.Id;
            GDict good = Waiting(them, "frq", me.Id, now, "josé wolf");
            var refused = new List<(string what, GDict d, string from)>();
            foreach (string k in new[] { "from", "to", "name", "pk", "sig" })
            {
                GDict d = good.Duplicate();
                d[k] = 5L;
                refused.Add(("a " + k + " that is not text", d, them.Id));
            }
            GDict noTs = good.Duplicate();
            noTs.Erase("ts");
            refused.Add(("no time", noTs, them.Id));
            GDict answer = good.Duplicate();
            answer["t"] = "fra";
            refused.Add(("an answer on the request's topic", answer, them.Id));
            refused.Add(("another player's request", good, third.Id));
            refused.Add(("a request for another player", Waiting(them, "frq", third.Id, now), them.Id));
            GDict notTheirs = Waiting(them, "frq", me.Id, now);
            notTheirs["pk"] = third.C.PkPem;
            refused.Add(("a key its id does not come from", notTheirs, them.Id));
            refused.Add(("more than 10 minutes ahead", Waiting(them, "frq", me.Id, now + 601), them.Id));
            refused.Add(("older than REQUEST_MAX_AGE_S", Waiting(them, "frq", me.Id, now - Cloud.REQUEST_MAX_AGE_S - 1), them.Id));
            GDict forged = good.Duplicate();
            forged["sig"] = third.C.Sign(Cloud.WaitingText("frq", them.Id, me.Id, now));
            refused.Add(("a signature of another key", forged, them.Id));
            refused.Add(("this phone's own", Waiting(me, "frq", me.Id, now), me.Id));
            foreach ((string what, GDict d, string from) in refused)
            {
                me.C.InboxBudget = 8.0;
                me.C.Buckets.Clear();
                me.C.OnWaiting(true, from, d);
                Assert.That(me.C.FriendRequests.IsEmpty() && friends == 0 && me.PublishCount() == 0, Is.True, what + ": nothing at all");
            }
            // Not through the inbox: it spends the inbox's budget (the friend requests' class), and waits on the relay
            // for the next connection when there is none left.
            me.C.Buckets.Clear();
            while (me.C.InboxTake("frq", third.Id))
            {
            }
            me.C.OnWaiting(true, them.Id, Waiting(them, "frq", me.Id, now - Cloud.REQUEST_MAX_AGE_S));
            Assert.That(me.C.FriendRequests.IsEmpty() && me.PublishCount() == 0, Is.True, "no budget left: it stays on the relay, unread");
            me.C.OnWaiting(true, them.Id, Waiting(them, "frq", me.Id, now + 600, "😀"), true);
            Assert.That(GodotJson.Stringify(me.C.FriendRequests[them.Id]), Is.EqualTo("{\"name\":\"PLAYER\",\"t\":" + N(now + 600) + "}"),
                "through the inbox (charged): listed; 10 minutes ahead is not too far; a name of nothing: PLAYER");
            Assert.That(friends == 1 && me.PublishCount() == 0, Is.True, "FRIENDS hears of it; it waits on the relay until it is answered");
            var saved = (GDict)GodotJson.ParseString(GStr.FromUtf8(me.Files.Files[GameState.PROFILE_PATH]));
            Assert.That(((GDict)saved["friend_in"]).Has(them.Id), Is.True, "... saved");
            me.C.Buckets.Clear();
            me.C.OnWaiting(true, them.Id, good);
            Assert.That(friends == 1 && GV.Int(((GDict)me.C.FriendRequests[them.Id])["t"]) == now + 600, Is.True, "listed once");
            me.C.FriendRequests.Clear();
            me.C.OnWaiting(true, them.Id, good);
            Assert.That(GV.Str(((GDict)me.C.FriendRequests[them.Id])["name"]), Is.EqualTo("JOSE WOLF"), "the name cleaned (Game.clean_name)");
            me.C.FriendRequests.Clear();
            for (int i = 0; i < GameState.MAX_REQUESTS; i++)
                me.C.FriendRequests[IdOf("asker-" + N(i))] = new GDict { { "name", "A" }, { "t", 1L } };
            friends = 0;
            me.C.OnWaiting(true, them.Id, good);
            Assert.That(!me.C.FriendRequests.Has(them.Id) && friends == 0 && me.PublishCount() == 0, Is.True,
                GameState.MAX_REQUESTS + " requests waiting: no new one (it stays on the relay)");
            me.C.FriendRequests.Clear();
            // A friend's request: answered yes again; a blocked player's, or any with FRIEND REQUESTS off: deleted.
            me.Game.AddFriend(them.Id, "THEM");
            me.Forget();
            me.C.OnWaiting(true, them.Id, good);
            Assert.That(Deletes(me, fr) == 1 && me.Writes(Cloud.ROOT + "/fa/" + them.Id + "/" + me.Id).Count == 1 && me.C.FriendRequests.IsEmpty(),
                Is.True, "already friends: the request deleted, yes again");
            me.Game.RemoveFriend(them.Id);
            me.Game.Block(them.Id, "THEM");
            me.Forget();
            me.C.OnWaiting(true, them.Id, good);
            Assert.That(Deletes(me, fr) == 1 && me.PublishCount() == 1 && me.C.FriendRequests.IsEmpty() && friends == 0, Is.True,
                "a blocked player's request: deleted unanswered, never shown");
            // An answer: deleted, and a friend only when this phone asked.
            me.Game.Profile["blocked"] = new List<object>();
            me.Forget();
            me.C.OnWaiting(false, them.Id, Waiting(them, "fra", me.Id, now, "THEM"));
            Assert.That(Deletes(me, fa) == 1 && !me.Game.IsFriend(them.Id) && friends == 0, Is.True,
                "an answer to a request this phone did not send: deleted, nothing else");
            ((GDict)me.Game.Profile["friend_out"])[them.Id] = new GDict { { "name", "THEM" }, { "t", now } };
            me.Forget();
            me.C.OnWaiting(false, them.Id, Waiting(them, "fra", me.Id, now, "them again"));
            Assert.That(Deletes(me, fa) == 1 && me.Game.IsFriend(them.Id) && !me.C.FriendAsked(them.Id) && friends == 1, Is.True,
                "the answer to this phone's request: deleted on the relay, a friend now");
            Assert.That(GV.Str(((GDict)((GDict)me.Game.Profile["friends"])[them.Id])["name"]), Is.EqualTo("THEM AGAIN"), "under the answer's name");
        }

        /// [C#] The carry-over window (Cloud.Friends.cs's top), the review's probe: while the profile is read-only (a
        /// profile.json that did not verify, holding a request this phone sent), the answer to that request makes the
        /// friend here as _on_waiting does in Godot, but its copy stays on the relay: the friend cannot be saved, and
        /// after a restart the answer, read again, makes them a friend again. The requests read then stay there too,
        /// whatever _on_waiting does with them (a friend's answered yes again, a blocked player's never shown). With a
        /// profile that can be saved (one this build signed), the same answer is taken as Godot takes it: the friend
        /// saved, the copy deleted.
        [Test]
        public void WhatWaitsOnTheRelayStaysThereWhileTheProfileIsReadOnly()
        {
            FakeClock clock = NewClock();
            var me = new LobbyPhone(clock, 1, lobby: false);
            var star = new LobbyPhone(clock, 2, lobby: false);
            var foe = new LobbyPhone(clock, 3, lobby: false);
            long now = GV.Int(clock.UnixTime);
            string fa = Cloud.ROOT + "/fa/" + me.Id + "/" + star.Id, fr = Cloud.ROOT + "/fr/" + me.Id + "/" + star.Id;
            byte[] yes = GStr.Utf8(GodotJson.Stringify(Waiting(star, "fra", me.Id, now, "STAR")));
            byte[] file = GStr.Utf8("{\"name\": \"OLD TIMER\", \"friend_out\": {\"" + star.Id + "\": {\"name\": \"STAR\", \"t\": " + N(now)
                + "}}, \"_sig\": \"0000\"}");
            me.Files.Files[GameState.PROFILE_PATH] = file;
            me.Game.LoadAll();
            Assert.That(me.Game.ProfileReadOnly && me.C.FriendAsked(star.Id), Is.True, "(an edited file: read-only, its request asked)");
            me.Forget();
            me.C.OnPublish(fa, yes, true);
            Assert.That(me.Game.IsFriend(star.Id) && !me.C.FriendAsked(star.Id), Is.True, "the answer read: a friend here, as in Godot");
            Assert.That(me.PublishCount(), Is.EqualTo(0), "... but its copy stays on the relay (not deleted): the friend cannot be saved");
            Assert.That(me.Files.Files[GameState.PROFILE_PATH], Is.EqualTo(file), "(nothing saved)");

            var later = new LobbyPhone(clock, 1, lobby: false, restartOn: me.Files);      // the app started again
            Assert.That(later.Game.ProfileReadOnly && !later.Game.IsFriend(star.Id) && later.C.FriendAsked(star.Id), Is.True,
                "after a restart the friend is gone (never saved), the request asked again");
            later.C.OnPublish(fa, yes, true);
            Assert.That(later.Game.IsFriend(star.Id) && later.PublishCount() == 0, Is.True,
                "the answer, still on the relay, makes them a friend again (and stays there)");
            later.C.OnPublish(fr, GStr.Utf8(GodotJson.Stringify(Waiting(star, "frq", me.Id, now, "STAR"))), true);
            Assert.That(Deletes(later, fr) == 0 && later.Writes(Cloud.ROOT + "/fa/" + star.Id + "/" + me.Id).Count == 1, Is.True,
                "a friend's request: answered yes again, the request left on the relay");
            later.Game.Block(foe.Id, "FOE");
            string fromFoe = Cloud.ROOT + "/fr/" + me.Id + "/" + foe.Id;
            later.C.OnPublish(fromFoe, GStr.Utf8(GodotJson.Stringify(Waiting(foe, "frq", me.Id, now, "FOE"))), true);
            Assert.That(Deletes(later, fromFoe) == 0 && later.C.FriendRequests.IsEmpty(), Is.True,
                "a blocked player's: never shown, left on the relay");

            var signed = new LobbyPhone(clock, 1, lobby: false);
            ((GDict)signed.Game.Profile["friend_out"])[star.Id] = new GDict { { "name", "STAR" }, { "t", now } };
            signed.Game.SaveProfile();
            var kept = new LobbyPhone(clock, 1, lobby: false, restartOn: signed.Files);
            Assert.That(!kept.Game.ProfileReadOnly && kept.C.FriendAsked(star.Id), Is.True, "(a file this build signed: writable)");
            kept.C.OnPublish(fa, yes, true);
            Assert.That(kept.Game.IsFriend(star.Id) && Deletes(kept, fa) == 1, Is.True,
                "with a profile that can be saved: a friend, the answer deleted on the relay");
            GDict saved = Parse(GStr.FromUtf8(kept.Files.Files[GameState.PROFILE_PATH]));
            Assert.That(((GDict)saved["friends"]).Has(star.Id) && !((GDict)saved["friend_out"]).Has(star.Id), Is.True, "... saved");
        }

        /// [C#] card_key(my_card()) != _card_sig, which _process asks every frame, is CardChanged(): the same answer for
        /// every card and every _card_sig, without building the card (per-frame code allocates nothing).
        [Test, Category("NotOnThePhone")]   // (IL2CPP counts no thread's allocations)
        public void CardChangedIsCardKeyOfMyCardAgainstCardSigWithoutAllocating()
        {
            FakeClock clock = NewClock();
            var p = new LobbyPhone(clock, 1, lobby: false);
            GDict prof = p.Game.Profile;
            int compared = 0;
            void Same(string what)
            {
                string key = Cloud.CardKey(p.C.MyCard());
                var sigs = new List<string> { "", key, key + "x", key.Substring(0, key.Length - 1), "x" + key, key.Replace('|', ':'), key + "|" };
                for (int i = 0; i < key.Length; i++)
                {
                    char[] one = key.ToCharArray();
                    one[i] = one[i] == '9' ? '8' : (char)(one[i] + 1);
                    sigs.Add(new string(one));
                }
                foreach (string sig in sigs)
                {
                    p.C.CardSig = sig;
                    Assert.That(p.C.CardChanged(), Is.EqualTo(Cloud.CardKey(p.C.MyCard()) != sig), what + ": _card_sig \"" + sig + "\"");
                    compared++;
                }
            }
            Same("a new profile");
            prof["name"] = "A|B";
            prof["signature"] = "GG|WP";
            Same("names with a |");
            prof["name"] = "";
            prof["bundle"] = "";
            Same("empty fields");
            prof["name"] = "JOSÉ 😀";
            prof["xp"] = 5000L;
            Same("level 11, a name past ASCII");
            prof["xp"] = 999L * 500 * 3;
            Same("level " + N(Cloud.CARD_LEVEL_MAX) + " at most");
            prof["matches"] = 2000000000L;
            prof["wins"] = 3000000000L;
            prof["kills"] = 1500000000L;
            prof["deaths"] = 1L;
            prof["headshots"] = 5L;
            prof["hits"] = 7L;
            Same("the counters at COUNTER_MAX, K/D past 10^10");
            prof["matches"] = 1L;
            prof["wins"] = 0L;
            prof["kills"] = 1L;
            prof["deaths"] = 8L;
            prof["headshots"] = 1L;
            prof["hits"] = 8L;
            Same("K/D and HS% at .5 (rounded half away from zero)");
            prof["kills"] = 0L;
            prof["deaths"] = 0L;
            prof["hits"] = 0L;
            Same("no data: -1");
            p.Game.Settings["show_career"] = false;
            Same("SHOW MY CAREER off");
            p.Game.Settings.Erase("show_career");
            Same("no SHOW MY CAREER setting (on)");
            Assert.That(compared, Is.GreaterThan(100));
            // A Cloud without a GameState (the relay lane's rigs): my_card {} and its card_key "", never changed.
            var bare = new Cloud(new FakeNetFactory(), clock, new MemoryFileStore(), null, new FakeServerLink(), new RecordingLog());
            Assert.That(bare.CardChanged() == (Cloud.CardKey(bare.MyCard()) != bare.CardSig) && !bare.CardChanged(), Is.True);
            bare.CardSig = "x";
            Assert.That(bare.CardChanged(), Is.True);
            // Every frame: nothing allocated.
            p.Game.Settings["show_career"] = true;
            prof["kills"] = 25L;
            prof["deaths"] = 10L;
            p.C.CardSig = Cloud.CardKey(p.C.MyCard());
            bool any = false;
            NothingAllocated(() => any |= p.C.CardChanged(), "frames' CardChanged()");
            Assert.That(any, Is.False, "(the card did not change)");
        }

        static object sink;

        /// Fails when `frame` allocates: the bytes this thread allocates over 1000 runs (dotnet), else Unity's GC.Alloc
        /// recorder (Unity's Mono counts no thread's bytes). Either must see a 1 KB array first, else its "nothing" would
        /// prove nothing.
        static void NothingAllocated(Action frame, string what)
        {
            long probe = Allocated(() => sink = new byte[1024], 4);
            if (probe >= 4 * 1024)
            {
                Assert.That(Allocated(frame, 1000), Is.EqualTo(0), "bytes allocated by 1000 " + what);
                return;
            }
#if UNITY_5_3_OR_NEWER
            // (Unity's Is named in full: NUnit's Is is this file's.)
            TestContext.WriteLine("GC.GetAllocatedBytesForCurrentThread counted " + N(probe) + " of 4096 bytes: Unity's GC.Alloc recorder measures instead");
            Assert.That(() => { sink = new byte[1024]; }, UnityEngine.TestTools.Constraints.Is.AllocatingGCMemory(), "Unity's GC.Alloc recorder, given a 1 KB array");
            frame();
            Assert.That(() => { for (int i = 0; i < 1000; i++) frame(); }, UnityEngine.TestTools.Constraints.ConstraintExtensions.AllocatingGCMemory(Is.Not),
                "1000 " + what);
#else
            Assert.Fail("GC.GetAllocatedBytesForCurrentThread counted " + N(probe) + " of 4096 bytes on this runtime");
#endif
        }

        /// The bytes this thread allocates running body `times` times, after one run to warm it up (the JIT, the statics).
        static long Allocated(Action body, int times)
        {
            body();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < times; i++)
                body();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        /// [C#] A Cloud made without a GameState (the relay lane's test rigs) takes no part in the cards: no card of
        /// its own (my_card {}, card_key "", _card_t left as it is), none listed, no friend request or answer taken.
        [Test]
        public void ACloudWithoutAGameStateTakesNoPartInTheCards()
        {
            FakeClock clock = NewClock();
            var ws = new FakeWebSocketPeer { State = WsState.Open };
            var c = new Cloud(new FakeNetFactory(), clock, new MemoryFileStore(), null, new FakeServerLink(), new RecordingLog());
            c.UseKey(RelayGolden.Key(1));
            c.Ws = ws;
            c.Connected = true;
            Assert.That(c.MyCard().IsEmpty() && Cloud.CardKey(c.MyCard()) == "" && c.CardSig == "", Is.True, "no card of its own");
            c.CardT = -1.0;
            c.PublishCard();
            Assert.That(c.CardT == -1.0 && c.CardTs == 0, Is.True, "_publish_card: nothing, _card_t left as it is");
            CryptoKey key = RelayGolden.Key(2);
            string pk = Pem(key);
            var card = new GDict
            {
                { "name", "X" }, { "bundle", "neon" }, { "avatar", "royal" }, { "banner", "hive" }, { "level", 1L }, { "signature", "" },
            };
            c.StartDirectory("node");
            c.OnCard(Cloud.ROOT + "/p/" + IdOf(pk), GStr.Utf8(Cloud.CardJson(card, IdOf(pk), pk, GV.Int(clock.UnixTime), key)));
            Assert.That(c.DirQueue.Count, Is.EqualTo(1), "a card wanted waits for its check (the relay's node test wants them)");
            c.CheckCard((byte[])c.DirQueue[0]);
            Assert.That(c.Directory.IsEmpty(), Is.True, "but none is listed");
            var them = new LobbyPhone(clock, 2, lobby: false);
            c.OnWaiting(true, them.Id, Waiting(them, "frq", c.MyId, GV.Int(clock.UnixTime)), true);
            c.PublishWaiting("frq", them.Id);
            Assert.That(c.RequestsAllowed(), Is.False);
            int sent = c.OutQ.Count + ws.Sent.Count;
            Assert.That(sent, Is.EqualTo(1), "nothing goes out (but the SUBSCRIBE of the cards)");
        }
    }
}
