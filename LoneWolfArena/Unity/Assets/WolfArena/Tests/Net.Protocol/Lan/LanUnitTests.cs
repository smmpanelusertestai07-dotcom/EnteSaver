// The lan lane, STEP 1: tests/lan_unit_check.gd (main b2353d6) as NUnit tests of the port, its checks up to "a second
// guest is refused while the host is paired" (the room on top of the pairing, its tampered and replayed messages and the
// drop rules a match keeps: LanRoomTests, STEP 2): the pairing code, the discovery packets (a host's beacon
// checked field by field, a guest's question), pairing (the right code gives both phones the same room keys; a wrong
// code, a changed field, someone else's key or signature, an old nonce, a blocked player and a second guest are
// refused; too many wrong codes change the code). Godot makes two new RSA keys for them; here the golden test keys
// (Goldens/Crypto, key1 the host's, key2 the guest's) stand in, which changes nothing the checks look at.
// Then what only the port has: the packets whose "t" or "id" Godot's == stops on (a script error there, a type check
// here), the identity taken from the online Cloud, the node's _ready, the frame's length bytes, the waits.
// The 21 Dec LAN fixes: lan_unit_check.gd's checks at main a685a805 of what the port took from that main: a JOIN's
// question of main's shape (a random number, never the player id: S6b's odd seeks) and what comes from the network read
// without a sound (_quiet, _unclosed, _nul_flood; the log the port's GodotLog writes to is the test's), and _pairing's
// one try a second (WRONG_GAP_MS: "later") and its lock (MAX_TRIES wrong codes: no try is checked for LOCK_MS).
// The versions of the game, lan_unit_check.gd's checks at main a404eb58: _discovery (the beacon's and the question's
// version and caps, a host of another protocol listed as UPDATE NEEDED and never joined, its question noticed for
// HOST_TIMEOUT_MS), _caps and _pairing's caps; the port's own word for a pairing of another protocol ("version").
using System;
using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Core.Rules.Combat;
using WolfArena.Net.Protocol.Tests.Relay;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.LanPlay
{
    [Category("Golden")]
    public class LanUnitTests
    {
        FakeClock clock;
        MemoryFileStore files;
        RecordingLog log;
        GameState game;

        [SetUp]
        public void Fresh()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
            clock = new FakeClock();
            files = new MemoryFileStore();
            log = new RecordingLog();
            game = new GameState(files, clock, null, log);
        }

        [TearDown]
        public void Forget()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
        }

        Lan NewLan(string key) => LanGolden.NewLan(clock, files, game, log, key);

        /// lan_unit_check.gd _host: a HOST with its code shown.
        Lan Host()
        {
            Lan h = NewLan("key1_private");
            h.Role = "host";
            h.ServerPort = Lan.GAME_PORT;
            h.ShowNewCode();
            return h;
        }

        Lan Guest() => NewLan("key2_private");

        static byte[] Bytes(GDict d) => LanGolden.Bytes(d);

        GDict Listed(Lan h) => Lan.ReadBeacon(Bytes(h.Beacon()), game);

        static string Wrong(string code) => GStr.PadZeros(GV.Str((GV.Int(code) + 1) % 10000), (int)Lan.CODE_DIGITS);

        static GDict Msg(List<object> made) => (GDict)made[0];

        static byte[] RoomKey(List<object> made, int i) => (byte[])((List<object>)made[1])[i];

        // ---------------------------------------------------------------- _code

        [Test]
        public void ThePairingCodeIsRandomDigits()
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < 30; i++)
            {
                string code = Lan.NewCode();
                Assert.That(GStr.Length(code), Is.EqualTo(Lan.CODE_DIGITS), code);
                Assert.That(GStr.IsValidInt(code), Is.True, code);
                seen.Add(code);
            }
            Assert.That(seen.Count, Is.GreaterThan(20), "different codes in 30");
        }

        // ---------------------------------------------------------------- _discovery

        [Test]
        public void AHostsBeaconReadsBack()
        {
            Lan h = Host();
            game.Profile["name"] = "WIFI WOLF";
            GDict b = Listed(h);
            Assert.That(b.Get("id"), Is.EqualTo(h.Cloud.MyId));
            Assert.That(b.Get("name"), Is.EqualTo("WIFI WOLF"));
            Assert.That(b.Get("port"), Is.EqualTo(Lan.GAME_PORT));
            Assert.That(b.Get("nonce"), Is.EqualTo(h.Nonce));
            Assert.That(b.Get("bundle"), Is.EqualTo("default"));
            Assert.That(b.Get("pk"), Is.EqualTo(h.Cloud.PkPem));
            Assert.That(b.Get("v"), Is.EqualTo(BuildInfo.Version), "the version of the game");
            Assert.That(b.Get("caps"), Is.EqualTo(new List<object>()), "no optional feature yet");
            Assert.That(b.Has("update"), Is.False, "a game to join");
            Assert.That(Lan.NeedsUpdate(b), Is.False);
            var told = new List<string>(h.Beacon().Keys());
            told.Sort(StringComparer.Ordinal);
            Assert.That(told, Is.EqualTo(new[] { "bundle", "caps", "id", "lw", "name", "nonce", "pk", "port", "t", "v" }));
        }

        [Test]
        public void ABadBeaconIsDropped()
        {
            Lan h = Host();
            var bad = new Dictionary<string, KeyValuePair<string, object>>
            {
                ["another id than its key's"] = new KeyValuePair<string, object>("id", "0123456789abcdef0123456789abcdef"),
                ["a protocol that is no whole number"] = new KeyValuePair<string, object>("lw", Lan.PROTOCOL + 0.5),
                ["a protocol that is text"] = new KeyValuePair<string, object>("lw", GV.Str(Lan.PROTOCOL)),
                ["no protocol"] = new KeyValuePair<string, object>("lw", null),
                ["a port that is no game port"] = new KeyValuePair<string, object>("port", 80L),
                ["a port that is text"] = new KeyValuePair<string, object>("port", "47791"),
                ["a port that is no whole number"] = new KeyValuePair<string, object>("port", 47791.5),
                ["a short nonce"] = new KeyValuePair<string, object>("nonce", "abc"),
                ["a key too long"] = new KeyValuePair<string, object>("pk", new string('X', 1300)),
                ["not a beacon"] = new KeyValuePair<string, object>("t", "seek"),
                ["a kind that is a number"] = new KeyValuePair<string, object>("t", 7L),
            };
            foreach (var what in bad)
            {
                GDict d = h.Beacon();
                d[what.Value.Key] = what.Value.Value;
                Assert.That(Lan.ReadBeacon(Bytes(d), game).Count, Is.EqualTo(0), "a beacon with " + what.Key + " is dropped");
            }
        }

        /// The key text `pem` in other texts that the engine loads as the same key.
        static string[] OtherTexts(string pem) => new[] { pem + "\n", "\n" + pem, pem.Replace("\n", "\r\n") };

        [Test]
        public void OneKeyIsOnePlayerHoweverItsTextIsWritten()
        {
            // (main's read_beacon and check_pair, key_text_ok: a player id is the hash of the key's TEXT, so a player this
            // phone blocked could host, or ask to join, under another id for each way to write its key)
            Lan h = Host();
            GDict beacon = h.Beacon();
            foreach (string odd in OtherTexts(h.Cloud.PkPem))
            {
                Assert.That(new CryptoKey().LoadFromString(odd, true), Is.EqualTo(CryptoKey.OK), "the same key");
                GDict d = beacon.Duplicate();
                d["pk"] = odd;
                d["id"] = GStr.Left(GStr.Sha256Text(odd), 32);
                Assert.That(d["id"], Is.Not.EqualTo(h.Cloud.MyId));
                Assert.That(Lan.ReadBeacon(Bytes(d), game).Count, Is.EqualTo(0), "its HOST under another id");
            }
            Lan g = Guest();
            GDict asks = Msg(g.PairMessage(Listed(h), Wrong(h.Code)));
            foreach (string odd in OtherTexts(g.Cloud.PkPem))
            {
                GDict d = asks.Duplicate();
                d["pk"] = odd;
                d["id"] = GStr.Left(GStr.Sha256Text(odd), 32);
                Assert.That(h.CheckPair(d).Get("why"), Is.EqualTo("bad"), "its JOIN under another id");
            }
            Assert.That(h.Tries, Is.EqualTo(0), "no try of the code");
            Assert.That(h.CheckPair(asks).Get("why"), Is.EqualTo("code"), "the player's own text is read as before");
        }

        /// The look of a player with a newer game (its id begins with w_ or m_) keeps its id in the list of games and in a join.
        [Test]
        public void ANewerGamesLookKeepsItsIdWithoutInternetToo()
        {
            Lan h = Host();
            GDict beacon = h.Beacon();
            beacon["bundle"] = "w_later";
            GDict listed = Lan.ReadBeacon(Bytes(beacon), game);
            Assert.That(listed["bundle"], Is.EqualTo("w_later"));
            game.Profile["bundle"] = "m_later";
            GDict join = h.CheckPair(Msg(Guest().PairMessage(listed, h.Code)));
            Assert.That(join.Get("ok"), Is.EqualTo(true));
            Assert.That(((GDict)join["who"])["bundle"], Is.EqualTo("m_later"));
        }

        [Test]
        public void ABeaconsNameIsCleanedAndAnUnknownOutfitIsTheDefault()
        {
            Lan h = Host();
            GDict odd = h.Beacon();
            odd["name"] = "<b>W|O\nLF</b>";
            odd["bundle"] = "no such outfit";
            odd["v"] = "<script>";
            odd["caps"] = "rules";
            GDict ob = Lan.ReadBeacon(Bytes(odd), game);
            Assert.That(ob.Count, Is.GreaterThan(0));
            Assert.That(GV.Str(ob["name"]).Contains("<"), Is.False, GV.Str(ob["name"]));
            Assert.That(GV.Str(ob["name"]).Contains("|"), Is.False, GV.Str(ob["name"]));
            Assert.That(ob["bundle"], Is.EqualTo("default"));
            Assert.That(ob["v"], Is.EqualTo(""), "a wrong version counts as none");
            Assert.That(ob["caps"], Is.EqualTo(new List<object>()), "wrong caps count as none");
        }

        /// 1.13.0's beacon (PROTOCOL 2: no version, no caps) for `h`, lan_unit_check.gd's.
        static GDict OldBeacon(Lan h) => new GDict
        {
            ["lw"] = 2L, ["t"] = "host", ["id"] = h.Cloud.MyId, ["name"] = "OLD WOLF", ["bundle"] = "default", ["pk"] = h.Cloud.PkPem,
            ["port"] = Lan.GAME_PORT, ["nonce"] = h.Nonce,
        };

        [Test]
        public void AHostOfAnotherVersionIsListedAsUpdateNeededWithNothingToJoinItBy()
        {
            // E8 (lan_unit_check.gd _discovery): two versions of the game did not see each other and nobody said why
            Lan h = Host();
            GDict older = Lan.ReadBeacon(Bytes(OldBeacon(h)), game);
            Assert.That(GodotJson.Stringify(older), Is.EqualTo(GodotJson.Stringify(new GDict
            {
                ["id"] = h.Cloud.MyId, ["name"] = "OLD WOLF", ["v"] = "", ["proto"] = 2L, ["update"] = true,
            })), "1.13.0's beacon");
            Assert.That(Lan.NeedsUpdate(older), Is.True);
            GDict of = h.Beacon();
            of["lw"] = Lan.PROTOCOL + 1;
            of["v"] = "2.0.0";
            GDict newer = Lan.ReadBeacon(Bytes(of), game);
            Assert.That(newer.Get("update"), Is.EqualTo(true));
            Assert.That(newer.Get("proto"), Is.EqualTo(Lan.PROTOCOL + 1));
            Assert.That(newer.Get("v"), Is.EqualTo("2.0.0"));
            Assert.That(newer.Has("pk") || newer.Has("port") || newer.Has("nonce"), Is.False, "nothing to join it by");
            GDict notIts = OldBeacon(h);
            notIts["id"] = "0123456789abcdef0123456789abcdef";
            Assert.That(Lan.ReadBeacon(Bytes(notIts), game).Count, Is.EqualTo(0), "an id that is not its key's");
            Assert.That(Lan.ReadBeacon(Bytes(of), game, Lan.PROTOCOL + 1).Get("port"), Is.EqualTo(Lan.GAME_PORT), "a phone of that version joins it");
            Assert.That(Lan.ReadBeacon(Bytes(h.Beacon()), game, Lan.PROTOCOL + 1).Get("update"), Is.EqualTo(true), "and lists this one as UPDATE NEEDED");
            Assert.That(LanTexts.UpdateText(older, Lan.PROTOCOL), Is.EqualTo("OLDER GAME: UPDATE THAT PHONE"));
            Assert.That(LanTexts.UpdateText(newer, Lan.PROTOCOL), Is.EqualTo("NEWER GAME (2.0.0): UPDATE THIS PHONE"));

            Lan g = Guest();
            g.Role = "join";
            older["ip"] = "127.0.0.1";
            older["seen"] = clock.TicksMs;
            g.Hosts[h.Cloud.MyId] = older;
            Assert.That(g.Join(h.Cloud.MyId, h.Code), Is.False, "it cannot be joined");
            Assert.That(g.Tcp, Is.Null);
            Assert.That(g.PairedWith(), Is.EqualTo(""));
            Assert.That(g.OnlyOtherVersions(), Is.True, "a JOIN that finds only other versions says so");
            g.Hosts["another"] = new GDict { ["name"] = "HERE", ["seen"] = clock.TicksMs };
            Assert.That(g.OnlyOtherVersions(), Is.False);
            g.Hosts.Clear();
            Assert.That(g.OnlyOtherVersions(), Is.False, "nothing listed");
        }

        [Test]
        public void ALaterVersionsBeaconIsReadWhateverElseItCarries()
        {
            // What this build must be able to read of every later one (Tools/ported_from/gap_lan_page.txt, WHAT EVERY LATER
            // BUILD KEEPS): "lw", "t", "id", "name", "pk" and "v" in their shape, up to MAX_DATAGRAM bytes; the rest is
            // the later build's own: a key of another kind and length, a port, a nonce and an outfit in another shape, new
            // fields.
            string otherKind = "-----BEGIN PUBLIC KEY-----\nA KEY OF ANOTHER KIND\n-----END PUBLIC KEY-----\n";
            var later = new GDict
            {
                ["lw"] = Lan.PROTOCOL + 7, ["t"] = "host", ["id"] = GStr.Left(GStr.Sha256Text(otherKind), 32), ["name"] = "LATER WOLF",
                ["pk"] = otherKind, ["v"] = "3.2.0", ["port"] = new List<object> { 1L, 2L }, ["nonce"] = 5L, ["bundle"] = null,
                ["caps"] = "all", ["lws"] = new List<object> { Lan.PROTOCOL + 6, Lan.PROTOCOL + 7 }, ["room"] = new GDict { ["map"] = "yard" },
            };
            GDict b = Lan.ReadBeacon(Bytes(later), game);
            Assert.That(b.Get("update"), Is.EqualTo(true), GodotJson.Stringify(b));
            Assert.That(b.Get("name"), Is.EqualTo("LATER WOLF"));
            Assert.That(b.Get("v"), Is.EqualTo("3.2.0"));
            // A later build that can still play with this one says the lowest number it speaks: this build joins it, its
            // new fields and caps ignored.
            Lan h = Host();
            GDict both = h.Beacon();
            both["v"] = "3.2.0";
            both["caps"] = new List<object> { "rules", "again" };
            both["lws"] = new List<object> { Lan.PROTOCOL, Lan.PROTOCOL + 7 };
            GDict listed = Lan.ReadBeacon(Bytes(both), game);
            Assert.That(Lan.NeedsUpdate(listed), Is.False);
            Assert.That(listed.Get("port"), Is.EqualTo(Lan.GAME_PORT));
            Lan g = Guest();
            GDict asks = Msg(g.PairMessage(listed, h.Code)).Duplicate();
            asks["v"] = "3.2.0";
            asks["lws"] = new List<object> { Lan.PROTOCOL, Lan.PROTOCOL + 7 };
            Assert.That(h.CheckPair(asks).Get("ok"), Is.EqualTo(true), "and lets one in that asks under this build's number");
        }

        [Test]
        public void OversizedAndJunkDatagramsAreDropped()
        {
            Lan h = Host();
            GDict big = h.Beacon();
            big["pad"] = new string('X', (int)Lan.MAX_DATAGRAM);
            Assert.That(Lan.ReadBeacon(Bytes(big), game).Count, Is.EqualTo(0), "oversized");
            Assert.That(Lan.ReadBeacon(new byte[] { 1, 2, 3 }, game).Count, Is.EqualTo(0), "junk");
            Assert.That(Lan.ReadBeacon(GStr.Utf8("[1, 2]"), game).Count, Is.EqualTo(0), "an array");
        }

        /// A JOIN's question of main's shape (lan.gd seek_msg) with the number `n`.
        static GDict Seek(object n) => new GDict { ["lw"] = Lan.PROTOCOL, ["t"] = "seek", ["n"] = n, ["v"] = BuildInfo.Version };

        const string SOME_N = "0123456789abcdef";

        [Test]
        public void AGuestsQuestionIsAnsweredNotThisPhonesOwnOrAnotherProtocols()
        {
            // main's S6b: a JOIN's question is {lw, t "seek", n: 16 lower-case hex digits, made for each JOIN}; this
            // phone's own (the number of its last JOIN) and one of another shape are not answered
            Lan h = Host();
            Assert.That(h.IsSeek(Bytes(Seek(SOME_N))), Is.True);
            h.SeekN = SOME_N;
            Assert.That(h.IsSeek(Bytes(Seek(SOME_N))), Is.False, "its own");
            Assert.That(h.IsSeek(Bytes(Seek("fedcba0123456789"))), Is.True, "another phone's");
            h.SeekN = "";
            var odd = new Dictionary<string, GDict>
            {
                ["the old shape (an id, no number)"] = new GDict { ["lw"] = Lan.PROTOCOL, ["t"] = "seek", ["id"] = "someone" },
                ["a number in capitals"] = Seek("0123456789ABCDEF"),
                ["a short number"] = Seek("0123"),
                ["a number that is not text"] = Seek(12345L),
                ["a kind that is a number"] = new GDict { ["lw"] = Lan.PROTOCOL, ["t"] = 5L, ["n"] = SOME_N },
                ["another protocol"] = new GDict { ["lw"] = 1L, ["t"] = "seek", ["n"] = SOME_N },
                ["Godot's protocol (main's 4)"] = new GDict { ["lw"] = 4L, ["t"] = "seek", ["n"] = SOME_N },
            };
            foreach (var what in odd)
                Assert.That(h.IsSeek(Bytes(what.Value)), Is.False, "a question with " + what.Key + " is not answered");
            Assert.That(h.IsSeek(Bytes(new GDict { ["lw"] = Lan.PROTOCOL, ["t"] = "seek", ["n"] = SOME_N })), Is.True, "one that says no version");
            Assert.That(h.IsSeek(new byte[] { 0x7B }), Is.False, "a lone brace");
            Assert.That(h.IsSeek(GStr.Utf8("{\"pad\":\"" + new string('x', 300) + "\"}")), Is.False, "an oversized question");
        }

        [Test]
        public void AnotherVersionsQuestionIsItsNumber()
        {
            // E8, the host's side: a JOIN of another protocol (1.13.0's question, Godot's of today, a later build's)
            Lan h = Host();
            byte[] old = Bytes(new GDict { ["lw"] = 2L, ["t"] = "seek", ["id"] = "someone" });
            Assert.That(h.OtherSeek(old), Is.EqualTo(2), "1.13.0's");
            Assert.That(h.IsSeek(old), Is.False);
            Assert.That(h.OtherSeek(Bytes(new GDict { ["lw"] = 4L, ["t"] = "seek", ["n"] = SOME_N, ["v"] = "1.14.1" })), Is.EqualTo(4), "Godot's of today");
            Assert.That(h.OtherSeek(Bytes(new GDict { ["lw"] = Lan.PROTOCOL + 1, ["t"] = "seek", ["q"] = new List<object>() })), Is.EqualTo(Lan.PROTOCOL + 1),
                "a later build's, whatever else it says");
            Assert.That(h.OtherSeek(Bytes(Seek(SOME_N))), Is.EqualTo(-1), "this version's");
            Assert.That(h.OtherSeek(Bytes(new GDict { ["lw"] = 2L, ["t"] = "host" })), Is.EqualTo(-1), "no question");
            Assert.That(h.OtherSeek(Bytes(new GDict { ["lw"] = 2L, ["t"] = "seek", ["pad"] = new string('x', 256) })), Is.EqualTo(-1), "oversized");
            Assert.That(h.OtherSeek(null), Is.EqualTo(-1));
            // told for HOST_TIMEOUT_MS after the last one
            Assert.That(h.OtherVersionLooking(6000), Is.False, "nobody yet");
            h.OtherSeekMs = 6000;
            Assert.That(h.OtherVersionLooking(6000 + Lan.HOST_TIMEOUT_MS - 1), Is.True);
            Assert.That(h.OtherVersionLooking(6000 + Lan.HOST_TIMEOUT_MS), Is.False);
        }

        [Test]
        public void TheVersionThisPhoneSaysIsTheInstalledAppsInItsForm()
        {
            Lan h = Host(), g = Guest();
            Assert.That(h.AppVersion(), Is.EqualTo(BuildInfo.Version), "the build's own until App gives the installed app's");
            h.Version = g.Version = "1.15.0-unity.3";
            Assert.That(h.Beacon()["v"], Is.EqualTo("1.15.0-unity.3"));
            Assert.That(g.SeekMsg()["v"], Is.EqualTo("1.15.0-unity.3"));
            foreach (string odd in new[] { "a version far too long", "1.15 beta", null })
            {
                h.Version = odd;
                Assert.That(h.Beacon()["v"], Is.EqualTo(""), "a version in another form is not said: " + odd);
            }
            Assert.That(Lan.ReadBeacon(Bytes(h.Beacon()), game).Get("v"), Is.EqualTo(""), "and the game is listed without one");
        }

        [Test]
        public void ACapsListIsAFewShortLowerCaseWords()
        {
            // _caps
            Assert.That(Lan.CAPS, Is.Empty, "this build lists no optional feature yet");
            var tooMany = new List<object>();
            for (long i = 0; i <= Lan.CAPS_MAX; i++)
                tooMany.Add("c" + GV.Str(i));
            Assert.That(Lan.CapsOk(new List<object>()), Is.True);
            Assert.That(Lan.CapsOk(new List<object> { "rules", "again", "lan_id2" }), Is.True);
            Assert.That(Lan.CapsOk(tooMany), Is.False);
            Assert.That(Lan.CapsOk(tooMany.GetRange(1, (int)Lan.CAPS_MAX)), Is.True);
            foreach (object odd in new object[]
            {
                "rules", null, 7L, new List<object> { 1L }, new List<object> { "Rules" }, new List<object> { "" },
                new List<object> { new string('x', 17) }, new List<object> { "a b" }, new GDict(),
            })
            {
                Assert.That(Lan.CapsOk(odd), Is.False, GodotJson.Stringify(odd));
                Assert.That(Lan.CapsOf(odd), Is.Empty, GodotJson.Stringify(odd));
            }
            Assert.That(Lan.CapsOf(new List<object> { "again" }), Is.EqualTo(new[] { "again" }));
            Assert.That(Lan.SharedCaps(new[] { "again", "rules", "known" }, new[] { "rules", "again", "lanid" }), Is.EqualTo(new[] { "rules", "again" }),
                "only what both list, in this build's order");
            Assert.That(Lan.SharedCaps(new[] { "rules" }, new[] { "rules", "rules" }), Is.EqualTo(new[] { "rules" }), "once");
        }

        [Test]
        public void ANewSetOfGunNumbersTakesANewProtocolNumber()
        {
            // Two phones of one protocol whose gun numbers differ find each other, pair, and only then part (Cloud's room
            // message "wv": the note then blames MOBILE DATA). So whoever changes Weapons.NUMBERS_V raises Lan.PROTOCOL in
            // the same commit, and both phones say UPDATE NEEDED instead (Tools/ported_from/gap_lan_page.txt).
            var pairs = new Dictionary<long, long> { [2] = 100, [3] = 101, [4] = 102 };       // NUMBERS_V: the PROTOCOL it came with
            Assert.That(pairs.ContainsKey(Weapons.NUMBERS_V), Is.True, "new gun numbers: raise Lan.PROTOCOL and add both here");
            Assert.That(Lan.PROTOCOL, Is.GreaterThanOrEqualTo(pairs[Weapons.NUMBERS_V]));
        }

        [Test]
        public void TheProtocolIsTheUnityGamesOwn()
        {
            // 100 was the Unity game's first, 101 has the gun numbers 3, 102 has 4; in every discovery and pairing message. lan.gd keeps the
            // Godot game's numbers below 100 ("the Unity game's start at 100, so the two engines never pair"), so a Unity
            // phone and a Godot phone never pair (LanGoldenTests TheProtocolIsTheUnityGamesOwnAboveEveryGodotOne).
            Assert.That(Lan.PROTOCOL, Is.EqualTo(102));
            Lan h = Host(), g = Guest();
            Assert.That(h.Proto, Is.EqualTo(102));
            Assert.That(h.Beacon()["lw"], Is.EqualTo(102), "the beacon");
            Assert.That(g.SeekMsg()["lw"], Is.EqualTo(102), "the seek");
            Assert.That(Msg(g.PairMessage(Listed(h), h.Code))["lw"], Is.EqualTo(102), "the pairing message");
        }

        [Test]
        public void TheBeaconStaysOnThePrivateNetworkAndTheSeekKeepsTheLimitedBroadcast()
        {
            // The 21 Dec LAN fixes: the beacon (name, player ID, public key) goes to the private network's /24 only once
            // there is one; with none, the limited broadcast as before. The seek keeps both; an automated run's 127.0.0.1
            // stays with either.
            Assert.That(Lan.BroadcastAddresses(new[] { "10.94.7.20" }, "", beacon: true), Is.EqualTo(new[] { "10.94.7.255" }));
            Assert.That(Lan.BroadcastAddresses(new string[0], "", beacon: true), Is.EqualTo(new[] { "255.255.255.255" }));
            Assert.That(Lan.BroadcastAddresses(new[] { "127.0.0.1", "100.64.0.1", "fe80:0:0:0:0:0:0:1" }, "", beacon: true),
                Is.EqualTo(new[] { "255.255.255.255" }), "no private network");
            Assert.That(Lan.BroadcastAddresses(new[] { "192.168.43.1", "10.94.7.20" }, "", beacon: true),
                Is.EqualTo(new[] { "192.168.43.255", "10.94.7.255" }), "a hotspot and a Wi-Fi: each one's /24");
            Assert.That(Lan.BroadcastAddresses(new[] { "10.94.7.20" }, ""), Is.EqualTo(new[] { "255.255.255.255", "10.94.7.255" }),
                "the seek");
            Assert.That(Lan.BroadcastAddresses(new[] { "10.94.7.20" }, "lan", beacon: true), Is.EqualTo(new[] { "10.94.7.255", "127.0.0.1" }));
            Assert.That(Lan.BroadcastAddresses(new string[0], "lan", beacon: true), Is.EqualTo(new[] { "255.255.255.255", "127.0.0.1" }));
        }

        // ---------------------------------------------------------------- _pairing

        [Test]
        public void TheRightCodeGivesBothPhonesTheSameRoomKeys()
        {
            Lan h = Host(), g = Guest();
            game.Profile["name"] = "GUEST";
            List<object> made = g.PairMessage(Listed(h), h.Code);
            GDict r = h.CheckPair(Msg(made).Duplicate());
            Assert.That(r.Get("ok"), Is.EqualTo(true), GV.Str(r.Get("why", "")));
            var who = (GDict)r["who"];
            Assert.That(who["id"], Is.EqualTo(g.Cloud.MyId));
            Assert.That(who["name"], Is.EqualTo("GUEST"));
            var keys = (List<object>)r["keys"];
            Assert.That(keys[0], Is.EqualTo(RoomKey(made, 0)));
            Assert.That(keys[1], Is.EqualTo(RoomKey(made, 1)));
            Assert.That(((byte[])keys[0]).Length, Is.EqualTo(32));
            Assert.That(keys[0], Is.Not.EqualTo(keys[1]));
            Assert.That(r["caps"], Is.EqualTo(new List<object>()), "no optional feature both list");
            var sent = new List<string>(Msg(made).Keys());
            sent.Sort(StringComparer.Ordinal);
            Assert.That(sent, Is.EqualTo(new[] { "box", "bundle", "caps", "id", "lw", "name", "nonce", "pk", "sig", "t", "tag" }),
                "the pairing message carries the guest's caps, covered by its tag and signature");
        }

        [Test]
        public void AWrongCodeIsRefused()
        {
            Lan h = Host(), g = Guest();
            GDict w = h.CheckPair(Msg(g.PairMessage(Listed(h), Wrong(h.Code))));
            Assert.That(w.Get("ok"), Is.EqualTo(false));
            Assert.That(w.Get("why"), Is.EqualTo("code"));
            Assert.That(h.Tries, Is.EqualTo(1));
        }

        [Test]
        public void ATryWithinASecondOfTheLastOneIsNotCheckedYet()
        {
            // The 21 Dec LAN fixes (lan_unit_check.gd _pairing at main a685a805): the host checks one pairing try a second.
            Lan h = Host(), g = Guest();
            GDict listed = Listed(h);
            long now = 100000;
            Assert.That(h.CheckPair(Msg(g.PairMessage(listed, h.Code)), now).Get("ok"), Is.EqualTo(true));
            Assert.That(h.NextCheckMs, Is.EqualTo(now + Lan.WRONG_GAP_MS));
            GDict later = h.CheckPair(Msg(g.PairMessage(listed, Wrong(h.Code))), now + Lan.WRONG_GAP_MS - 1);
            Assert.That(later.Get("ok"), Is.EqualTo(false));
            Assert.That(later.Get("why"), Is.EqualTo("later"), "not checked yet");
            Assert.That(h.Tries, Is.EqualTo(0), "and not counted");
            now += Lan.WRONG_GAP_MS;
            Assert.That(h.CheckPair(Msg(g.PairMessage(listed, Wrong(h.Code))), now).Get("why"), Is.EqualTo("code"), "checked once the gap is over");
            Assert.That(h.Tries, Is.EqualTo(1));
            // (what is refused before the code is looked at takes no turn: a bad message, an old nonce, a busy host)
            Assert.That(h.CheckPair(new GDict { ["t"] = "pair" }, now).Get("why"), Is.EqualTo("bad"));
            GDict old = Msg(g.PairMessage(listed, h.Code)).Duplicate();
            old["nonce"] = new string('0', 32);
            Assert.That(h.CheckPair(old, now).Get("why"), Is.EqualTo("code"));
            h.Cloud.InSession = true;
            Assert.That(h.CheckPair(Msg(g.PairMessage(listed, h.Code)), now).Get("why"), Is.EqualTo("busy"));
            h.Cloud.InSession = false;
            Assert.That(h.NextCheckMs, Is.EqualTo(now + Lan.WRONG_GAP_MS));
            Assert.That(h.Tries, Is.EqualTo(1));
        }

        [Test]
        public void TheRoomKeysDependOnTheCode()
        {
            Lan h = Host();
            byte[] secret = GCrypto.GenerateRandomBytes(32);
            List<object> a = Lan.RoomKeys(secret, Lan.PairingKey("1234", h.Nonce, h.Cloud.MyId));
            List<object> b = Lan.RoomKeys(secret, Lan.PairingKey("1235", h.Nonce, h.Cloud.MyId));
            Assert.That(a[0], Is.Not.EqualTo(b[0]));
            Assert.That(a[1], Is.Not.EqualTo(b[1]));
        }

        [Test]
        public void APairingMessageWithAChangedFieldIsRefused()
        {
            Lan h = Host(), g = Guest();
            GDict listed = Listed(h);
            GDict msg = Msg(g.PairMessage(listed, h.Code));
            var changed = new GDict
            {
                ["name"] = "BOSS", ["bundle"] = "neon", ["box"] = Msg(g.PairMessage(listed, h.Code))["box"],
                ["nonce"] = new string('0', 32), ["caps"] = new List<object> { "rules" },
            };
            foreach (string k in changed.Keys())
            {
                h.Tries = 0;
                clock.TicksUs += Lan.WRONG_GAP_MS * 1000;         // (one try a second)
                GDict d = msg.Duplicate();
                d[k] = changed[k];
                GDict r = h.CheckPair(d);
                Assert.That(r.Get("ok"), Is.EqualTo(false), "a pairing message with a changed " + k + " is refused");
                Assert.That(r.Get("why"), Is.EqualTo("code"), "a pairing message with a changed " + k + " is refused");
            }
        }

        [Test]
        public void APairingOfAnotherVersionIsRefusedByThatReason()
        {
            // main's check_pair answers "bad" there, which its guest reads as THAT GAME IS BUSY; the port says the reason
            // ("version", with its own protocol and version: Tools/ported_from/gap_lan_page.txt), whatever else the message
            // of another version carries.
            Lan h = Host(), g = Guest();
            GDict right = Msg(g.PairMessage(Listed(h), h.Code));
            foreach (long lw in new[] { 3L, 4L, Lan.PROTOCOL + 1 })
            {
                GDict d = right.Duplicate();
                d["lw"] = lw;
                Assert.That(h.CheckPair(d).Get("why"), Is.EqualTo("version"), "protocol " + lw);
                Assert.That(h.CheckPair(new GDict { ["lw"] = lw, ["t"] = "pair", ["v"] = "2.0.0", ["who"] = new GDict() }).Get("why"), Is.EqualTo("version"),
                    "protocol " + lw + " in another shape");
            }
            GDict text = right.Duplicate();
            text["lw"] = GV.Str(Lan.PROTOCOL);
            Assert.That(h.CheckPair(text).Get("why"), Is.EqualTo("bad"), "a protocol that is text");
            Assert.That(h.CheckPair(new GDict { ["lw"] = 4L, ["t"] = "hello" }).Get("why"), Is.EqualTo("bad"), "no pairing message");
            GDict caps = right.Duplicate();
            caps["caps"] = "rules";
            Assert.That(h.CheckPair(caps).Get("why"), Is.EqualTo("bad"), "caps that are no list");
            var tooMany = new List<object>();
            for (long i = 0; i <= Lan.CAPS_MAX; i++)
                tooMany.Add("c" + GV.Str(i));
            caps["caps"] = tooMany;
            Assert.That(h.CheckPair(caps).Get("why"), Is.EqualTo("bad"), "too many caps");
            caps.Erase("caps");
            Assert.That(h.CheckPair(caps).Get("why"), Is.EqualTo("bad"), "no caps");
            Assert.That(h.Tries, Is.EqualTo(0), "none of them is a try of the code");
            Assert.That(h.CheckPair(right).Get("ok"), Is.EqualTo(true), "(the message they are made from pairs)");
        }

        [Test]
        public void TheOptionalFeaturesOfAPairingAreThoseBothPhonesList()
        {
            Lan h = Host(), g = Guest();
            h.Caps = new[] { "rules", "again", "voice2" };
            g.Caps = new[] { "again", "rules", "map2" };
            GDict listed = Listed(h);
            Assert.That(listed["caps"], Is.EqualTo(new List<object> { "rules", "again", "voice2" }), "the beacon lists the host's");
            GDict asks = Msg(g.PairMessage(listed, h.Code));
            Assert.That(asks["caps"], Is.EqualTo(new List<object> { "again", "rules", "map2" }), "the pairing message the guest's");
            GDict r = h.CheckPair(asks);
            Assert.That(r.Get("ok"), Is.EqualTo(true), GV.Str(r.Get("why", "")));
            Assert.That(r["caps"], Is.EqualTo(new List<object> { "rules", "again" }), "what both list, in the host's order");
            // (covered by the signature: a stranger in between cannot take one away)
            clock.TicksUs += Lan.WRONG_GAP_MS * 1000;
            GDict less = asks.Duplicate();
            less["caps"] = new List<object> { "again" };
            Assert.That(h.CheckPair(less).Get("why"), Is.EqualTo("code"));
        }

        [Test]
        public void SomeoneElsesIdOrSignatureIsBad()
        {
            Lan h = Host(), g = Guest();
            GDict msg = Msg(g.PairMessage(Listed(h), h.Code));
            GDict other = msg.Duplicate();
            other["id"] = "0123456789abcdef0123456789abcdef";
            Assert.That(h.CheckPair(other).Get("why"), Is.EqualTo("bad"), "an id that is not its key's");
            GDict resigned = msg.Duplicate();
            resigned["sig"] = g.Cloud.Sign("something else");
            Assert.That(h.CheckPair(resigned).Get("why"), Is.EqualTo("bad"), "a signature that does not match");
        }

        [Test]
        public void AJunkTagOrMessageIsRefused()
        {
            Lan h = Host(), g = Guest();
            GDict junk = Msg(g.PairMessage(Listed(h), h.Code)).Duplicate();
            junk["tag"] = "zz";
            Assert.That(h.CheckPair(junk).Get("why"), Is.EqualTo("code"));
            Assert.That(h.CheckPair(new GDict { ["t"] = "pair" }).Get("why"), Is.EqualTo("bad"));
        }

        [Test]
        public void ATagThatIsNotLowerCaseHexIsAWrongCodeAndLogsNothing()
        {
            // main's _hex_ok on the tag: the engine's hex_decode prints a line for a character that is no hex digit, so a
            // stranger's pairing messages (one checked a second) would fill the log; and it reads capitals, which no phone
            // writes. Main's own host answers each of these the same (asked of the real game: "code", one try counted).
            Lan h = Host(), g = Guest();
            GDict right = Msg(g.PairMessage(Listed(h), h.Code));
            string tag = GV.Str(right["tag"]);
            RecordingLog heard = Heard();
            foreach (string odd in new[]
            {
                new string('z', 64), GStr.Left(tag, 63) + "z", GStr.ToUpper(tag), new string('\u0661', 64), tag + "0", GStr.Left(tag, 62), "",
            })
            {
                h.Tries = 0;
                clock.TicksUs += Lan.WRONG_GAP_MS * 1000;         // (one try a second)
                GDict d = right.Duplicate();
                d["tag"] = odd;
                Assert.That(h.CheckPair(d).Get("why"), Is.EqualTo("code"), "a tag " + odd);
                Assert.That(h.Tries, Is.EqualTo(1), "a tag " + odd + " is one wrong try");
                Assert.That(heard.Lines, Is.Empty, "a tag " + odd + " is refused without a sound");
            }
            clock.TicksUs += Lan.WRONG_GAP_MS * 1000;
            Assert.That(h.CheckPair(right).Get("ok"), Is.EqualTo(true), "(the message they are made from pairs)");
            GStr.HexDecode("zz");
            Assert.That(heard.Lines.Count, Is.EqualTo(1), "(a hex_decode that logs is heard: the log's own control)");
        }

        [Test]
        public void ABlockedPlayerCannotPair()
        {
            Lan h = Host(), g = Guest();
            GDict msg = Msg(g.PairMessage(Listed(h), h.Code));
            game.Block(g.Cloud.MyId, "GUEST");
            Assert.That(h.CheckPair(msg.Duplicate()).Get("ok"), Is.EqualTo(false));
            game.Unblock(g.Cloud.MyId);
            Assert.That(h.CheckPair(msg.Duplicate()).Get("ok"), Is.EqualTo(true), "unblocked, the same message pairs");
        }

        [Test]
        public void TooManyWrongCodesChangeTheCodeAndTheOldOneNoLongerPairs()
        {
            Lan h = Host(), g = Guest();
            GDict listed = Listed(h);
            string first = h.Code, wrong = Wrong(first);
            GDict old = Msg(g.PairMessage(listed, first));
            int changes = 0;
            h.CodeChanged += () => changes++;
            h.Tries = 0;
            long now = 100000;
            for (int i = 0; i < Lan.MAX_TRIES; i++)
            {
                now += Lan.WRONG_GAP_MS;
                Assert.That(h.CheckPair(Msg(g.PairMessage(listed, wrong)), now).Get("why"), Is.EqualTo("code"));
            }
            Assert.That(changes, Is.EqualTo(1), "one new code");
            Assert.That(h.Tries, Is.EqualTo(0));
            Assert.That(h.Nonce, Is.Not.EqualTo(listed["nonce"]));
            Assert.That(h.LockUntil, Is.EqualTo(now + Lan.LOCK_MS), "the 21 Dec LAN fixes (main's S3): no try is checked for LOCK_MS");
            Assert.That(h.CheckPair(old, now + Lan.LOCK_MS + 1).Get("why"), Is.EqualTo("code"), "the right old one no longer pairs");
            // For LOCK_MS no try is checked, not even the new code ("locked": Unity only, main says "busy"); once the lock
            // is over the new code pairs.
            List<object> made = g.PairMessage(Listed(h), h.Code);
            Assert.That(h.CheckPair(Msg(made), now + Lan.WRONG_GAP_MS).Get("why"), Is.EqualTo("locked"), "not even the new code");
            Assert.That(h.CheckPair(Msg(made), now + Lan.LOCK_MS - 1).Get("why"), Is.EqualTo("locked"));
            Assert.That(h.Tries, Is.EqualTo(0), "nor counted");
            Assert.That(h.LockLeftS(now), Is.EqualTo(Lan.LOCK_MS / 1000));
            Assert.That(h.LockLeftS(now + Lan.LOCK_MS - 12000), Is.EqualTo(12));
            Assert.That(h.LockLeftS(now + Lan.LOCK_MS - 11999), Is.EqualTo(12), "whole seconds, up");
            Assert.That(h.LockLeftS(now + Lan.LOCK_MS), Is.EqualTo(0));
            Assert.That(h.CheckPair(Msg(made), now + Lan.LOCK_MS).Get("ok"), Is.EqualTo(true), "once the lock is over the new code pairs");
        }

        [Test]
        public void AGuestTakesTheReasonsItKnowsAndAnyOtherAsBusy()
        {
            // main's _on_frame "no" (with "locked" and "version": Unity only): a reason the guest does not know, or none,
            // reads as "busy"
            Lan g = Guest();
            var failed = new List<string>();
            g.PairFailed += failed.Add;
            foreach (string why in new[] { "code", "busy", "declined", "slow", "locked", "version", "later", "port", "LOCKED" })
                g.OnFrame(GStr.Utf8("{\"t\":\"no\",\"why\":\"" + why + "\"}"));
            g.OnFrame(GStr.Utf8("{\"t\":\"no\",\"why\":7}"));
            g.OnFrame(GStr.Utf8("{\"t\":\"no\"}"));
            Assert.That(failed, Is.EqualTo(new[] { "code", "busy", "declined", "slow", "locked", "version", "busy", "busy", "busy", "busy", "busy" }));
        }

        [Test]
        public void AGuestReadsWhichVersionTheHostThatRefusedItHas()
        {
            Lan g = Guest();
            void No(string rest) => g.OnFrame(GStr.Utf8("{\"t\":\"no\"," + rest + "}"));
            No("\"why\":\"version\",\"lw\":103,\"v\":\"1.16.0\"");
            Assert.That(g.RefusedProto, Is.EqualTo(103));
            Assert.That(g.RefusedVersion, Is.EqualTo("1.16.0"));
            No("\"why\":\"version\",\"lw\":\"103\",\"v\":\"<b>\"");
            Assert.That(g.RefusedProto, Is.EqualTo(-1), "no number");
            Assert.That(g.RefusedVersion, Is.EqualTo(""), "no version");
            No("\"why\":\"version\",\"lw\":103,\"v\":\"1.16.0\"");
            No("\"why\":\"code\",\"lw\":103,\"v\":\"1.16.0\"");
            Assert.That(g.RefusedProto, Is.EqualTo(-1), "another reason says nothing of a version");
            Assert.That(g.RefusedVersion, Is.EqualTo(""));
        }

        [Test]
        public void ASecondGuestIsRefusedWhileTheHostIsPaired()
        {
            Lan h = Host(), g = Guest();
            GDict listed = Listed(h);
            List<object> made = g.PairMessage(listed, h.Code);
            GDict r = h.CheckPair(Msg(made));
            Assert.That(r.Get("ok"), Is.EqualTo(true));
            var who = (GDict)r["who"];
            var keys = (List<object>)r["keys"];
            h.Cloud.EnterRoom(new GDict
            {
                ["id"] = who["id"], ["name"] = who["name"], ["bundle"] = who["bundle"], ["room"] = "lan", ["aes"] = keys[0],
                ["mac"] = keys[1],
            });
            g.Cloud.EnterRoom(new GDict
            {
                ["id"] = h.Cloud.MyId, ["name"] = "WIFI WOLF", ["bundle"] = "default", ["room"] = "lan", ["aes"] = RoomKey(made, 0),
                ["mac"] = RoomKey(made, 1),
            });
            Assert.That(h.CheckPair(Msg(g.PairMessage(listed, h.Code))).Get("why"), Is.EqualTo("busy"));
            Assert.That(h.PairedWith(), Is.EqualTo(GV.Str(who["name"])));
            Assert.That(g.PairedWith(), Is.EqualTo("WIFI WOLF"));
        }

        // ---------------------------------------------------------------- the port's own

        [Test]
        public void ADatagramWhoseTypeIsNoTextIsNotTaken()
        {
            // (Godot at the pin: == or != between such a value and a String is a script error, which stops read_beacon,
            // is_seek and check_pair: nothing is taken or answered; main's is_seek checks the types, as the port)
            Lan h = Host(), g = Guest();
            GDict listed = Listed(h);
            GDict msg = Msg(g.PairMessage(listed, h.Code));
            foreach (object t in new object[] { 5.0, true, new List<object> { "host" }, new GDict { ["t"] = "host" } })
            {
                GDict beacon = h.Beacon();
                beacon["t"] = t;
                Assert.That(Lan.ReadBeacon(Bytes(beacon), game).Count, Is.EqualTo(0), "a beacon whose t is " + GodotJson.Stringify(t));
                Assert.That(h.IsSeek(Bytes(new GDict { ["lw"] = Lan.PROTOCOL, ["t"] = t, ["n"] = SOME_N })), Is.False, "a seek whose t is " + GodotJson.Stringify(t));
                GDict d = msg.Duplicate();
                d["t"] = t;
                Assert.That(h.CheckPair(d).Get("why"), Is.EqualTo("bad"), "a pairing message whose t is " + GodotJson.Stringify(t));
                Assert.That(h.IsSeek(Bytes(Seek(t))), Is.False, "a seek whose number is " + GodotJson.Stringify(t));
            }
            Assert.That(h.IsSeek(Bytes(Seek(SOME_N))), Is.True, "a seek with its number");
            Assert.That(h.IsSeek(Bytes(new GDict { ["lw"] = Lan.PROTOCOL, ["t"] = "seek" })), Is.False,
                "a seek without a number (main's is_seek; the pin's took one without an id)");
            Assert.That(Lan.ReadBeacon(null, game).Count, Is.EqualTo(0));
            Assert.That(Lan.ReadBeacon(Array.Empty<byte>(), game).Count, Is.EqualTo(0));
            Assert.That(h.IsSeek(null), Is.False);
            Assert.That(h.IsSeek(Array.Empty<byte>()), Is.False);
            Assert.That(h.CheckPair(new GDict()).Get("why"), Is.EqualTo("bad"));
            Assert.That(h.Tries, Is.EqualTo(0), "none of them counted as a wrong code");
        }

        // ---------------------------------------------------------------- _quiet, _unclosed, _nul_flood (main a685a805)

        /// A log the port's GodotLog writes to (Services' ILog: what the engine would print).
        RecordingLog Heard()
        {
            var heard = new RecordingLog();
            Services.Register<ILog>(heard);
            return heard;
        }

        /// `text` `n` times (String.repeat).
        static string Times(string text, int n)
        {
            var sb = new System.Text.StringBuilder(text.Length * n);
            for (int i = 0; i < n; i++)
                sb.Append(text);
            return sb.ToString();
        }

        /// The best of five times of `read`, in microseconds.
        static long BestUs(Action read)
        {
            long best = long.MaxValue;
            for (int i = 0; i < 5; i++)
            {
                var sw = Stopwatch.StartNew();
                read();
                sw.Stop();
                best = Math.Min(best, sw.Elapsed.Ticks / 10);
            }
            return best;
        }

        [Test]
        public void JunkFromTheNetworkLogsNothingAndIsNotTaken()
        {
            // main's S4 (_quiet): a stranger on the Wi-Fi cannot fill the log, and none of it is taken
            Lan h = Host();
            string beacon = GodotJson.Stringify(h.Beacon());
            string proto = GV.Str(Lan.PROTOCOL);
            var unreadable = new List<byte[]>
            {
                new byte[] { 0x7B, 0xFF, 0xFE, 0x22, 0xC3, 0xA9, 0x7D },                                // not UTF-8
                GStr.Utf8(beacon.Replace("\"t\":\"host\"", "\"t\":\"h\u00f6st\"")),                  // good UTF-8, not ASCII
                new byte[] { 0x7B, 0x22, 0x74, 0x00, 0x22, 0x7D },                                      // a NUL
                GStr.Utf8("{junk"),
                GStr.Utf8(new string('[', 3000) + new string(']', 3000)),
                GStr.Utf8("{\"lw\":1e999,\"t\":\"host\"}"),                     // the engine warns of such numbers as it reads them
                GStr.Utf8("{\"lw\":-1e-999,\"t\":\"seek\"}"),
                GStr.Utf8("{\"lw\":1" + new string('0', 600) + ",\"t\":\"seek\"}"),
                new byte[] { 0x7B },
                // the escape \u0000: the engine prints a line for each one it reads (a value, a key, at any depth)
                GStr.Utf8("{\"lw\":" + proto + ",\"t\":\"seek\",\"n\":\"" + SOME_N + "\",\"v\":\"\\u0000\"}"),   // a seek otherwise right
                GStr.Utf8("{\"lw\":" + proto + ",\"t\":\"seek\",\"n\":\"" + Times("\\u0000", 38) + "\"}"),  // as long as a seek may be
                GStr.Utf8(beacon.Replace("\"t\":\"host\"", "\"t\":\"host\",\"x\":\"\\u0000\"")),            // a beacon otherwise right
                GStr.Utf8("{\"\\u0000\":1}"),
                GStr.Utf8(new string('[', 500) + "\"\\u0000\"" + new string(']', 500)),
            };
            // JSON (or nearly) that is no message of this game: nothing of it is taken
            var odd = new List<byte[]>
            {
                GStr.Utf8(Times("{\"a\":", 600) + "1" + new string('}', 600)),
                GStr.Utf8("{\"t\":\"\\ud800\"}"),
                GStr.Utf8("{\"t\":\"\\x\"}"),
                GStr.Utf8("{\"lw\":" + proto + ",\"t\":7,\"n\":[1,{\"x\":null}]}"),
                GStr.Utf8("{\"lw\":" + proto + ",\"t\":\"pair\",\"id\":5,\"caps\":{}}"),
            };
            Assert.That(Lan.ReadBeacon(GStr.Utf8(beacon), game).Count, Is.GreaterThan(0), "(the beacon they are made from is taken)");
            RecordingLog heard = Heard();
            var junk = new List<byte[]>(unreadable);
            junk.AddRange(odd);
            var taken = new List<int>();
            for (int i = 0; i < junk.Count; i++)
            {
                byte[] pkt = junk[i];
                if (Lan.ReadBeacon(pkt, game).Count > 0 || h.IsSeek(pkt) || h.OtherSeek(pkt) > 0
                    || GV.Truthy(h.CheckPairFrame(pkt).Get("ok", false)))
                    taken.Add(i);
            }
            var read = new List<int>();
            for (int i = 0; i < unreadable.Count; i++)
            {
                if (Lan.ReadJson(unreadable[i]).Count > 0)
                    read.Add(i);
            }
            // near the escape \u0000 but not it: an escaped backslash before u0000 (text), other \u escapes, a surrogate
            // pair; each one reads, without a sound
            GDict near = Lan.ReadJson(GStr.Utf8("{\"a\":\"\\\\u0000\",\"b\":\"\\u0001\\u0010\\u0100\\u1000\",\"c\":\"u0000\\u0041\\ud83d\\ude00\","
                + "\"d\":\"\\\\\\\\u0000\"}"));
            Assert.That(heard.Lines, Is.Empty, "junk from the network logs nothing");
            Assert.That(taken, Is.Empty, "and is not taken");
            Assert.That(read, Is.Empty, "and the unreadable is not read");
            GodotJson.ParseString("{junk");
            Assert.That(heard.Lines.Count, Is.EqualTo(1), "(a parse that logs is heard: the log's own control)");
            Assert.That(Lan.ReadJson(GStr.Utf8("{\"lw\":4,\"n\":\"1e999\",\"t\":\"seek\"}")).Get("n"), Is.EqualTo("1e999"),
                "a string with any digits still reads");
            Assert.That(Lan.ReadJson(GStr.Utf8("{\"a\":-12.5e+10,\"b\":\"0123456789012345678901234567890123\"}")).Count, Is.EqualTo(2),
                "plain numbers still read");
            Assert.That(near.Get("a"), Is.EqualTo("\\u0000"), "an escaped backslash before u0000 is text");
            Assert.That(near.Get("d"), Is.EqualTo("\\\\u0000"));
            Assert.That(near.Get("c"), Is.EqualTo("u0000A" + char.ConvertFromUtf32(0x1F600)));
            Assert.That(near.Get("b"), Is.EqualTo("\u0001\u0010\u0100\u1000"));
            Assert.That(near.Count, Is.EqualTo(4), GodotJson.Stringify(near));
        }

        [Test]
        public void AFrameWhoseStringNeverClosesIsDroppedQuietlyAndFast()
        {
            // main's _unclosed: a frame as long as a pairing frame may be, its string never closed and full of escaped
            // quotes, is dropped without a sound and as fast as the same frame with its string closed
            byte[] unclosed = GStr.Utf8("{\"" + Times("\\\"", 2047));
            byte[] closed = GStr.Utf8("{\"" + Times("\\\"", 2045) + "\":1}");
            Assert.That(unclosed.Length, Is.EqualTo(Cloud.MAX_MESSAGE));
            Assert.That(closed.Length, Is.EqualTo(Cloud.MAX_MESSAGE));
            RecordingLog heard = Heard();
            bool dropped = true, read = true;
            long slow = BestUs(() => dropped = Lan.ReadJson(unclosed).IsEmpty() && dropped);
            long fast = BestUs(() => read = Lan.ReadJson(closed).Count == 1 && read);
            Assert.That(dropped, Is.True, "the frame whose string never closes is dropped");
            Assert.That(read, Is.True, "the same one closed reads");
            Assert.That(heard.Lines, Is.Empty, "without a sound");
            Assert.That(slow, Is.LessThanOrEqualTo(8 * fast + 2000), "as fast as the closed one (" + slow + " us, closed " + fast + " us)");
        }

        [Test]
        public void TheNumberCheckAnswersAsMains()
        {
            // main's _unclosed: digits in a string are no number, an escaped quote ends no string, an escaped backslash
            // before a quote does, the signs right after an e are not its digits, a number has at most 24 characters and
            // two exponent digits; the escape \u0000 is dropped wherever a string holds it (a key too), an escaped
            // backslash before u0000 is text, and a \u cut short or a backslash outside a string is left to the parse
            var answers = new Dictionary<string, bool>
            {
                ["{\"lw\":4,\"t\":\"seek\",\"n\":\"1e999\"}"] = true,
                ["{\"lw\":1e999}"] = false,
                ["{\"a\":\"x\\\",1e999\"}"] = true,
                ["{\"a\":\"x\\\\\",\"b\":1e999}"] = false,
                ["{\"a\":-12.5e+10,\"b\":1E-02,\"c\":1e+-+99}"] = true,
                ["{\"a\":1e+100}"] = false,
                ["{\"a\":1e5e5}"] = false,
                ["{\"a\":" + new string('1', 24) + "}"] = true,
                ["{\"a\":" + new string('1', 25) + "}"] = false,
                ["{\"a\":true,\"b\":false,\"c\":null}"] = true,
                ["{\"a\":\"\\u0000\"}"] = false,
                ["{\"\\u0000\":1}"] = false,
                ["{\"a\":\"x\\u00000\"}"] = false,
                ["{\"a\":\"\\\\\\u0000\"}"] = false,
                ["{\"a\":\"\\\\u0000\"}"] = true,
                ["{\"a\":\"u0000\",\"b\":\"\\u0001\\u0010\\u0100\\u1000\\ud800\"}"] = true,
                ["{\"a\":\"\\u000\"}"] = true,
                ["{\"a\":1}\\u0000"] = true,
            };
            var wrong = new List<string>();
            foreach (var a in answers)
            {
                if (Lan.NumbersTame(GStr.Utf8(a.Key)) != a.Value)
                    wrong.Add(a.Key);
            }
            Assert.That(wrong, Is.Empty);
        }

        [Test]
        public void ADatagramFullOfNulEscapesIsDroppedQuietlyAndFast()
        {
            // main's _nul_flood: a datagram as long as a beacon may be, full of the escape \u0000 (the engine prints a
            // line for each: 232 for this one), is dropped without a sound before the parse, about as fast as the same
            // datagram with \u0041 (A) in place of each escape, which reads
            byte[] flood = GStr.Utf8("{\"t\":\"" + Times("\\u0000", 232) + "\"}");
            byte[] plain = GStr.Utf8("{\"t\":\"" + Times("\\u0041", 232) + "\"}");
            Assert.That(flood.Length, Is.EqualTo(Lan.MAX_DATAGRAM));
            Assert.That(plain.Length, Is.EqualTo(Lan.MAX_DATAGRAM));
            Lan h = Host(), g = Guest();
            RecordingLog heard = Heard();
            bool dropped = true, read = true;
            long slow = BestUs(() => dropped = Lan.ReadJson(flood).IsEmpty() && dropped);
            long fast = BestUs(() => read = GV.Str(Lan.ReadJson(plain).Get("t")) == new string('A', 232) && read);
            dropped = Lan.ReadBeacon(flood, game).IsEmpty() && !h.IsSeek(flood) && !GV.Truthy(h.CheckPairFrame(flood)["ok"]) && dropped;
            // (and as the host's answer on a guest's connection: _on_frame reads it quietly too, and takes no "ok")
            g.OnFrame(flood);
            g.OnFrame(GStr.Utf8("{\"t\":\"ok\",\"x\":\"\\u0000\"}"));
            Assert.That(g.Ok, Is.False, "a guest takes no answer of them");
            g.OnFrame(GStr.Utf8("{\"t\":\"ok\"}"));
            Assert.That(g.Ok, Is.True, "(the same answer without the escape is taken)");
            Assert.That(dropped, Is.True, "the datagram of \\u0000 escapes is dropped");
            Assert.That(read, Is.True, "the one of \\u0041 reads");
            Assert.That(heard.Lines, Is.Empty, "without a sound");
            Assert.That(slow, Is.LessThanOrEqualTo(8 * fast + 2000), "as fast as the plain one (" + slow + " us, that one " + fast + " us)");
        }

        [Test]
        public void APairingMessageForAHostWhoseKeyDoesNotLoadIsNothing()
        {
            Lan g = Guest();
            Assert.That(g.PairMessage(new GDict { ["pk"] = "not a key", ["id"] = "x", ["nonce"] = "y" }, "1234"), Is.Empty);
        }

        [Test]
        public void ANewCodeComesWithANewNonceAndItsTriesCountedAgain()
        {
            Lan h = Host();
            string nonce = h.Nonce;
            int changes = 0;
            h.CodeChanged += () => changes++;
            h.Tries = 3;
            h.ShowNewCode();
            Assert.That(changes, Is.EqualTo(1));
            Assert.That(h.Tries, Is.EqualTo(0));
            Assert.That(GStr.Length(h.Code), Is.EqualTo(Lan.CODE_DIGITS));
            Assert.That(GStr.Length(h.Nonce), Is.EqualTo(32));
            Assert.That(GStr.HexDecode(h.Nonce).Length, Is.EqualTo(16));
            Assert.That(h.Nonce, Is.Not.EqualTo(nonce));
        }

        [Test]
        public void TheIdentityIsTheOnlineModes()
        {
            var online = new Cloud(null, clock, files, game, null, log);
            online.UseKey(LanGolden.Key("key2_private"));
            var lan = new Lan(null, clock, files, game, null, log, () => online);
            Assert.That(lan.Identity(), Is.True);
            Assert.That(lan.Cloud.MyId, Is.EqualTo(online.MyId));
            Assert.That(lan.Cloud.PkPem, Is.EqualTo(online.PkPem));
            var alone = new Lan(null, clock, files, game, null, log, null);
            Assert.That(alone.Identity(), Is.False, "no online Cloud: no key");
            var nobody = new Lan(null, clock, files, game, null, log, () => null);
            Assert.That(nobody.Identity(), Is.False);
            Lan keyed = NewLan("key1_private");
            Assert.That(keyed.Identity(), Is.True, "a key of its own is kept");
        }

        [Test]
        public void ItIsOfflineUntilAPairingConnects()
        {
            var lan = new Lan(null, clock, files, game, null, log, null);
            lan.Ready();
            Assert.That(lan.Cloud.Status, Is.EqualTo("offline"));
            Assert.That(lan.Role, Is.EqualTo(""));
            Assert.That(lan.GettingReady(), Is.False);
            Assert.That(lan.PairedWith(), Is.EqualTo(""));
            Assert.That(lan.DestPorts, Is.EqualTo(new List<long> { Lan.DISCOVERY_PORT }));
            Assert.That(lan.ListenPort, Is.EqualTo(Lan.DISCOVERY_PORT));
            Assert.That(lan.GamePort, Is.EqualTo(Lan.GAME_PORT));
            lan.Want = "host";
            Assert.That(lan.GettingReady(), Is.True);
            Assert.Throws<ArgumentNullException>(() => new Lan(null, clock, files, null, null, log, null));
        }

        [Test]
        public void AFrameIsTwoLengthBytesThenTheJson()
        {
            Lan lan = NewLan(null);
            var tcp = new RecordingTcp();
            lan.FrameTo(tcp, new GDict { ["t"] = "ok" });
            Assert.That(tcp.Put[0], Is.EqualTo(new byte[] { 0, 10 }.Concat(GStr.Utf8("{\"t\":\"ok\"}"))));
            Assert.That(Lan.Frame(Array.Empty<byte>()), Is.EqualTo(new byte[] { 0, 0 }));
            byte[] big = Lan.Frame(new byte[0x1FF]);
            Assert.That(big[0], Is.EqualTo(0x01));
            Assert.That(big[1], Is.EqualTo(0xFF));
            Assert.That(big.Length, Is.EqualTo(0x201));
            byte[] over = Lan.Frame(new byte[70000]);       // (Godot keeps the length's low 16 bits: 70000 & 0xFFFF)
            Assert.That(over[0], Is.EqualTo(70000 >> 8 & 0xFF));
            Assert.That(over[1], Is.EqualTo(70000 & 0xFF));
        }

        [Test]
        public void TheLocalMatchKeepsTheOldWaits()
        {
            Lan lan = NewLan(null);
            Assert.That(lan.GraceMs(), Is.EqualTo(Cloud.SILENCE_MS));
            Assert.That(lan.SelfGraceMs(), Is.EqualTo(Cloud.AWAY_MS));
            Assert.That(lan.SelfGraceMs(), Is.EqualTo(lan.GraceMs() - (Cloud.AWAY_GRACE_MS - Cloud.SELF_GRACE_MS)),
                "cloud.gd's self_grace_ms over the Lan's grace_ms");
            Assert.That(lan.ResumeAllowed(), Is.False);
            Assert.That(lan.DirectAllowed(), Is.False);
            Assert.That(lan.LinkTag(), Is.EqualTo("LOCAL"));
        }

        [Test]
        public void TheLansCloudLeavesTheOnlineMatchsSessionFileAlone()
        {
            // A session file the online Cloud reads (one cloud.gd's own _save_resume wrote: Goldens/Relay), on the phone
            // whose key the Lan uses: lan.gd's resume_allowed() is false on the Lan itself, so its load_resume and
            // try_resume never open, quarantine or remove the file.
            GoldenLine written = RelayGolden.SessionCases("load").Find(c => c.Get("json_hex") != "" && !RelayGolden.Bool(c, "roster"));
            Assert.That(written, Is.Not.Null, "session_file.txt has a file that reads");
            byte[] bytes = GStr.FromBase64(written.Get("file_b64"));
            string path = Cloud.ResumePath();
            files.Files[path] = bytes;
            var online = new Cloud(null, clock, files, game, null, log);
            online.UseKey(RelayGolden.Key((int)RelayGolden.Long(written, "key")));
            var lan = new Lan(null, clock, files, game, null, log, () => online);
            Assert.That(lan.Identity(), Is.True, "the online mode's key");
            Assert.That(lan.Cloud.ResumeAllowed(), Is.False, "the Lan's own Cloud answers as the Lan");
            Assert.That(lan.Cloud.LoadResume().Count, Is.EqualTo(0), "load_resume: {}");
            Assert.That(lan.Cloud.TryResume(), Is.False, "try_resume: nothing to rejoin");
            Assert.That(files.Files[path], Is.EqualTo(bytes), "the file as it was");
            Assert.That(files.Ops, Has.None.Contains(path), "nothing copied, written or removed");
            Assert.That(CarryOver.Lines(), Is.Empty, "no error to show");
            Assert.That(online.ResumeAllowed(), Is.True, "the online Cloud's answer is cloud.gd's");
            Assert.That(online.LoadResume().Count, Is.GreaterThan(0), "and the online Cloud reads that same file");
        }

        [Test]
        public void TheLansFrameRunsItsCloudsDeferredCallsFirst()
        {
            // lan.gd's _process replaces Cloud's, but call_deferred is the engine's queue: what the Lan's Cloud deferred
            // runs at the start of the Lan's next frame, in order, with what those calls defer meanwhile.
            Lan lan = NewLan(null);
            var ran = new List<string>();
            lan.Cloud.CallDeferred(() => ran.Add("first"));
            lan.Cloud.CallDeferred(() =>
            {
                ran.Add("second");
                lan.Cloud.CallDeferred(() => ran.Add("deferred by the second"));
            });
            Assert.That(ran, Is.Empty, "not before the Lan's next frame");
            lan.Process(0.016);
            Assert.That(ran, Is.EqualTo(new[] { "first", "second", "deferred by the second" }));
            lan.Process(0.016);
            Assert.That(ran.Count, Is.EqualTo(3), "each one once");
        }
    }

    static class BytesExtensions
    {
        internal static byte[] Concat(this byte[] a, byte[] b)
        {
            var all = new byte[a.Length + b.Length];
            Buffer.BlockCopy(a, 0, all, 0, a.Length);
            Buffer.BlockCopy(b, 0, all, a.Length, b.Length);
            return all;
        }
    }
}
