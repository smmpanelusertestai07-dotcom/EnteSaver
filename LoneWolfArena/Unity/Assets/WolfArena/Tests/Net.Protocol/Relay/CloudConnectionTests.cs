// Relay lane, STEP 2c: Cloud.Connection, cloud.gd's connection at the pin 19eeff1 (start_lobby, stop_lobby,
// friend_code, _connect, login_ready, retry_delay, _link_failed, _link_reset, _on_refused, closed_as_refused,
// refusal, offline_line, _reconnect, _check_away and the away rules, match_seed, load_stall, _tick_invites,
// _notification, _process, _tick_room) and the login of Cloud.Mqtt (relay_text, relay_password, connect_packet,
// _send_connect, echo_overdue), held to:
//   Godot's own answers: Goldens/Relay/relay_login.txt (make_relay_login.gd), CloudConnectionGoldenTests;
//   relay_unit.gd's cases (the login half of _login, _start_order, _refused, _backoff), run_tests.gd's (the away
//     rules, the accepted challenge's wait, the keep-alives) and net_security_unit.gd's (the invite timeouts), frame
//     by frame on a FakeWebSocketPeer and a FakeClock: CloudConnectionTests; cloud_check.gd's start (the lobby
//     against the checks' relay: LW_MQTT_URL) with the environment's switches: CloudConnectionEnvTests;
//   THE NODE CHECK (PLAN 7 kind 8): the CONNECTs a frame of this code made (Goldens/Relay/from_unity/
//     relay_login.txt, CloudConnectionGoldenMaker) pass the relay's own code: its MQTT parser (mqtt.js split and
//     parseConnect) and its login (hub.js's Hub login: taken on the server's clock, refused on the phone's 13 h
//     off), with the server's verifySig over relayText (Goldens/Relay/check_relay_login.mjs, run by node; its
//     answers: from_unity/relay_login_node.txt).
// Written before STEP 2d ported the parser and _flush (Cloud.Mqtt.cs, CloudMqttTests): a test that needs the phone
// online sets _connected and _up_ms as a CONNACK does (RelayRig.Online: what _on_connack asks for again is
// CloudMqttTests'), and the tests read the wire and the queue together (RelayRig.Packets: what _flush put on the wire,
// then what the pace still holds). The lobby's announce, cards and rooms (the social lane's) are stubs meanwhile: no
// test counts their packets.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.Relay
{
    /// A Cloud as RegisterNet makes it, on fakes: the tick clock at 1000 s, the wall clock at FakeClock's (5 Dec 2025),
    /// the game's server's hello answered (HelloOk) unless the test says otherwise, Godot's randf() fixed at R (0.5:
    /// retry_delay's middle, no jitter) and golden test key n as this phone's key (0: none yet). Its sockets come
    /// straight from the FakeNetFactory, as in a build with ServerConfig.LiveWrites on (Godot's connection, which the
    /// tests hold), unless liveWrites is given: then through the LiveRelayGate RegisterNet puts between them (PLAN 2.6).
    internal sealed class RelayRig
    {
        internal readonly FakeClock Clock = new FakeClock { TicksUs = 1000L * 1000 * 1000 };
        internal readonly FakeNetFactory Net = new FakeNetFactory();
        internal readonly FakeServerLink Server = new FakeServerLink { HelloOk = true };
        internal readonly RecordingLog Log = new RecordingLog();
        internal readonly MemoryFileStore Files = new MemoryFileStore();
        internal readonly Cloud C;
        internal double R = 0.5;

        internal RelayRig(int key = 1, bool? liveWrites = null)
        {
            INetFactory net = liveWrites.HasValue ? new LiveRelayGate(Net, liveWrites.Value, Log) : (INetFactory)Net;
            C = new Cloud(net, Clock, Files, null, Server, Log);
            C.randf = () => R;
            if (key > 0)
                C.UseKey(RelayGolden.Key(key));
        }

        /// Time.get_ticks_msec() now.
        internal long Now => Clock.TicksMs;

        /// The socket made last (null: none yet): Cloud's, or the one under its gate's.
        internal FakeWebSocketPeer Ws => Net.Last;

        /// One frame: the tick clock moves on by delta, then _process(delta).
        internal void Frame(double delta = 0.016)
        {
            Clock.TicksUs += (long)Math.Round(delta * 1000000.0);
            C.Process(delta);
        }

        /// Frames of `delta` until `done`, at most `most` of them (the test fails past that); how many it took.
        internal int FramesUntil(Func<bool> done, double delta, int most)
        {
            for (int n = 1; n <= most; n++)
            {
                Frame(delta);
                if (done())
                    return n;
            }
            Assert.Fail("not after " + most + " frames of " + delta.ToString(CultureInfo.InvariantCulture) + " s");
            return -1;
        }

        /// The lobby started (start_lobby: the server's hello answered, so the link opens at once), the socket
        /// open, and one frame: the CONNECT goes out.
        internal FakeWebSocketPeer Open()
        {
            C.StartLobby();
            Assert.That(C.Ws, Is.Not.Null, "start_lobby opened a link");
            FakeWebSocketPeer ws = Net.Last;
            ws.State = WsState.Open;
            Frame();
            Assert.That(C.SentConnect, Is.True, "the CONNECT went out");
            return ws;
        }

        /// ... and taken by the relay: _connected and _up_ms set as its CONNACK 0 sets them, without what _on_connack
        /// asks for again (CloudMqttTests gives the parser a real CONNACK).
        internal FakeWebSocketPeer Online()
        {
            FakeWebSocketPeer ws = Open();
            C.Connected = true;
            C.UpMs = Now;
            C.Status = "online";
            return ws;
        }

        /// Every MQTT packet Cloud sent on its last socket, in order: the WebSocket messages on the wire, each split
        /// into its packets, then what waits in the queue (_out_q: what the pace holds for _flush).
        internal List<byte[]> Packets()
        {
            var all = new List<byte[]>();
            if (Net.Last != null)
            {
                foreach (byte[] msg in Net.Last.Sent)
                    all.AddRange(Mqtt.Split(msg));
            }
            all.AddRange(C.OutQ);
            return all;
        }

        /// The CONNECTs among them.
        internal List<Mqtt.Connect> Connects()
        {
            var found = new List<Mqtt.Connect>();
            foreach (byte[] p in Packets())
            {
                if (p[0] == 0x10)
                    found.Add(Mqtt.ReadConnect(p));
            }
            return found;
        }
    }

    /// MQTT 3.1.1 as the tests read what Cloud sends.
    internal static class Mqtt
    {
        /// A CONNECT's fields (relay_unit.gd's _read_connect: protocol, level, flags, keep-alive, client id, user,
        /// password).
        internal sealed class Connect
        {
            internal string Protocol, ClientId, User, Password;
            internal int Level, Flags, KeepAlive;
        }

        /// The packets of one WebSocket message: each a first byte, the length of the rest (7 bits a byte, the low
        /// ones first, the top bit set while more follow) and the rest.
        internal static List<byte[]> Split(byte[] msg)
        {
            var packets = new List<byte[]>();
            int at = 0;
            while (at < msg.Length)
            {
                int i = at + 1;
                int length = Length(msg, ref i);
                Assert.That(i + length, Is.LessThanOrEqualTo(msg.Length), "a packet cut short");
                var p = new byte[i + length - at];
                Buffer.BlockCopy(msg, at, p, 0, p.Length);
                packets.Add(p);
                at = i + length;
            }
            return packets;
        }

        /// A CONNECT's fields, its length and the end of its last string checked.
        internal static Connect ReadConnect(byte[] p)
        {
            Assert.That(p[0], Is.EqualTo(0x10), "a CONNECT");
            int o = 1;
            int length = Length(p, ref o);
            Assert.That(length, Is.EqualTo(p.Length - o), "the CONNECT's length");
            var f = new Connect { Protocol = Text(p, ref o) };
            f.Level = p[o];
            f.Flags = p[o + 1];
            f.KeepAlive = (p[o + 2] << 8) | p[o + 3];
            o += 4;
            f.ClientId = Text(p, ref o);
            f.User = Text(p, ref o);
            f.Password = Text(p, ref o);
            Assert.That(o, Is.EqualTo(p.Length), "nothing after the password");
            return f;
        }

        /// The CONNECT p with another client id of the same length in place of its own, its other bytes as they are.
        internal static byte[] WithClientId(byte[] p, string clientId)
        {
            int o = 1;
            Length(p, ref o);
            Text(p, ref o);             // "MQTT"
            o += 4;                     // the level, the flags, the keep-alive
            int n = (p[o] << 8) | p[o + 1];
            byte[] id = Encoding.UTF8.GetBytes(clientId);
            Assert.That(id.Length, Is.EqualTo(n), "a client id of the same length");
            var copy = (byte[])p.Clone();
            Buffer.BlockCopy(id, 0, copy, o + 2, n);
            return copy;
        }

        static int Length(byte[] p, ref int i)
        {
            int length = 0, shift = 0;
            while (true)
            {
                Assert.That(i, Is.LessThan(p.Length), "a packet's length cut short");
                byte b = p[i++];
                length |= (b & 0x7F) << shift;
                shift += 7;
                if ((b & 0x80) == 0)
                    return length;
            }
        }

        static string Text(byte[] p, ref int o)
        {
            int n = (p[o] << 8) | p[o + 1];
            string s = Encoding.UTF8.GetString(p, o + 2, n);
            o += 2 + n;
            return s;
        }
    }

    /// The login of golden key n as a frame of this code makes it: the phone's clock at FakeClock's (5 Dec 2025,
    /// 16:00 UTC), 13 h behind the game's server's (IServerLink.ServerOffset: past the relay's CLOCK_SLACK of 12 h,
    /// so only the server's clock gets this phone in), the CONNECT of the link's first open frame. One line of
    /// from_unity/relay_login.txt (CloudConnectionGoldenMaker), which check_relay_login.mjs reads: what this code put
    /// in the CONNECT (user, password and its time), and the CONNECT's bytes as it sent them (connect, in hex).
    internal static class FrameLogin
    {
        internal const long OffsetMs = 13L * 3600 * 1000;

        internal static string Line(int n)
        {
            var r = new RelayRig(n);
            r.Server.ServerOffset = OffsetMs;
            r.Open();
            byte[] connect = null;
            foreach (byte[] p in r.Packets())
            {
                if (p[0] != 0x10)
                    continue;
                Assert.That(connect, Is.Null, "one CONNECT");
                connect = p;
            }
            Assert.That(connect, Is.Not.Null, "a CONNECT");
            Mqtt.Connect sent = Mqtt.ReadConnect(connect);
            string pw = sent.Password;
            long ts = long.Parse(pw.Substring(0, pw.IndexOf('.')), NumberStyles.None, CultureInfo.InvariantCulture);
            return "login\tkey=" + RelayGolden.Number(n) + "\tuser=" + sent.User + "\tphone_ms=" + RelayGolden.Number(r.C.UnixMs())
                   + "\toffset_ms=" + RelayGolden.Number(OffsetMs) + "\tts=" + RelayGolden.Number(ts) + "\tpassword=" + pw
                   + "\tconnect=" + RelayGolden.HexOf(connect);
        }
    }

    // ==================================================================================================================
    // Godot's answers (relay_login.txt) and the node check's: plain .NET and files under Goldens/ only (core's
    // IL2CPP golden runner runs this suite on the phone, in de-DE).

    [Category("Golden")]
    public class CloudConnectionGoldenTests
    {
        static string Say(GoldenLine c)
        {
            var parts = new List<string>();
            foreach (KeyValuePair<string, string> f in c.Fields)
                parts.Add(f.Key + "=" + f.Value);
            return c.Kind + " " + string.Join(" ", parts);
        }

        [Test]
        public void TheGoldenIsGodotsAtThePin()
        {
            GoldenLine meta = RelayGolden.LoginCases("meta")[0];
            Assert.That(meta.Get("pin"), Is.EqualTo(RelayGolden.Pin));
            Assert.That(meta.Get("relay_url_const"), Is.EqualTo(Cloud.RELAY_URL), "RELAY_URL: the relay this build talks to");
        }

        /// relay_unit.gd _login: "the relay's login signs its own text (server/relay relayText)".
        [Test]
        public void TheLoginSignsTheRelaysOwnText()
        {
            Assert.That(Cloud.RelayText(1796400000123),
                Is.EqualTo("WA1\nRELAY\n/mqtt\n1796400000123\ne3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855"),
                "the relay's login signs its own text (server/relay relayText)");
            foreach (GoldenLine c in RelayGolden.LoginCases("relay_text"))
                Assert.That(Cloud.RelayText(RelayGolden.Long(c, "ts")), Is.EqualTo(RelayGolden.TextOf(c, "text_hex")), Say(c));
        }

        /// relay_unit.gd _login: "the password is <ms>.<signature> and verifies with the player's public key", "... for
        /// its own time only"; and it is Godot's password byte for byte (PKCS#1 v1.5 signs the same text the same).
        [Test]
        public void ThePasswordIsGodotsAndVerifiesForItsOwnTimeOnly()
        {
            foreach (GoldenLine c in RelayGolden.LoginCases("relay_password"))
            {
                int n = (int)RelayGolden.Long(c, "key");
                long ts = RelayGolden.Long(c, "ts");
                string pw = Cloud.RelayPassword(ts, RelayGolden.Key(n));
                Assert.That(pw, Is.EqualTo(c.Get("password")), Say(c) + ": Godot's password");
                int dot = pw.IndexOf('.');
                Assert.That(pw.Substring(0, dot), Is.EqualTo(RelayGolden.Number(ts)), Say(c));
                byte[] sig = GStr.FromBase64(pw.Substring(dot + 1));
                CryptoKey pub = RelayGolden.Key(n, true);
                Assert.That(sig.Length, Is.EqualTo(256), Say(c) + ": an RSA-2048 signature");
                Assert.That(GCrypto.Verify(HashType.Sha256, GStr.Sha256Buffer(Cloud.RelayText(ts)), sig, pub), Is.True,
                    Say(c) + ": verifies with the player's public key");
                Assert.That(GCrypto.Verify(HashType.Sha256, GStr.Sha256Buffer(Cloud.RelayText(ts + 1)), sig, pub), Is.False,
                    Say(c) + ": ... for its own time only");
            }
        }

        [Test]
        public void LoginReadyIsGodots()
        {
            foreach (GoldenLine c in RelayGolden.LoginCases("login_ready"))
            {
                Assert.That(Cloud.LoginReady(RelayGolden.Bool(c, "hello_ok"), RelayGolden.Long(c, "waited_ms"), RelayGolden.Bool(c, "test_relay")),
                    Is.EqualTo(RelayGolden.Bool(c, "ready")), Say(c));
            }
        }

        /// Each wait is Godot's double, bit for bit (minf, pow, clampi, clampf in Godot's order).
        [Test]
        public void RetryDelayIsGodotsDoubleBitForBit()
        {
            foreach (GoldenLine c in RelayGolden.LoginCases("retry_delay"))
            {
                double got = Cloud.RetryDelay(RelayGolden.Long(c, "n"), RelayGolden.Bool(c, "in_match"), RelayGolden.Double(c, "r"));
                byte[] le = RelayGolden.Hex(c.Get("wait_le"));
                long want = 0;
                for (int i = 7; i >= 0; i--)
                    want = (want << 8) | le[i];
                Assert.That(BitConverter.DoubleToInt64Bits(got), Is.EqualTo(want),
                    Say(c) + ": " + got.ToString("R", CultureInfo.InvariantCulture) + " is not Godot's " +
                    BitConverter.Int64BitsToDouble(want).ToString("R", CultureInfo.InvariantCulture));
            }
        }

        [Test]
        public void RefusalIsGodots()
        {
            foreach (GoldenLine c in RelayGolden.LoginCases("refusal"))
            {
                Assert.That(Cloud.Refusal(RelayGolden.Bool(c, "full"), RelayGolden.Bool(c, "closed"), RelayGolden.Bool(c, "hello_ok"),
                    RelayGolden.Bool(c, "blocked")), Is.EqualTo(c.Get("refusal")), Say(c));
            }
            Assert.That(Cloud.Refusal(false, true, true), Is.EqualTo("closed"), "blocked's default: false");
        }

        [Test]
        public void ClosedAsRefusedIsGodots()
        {
            foreach (GoldenLine c in RelayGolden.LoginCases("closed_as_refused"))
            {
                Assert.That(Cloud.ClosedAsRefused(RelayGolden.Bool(c, "connected"), RelayGolden.Bool(c, "sent_connect"), RelayGolden.Long(c, "code")),
                    Is.EqualTo(RelayGolden.Bool(c, "refused")), Say(c));
            }
        }

        /// Godot's lines, but for the OWNER CHANGE of 15 Dec: PLAY WITHOUT INTERNET is hidden in this game (UI's
        /// LobbyRules.LAN_SHOWN), so where Godot's line points to it this one says TRAINING STILL WORKS. And an account whose coins
        /// moved to another phone is asked whether it was this player, and led to COINS, which says what to do.
        [Test]
        public void OfflineLineIsGodots()
        {
            const string moved = "MOVED TO ANOTHER PHONE: NO ONLINE PLAY HERE.", asked = "MOVED TO ANOTHER PHONE. NOT YOU? OPEN COINS.";
            int changed = 0, led = 0;
            foreach (GoldenLine c in RelayGolden.LoginCases("offline_line"))
            {
                var cloud = new Cloud(null, new FakeClock(), null, null, null, null) { Status = c.Get("status"), RelayRefused = c.Get("relay_refused") };
                string want = OwnerChange15Dec(c.Get("line"));
                if (want != c.Get("line"))
                    changed++;
                if (want.Contains(moved))
                {
                    want = want.Replace(moved, asked);
                    led++;
                }
                Assert.That(cloud.OfflineLine(), Is.EqualTo(want), Say(c));
                Assert.That(cloud.OfflineLine(), Does.Not.Contain("WITHOUT INTERNET"), Say(c));
            }
            Assert.That(changed, Is.GreaterThanOrEqualTo(4), "the four lines Godot points to PLAY WITHOUT INTERNET with");
            Assert.That(led, Is.GreaterThanOrEqualTo(1), "Godot's line of an account that moved");
        }

        /// Godot's offline line as this game says it (OWNER CHANGE 15 Dec): "OR TAP PLAY WITHOUT INTERNET" and "PLAY
        /// WITHOUT INTERNET STILL WORKS" become "TRAINING STILL WORKS", the lobby's own word.
        internal static string OwnerChange15Dec(string godotLine) => godotLine
            .Replace("OR TAP PLAY WITHOUT INTERNET", "TRAINING STILL WORKS")
            .Replace("PLAY WITHOUT INTERNET STILL WORKS", "TRAINING STILL WORKS");

        [Test]
        public void FriendCodeIsGodots()
        {
            foreach (GoldenLine c in RelayGolden.LoginCases("friend_code"))
                Assert.That(Cloud.FriendCode(RelayGolden.TextOf(c, "id_hex")), Is.EqualTo(RelayGolden.TextOf(c, "code_hex")), Say(c));
        }

        [Test]
        public void EchoOverdueIsGodots()
        {
            foreach (GoldenLine c in RelayGolden.LoginCases("echo_overdue"))
            {
                Assert.That(Cloud.EchoOverdue(RelayGolden.Long(c, "now"), RelayGolden.Long(c, "echo_ts"), RelayGolden.Long(c, "echo_ms"),
                    RelayGolden.Long(c, "pingreq_ms")), Is.EqualTo(RelayGolden.Bool(c, "overdue")), Say(c));
            }
        }

        /// Both phones of a match get the same seeds (the safe zone's centre each round): Godot's numbers.
        [Test]
        public void MatchSeedIsGodots()
        {
            foreach (GoldenLine c in RelayGolden.LoginCases("match_seed"))
            {
                var cloud = new Cloud(null, new FakeClock(), null, null, null, null) { Mac = RelayGolden.Hex(c.Get("mac_hex")), Room = c.Get("room") };
                Assert.That(cloud.MatchSeed(c.Get("what")), Is.EqualTo(RelayGolden.Long(c, "seed")), Say(c));
            }
        }

        [Test]
        public void GraceMsIsGodots()
        {
            foreach (GoldenLine c in RelayGolden.LoginCases("grace"))
            {
                var cloud = new Cloud(null, new FakeClock(), null, null, null, null) { GraceOverride = RelayGolden.Long(c, "override") };
                Assert.That(cloud.GraceMs(), Is.EqualTo(RelayGolden.Long(c, "grace_ms")), Say(c));
                Assert.That(cloud.SelfGraceMs(), Is.EqualTo(RelayGolden.Long(c, "self_grace_ms")), Say(c));
            }
        }

        /// THE NODE CHECK (PLAN 7 kind 8): the relay's own code takes every login this code made. from_unity/
        /// relay_login.txt holds the logins of a frame of Cloud with the golden test keys, the phone 13 h behind the
        /// server (CloudConnectionGoldenMaker; CloudConnectionTests holds the code to them); check_relay_login.mjs gave
        /// each CONNECT to the relay's own code (server/relay/src/mqtt.js split and parseConnect, hub.js's login with
        /// the golden key as the account's stored key, auth.js verifySig over hub.js relayText, util.js sha256Hex and
        /// ID_RE for the account id) and wrote what it said to relay_login_node.txt.
        [Test]
        public void TheRelaysOwnCodeTakesTheLoginsThisCodeMade()
        {
            List<GoldenLine> made = RelayGolden.FromUnityLogins();
            List<GoldenLine> node = RelayGolden.NodeLogins();
            Assert.That(RelayGolden.HeaderLines(Path.Combine(RelayGolden.FromUnityDir, RelayGolden.FromUnityLoginFile)),
                Has.Some.Contains("TEST KEYS"), "the logins are the golden test keys' (no account ever uses them)");
            Assert.That(made.Count, Is.EqualTo(3), "one login per golden key");
            Assert.That(node.Count, Is.EqualTo(made.Count), "the node check read every login");
            for (int i = 0; i < made.Count; i++)
            {
                GoldenLine m = made[i], j = node[i];
                string what = "login of key " + m.Get("key");
                int n = (int)RelayGolden.Long(m, "key");
                Assert.That(n, Is.EqualTo(i + 1), what);
                Assert.That(j.Get("key"), Is.EqualTo(m.Get("key")), what);
                byte[] connect = RelayGolden.Hex(m.Get("connect"));
                using (var sha = SHA256.Create())
                {
                    Assert.That(j.Get("connect_sha256"), Is.EqualTo(RelayGolden.HexOf(sha.ComputeHash(connect))),
                        what + ": the node check read this CONNECT");
                }
                Assert.That(RelayGolden.Bool(j, "one_connect"), Is.True, what + ": the relay's split finds one whole CONNECT in the message");
                Assert.That(RelayGolden.Bool(j, "parsed"), Is.True,
                    what + ": its parseConnect reads the user and password, no keep-alive of MQTT's own and a client id \"lw\" + 20 hex digits");
                Assert.That(RelayGolden.Bool(j, "user_ok"), Is.True, what + ": the user is the key's account id (the server's hello: the hash of its public text)");
                Assert.That(RelayGolden.Bool(j, "on_server_clock"), Is.True, what + ": the time is the server's (the phone's + ServerOffset)");
                Assert.That(RelayGolden.Bool(j, "verified"), Is.True, what + ": verifySig takes the signature over relayText");
                Assert.That(RelayGolden.Bool(j, "next_ts_verified"), Is.False, what + ": ... for its own time only");
                Assert.That(RelayGolden.Bool(j, "taken_at_server_time"), Is.True, what + ": the relay's login takes it on the relay's clock");
                Assert.That(RelayGolden.Bool(j, "refused_at_phone_time"), Is.True,
                    what + ": ... and refuses it on the phone's own (13 h off: past CLOCK_SLACK)");
                Assert.That(RelayGolden.Bool(j, "ok"), Is.True, what);
                Mqtt.Connect sent = Mqtt.ReadConnect(connect);
                Assert.That(sent.User, Is.EqualTo(m.Get("user")), what + ": the CONNECT's user is the line's");
                Assert.That(sent.Password, Is.EqualTo(m.Get("password")), what + ": the CONNECT's password is the line's");

                // ... and that login is what this code signs now: the same id, the time on the server's clock, the
                // same password (deterministic signatures)
                Assert.That(m.Get("user"), Is.EqualTo(RelayGolden.KeyCase(n).Get("id")), what);
                long ts = RelayGolden.Long(m, "ts");
                Assert.That(ts, Is.EqualTo(RelayGolden.Long(m, "phone_ms") + RelayGolden.Long(m, "offset_ms")), what);
                Assert.That(Cloud.RelayPassword(ts, RelayGolden.Key(n)), Is.EqualTo(m.Get("password")), what);
            }
        }
    }

    // ==================================================================================================================
    // The connection frame by frame (relay_unit.gd, run_tests.gd, net_security_unit.gd).

    [Category("Golden")]
    public class CloudConnectionTests
    {
        string mqttUrl;

        [SetUp]
        public void Fresh()
        {
            mqttUrl = Environment.GetEnvironmentVariable("LW_MQTT_URL");
            // the relay is RELAY_URL, a player build's (named on purpose: without it this run's would be
            // RelayConfig.DeadUrl, a test relay; the sockets are fakes, nothing leaves the machine)
            Environment.SetEnvironmentVariable("LW_MQTT_URL", Cloud.RELAY_URL);
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
        }

        [TearDown]
        public void Forget()
        {
            Environment.SetEnvironmentVariable("LW_MQTT_URL", mqttUrl);
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
        }

        static string Id(int n) => RelayGolden.KeyCase(n).Get("id");

        static void ArenaUp(string kind, List<object> data)
        {
        }

        // ---------------------------------------------------------------- the live relay gate (PLAN 2.6: the port's own)

        /// A dev or test build (ServerConfig.LiveWrites off: its server answers no hello) never opens a link to the live
        /// relay: not after HELLO_WAIT_MS, not on any try after, not with a hello answered either. Each try is a link
        /// that could not open (offline, the next try after retry_delay), the lobby says that online is off in this build,
        /// and the log says why once.
        [Test]
        public void ADevBuildNeverOpensTheLiveRelay()
        {
            Assert.That(Cloud.RelayUrl(), Is.EqualTo(Cloud.RELAY_URL), "no test relay: the relay is RELAY_URL (a dev APK's)");
            var r = new RelayRig(1, liveWrites: false);
            r.Server.HelloOk = false;                  // (ServerApi answers a dev build's hello "net")
            r.C.StartLobby();
            r.FramesUntil(() => r.Net.Made.Count > 0, 0.25, 30);
            Assert.That(r.C.Ws, Is.Null, "HELLO_WAIT_MS later: the try ...");
            Assert.That(r.Ws.Connects, Is.EqualTo(0), "... never asks its socket to connect");
            Assert.That(r.Ws.Url, Is.Null);
            Assert.That(r.C.Status, Is.EqualTo("offline"));
            Assert.That(r.C.RelayRefused, Is.EqualTo(""));
            Assert.That(r.C.OfflineLine(), Is.EqualTo("ONLINE IS OFF IN THIS TEST BUILD: TRAINING STILL WORKS."), "the reason: this build, not the network");
            Assert.That(r.C.RetryT, Is.EqualTo(Cloud.RETRY_MIN_S), "as a link that could not open: retry_delay");
            for (int k = 0; k < 1200; k++)
                r.Frame(0.5);                         // 10 minutes of the lobby
            r.Server.HelloOk = true;                  // (and with a hello answered: the gate holds all the same)
            for (int k = 0; k < 600; k++)
                r.Frame(0.5);
            Assert.That(r.Net.Made.Count, Is.GreaterThan(20), "it kept trying, as Godot does");
            foreach (FakeWebSocketPeer ws in r.Net.Made)
            {
                Assert.That(ws.Connects, Is.EqualTo(0), "no socket was asked to connect anywhere");
                Assert.That(ws.Sent, Is.Empty, "nothing sent");
            }
            Assert.That(r.C.SentConnect, Is.False, "no CONNECT: no login");
            Assert.That(r.Log.Starting("[LoneWolf] relay: live writes off in this build").Count, Is.EqualTo(1), "said once");
            Assert.That(r.Log.Lines, Is.EqualTo(new[] { "print: [LoneWolf] relay: live writes off in this build: no login to the live relay (" + Cloud.RELAY_URL
                + "), so online play stays off; only a test relay is opened (LW_MQTT_URL, which an APK never reads)" }), "the whole log");
        }

        /// The port's own line, LiveRelayGate.TEST_BUILD_LINE: a build its gate keeps offline says it whatever it is doing
        /// (its key being made, the wait for the server's hello, after a try), in the ONLINE window and in the room list. A
        /// build with live writes on, a test relay and a Cloud without the gate never say it: Godot's lines.
        [Test, Category("NotOnThePhone")]   // (a player's build never reads LW_MQTT_URL)
        public void OnlyABuildItsGateKeepsOfflineSaysThatOnlineIsOff()
        {
            const string LINE = "ONLINE IS OFF IN THIS TEST BUILD: TRAINING STILL WORKS.";
            Cloud shut = new RelayRig(1, liveWrites: false).C, open = new RelayRig(1, liveWrites: true).C, none = new RelayRig(1).C;
            void Each(Action<string> check)
            {
                foreach (string status in new[] { "", "preparing", "connecting", "offline" })
                    foreach (string refused in new[] { "", "full", "closed", "blocked", "hello", "refused" })
                    {
                        foreach (Cloud c in new[] { shut, open, none })
                        {
                            c.Status = status;
                            c.RelayRefused = refused;
                        }
                        check(status + "|" + refused);
                    }
            }
            Each(what =>
            {
                Assert.That(shut.OfflineLine(), Is.EqualTo(LINE), what);
                Assert.That(none.OfflineLine(), Does.Not.Contain("TEST BUILD"), what);
                Assert.That(open.OfflineLine(), Is.EqualTo(none.OfflineLine()), "live writes on: Godot's line: " + what);
            });
            Environment.SetEnvironmentVariable("LW_MQTT_URL", "ws://127.0.0.1:47821");
            Each(what => Assert.That(shut.OfflineLine(), Is.EqualTo(none.OfflineLine()), "a test relay is opened: Godot's line: " + what));
        }

        /// The same gate in a build with live writes on (the switch-over's release) lets Godot's login through.
        [Test]
        public void ABuildWithLiveWritesLogsInToTheLiveRelay()
        {
            var r = new RelayRig(1, liveWrites: true);
            FakeWebSocketPeer ws = r.Open();
            Assert.That(ws.Url, Is.EqualTo(Cloud.RELAY_URL));
            Assert.That(ws.SupportedProtocols, Is.EqualTo(new[] { "mqtt" }), "the settings reach the socket under the gate");
            Assert.That(ws.HeartbeatInterval, Is.EqualTo(Cloud.HEARTBEAT_S));
            Assert.That(r.Connects().Count, Is.EqualTo(1), "its CONNECT went out");
            Assert.That(r.Log.Lines, Is.Empty);
        }

        /// A dev build logs in to a test relay (LW_MQTT_URL, the checks' mock relay on this machine: tests/mqtt_mock.gd),
        /// at once, as cloud.gd does with a test relay.
        [Test, Category("NotOnThePhone")]   // (a player's build never reads LW_MQTT_URL)
        public void ADevBuildLogsInToATestRelay()
        {
            Environment.SetEnvironmentVariable("LW_MQTT_URL", "ws://127.0.0.1:47821");
            var r = new RelayRig(1, liveWrites: false);
            r.Server.HelloOk = false;
            FakeWebSocketPeer ws = r.Open();
            Assert.That(ws.Url, Is.EqualTo("ws://127.0.0.1:47821"));
            Assert.That(r.Connects().Count, Is.EqualTo(1));
            Assert.That(r.Log.Lines, Is.Empty);
        }

        /// LiveRelayGate.IsTestRelay: this machine or a name never on the internet, written exactly so; the live relay and
        /// every spelling that could reach another host are not.
        [Test]
        public void ATestRelayIsOnThisMachineOrAtANameNeverOnTheInternet()
        {
            foreach (string url in new[]
                     {
                         "ws://127.0.0.1:9", "ws://127.0.0.1:47821", "ws://127.0.0.1:47851/mqtt", "ws://localhost",
                         "wss://localhost:443/mqtt", "ws://[::1]:47821", "ws://[::1]", "ws://relay.test/mqtt",
                         "wss://a.localhost/mqtt", "ws://x.invalid:1?q", "ws://127.0.0.1#frag",
                     })
                Assert.That(LiveRelayGate.IsTestRelay(url), Is.True, url);
            foreach (string url in new[]
                     {
                         Cloud.RELAY_URL, "wss://wa-relay.wolfarena.workers.dev/mqtt/", "WSS://wa-relay.wolfarena.workers.dev/mqtt",
                         "wss://WA-RELAY.wolfarena.workers.dev/mqtt", "ws://wa-relay.wolfarena.workers.dev/mqtt",
                         "ws://127.0.0.1.example.com", "ws://localhost.example.com", "ws://user@127.0.0.1",
                         "ws://127.0.0.1@example.com", "ws://127.0.0.1\\@example.com", "ws://%31%32%37.0.0.1",
                         "ws://example.com#@127.0.0.1", "ws://127.0.0.1:", "ws://127.0.0.1:123456", "ws://127.0.0.1:80x",
                         "ws://[::1]x", "ws://.test", "ws://test", "ws://localhost:47821:1", "http://127.0.0.1:47821",
                         "https://localhost", "127.0.0.1:47821", "ws://", "", null,
                     })
                Assert.That(LiveRelayGate.IsTestRelay(url), Is.False, url ?? "null");
            var gate = new LiveRelayGate(new FakeNetFactory(), false, null);
            Assert.That(gate.MayOpen(Cloud.RELAY_URL), Is.False);
            Assert.That(gate.MayOpen("ws://127.0.0.1:47821"), Is.True);
            Assert.That(new LiveRelayGate(new FakeNetFactory(), true, null).MayOpen(Cloud.RELAY_URL), Is.True);
        }

        // ---------------------------------------------------------------- the login (relay_unit.gd _login)

        [Test]
        public void TheConnectIsMqtt311WithUserAndPasswordAndNoKeepAlive()
        {
            string pw = Cloud.RelayPassword(1796400000123, RelayGolden.Key(1));
            Mqtt.Connect f = Mqtt.ReadConnect(Cloud.ConnectPacket("lw01", Id(1), pw));
            Assert.That(f.Protocol, Is.EqualTo("MQTT"));
            Assert.That(f.Level, Is.EqualTo(4), "MQTT 3.1.1");
            Assert.That(f.Flags, Is.EqualTo(0xC2), "a user name, a password, a clean session");
            Assert.That(f.KeepAlive, Is.EqualTo(0), "keep-alive 0 (the WebSocket pings keep the link)");
            Assert.That(f.ClientId, Is.EqualTo("lw01"));
            Assert.That(f.User, Is.EqualTo(Id(1)));
            Assert.That(f.Password, Is.EqualTo(pw));
        }

        /// "The time on the server's clock: a phone 13 h behind it still gets in"; "every link has a client id of its
        /// own".
        [Test]
        public void TheConnectSignsInAsThePlayerWithTheTimeOnTheServersClock()
        {
            var r = new RelayRig(1);
            r.Server.ServerOffset = 13L * 3600 * 1000;
            r.Open();
            List<Mqtt.Connect> sent = r.Connects();
            Assert.That(sent.Count, Is.EqualTo(1));
            Mqtt.Connect f = sent[0];
            long ts = r.C.UnixMs() + r.Server.ServerOffset;
            Assert.That(f.User, Is.EqualTo(Id(1)), "it signs in as the player");
            Assert.That(r.C.MyId, Is.EqualTo(Id(1)));
            Assert.That(f.Password, Is.EqualTo(Cloud.RelayPassword(ts, RelayGolden.Key(1))), "its time on the server's clock");
            Assert.That(f.ClientId, Does.Match("^lw[0-9a-f]{20}$"), "\"lw\" and 10 random bytes (MQTT allows 23 characters)");
            Assert.That(f.Protocol == "MQTT" && f.Level == 4 && f.Flags == 0xC2 && f.KeepAlive == 0, Is.True);
            var ids = new HashSet<string>(StringComparer.Ordinal) { f.ClientId };
            for (int i = 0; i < 3; i++)
                r.C.SendConnect();
            sent = r.Connects();
            Assert.That(sent.Count, Is.EqualTo(4));
            for (int i = 1; i < 4; i++)
            {
                Assert.That(sent[i].ClientId, Does.Match("^lw[0-9a-f]{20}$"));
                ids.Add(sent[i].ClientId);
            }
            Assert.That(ids.Count, Is.EqualTo(4), "every link has a client id of its own");
        }

        [Test]
        public void TheConnectGoesOutOnceTheSocketIsOpenAndOnlyOnce()
        {
            var r = new RelayRig(1);
            r.C.StartLobby();
            FakeWebSocketPeer ws = r.Ws;
            r.Frame();
            Assert.That(ws.Polls, Is.EqualTo(1), "polled every frame");
            Assert.That(r.C.SentConnect, Is.False, "not while the socket connects");
            Assert.That(r.Packets(), Is.Empty);
            ws.State = WsState.Open;
            r.Frame();
            Assert.That(r.C.SentConnect, Is.True);
            for (int i = 0; i < 5; i++)
                r.Frame();
            Assert.That(r.Connects().Count, Is.EqualTo(1), "one CONNECT on a link");
            Assert.That(r.Net.Made.Count, Is.EqualTo(1));
        }

        // ---------------------------------------------------------------- the request that opens the link (gap_relay_door.txt)

        /// What a request brings as ServerApi writes it on every call: the account, the time and the signature.
        static string[] SignIn(int key, long ts)
        {
            string pass = Cloud.RelayPassword(ts, RelayGolden.Key(key));
            return new[]
            {
                "X-WA-Id: " + Id(key), "X-WA-Ts: " + ts.ToString(CultureInfo.InvariantCulture), "X-WA-Sig: " + pass.Substring(pass.IndexOf('.') + 1),
            };
        }

        [Test]
        public void TheRequestForTheLinkBringsTheSignInOfItsConnect()
        {
            foreach (bool? gate in new bool?[] { null, true })       // (as in a release build: through its gate)
            {
                var r = new RelayRig(2, liveWrites: gate);
                r.Server.ServerOffset = -13L * 3600 * 1000;
                FakeWebSocketPeer ws = r.Open();
                long ts = r.C.UnixMs() + r.Server.ServerOffset;
                Assert.That(ws.Url, Is.EqualTo(Cloud.RelayUrl()));
                Assert.That(ws.Url, Does.Not.Contain("?").And.Not.Contain(Id(2)), "never in the address");
                Assert.That(ws.Brought, Is.EqualTo(SignIn(2, ts)), "the account, the time on the server's clock, the signature");
                Assert.That(r.Connects()[0].Password, Is.EqualTo(Cloud.RelayPassword(ts, RelayGolden.Key(2))), "one signature for both");
                Assert.That(r.Log.Lines, Is.Empty);
            }
        }

        [Test]
        public void EveryTryBringsASignInOfItsOwn()
        {
            var r = new RelayRig(1);
            FakeWebSocketPeer first = r.Open();
            long ts = r.C.UnixMs();
            Assert.That(first.Brought, Is.EqualTo(SignIn(1, ts)));
            first.ClosedBy(-1);
            r.Frame();
            r.Clock.UnixTime += 3.5;                       // (the wall clock goes on)
            r.Server.ServerOffset = 600000;                // (and the server's hello has told its own)
            r.FramesUntil(() => r.Net.Made.Count == 2, 0.25, 8);
            Assert.That(r.C.UnixMs(), Is.EqualTo(ts + 3500));
            Assert.That(r.Ws.Brought, Is.EqualTo(SignIn(1, ts + 3500 + 600000)), "made for this try");
            r.Ws.State = WsState.Open;
            r.Clock.UnixTime += 2.0;                       // (two seconds until it is open: its sign-in stays its request's)
            r.Frame();
            Assert.That(r.Connects()[0].Password, Is.EqualTo(Cloud.RelayPassword(ts + 3500 + 600000, RelayGolden.Key(1))));
        }

        /// A key store as far as a signature goes: golden key n signs what it is given, unless Refuses says no; each
        /// signature's thread is kept.
        sealed class ThreadKeeper : IHeldRsaKey
        {
            readonly CryptoKey key;
            internal readonly ConcurrentQueue<int> Threads = new ConcurrentQueue<int>();
            internal Func<bool> Refuses = () => false;

            internal ThreadKeeper(int n) => key = RelayGolden.Key(n);

            public byte[] SignDigestInfo(byte[] digestInfo)
            {
                Threads.Enqueue(Thread.CurrentThread.ManagedThreadId);
                if (Refuses())
                    return null;
                var digest = new byte[32];              // (a SHA-256 DigestInfo ends with its digest)
                Buffer.BlockCopy(digestInfo, digestInfo.Length - 32, digest, 0, 32);
                return GCrypto.Sign(HashType.Sha256, digest, key);
            }

            public byte[] DecryptPkcs1(byte[] cipher) => null;
        }

        /// A rig whose key `keeper` keeps, golden key 1's as the relay knows it.
        static RelayRig RigWith(ThreadKeeper keeper)
        {
            var r = new RelayRig(0);
            r.C.UseKey(CryptoKey.Held(RelayGolden.Key(1).SaveToString(true), keeper));
            Assert.That(r.C.MyId, Is.EqualTo(Id(1)));
            return r;
        }

        /// The open try fails, and the next one's wait begins: frames until the last quarter of a second of it.
        static void FailAndWait(RelayRig r)
        {
            r.Ws.ClosedBy(-1);
            r.Frame();
            r.FramesUntil(() => r.C.RetryT <= 0.25, 0.25, 130);     // (retry_delay: 30 s at most)
        }

        static void WaitForTheWorker(RelayRig r) =>
            Assert.That(SpinWait.SpinUntil(() => r.C.NextSignIn.Ready, 60000), Is.True, "a worker made the next try's sign-in");

        /// A signature is the slowest thing a link asks of a phone, and a match goes on while the relay cannot be reached: a
        /// worker makes the next try's, in the wait before it.
        [Test]
        public void TheNextTrysSignInIsMadeInTheWaitBeforeItByAWorker()
        {
            var keeper = new ThreadKeeper(1);
            RelayRig r = RigWith(keeper);
            r.C.StartLobby();
            Assert.That(keeper.Threads, Is.EqualTo(new[] { Thread.CurrentThread.ManagedThreadId }), "the first try signs at once");
            for (int n = 2; n <= 6; n++)
            {
                r.Clock.UnixTime += 7.5;
                FailAndWait(r);
                WaitForTheWorker(r);
                long bytes = GC.GetAllocatedBytesForCurrentThread();      // (Unity's Mono counts none: dotnet's run does)
                for (int i = 0; i < 100; i++)
                    r.C.Process(0.0);
                Assert.That(GC.GetAllocatedBytesForCurrentThread() - bytes, Is.EqualTo(0), "the wait's frames allocate nothing");
                Assert.That(r.Net.Made.Count, Is.EqualTo(n - 1), "the wait is not over");
                r.FramesUntil(() => r.Net.Made.Count == n, 0.25, 2);
                Assert.That(r.Ws.Brought, Is.EqualTo(SignIn(1, r.C.UnixMs())), "try " + n + ": a sign-in of its own");
                int[] threads = keeper.Threads.ToArray();
                Assert.That(threads.Length, Is.EqualTo(n), "one signature a try");
                Assert.That(threads[n - 1], Is.Not.EqualTo(Thread.CurrentThread.ManagedThreadId), "not in a frame of the game");
                Assert.That(r.C.NextSignIn.Ready, Is.False, "and for that try alone");
            }
            Assert.That(r.Log.Lines, Is.Empty);
        }

        /// ... the first one's too, when it waits for the server's hello.
        [Test]
        public void SoIsTheFirstTrysWhileItWaitsForTheServersHello()
        {
            var keeper = new ThreadKeeper(1);
            RelayRig r = RigWith(keeper);
            r.Server.HelloOk = false;
            r.C.StartLobby();
            Assert.That(r.Net.Made, Is.Empty, "no account yet, as far as this phone knows");
            r.Frame(0.1);
            WaitForTheWorker(r);
            r.Server.HelloOk = true;
            r.Server.ServerOffset = 1500;                 // (its answer tells its clock: a second and a half ahead)
            r.FramesUntil(() => r.Net.Made.Count == 1, 0.1, 3);
            Assert.That(r.Ws.Brought, Is.EqualTo(SignIn(1, r.C.UnixMs())), "made a moment before");
            Assert.That(keeper.Threads.Count, Is.EqualTo(1));
            Assert.That(keeper.Threads, Has.No.Member(Thread.CurrentThread.ManagedThreadId));
        }

        /// What a worker made ahead is for this account's next try, seconds later: the player's clock and account may change
        /// in between, and a phone may sleep the night (its tick clock stands still: the wall clock tells).
        [Test]
        public void ASignInMadeAheadIsUsedOnlyForThisAccountAndTheseSeconds()
        {
            foreach (string what in new[] { "nothing", "the server's clock", "the account", "a night" })
            {
                var r = new RelayRig(1);
                r.C.StartLobby();
                FailAndWait(r);
                WaitForTheWorker(r);
                int account = 1;
                switch (what)
                {
                    case "the server's clock":
                        r.Server.ServerOffset = -13L * 3600 * 1000;
                        break;
                    case "the account":
                        r.C.UseKey(RelayGolden.Key(2));
                        account = 2;
                        break;
                    case "a night":
                        r.Clock.UnixTime += 13 * 3600;
                        break;
                }
                r.Frame(0.25);                         // (the wait's last frame: the try)
                Assert.That(r.Net.Made.Count, Is.EqualTo(2), what);
                Assert.That(r.Ws.Brought, Is.EqualTo(SignIn(account, r.C.UnixMs() + r.Server.ServerOffset)), what);
                r.Ws.State = WsState.Open;
                r.Frame();
                Assert.That(r.Connects()[0].User, Is.EqualTo(Id(account)), what);
                Assert.That(r.Connects()[0].Password, Is.EqualTo(Cloud.RelayPassword(r.C.UnixMs() + r.Server.ServerOffset, RelayGolden.Key(account))), what);
            }
        }

        /// A worker that is not done when the wait is over, or whose key store gave it no signature: the try signs as the
        /// first one does, and waits for nobody.
        [Test]
        public void WithoutAWorkersSignInTheTrySignsItself()
        {
            int here = Thread.CurrentThread.ManagedThreadId;
            foreach (bool slow in new[] { false, true })
            {
                var keeper = new ThreadKeeper(1);
                var over = new ManualResetEventSlim();
                RelayRig r = RigWith(keeper);
                r.C.StartLobby();
                bool ended = false;
                keeper.Refuses = () =>
                {
                    if (Thread.CurrentThread.ManagedThreadId == here)
                        return false;
                    if (!slow)
                        return true;
                    bool refuse = !over.Wait(60000);      // (it signs in the end, when nobody asks any more)
                    Volatile.Write(ref ended, true);
                    return refuse;
                };
                FailAndWait(r);
                if (!slow)
                    WaitForTheWorker(r);
                r.Frame(0.25);
                Assert.That(r.Net.Made.Count, Is.EqualTo(2));
                Assert.That(r.Ws.Brought, Is.EqualTo(SignIn(1, r.C.UnixMs())), slow ? "the worker is still at it" : "the worker got none");
                Assert.That(Volatile.Read(ref ended), Is.False, "nobody waits for it");
                over.Set();
            }
        }

        /// A request refused with 401 or 403 is waited out as a CONNACK 5 (_on_refused): the same words, the same waits.
        [Test]
        public void ARequestThatIsRefusedIsWaitedOutAsARefusedLogin()
        {
            foreach (int status in new[] { 401, 403 })
            {
                var r = new RelayRig(1);
                r.Server.HelloOk = false;
                r.C.StartLobby();
                r.FramesUntil(() => r.Ws != null, 0.25, 24);
                r.Ws.RefusedWith(status);
                r.Frame();
                Assert.That(r.C.Ws, Is.Null);
                Assert.That(r.C.SentConnect, Is.False, "it never came to a CONNECT");
                Assert.That(r.C.Status, Is.EqualTo("offline"));
                Assert.That(r.C.RelayRefused, Is.EqualTo("hello"), "no account yet, as far as this phone knows");
                Assert.That(r.Server.Hellos, Is.EqualTo(1), "the server's hello first");
                Assert.That(r.C.RetryT, Is.GreaterThanOrEqualTo(30.0));
                Assert.That(r.C.OfflineLine(), Is.EqualTo("THE GAME'S SERVER HAS NOT LET THIS PHONE IN YET: RETRYING..."));

                r.Server.HelloOk = true;                   // the hello answers: the account is there
                r.C.Process(0.0);
                Assert.That(r.C.RetryT, Is.GreaterThan(0.0).And.LessThanOrEqualTo(1.0), "the relay again within a second");
                r.FramesUntil(() => r.Net.Made.Count == 2, 0.25, 8);
                r.Ws.RefusedWith(status);
                r.Frame();
                Assert.That(r.C.RelayRefused, Is.EqualTo("refused"));
                Assert.That(r.C.RetryT, Is.EqualTo(Cloud.REFUSED_RETRY_S * (1.0 + Cloud.RETRY_JITTER * 0.5)), "REFUSED_RETRY_S, with its jitter");
                r.FramesUntil(() => r.Net.Made.Count == 3, 1.0, 400);
                Assert.That(r.Ws.Brought, Is.EqualTo(SignIn(1, r.C.UnixMs())));

                r.Server.Closed = true;                    // the server closed this account meanwhile
                r.Ws.RefusedWith(status);
                r.Frame();
                Assert.That(r.C.RelayRefused, Is.EqualTo("closed"));
                Assert.That(r.C.RetryT, Is.EqualTo(Cloud.REFUSED_RETRY_S));
                Assert.That(r.Server.Hellos, Is.EqualTo(1));
                Assert.That(r.Log.Lines, Is.Empty, "nothing of a sign-in in the log");
            }
        }

        /// Any other answer (503: the relay can not say now) and none at all are a link that failed: tried again after 1, 2, 4 s.
        [Test]
        public void ARequestThatCannotBeAnsweredNowIsALinkThatFailed()
        {
            foreach (int status in new[] { 503, 500, 502, 404, 426, 429, 302, 0 })
            {
                var r = new RelayRig(1);
                r.C.StartLobby();
                for (int n = 1; n <= 4; n++)
                {
                    Assert.That(r.Net.Made.Count, Is.EqualTo(n));
                    r.Ws.RefusedWith(status);
                    r.Frame();
                    Assert.That(r.C.Ws, Is.Null);
                    Assert.That(r.C.RelayRefused, Is.EqualTo(""), "no refusal: " + status);
                    Assert.That(r.C.FailN, Is.EqualTo(n));
                    Assert.That(r.C.RetryT, Is.EqualTo(Math.Pow(2.0, n - 1)), "retry_delay " + n);
                    Assert.That(r.C.OfflineLine(), Is.EqualTo("NO INTERNET: RETRYING... TRAINING STILL WORKS"));
                    Services.Register<IPhoneLife>(new PhoneLife(new FakeClock()));      // (a phone with a network)
                    Assert.That(r.C.OfflineLine(), Is.EqualTo("SERVER NOT REACHABLE: RETRYING... TRAINING STILL WORKS"));
                    Services.Reset();
                    r.FramesUntil(() => r.Net.Made.Count == n + 1, 0.25, 40);
                }
                Assert.That(r.Server.Hellos, Is.EqualTo(0));
            }
        }

        // ---------------------------------------------------------------- the start-up order (relay_unit.gd _start_order)

        [Test]
        public void TheServersHelloFirstThenTheRelayAtMostHelloWaitMsLater()
        {
            var r = new RelayRig(1);
            r.Server.HelloOk = false;
            r.C.StartLobby();
            Assert.That(r.Net.Made, Is.Empty, "no answer to the hello yet: the relay waits");
            Assert.That(r.C.Status, Is.EqualTo("connecting"));
            Assert.That(r.C.RetryT, Is.EqualTo(0.25), "asked again soon");
            Assert.That(r.C.OfflineLine(), Is.EqualTo("CONNECTING..."));
            for (int k = 1; k < 24; k++)
            {
                r.Frame(0.25);
                Assert.That(r.Net.Made, Is.Empty, "waited " + RelayGolden.Number(250 * k) + " ms");
            }
            r.Frame(0.25);
            Assert.That(r.Net.Made.Count, Is.EqualTo(1), "... HELLO_WAIT_MS at most (an account from an earlier run gets in)");
            Assert.That(r.C.Ws, Is.SameAs(r.Ws));

            var s = new RelayRig(1);
            s.Server.HelloOk = false;
            s.C.StartLobby();
            for (int k = 0; k < 4; k++)
                s.Frame(0.25);
            Assert.That(s.Net.Made, Is.Empty);
            s.Server.HelloOk = true;              // the hello answered
            s.Frame(0.25);
            Assert.That(s.Net.Made.Count, Is.EqualTo(1), "the server's hello answered: the relay at once");
        }

        [Test]
        public void ServerFullOrAClosedAccountOpensNoLinkAndSaysWhy()
        {
            Assert.That(Cloud.RelayUrl(), Is.EqualTo(Cloud.RELAY_URL), "the relay is RELAY_URL (Fresh: a player build's) unless a check names its own");
            var r = new RelayRig(1);
            r.C.WantLobby = true;
            r.Server.Full = true;
            r.C.Connect();
            Assert.That(r.C.Ws, Is.Null);
            Assert.That(r.Net.Made, Is.Empty, "SERVER IS FULL: no link at all");
            Assert.That(r.C.Status, Is.EqualTo("offline"));
            Assert.That(r.C.RelayRefused, Is.EqualTo("full"));
            Assert.That(r.C.RetryT, Is.GreaterThanOrEqualTo(Cloud.REFUSED_RETRY_S), "not asked again soon");
            Assert.That(r.C.OfflineLine(), Does.StartWith("SERVER IS FULL"), "the lobby says so");
            for (int k = 0; k < 100; k++)
                r.Frame(1.0);
            Assert.That(r.Net.Made, Is.Empty, "100 s later still no link");
            r.Server.Full = false;
            r.Server.Closed = true;
            r.C.Connect();
            Assert.That(r.C.Ws, Is.Null);
            Assert.That(r.C.RelayRefused, Is.EqualTo("closed"), "a closed account: no link");
            Assert.That(r.C.OfflineLine(), Is.EqualTo("THIS ACCOUNT MOVED TO ANOTHER PHONE. NOT YOU? OPEN COINS. TRAINING STILL WORKS"), "the lobby says why, and where to look");
            r.Server.AccountBlocked = true;
            r.C.Connect();
            Assert.That(r.C.RelayRefused, Is.EqualTo("blocked"));
            Assert.That(r.C.OfflineLine(), Does.StartWith("THIS ACCOUNT IS BLOCKED"));
            Assert.That(r.Net.Made, Is.Empty);
            Assert.That(r.Server.Hellos, Is.EqualTo(0), "no hello for it either");
        }

        /// Not in Godot (gap_doors.txt NO ACCOUNT FOR THIS PHONE): the server made no account because of the network this phone is on
        /// today. The relay takes only phones with an account, so it is not asked; the line says the server's reason; and once the
        /// account is made the link opens within a second, not REFUSED_RETRY_S later.
        [Test]
        public void ManyNewPlayersOnTheNetwork_TheLineSaysSoAndTheLinkOpensOnceTheAccountIsMade()
        {
            const string MANY = "MANY NEW PLAYERS ON THIS NETWORK TODAY: TRY AGAIN TOMORROW, OR WITH ANOTHER NETWORK";
            var r = new RelayRig(1);
            r.Server.HelloOk = false;
            r.Server.Full = true;
            r.Server.Why = MANY;
            r.C.StartLobby();
            for (int k = 0; k < 400; k++)
                r.Frame(1.0);
            Assert.That(r.Net.Made, Is.Empty, "no link while there is no account");
            Assert.That(r.Server.Hellos, Is.EqualTo(0), "the game's server is asked at its own times");
            Assert.That(r.C.OfflineLine(), Is.EqualTo(MANY), "the friends' and the rooms' page");
            r.Server.Full = false;
            r.Server.HelloOk = true;
            r.Server.Why = "";
            for (int k = 0; k < 5; k++)
                r.Frame(0.25);
            Assert.That(r.Net.Made.Count, Is.EqualTo(1), "the account is made: online soon");
            Assert.That(r.C.OfflineLine(), Is.EqualTo("CONNECTING..."));
        }

        /// _connect's socket: Godot's WebSocketPeer for the relay, and _link_reset's state for a new link.
        [Test]
        public void TheSocketIsTheRelaysAndANewLinkStartsClean()
        {
            var r = new RelayRig(1);
            r.C.Subs["lonewolfarena/v1/lobby"] = true;
            r.C.OutQ.Add(new byte[] { 0xC0, 0x00 });
            r.C.OutTokens = 3.0;
            r.C.ByeAfterFlush = true;
            r.C.EchoTs = 5;
            r.C.PingreqMs = 9;
            r.C.WireN = 4;
            r.C.ProbeN = 2;
            r.C.HeardN = 1;
            r.C.ProbeMs = 7;
            r.C.RelayRtt = 40;
            r.C.Rx.Add(0x30);
            r.C.RxSkip = 3;
            r.C.ConnectT = 5.0;
            r.C.SentConnect = true;
            r.C.StartLobby();
            FakeWebSocketPeer ws = r.Ws;
            Assert.That(ws, Is.Not.Null);
            Assert.That(r.C.Ws, Is.SameAs(ws));
            Assert.That(ws.Url, Is.EqualTo(Cloud.RELAY_URL));
            Assert.That(ws.Connects, Is.EqualTo(1));
            Assert.That(ws.SupportedProtocols, Is.EqualTo(new[] { "mqtt" }));
            Assert.That(ws.InboundBufferSize, Is.EqualTo(1 << 20), "every kept card at once when the ONLINE list opens");
            Assert.That(ws.OutboundBufferSize, Is.EqualTo(1 << 18));
            Assert.That(ws.HeartbeatInterval, Is.EqualTo(Cloud.HEARTBEAT_S));
            Assert.That(ws.MaxQueuedPackets, Is.EqualTo(4096), "Godot's default");
            Assert.That(r.C.Status, Is.EqualTo("connecting"));
            Assert.That(r.C.RelayRtt, Is.EqualTo(-1));
            Assert.That(r.C.LastRxMs, Is.EqualTo(r.Now));
            Assert.That(r.C.WantMs, Is.EqualTo(r.Now));
            Assert.That(r.C.Rx, Is.Empty);
            Assert.That(r.C.RxSkip, Is.EqualTo(0));
            Assert.That(r.C.ConnectT, Is.EqualTo(0.0));
            Assert.That(r.C.SentConnect, Is.False);
            Assert.That(r.C.Connected, Is.False);
            Assert.That(r.C.Subs.IsEmpty(), Is.True, "_link_reset: nothing subscribed on the new link");
            Assert.That(r.C.OutQ, Is.Empty);
            Assert.That(r.C.OutTokens, Is.EqualTo(Cloud.SEND_BURST));
            Assert.That(r.C.OutMs, Is.EqualTo(r.Now));
            Assert.That(r.C.ByeAfterFlush, Is.False);
            Assert.That(r.C.EchoTs, Is.EqualTo(0));
            Assert.That(r.C.PingreqMs, Is.EqualTo(0));
            Assert.That(r.C.WireN + r.C.ProbeN + r.C.HeardN, Is.EqualTo(0));
            Assert.That(r.C.ProbeMs, Is.EqualTo(-100000));
            r.C.Connect();
            r.Frame();
            Assert.That(r.Net.Made.Count, Is.EqualTo(1), "one link at a time");
            Assert.That(r.C.Configured(), Is.True);
        }

        // ---------------------------------------------------------------- the frame

        [Test]
        public void AFrameReadsAtMost200Messages()
        {
            var r = new RelayRig(1);
            FakeWebSocketPeer ws = r.Open();
            for (int i = 0; i < 250; i++)
                ws.Arrive(new byte[] { 0xD0, 0x00 });     // PINGRESPs
            r.Frame();
            Assert.That(ws.Waiting, Is.EqualTo(50), "200 messages a frame at most");
            r.Frame();
            Assert.That(ws.Waiting, Is.EqualTo(0), "the rest in the next frame");
        }

        [Test]
        public void ARelayThatNeverAnswersIsLeftAfterConnackWaitS()
        {
            var r = new RelayRig(1);
            r.C.StartLobby();
            FakeWebSocketPeer ws = r.Ws;
            ws.State = WsState.Open;
            for (int k = 0; k < 20; k++)
                r.Frame(0.5);
            Assert.That(r.C.ConnectT, Is.EqualTo(Cloud.CONNACK_WAIT_S));
            Assert.That(ws.Closes, Is.EqualTo(0), "CONNACK_WAIT_S without an answer: still waiting");
            r.Frame(0.5);
            Assert.That(ws.Closes, Is.EqualTo(1), "no answer from the relay: closed");
            Assert.That(r.C.Ws, Is.Null);
            Assert.That(r.C.Status, Is.EqualTo("offline"));
            Assert.That(r.C.FailN, Is.EqualTo(1));
            Assert.That(r.C.RetryT, Is.EqualTo(Cloud.RETRY_MIN_S), "a new try after a wait");
            r.FramesUntil(() => r.Net.Made.Count == 2, 0.25, 4);

            // a link that closes itself once its queue is out (DELETE MY DATA: _bye_after_flush) is not cut short
            var s = new RelayRig(1);
            s.C.StartLobby();
            s.C.ByeAfterFlush = true;
            for (int k = 0; k < 40; k++)
                s.Frame(0.5);
            Assert.That(s.Ws.Closes, Is.EqualTo(0));
            Assert.That(s.C.Ws, Is.SameAs(s.Ws));
        }

        [Test]
        public void ASocketThatDoesNotOpenIsTriedAgainAfterItsWait()
        {
            var r = new RelayRig(1);
            r.Net.Next.Enqueue(new FakeWebSocketPeer { ConnectResult = 1 });     // Godot's FAILED
            r.C.StartLobby();
            Assert.That(r.Net.Made.Count, Is.EqualTo(1));
            Assert.That(r.C.Ws, Is.Null);
            Assert.That(r.C.Status, Is.EqualTo("offline"));
            Assert.That(r.C.FailN, Is.EqualTo(1));
            Assert.That(r.C.RetryT, Is.EqualTo(1.0));
            r.Frame(0.5);
            Assert.That(r.Net.Made.Count, Is.EqualTo(1));
            r.Frame(0.5);
            Assert.That(r.Net.Made.Count, Is.EqualTo(2), "tried again after retry_delay");
            Assert.That(r.C.Ws, Is.SameAs(r.Ws));
            Assert.That(r.C.Status, Is.EqualTo("connecting"));
        }

        /// relay_unit.gd _backoff, through frames: a link that broke soon after the relay took it counts as one more
        /// failure; a good link that broke starts the count over.
        [Test]
        public void ALinkThatDropsIsTriedAgainAfterAWaitThatGrowsWhileItKeepsDropping()
        {
            var r = new RelayRig(1);
            FakeWebSocketPeer ws = r.Online();
            r.Frame(2.0);
            ws.ClosedBy(-1);                      // no close frame: the network went away
            r.Frame();
            Assert.That(r.C.Ws, Is.Null);
            Assert.That(r.C.Connected, Is.False);
            Assert.That(r.C.Status, Is.EqualTo("offline"));
            Assert.That(r.C.RelayRefused, Is.EqualTo(""), "not a refusal");
            Assert.That(r.C.FailN, Is.EqualTo(1));
            Assert.That(r.C.UpMs, Is.EqualTo(-1));
            Assert.That(r.C.RetryT, Is.EqualTo(1.0), "retry_delay(1): RETRY_MIN_S");
            Assert.That(ws.Closes, Is.EqualTo(0), "closed by the other side");

            r.FramesUntil(() => r.Net.Made.Count == 2, 0.25, 8);
            ws = r.Ws;
            ws.State = WsState.Open;
            r.Frame();
            r.C.Connected = true;                 // (the CONNACK)
            r.C.UpMs = r.Now;
            r.Frame(2.0);
            ws.ClosedBy(1006);                    // the relay's host went away 2 s after taking this phone
            r.Frame();
            Assert.That(r.C.FailN, Is.EqualTo(2), "a link that broke soon counts as one more failure");
            Assert.That(r.C.RetryT, Is.EqualTo(2.0), "and the wait grows");

            r.FramesUntil(() => r.Net.Made.Count == 3, 0.25, 12);
            ws = r.Ws;
            ws.State = WsState.Open;
            r.Frame();
            r.C.Connected = true;
            r.C.UpMs = r.Now;
            r.Frame(Cloud.STABLE_MS / 1000.0);
            ws.ClosedBy(1001);                    // a good link that broke
            r.Frame();
            Assert.That(r.C.FailN, Is.EqualTo(1), "the count starts over");
            Assert.That(r.C.RetryT, Is.EqualTo(1.0), "back within a second or so");
        }

        /// relay_unit.gd _refused, through frames: the relay sends CONNACK 5 and closes at once, so a phone sees only the
        /// clean close (1000) after its CONNECT and before any CONNACK (closed_as_refused).
        [Test]
        public void ARefusalSaysWhyAndWhenToAskAgain()
        {
            var r = new RelayRig(1);
            r.Server.HelloOk = false;
            r.C.StartLobby();
            r.FramesUntil(() => r.Ws != null, 0.25, 24);       // HELLO_WAIT_MS: the relay without the hello's answer
            FakeWebSocketPeer ws = r.Ws;
            ws.State = WsState.Open;
            r.Frame();
            ws.ClosedBy(1000);
            r.Frame();
            Assert.That(r.C.Connected, Is.False);
            Assert.That(r.C.Ws, Is.Null);
            Assert.That(r.C.Status, Is.EqualTo("offline"));
            Assert.That(r.C.RelayRefused, Is.EqualTo("hello"), "refused before the server's hello answered");
            Assert.That(r.C.RetryT, Is.GreaterThanOrEqualTo(30.0), "the relay waits");
            Assert.That(r.Server.Hellos, Is.EqualTo(1), "the hello goes now");
            Assert.That(r.C.RefusedMs, Is.EqualTo(r.Now));
            Assert.That(r.C.OfflineLine(), Does.Contain("RETRYING"), "the lobby says it is retrying");

            r.Server.HelloOk = true;                         // the hello answers: the account exists
            r.C.Process(0.0);
            Assert.That(r.C.RelayRefused, Is.EqualTo(""));
            Assert.That(r.C.RetryT, Is.GreaterThan(0.0).And.LessThanOrEqualTo(1.0), "the relay again within a second");

            r.FramesUntil(() => r.Net.Made.Count == 2, 0.25, 8);
            ws = r.Ws;
            ws.State = WsState.Open;
            r.Frame();
            ws.ClosedBy(1000);
            r.Frame();
            Assert.That(r.C.RelayRefused, Is.EqualTo("refused"), "refused with an account the server knows");
            Assert.That(r.C.RetryT, Is.GreaterThanOrEqualTo(Cloud.REFUSED_RETRY_S), "asked again REFUSED_RETRY_S later");
            Assert.That(r.C.RetryT, Is.EqualTo(Cloud.REFUSED_RETRY_S * (1.0 + Cloud.RETRY_JITTER * 0.5)), "with its jitter");
            Assert.That(r.Server.Hellos, Is.EqualTo(1));

            r.C.RetryT = 0.0;                                // (as if REFUSED_RETRY_S had passed)
            r.Frame();
            ws = r.Ws;
            Assert.That(r.Net.Made.Count, Is.EqualTo(3));
            ws.State = WsState.Open;
            r.Frame();
            r.Server.Full = true;
            ws.ClosedBy(1000);
            r.Frame();
            Assert.That(r.C.RelayRefused, Is.EqualTo("full"));
            Assert.That(r.C.RetryT, Is.EqualTo(Cloud.REFUSED_RETRY_S), "refused while the server is full: no retry storm");
            Assert.That(r.C.OfflineLine(), Does.StartWith("SERVER IS FULL"), "offline with the lobby's words");

            r.Server.Full = false;
            r.C.RetryT = 0.0;
            r.Frame();
            ws = r.Ws;
            Assert.That(r.Net.Made.Count, Is.EqualTo(4));
            ws.State = WsState.Open;
            r.Frame();
            r.Server.Closed = true;                          // 403 "blocked": the admin panel's BLOCK
            r.Server.AccountBlocked = true;
            ws.ClosedBy(1000);
            r.Frame();
            Assert.That(r.C.RelayRefused, Is.EqualTo("blocked"));
            Assert.That(r.C.RetryT, Is.GreaterThanOrEqualTo(Cloud.REFUSED_RETRY_S));
            Assert.That(r.Server.Hellos, Is.EqualTo(1), "no hello for a blocked account");
            Assert.That(r.C.OfflineLine(), Does.StartWith("THIS ACCOUNT IS BLOCKED"));
            r.C.RetryT = 0.0;
            r.Frame();
            Assert.That(r.Net.Made.Count, Is.EqualTo(4), "... and no login while it stays blocked");
            Assert.That(r.C.RelayRefused, Is.EqualTo("blocked"));
            Assert.That(r.C.RetryT, Is.GreaterThanOrEqualTo(Cloud.REFUSED_RETRY_S));
            Assert.That(r.Server.Hellos, Is.EqualTo(1));

            r.Server.Closed = false;                         // UNBLOCK: ServerApi's next hello was answered
            r.Server.AccountBlocked = false;
            r.C.Process(0.0);
            Assert.That(r.C.RelayRefused, Is.EqualTo(""));
            Assert.That(r.C.RetryT, Is.GreaterThan(0.0).And.LessThanOrEqualTo(1.0), "unblocked: the relay again within a second");
        }

        /// relay_unit.gd _refused: "... and nothing else is: no close frame (the network), the host going away, a close
        /// after the CONNACK or before the CONNECT".
        [Test]
        public void AnyOtherCloseIsALinkThatFailed()
        {
            foreach (int code in new[] { -1, 1001, 1006, 1011 })
            {
                var r = new RelayRig(1);
                FakeWebSocketPeer ws = r.Open();
                ws.ClosedBy(code);
                r.Frame();
                Assert.That(r.C.RelayRefused, Is.EqualTo(""), "close " + RelayGolden.Number(code) + " after the CONNECT");
                Assert.That(r.C.FailN, Is.EqualTo(1));
                Assert.That(r.Server.Hellos, Is.EqualTo(0));
            }
            var before = new RelayRig(1);
            before.C.StartLobby();
            before.Ws.ClosedBy(1000);                        // before the CONNECT
            before.Frame();
            Assert.That(before.C.RelayRefused, Is.EqualTo(""), "a clean close before the CONNECT");
            Assert.That(before.C.FailN, Is.EqualTo(1));
            var after = new RelayRig(1);
            FakeWebSocketPeer up = after.Online();
            up.ClosedBy(1000);                               // after the CONNACK
            after.Frame();
            Assert.That(after.C.RelayRefused, Is.EqualTo(""), "a clean close after the CONNACK");
            Assert.That(after.C.Status, Is.EqualTo("offline"));
            Assert.That(after.C.FailN, Is.EqualTo(1));
        }

        /// relay_unit.gd _backoff, as it is there.
        [Test]
        public void TheBackOffDoublesIsCappedAndJittered()
        {
            Assert.That(Cloud.RetryDelay(1, false, 0.5), Is.EqualTo(Cloud.RETRY_MIN_S));
            Assert.That(Cloud.RetryDelay(2, false, 0.5), Is.EqualTo(2.0 * Cloud.RETRY_MIN_S));
            Assert.That(Cloud.RetryDelay(3, false, 0.5), Is.EqualTo(4.0 * Cloud.RETRY_MIN_S), "the wait doubles: 1 s, 2 s, 4 s");
            Assert.That(Cloud.RetryDelay(40, false, 0.5), Is.EqualTo(Cloud.RETRY_MAX_S), "... up to RETRY_MAX_S");
            Assert.That(Cloud.RetryDelay(40, true, 0.5), Is.EqualTo(Cloud.RETRY_MATCH_S), "RETRY_MATCH_S in a match (its other players wait for this phone)");
            double lo = Cloud.RetryDelay(1, false, 0.0);
            double hi = Cloud.RetryDelay(1, false, 1.0);
            Assert.That(lo, Is.GreaterThanOrEqualTo(0.7 * Cloud.RETRY_MIN_S - 0.001), "never under 0.7 s: no tight loop");
            Assert.That(hi, Is.LessThanOrEqualTo(1.3 * Cloud.RETRY_MIN_S + 0.001));
            Assert.That(hi - lo, Is.GreaterThan(0.5 * Cloud.RETRY_MIN_S), "each wait has its jitter");

            // the Cloud's own randf() (Godot's: random), as relay_unit.gd's Spy has it
            var c = new Cloud(null, new FakeClock(), null, null, null, null) { UpMs = -1 };
            var waits = new List<double>();
            for (int i = 0; i < 4; i++)
            {
                c.LinkFailed();
                waits.Add(c.RetryT);
                double grown = Math.Pow(2.0, i);
                Assert.That(c.RetryT, Is.InRange(0.7 * grown, 1.3 * grown), "try " + RelayGolden.Number(i + 1));
            }
            Assert.That(c.FailN, Is.EqualTo(4));
            Assert.That(waits[3], Is.GreaterThan(waits[0] * 4.0), "failed tries in a row wait longer each time");
            Assert.That(c.Status, Is.EqualTo("offline"));
            c.UpMs = 500000;                                 // a link the relay cut 2 s after taking it
            c.LinkFailed(502000);
            Assert.That(c.FailN, Is.EqualTo(5), "a link that broke soon after the relay took it counts as one more failure");
            c.UpMs = 500000;
            c.LinkFailed(500000 + Cloud.STABLE_MS);
            Assert.That(c.FailN, Is.EqualTo(1), "a good link that broke: the count starts over");
            Assert.That(c.RetryT, Is.LessThanOrEqualTo(1.3 * Cloud.RETRY_MIN_S), "back within a second or so");
            Assert.That(c.UpMs, Is.EqualTo(-1));
            for (int i = 0; i < 1000; i++)
                Assert.That(c.randf(), Is.InRange(0.0, 1.0), "randf(): 0..1");
        }

        // ---------------------------------------------------------------- the lobby

        [Test]
        public void StopLobbyClosesTheLinkWhenNothingElseNeedsIt()
        {
            var r = new RelayRig(1);
            FakeWebSocketPeer ws = r.Online();
            r.C.Peers["p"] = new GDict { { "name", "P" }, { "seen", r.Now } };
            r.C.HiKnown.Add("a");
            r.C.HiNew.Add("b");
            r.C.StopLobby();
            Assert.That(r.C.WantLobby, Is.False);
            Assert.That(r.C.Peers.IsEmpty(), Is.True, "the list emptied");
            Assert.That(r.C.HiKnown, Is.Empty);
            Assert.That(r.C.HiNew, Is.Empty);
            Assert.That(ws.Closes, Is.EqualTo(1), "nothing else needs the link: closed");
            List<byte[]> last = Mqtt.Split(ws.Sent[ws.Sent.Count - 1]);
            Assert.That(last[0][0], Is.EqualTo(0xA2), "the lobby's UNSUBSCRIBE ...");
            Assert.That(Encoding.UTF8.GetString(last[0]), Does.EndWith(Cloud.ROOT + "/lobby"));
            Assert.That(last[1], Is.EqualTo(new byte[] { 0xE0, 0x00 }), "... and the DISCONNECT on the wire before the close (_flush(true))");
            Assert.That(last.Count == 2 || (last.Count == 3 && Cloud.IsPingreq(last[2])), Is.True,
                "after it at most the PINGREQ that was due, as Godot sends it (the relay closes the link at the DISCONNECT)");
            Assert.That(r.C.Ws, Is.Null);
            Assert.That(r.C.Connected, Is.False);
            Assert.That(r.C.OutQ, Is.Empty);
            for (int k = 0; k < 50; k++)
                r.Frame(1.0);
            Assert.That(r.Net.Made.Count, Is.EqualTo(1), "and it stays closed: no lobby, no session");

            foreach (string what in new[] { "a session", "a challenge sent", "a room", "a group" })
            {
                var s = new RelayRig(1);
                FakeWebSocketPeer up = s.Online();
                if (what == "a session")
                    s.C.InSession = true;
                else if (what == "a challenge sent")
                    s.C.Outgoing = new GDict { { "id", "x" }, { "t", s.Now } };
                else if (what == "a room")
                    s.C.Room = "r0123456789abcdef";
                else
                    s.C.Grp = new GDict { { "gid", "g" } };
                s.C.StopLobby();
                Assert.That(up.Closes, Is.EqualTo(0), what + " keeps the link");
                Assert.That(s.C.Ws, Is.SameAs(up), what);
                Assert.That(s.C.Connected, Is.True, what);
                Assert.That(s.C.WantLobby, Is.False, what);
            }
        }

        [Test, Category("NotOnThePhone")]   // (repeats: the app's other tests run its code)
        public void StartLobbyLoadsTheKeyOrMakesItThenLogsIn()
        {
            var r = new RelayRig(0);
            r.Files.Files[Cloud.KeyPath()] = RelayGolden.SavedKeyFile(2);
            r.C.StartLobby();
            Assert.That(r.C.WantLobby, Is.True);
            Assert.That(r.C.MyId, Is.EqualTo(Id(2)), "the key file's player");
            Assert.That(r.Net.Made.Count, Is.EqualTo(1), "the key is there: the link at once");
            r.Ws.State = WsState.Open;
            r.Frame();
            Assert.That(r.Connects()[0].User, Is.EqualTo(Id(2)));

            // a first run: the key is made on a worker thread, then the link
            var n = new RelayRig(0);
            n.C.StartLobby();
            Assert.That(n.C.Status, Is.EqualTo("preparing"));
            Assert.That(n.C.OfflineLine(), Is.EqualTo("GETTING READY..."));
            Assert.That(n.Net.Made, Is.Empty, "no key yet: no link");
            Assert.That(n.C.Keygen, Is.Not.Null);
            Assert.That(n.C.Keygen.Wait(TimeSpan.FromSeconds(120)), Is.True, "the key was made within two minutes");
            n.Frame();
            Assert.That(n.C.HasIdentity(), Is.True);
            Assert.That(n.Files.Files.ContainsKey(Cloud.KeyPath()), Is.True, "its key file saved");
            Assert.That(n.Net.Made.Count, Is.EqualTo(1), "then the link");
            Assert.That(n.C.Status, Is.EqualTo("connecting"));

            // a key file that does not load (THE CARRY-OVER RULES): no identity, so no login at all
            var bad = new RelayRig(0);
            bad.Files.Files[Cloud.KeyPath()] = Encoding.ASCII.GetBytes("not a key");
            bad.C.StartLobby();
            for (int k = 0; k < 20; k++)
                bad.Frame(1.0);
            Assert.That(bad.C.HasIdentity(), Is.False);
            Assert.That(bad.C.Keygen, Is.Null, "no key made over it");
            Assert.That(bad.Net.Made, Is.Empty, "no login");
        }

        // ---------------------------------------------------------------- a link that went dead without closing

        [Test]
        public void AFrameGapLongerThanAwayReconnectMsMakesTheLinkNew()
        {
            var r = new RelayRig(1);
            FakeWebSocketPeer ws = r.Online();
            r.Frame(Cloud.AWAY_RECONNECT_MS / 1000.0);
            Assert.That(ws.Closes, Is.EqualTo(0), "a frame AWAY_RECONNECT_MS after the last: the link kept");
            Assert.That(r.C.Ws, Is.SameAs(ws));
            r.Frame((Cloud.AWAY_RECONNECT_MS + 1) / 1000.0);
            Assert.That(ws.Closes, Is.EqualTo(1), "longer: the link is made new");
            Assert.That(r.Net.Made.Count, Is.EqualTo(2), "at once: the frame's time is past the retry's wait");
            Assert.That(r.C.Ws, Is.SameAs(r.Ws));
            Assert.That(r.C.FailN, Is.EqualTo(1));
        }

        [Test]
        public void AnOwnMessageNotBackInEchoWaitMsMakesTheLinkNew()
        {
            foreach (string what in new[] { "announce", "pingreq" })
            {
                var r = new RelayRig(1);
                FakeWebSocketPeer ws = r.Online();
                long next = r.Now + 16;
                if (what == "announce")
                {
                    r.C.EchoTs = 7;
                    r.C.EchoMs = next - Cloud.ECHO_WAIT_MS + 1;
                }
                else
                    r.C.PingreqMs = next - Cloud.ECHO_WAIT_MS + 1;
                r.Frame();
                Assert.That(ws.Closes, Is.EqualTo(0), what + ": ECHO_WAIT_MS - 1 ms");
                r.Frame(0.001);
                Assert.That(ws.Closes, Is.EqualTo(1), what + " not back in ECHO_WAIT_MS: the link is dead");
                Assert.That(r.C.Ws, Is.Null);
                Assert.That(r.C.Connected, Is.False);
                Assert.That(r.C.EchoTs + r.C.PingreqMs, Is.EqualTo(0), "forgotten with the link");
                Assert.That(r.C.Status, Is.EqualTo("offline"));
            }
        }

        [Test]
        public void InAMatchAwayMsOfSilenceMakesTheLinkNewAndThisPhoneIsAway()
        {
            var r = new RelayRig(1);
            FakeWebSocketPeer ws = r.Online();
            r.C.InSession = true;
            r.C.SessionMs = r.Now;
            r.C.LastHeard = r.Now;
            long next = r.Now + 16;
            r.C.LastRxMs = next - Cloud.AWAY_MS;
            r.Frame();
            Assert.That(ws.Closes, Is.EqualTo(0), "AWAY_MS: not yet");
            Assert.That(r.C.Absent, Is.False);
            long heard = r.C.LastRxMs;
            r.Frame(0.001);
            Assert.That(ws.Closes, Is.EqualTo(1), "nothing heard for longer than AWAY_MS in a match: a dead link");
            Assert.That(r.C.Absent, Is.True, "this phone is away from its match meanwhile");
            Assert.That(r.C.AbsentMs, Is.EqualTo(heard), "since it last heard the relay");
            Assert.That(r.C.Rejoining(), Is.True);
            Assert.That(r.C.InSession, Is.True, "the match goes on");
            Assert.That(r.C.RetryT, Is.LessThanOrEqualTo(Cloud.RETRY_MATCH_S));
        }

        // ---------------------------------------------------------------- the app away (_notification)

        [Test]
        public void AnAppPauseLongerThanAwayReconnectMsMakesTheLinkNew()
        {
            var r = new RelayRig(1);
            FakeWebSocketPeer ws = r.Online();
            r.C.PauseChanged(true);
            Assert.That(r.C.PausedUnix, Is.EqualTo(r.Clock.UnixTime));
            r.Clock.UnixTime += 59.0;                        // asleep 59 s: the tick clock stood still
            r.C.PauseChanged(false);
            Assert.That(r.C.AwayWallMs, Is.EqualTo(59000));
            Assert.That(r.C.PausedUnix, Is.EqualTo(0.0));
            r.Frame();
            Assert.That(ws.Closes, Is.EqualTo(0), "59 s away: the link kept");
            Assert.That(r.C.AwayWallMs, Is.EqualTo(0));
            r.C.PauseChanged(true);
            r.Clock.UnixTime += 61.0;
            r.C.PauseChanged(false);
            r.Frame();
            Assert.That(ws.Closes, Is.EqualTo(1), "61 s away: the link is made new (a phone network may have dropped it)");
            Assert.That(r.C.Ws, Is.Null);
            Assert.That(r.C.FailN, Is.EqualTo(1));
            r.FramesUntil(() => r.Net.Made.Count == 2, 0.25, 8);
        }

        [Test]
        public void BackFromAPauseOfflineTheRelayIsAskedAgainSoon()
        {
            var r = new RelayRig(1);
            r.C.WantLobby = true;
            r.C.RetryT = 8.0;
            r.C.PauseChanged(false);
            Assert.That(r.C.RetryT, Is.EqualTo(8.0), "no pause before: nothing");
            Assert.That(r.C.AwayWallMs, Is.EqualTo(0));
            r.C.PauseChanged(true);
            r.Clock.UnixTime += 5.0;
            r.C.PauseChanged(false);
            Assert.That(r.C.RetryT, Is.EqualTo(0.5), "offline: the network may be back with the app");
            Assert.That(r.C.AwayWallMs, Is.EqualTo(5000));

            var refused = new RelayRig(1);
            refused.C.WantLobby = true;
            refused.C.RelayRefused = "refused";
            refused.C.RetryT = 345.0;
            refused.C.PauseChanged(true);
            refused.Clock.UnixTime += 5.0;
            refused.C.PauseChanged(false);
            Assert.That(refused.C.RetryT, Is.EqualTo(345.0), "a refusal's wait stays");
        }

        // ---------------------------------------------------------------- away from a match (run_tests.gd)

        /// run_tests.gd: a frame gap while the match loads, and in the first seconds after the arena appears, is not
        /// being away; a longer one is: the match is kept and this phone rejoins it; away about as long as the other
        /// phone waits (the grace), or asleep through the match, this phone ends it as "connection lost" (end_session).
        [Test]
        public void AFrameGapWhileTheMatchLoadsIsNotBeingAway()
        {
            var clock = new FakeClock { TicksUs = 1000L * 1000 * 1000 };
            var c = new Cloud(null, clock, new MemoryFileStore(), null, null, new RecordingLog());
            var ended = new List<string>();
            c.SessionEnded += ended.Add;
            c.InSession = true;                              // (as the room handshake starts it: _on_room, not ported, OWNER CHANGE)
            c.SessionMs = clock.TicksMs;
            c.Process(0.016);
            Assert.That(c.InSession, Is.True, "a normal frame keeps the session");
            c.CheckAway(c.FrameMs + Cloud.AWAY_MS + 2000);
            Assert.That(c.InSession, Is.True);
            Assert.That(ended, Is.Empty);
            Assert.That(c.Absent, Is.False, "a frame gap while the match loads (shaders compile) is not being away");
            Assert.That(c.Rejoining(), Is.False);
            c.EventReceived += ArenaUp;
            c.CheckAway(c.FrameMs + 16);
            c.CheckAway(c.FrameMs + Cloud.AWAY_MS + 2000);
            Assert.That(c.InSession, Is.True);
            Assert.That(ended, Is.Empty);
            Assert.That(c.Absent, Is.False, "nor is one in the first seconds after the arena appears");
            c.CheckAway(c.FrameMs + Cloud.LOAD_STALL_MS);
            Assert.That(c.InSession, Is.True, "a frame gap shorter than the other phone waits keeps the session");
            Assert.That(c.Absent, Is.True);
            c.CheckAway(c.FrameMs + Cloud.AWAY_MS + 500);
            Assert.That(c.InSession, Is.True, "a phone away a while keeps its match");
            Assert.That(ended, Is.Empty);
            Assert.That(c.Rejoining(), Is.True, "(AWAY, back it waits for the other phone's word)");
            c.CheckAway(c.FrameMs + Cloud.SELF_GRACE_MS + 500);
            c.EventReceived -= ArenaUp;
            Assert.That(c.InSession, Is.False, "a phone away about as long as the other one waits (the grace) ends its match");
            Assert.That(ended, Is.EqualTo(new[] { "connection lost" }), "as connection lost");
            Assert.That(c.LastEndReason, Is.EqualTo("connection lost"));

            var s = new Cloud(null, clock, new MemoryFileStore(), null, null, new RecordingLog());
            var slept = new List<string>();
            s.SessionEnded += slept.Add;
            s.InSession = true;
            s.Process(0.016);
            s.PauseChanged(true);
            s.PausedUnix -= 30.0;                            // asleep for 30 s: the tick clock stood still
            s.PauseChanged(false);
            s.Process(0.016);
            Assert.That(s.InSession, Is.True, "a phone that slept 30 s keeps its match");
            Assert.That(slept, Is.Empty);
            Assert.That(s.Rejoining(), Is.True, "and rejoins it");
            Assert.That(s.AbsentMs, Is.EqualTo(clock.TicksMs - 30000));
            s.PauseChanged(true);
            s.PausedUnix -= 100.0;                           // then 100 s more: past the grace
            s.PauseChanged(false);
            s.Process(0.016);
            Assert.That(s.InSession, Is.False, "a phone that slept through the match ends it");
            Assert.That(slept, Is.EqualTo(new[] { "connection lost" }), "as connection lost");
        }

        [Test]
        public void TheAwayRulesOfAMatch()
        {
            var clock = new FakeClock { TicksUs = 1000L * 1000 * 1000 };
            var c = new Cloud(null, clock, null, null, null, null);
            c.NoteAbsent(5000);
            Assert.That(c.Absent, Is.False, "no session: never absent");
            Assert.That(c.LoadStall(5), Is.False);
            Assert.That(c.ListenMs, Is.EqualTo(-1));
            c.InSession = true;
            Assert.That(c.LoadStall(5), Is.True, "in a session whose arena does not listen yet: loading");
            c.NoteAbsent(5000);
            Assert.That(c.Absent && c.Rejoin, Is.True);
            Assert.That(c.AbsentMs, Is.EqualTo(5000));
            c.NoteAbsent(9000);
            Assert.That(c.AbsentMs, Is.EqualTo(5000), "away at least that long");
            c.NoteAbsent(3000);
            Assert.That(c.AbsentMs, Is.EqualTo(3000));
            c.Present(clock.TicksMs);
            Assert.That(c.Absent, Is.False);
            Assert.That(c.BackMs, Is.EqualTo(clock.TicksMs));
            Assert.That(c.Rejoining(), Is.True, "back: it waits for the other phone's \"sync\"");
            clock.TicksUs += Cloud.REJOIN_WAIT_MS * 1000;
            Assert.That(c.Rejoining(), Is.False, "REJOIN_WAIT_MS at most");
            c.ResumeWait = true;
            Assert.That(c.Rejoining(), Is.True, "... unless its arena waits however long it takes");
            c.Rejoined();
            Assert.That(c.Rejoining(), Is.False);
            Assert.That(c.Rejoin || c.ResumeWait, Is.False);

            var events = new List<string>();
            c.PeerAwayChanged += (id, away) => events.Add(id + (away ? " away" : " back"));
            c.SetAway("x", true);
            Assert.That(events, Is.Empty, "an arena that does not listen takes nobody for away");
            c.EventReceived += ArenaUp;
            c.SetAway("", true);
            c.SetAway("x", false);
            Assert.That(events, Is.Empty, "no id, or no change: nothing");
            c.SetAway("x", true);
            c.SetAway("x", true);
            Assert.That(events, Is.EqualTo(new[] { "x away" }));
            Assert.That(c.PeerIsAway("x"), Is.True);
            c.Absent = true;
            c.SetAway("y", true);
            Assert.That(c.PeerIsAway("y"), Is.False, "an absent phone hears nobody: it takes nobody for away");
            c.SetAway("x", false);
            Assert.That(events, Is.EqualTo(new[] { "x away", "x back" }), "heard again");
            c.AwayIds["z"] = true;
            c.Rejoin = true;
            c.ResetAway();
            Assert.That(c.Absent || c.Rejoin || !c.AwayIds.IsEmpty(), Is.False, "the session (re)starts: nobody away");
            c.EventReceived -= ArenaUp;

            Assert.That(c.LeftMembers(), Is.Empty, "not an all-human match");
            c.SessionMulti = true;
            c.Multi = new GDict { { "left", new GDict { { "a", true }, { "b", true } } } };
            Assert.That(c.LeftMembers(), Is.EqualTo(new object[] { "a", "b" }));
            c.Multi = new GDict();
            Assert.That(c.LeftMembers(), Is.Empty);
        }

        /// A match player silent AWAY_AFTER_MS is AWAY (peer_away_changed) until its arena speaks again (_last_live: a
        /// phone that only says it is loading stays AWAY).
        [Test]
        public void AnOpponentSilentAwayAfterMsIsAway()
        {
            var r = new RelayRig(1);
            r.Online();
            var events = new List<string>();
            r.C.PeerAwayChanged += (id, away) => events.Add(id + (away ? " away" : " back"));
            r.C.EventReceived += ArenaUp;
            r.C.InSession = true;
            r.C.SessionMs = r.Now;
            r.C.Opponent = new GDict { { "id", "x" }, { "name", "XENA" }, { "bundle", "default" } };
            long heard = r.Now;
            r.C.LastHeard = heard;
            r.C.LastLive = heard;
            for (int k = 0; k < 3; k++)
            {
                r.C.LastRxMs = r.Now;                    // (the relay brings the room's pings meanwhile)
                r.Frame(1.0);
            }
            Assert.That(events, Is.Empty, "AWAY_AFTER_MS: not yet");
            r.Frame(0.001);
            Assert.That(events, Is.EqualTo(new[] { "x away" }), "silent longer than AWAY_AFTER_MS");
            Assert.That(r.C.PeerIsAway("x"), Is.True);
            r.C.LastHeard = r.Now;                         // it says it is loading (LOAD_KINDS)
            r.Frame();
            Assert.That(events.Count, Is.EqualTo(1), "an AWAY phone stays so while it only says it is loading");
            r.C.LastLive = r.Now;
            r.Frame();
            Assert.That(events, Is.EqualTo(new[] { "x away", "x back" }), "its arena speaks again");
        }

        // ---------------------------------------------------------------- the lobby's list, the invites

        [Test]
        public void APlayerUnheardForPeerTimeoutMsLeavesTheList()
        {
            var r = new RelayRig(1);
            r.Online();
            int changed = 0;
            r.C.PeersChanged += () => changed++;
            long next = r.Now + 16;
            r.C.Peers["old"] = new GDict { { "name", "OLD" }, { "seen", next - Cloud.PEER_TIMEOUT_MS - 1 } };
            r.C.Peers["edge"] = new GDict { { "name", "EDGE" }, { "seen", next - Cloud.PEER_TIMEOUT_MS } };
            r.C.Peers["new"] = new GDict { { "name", "NEW" }, { "seen", next } };
            r.Frame();
            Assert.That(r.C.Peers.Keys(), Is.EqualTo(new[] { "edge", "new" }), "unheard longer than PEER_TIMEOUT_MS: off the list");
            Assert.That(changed, Is.EqualTo(1), "peers_changed once");
            r.Frame();
            Assert.That(r.C.Peers.Keys(), Is.EqualTo(new[] { "new" }));
            Assert.That(changed, Is.EqualTo(2));
            r.Frame();
            Assert.That(changed, Is.EqualTo(2), "nobody gone: no signal");
        }

        /// net_security_unit.gd 3: "a quick challenge waits QUICK_TIMEOUT_MS, a friend's INVITE_TIMEOUT_MS; the search
        /// tells no answer from a decline"; a group invite and a challenge here wait INVITE_TIMEOUT_MS. (The challenge
        /// called off: cancel_invite, the social lane's STEP 2d; a stub keeps it until then.)
        [Test]
        public void InvitesThatWaitedTooLongEnd()
        {
            var c = new Cloud(null, new FakeClock(), null, null, null, null);
            var answers = new List<string>();
            c.InviteAnswered += (ok, who) => answers.Add((ok ? "yes " : "no ") + who + (c.InviteUnanswered ? " unanswered" : ""));
            const long t = 1000000;
            c.Outgoing = new GDict { { "id", "o" }, { "name", "OTHER" }, { "t", t }, { "quick", true } };
            c.TickInvites(t + Cloud.QUICK_TIMEOUT_MS - 500);
            Assert.That(answers, Is.Empty, "a quick challenge waits for its answer");
            c.TickInvites(t + Cloud.QUICK_TIMEOUT_MS + 500);
            Assert.That(answers, Is.EqualTo(new[] { "no OTHER unanswered" }), "five seconds without an answer: the quick challenge is over (unanswered)");

            answers.Clear();
            c.InviteUnanswered = false;
            c.Outgoing = new GDict { { "id", "o" }, { "name", "OTHER" }, { "t", t } };
            c.TickInvites(t + Cloud.QUICK_TIMEOUT_MS + 500);
            Assert.That(answers, Is.Empty, "a friend's challenge still waits for the person");
            c.TickInvites(t + Cloud.INVITE_TIMEOUT_MS);
            Assert.That(answers, Is.Empty, "INVITE_TIMEOUT_MS: not yet");
            c.TickInvites(t + Cloud.INVITE_TIMEOUT_MS + 500);
            Assert.That(answers, Is.EqualTo(new[] { "no OTHER unanswered" }));

            answers.Clear();
            c.Outgoing = new GDict { { "id", "o" }, { "name", "OTHER" }, { "t", t }, { "quick", true }, { "took", true } };
            c.TickInvites(t + Cloud.QUICK_TIMEOUT_MS + 500);
            Assert.That(answers, Is.Empty, "once its \"acc\" came a quick challenge waits for the room, not five seconds");
            c.TickInvites(t + Cloud.INVITE_TIMEOUT_MS + 500);
            Assert.That(answers.Count, Is.EqualTo(1), "and still ends when the room never comes");

            answers.Clear();
            c.InSession = true;
            c.TickInvites(t + Cloud.INVITE_TIMEOUT_MS + 500);
            Assert.That(answers, Is.Empty, "in a match: no challenge times out");
            c.InSession = false;

            int group = 0, cancelled = 0;
            c.GroupChanged += () => group++;
            c.InviteCancelled += () => cancelled++;
            c.Outgoing = new GDict();
            c.Ginv = new GDict { { "id", "g" }, { "t", t } };
            c.Incoming = new GDict { { "id", "i" }, { "t", t } };
            c.TickInvites(t + Cloud.INVITE_TIMEOUT_MS);
            Assert.That(group + cancelled, Is.EqualTo(0));
            c.TickInvites(t + Cloud.INVITE_TIMEOUT_MS + 1);
            Assert.That(c.Ginv.IsEmpty() && c.Incoming.IsEmpty(), Is.True, "a group invite and a challenge here wait INVITE_TIMEOUT_MS");
            Assert.That(group, Is.EqualTo(1));
            Assert.That(cancelled, Is.EqualTo(1));
            Assert.That(answers, Is.Empty);
        }

        // ---------------------------------------------------------------- the room (_tick_room)

        /// run_tests.gd: "an accepted challenge waits for its room handshake", "... whose room handshake never comes gives
        /// up". (The room left: _leave_room, the social lane's STEP 2d.)
        [Test]
        public void AChallengeAcceptedHereGivesUpWhenItsRoomNeverComes()
        {
            var clock = new FakeClock { TicksUs = 1000L * 1000 * 1000 };
            var c = new Cloud(null, clock, null, null, null, null);
            var failed = new List<string>();
            c.InviteFailed += who => failed.Add(who);
            c.Room = "0123456789abcdef0123456789abcdef";
            c.AcceptMs = clock.TicksMs;
            c.Opponent = new GDict { { "id", "x" }, { "name", "XENA" }, { "bundle", "default" } };
            c.TickRoom(0.1);
            Assert.That(failed, Is.Empty, "an accepted challenge waits for its room handshake");
            Assert.That(c.JoinT, Is.EqualTo(1.0), "a join every second meanwhile (the match room's \"join\": not ported)");
            c.TickRoom(0.1, c.AcceptMs + Cloud.JOIN_TIMEOUT_MS);
            Assert.That(failed, Is.Empty);
            c.TickRoom(0.1, c.AcceptMs + Cloud.JOIN_TIMEOUT_MS + 100);
            Assert.That(failed, Is.EqualTo(new[] { "XENA" }), "an accepted challenge whose room handshake never comes gives up");
        }

        [Test]
        public void ASessionWhoseArenaLoadsSendsKeepAlivesThenPingsOnceItIsUp()
        {
            var clock = new FakeClock { TicksUs = 1000L * 1000 * 1000 };
            var c = new Cloud(null, clock, null, null, null, null);
            c.InSession = true;
            c.SessionMs = clock.TicksMs;
            c.KeepT = 0.0;
            c.TickRoom(0.1);
            Assert.That(c.KeepT, Is.EqualTo(1.0), "a session whose arena still loads sends keep-alives");
            c.TickRoom(0.1);
            Assert.That(c.KeepT, Is.EqualTo(0.9).Within(1e-12));
            c.TickRoom(5.0, c.SessionMs + Cloud.LOAD_KEEP_MS);
            Assert.That(c.KeepT, Is.EqualTo(0.9).Within(1e-12), "none after LOAD_KEEP_MS");
            Assert.That(c.PingN, Is.EqualTo(0), "no room ping while the arena loads");

            c.EventReceived += ArenaUp;
            long now = clock.TicksMs;
            for (int i = 1; i <= 6; i++)
                c.TickRoom(Cloud.PEER_PING_S, now + 2000 * i);
            Assert.That(c.PingN, Is.EqualTo(6), "a numbered ping every PEER_PING_S once the arena is up");
            Assert.That(c.PeerPings.Keys, Is.EquivalentTo(new long[] { 3, 4, 5, 6 }), "the last four kept");
            Assert.That(c.PeerPings[6], Is.EqualTo(now + 12000));
            Assert.That(c.PeerPingT, Is.EqualTo(Cloud.PEER_PING_S));
            c.EventReceived -= ArenaUp;
        }

        /// The custom-room join: a host that no longer answers ends it (join_state "none"). (Its asks need the
        /// profile and the room's tag: the social lane's STEP 3 tests them.)
        [Test]
        public void AJoinWhoseHostNoLongerAnswersEnds()
        {
            var clock = new FakeClock { TicksUs = 1000L * 1000 * 1000 };
            var c = new Cloud(null, clock, null, null, null, null);
            int changed = 0;
            c.RoomChanged += () => changed++;
            long t = clock.TicksMs;
            c.Join = new GDict { { "code", "123456" }, { "key", new byte[32] }, { "t", t }, { "ask_t", 100.0 } };
            c.JoinState = "asking";
            c.TickRoom(0.1, t + Cloud.JOIN_TIMEOUT_MS);
            Assert.That(c.JoinState, Is.EqualTo("asking"));
            Assert.That(GV.Float(c.Join["ask_t"]), Is.EqualTo(99.9).Within(1e-9), "the next ask counts down");
            c.TickRoom(0.1, t + Cloud.JOIN_TIMEOUT_MS + 1);
            Assert.That(c.JoinState, Is.EqualTo("none"), "no answer for JOIN_TIMEOUT_MS: the room is gone");
            Assert.That(changed, Is.EqualTo(1));
            c.JoinState = "wrong";
            c.TickRoom(0.1, t + 10 * Cloud.JOIN_TIMEOUT_MS);
            Assert.That(c.JoinState, Is.EqualTo("wrong"), "an answered join stays as it is");
            Assert.That(changed, Is.EqualTo(1));
        }

        // ---------------------------------------------------------------- the node check's input

        /// from_unity/relay_login.txt is what a frame of this code makes now (CloudConnectionGoldenMaker wrote it; the
        /// node check read it), byte for byte but for the CONNECT's client id (10 random bytes, new for every
        /// connection): if this fails, make it again, run check_relay_login.mjs and commit both files.
        [Test]
        public void TheNodeChecksLoginsAreWhatAFrameMakes()
        {
            List<GoldenLine> made = RelayGolden.FromUnityLogins();
            Assert.That(made.Count, Is.EqualTo(3));
            for (int n = 1; n <= 3; n++)
            {
                GoldenLine had = made[n - 1], has = RelayGolden.Line(FrameLogin.Line(n), "a frame's login");
                string what = "key " + RelayGolden.Number(n);
                Assert.That(had.Kind, Is.EqualTo(has.Kind), what);
                Assert.That(had.Fields.Keys, Is.EquivalentTo(has.Fields.Keys), what);
                foreach (KeyValuePair<string, string> f in has.Fields)
                {
                    if (f.Key != "connect")
                        Assert.That(had.Get(f.Key), Is.EqualTo(f.Value), what + ": " + f.Key);
                }
                byte[] before = RelayGolden.Hex(had.Get("connect")), now = RelayGolden.Hex(has.Get("connect"));
                string id = Mqtt.ReadConnect(before).ClientId;
                Assert.That(id, Does.Match("^lw[0-9a-f]{20}$"), what);
                Assert.That(Mqtt.ReadConnect(now).ClientId, Is.Not.EqualTo(id), what + ": a client id of its own each connection");
                Assert.That(Mqtt.WithClientId(now, id), Is.EqualTo(before), what + ": the CONNECT, but for its client id");
            }
        }
    }

    // ==================================================================================================================
    // What the environment switches outside a release build (the Unity Editor and dotnet; a player build never reads
    // them, so not a golden suite).

    public class CloudConnectionEnvTests
    {
        static void WithEnv(string name, string value, Action body)
        {
            string was = Environment.GetEnvironmentVariable(name);
            Environment.SetEnvironmentVariable(name, value);
            try
            {
                body();
            }
            finally
            {
                Environment.SetEnvironmentVariable(name, was);
            }
        }

        /// relay_url() as Godot gave it at the pin (relay_login.txt relay_url), where no LW_MQTT_URL meant RELAY_URL
        /// wherever it ran: now a player build's case (it never reads the variable: RelayUrlFrom's playerBuild). This
        /// run is not one, so without the variable its relay is RelayConfig.DeadUrl, never the live one by accident.
        [Test]
        public void LwMqttUrlNamesTheChecksRelay()
        {
            foreach (GoldenLine c in RelayGolden.LoginCases("relay_url"))
            {
                string env = c.Get("env");
                Assert.That(RelayConfig.RelayUrlFrom(env, env == ""), Is.EqualTo(c.Get("url")), "relay_url with LW_MQTT_URL=" + env);
                Assert.That(RelayConfig.RelayUrlFrom(env, true), Is.EqualTo(Cloud.RELAY_URL), "a player build reads no LW_MQTT_URL=" + env);
                string here = env == "" ? RelayConfig.DeadUrl : c.Get("url");
                WithEnv("LW_MQTT_URL", env == "" ? null : env, () => Assert.That(Cloud.RelayUrl(), Is.EqualTo(here), "LW_MQTT_URL=" + env));
            }
        }

        /// (a) This run is not a player build (dotnet; the Unity Editor alike): without LW_MQTT_URL its relay is
        /// RelayConfig.DeadUrl, the discard port of this machine, never RELAY_URL (the owner's rule: local tests never
        /// touch the live servers). The live relay gate lets it through (this machine: a test relay), so the lobby
        /// tries its link there at once, without the hello the dead server never answers; nothing listens, so each try
        /// closes before it opens (offline, the lobby's NO INTERNET line, the next try after retry_delay), and no try
        /// ever goes to the live relay.
        [Test]
        public void WithoutLwMqttUrlTheLobbyTriesTheDeadPortNeverTheLiveRelay()
        {
            Assert.That(RelayConfig.PlayerBuild, Is.False, "dotnet, as the Unity Editor, is no player build");
            Assert.That(RelayConfig.DeadUrl, Is.EqualTo("ws://127.0.0.1:9"), "the discard port of this machine");
            Assert.That(RelayConfig.RelayUrlFrom("", false) == RelayConfig.DeadUrl && RelayConfig.RelayUrlFrom(null, false) == RelayConfig.DeadUrl,
                Is.True, "the seam: no variable outside a player build");
            Assert.That(LiveRelayGate.IsTestRelay(RelayConfig.DeadUrl), Is.True, "this machine: a test relay");
            WithEnv("LW_MQTT_URL", null, () =>
            {
                Assert.That(Cloud.RelayUrl(), Is.EqualTo(RelayConfig.DeadUrl));
                var r = new RelayRig(1, liveWrites: false);
                r.Server.HelloOk = false;              // (the dead server answers no hello)
                r.C.StartLobby();
                Assert.That(r.Net.Made.Count, Is.EqualTo(1), "tried at once, as a test relay is");
                for (int k = 0; k < 600; k++)          // 5 minutes of the lobby
                {
                    if (r.Ws.State == WsState.Connecting)
                        r.Ws.ClosedBy(-1);             // (nothing listens there: closed before it opened)
                    r.Frame(0.5);
                    if (k == 0)
                    {
                        Assert.That(r.C.Ws, Is.Null, "the try failed");
                        Assert.That(r.C.Status, Is.EqualTo("offline"));
                        Assert.That(r.C.OfflineLine(), Is.EqualTo(CloudConnectionGoldenTests.OwnerChange15Dec("NO INTERNET: RETRYING... OR TAP PLAY WITHOUT INTERNET")),
                            "Godot's line as this game says it while PLAY WITHOUT INTERNET is hidden (OWNER CHANGE 15 Dec)");
                        Assert.That(r.C.OfflineLine(), Is.EqualTo("NO INTERNET: RETRYING... TRAINING STILL WORKS"));
                    }
                }
                Assert.That(r.Net.Made.Count, Is.GreaterThan(5), "it kept trying, as with no internet");
                foreach (FakeWebSocketPeer ws in r.Net.Made)
                {
                    Assert.That(ws.Url, Is.EqualTo(RelayConfig.DeadUrl), "every try: the dead port");
                    Assert.That(ws.Sent, Is.Empty, "nothing sent");
                }
                Assert.That(r.C.SentConnect, Is.False, "no login");
                Assert.That(r.Log.Lines, Is.Empty, "the gate refused nothing: nothing went for the live relay");
            });
        }

        /// (b) LW_MQTT_URL wins outside a player build: the checks' relay, a reserved test name, or any relay a run names
        /// on purpose (the live one too: a person's choice, never a default).
        [Test]
        public void AnLwMqttUrlWinsOverTheDeadPort()
        {
            foreach (string url in new[] { "ws://127.0.0.1:47821/mqtt", "ws://localhost:47821", "wss://relay.test/mqtt", Cloud.RELAY_URL })
            {
                Assert.That(RelayConfig.RelayUrlFrom(url, false), Is.EqualTo(url), "the seam: LW_MQTT_URL " + url);
                WithEnv("LW_MQTT_URL", url, () => Assert.That(Cloud.RelayUrl(), Is.EqualTo(url), "LW_MQTT_URL " + url));
            }
        }

        /// (c) A player build (an APK: RelayConfig.PlayerBuild true) talks to RELAY_URL whatever the environment says: it
        /// never reads LW_MQTT_URL (Cloud.RelayUrl), and the seam gives RELAY_URL for any value, none, or the dead port's.
        [Test]
        public void APlayerBuildTalksToRelayUrlWhateverTheEnvironmentSays()
        {
            foreach (string env in new[] { "", null, "ws://127.0.0.1:47821/mqtt", "wss://relay.test/mqtt", RelayConfig.DeadUrl })
                Assert.That(RelayConfig.RelayUrlFrom(env, true), Is.EqualTo(Cloud.RELAY_URL), "a player build with " + (env ?? "null"));
        }

        /// cloud_check.gd's start: start_lobby against the checks' relay (LW_MQTT_URL: tests/mqtt_mock.gd, which has no
        /// game server of its own) logs in at once, without the server's hello.
        [Test]
        public void TheChecksRelayIsLoggedInToAtOnce()
        {
            const string mock = "ws://127.0.0.1:47821/mqtt";
            WithEnv("LW_MQTT_URL", mock, () =>
            {
                var r = new RelayRig(1);
                r.Server.HelloOk = false;
                r.C.StartLobby();
                Assert.That(r.Net.Made.Count, Is.EqualTo(1), "a test relay: at once");
                Assert.That(r.Ws.Url, Is.EqualTo(mock));
                r.Ws.State = WsState.Open;
                r.Frame();
                List<Mqtt.Connect> sent = r.Connects();
                Assert.That(sent.Count, Is.EqualTo(1));
                Assert.That(sent[0].User, Is.EqualTo(r.C.MyId));
                Assert.That(sent[0].Password, Is.EqualTo(Cloud.RelayPassword(r.C.UnixMs(), RelayGolden.Key(1))));
            });
        }

        [Test]
        public void LwAwayGraceMsShortensTheGraceForChecks()
        {
            foreach (string[] c in new[]
                     {
                         new[] { "5000", "5000" }, new[] { "12000", "12000" }, new[] { "100", "5000" }, new[] { "-7", "5000" },
                         new[] { "+6000", "6000" }, new[] { "abc", "0" }, new[] { "12abc", "0" }, new[] { "", "0" }, new[] { null, "0" },
                     })
            {
                WithEnv("LW_AWAY_GRACE_MS", c[0], () =>
                {
                    var cloud = new Cloud(null, new FakeClock(), null, null, null, null);
                    cloud.Ready();
                    Assert.That(cloud.GraceOverride, Is.EqualTo(long.Parse(c[1], CultureInfo.InvariantCulture)), "LW_AWAY_GRACE_MS=" + (c[0] ?? "(unset)"));
                    Assert.That(cloud.GraceMs(), Is.EqualTo(c[1] == "0" ? Cloud.AWAY_GRACE_MS : long.Parse(c[1], CultureInfo.InvariantCulture)));
                });
            }
        }
    }

    // ==================================================================================================================

    /// Makes THE NODE CHECK's input, only when asked for by name with WA_MAKE_GOLDENS=relay: the login of each golden
    /// test key as a frame of this code makes it (FrameLogin), to Goldens/Relay/from_unity/relay_login.txt. Then
    /// `node LoneWolfArena/Unity/Goldens/Relay/check_relay_login.mjs` checks them with the relay's own code and writes
    /// relay_login_node.txt, which CloudConnectionGoldenTests reads. It writes into the Goldens folder: not a golden
    /// suite, never run on the phone.
    public class CloudConnectionGoldenMaker
    {
        [Test, Explicit("writes Goldens/Relay/from_unity/relay_login.txt (WA_MAKE_GOLDENS=relay)")]
        public void MakeTheLoginsForTheRelaysOwnCode()
        {
            if (Environment.GetEnvironmentVariable("WA_MAKE_GOLDENS") != "relay")
                Assert.Ignore("WA_MAKE_GOLDENS=relay makes the node check's logins");
            string was = Environment.GetEnvironmentVariable("LW_MQTT_URL");
            Environment.SetEnvironmentVariable("LW_MQTT_URL", Cloud.RELAY_URL);   // (a phone's relay: the sockets are fakes)
            Services.Reset();
            CarryOver.ResetForTests();
            try
            {
                var text = new StringBuilder();
                text.Append("# THE LOGIN REVERSE GOLDEN of the Unity port (THE NODE CHECK's input, PLAN 7 kind 8): the relay logins a frame of\n");
                text.Append("# Cloud (Cloud.Connection.cs, Cloud.Mqtt.cs) made on a FakeWebSocketPeer with the golden TEST KEYS of Goldens/Crypto\n");
                text.Append("# (no account ever uses them), the phone's clock 13 h behind the game's server (IServerLink.ServerOffset), made by\n");
                text.Append("# CloudConnectionGoldenMaker; check_relay_login.mjs checks them with the relay's own code (relay_login_node.txt).\n");
                text.Append("# login  key=<golden key n>  user=<CONNECT user>  phone_ms=<the phone's unix ms>  offset_ms=<ServerOffset>  ts=<the\n");
                text.Append("#        password's time>  password=<CONNECT password>  connect=<the CONNECT packet as Cloud sent it, hex>\n");
                for (int n = 1; n <= 3; n++)
                    text.Append(FrameLogin.Line(n)).Append('\n');
                Directory.CreateDirectory(RelayGolden.FromUnityDir);
                File.WriteAllText(Path.Combine(RelayGolden.FromUnityDir, RelayGolden.FromUnityLoginFile), text.ToString(), new UTF8Encoding(false));
                TestContext.WriteLine("wrote from_unity/" + RelayGolden.FromUnityLoginFile);
            }
            finally
            {
                Environment.SetEnvironmentVariable("LW_MQTT_URL", was);
                Services.Reset();
                CarryOver.ResetForTests();
            }
        }
    }
}
