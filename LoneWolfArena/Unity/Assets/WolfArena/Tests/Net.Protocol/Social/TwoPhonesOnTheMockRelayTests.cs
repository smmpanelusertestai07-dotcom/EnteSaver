// Social lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Social/TwoPhonesOnTheMockRelayTests.cs (NUnit; dotnet and
// Unity). STEP 2e: two C# Clouds, each a phone of its own (its user:// in memory, its GameState started as game.gd _ready
// starts it, its key file, its Cloud made as RegisterNet makes it: behind THE LIVE RELAY GATE), against the Godot game's
// own mock relay (tests/mqtt_mock.gd at the pin 19eeff1, Godot 4.7.2 headless) on 127.0.0.1:47831, pointed at it the way
// cloud.gd's relay_url() allows outside a release build (LW_MQTT_URL). The mock holds each login and every topic to the
// relay's rules, keeps the retained messages as the relay does and hands them to a later SUBSCRIBE (RETAIN set), and
// prints "RELAY RULE BROKEN" for whatever the relay would refuse. What goes between the two phones is the lobby's, as the
// Godot checks run it between two games:
// - tests/quick_check.gd: two phones online see each other in the lobby (its QUICK MATCH search and the match are the
//   match server's: the OWNER CHANGE of 5 Dec 22:40); a quick challenge to a phone that searches for nothing is
//   declined at once and never shown, as cloud.gd's _on_inbox does;
// - tests/group_lobby_unit.gd _presence, over the relay: the signed announce lists each phone on the other, IN A MATCH
//   while it plays (its "im"), ONLINE again after, and its signed bye takes it off at once;
// - a duel challenge and its answers (cloud.gd invite, answer, cancel_invite: DECLINE, CANCEL, ACCEPT and the call-off
//   after it, the "can" an accepted challenge hears); the room's "join" that would start the match is the match
//   server's (OWNER CHANGE: Cloud.QuickMatch.cs's top), so no session starts on the phones;
// - a friend request, its answer and a friend's chat line between two phones online (relay_e2e_check.gd and
//   room_check.gd send them between two games), and every copy the relay kept of them deleted once read;
// - tests/relay_e2e_check.gd's friends through what the relay keeps (fb1, fa1, fb2, fa2: each message sent while the
//   other phone is OFFLINE; between its runs each phone's app starts again on its own files, as the check's runs are
//   games one after the other), with relay_unit.gd _topics' retained writes taken by the relay (the card, the request,
//   the answer, the chat line: each kept by the mock, its may_retain, and handed over later) and DELETE MY DATA's
//   deletes (forget_me: the card and the chat line waiting for a friend gone from the relay).
// THE KEYS are made for each test (Core.Crypto's GenerateRsa, 2048 bits as the game makes them): a mock relay lives
// LW_MOCK_S seconds and keeps every retained message meanwhile, so a fixed key would find what an earlier run left for it
// (a request already waiting there proves nothing).
// THE MOCK, from the worktree's LoneWolfArena folder, with the lane's own Godot user folder, its output in a file:
//   XDG_DATA_HOME=<lane folder>/xdg LW_MOCK_S=600 godot --headless --path . -s res://tests/mqtt_mock.gd -- 47831 > <file>
// Ignored when nothing listens on 127.0.0.1:47831. With WA_MOCK_RELAY_LOG=<that file> each test also fails on a line the
// mock printed during it about a broken relay rule ("RELAY RULE BROKEN", "RELAY RATE", "RELAY REFUSED"), as Godot's
// run_checks.sh fails its run on one; without it that check is left out, and the test's output says so.
// THE C# DIFFERENCES from the Godot checks: the two phones run in one process, frame by frame in turn (each one's Process
// on this machine's clock), and NetChat is one for the process as Godot's is one for the app: its store holds both
// phones' lines, each under the other phone's id, and its Link reads the game of the phone a chat line is read on.
// Not [Category("Golden")]: no value is checked against a golden (and the golden runner has no mock relay).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Net.Protocol.Tests.Relay;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.Social
{
    public class TwoPhonesOnTheMockRelayTests
    {
        const int MockPort = 47831;
        const string MockUrl = "ws://127.0.0.1:47831/mqtt";
        const string FriendLine = "HELLO FROM B";                // relay_e2e_check.gd FRIEND_LINE
        const string ReplyLine = "HELLO FROM A";
        static readonly string R = Cloud.ROOT;
        static readonly string[] EnvNames = { "LW_MQTT_URL", "LW_NET_ROLE", "LW_AWAY_GRACE_MS" };
        static readonly string[] MockBroken = { "RELAY RULE BROKEN", "RELAY RATE", "RELAY REFUSED" };

        readonly Dictionary<string, string> envBefore = new Dictionary<string, string>();
        readonly List<Phone> phones = new List<Phone>();
        MockRelaySockets net;
        WallClock clock;
        ChatLink chatLink;
        long mockOutFrom = -1;
        bool keyTextsStrict;

        // ---------------------------------------------------------------- the phones

        /// This machine's clocks: the mock relay holds a login's time to its own clock (CLOCK_SLACK_MS). The tick clock
        /// starts at 1000 s, as a phone's that has run a while (0 means "never" to some of cloud.gd's timers).
        sealed class WallClock : IClock
        {
            readonly Stopwatch since = Stopwatch.StartNew();
            public long TicksUs => 1000L * 1000 * 1000 + (long)(since.Elapsed.TotalMilliseconds * 1000.0);
            public long TicksMs => TicksUs / 1000;
            public double UnixTime => (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            public long UnixMs => (long)Math.Floor(UnixTime * 1000.0);
        }

        /// NetChat.Link (Godot's globals are one for the app, here one for the process: the top): the game of the phone a
        /// chat line is read on.
        sealed class ChatLink : NetChat.ILink
        {
            internal GameState Game;
            public bool IsFriend(string id) => Game != null && Game.IsFriend(id);
            public bool IsBlocked(string id) => Game != null && Game.IsBlocked(id);
            public GDict Settings => Game != null ? Game.Settings : new GDict();
            public bool VerifySigned(string pk, string text, string sig) => Cloud.VerifySigned(pk, text, sig);
            public string Autotest => "";                 // (a player's game: chat.json is read and written)
        }

        /// One phone: its user:// (Files), its GameState started as game.gd _ready starts it (LoadAll), its Cloud made as
        /// RegisterNet makes it (behind the live relay gate, live writes off); what its Cloud raised (Heard, in order) and
        /// what the relay handed it (Got: topic, the relay's kept copy or not, the payload's size).
        sealed class Phone
        {
            internal readonly MemoryFileStore Files;
            internal readonly RecordingLog Log = new RecordingLog();
            internal readonly GameState Game;
            internal readonly Cloud C;
            internal readonly List<string> Heard = new List<string>();
            internal readonly List<(string topic, bool kept, int bytes)> Got = new List<(string, bool, int)>();
            internal int PeersChanged;
            internal int FriendsChanged;

            internal Phone(INetFactory net, IClock clock, MemoryFileStore files)
            {
                Files = files;
                Game = new GameState(Files, clock, new Guard("0123456789abcdef", "", new List<string>(), clock, Log), Log);
                Game.LoadAll();
                C = new Cloud(new LiveRelayGate(net, false, Log), clock, Files, Game, new FakeServerLink(), Log);
                C.Ready();
                C.publishTap = (topic, payload, kept) => Got.Add((topic, kept, payload.Length));
                C.PeersChanged += () => PeersChanged++;
                C.FriendsChanged += () => FriendsChanged++;
                C.Invited += who => Heard.Add("invited " + who);
                C.InviteCancelled += () => Heard.Add("invite cancelled");
                C.InviteFailed += who => Heard.Add("invite failed " + who);
                C.InviteAnswered += (yes, who) => Heard.Add("answered " + (yes ? "yes " : "no ") + who);
                C.SessionStarted += host => Heard.Add("session started");
                C.FriendChatChanged += id => Heard.Add("chat from " + id);
            }

            internal string Id => C.MyId;

            /// Whether the relay handed this phone its kept copy of a message on `topic` (not an empty one: a delete).
            internal bool GotKept(string topic) => Got.Exists(g => g.topic == topic && g.kept && g.bytes > 0);
        }

        /// A phone's first start: a new install whose account key file is `key` (made for this test), its player's name
        /// picked and saved.
        Phone NewPhone(string name, CryptoKey key)
        {
            var files = new MemoryFileStore();
            files.WriteText(Cloud.KeyPath(), key.SaveToString(false));
            var p = new Phone(net, clock, files);
            p.Game.Profile["name"] = name;
            p.Game.SaveProfile();
            phones.Add(p);
            return p;
        }

        /// The app started again on a phone's files (its key file, profile and the rest as it left them).
        Phone Restart(Phone before)
        {
            phones.Remove(before);
            var p = new Phone(net, clock, before.Files);
            phones.Add(p);
            return p;
        }

        static CryptoKey NewKey()
        {
            CryptoKey k = GCrypto.GenerateRsa(2048);
            Assert.That(k, Is.Not.Null, "a 2048-bit key, as the game makes its account's");
            return k;
        }

        // ---------------------------------------------------------------- the run

        [SetUp]
        public void SetUp()
        {
            if (!MockListens())
                Assert.Ignore("no mock relay on 127.0.0.1:" + MockPort + " (tests/mqtt_mock.gd -- " + MockPort + ": this file's top)");
            foreach (string n in EnvNames)
            {
                envBefore[n] = Environment.GetEnvironmentVariable(n);
                Environment.SetEnvironmentVariable(n, null);
            }
            Environment.SetEnvironmentVariable("LW_MQTT_URL", MockUrl);
            keyTextsStrict = Cloud.KeyTextsStrict;
            Cloud.KeyTextsStrict = true;
            NetChatTests.Forget();
            net = new MockRelaySockets();
            clock = new WallClock();
            Services.Register<IFileStore>(new MemoryFileStore());     // (NetChat's user://chat.json: one for the process)
            Services.Register<IClock>(clock);
            Services.Register<ILog>(new RecordingLog());
            NetChat.Link = chatLink = new ChatLink();
            NetChat.ResetForTest();
            string mockOut = MockOut();
            mockOutFrom = mockOut != "" && File.Exists(mockOut) ? new FileInfo(mockOut).Length : -1;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Phone p in phones)
            {
                try
                {
                    p.C.StopLobby();
                }
                catch (Exception)
                {
                    // (a phone left half way by a failed test: its link is cut below)
                }
            }
            phones.Clear();
            net?.CutAll();
            foreach (KeyValuePair<string, string> e in envBefore)
                Environment.SetEnvironmentVariable(e.Key, e.Value);
            envBefore.Clear();
            Cloud.KeyTextsStrict = keyTextsStrict;
            NetChatTests.Forget();
        }

        static bool MockListens()
        {
            using (var probe = new TcpClient())
            {
                try
                {
                    return probe.ConnectAsync(IPAddress.Loopback, MockPort).Wait(1000) && probe.Connected;
                }
                catch (Exception)
                {
                    return false;
                }
            }
        }

        static string MockOut() => Environment.GetEnvironmentVariable("WA_MOCK_RELAY_LOG") ?? "";

        /// Frames (every 10 ms of this machine's time, each phone's Process in turn) until `done`; fails after `seconds`.
        void RunUntil(Func<bool> done, double seconds, string what)
        {
            var since = Stopwatch.StartNew();
            double last = 0.0;
            while (!done())
            {
                if (since.Elapsed.TotalSeconds > seconds)
                    Assert.Fail(what + ": not after " + seconds.ToString(CultureInfo.InvariantCulture) + " s. Logs:\n" + Logs());
                Thread.Sleep(10);
                double now = since.Elapsed.TotalSeconds;
                foreach (Phone p in phones.ToArray())
                    p.C.Process(now - last);
                last = now;
            }
        }

        /// Frames for `seconds`: what is on its way arrives (relay_e2e_check.gd's at.wait(1.5)).
        void RunFor(double seconds)
        {
            var since = Stopwatch.StartNew();
            RunUntil(() => since.Elapsed.TotalSeconds >= seconds, seconds + 5.0, "frames");
        }

        string Logs()
        {
            var all = new StringBuilder();
            foreach (Phone p in phones)
                all.Append(p.Id).Append(" (").Append(p.C.Status).Append("): ").Append(string.Join(" | ", p.Log.Lines)).Append('\n');
            return all.ToString();
        }

        /// The phones come online: each one's login taken by the mock relay (CONNACK 0).
        void Online(params Phone[] ps)
        {
            foreach (Phone p in ps)
                p.C.StartLobby();
            RunUntil(() => Array.TrueForAll(ps, p => p.C.Status == "online"), 20.0, "online (CONNACK 0: the mock relay took the login)");
        }

        /// Each of two phones online lists the other (the signed lobby announce, its signature checked).
        void Listed(Phone a, Phone b) =>
            RunUntil(() => a.C.Peers.Has(b.Id) && b.C.Peers.Has(a.Id), 10.0, "each phone lists the other in its lobby");

        /// The app leaves the relay (stop_lobby: the signed bye, the DISCONNECT, the close) and its link closes.
        void Leave(Phone p)
        {
            IWebSocketPeer ws = p.C.Ws;
            p.C.StopLobby();
            Assert.That(p.C.Ws, Is.Null, "stop_lobby lets the link go: nothing of this phone's needs it now");
            RunUntil(() =>
            {
                ws.Poll();
                return ws.GetReadyState() == WsState.Closed;
            }, 10.0, "the link closed");
            phones.Remove(p);
        }

        /// Whether NetChat keeps a line `text` received from `from` (messages(from): [ts, mine, text] each).
        static bool Received(string from, string text)
        {
            foreach (object m in NetChat.Messages(from))
            {
                if (m is List<object> l && l.Count >= 3 && !GV.Truthy(l[1]) && GV.Str(l[2]) == text)
                    return true;
            }
            return false;
        }

        /// Nothing went wrong on the phones (no error or warning in their logs).
        static void NothingWrong(params Phone[] ps)
        {
            foreach (Phone p in ps)
            {
                Assert.That(p.Log.Lines.FindAll(l => l.StartsWith("error:", StringComparison.Ordinal) || l.StartsWith("warn:", StringComparison.Ordinal)),
                    Is.Empty, "the log of " + p.Id);
            }
        }

        /// What the mock relay printed during this test about a broken relay rule (WA_MOCK_RELAY_LOG: the top): nothing.
        void MockKeptItsRules()
        {
            if (mockOutFrom < 0)
            {
                TestContext.WriteLine("WA_MOCK_RELAY_LOG is not set: the mock relay's own rule lines were not read");
                return;
            }
            string text;
            using (var f = new FileStream(MockOut(), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                f.Seek(mockOutFrom, SeekOrigin.Begin);
                using (var r = new StreamReader(f, new UTF8Encoding(false)))
                    text = r.ReadToEnd();
            }
            var broken = new List<string>();
            foreach (string line in text.Split('\n'))
            {
                if (Array.Exists(MockBroken, w => line.IndexOf(w, StringComparison.Ordinal) >= 0))
                    broken.Add(line);
            }
            Assert.That(broken, Is.Empty, "what the mock relay said of this test's messages");
        }

        // ---------------------------------------------------------------- the lobby (quick_check.gd, group_lobby_unit.gd)

        /// quick_check.gd (both phones online see each other: "status online and peers not empty") and group_lobby_unit.gd
        /// _presence over the relay: each lists the other with its name and key, ONLINE; IN A MATCH while the other's
        /// announce says so ("im"), and ONLINE again after; a phone that leaves is taken off at once by its signed bye
        /// (PEER_TIMEOUT_MS is 150 s: here within 10 s).
        [Test]
        public void TwoPhonesSeeEachOtherInTheLobby()
        {
            Assert.That(Cloud.RelayUrl(), Is.EqualTo(MockUrl), "LW_MQTT_URL: the mock, never the live relay");
            Phone a = NewPhone("ALPHA", NewKey()), b = NewPhone("BRAVO", NewKey());
            Online(a, b);
            Assert.That(net.Made, Is.EqualTo(2), "one link each");
            Assert.That(Cloud.KeyTextsStrict, Is.True, "both keys are of the kind the game makes (key_text_ok)");
            Listed(a, b);
            var seen = (GDict)a.C.Peers[b.Id];
            Assert.That(GV.Str(seen["name"]), Is.EqualTo("BRAVO"), "A lists B with its name");
            Assert.That(GV.Str(seen["pk"]), Is.EqualTo(b.C.PkPem), "... and its key (what a challenge and a chat line are sealed to)");
            Assert.That(GV.Str(((GDict)b.C.Peers[a.Id])["name"]), Is.EqualTo("ALPHA"), "B lists A with its name");
            Assert.That(a.C.PeerInMatch(b.Id) || b.C.PeerInMatch(a.Id), Is.False, "both in the lobby: ONLINE, not IN A MATCH");
            Assert.That(a.PeersChanged >= 1 && b.PeersChanged >= 1, Is.True, "the ONLINE lists redraw (peers_changed)");
            RunUntil(() => a.C.RelayRtt >= 0 && b.C.RelayRtt >= 0, 10.0, "the relay's round trip measured on both");

            int redraws = a.PeersChanged;
            b.C.SessionMulti = true;                     // (group_lobby_unit.gd: other.session_multi = true: in a match)
            RunUntil(() => a.C.PeerInMatch(b.Id), 10.0, "B's announce from a match: A reads IN A MATCH");
            Assert.That(a.PeersChanged, Is.GreaterThan(redraws), "... and its lists redraw");
            b.C.SessionMulti = false;
            RunUntil(() => a.C.Peers.Has(b.Id) && !a.C.PeerInMatch(b.Id), 10.0, "B back in the lobby (no flag): A reads ONLINE again");

            Leave(b);
            RunUntil(() => !a.C.Peers.Has(b.Id), 10.0, "B's signed bye takes it off A's list at once");
            Assert.That(a.C.Status, Is.EqualTo("online"), "A stays");
            Leave(a);
            NothingWrong(a, b);
            MockKeptItsRules();
        }

        /// A duel challenge between two phones in the lobby and its answers (cloud.gd invite / answer / cancel_invite and
        /// _on_inbox's "inv", "dec", "can", "acc"): B sees who challenges (invited) and DECLINE reaches A; A's CANCEL closes
        /// B's popup; a QUICK MATCH challenge to B, who searches for nothing, is declined at once and never shown; ACCEPT
        /// puts B in A's room as the guest and A hears it ("acc", tagged with the room's keys); the match itself is the
        /// match server's (no session on the phones: OWNER CHANGE), and A's CANCEL after the ACCEPT makes B leave the room
        /// (invite_failed).
        [Test]
        public void AChallengeIsDeclinedCalledOffAndAccepted()
        {
            Phone a = NewPhone("ALPHA", NewKey()), b = NewPhone("BRAVO", NewKey());
            Online(a, b);
            Listed(a, b);

            Assert.That(a.C.Invite(b.Id), Is.True, "A challenges B, listed in its lobby");
            Assert.That(a.C.WaitingForId() == b.Id && a.C.Room != "", Is.True, "A waits for B in the challenge's room");
            RunUntil(() => b.C.HasInvite(), 10.0, "B gets A's challenge");
            Assert.That(b.Heard, Is.EqualTo(new[] { "invited ALPHA" }), "B's popup says who challenges");
            Assert.That(GV.Str(b.C.InviteFrom()["id"]), Is.EqualTo(a.Id), "... A");
            b.C.Answer(false);
            RunUntil(() => a.C.WaitingForId() == "", 10.0, "A hears B's DECLINE");
            Assert.That(a.Heard, Is.EqualTo(new[] { "answered no BRAVO" }), "A: DECLINED by B");
            Assert.That(a.C.Room, Is.EqualTo(""), "... and A leaves the challenge's room");

            Assert.That(a.C.Invite(b.Id), Is.True, "A challenges B again");
            RunUntil(() => b.C.HasInvite(), 10.0, "B gets the second challenge");
            a.C.CancelInvite();
            RunUntil(() => !b.C.HasInvite(), 10.0, "A's CANCEL reaches B");
            Assert.That(b.Heard, Is.EqualTo(new[] { "invited ALPHA", "invited ALPHA", "invite cancelled" }), "B's popup closes");

            Assert.That(a.C.Invite(b.Id, new GDict { { "quick", true } }), Is.True, "A sends B a QUICK MATCH challenge");
            RunUntil(() => a.C.WaitingForId() == "", 10.0, "B, searching for nothing, declines it at once");
            Assert.That(a.Heard, Is.EqualTo(new[] { "answered no BRAVO", "answered no BRAVO" }), "A: declined");
            Assert.That(b.Heard.Count == 3 && !b.C.HasInvite(), Is.True, "... and B never showed it");

            Assert.That(a.C.Invite(b.Id), Is.True, "A challenges B a fourth time");
            string room = a.C.Room;
            RunUntil(() => b.C.HasInvite(), 10.0, "B gets the fourth challenge");
            b.C.Answer(true);
            Assert.That(b.C.Room == room && GV.Str(b.C.Opponent.Get("id", "")) == a.Id && b.C.AcceptMs > 0 && !b.C.IsHost, Is.True,
                "ACCEPT: B enters A's room as the guest");
            RunUntil(() => GV.Truthy(a.C.Outgoing.Get("took", false)), 10.0, "A hears B's ACCEPT (its \"acc\")");
            Assert.That(a.C.IsHost && a.C.Room == room, Is.True, "A is the room's host");
            Assert.That(a.C.InSession || b.C.InSession, Is.False, "no session starts on the phones: the match is the match server's (OWNER CHANGE)");
            a.C.CancelInvite();
            RunUntil(() => b.C.Room == "", 10.0, "A calls it off just after the ACCEPT: B leaves the room");
            Assert.That(b.Heard[b.Heard.Count - 1], Is.EqualTo("invite failed ALPHA"), "B: the challenge it accepted never got going");
            Assert.That(a.Heard.Contains("session started") || b.Heard.Contains("session started"), Is.False);

            Leave(a);
            Leave(b);
            NothingWrong(a, b);
            MockKeptItsRules();
        }

        // ---------------------------------------------------------------- friends (relay_e2e_check.gd)

        /// A friend request, its answer and a chat line between two phones online (cloud.gd request_friend, answer_friend,
        /// send_friend_chat and what takes them): B gets A's signed request at once, its ACCEPT makes them friends on both,
        /// and B's chat line reaches A. Every copy the relay kept of them was deleted once read: when both apps start
        /// again, none of it comes back, and both keep the friendship (their profiles saved).
        [Test]
        public void AFriendRequestItsAnswerAndAChatLineBetweenTwoPhonesOnline()
        {
            Phone a = NewPhone("ALPHA", NewKey()), b = NewPhone("BRAVO", NewKey());
            Online(a, b);
            Listed(a, b);

            Assert.That(a.C.RequestFriend(b.Id), Is.True, "A asks B, listed in its lobby, to be friends");
            RunUntil(() => b.C.FriendRequests.Has(a.Id), 10.0, "B gets A's signed friend request");
            Assert.That(GV.Str(((GDict)b.C.FriendRequests[a.Id])["name"]), Is.EqualTo("ALPHA"), "... with A's name");
            Assert.That(b.FriendsChanged, Is.GreaterThan(0), "... and its FRIENDS tab hears of it");
            b.C.AnswerFriend(a.Id, true);
            Assert.That(b.Game.IsFriend(a.Id) && !b.C.FriendRequests.Has(a.Id), Is.True, "B: ACCEPT makes A a friend");
            RunUntil(() => a.Game.IsFriend(b.Id), 10.0, "A gets B's answer: friends");
            Assert.That(a.C.FriendAsked(b.Id), Is.False, "... A's request answered");

            chatLink.Game = a.Game;
            Assert.That(b.C.SendFriendChat(a.Id, FriendLine), Is.EqualTo(""), "B's chat line to A goes out");
            RunUntil(() => Received(b.Id, FriendLine), 10.0, "A reads B's chat line");
            Assert.That(a.Heard, Does.Contain("chat from " + b.Id), "A's chat hears of it");

            Leave(a);
            Leave(b);
            a = Restart(a);
            b = Restart(b);
            Online(a, b);
            RunFor(1.5);
            Assert.That(b.GotKept(R + "/fr/" + b.Id + "/" + a.Id), Is.False, "the request: deleted from the relay by B's answer");
            Assert.That(a.GotKept(R + "/fa/" + a.Id + "/" + b.Id), Is.False, "the answer: deleted once A read it");
            Assert.That(a.GotKept(R + "/fm/" + a.Id + "/" + b.Id), Is.False, "the chat line: deleted once A read it");
            Assert.That(a.Game.IsFriend(b.Id) && b.Game.IsFriend(a.Id), Is.True, "both apps started again keep the friendship");
            Assert.That(b.C.FriendRequests.Has(a.Id), Is.False, "... and no request comes back");
            Leave(a);
            Leave(b);
            NothingWrong(a, b);
            MockKeptItsRules();
        }

        /// tests/relay_e2e_check.gd's friends through what the relay keeps, each message sent while the other phone is
        /// OFFLINE (two games, one after the other): fb1 B comes online once (its card on the relay); fa1 A finds B's kept
        /// card (ALL PLAYERS) and asks B to be friends: the request waits; fb2 B is back: the request comes from the
        /// relay's kept copy (fr/<B>/+), B accepts and sends A a chat line (A's key from A's kept card): the answer and
        /// the line wait; fa2 A is back: the answer (fa/<A>/+) makes them friends, the chat line (fm/<A>/+) reads. Each
        /// came as the relay's kept copy (relay_unit.gd _topics: the card, the request, the answer and the chat line are
        /// retained writes the relay takes from their writer). Then DELETE MY DATA on A (forget_me), after A's own line
        /// to B: when B is back, neither A's card nor A's line is on the relay any more, while B's own card is.
        [Test]
        public void FriendsThroughWhatTheRelayKeepsWhileTheOtherPhoneIsOffline()
        {
            CryptoKey ka = NewKey(), kb = NewKey();

            // fb1: B online once: its account, its card on the relay.
            Phone b = NewPhone("BRAVO", kb);
            Online(b);
            RunUntil(() => b.C.CardTs > 0, 10.0, "B's card went out");
            RunFor(1.5);
            Leave(b);

            // fa1: A finds B's kept card and asks B to be friends while B is offline.
            Phone a = NewPhone("ALPHA", ka);
            Online(a);
            a.C.StartDirectory("e2e");
            RunUntil(() => a.C.Directory.Has(b.Id), 15.0, "A gets B's card kept on the relay (p/+)");
            Assert.That(a.GotKept(R + "/p/" + b.Id), Is.True, "... the relay's kept copy");
            Assert.That(a.C.Peers.Has(b.Id), Is.False, "B is offline: not in A's lobby");
            Assert.That(a.C.RequestFriend(b.Id), Is.True, "A asks B to be friends while B is offline");
            RunFor(1.5);
            Leave(a);

            // fb2: B is back: the request from the relay's kept copy; B accepts and sends A a chat line.
            b = Restart(b);
            Online(b);
            RunUntil(() => b.C.FriendRequests.Has(a.Id), 15.0, "B gets the friend request kept for it on the relay (fr/<B>/+)");
            Assert.That(b.GotKept(R + "/fr/" + b.Id + "/" + a.Id), Is.True, "... the relay's kept copy");
            b.C.AnswerFriend(a.Id, true);
            Assert.That(b.Game.IsFriend(a.Id), Is.True, "B accepts");
            b.C.StartDirectory("e2e");
            RunUntil(() => b.C.FriendKey(a.Id) != "", 15.0, "B gets A's key (A's kept card)");
            Assert.That(b.C.SendFriendChat(a.Id, FriendLine), Is.EqualTo(""), "B's chat line to A goes out");
            RunFor(1.5);
            Leave(b);

            // fa2: A is back: the answer makes them friends, the chat line reads.
            a = Restart(a);
            chatLink.Game = a.Game;
            Online(a);
            RunUntil(() => a.Game.IsFriend(b.Id), 15.0, "A gets B's answer kept for it on the relay (fa/<A>/+): friends");
            Assert.That(a.GotKept(R + "/fa/" + a.Id + "/" + b.Id), Is.True, "... the relay's kept copy");
            RunUntil(() => Received(b.Id, FriendLine), 10.0, "A reads the chat line kept for it on the relay (fm/<A>/+)");
            Assert.That(a.GotKept(R + "/fm/" + a.Id + "/" + b.Id), Is.True, "... the relay's kept copy");

            // DELETE MY DATA on A, after its own line to B (A has B's key from B's message).
            Assert.That(a.C.SendFriendChat(b.Id, ReplyLine), Is.EqualTo(""), "A's chat line to B goes out (it waits for B)");
            RunFor(1.5);
            IWebSocketPeer wsA = a.C.Ws;
            Assert.That(a.C.ForgetMe(), Is.True, "DELETE MY DATA: the relay is told");
            RunUntil(() => a.C.Ws == null, 10.0, "A's deletes out, then its link closed");
            Assert.That(wsA.GetReadyState(), Is.EqualTo(WsState.Closed));
            phones.Remove(a);
            b = Restart(b);
            Online(b);
            b.C.StartDirectory("e2e");
            RunUntil(() => b.GotKept(R + "/p/" + b.Id), 15.0, "B gets the cards kept on the relay: its own still there");
            RunFor(1.5);
            Assert.That(b.GotKept(R + "/p/" + a.Id), Is.False, "A's card: deleted by DELETE MY DATA");
            Assert.That(b.GotKept(R + "/fm/" + b.Id + "/" + a.Id), Is.False, "A's line to B: deleted by DELETE MY DATA");
            Assert.That(b.C.Directory.Has(a.Id), Is.False, "B lists no card of A's");
            Leave(b);
            NothingWrong(a, b);
            MockKeptItsRules();
        }
    }
}
