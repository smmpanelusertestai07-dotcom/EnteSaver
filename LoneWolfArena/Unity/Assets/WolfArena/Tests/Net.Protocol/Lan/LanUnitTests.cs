// The lan lane, STEP 1: tests/lan_unit_check.gd (main b2353d6) as NUnit tests of the port, its checks up to "a second
// guest is refused while the host is paired" (the room on top of the pairing, its tampered and replayed messages and the
// drop rules a match keeps: LanRoomTests, STEP 2): the pairing code, the discovery packets (a host's beacon
// checked field by field, a guest's question), pairing (the right code gives both phones the same room keys; a wrong
// code, a changed field, someone else's key or signature, an old nonce, a blocked player and a second guest are
// refused; too many wrong codes change the code). Godot makes two new RSA keys for them; here the golden test keys
// (Goldens/Crypto, key1 the host's, key2 the guest's) stand in, which changes nothing the checks look at.
// Then what only the port has: the packets whose "t" or "id" Godot's == stops on (a script error there, a type check
// here), the identity taken from the online Cloud, the node's _ready, the frame's length bytes, the waits.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Net.Protocol.Tests.Relay;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.LanPlay
{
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
        }

        [Test]
        public void ABadBeaconIsDropped()
        {
            Lan h = Host();
            var bad = new Dictionary<string, KeyValuePair<string, object>>
            {
                ["another id than its key's"] = new KeyValuePair<string, object>("id", "0123456789abcdef0123456789abcdef"),
                ["another protocol"] = new KeyValuePair<string, object>("lw", Lan.PROTOCOL + 1),
                ["a port that is no game port"] = new KeyValuePair<string, object>("port", 80L),
                ["a port that is text"] = new KeyValuePair<string, object>("port", "47791"),
                ["a short nonce"] = new KeyValuePair<string, object>("nonce", "abc"),
                ["a key too long"] = new KeyValuePair<string, object>("pk", new string('X', 1300)),
                ["not a beacon"] = new KeyValuePair<string, object>("t", "seek"),
            };
            foreach (var what in bad)
            {
                GDict d = h.Beacon();
                d[what.Value.Key] = what.Value.Value;
                Assert.That(Lan.ReadBeacon(Bytes(d), game).Count, Is.EqualTo(0), "a beacon with " + what.Key + " is dropped");
            }
        }

        [Test]
        public void ABeaconsNameIsCleanedAndAnUnknownOutfitIsTheDefault()
        {
            Lan h = Host();
            GDict odd = h.Beacon();
            odd["name"] = "<b>W|O\nLF</b>";
            odd["bundle"] = "no such outfit";
            GDict ob = Lan.ReadBeacon(Bytes(odd), game);
            Assert.That(ob.Count, Is.GreaterThan(0));
            Assert.That(GV.Str(ob["name"]).Contains("<"), Is.False, GV.Str(ob["name"]));
            Assert.That(GV.Str(ob["name"]).Contains("|"), Is.False, GV.Str(ob["name"]));
            Assert.That(ob["bundle"], Is.EqualTo("default"));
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

        [Test]
        public void AGuestsQuestionIsAnsweredNotThisPhonesOwnOrAnotherProtocols()
        {
            Lan h = Host();
            Assert.That(h.IsSeek(Bytes(new GDict { ["lw"] = Lan.PROTOCOL, ["t"] = "seek", ["id"] = "someone" })), Is.True);
            Assert.That(h.IsSeek(Bytes(new GDict { ["lw"] = Lan.PROTOCOL, ["t"] = "seek", ["id"] = h.Cloud.MyId })), Is.False, "its own");
            Assert.That(h.IsSeek(Bytes(new GDict { ["lw"] = 1L, ["t"] = "seek", ["id"] = "someone" })), Is.False, "another protocol");
            Assert.That(h.IsSeek(new byte[] { 0x7B }), Is.False, "a lone brace");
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
                ["nonce"] = new string('0', 32),
            };
            foreach (string k in changed.Keys())
            {
                GDict d = msg.Duplicate();
                d[k] = changed[k];
                Assert.That(h.CheckPair(d).Get("ok"), Is.EqualTo(false), "a pairing message with a changed " + k + " is refused");
            }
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
            for (int i = 0; i < Lan.MAX_TRIES; i++)
                h.CheckPair(Msg(g.PairMessage(listed, wrong)));
            Assert.That(changes, Is.EqualTo(1), "one new code");
            Assert.That(h.Tries, Is.EqualTo(0));
            Assert.That(h.Nonce, Is.Not.EqualTo(listed["nonce"]));
            Assert.That(h.CheckPair(old).Get("why"), Is.EqualTo("code"), "the right old one no longer pairs");
            // A new pairing with the new code works.
            List<object> made = g.PairMessage(Listed(h), h.Code);
            Assert.That(h.CheckPair(Msg(made)).Get("ok"), Is.EqualTo(true), "a new pairing with the new code works");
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
            // (Godot: == or != between such a value and a String is a script error, which stops read_beacon, is_seek and
            // check_pair: nothing is taken or answered)
            Lan h = Host(), g = Guest();
            GDict listed = Listed(h);
            GDict msg = Msg(g.PairMessage(listed, h.Code));
            foreach (object t in new object[] { 5.0, true, new List<object> { "host" }, new GDict { ["t"] = "host" } })
            {
                GDict beacon = h.Beacon();
                beacon["t"] = t;
                Assert.That(Lan.ReadBeacon(Bytes(beacon), game).Count, Is.EqualTo(0), "a beacon whose t is " + GodotJson.Stringify(t));
                Assert.That(h.IsSeek(Bytes(new GDict { ["lw"] = Lan.PROTOCOL, ["t"] = t })), Is.False, "a seek whose t is " + GodotJson.Stringify(t));
                GDict d = msg.Duplicate();
                d["t"] = t;
                Assert.That(h.CheckPair(d).Get("why"), Is.EqualTo("bad"), "a pairing message whose t is " + GodotJson.Stringify(t));
                Assert.That(h.IsSeek(Bytes(new GDict { ["lw"] = Lan.PROTOCOL, ["t"] = "seek", ["id"] = t })), Is.False, "a seek whose id is " + GodotJson.Stringify(t));
            }
            Assert.That(h.IsSeek(Bytes(new GDict { ["lw"] = Lan.PROTOCOL, ["t"] = "seek" })), Is.True, "a seek without an id (null != my_id)");
            Assert.That(Lan.ReadBeacon(null, game).Count, Is.EqualTo(0));
            Assert.That(Lan.ReadBeacon(Array.Empty<byte>(), game).Count, Is.EqualTo(0));
            Assert.That(h.IsSeek(null), Is.False);
            Assert.That(h.IsSeek(Array.Empty<byte>()), Is.False);
            Assert.That(h.CheckPair(new GDict()).Get("why"), Is.EqualTo("bad"));
            Assert.That(h.Tries, Is.EqualTo(0), "none of them counted as a wrong code");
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
