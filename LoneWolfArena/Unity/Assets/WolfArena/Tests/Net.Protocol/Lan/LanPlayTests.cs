// The lan lane, STEP 2: tests/lan_check.gd's two phones, engine-free: two Lans (each with its own GameState and key) on a
// local network in memory (LanFakes: no socket is opened, nothing leaves the process), driven frame by frame as Game's
// _process drives lan.gd. First lan_check.gd's own way through PLAY WITHOUT INTERNET up to the match: the host taps HOST
// and shows its code, the guest taps JOIN, finds the host, types a wrong code (refused: "code") and then the right one,
// and both phones are in the session, the match's traffic going both ways and the ping the local round trip; both as two
// phones on one Wi-Fi (the game's ports) and as lan_check.gd runs it, two copies of the game on one machine (its own
// ports, Game.autotest set). The arena, the result and HISTORY are the arena's (duelnet) and the tab's (STEP 3). Then
// the rest of lan.gd's sockets, each as lan.gd has it: discovery (the broadcast addresses, a seek answered straight
// back, a guest without DISCOVERY_PORT, a host not heard leaving the list), the game port (the first free of six), the
// Wi-Fi multicast lock, HOST before the key is ready, the ways a pairing or a match ends (the other phone's "bye", its
// silence, this phone away, its Wi-Fi gone, a closed connection, a refused one, a host that never answers, a third
// phone while paired, a connection that never pairs, a frame of a bad size).
// STEP 4: the match's voice between the two phones, a frame each way (Cloud.SendVoice in the match room) and the voice
// hub's "match" channel end to end (the host's microphone in, the guest's talker out).
// The 21 Dec LAN fixes, from main a685a805's lan.gd and lan_unit_check.gd: the host's ACCEPT on every way to a match
// (_accept: the one asking slot, its waits and answers, the "wait" and "busy" frames byte for byte), only the first
// "ok" counting (_ok_once), one try a second and the lock after MAX_TRIES wrong codes, and the send queue (S5: a phone
// that takes nothing never holds this one, the match ends as connection lost).
// Real sockets on loopback: LanLoopbackTests (Tests/Net/Lan, EditMode).
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Net.Protocol.Tests.Relay;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.LanPlay
{
    [Category("Golden")]
    public class LanPlayTests
    {
        const string HostIp = "192.168.1.10";
        const string GuestIp = "192.168.1.20";
        // lan_check.gd's ports (two copies of the game on one machine): virtual here, nothing is opened.
        const long HOST_PORT = 47820;
        const long GUEST_PORT = 47821;
        const long CHECK_GAME_PORT = 47822;

        FakeClock clock;
        RecordingLog log;
        FakeNetwork net;
        FakeLanNet hostNet, guestNet;
        GameState hostGame, guestGame;
        Lan host, guest;
        readonly List<bool> hostStarted = new List<bool>();
        readonly List<bool> guestStarted = new List<bool>();
        readonly List<string> hostEnded = new List<string>();
        readonly List<string> guestEnded = new List<string>();
        readonly List<string> guestFailed = new List<string>();
        int hostsChanged;
        int codesChanged;

        [SetUp]
        public void Fresh()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
            clock = new FakeClock { TicksUs = 100_000_000 };     // (100 s into the run)
            log = new RecordingLog();
            net = new FakeNetwork();
            hostStarted.Clear();
            guestStarted.Clear();
            hostEnded.Clear();
            guestEnded.Clear();
            guestFailed.Clear();
            hostsChanged = 0;
            codesChanged = 0;
        }

        [TearDown]
        public void Forget()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
        }

        // ---------------------------------------------------------------- the phones

        /// A phone as Game.lan_service() makes it (Ready()) on `on`, with its own profile name and a golden key.
        Lan Phone(FakeLanNet on, string key, string name, out GameState game, Func<Cloud> online = null)
        {
            var files = new MemoryFileStore();
            game = new GameState(files, clock, null, log);
            game.Profile["name"] = name;
            var lan = new Lan(on, clock, files, game, null, log, online);
            lan.Ready();
            if (key != null)
                lan.Cloud.UseKey(LanGolden.Key(key));
            return lan;
        }

        /// Two phones on one Wi-Fi: the host at HostIp, the guest at GuestIp, the game's ports (DISCOVERY_PORT, GAME_PORT).
        void TwoPhones()
        {
            hostNet = new FakeLanNet(net, HostIp);
            guestNet = new FakeLanNet(net, GuestIp);
            host = Phone(hostNet, "key1_private", "NORTH WOLF", out hostGame);
            guest = Phone(guestNet, "key2_private", "SOUTH WOLF", out guestGame);
            Hear();
        }

        /// lan_check.gd's run: two copies of the game on one machine (127.0.0.1 only), each listening on its own port,
        /// both saying hello on both, GAME_PORT its own, Game.autotest set.
        void OneMachine()
        {
            hostNet = new FakeLanNet(net, "127.0.0.1") { Addresses = new[] { "127.0.0.1" } };
            guestNet = new FakeLanNet(net, "127.0.0.1") { Addresses = new[] { "127.0.0.1" } };
            host = Phone(hostNet, "key1_private", "NORTH WOLF", out hostGame);
            guest = Phone(guestNet, "key2_private", "SOUTH WOLF", out guestGame);
            foreach (Lan lan in new[] { host, guest })
            {
                lan.DestPorts = new List<long> { HOST_PORT, GUEST_PORT };
                lan.GamePort = CHECK_GAME_PORT;
                lan.Autotest = "lan";
            }
            host.ListenPort = HOST_PORT;
            guest.ListenPort = GUEST_PORT;
            Hear();
        }

        void Hear()
        {
            host.Cloud.SessionStarted += hostStarted.Add;
            guest.Cloud.SessionStarted += guestStarted.Add;
            host.Cloud.SessionEnded += hostEnded.Add;
            guest.Cloud.SessionEnded += guestEnded.Add;
            guest.PairFailed += guestFailed.Add;
            guest.HostsChanged += () => hostsChanged++;
            host.CodeChanged += () => codesChanged++;
        }

        /// One frame (16 ms) of the phones given (none: both), in Game's order.
        void Frame(params Lan[] phones)
        {
            clock.TicksUs += 16_000;
            if (phones.Length == 0)
                phones = new[] { host, guest };
            foreach (Lan lan in phones)
                lan.Process(0.016);
        }

        /// Frames for `seconds` (of the phones given; none: both).
        void Run(double seconds, params Lan[] phones)
        {
            for (int i = 0; i < (int)Math.Ceiling(seconds / 0.016); i++)
                Frame(phones);
        }

        /// Frames until `done` (both phones), `seconds` at most.
        bool Until(Func<bool> done, double seconds)
        {
            for (int i = 0; i < (int)Math.Ceiling(seconds / 0.016) && !done(); i++)
                Frame();
            return done();
        }

        /// HOST on the host, JOIN on the guest, the host found, the right code, the host's ACCEPT: both phones in the
        /// session.
        void Paired()
        {
            Assert.That(host.Host(), Is.True);
            Assert.That(guest.Seek(), Is.True);
            Assert.That(Until(() => guest.Hosts.Has(host.Cloud.MyId), 3.0), Is.True, "the host was found");
            Assert.That(guest.Join(host.Cloud.MyId, host.Code), Is.True);
            Accept();
            Assert.That(Until(() => host.Cloud.InSession && guest.Cloud.InSession, 5.0), Is.True, "a session on both");
        }

        /// The host's player taps ACCEPT once the guest asks (the 21 Dec LAN fixes, main's lan.gd: a pairing that checks
        /// out waits for it, the guest told to wait).
        void Accept()
        {
            Assert.That(Until(() => host.Asking != null && guest.WaitingAccept, 5.0), Is.True, "the host's player is asked");
            host.AnswerGuest(true);
        }

        static string Wrong(string code) => GStr.PadZeros(GV.Str((GStr.ToInt(code) + 1) % 10000), (int)Lan.CODE_DIGITS);

        // ---------------------------------------------------------------- lan_check.gd

        [TestCase(false, TestName = "LanCheck: two phones on one Wi-Fi find, refuse a wrong code and pair")]
        [TestCase(true, TestName = "LanCheck: two copies on one machine find, refuse a wrong code and pair")]
        public void TheGuestFindsTheHostIsRefusedAWrongCodeAndPairs(bool oneMachine)
        {
            if (oneMachine)
                OneMachine();
            else
                TwoPhones();
            Assert.That(host.Host(), Is.True, "HOST");
            Assert.That(host.Role, Is.EqualTo("host"));
            Assert.That(GStr.Length(host.Code), Is.EqualTo(Lan.CODE_DIGITS), "HOST shows a code");
            Assert.That(codesChanged, Is.EqualTo(1));
            Assert.That(guest.Seek(), Is.True, "JOIN");
            Assert.That(guest.Role, Is.EqualTo("join"));
            Assert.That(Until(() => guest.Hosts.Count > 0, 3.0), Is.True, "the host was found");
            var listed = (GDict)guest.Hosts[host.Cloud.MyId];
            Assert.That(listed["name"], Is.EqualTo("NORTH WOLF"));
            Assert.That(listed["ip"], Is.EqualTo(oneMachine ? "127.0.0.1" : HostIp));
            Assert.That(listed["port"], Is.EqualTo(oneMachine ? CHECK_GAME_PORT : Lan.GAME_PORT));
            Run(1.5);
            Assert.That(hostsChanged, Is.EqualTo(1), "listed once: a host heard again is no change");
            Assert.That(guest.Hosts.Count, Is.EqualTo(1), "a phone does not list itself");

            Assert.That(guest.Join(host.Cloud.MyId, Wrong(host.Code)), Is.True, "a wrong code is tried");
            Assert.That(Until(() => guestFailed.Count > 0, 3.0), Is.True, "a wrong code was refused");
            Assert.That(guestFailed, Is.EqualTo(new[] { "code" }), "pair_failed(\"code\"): WRONG CODE");
            Assert.That(hostStarted.Count + guestStarted.Count, Is.EqualTo(0), "a wrong code started no match");
            Assert.That(guest.Cloud.Room, Is.EqualTo(""));
            Assert.That(guest.Tcp, Is.Null);
            Assert.That(host.Cloud.Room, Is.EqualTo(""));
            Assert.That(host.Tcp, Is.Null);
            Assert.That(host.Tries, Is.EqualTo(1));

            Assert.That(guest.Join(host.Cloud.MyId, host.Code), Is.True, "the right code");
            // The host's player is asked first (main's ACCEPT): the guest waits, the host says nothing on the network.
            Assert.That(Until(() => host.Asking != null && guest.WaitingAccept, 5.0), Is.True, "the host's player is asked");
            Assert.That(host.Asking.Who["name"], Is.EqualTo("SOUTH WOLF"));
            Assert.That(host.Asking.Who["id"], Is.EqualTo(guest.Cloud.MyId));
            Assert.That(host.Beaconing(), Is.False, "no beacon while a guest asks");
            Assert.That(host.Cloud.Room, Is.EqualTo(""), "the host enters the room only once its player accepts");
            Assert.That(guest.PairedWith(), Is.EqualTo("NORTH WOLF"), "the guest waits in its room");
            Assert.That(hostStarted.Count + guestStarted.Count, Is.EqualTo(0), "no match before ACCEPT");
            host.AnswerGuest(true);
            Assert.That(Until(() => hostStarted.Count > 0 && guestStarted.Count > 0, 5.0), Is.True, "no session");
            Assert.That(host.LastAsk.Get("why"), Is.EqualTo("ok"));
            Assert.That(guest.WaitingAccept, Is.False, "let in");
            Assert.That(hostStarted, Is.EqualTo(new[] { true }), "session_started(is_host)");
            Assert.That(guestStarted, Is.EqualTo(new[] { false }));
            Assert.That(host.Cloud.Opponent.Get("id"), Is.EqualTo(guest.Cloud.MyId));
            Assert.That(host.Cloud.Opponent.Get("name"), Is.EqualTo("SOUTH WOLF"));
            Assert.That(guest.Cloud.Opponent.Get("id"), Is.EqualTo(host.Cloud.MyId));
            Assert.That(guest.Cloud.Opponent.Get("name"), Is.EqualTo("NORTH WOLF"));
            Assert.That(host.PairedWith(), Is.EqualTo("SOUTH WOLF"));
            Assert.That(host.Cloud.Status, Is.EqualTo("online"));
            Assert.That(guest.Cloud.Status, Is.EqualTo("online"));
            Assert.That(host.Cloud.Room, Is.EqualTo("lan"));
            Assert.That(guestFailed, Is.EqualTo(new[] { "code" }), "nothing failed since");
            // Paired, the host no longer says it hosts, nor answers the guest's seeks.
            string hostSocket = (oneMachine ? "127.0.0.1:" + HOST_PORT : HostIp + ":" + Lan.DISCOVERY_PORT) + " ->";
            net.Datagrams.Clear();
            Run(2.5);
            Assert.That(net.Datagrams.FindAll(d => d.StartsWith(hostSocket, StringComparison.Ordinal)), Is.Empty);
            Assert.That(host.Cloud.InSession && guest.Cloud.InSession, Is.True, "the session holds");
        }

        [TestCase(false, TestName = "LanCheck: two phones on one Wi-Fi carry the match")]
        [TestCase(true, TestName = "LanCheck: two copies on one machine carry the match")]
        public void TheMatchTrafficGoesBothWaysAndThePingIsTheLocalRoundTrip(bool oneMachine)
        {
            if (oneMachine)
                OneMachine();
            else
                TwoPhones();
            Paired();
            var hostStates = new List<float[]>();
            var guestStates = new List<float[]>();
            var hostEvents = new List<string>();
            var guestEvents = new List<string>();
            host.Cloud.StateReceived += hostStates.Add;
            guest.Cloud.StateReceived += guestStates.Add;
            host.Cloud.EventReceived += (k, d) => hostEvents.Add(k + " " + GodotJson.Stringify(d));
            guest.Cloud.EventReceived += (k, d) => guestEvents.Add(k + " " + GodotJson.Stringify(d));
            // Each phone's player state reaches the other (the remote player follows it).
            float[] hostAt = { 1.234f, 0f, -12.25f, 0.5f, 3.14159f, 100f, 1f, 0f, 0f, 0f };
            float[] guestAt = { -4f, 0.5f, 12.75f, -0.25f, 0f, 75f, 2f, 1f, 0f, 0f };
            Assert.That(host.Cloud.SendState(hostAt, clock.TicksMs), Is.True);
            Assert.That(guest.Cloud.SendState(guestAt, clock.TicksMs), Is.True);
            Run(0.1);
            Assert.That(guestStates.Count, Is.EqualTo(1), "the host's state on the guest");
            Assert.That(hostStates.Count, Is.EqualTo(1), "the guest's state on the host");
            List<object> hostCompact = Cloud.CompactState(hostAt);
            List<object> guestCompact = Cloud.CompactState(guestAt);
            for (int i = 0; i < 10; i++)
            {
                Assert.That(guestStates[0][i], Is.EqualTo((float)GV.Float(hostCompact[i])), "host state value " + i);
                Assert.That(hostStates[0][i], Is.EqualTo((float)GV.Float(guestCompact[i])), "guest state value " + i);
            }
            // The host lands hits (the arena's events), the guest answers.
            host.Cloud.SendEvent("hit", new List<object> { 25.5, "head" });
            guest.Cloud.SendEvent("ready", new List<object>());
            Run(0.1);
            Assert.That(guestEvents, Is.EqualTo(new[] { "hit [25.5,\"head\"]" }));
            Assert.That(hostEvents, Is.EqualTo(new[] { "ready []" }));
            // The room ping, both arenas up: the local round trip (lan_check.gd: between 0 and 500 ms).
            Run(5.0);
            Assert.That(host.Cloud.MatchPing(), Is.InRange(0L, 500L), "the host's ping");
            Assert.That(guest.Cloud.MatchPing(), Is.InRange(0L, 500L), "the guest's ping");
            Assert.That(host.Cloud.RelayPing(), Is.EqualTo(-1), "no relay in a local match");
            Assert.That(host.Cloud.InSession && guest.Cloud.InSession, Is.True);
            Assert.That(hostEnded.Count + guestEnded.Count, Is.EqualTo(0));
        }

        /// relay_unit.gd's voice frame: FRAME_SAMPLES of 0.3 * sin(i * 0.35), encoded.
        static byte[] VoiceFrame(double phase = 0.0)
        {
            var samples = new float[NetVoice.FRAME_SAMPLES];
            for (int i = 0; i < samples.Length; i++)
                samples[i] = (float)(0.3 * Math.Sin(i * 0.35 + phase));
            return NetVoice.Encode(samples);
        }

        [TestCase(false, TestName = "LanCheck: two phones on one Wi-Fi carry a voice frame each way")]
        [TestCase(true, TestName = "LanCheck: two copies on one machine carry a voice frame each way")]
        public void AVoiceFrameGoesEachWay(bool oneMachine)
        {
            if (oneMachine)
                OneMachine();
            else
                TwoPhones();
            Paired();
            var onGuest = new List<byte[]>();
            var onHost = new List<byte[]>();
            var from = new List<string>();
            guest.Cloud.VoiceFrom += (f, id, mate) =>
            {
                onGuest.Add(f);
                from.Add((id == host.Cloud.MyId ? "host" : id) + "|" + mate);
            };
            host.Cloud.VoiceFrom += (f, id, mate) => onHost.Add(f);
            byte[] hostFrame = VoiceFrame();
            byte[] guestFrame = VoiceFrame(1.0);
            host.Cloud.SendVoice(hostFrame);
            Assert.That(Until(() => onGuest.Count > 0, 1.0), Is.True, "the host's frame on the guest");
            Assert.That(onGuest[0], Is.EqualTo(hostFrame), "as it was sent");
            Assert.That(from, Is.EqualTo(new[] { "host|False" }), "from the host, no teammate in a 1 vs 1");
            guest.Cloud.SendVoice(guestFrame);
            Assert.That(Until(() => onHost.Count > 0, 1.0), Is.True, "the guest's frame on the host");
            Assert.That(onHost[0], Is.EqualTo(guestFrame));
            Assert.That(host.Cloud.RelayVoiceOut + guest.Cloud.RelayVoiceOut, Is.EqualTo(2), "each through the match room");
            // A frame that waits for this phone's next state (_hold_voice) leaves with it.
            float[] at = { 1.5f, 0f, -12.25f, 0.5f, 3.14159f, 100f, 1f, 0f, 0f, 0f };
            Assert.That(host.Cloud.SendState(at, clock.TicksMs), Is.True);
            host.Cloud.SendVoice(hostFrame);
            Assert.That(host.Cloud.VoiceHeld.IsEmpty(), Is.False, "the frame waits for the next state");
            Assert.That(Until(() => onGuest.Count > 1, 1.0), Is.True, "and goes (the next state, or VOICE_HOLD_MS)");
            Assert.That(onGuest[1], Is.EqualTo(hostFrame));
            Assert.That(host.Cloud.InSession && guest.Cloud.InSession, Is.True);
        }

        [Test]
        public void TheVoiceHubSpeaksInTheMatchAndTheOtherPhonePlaysIt()
        {
            TwoPhones();
            Paired();
            bool tone = NetVoice.ToneSource;
            NetVoice.ToneSource = false;
            NetVoice.ResetForTests();
            try
            {
                var hostIo = new FakeVoiceIo { SourceRate = 8000.0 };
                var guestIo = new FakeVoiceIo { SourceRate = 8000.0 };
                var hostVoice = new NetVoice(hostGame, null, clock, log, hostIo);
                var guestVoice = new NetVoice(guestGame, null, clock, log, guestIo);
                hostVoice.Ready();
                guestVoice.Ready();
                hostGame.Settings["mic_mode"] = (long)NetVoice.ALL;
                // Each phone's hub with its own Game.lan and Game.session (on a phone App's LanHooks sets the seams).
                Func<Cloud> hostSession = () => host.Cloud;
                Func<Cloud> guestSession = () => guest.Cloud;
                void Voices(double delta)
                {
                    NetVoice.GameSession = NetVoice.GameLan = hostSession;
                    hostVoice.Process(delta);
                    NetVoice.GameSession = NetVoice.GameLan = guestSession;
                    guestVoice.Process(delta);
                }
                Voices(1.0 / 60.0);
                NetVoice.GameSession = hostSession;
                Assert.That(hostVoice.Channel(), Is.EqualTo("match"), "Game.session in session: the match room");
                Assert.That(hostVoice.Capturing, Is.True, "MIC MODE ALL: the microphone runs");
                Assert.That(guestVoice.Capturing, Is.False, "the guest's mic is OFF");
                for (int k = 0; k < 4; k++)
                {
                    for (int i = 0; i < NetVoice.FRAME_SAMPLES; i++)
                        hostIo.Mic.Add((float)(0.3 * Math.Sin(Math.PI * 2.0 * 300.0 * i / 8000.0)));
                    Voices(0.1);
                    Frame();
                }
                Assert.That(hostVoice.FramesSent, Is.GreaterThan(1), "the host spoke into the match");
                for (int i = 0; i < 10; i++)
                {
                    Frame();
                    Voices(0.016);
                }
                Assert.That(guestVoice.Heard.ContainsKey(host.Cloud.MyId), Is.True, "the guest's hub heard the host (speaking)");
                Assert.That(guestVoice.FramesHeard, Is.GreaterThan(0), "and played it");
                Assert.That(guestVoice.FramesSent + hostVoice.FramesHeard, Is.EqualTo(0), "nothing the other way");
            }
            finally
            {
                NetVoice.ToneSource = tone;
                NetVoice.ResetForTests();
            }
        }

        [Test]
        public void LeavingTheMatchIsLeftOnTheOtherPhone()
        {
            TwoPhones();
            Paired();
            host.Cloud.EndSession("left");
            Assert.That(hostEnded, Is.EqualTo(new[] { "left" }));
            Assert.That(host.Tcp, Is.Null, "the connection closes (lan.gd _leave_room)");
            Assert.That(host.Cloud.Room, Is.EqualTo(""));
            Assert.That(host.Cloud.Status, Is.EqualTo("offline"));
            Run(0.1);
            Assert.That(guestEnded, Is.EqualTo(new[] { "left" }), "its \"bye\" came first");
            Assert.That(guest.Cloud.Room, Is.EqualTo(""));
            Assert.That(guest.Tcp, Is.Null);
            Assert.That(guest.Cloud.Status, Is.EqualTo("offline"));
            Assert.That(host.Role, Is.EqualTo("host"), "HOST stays open (the tab stops it)");
            Run(1.5);
            Assert.That(guest.Hosts.Has(host.Cloud.MyId), Is.True, "and says so again");
        }

        [Test]
        public void ASilentPhoneHasLeftAndAPhoneAwayThatLongHasDroppedOut()
        {
            TwoPhones();
            Paired();
            host.Cloud.EventReceived += (k, d) => { };
            guest.Cloud.EventReceived += (k, d) => { };
            Run(7.0);                                      // (past LOAD_STALL_MS: a gap now is no load)
            Assert.That(host.Cloud.InSession && guest.Cloud.InSession, Is.True, "normal frames keep the local match");
            Run((Cloud.SILENCE_MS + 500) / 1000.0, host);  // (the guest's app freezes)
            Assert.That(hostEnded, Is.EqualTo(new[] { "left" }), "a silent other phone has left the local match");
            Assert.That(host.Tcp, Is.Null);
            Frame(guest);
            Assert.That(guestEnded, Is.EqualTo(new[] { "connection lost" }),
                "a phone away about as long as the other waits ends the local match as connection lost");
        }

        [Test]
        public void AwayForLessThanThatTheMatchGoesOn()
        {
            TwoPhones();
            Paired();
            host.Cloud.EventReceived += (k, d) => { };
            guest.Cloud.EventReceived += (k, d) => { };
            Run(7.0);
            Run((Cloud.AWAY_MS - 2000) / 1000.0, host);
            Run(1.0);
            Assert.That(host.Cloud.InSession && guest.Cloud.InSession, Is.True);
            Assert.That(hostEnded.Count + guestEnded.Count, Is.EqualTo(0));
        }

        [Test]
        public void ThisPhonesWifiGoneIsConnectionLost()
        {
            TwoPhones();
            Paired();
            Run(1.5);
            Assert.That(guest.MyIp, Is.EqualTo(GuestIp), "its address towards the other phone (address_towards)");
            Assert.That(host.MyIp, Is.EqualTo(HostIp));
            guestNet.Addresses = new[] { "127.0.0.1" };   // (Wi-Fi off)
            Run(1.2);
            Assert.That(guestEnded, Is.EqualTo(new[] { "connection lost" }), "it is the one that dropped out");
            Run(0.1);
            Assert.That(hostEnded, Is.EqualTo(new[] { "left" }), "the other phone: left");
        }

        // (Unity only: gap_lan_page.txt, ONE EMPTY LIST IS NO ANSWER) 16 ms, 100 ms and 400 ms a frame: measured in time. The
        // list is empty, or it is what Android alone tells (a hotspot phone that is on a Wi-Fi too: not its hotspot's address).
        [TestCase(16, "")]
        [TestCase(100, "")]
        [TestCase(400, "")]
        [TestCase(16, "192.168.77.5")]
        public void OneListOfAddressesThatCouldNotBeReadDoesNotEndTheMatchOneThatStaysAwayDoes(int frameMs, string told)
        {
            string[] unread = told == "" ? new string[0] : new[] { told };
            TwoPhones();
            Paired();
            void Go(double seconds)
            {
                for (int i = 0; i < (int)Math.Ceiling(seconds * 1000 / frameMs); i++)
                {
                    clock.TicksUs += frameMs * 1000L;
                    host.Process(frameMs / 1000.0);
                    guest.Process(frameMs / 1000.0);
                }
            }
            Go(2.0);
            Assert.That(guest.MyIp, Is.EqualTo(GuestIp));
            string[] mine = guestNet.Addresses;
            guestNet.Addresses = unread;
            Go(1.2);
            guestNet.Addresses = mine;
            Go(12.0);
            Assert.That(guestEnded.Count + hostEnded.Count, Is.EqualTo(0), "one empty list is no answer: this phone never left the Wi-Fi");
            for (int i = 0; i < 5; i++)
            {
                guestNet.Addresses = unread;
                Go(2.4);
                guestNet.Addresses = mine;
                Go(1.6);
            }
            Assert.That(guestEnded.Count + hostEnded.Count, Is.EqualTo(0), "each time there was a list again before NO_LIST_MS");
            Assert.That(host.Cloud.InSession && guest.Cloud.InSession, Is.True);
            guestNet.Addresses = unread;
            long from = clock.TicksMs;
            while (guestEnded.Count == 0 && clock.TicksMs - from < 20_000)
                Go(frameMs / 1000.0);
            Assert.That(guestEnded, Is.EqualTo(new[] { "connection lost" }), "a list that stays away: this phone dropped out");
            Assert.That(clock.TicksMs - from, Is.InRange(Lan.NO_LIST_MS, Lan.NO_LIST_MS + 2000 + 2 * frameMs));
            Assert.That(Lan.NO_LIST_MS + 2000, Is.LessThan(Cloud.SILENCE_MS), "before the other phone calls it silent");
            Go(0.5);
            Assert.That(hostEnded, Is.EqualTo(new[] { "left" }));
        }

        [Test]
        public void HostAndJoinLookAtThePhonesNetworksAnew()
        {
            TwoPhones();
            Assert.That(hostNet.Looks + guestNet.Looks, Is.EqualTo(0));
            Assert.That(host.Host(), Is.True);
            Assert.That(guest.Seek(), Is.True);
            Assert.That(hostNet.Looks, Is.EqualTo(1), "HOST");
            Assert.That(guestNet.Looks, Is.EqualTo(1), "JOIN");
            Run(60.0);
            Assert.That(hostNet.Looks + guestNet.Looks, Is.EqualTo(2), "never by itself");
            guestNet.Hinted = LanAddresses.HINT_VPN;
            Assert.That(guest.NetHint(), Is.EqualTo(LanAddresses.HINT_VPN));
            guest.Autotest = "lan";
            Assert.That(guest.NetHint(), Is.EqualTo(""), "two copies on one machine need no hint");
        }

        // ---------------------------------------------------------------- in the background (Unity only: gap_lan_page.txt)

        /// The app of `lan` is in the background for `seconds` (its frame loop stands still), the other phone's goes on.
        void Away(Lan lan, double seconds)
        {
            lan.PauseChanged(true);
            Run(seconds, lan == host ? guest : host);
            lan.PauseChanged(false);
        }

        [Test]
        public void AHostInTheBackgroundIsClosedAndComesBackWithItsCode()
        {
            TwoPhones();
            Assert.That(host.Host(), Is.True);
            Assert.That(guest.Seek(), Is.True);
            Assert.That(Until(() => guest.Hosts.Has(host.Cloud.MyId), 3.0), Is.True);
            string code = host.Code, nonce = GV.Str(host.Beacon()["nonce"]);
            Assert.That(hostNet.Locks - hostNet.Releases, Is.EqualTo(1));
            host.PauseChanged(true);
            Assert.That(host.Udp, Is.Null);
            Assert.That(host.Server, Is.Null, "no game port either: nobody waits for an answer that does not come");
            Assert.That(hostNet.Locks - hostNet.Releases, Is.EqualTo(0), "the Wi-Fi multicast lock costs battery");
            Assert.That(host.Role, Is.EqualTo("host"), "the page still says so");
            host.PauseChanged(true);                       // (said twice)
            net.Datagrams.Clear();
            // A guest that types the code meanwhile is told at once, not after JOIN_TIMEOUT_MS.
            Assert.That(guest.Join(host.Cloud.MyId, code), Is.True);
            Run(1.0, guest);
            Assert.That(guestFailed, Is.EqualTo(new[] { "gone" }));
            Run(8.0, guest);
            Assert.That(guest.Hosts.Count, Is.EqualTo(0), "its row goes from the other phone's list");
            Assert.That(net.Datagrams.FindAll(d => d.StartsWith(HostIp + ":", StringComparison.Ordinal)), Is.Empty);
            host.PauseChanged(false);
            Assert.That(hostNet.Locks - hostNet.Releases, Is.EqualTo(1));
            Assert.That(host.Code, Is.EqualTo(code), "the code its player told the other one");
            Assert.That(GV.Str(host.Beacon()["nonce"]), Is.EqualTo(nonce));
            Assert.That(Until(() => guest.Hosts.Has(host.Cloud.MyId), 1.5), Is.True, "found again at once");
            Assert.That(guest.Join(host.Cloud.MyId, code), Is.True);
            Accept();
            Assert.That(Until(() => host.Cloud.InSession && guest.Cloud.InSession, 5.0), Is.True);
        }

        [Test]
        public void AJoinInTheBackgroundKeepsWhatItFoundAndThatTimeDoesNotCount()
        {
            TwoPhones();
            Assert.That(host.Host(), Is.True);
            Assert.That(guest.Seek(), Is.True);
            Assert.That(Until(() => guest.Hosts.Has(host.Cloud.MyId), 3.0), Is.True);
            int changed = hostsChanged;
            guest.PauseChanged(true);                      // (its player looks at the phone's settings)
            Assert.That(guest.Udp, Is.Null);
            Assert.That(guestNet.Locks - guestNet.Releases, Is.EqualTo(0));
            Run(40.0, host);
            guest.PauseChanged(false);
            Assert.That(guestNet.Locks - guestNet.Releases, Is.EqualTo(1));
            Run(10.0);
            Assert.That(guest.Hosts.Has(host.Cloud.MyId), Is.True, "the game it had found, with the code typed so far");
            Assert.That(hostsChanged, Is.EqualTo(changed), "never gone from the list: nothing on the page changed");
            host.Stop();
            Assert.That(Until(() => guest.Hosts.Count == 0, 8.0), Is.True);
            Run(4.0);
            Assert.That(guest.NothingFoundMs(), Is.GreaterThan(3000));
            Away(guest, 60.0);
            Assert.That(guest.NothingFoundMs(), Is.LessThan(500), "NO GAME FOUND is ten seconds of looking, not of being away");
            Assert.That(host.Host(), Is.True);
            Assert.That(Until(() => guest.Hosts.Count == 1, 1.5), Is.True, "it asks at once");
        }

        [Test]
        public void AnAskAndAPairingLiveThroughAShortAbsence()
        {
            TwoPhones();
            Assert.That(host.Host(), Is.True);
            Assert.That(guest.Seek(), Is.True);
            Assert.That(Until(() => guest.Hosts.Has(host.Cloud.MyId), 3.0), Is.True);
            Assert.That(guest.Join(host.Cloud.MyId, host.Code), Is.True);
            Assert.That(Until(() => host.Asking != null && guest.WaitingAccept, 5.0), Is.True);
            Away(host, 5.0);                               // (a call comes in while the other player waits for ACCEPT)
            Run(0.5);
            Assert.That(host.Asking, Is.Not.Null, "the question is still on the host's screen");
            Assert.That(guest.WaitingAccept, Is.True);
            Away(guest, 5.0);
            Run(0.5);
            Assert.That(guest.WaitingAccept, Is.True);
            host.AnswerGuest(true);
            Assert.That(Until(() => host.Cloud.InSession && guest.Cloud.InSession, 5.0), Is.True);
            Assert.That(guestFailed, Is.Empty);
        }

        [Test]
        public void InAMatchAndOnNeitherPageNothingOpensOrCloses()
        {
            TwoPhones();
            Away(host, 1.0);
            Assert.That(hostNet.MadeUdp.Count, Is.EqualTo(0), "neither HOST nor JOIN");
            Paired();
            host.Stop();                                   // (LanTab.OnSession: a match runs without discovery)
            guest.Stop();
            int udp = hostNet.MadeUdp.Count, tcp = hostNet.MadeTcp.Count;
            Away(host, 2.0);
            Run(1.0);
            Assert.That(host.Cloud.InSession && guest.Cloud.InSession, Is.True, "a short absence in a match is Cloud's to judge, as before");
            Assert.That(hostNet.MadeUdp.Count, Is.EqualTo(udp));
            Assert.That(hostNet.MadeTcp.Count, Is.EqualTo(tcp));
            Assert.That(host.Role, Is.EqualTo(""));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void APortTakenMeanwhileIsSaid(bool hosting)
        {
            TwoPhones();
            Lan lan = hosting ? host : guest;
            var failed = new List<string>();
            lan.PairFailed += failed.Add;
            Assert.That(hosting ? host.Host() : guest.Seek(), Is.True);
            lan.PauseChanged(true);
            (hosting ? hostNet : guestNet).NoPorts = true;           // (another app has them)
            lan.PauseChanged(false);
            Assert.That(failed, Is.EqualTo(new[] { "port" }), "the page says it could not open, and offers HOST and JOIN again");
            Assert.That(lan.Role, Is.EqualTo(""));
            Assert.That(lan.Udp, Is.Null);
            lan.PauseChanged(true);
            lan.PauseChanged(false);
            Assert.That(failed.Count, Is.EqualTo(1), "said once: nothing is open any more");
        }

        [Test]
        public void ForgettingThisPlayerEndsTheMatchOnBothPhonesAndTheLansCopyOfTheKey()
        {
            // settings_account.gd forget_everything: Game.lan.stop(), Game.lan.forget_me()
            TwoPhones();
            Paired();
            string old = host.Cloud.MyId;
            Assert.That(old, Is.Not.EqualTo(""));
            host.ForgetMe();
            Assert.That(hostEnded, Is.EqualTo(new[] { "left" }));
            Assert.That(host.Role, Is.EqualTo(""), "HOST is over");
            Assert.That(host.Udp, Is.Null);
            Assert.That(host.Tcp, Is.Null);
            Assert.That(host.Cloud.Key, Is.Null);
            Assert.That(host.Cloud.MyId, Is.EqualTo(""));
            Assert.That(host.Cloud.PkPem, Is.EqualTo(""));
            Run(0.1);
            Assert.That(guestEnded, Is.EqualTo(new[] { "left" }), "the other phone is told");
            // The next HOST is the next player: before, it still said the deleted player's ID and key to the whole Wi-Fi.
            Assert.That(host.Host(), Is.True);
            Assert.That(host.GettingReady(), Is.True, "no key yet: HOST waits for the new one");
            Assert.That(host.Role, Is.EqualTo(""));
            host.Cloud.UseKey(LanGolden.Key("key2_private"));
            Assert.That(host.Host(), Is.True);
            Assert.That(host.Beacon().Get("id"), Is.Not.EqualTo(old));
        }

        [Test]
        public void ForgettingWhileAGuestAsksOrAPairingIsOnTheWayLeavesNothingOpen()
        {
            TwoPhones();
            Assert.That(host.Host(), Is.True);
            Assert.That(guest.Seek(), Is.True);
            Assert.That(Until(() => guest.Hosts.Has(host.Cloud.MyId), 3.0), Is.True);
            Assert.That(guest.Join(host.Cloud.MyId, host.Code), Is.True);
            Assert.That(Until(() => host.Asking != null && guest.WaitingAccept, 5.0), Is.True);
            guest.ForgetMe();
            Assert.That(guest.Tcp, Is.Null);
            Assert.That(guest.Cloud.Room, Is.EqualTo(""));
            Run(0.1);
            Assert.That(host.Asking, Is.Null, "its question is gone from the host's screen");
            host.ForgetMe();
            Assert.That(host.Server, Is.Null);
            Assert.That(hostStarted.Count + guestStarted.Count + hostEnded.Count + guestEnded.Count, Is.EqualTo(0));
        }

        [Test]
        public void AClosedConnectionIsTheOtherPhoneLeaving()
        {
            TwoPhones();
            Paired();
            host.Tcp.DisconnectFromHost();                // (the host's app is gone: no "bye")
            Run(0.1, guest);
            Assert.That(guestEnded, Is.EqualTo(new[] { "left" }));
            Assert.That(guest.Tcp, Is.Null);
            Assert.That(guest.Cloud.Status, Is.EqualTo("offline"));
        }

        [Test]
        public void AFrameOfABadSizeEndsTheMatch()
        {
            TwoPhones();
            Paired();
            ((FakeTcp)guest.Tcp).Write(new byte[] { 0, 0 });
            Run(0.1);
            Assert.That(hostEnded, Is.EqualTo(new[] { "left" }), "a frame of no bytes");
            Assert.That(host.Rxb, Is.Empty);
            Assert.That(guestEnded, Is.EqualTo(new[] { "left" }));
        }

        // ---------------------------------------------------------------- pairings that do not happen

        [Test]
        public void AHostThatIsGoneIsRefusedAsGone()
        {
            TwoPhones();
            Assert.That(host.Host(), Is.True);
            Assert.That(guest.Seek(), Is.True);
            Assert.That(Until(() => guest.Hosts.Count > 0, 3.0), Is.True);
            host.Stop();                                   // (the host left the tab: its game port closed)
            Assert.That(guest.Join(host.Cloud.MyId, "1234"), Is.True, "still listed");
            Run(0.1);
            Assert.That(guestFailed, Is.EqualTo(new[] { "gone" }));
            Assert.That(guest.Cloud.Room, Is.EqualTo(""));
            Assert.That(guest.Tcp, Is.Null);
        }

        [Test]
        public void AHostThatNeverAnswersIsGivenUpAfterJoinTimeout()
        {
            TwoPhones();
            Assert.That(host.Host(), Is.True);
            Assert.That(guest.Seek(), Is.True);
            Assert.That(Until(() => guest.Hosts.Count > 0, 3.0), Is.True);
            var given = new List<string>();
            guest.Cloud.InviteFailed += given.Add;
            Assert.That(guest.Join(host.Cloud.MyId, host.Code), Is.True);
            Run((Cloud.JOIN_TIMEOUT_MS - 1000) / 1000.0, guest);    // (the host's app froze)
            Assert.That(guest.Cloud.Room, Is.EqualTo("lan"), "still waiting");
            Run(1.5, guest);
            Assert.That(given, Is.EqualTo(new[] { "NORTH WOLF" }), "Cloud's _tick_room gives up after JOIN_TIMEOUT_MS");
            Assert.That(guest.Cloud.Room, Is.EqualTo(""));
            Assert.That(guest.Tcp, Is.Null, "the connection closed");
        }

        [Test]
        public void AThirdPhoneIsRefusedWhileTheHostIsPairedAndThenNoLongerListsIt()
        {
            TwoPhones();
            var thirdNet = new FakeLanNet(net, "192.168.1.30");
            Lan third = Phone(thirdNet, "key3_private", "EAST WOLF", out GameState _);
            var thirdFailed = new List<string>();
            third.PairFailed += thirdFailed.Add;
            Assert.That(third.Seek(), Is.True);
            Paired();
            Run(0.1, host, guest, third);
            Assert.That(third.Hosts.Has(host.Cloud.MyId), Is.True, "listed before the host paired");
            Assert.That(third.Join(host.Cloud.MyId, host.Code), Is.True);
            Run(0.1, host, guest, third);
            Assert.That(thirdFailed, Is.EqualTo(new[] { "gone" }), "the paired host closes a new connection at once");
            Assert.That(third.Cloud.Room, Is.EqualTo(""));
            Assert.That(host.Cloud.InSession && guest.Cloud.InSession, Is.True, "the match goes on");
            Assert.That(host.Pending, Is.Empty);
            Run((Lan.HOST_TIMEOUT_MS + 500) / 1000.0, host, guest, third);
            Assert.That(third.Hosts.Count, Is.EqualTo(0), "a paired host says nothing: it leaves the list");
            Assert.That(third.Join(host.Cloud.MyId, host.Code), Is.False, "no such host");
        }

        [Test]
        public void AConnectionThatNeverPairsIsClosedAfterPairWait()
        {
            TwoPhones();
            Assert.That(host.Host(), Is.True);
            var raw = new List<FakeTcp>();
            for (int i = 0; i < Lan.MAX_PENDING + 1; i++)
            {
                var c = (FakeTcp)guestNet.NewTcp();
                Assert.That(c.ConnectToHost(HostIp, (int)Lan.GAME_PORT), Is.EqualTo(0));
                c.Poll();
                Assert.That(c.GetStatus(), Is.EqualTo(TcpStatus.Connected));
                raw.Add(c);
            }
            Frame(host);
            Assert.That(host.Pending.Count, Is.EqualTo(Lan.MAX_PENDING), "MAX_PENDING at once");
            raw[(int)Lan.MAX_PENDING].Poll();
            Assert.That(raw[(int)Lan.MAX_PENDING].GetStatus(), Is.EqualTo(TcpStatus.None), "the one more closed");
            raw[0].Write(new byte[] { 0 });                 // (half a length: not yet a message)
            Run((Lan.PAIR_WAIT_MS - 500) / 1000.0, host);
            Assert.That(host.Pending.Count, Is.EqualTo(Lan.MAX_PENDING));
            Run(1.0, host);
            Assert.That(host.Pending, Is.Empty, "PAIR_WAIT_MS");
            raw[0].Poll();
            Assert.That(raw[0].GetStatus(), Is.EqualTo(TcpStatus.None));
            Assert.That(host.Cloud.Room, Is.EqualTo(""));
        }

        [Test]
        public void AJoinThatCannotStartIsFalse()
        {
            TwoPhones();
            Assert.That(host.Host(), Is.True);
            Assert.That(guest.Seek(), Is.True);
            Assert.That(Until(() => guest.Hosts.Count > 0, 3.0), Is.True);
            string id = host.Cloud.MyId;
            Assert.That(guest.Join("0123456789abcdef0123456789abcdef", host.Code), Is.False, "no such host");
            Assert.That(guest.Join(id, "123"), Is.False, "not CODE_DIGITS digits");
            Assert.That(guest.Join(id, "12a4"), Is.False);
            Assert.That(guest.Join(id, "12345"), Is.False);
            Assert.That(guestNet.MadeTcp, Is.Empty, "nothing connected");
            Assert.That(guest.Join(id, " " + host.Code + " "), Is.True, "the code's spaces are stripped");
            Assert.That(guest.Join(id, host.Code), Is.False, "a pairing going on");
            Accept();
            Assert.That(guest.Join(id, host.Code), Is.False, "a pairing going on, let in");
            Assert.That(Until(() => host.Cloud.InSession && guest.Cloud.InSession, 5.0), Is.True);
            Assert.That(host.Host(), Is.False, "no HOST in a match");
            Assert.That(guest.Seek(), Is.False, "no JOIN in a match");
        }

        // ---------------------------------------------------------------- two versions of the game (main a404eb58, E8)

        [TestCase(4L, Lan.PROTOCOL, TestName = "Versions: a Godot phone hosts, a Unity phone joins")]
        [TestCase(Lan.PROTOCOL, 4L, TestName = "Versions: a Unity phone hosts, a Godot phone joins")]
        [TestCase(Lan.PROTOCOL + 1, Lan.PROTOCOL, TestName = "Versions: a later build hosts, this one joins")]
        [TestCase(Lan.PROTOCOL, Lan.PROTOCOL + 1, TestName = "Versions: this build hosts, a later one joins")]
        public void TwoPhonesOfTwoVersionsAreToldWhyTheyCannotPlay(long hosts, long joins)
        {
            TwoPhones();
            host.Proto = hosts;
            host.Version = "1.14.1";
            guest.Proto = joins;
            Assert.That(host.Host(), Is.True);
            Assert.That(host.OtherVersionLooking(), Is.False);
            Assert.That(guest.Seek(), Is.True);
            string id = host.Cloud.MyId;
            Assert.That(Until(() => guest.Hosts.Has(id) && host.OtherVersionLooking(), 3.0), Is.True, "each heard the other");
            var listed = (GDict)guest.Hosts[id];
            Assert.That(Lan.NeedsUpdate(listed), Is.True, "listed as UPDATE NEEDED");
            Assert.That(listed["name"], Is.EqualTo("NORTH WOLF"));
            Assert.That(listed["proto"], Is.EqualTo(hosts));
            Assert.That(listed["v"], Is.EqualTo("1.14.1"));
            Assert.That(guest.OnlyOtherVersions(), Is.True);
            Run(12.0);
            Assert.That(guest.NothingFoundMs(), Is.EqualTo(0), "never the hint about the hotspot");
            Assert.That(guest.OnlyOtherVersions() && host.OtherVersionLooking(), Is.True, "for as long as both look");
            Assert.That(hostsChanged, Is.EqualTo(1), "heard again is no change");
            Assert.That(guest.Join(id, host.Code), Is.False, "never joined");
            Assert.That(guestNet.MadeTcp, Is.Empty, "no connection either");
            // the JOIN stops looking: the host's page says WAITING again HOST_TIMEOUT_MS after its last question
            guest.Stop();
            Run((Lan.HOST_TIMEOUT_MS + 100) / 1000.0);
            Assert.That(host.OtherVersionLooking(), Is.False);
        }

        [Test]
        public void AnotherVersionsQuestionIsAnsweredSoItsPlayerIsToldToo()
        {
            // (Unity only: Tools/ported_from/gap_lan_page.txt) A phone that hears no broadcast finds a host by the answer
            // straight back; one of another version is answered the same way, else its player only reads the hotspot hint.
            TwoPhones();
            guest.Proto = Lan.PROTOCOL + 1;
            Assert.That(host.Host(), Is.True);
            Frame(host);
            Assert.That(guest.Seek(), Is.True);
            Frame(guest);
            net.Datagrams.Clear();
            Frame(host);
            Assert.That(net.Datagrams, Is.EqualTo(new[]
            {
                HostIp + ":47790 -> " + GuestIp + ":47790", HostIp + ":47790 -> " + GuestIp + ":47790",
            }), "each question heard is answered to its sender, as this version's are");
            ((FakeUdp)guest.Udp).Inbox.Clear();
            host.Asking = new LanAsking(new FakeTcp(net, HostIp), null, null, null, null, clock.TicksMs);
            Frame(guest);
            Run(1.1, guest);
            net.Datagrams.Clear();
            host.PollUdp(0.0, clock.TicksMs);
            Assert.That(net.Datagrams, Is.Empty, "not while a guest asks the host's player");
            Assert.That(host.OtherVersionLooking(), Is.True, "(noticed all the same)");
        }

        [Test]
        public void APairingRefusedForItsVersionNamesTheReasonOnBothPhones()
        {
            TwoPhones();
            Assert.That(host.Host(), Is.True);
            Assert.That(guest.Seek(), Is.True);
            Assert.That(Until(() => guest.Hosts.Count > 0, 3.0), Is.True);
            Run(0.1);
            guest.BeaconT = 60.0;                    // (its first question is read, its next one far away: the pairing alone tells the host)
            Assert.That(host.OtherVersionLooking(), Is.False);
            // (the host's phone is another version by the time the guest asks: a later build that lists itself under this
            // number may refuse so too)
            host.Proto = Lan.PROTOCOL + 1;
            host.Version = "1.16.0";
            Assert.That(guest.Join(host.Cloud.MyId, host.Code), Is.True);
            Assert.That(Until(() => guestFailed.Count > 0, 3.0), Is.True);
            Assert.That(guestFailed, Is.EqualTo(new[] { "version" }));
            Assert.That(guest.RefusedProto, Is.EqualTo(Lan.PROTOCOL + 1));
            Assert.That(guest.RefusedVersion, Is.EqualTo("1.16.0"));
            Assert.That(guest.Cloud.Room, Is.EqualTo(""));
            Assert.That(host.Tries, Is.EqualTo(0), "no try of the code");
            Assert.That(host.Asking, Is.Null);
            Assert.That(host.OtherVersionLooking(), Is.True, "the host's player is told too");
            // the next JOIN begins with no refusal
            host.Proto = Lan.PROTOCOL;
            Run(1.2);
            Assert.That(guest.Join(host.Cloud.MyId, host.Code), Is.True);
            Assert.That(guest.RefusedProto, Is.EqualTo(-1));
            Assert.That(guest.RefusedVersion, Is.EqualTo(""));
        }

        [Test]
        public void AStrangersBeaconOfAnotherVersionDoesNotTakeAGameOffTheList()
        {
            TwoPhones();
            Assert.That(host.Host(), Is.True);
            Assert.That(guest.Seek(), Is.True);
            string id = host.Cloud.MyId;
            Assert.That(Until(() => guest.Hosts.Has(id), 3.0), Is.True);
            GDict forged = host.Beacon();             // (its id and key are on the network for everyone)
            forged["lw"] = Lan.PROTOCOL + 1;
            forged["name"] = "UPDATE ME";
            for (int i = 0; i < 40; i++)
            {
                ((FakeUdp)guest.Udp).Inbox.Enqueue(new FakeUdp.Packet(LanGolden.Bytes(forged), "192.168.1.66", (int)Lan.DISCOVERY_PORT));
                Run(0.05);
            }
            Assert.That(Lan.NeedsUpdate((GDict)guest.Hosts[id]), Is.False, "the game that can be joined stays");
            Assert.That(((GDict)guest.Hosts[id])["name"], Is.EqualTo("NORTH WOLF"));
            Assert.That(((GDict)guest.Hosts[id])["ip"], Is.EqualTo(HostIp));
            Assert.That(hostsChanged, Is.EqualTo(1), "and the page is not built again for it");
            // The host's phone was updated and hosts again: once its old game is no longer heard, it is UPDATE NEEDED; and
            // a game this phone can join takes the row back at once.
            host.Proto = Lan.PROTOCOL + 1;
            Run((Lan.HOST_TIMEOUT_MS + 1500) / 1000.0);
            Assert.That(Lan.NeedsUpdate((GDict)guest.Hosts[id]), Is.True);
            host.Proto = Lan.PROTOCOL;
            Run(1.2);
            Assert.That(Lan.NeedsUpdate((GDict)guest.Hosts[id]), Is.False);
        }

        [Test]
        public void TheOptionalFeaturesBothPhonesListAreTheSessions()
        {
            TwoPhones();
            host.Caps = new[] { "rules", "again", "voice2" };
            guest.Caps = new[] { "map2", "again", "rules" };
            Paired();
            Assert.That(host.SessionCaps, Is.EqualTo(new[] { "rules", "again" }), "in the host's own order");
            Assert.That(guest.SessionCaps, Is.EqualTo(new[] { "again", "rules" }), "in the guest's own order");
            guest.Cloud.EndSession("left");
            Run(0.2);
            Assert.That(guest.SessionCaps, Is.Empty);
            Assert.That(host.SessionCaps, Is.Empty);
            host.Caps = Lan.CAPS;
            Assert.That(host.Host() && guest.Seek(), Is.True);
            Assert.That(Until(() => guest.Hosts.Count > 0, 3.0), Is.True);
            Assert.That(guest.Join(host.Cloud.MyId, host.Code), Is.True);
            Accept();
            Assert.That(Until(() => host.Cloud.InSession && guest.Cloud.InSession, 5.0), Is.True, "a build without them plays all the same");
            Assert.That(host.SessionCaps, Is.Empty);
            Assert.That(guest.SessionCaps, Is.Empty);
        }

        // ---------------------------------------------------------------- the host's ACCEPT and the send queue (main a685a805)

        /// A pairing answer's bytes as one frame (lan_unit_check.gd _framed).
        static byte[] Framed(GDict d) => Lan.Frame(GStr.Utf8(GodotJson.Stringify(d)));

        [Test]
        public void ARightCodeWaitsForTheHostsAcceptInItsOneAskingSlot()
        {
            // lan_unit_check.gd _accept (main a685a805) on the local network in memory: the right code waits for the host's
            // player (its name and tag on the prompt), kept past PAIR_WAIT_MS, a second guest meanwhile "busy"; no answer
            // within ACCEPT_WAIT_MS is "slow", NO is "declined", a guest that gives up frees the slot, and ACCEPT lets the
            // guest in ("ok"), the match running over that connection.
            TwoPhones();
            var thirdNet = new FakeLanNet(net, "192.168.1.30");
            Lan third = Phone(thirdNet, "key3_private", "THIRD", out GameState thirdGame);
            int asks = 0;
            host.AskChanged += () => asks++;
            Assert.That(host.Host(), Is.True);
            Assert.That(guest.Seek(), Is.True);
            string hostId = host.Cloud.MyId;
            Assert.That(Until(() => guest.Hosts.Has(hostId), 3.0), Is.True, "the host was found");
            byte[] thirdMsg = Framed((GDict)third.PairMessage(Lan.ReadBeacon(LanGolden.Bytes(host.Beacon()), thirdGame), host.Code)[0]);

            // The right code: the guest waits for the host's player, who is asked.
            Assert.That(guest.Join(hostId, host.Code), Is.True, "the guest connects with the right code");
            Assert.That(Until(() => guest.WaitingAccept, 3.0), Is.True, "the guest waits for the host's ACCEPT");
            Assert.That(host.Asking, Is.Not.Null, "in the host's one asking slot");
            long t0 = host.Asking.T;
            Assert.That(host.Asking.Who["id"], Is.EqualTo(guest.Cloud.MyId));
            Assert.That(host.Asking.Who["name"], Is.EqualTo("SOUTH WOLF"));
            Assert.That(asks, Is.EqualTo(1), "ask_changed");
            Assert.That(host.Pending, Is.Empty);
            Assert.That(host.Beaconing(), Is.False, "no beacon meanwhile");
            Assert.That(guest.PairedWith(), Is.EqualTo("NORTH WOLF"));
            Assert.That(guest.Ok, Is.False);
            Assert.That(host.Cloud.Room, Is.EqualTo(""));
            Assert.That(host.AskLeftS(t0), Is.EqualTo(Lan.ACCEPT_WAIT_MS / 1000), "the host's player has 20 s to answer");
            Assert.That(host.AskLeftS(t0 + Lan.ACCEPT_WAIT_MS - 999), Is.EqualTo(1));
            Assert.That(host.AskLeftS(t0 + Lan.ACCEPT_WAIT_MS + 5000), Is.EqualTo(0));
            // The guest waits ACCEPT_WAIT_MS and a little, once: a second "wait" does not keep it longer.
            long wait = Lan.ACCEPT_WAIT_MS + 5000 - Cloud.JOIN_TIMEOUT_MS;
            Assert.That(guest.Cloud.AcceptMs - clock.TicksMs, Is.InRange(wait - 3000, wait));
            long until = guest.Cloud.AcceptMs;
            Frame();
            guest.OnFrame(GStr.Utf8("{\"t\":\"wait\"}"));
            Assert.That(guest.Cloud.AcceptMs, Is.EqualTo(until), "a second \"wait\" does not keep it longer");

            // Kept past PAIR_WAIT_MS while the host's player looks at the prompt; a second guest meanwhile is "busy".
            Run((Lan.PAIR_WAIT_MS + 1000) / 1000.0);
            Assert.That(host.Asking, Is.Not.Null, "the asking guest is kept past PAIR_WAIT_MS");
            Assert.That(guest.WaitingAccept, Is.True);
            Assert.That(guestFailed, Is.Empty);
            var raw = (FakeTcp)thirdNet.NewTcp();
            Assert.That(raw.ConnectToHost(HostIp, (int)Lan.GAME_PORT), Is.EqualTo(0));
            raw.Poll();
            raw.Write(thirdMsg);
            Frame(host);
            byte[] busyFrame = Framed(new GDict { ["t"] = "no", ["why"] = "busy" });
            Assert.That(GStr.HexEncode(busyFrame), Is.EqualTo("00177b2274223a226e6f222c22776879223a2262757379227d"));
            Assert.That(raw.GetData(raw.GetAvailableBytes()), Is.EqualTo(busyFrame), "a second guest meanwhile gets \"busy\"");
            Assert.That(host.Asking.Who["id"], Is.EqualTo(guest.Cloud.MyId), "and the first one keeps the slot");
            raw.DisconnectFromHost();

            // No answer within ACCEPT_WAIT_MS: "slow" for the guest, the slot free again.
            Assert.That(Until(() => guestFailed.Count > 0, Lan.ACCEPT_WAIT_MS / 1000.0), Is.True, "the guest was told");
            Assert.That(clock.TicksMs - t0, Is.InRange(Lan.ACCEPT_WAIT_MS + 1, Lan.ACCEPT_WAIT_MS + 100), "after ACCEPT_WAIT_MS");
            Assert.That(guestFailed, Is.EqualTo(new[] { "slow" }));
            Assert.That(host.Asking, Is.Null);
            Assert.That(host.Beaconing(), Is.True, "the beacon on again");
            Assert.That(GodotJson.Stringify(host.LastAsk), Is.EqualTo("{\"name\":\"SOUTH WOLF\",\"why\":\"slow\"}"));
            Assert.That(asks, Is.EqualTo(2));
            Assert.That(guest.RefusedBy, Is.EqualTo("NORTH WOLF"));
            Assert.That(guest.Cloud.Room, Is.EqualTo(""));
            Assert.That(guest.WaitingAccept, Is.False);

            // NO: "declined".
            Assert.That(Until(() => guest.Hosts.Has(hostId), 2.0), Is.True, "listed again");
            guestFailed.Clear();
            Assert.That(guest.Join(hostId, host.Code), Is.True);
            Assert.That(Until(() => guest.WaitingAccept, 3.0), Is.True);
            host.AnswerGuest(false);
            Assert.That(Until(() => guestFailed.Count > 0, 1.0), Is.True);
            Assert.That(guestFailed, Is.EqualTo(new[] { "declined" }), "NO tells the guest \"declined\"");
            Assert.That(host.Asking, Is.Null);
            Assert.That(host.LastAsk.Get("why"), Is.EqualTo("declined"));
            Assert.That(guest.RefusedBy, Is.EqualTo("NORTH WOLF"));

            // A guest that gives up (it closes its connection while it waits) frees the slot. The host's "wait", byte for
            // byte.
            raw = (FakeTcp)thirdNet.NewTcp();
            Assert.That(raw.ConnectToHost(HostIp, (int)Lan.GAME_PORT), Is.EqualTo(0));
            raw.Poll();
            raw.Write(thirdMsg);
            Assert.That(Until(() => host.Asking != null, 2.0), Is.True, "the third phone asks (checked once the gap is over)");
            byte[] waitFrame = Framed(new GDict { ["t"] = "wait" });
            Assert.That(GStr.HexEncode(waitFrame), Is.EqualTo("000c7b2274223a2277616974227d"));
            Assert.That(raw.GetData(raw.GetAvailableBytes()), Is.EqualTo(waitFrame), "the host's \"wait\" frame");
            Assert.That(host.Asking.Who["name"], Is.EqualTo("THIRD"));
            raw.DisconnectFromHost();
            Assert.That(Until(() => host.Asking == null, 1.0), Is.True);
            Assert.That(GodotJson.Stringify(host.LastAsk), Is.EqualTo("{\"name\":\"THIRD\",\"why\":\"gone\"}"), "a guest that gives up frees the slot");

            // ACCEPT: "ok", and the room's keys work over the same connection.
            Assert.That(Until(() => guest.Hosts.Has(hostId), 2.0), Is.True);
            guestFailed.Clear();
            Assert.That(guest.Join(hostId, host.Code), Is.True);
            Assert.That(Until(() => guest.WaitingAccept, 3.0), Is.True);
            host.AnswerGuest(true);
            guest.PollTcp();                               // (the host's "ok": no frame of the room handshake yet)
            Assert.That(guest.Ok, Is.True, "let in");
            Assert.That(guest.WaitingAccept, Is.False);
            Assert.That(guest.Cloud.AcceptMs, Is.EqualTo(clock.TicksMs), "the room handshake then has its usual time");
            Assert.That(host.Ok && host.Cloud.IsHost, Is.True);
            Assert.That(host.PairedWith(), Is.EqualTo("SOUTH WOLF"));
            Assert.That(GodotJson.Stringify(host.LastAsk), Is.EqualTo("{\"name\":\"SOUTH WOLF\",\"why\":\"ok\"}"));
            Assert.That(host.Asking, Is.Null);
            Assert.That(host.Beaconing(), Is.False);
            Assert.That(Until(() => host.Cloud.InSession && guest.Cloud.InSession, 5.0), Is.True,
                "after ACCEPT both phones are in the match over that connection, with the same keys");
            Assert.That(host.Cloud.Opponent.Get("id"), Is.EqualTo(guest.Cloud.MyId));
            Assert.That(guest.Cloud.Opponent.Get("id"), Is.EqualTo(hostId));
            Assert.That(guestFailed, Is.Empty);
        }

        /// HOST on the host, JOIN on the guest with the right code: the host's player is asked, the guest waits. Gives the
        /// host's end of the guest's connection.
        FakeTcp Asked()
        {
            TwoPhones();
            Assert.That(host.Host(), Is.True);
            Assert.That(guest.Seek(), Is.True);
            Assert.That(Until(() => guest.Hosts.Has(host.Cloud.MyId), 3.0), Is.True, "the host was found");
            Assert.That(guest.Join(host.Cloud.MyId, host.Code), Is.True);
            Assert.That(guest.RefusedBy, Is.EqualTo(""));
            Assert.That(Until(() => host.Asking != null && guest.WaitingAccept, 5.0), Is.True, "the host's player is asked");
            return (FakeTcp)host.Asking.Tcp;
        }

        [Test]
        public void AHostThatStopsWhileAGuestAsksTellsItSo()
        {
            // (stop: CANCEL, or the page closed, with the ACCEPT prompt on it)
            FakeTcp theirs = Asked();
            host.Stop();
            Assert.That(host.Asking, Is.Null);
            Assert.That(host.LastAsk.Get("why"), Is.EqualTo("busy"));
            Assert.That(theirs.GetStatus(), Is.EqualTo(TcpStatus.None), "its connection is closed");
            Run(0.1, guest);
            Assert.That(guestFailed, Is.EqualTo(new[] { "busy" }), "the guest is told at once, not left waiting");
            Assert.That(guest.RefusedBy, Is.EqualTo("NORTH WOLF"));
            Assert.That(guest.Tcp, Is.Null);
            // (and a new JOIN starts with no name of who refused the last one)
            Assert.That(host.Host(), Is.True);
            Assert.That(Until(() => guest.Hosts.Has(host.Cloud.MyId) && GV.Str(((GDict)guest.Hosts[host.Cloud.MyId])["nonce"]) == host.Nonce, 3.0), Is.True);
            Assert.That(guest.Join(host.Cloud.MyId, host.Code), Is.True);
            Assert.That(guest.RefusedBy, Is.EqualTo(""));
        }

        [Test]
        public void AGuestBlockedWhileItAsksIsNotLetIn()
        {
            Asked();
            hostGame.Block(guest.Cloud.MyId, "SOUTH WOLF");
            host.AnswerGuest(true);
            Assert.That(host.Asking, Is.Null);
            Assert.That(host.Cloud.Room, Is.EqualTo(""), "no match with a player blocked meanwhile");
            Assert.That(host.Tcp, Is.Null);
            Run(0.1);
            Assert.That(guestFailed, Is.EqualTo(new[] { "busy" }));
        }

        [Test]
        public void AGuestThatKeepsTalkingBeforeItIsLetInIsRefused()
        {
            // (a guest says nothing until it is let in: no more than one message's bytes are kept for it)
            FakeTcp theirs = Asked();
            var bytes = new byte[Cloud.MAX_MESSAGE + 2];
            ((FakeTcp)guest.Tcp).Write(bytes);
            Run(0.1, host);
            Assert.That(host.Asking, Is.Not.Null, "one message's bytes are kept");
            Assert.That(host.Asking.Rx.Length, Is.EqualTo(bytes.Length));
            ((FakeTcp)guest.Tcp).Write(new byte[1]);
            Frame(host);
            Assert.That(host.Asking, Is.Null, "one byte more ends the ask");
            Assert.That(host.LastAsk.Get("why"), Is.EqualTo("busy"));
            Assert.That(theirs.GetStatus(), Is.EqualTo(TcpStatus.None));
            Assert.That(host.Cloud.Room, Is.EqualTo(""));
        }

        [Test]
        public void WhatAGuestSaidWhileItWaitedIsReadOnceItIsLetIn()
        {
            Asked();
            // (its first room message, on the connection before the host's player answers)
            ((FakeTcp)guest.Tcp).Write(Lan.Frame(guest.Cloud.RoomPacket(new GDict { ["k"] = "join", ["wv"] = 4L })));
            Frame(host);
            Assert.That(host.Asking.Rx, Is.Not.Empty, "it waits with the ask");
            Assert.That(hostStarted, Is.Empty);
            host.AnswerGuest(true);
            host.PollTcp();
            Assert.That(hostStarted, Is.EqualTo(new[] { true }), "read as the match room's first message");
        }

        [Test]
        public void ARefusedGuestsBytesAreReadBeforeItsConnectionCloses()
        {
            // (_poll_server and _end_ask: unread bytes would make the close a reset, and the answer may never arrive)
            FakeTcp theirs = Asked();
            ((FakeTcp)guest.Tcp).Write(new byte[10]);
            host.AnswerGuest(false);                       // (in the same frame, before the host's Lan read them)
            Assert.That(theirs.UnreadAtClose, Is.EqualTo(0), "NO");
            Run(0.1, guest);
            Assert.That(guestFailed, Is.EqualTo(new[] { "declined" }));

            var third = (FakeTcp)new FakeLanNet(net, "192.168.1.30").NewTcp();
            Assert.That(third.ConnectToHost(HostIp, (int)Lan.GAME_PORT), Is.EqualTo(0));
            third.Poll();
            third.Write(Framed(new GDict { ["t"] = "pair" }));
            third.Write(new byte[3 * Cloud.MAX_MESSAGE]);
            FakeTcp its = third.Other;
            Frame(host);
            Assert.That(its.UnreadAtClose, Is.EqualTo(0), "a pairing message that is refused");
            Assert.That(third.GetData(third.GetAvailableBytes()), Is.EqualTo(Framed(new GDict { ["t"] = "no", ["why"] = "bad" })));
        }

        [Test]
        public void AHostsPlainAnswerInAMatchChangesNothing()
        {
            TwoPhones();
            Paired();
            foreach (string said in new[] { "{\"t\":\"no\",\"why\":\"busy\"}", "{\"t\":\"wait\"}", "{\"t\":\"ok\"}" })
                ((FakeTcp)host.Tcp).Write(Lan.Frame(GStr.Utf8(said)));
            Run(0.5);
            Assert.That(guest.Cloud.InSession && host.Cloud.InSession, Is.True, "the match goes on");
            Assert.That(guestFailed, Is.Empty);
            Assert.That(guest.WaitingAccept, Is.False);
        }

        [Test]
        public void APhoneThatTakesNothingNeverHoldsThisOneAndTheMatchEndsAsConnectionLost()
        {
            // lan_unit_check.gd _accept S5 (main a685a805): the guest's game stops taking what the host sends (frozen, or gone
            // without a word): the host never waits on it; past MAX_QUEUE waiting it ends the match as connection lost.
            TwoPhones();
            Paired();
            ((FakeTcp)host.Tcp).Takes = 0;
            var chunk = new byte[4000];
            long most = 0;
            int frames = 0;
            while (host.Tcp != null && frames < 20000)
            {
                host.SendFrame(chunk);
                frames++;
                most = Math.Max(most, host.OutQBytes);
                if (frames % 16 == 0)
                    host.PollTcp();
            }
            Assert.That(host.Tcp, Is.Null, "closed");
            Assert.That(host.Cloud.InSession, Is.False);
            Assert.That(hostEnded, Is.EqualTo(new[] { "connection lost" }));
            Assert.That(most, Is.InRange(Lan.MAX_QUEUE + 1, Lan.MAX_QUEUE + 4002), "nothing more piles up past MAX_QUEUE");
            Assert.That(frames, Is.LessThanOrEqualTo((int)(Lan.MAX_QUEUE / 4002) + 1 + 16), "ended at the next look");
            Assert.That(host.OutQBytes, Is.EqualTo(0));
            Assert.That(host.OutQ, Is.Empty);
            Run(0.1, guest);
            Assert.That(guestEnded, Is.EqualTo(new[] { "left" }), "the other phone finds its connection closed");
        }

        [Test]
        public void AFloodOfTinyMessagesWaitsInItsConnectionNotInThisPhone()
        {
            // (Unity only: Tools/ported_from/unity_only.txt) An other phone, let in by ACCEPT, sends messages of one byte as
            // fast as its connection takes them. 200 messages are taken a frame; the rest stays in the connection, whose
            // sender then waits, and never piles up in this phone's memory (each message cut from the pile a copy of it).
            TwoPhones();
            Paired();
            var flood = new byte[3 * 21000];                  // (about the 64 KB a frame reads)
            for (int i = 0; i < flood.Length; i += 3)
                flood[i + 1] = 1;                             // (one byte long, that byte 0: no message of this game)
            const int frames = 120;                           // (two seconds)
            int most = 0;
            for (int i = 0; i < frames; i++)
            {
                ((FakeTcp)guest.Tcp).Write(flood);
                Frame(host);
                most = Math.Max(most, host.Rxb.Length);
            }
            Assert.That(most, Is.LessThan((1 << 16) + Cloud.MAX_MESSAGE + 2), "the most that waited in this phone");
            Assert.That(host.Rxb.Length + host.Tcp.GetAvailableBytes(), Is.EqualTo(frames * (flood.Length - 200 * 3)),
                "200 messages taken a frame, none lost");
            Assert.That(host.Cloud.InSession, Is.True, "the match goes on");
            Assert.That(hostEnded, Is.Empty);
        }

        [Test]
        public void MessagesCutAnywhereBetweenTwoReadsAllArriveInOrder()
        {
            TwoPhones();
            Paired();
            var got = new List<string>();
            host.Cloud.EventReceived += (k, d) => got.Add(k + GodotJson.Stringify(d));
            var theirs = (FakeTcp)guest.Tcp;
            int round = 0;
            // Three messages' bytes, held back by a connection that takes nothing, then given in two parts.
            byte[] Three()
            {
                theirs.Takes = 0;
                for (int i = 0; i < 3; i++)
                    guest.Cloud.SendEvent("hit", new List<object> { "m" + GV.Str(round * 10L + i) });
                var all = new List<byte>();
                foreach (byte[] f in guest.OutQ)
                    all.AddRange(f);
                Assert.That(guest.OutQ.Count, Is.EqualTo(3));
                guest.QueueClear();
                theirs.Takes = int.MaxValue;
                return all.ToArray();
            }
            int first = (Three().Length + 2) / 3;             // (about one message's length; these three are never given)
            var cuts = new List<int> { 0, 1, 2, 3 };
            for (int c = first - 6; c <= first + 8; c++)
                cuts.Add(c);
            foreach (int cut in cuts)
            {
                round++;
                byte[] all = Three();
                got.Clear();
                clock.TicksUs += 500_000;                     // (well inside what a phone may say in a second)
                theirs.Write(all[..cut]);
                Frame(host);
                theirs.Write(all[cut..]);
                Frame(host);
                string m = "hit[\"m" + GV.Str((long)round);
                Assert.That(got, Is.EqualTo(new[] { m + "0\"]", m + "1\"]", m + "2\"]" }), "cut after " + cut + " bytes of " + all.Length);
                Assert.That(host.Rxb, Is.SameAs(Array.Empty<byte>()));
            }
            Assert.That(host.Cloud.InSession, Is.True);
        }

        [Test]
        public void AMessageIsReadOnceEvenWhenWhatHearsItThrows()
        {
            // (Godot's function that failed ends alone, and its caller goes on; here the frame ends with the exception)
            TwoPhones();
            Paired();
            var got = new List<string>();
            host.Cloud.EventReceived += (k, d) =>
            {
                got.Add(k);
                if (k == "second")
                    throw new InvalidOperationException("the arena's own error");
            };
            foreach (string k in new[] { "first", "second", "third" })
                guest.Cloud.SendEvent(k, new List<object>());
            Assert.Throws<InvalidOperationException>(() => host.Process(1.0 / 60.0));
            Assert.That(host.Rxb, Is.EqualTo(((FakeTcp)guest.Tcp).Sent[^1]), "the messages read are gone, the next one waits");
            Frame(host);
            Assert.That(got, Is.EqualTo(new[] { "first", "second", "third" }));
            Assert.That(host.Rxb, Is.SameAs(Array.Empty<byte>()));
            Assert.That(host.Cloud.InSession, Is.True);
        }

        [Test]
        public void WhatCameAfterARefusalIsNotReadAsTheNextConnections()
        {
            // (a listener of pair_failed that joins again at once, over a new connection: the old one's bytes went with it)
            Asked();
            string hostId = host.Cloud.MyId;
            var theirs = (FakeTcp)host.Asking.Tcp;
            ITcpPeer first = guest.Tcp;
            guest.PairFailed += why =>
            {
                if (why == "declined")
                    Assert.That(guest.Join(hostId, host.Code), Is.True);
            };
            theirs.Write(Framed(new GDict { ["t"] = "no", ["why"] = "declined" }));
            theirs.Write(Framed(new GDict { ["t"] = "wait" }));      // (the host said this for the connection that is gone)
            Frame(guest);
            Assert.That(guestFailed, Is.EqualTo(new[] { "declined" }));
            Assert.That(guest.Tcp, Is.Not.Null.And.Not.SameAs(first), "it joined again");
            Assert.That(guest.WaitingAccept, Is.False, "nothing said on the old connection counts for the new one");
            Assert.That(guest.Rxb, Is.SameAs(Array.Empty<byte>()), "nor waits for it");
        }

        [Test]
        public void AHostThatSaysOkAgainAndAgainCannotKeepTheGuestWaiting()
        {
            // lan_unit_check.gd _ok_once (main a685a805): only the first "ok" counts (as only the first "wait"), so the
            // guest still gives up JOIN_TIMEOUT_MS after it (Cloud's _tick_room): a host cannot keep this phone waiting.
            TwoPhones();
            Assert.That(host.Host(), Is.True);
            Assert.That(guest.Seek(), Is.True);
            Assert.That(Until(() => guest.Hosts.Has(host.Cloud.MyId), 3.0), Is.True);
            var gaveUp = new List<string>();
            guest.Cloud.InviteFailed += gaveUp.Add;
            Assert.That(guest.Join(host.Cloud.MyId, host.Code), Is.True);     // (the host's frames stop: it never answers)
            byte[] ok = GStr.Utf8("{\"t\":\"ok\"}");
            guest.OnFrame(GStr.Utf8("{\"t\":\"wait\"}"));
            guest.OnFrame(ok);
            long first = guest.Cloud.AcceptMs;
            Assert.That(guest.Ok, Is.True, "let in");
            Assert.That(guest.WaitingAccept, Is.False);
            Assert.That(first, Is.EqualTo(clock.TicksMs));
            long moved = 0;
            for (int i = 0; i < 3; i++)
            {
                clock.TicksUs += 20_000;
                guest.OnFrame(ok);
                moved = Math.Max(moved, guest.Cloud.AcceptMs - first);
            }
            Assert.That(moved, Is.EqualTo(0), "a later \"ok\" does not move the give-up clock");
            guest.Cloud.TickRoom(0.0, first + Cloud.JOIN_TIMEOUT_MS);
            Assert.That(guest.Cloud.Room, Is.EqualTo("lan"), "still waiting");
            Assert.That(gaveUp, Is.Empty);
            guest.Cloud.TickRoom(0.0, first + Cloud.JOIN_TIMEOUT_MS + 1);
            Assert.That(guest.Cloud.Room, Is.EqualTo(""));
            Assert.That(gaveUp, Is.EqualTo(new[] { "NORTH WOLF" }), "it gives up JOIN_TIMEOUT_MS after the first \"ok\"");
        }

        // ---------------------------------------------------------------- discovery

        [Test]
        public void BeaconsGoToEachPrivateNetworksBroadcastOnEachPortOnceASecond()
        {
            TwoPhones();
            host.DestPorts = new List<long> { Lan.DISCOVERY_PORT, HOST_PORT };
            Assert.That(host.Host(), Is.True);
            Frame(host);
            string from = HostIp + ":" + Lan.DISCOVERY_PORT + " -> ";
            Assert.That(net.Datagrams, Is.EqualTo(new[] { from + "192.168.1.255:47790", from + "192.168.1.255:47820" }),
                "each private network's /24 broadcast, not the limited one (the 21 Dec LAN fixes: the beacon stays there)");
            net.Datagrams.Clear();
            Run(0.9, host);
            Assert.That(net.Datagrams, Is.Empty);
            Run(0.2, host);
            Assert.That(net.Datagrams.Count, Is.EqualTo(2), "once a second");
            host.Autotest = "lan";
            net.Datagrams.Clear();
            Run(1.0, host);
            Assert.That(net.Datagrams[net.Datagrams.Count - 1], Is.EqualTo(from + "127.0.0.1:47820"),
                "an automated run says it on 127.0.0.1 too");
        }

        // Tools/ported_from/gap_lan_page.txt, A HOST ON NO NETWORK SAYS NOTHING. The phone's list of addresses was read and
        // names no network (no Wi-Fi, no hotspot; LanAddresses left mobile data's and a VPN's out; 192.0.0.x is the phone's
        // own end of an IPv6-only mobile network): what goes to 255.255.255.255 then leaves over mobile data.
        [TestCase("127.0.0.1")]
        [TestCase("192.0.0.4 fe80:0:0:0:0:0:0:1 127.0.0.1 0:0:0:0:0:0:0:1")]
        public void AHostOnNoNetworkKeepsItsBeaconToItself(string addresses)
        {
            TwoPhones();
            string[] wifi = hostNet.Addresses;
            hostNet.Addresses = addresses.Split(' ');
            Assert.That(host.Host(), Is.True);
            Run(3.0, host);
            Assert.That(net.Datagrams, Is.Empty, "the player's name, ID and key stay in the phone");
            // a list that names a network, or none that could be read: as ever
            string to = HostIp + ":47790 -> ";
            foreach ((string[] list, string broadcast) in new[]
            {
                (new[] { "127.0.0.1", "141.20.5.6" }, "255.255.255.255:47790"),      // (a Wi-Fi with public addresses)
                (new string[0], "255.255.255.255:47790"),
                (wifi, "192.168.1.255:47790"),                                       // (the Wi-Fi or the hotspot is on)
            })
            {
                hostNet.Addresses = list;
                net.Datagrams.Clear();
                Run(1.1, host);
                Assert.That(net.Datagrams, Is.Not.Empty.And.All.EqualTo(to + broadcast), string.Join(" ", list));
            }
            // JOIN's question names nobody: it goes out on any phone
            guestNet.Addresses = addresses.Split(' ');
            Assert.That(guest.Seek(), Is.True);
            net.Datagrams.Clear();
            Frame(guest);
            Assert.That(net.Datagrams, Is.EqualTo(new[] { GuestIp + ":47790 -> 255.255.255.255:47790" }));
            Frame(host);
            Assert.That(net.Datagrams[1], Is.EqualTo(to + GuestIp + ":47790"), "and is answered to its sender alone");
        }

        [Test]
        public void ASeekIsAnsweredStraightBackWithTheBeacon()
        {
            TwoPhones();
            Assert.That(host.Host(), Is.True);
            Frame(host);
            Assert.That(guest.Seek(), Is.True);
            net.Datagrams.Clear();
            Frame(guest);
            Assert.That(net.Datagrams[0], Is.EqualTo(GuestIp + ":47790 -> 255.255.255.255:47790"), "the seek");
            net.Datagrams.Clear();
            Frame(host);
            Assert.That(net.Datagrams, Is.EqualTo(new[]
            {
                HostIp + ":47790 -> " + GuestIp + ":47790", HostIp + ":47790 -> " + GuestIp + ":47790",
            }), "each seek heard (one per broadcast address) is answered to its sender");
            Frame(guest);
            Assert.That(guest.Hosts.Has(host.Cloud.MyId), Is.True);
        }

        [Test]
        public void TheSeekCarriesANewRandomNumberForEachJoinNeverThePlayerId()
        {
            // The 21 Dec LAN fixes (main's lan.gd seek_msg, lan_unit_check.gd S6b): what JOIN puts on the network is
            // {lw, t "seek", n, v}, n 16 lower-case hex digits made for each JOIN and v the game's version, never the player
            // id; the host answers it, the phone that asked does not take its own.
            TwoPhones();
            Assert.That(host.Host(), Is.True);
            Frame(host);
            var numbers = new List<string>();
            for (int join = 0; join < 2; join++)
            {
                Assert.That(guest.Seek(), Is.True, "JOIN");
                Frame(guest);
                var seeks = new List<byte[]>();
                foreach (FakeUdp.Packet p in ((FakeUdp)host.Udp).Inbox)
                {
                    if (p.Ip == GuestIp)
                        seeks.Add(p.Data);
                }
                Assert.That(seeks.Count, Is.EqualTo(2), "one seek per broadcast address reached the host");
                byte[] pkt = seeks[0];
                Assert.That(seeks[1], Is.EqualTo(pkt), "the same question to each");
                GDict d = Lan.ReadJson(pkt);
                var keys = d.Keys();
                keys.Sort(StringComparer.Ordinal);
                Assert.That(keys, Is.EqualTo(new[] { "lw", "n", "t", "v" }), GStr.FromUtf8(pkt));
                Assert.That(GV.Int(d["lw"]), Is.EqualTo(Lan.PROTOCOL));
                Assert.That(d["t"], Is.EqualTo("seek"));
                Assert.That(d["v"], Is.EqualTo(BuildInfo.Version));
                string n = GV.Str(d["n"]);
                Assert.That(Lan.HexOk(n, 16), Is.True, "16 lower-case hex digits: " + n);
                Assert.That(GStr.FromUtf8(pkt), Does.Not.Contain(guest.Cloud.MyId), "never the player id");
                Assert.That(host.IsSeek(pkt), Is.True, "the host answers it");
                Assert.That(guest.IsSeek(pkt), Is.False, "the phone that asked does not take its own");
                numbers.Add(n);
                Frame(host);
                Frame(guest);
                Assert.That(guest.Hosts.Has(host.Cloud.MyId), Is.True, "the answer lists the host");
                guest.Stop();
                Frame(host);
            }
            Assert.That(numbers[1], Is.Not.EqualTo(numbers[0]), "a new number for each JOIN: nothing ties two searches");
        }

        [Test]
        public void AGuestWithoutTheDiscoveryPortFindsHostsByAsking()
        {
            TwoPhones();
            var otherApp = (FakeUdp)guestNet.NewUdp();
            Assert.That(otherApp.Bind((int)Lan.DISCOVERY_PORT), Is.EqualTo(0));
            Assert.That(guest.Seek(), Is.True, "any port will do for JOIN");
            Assert.That(guest.Udp.GetLocalPort(), Is.Not.EqualTo((int)Lan.DISCOVERY_PORT));
            Assert.That(host.Host(), Is.True);
            Assert.That(Until(() => guest.Hosts.Count > 0, 3.0), Is.True, "the seeks' answers come to its port");
        }

        [Test]
        public void AHostNeedsTheDiscoveryPort()
        {
            TwoPhones();
            var otherApp = (FakeUdp)hostNet.NewUdp();
            Assert.That(otherApp.Bind((int)Lan.DISCOVERY_PORT), Is.EqualTo(0));
            Assert.That(host.Host(), Is.False);
            Assert.That(host.Role, Is.EqualTo(""));
            Assert.That(host.Udp, Is.Null);
            Assert.That(net.Servers, Is.Empty, "no game port opened");
            Assert.That(hostNet.Locks, Is.EqualTo(0));
        }

        [Test]
        public void AHostNotHeardLeavesTheListAfterHostTimeout()
        {
            TwoPhones();
            Assert.That(host.Host(), Is.True);
            Assert.That(guest.Seek(), Is.True);
            Assert.That(Until(() => guest.Hosts.Count > 0, 3.0), Is.True);
            Assert.That(hostsChanged, Is.EqualTo(1));
            host.Stop();
            Run((Lan.HOST_TIMEOUT_MS - 1500) / 1000.0);
            Assert.That(guest.Hosts.Count, Is.EqualTo(1));
            Run(2.0);
            Assert.That(guest.Hosts.Count, Is.EqualTo(0));
            Assert.That(hostsChanged, Is.EqualTo(2), "hosts_changed");
        }

        // Sixteen games of other versions (or one stranger's sixteen made-up ones) fill the list.
        [Test]
        public void GamesOfAnotherVersionNeverKeepOneThisPhoneCanJoinOffTheList()
        {
            TwoPhones();
            Assert.That(guest.Seek(), Is.True);
            void Hear(string names, int count, long lw)
            {
                for (int i = 0; i < count; i++)
                {
                    ((FakeUdp)guest.Udp).Inbox.Enqueue(new FakeUdp.Packet(MadeUpBeacon(names + " " + GV.Str(i), lw), "192.168.1." + GV.Str(100 + i),
                                                                          (int)Lan.DISCOVERY_PORT));
                }
            }
            Hear("OLD WOLF", 20, 4);
            Frame(guest);
            Assert.That(guest.Hosts.Count, Is.EqualTo(Lan.MAX_HOSTS));
            string first = null;
            foreach (KeyValuePair<string, object> e in guest.Hosts)
                first ??= e.Key;
            Assert.That(host.Host(), Is.True);
            hostsChanged = 0;
            for (int s = 0; s < 6; s++)
            {
                Run(1.0);
                Hear("OLD WOLF", 20, 4);
                Frame();
                Assert.That(guest.Hosts.Has(host.Cloud.MyId), Is.True, "the game this phone can join is listed, and stays");
                Assert.That(guest.Hosts.Count, Is.EqualTo(Lan.MAX_HOSTS));
            }
            Assert.That(guest.Hosts.Has(first), Is.True, "in the place of the last of the others");
            Assert.That(hostsChanged, Is.EqualTo(1), "the page is built again once");
            Assert.That(guest.Join(host.Cloud.MyId, host.Code), Is.True);
            guest.Cloud.LeaveRoom();
            // a list full of games this phone can join takes no more (MAX_HOSTS), whoever asks for a place
            Hear("EAST WOLF", 20, Lan.PROTOCOL);
            Frame(guest);
            Assert.That(guest.Hosts.Count, Is.EqualTo(Lan.MAX_HOSTS));
            foreach (KeyValuePair<string, object> e in guest.Hosts)
                Assert.That(Lan.NeedsUpdate((GDict)e.Value), Is.False);
            hostsChanged = 0;
            Hear("WEST WOLF", 20, Lan.PROTOCOL);
            Hear("OLD WOLF", 20, 4);
            Frame(guest);
            Assert.That(hostsChanged, Is.EqualTo(0));
            Assert.That(guest.Hosts.Has(host.Cloud.MyId), Is.True);
        }

        // F3 of the review: the JOIN page's frame (its timeout walk of the list) and a match's frames allocate nothing a
        // frame (Tools/AGENTS.txt: per-frame code allocates nothing).

        static object sink;

        /// Bytes allocated on this thread by `times` runs of `body` after one run.
        static long Allocated(Action body, int times)
        {
            body();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < times; i++)
                body();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        /// A beacon of a host the test makes up: a beacon carries no signature, its id is the hash of the key text it
        /// carries (all ReadBeacon checks, with the text's form: Cloud.KeyTextOk), so the guest's key text with one of its
        /// lines changed stands in for the key. `lw`: its protocol (another: UPDATE NEEDED).
        byte[] MadeUpBeacon(string name, long lw = Lan.PROTOCOL)
        {
            string[] lines = guest.Cloud.PkPem.Split('\n');
            lines[2] = GStr.Sha256Text("a made-up host key: " + name);      // (64 characters, all of base64's, as in every full line)
            string pk = string.Join("\n", lines);
            return LanGolden.Bytes(new GDict
            {
                ["lw"] = lw, ["t"] = "host", ["id"] = GStr.Left(GStr.Sha256Text(pk), 32), ["name"] = name, ["bundle"] = "",
                ["pk"] = pk, ["port"] = Lan.GAME_PORT, ["nonce"] = GStr.Left(GStr.Sha256Text("nonce: " + name), 32),
                ["v"] = "1.14.1", ["caps"] = new List<object>(),
            });
        }

        static readonly string[] ThreeHosts = { "EAST WOLF", "WEST WOLF", "HILL WOLF" };

        /// The three made-up hosts' beacons on the guest's discovery socket, from three addresses (the last one of another
        /// version of the game).
        void ThreeBeacons()
        {
            var udp = (FakeUdp)guest.Udp;
            for (int i = 0; i < ThreeHosts.Length; i++)
                udp.Inbox.Enqueue(new FakeUdp.Packet(MadeUpBeacon(ThreeHosts[i], i == 2 ? 4 : Lan.PROTOCOL), "192.168.1." + GV.Str(31 + i), (int)Lan.DISCOVERY_PORT));
        }

        [Test, Category("NotOnThePhone")]   // (IL2CPP counts no thread's allocations)
        public void AJoinPageThatListsHostsAllocatesNothingAFrame()
        {
            TwoPhones();
            Assert.That(guest.Seek(), Is.True);
            ThreeBeacons();
            Frame(guest);
            Assert.That(guest.Hosts.Count, Is.EqualTo(3), "three hosts listed");
            Assert.That(hostsChanged, Is.EqualTo(3));
            // 1 ms frames: no seek is due in these (once a second) and no host times out.
            Action frame = () =>
            {
                clock.TicksUs += 1000;
                guest.Process(0.001);
            };
            long probe = Allocated(() => sink = new byte[1024], 4);
            if (probe >= 4 * 1024)
            {
                Assert.That(Allocated(frame, 100), Is.EqualTo(0), "bytes allocated by 100 frames of a JOIN page that lists three hosts");
            }
            else
            {
#if UNITY_5_3_OR_NEWER
                // Unity's Mono counts no thread's bytes: the Test Framework's GC.Alloc recorder does (MatchOwnFighterTests).
                TestContext.WriteLine("GC.GetAllocatedBytesForCurrentThread counted " + GV.Str(probe) + " of 4096 bytes: Unity's GC.Alloc recorder measures instead");
                Assert.That(() => { sink = new byte[1024]; }, UnityEngine.TestTools.Constraints.Is.AllocatingGCMemory(), "Unity's GC.Alloc recorder, given a 1 KB array");
                frame();
                Assert.That(() => { for (int i = 0; i < 100; i++) frame(); }, UnityEngine.TestTools.Constraints.ConstraintExtensions.AllocatingGCMemory(Is.Not), "100 frames");
#else
                Assert.Fail("GC.GetAllocatedBytesForCurrentThread counted " + GV.Str(probe) + " of 4096 bytes on this runtime");
#endif
            }
            Assert.That(guest.Hosts.Count, Is.EqualTo(3), "none timed out");
            Assert.That(hostsChanged, Is.EqualTo(3));
            Run(Lan.HOST_TIMEOUT_MS / 1000.0, guest);
            Assert.That(guest.Hosts.Count, Is.EqualTo(0), "not heard for HOST_TIMEOUT_MS: all three leave the list");
            Assert.That(hostsChanged, Is.EqualTo(4), "in one hosts_changed");
            ThreeBeacons();
            Frame(guest);
            Assert.That(guest.Hosts.Count, Is.EqualTo(3), "heard again: listed again");
        }

        [Test]
        public void AListChangedOutsideTheLanTimesOutAsItIs()
        {
            TwoPhones();
            Assert.That(guest.Seek(), Is.True);
            ThreeBeacons();
            Frame(guest);
            Assert.That(guest.Hosts.Count, Is.EqualTo(3));
            string first = guest.Hosts.Keys()[0];
            // (a test's list made by hand, as LobbyLanTests fills it: one host taken out, another put in)
            guest.Hosts.Erase(first);
            guest.Hosts["made-up"] = new GDict { ["name"] = "SOUTH WOLF", ["seen"] = clock.TicksMs };
            Frame(guest);
            Assert.That(guest.Hosts.Count, Is.EqualTo(3));
            ThreeBeacons();                                  // the one taken out is heard again
            Frame(guest);
            Assert.That(guest.Hosts.Count, Is.EqualTo(4));
            Assert.That(guest.Hosts.Has(first), Is.True);
            Run((Lan.HOST_TIMEOUT_MS - 500) / 1000.0, guest);
            Assert.That(guest.Hosts.Count, Is.EqualTo(4), "none timed out yet");
            int changed = hostsChanged;
            Run(1.0, guest);
            Assert.That(guest.Hosts.Count, Is.EqualTo(0), "the four leave the list, the one put in by hand too");
            Assert.That(hostsChanged, Is.EqualTo(changed + 2), "the one put in by hand was last seen two frames before the "
                                                               + "three: it leaves in a frame of its own");
            guest.Hosts["made-up"] = new GDict { ["name"] = "SOUTH WOLF", ["seen"] = clock.TicksMs - Lan.HOST_TIMEOUT_MS - 1 };
            Frame(guest);
            Assert.That(guest.Hosts.Count, Is.EqualTo(0), "a host put in by hand and not heard for too long leaves at once");
        }

        [Test]
        public void AFrameThatEmptiesTheBufferLeavesTheOneEmptyArray()
        {
            TwoPhones();
            Paired();
            Run(0.5);
            Assert.That(guest.Rxb, Is.SameAs(Array.Empty<byte>()), "the guest's buffer, its frames read");
            Assert.That(host.Rxb, Is.SameAs(Array.Empty<byte>()), "the host's buffer, its frames read");
            Assert.That(host.Cloud.InSession && guest.Cloud.InSession, Is.True, "the match goes on");
        }

        [Test]
        public void ABlockedPlayersHostIsNotListed()
        {
            TwoPhones();
            guestGame.Block(host.Cloud.MyId, "NORTH WOLF");
            Assert.That(host.Host(), Is.True);
            Assert.That(guest.Seek(), Is.True);
            Run(2.0);
            Assert.That(guest.Hosts.Count, Is.EqualTo(0));
            Assert.That(hostsChanged, Is.EqualTo(0));
        }

        [Test]
        public void ANewCodeIsANewBeacon()
        {
            TwoPhones();
            Assert.That(host.Host(), Is.True);
            Assert.That(guest.Seek(), Is.True);
            Assert.That(Until(() => guest.Hosts.Count > 0, 3.0), Is.True);
            string nonce = GV.Str(((GDict)guest.Hosts[host.Cloud.MyId])["nonce"]);
            var refusedAt = new List<long>();
            guest.PairFailed += _ => refusedAt.Add(clock.TicksMs);
            for (int i = 0; i < Lan.MAX_TRIES; i++)
            {
                Assert.That(guest.Join(host.Cloud.MyId, Wrong(host.Code)), Is.True);
                Assert.That(Until(() => guestFailed.Count > i, 3.0), Is.True);
            }
            Assert.That(guestFailed, Is.EqualTo(new[] { "code", "code", "code", "code", "code" }));
            for (int i = 1; i < refusedAt.Count; i++)
                Assert.That(refusedAt[i] - refusedAt[i - 1], Is.GreaterThanOrEqualTo(Lan.WRONG_GAP_MS), "one try a second (WRONG_GAP_MS)");
            Assert.That(codesChanged, Is.EqualTo(2), "MAX_TRIES wrong codes: the host shows a new one");
            Assert.That(host.LockLeftS(), Is.EqualTo(Lan.LOCK_MS / 1000), "and checks no try for LOCK_MS (main's lock)");
            Run(1.2);
            Assert.That(GV.Str(((GDict)guest.Hosts[host.Cloud.MyId])["nonce"]), Is.Not.EqualTo(nonce));
            Assert.That(hostsChanged, Is.EqualTo(2), "the list changed with it");
            Assert.That(guest.Join(host.Cloud.MyId, host.Code), Is.True);
            Assert.That(Until(() => guestFailed.Count > Lan.MAX_TRIES, 3.0), Is.True);
            Assert.That(guestFailed[(int)Lan.MAX_TRIES], Is.EqualTo("locked"), "not even the new code is checked (Unity only: main says \"busy\")");
            Assert.That(host.Tries, Is.EqualTo(0), "nor counted");
            Assert.That(Until(() => host.LockLeftS() == 0, Lan.LOCK_MS / 1000.0), Is.True);
            Assert.That(guest.Join(host.Cloud.MyId, host.Code), Is.True);
            Accept();
            Assert.That(Until(() => host.Cloud.InSession && guest.Cloud.InSession, 5.0), Is.True, "once the lock is over the new code pairs");
        }

        // ---------------------------------------------------------------- the game port, the lock, the key

        [Test]
        public void TheGamePortIsTheFirstFreeOfSix()
        {
            TwoPhones();
            var otherApp = (FakeTcpServer)hostNet.NewTcpServer();
            Assert.That(otherApp.Listen((int)Lan.GAME_PORT), Is.EqualTo(0));
            Paired();
            Assert.That(host.ServerPort, Is.EqualTo(Lan.GAME_PORT + 1));
            Assert.That(guest.PeerIp, Is.EqualTo(HostIp));
            Assert.That(host.PeerIp, Is.EqualTo(GuestIp), "get_connected_host()");
        }

        [Test]
        public void NoFreeGamePortIsNoHost()
        {
            TwoPhones();
            for (long p = Lan.GAME_PORT; p < Lan.GAME_PORT + 6; p++)
                Assert.That(((FakeTcpServer)hostNet.NewTcpServer()).Listen((int)p), Is.EqualTo(0));
            Assert.That(host.Host(), Is.False);
            Assert.That(host.Role, Is.EqualTo(""));
            Assert.That(host.Udp, Is.Null, "stop(): the discovery socket closed again");
            Assert.That(net.Udps, Is.Empty);
            Assert.That(hostNet.Locks, Is.EqualTo(1));
            Assert.That(hostNet.Releases, Is.EqualTo(1), "and the multicast lock released");
            Assert.That(codesChanged, Is.EqualTo(0));
        }

        [Test]
        public void TheMulticastLockIsHeldWhileHostOrJoinIsOpen()
        {
            TwoPhones();
            Assert.That(host.Host(), Is.True);
            Assert.That(hostNet.Locks, Is.EqualTo(1));
            Assert.That(hostNet.Releases, Is.EqualTo(0));
            Assert.That(host.Host(), Is.True, "HOST again: a new code");
            Assert.That(hostNet.Locks, Is.EqualTo(2));
            Assert.That(hostNet.Releases, Is.EqualTo(1), "stop() first");
            host.Stop();
            host.Stop();
            Assert.That(hostNet.Releases, Is.EqualTo(2), "released once");
            Assert.That(guest.Seek(), Is.True);
            Assert.That(guestNet.Locks, Is.EqualTo(1));
            guest.Stop();
            Assert.That(guestNet.Releases, Is.EqualTo(1));
            Assert.That(guest.Role, Is.EqualTo(""));
            Assert.That(guest.Hosts.Count, Is.EqualTo(0));
        }

        [Test]
        public void HostWaitsForTheKeyAndThenHosts()
        {
            hostNet = new FakeLanNet(net, HostIp);
            Cloud online = null;
            host = Phone(hostNet, null, "NORTH WOLF", out hostGame, () => online);
            var failed = new List<string>();
            host.PairFailed += failed.Add;
            host.CodeChanged += () => codesChanged++;
            Assert.That(host.Host(), Is.True, "tapped before the key is ready");
            Assert.That(host.GettingReady(), Is.True);
            Assert.That(host.Role, Is.EqualTo(""));
            Assert.That(hostNet.MadeUdp, Is.Empty, "nothing opened yet");
            clock.TicksUs += 16_000;
            host.Process(0.016);
            Assert.That(host.GettingReady(), Is.True);
            online = new Cloud(null, clock, new MemoryFileStore(), hostGame, null, log);
            online.UseKey(LanGolden.Key("key1_private"));
            clock.TicksUs += 16_000;
            host.Process(0.016);
            Assert.That(host.GettingReady(), Is.False);
            Assert.That(host.Role, Is.EqualTo("host"));
            Assert.That(host.Cloud.MyId, Is.EqualTo(online.MyId), "the online mode's key");
            Assert.That(codesChanged, Is.EqualTo(2), "the code shown, and code_changed for the tab");
            Assert.That(failed, Is.Empty);
        }

        [Test]
        public void JoinThatCannotOpenWhenTheKeyCameSaysItsPortDidNotOpen()
        {
            guestNet = new FakeLanNet(net, GuestIp);
            Cloud online = null;
            guest = Phone(guestNet, null, "SOUTH WOLF", out guestGame, () => online);
            guest.PairFailed += guestFailed.Add;
            Assert.That(guest.Seek(), Is.True);
            var thief = (FakeUdp)guestNet.NewUdp();       // (the port, and every other, taken meanwhile)
            Assert.That(thief.Bind((int)Lan.DISCOVERY_PORT), Is.EqualTo(0));
            net.NextPort = (int)Lan.DISCOVERY_PORT;        // (bind(0) gets that one too: refused)
            online = new Cloud(null, clock, new MemoryFileStore(), guestGame, null, log);
            online.UseKey(LanGolden.Key("key2_private"));
            clock.TicksUs += 16_000;
            guest.Process(0.016);
            // (Unity only, the 21 Dec LAN fixes: main says "gone", which the tab shows as THE OTHER PHONE WENT AWAY)
            Assert.That(guestFailed, Is.EqualTo(new[] { "port" }), "seek() failed: pair_failed(\"port\")");
            Assert.That(guest.Role, Is.EqualTo(""));
        }

        [Test]
        public void HostThatCannotOpenWhenTheKeyCameSaysItsPortDidNotOpen()
        {
            // Unity only (the 21 Dec LAN fixes): HOST tapped before the key is ready, every game port taken meanwhile
            hostNet = new FakeLanNet(net, HostIp);
            Cloud online = null;
            host = Phone(hostNet, null, "NORTH WOLF", out hostGame, () => online);
            var failed = new List<string>();
            host.PairFailed += failed.Add;
            Assert.That(host.Host(), Is.True, "tapped before the key is ready");
            for (long p = Lan.GAME_PORT; p < Lan.GAME_PORT + 6; p++)
                Assert.That(((FakeTcpServer)hostNet.NewTcpServer()).Listen((int)p), Is.EqualTo(0));
            online = new Cloud(null, clock, new MemoryFileStore(), hostGame, null, log);
            online.UseKey(LanGolden.Key("key1_private"));
            clock.TicksUs += 16_000;
            host.Process(0.016);
            Assert.That(failed, Is.EqualTo(new[] { "port" }), "host() failed: pair_failed(\"port\") (main: \"gone\")");
            Assert.That(host.Role, Is.EqualTo(""));
            Assert.That(host.GettingReady(), Is.False);
            Assert.That(host.Udp, Is.Null, "stop(): the discovery socket closed again");
        }

        // ---------------------------------------------------------------- the address statics

        [Test]
        public void TheLocalAddressIsTheFirstPrivateOne()
        {
            Assert.That(Lan.LocalAddress(new[] { "127.0.0.1", "0:0:0:0:0:0:0:1", "192.168.43.7", "10.0.0.2" }), Is.EqualTo("192.168.43.7"));
            Assert.That(Lan.LocalAddress(new[] { "127.0.0.1", "10.1.2.3" }), Is.EqualTo("10.1.2.3"));
            Assert.That(Lan.LocalAddress(new[] { "172.15.0.1", "172.16.0.9" }), Is.EqualTo("172.16.0.9"));
            Assert.That(Lan.LocalAddress(new[] { "172.31.255.1" }), Is.EqualTo("172.31.255.1"));
            Assert.That(Lan.LocalAddress(new[] { "172.32.0.1", "100.64.0.1", "8.8.8.8" }), Is.EqualTo(""), "on no local network");
            Assert.That(Lan.LocalAddress(new string[0]), Is.EqualTo(""));
        }

        [Test]
        public void TheBroadcastAddressesAreTheLimitedOneAndEachPrivate24()
        {
            Assert.That(Lan.BroadcastAddresses(new[] { "127.0.0.1", "192.168.1.4", "10.0.5.9", "192.168.1.9", "fe80:0:0:0:0:0:0:1" }, ""),
                Is.EqualTo(new[] { "255.255.255.255", "192.168.1.255", "10.0.5.255" }));
            Assert.That(Lan.BroadcastAddresses(new[] { "172.20.1.2", "172.40.1.2" }, "lan"),
                Is.EqualTo(new[] { "255.255.255.255", "172.20.1.255", "127.0.0.1" }), "Game.autotest: 127.0.0.1 too");
            Assert.That(Lan.BroadcastAddresses(new string[0], ""), Is.EqualTo(new[] { "255.255.255.255" }));
        }

        [Test]
        public void TheAddressTowardsAPeerIsOnItsNetwork()
        {
            string[] mine = { "127.0.0.1", "10.0.0.5", "192.168.43.1" };
            Assert.That(Lan.AddressTowards("192.168.43.20", mine), Is.EqualTo("192.168.43.1"), "the hotspot's");
            Assert.That(Lan.AddressTowards("10.0.0.9", mine), Is.EqualTo("10.0.0.5"));
            Assert.That(Lan.AddressTowards("172.16.0.2", mine), Is.EqualTo("10.0.0.5"), "else the local address");
            Assert.That(Lan.AddressTowards("", mine), Is.EqualTo("10.0.0.5"));
            Assert.That(Lan.AddressTowards("nodots", new[] { "8.8.8.8" }), Is.EqualTo(""));
        }
    }
}
