// The lan lane, STEP 2: tests/lan_check.gd on the game's own sockets. Two Lans in one process, as lan_check.gd runs two
// copies of the game on one machine (each listening on a discovery port of its own, both saying hello on both, a game
// port of their own, Game.autotest set), over UnityLanNet's UnityUdpPeer, UnityTcpPeer and UnityTcpServer: HOST shows
// its code, JOIN finds the host by its beacon, a wrong code is refused ("code"), the right one pairs, both phones are in
// the session, the match's traffic goes both ways and the ping is the local round trip; then leaving on one phone is
// "left" on the other. Real sockets on 127.0.0.1 only, on ports the system gives (never the game's, which a phone or
// another run may hold): LoopbackLanNet binds every socket to 127.0.0.1 and sends nothing that would leave the machine
// (the limited broadcast 255.255.255.255 is written down instead). The frames run on the test's clock, 16 ms each, with
// a millisecond of real time between them for the sockets. The same flow in memory: LanPlayTests (Tests/Net.Protocol/
// Lan). The arena, the result and HISTORY are the arena's (duelnet) and the LAN tab's (STEP 3). STEP 4: a voice frame
// each way over the loopback connection (the match room's voice, Cloud.SendVoice). The 21 Dec LAN fixes: the host's
// ACCEPT before the match (its "wait" and "ok" over the real connection) and, on a real socket, a guest that stops
// reading never holds the host (the send queue: the match ends as connection lost, the frame loop never waits).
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
using WolfArena.Net.Protocol;
using WolfArena.Save;

namespace WolfArena.Net.Tests
{
    public class LanLoopbackTests
    {
        /// <summary>Real time a test may take at most (its frames are on the test's clock).</summary>
        const int REAL_MS = 30000;

        FakeClock clock;
        RecordingLog log;
        LoopbackLanNet hostNet, guestNet;
        Lan host, guest;
        int hostPort, guestPort, gamePort;
        Stopwatch real;
        readonly List<bool> hostStarted = new List<bool>();
        readonly List<bool> guestStarted = new List<bool>();
        readonly List<string> hostEnded = new List<string>();
        readonly List<string> guestEnded = new List<string>();
        readonly List<string> guestFailed = new List<string>();

        [SetUp]
        public void Fresh()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
            clock = new FakeClock();
            log = new RecordingLog();
            real = Stopwatch.StartNew();
            hostStarted.Clear();
            guestStarted.Clear();
            hostEnded.Clear();
            guestEnded.Clear();
            guestFailed.Clear();
        }

        [TearDown]
        public void Forget()
        {
            foreach (Lan lan in new[] { host, guest })
            {
                if (lan == null)
                    continue;
                if (lan.Cloud.Room != "")
                    lan.LeaveRoom();
                lan.Stop();
            }
            hostNet?.CloseAll();
            guestNet?.CloseAll();
            host = guest = null;
            hostNet = guestNet = null;
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
        }

        // ------------------------------------------------------------------ the two copies of the game

        /// <summary>lan_check.gd's run: both on 127.0.0.1, each listening on its own port (the system's), both saying
        /// hello on both, a game port of their own (the system's), Game.autotest set.</summary>
        void OneMachine()
        {
            hostPort = FreePort(SocketType.Dgram, ProtocolType.Udp, 0);
            guestPort = FreePort(SocketType.Dgram, ProtocolType.Udp, hostPort);
            gamePort = FreePort(SocketType.Stream, ProtocolType.Tcp, 0);
            hostNet = new LoopbackLanNet();
            guestNet = new LoopbackLanNet();
            host = Phone(hostNet, 1, "NORTH WOLF");
            guest = Phone(guestNet, 2, "SOUTH WOLF");
            foreach (Lan lan in new[] { host, guest })
            {
                lan.DestPorts = new List<long> { hostPort, guestPort };
                lan.GamePort = gamePort;
                lan.Autotest = "lan";
            }
            host.ListenPort = hostPort;
            guest.ListenPort = guestPort;
            host.Cloud.SessionStarted += hostStarted.Add;
            guest.Cloud.SessionStarted += guestStarted.Add;
            host.Cloud.SessionEnded += hostEnded.Add;
            guest.Cloud.SessionEnded += guestEnded.Add;
            guest.PairFailed += guestFailed.Add;
        }

        /// <summary>A copy of the game as Game.lan_service() makes it (Ready()), with its own profile name and golden test
        /// key n (Goldens/Crypto: what the online mode would have made it).</summary>
        Lan Phone(ILanNet net, int key, string name)
        {
            var files = new MemoryFileStore();
            var game = new GameState(files, clock, null, log);
            game.Profile["name"] = name;
            var lan = new Lan(net, clock, files, game, null, log, null);
            lan.Ready();
            lan.Cloud.UseKey(Key(key));
            return lan;
        }

        static CryptoKey Key(int n)
        {
            string path = Path.Combine(NetGolden.Dir, "Crypto", "key" + n.ToString(CultureInfo.InvariantCulture) + "_private.txt");
            string text = Encoding.UTF8.GetString(File.ReadAllBytes(path));
            Assert.That(text.StartsWith(NetGolden.TestKeyLine, StringComparison.Ordinal), Is.True, path + " starts with the TEST KEY line");
            var key = new CryptoKey();
            Assert.That(key.LoadFromString(text.Substring(NetGolden.TestKeyLine.Length)), Is.EqualTo(CryptoKey.OK), path);
            return key;
        }

        /// <summary>A port of 127.0.0.1 nothing holds now (the system's choice), not `other`.</summary>
        static int FreePort(SocketType type, ProtocolType protocol, int other)
        {
            for (int i = 0; i < 20; i++)
            {
                using (var s = new Socket(AddressFamily.InterNetwork, type, protocol))
                {
                    s.Bind(new IPEndPoint(IPAddress.Loopback, 0));
                    int p = ((IPEndPoint)s.LocalEndPoint).Port;
                    if (p != other)
                        return p;
                }
            }
            Assert.Fail("no free port on 127.0.0.1");
            return 0;
        }

        /// <summary>One frame (16 ms) of both copies, in Game's order, then a millisecond for the sockets.</summary>
        void Frame()
        {
            clock.TicksUs += 16_000;
            host.Process(0.016);
            guest.Process(0.016);
            Thread.Sleep(1);
        }

        void Run(double seconds)
        {
            for (int i = 0; i < (int)Math.Ceiling(seconds / 0.016); i++)
                Frame();
        }

        /// <summary>Frames until `done`, `seconds` of the test's clock at most (and REAL_MS of real time).</summary>
        bool Until(Func<bool> done, double seconds)
        {
            for (int i = 0; i < (int)Math.Ceiling(seconds / 0.016) && !done() && real.ElapsedMilliseconds < REAL_MS; i++)
                Frame();
            return done();
        }

        static string Wrong(string code) => GStr.PadZeros(GV.Str((GStr.ToInt(code) + 1) % 10000), (int)Lan.CODE_DIGITS);

        /// <summary>HOST, JOIN, the host found, the right code, the host's ACCEPT: both copies in the session.</summary>
        void Paired()
        {
            Assert.That(host.Host(), Is.True, "HOST");
            Assert.That(guest.Seek(), Is.True, "JOIN");
            Assert.That(Until(() => guest.Hosts.Has(host.Cloud.MyId), 3.0), Is.True, "the host was found");
            Assert.That(guest.Join(host.Cloud.MyId, host.Code), Is.True);
            Accept();
            Assert.That(Until(() => host.Cloud.InSession && guest.Cloud.InSession, 5.0), Is.True, "a session on both");
        }

        /// <summary>The host's player taps ACCEPT once the guest asks (the 21 Dec LAN fixes, main's lan.gd: the host's
        /// "wait" first, over the real connection).</summary>
        void Accept()
        {
            Assert.That(Until(() => host.Asking != null && guest.WaitingAccept, 5.0), Is.True, "the host's player is asked");
            host.AnswerGuest(true);
        }

        // ------------------------------------------------------------------ lan_check.gd

        [Test]
        public void TwoCopiesOnOneMachineFindRefuseAWrongCodeAndPair()
        {
            OneMachine();
            Assert.That(host.Host(), Is.True, "HOST");
            Assert.That(host.Role, Is.EqualTo("host"));
            Assert.That(GStr.Length(host.Code), Is.EqualTo(Lan.CODE_DIGITS), "HOST shows a code");
            Assert.That(host.ServerPort, Is.EqualTo(gamePort), "the game port: GAME_PORT (here the test's), free");
            Assert.That(hostNet.Locks, Is.EqualTo(1), "the Wi-Fi multicast lock is held while HOST is open");
            Assert.That(guest.Seek(), Is.True, "JOIN");
            Assert.That(guest.Role, Is.EqualTo("join"));
            Assert.That(Until(() => guest.Hosts.Count > 0, 3.0), Is.True, "the host was found by its beacon");
            var listed = (GDict)guest.Hosts[host.Cloud.MyId];
            Assert.That(listed["name"], Is.EqualTo("NORTH WOLF"));
            Assert.That(listed["ip"], Is.EqualTo("127.0.0.1"), "the beacon's sender as Godot writes it");
            Assert.That(listed["port"], Is.EqualTo((long)gamePort));
            Assert.That(guest.Hosts.Count, Is.EqualTo(1), "a copy does not list itself");
            Assert.That(hostNet.Dropped, Does.Contain("255.255.255.255:" + hostPort), "the limited broadcast is said (not sent here)");

            Assert.That(guest.Join(host.Cloud.MyId, Wrong(host.Code)), Is.True, "a wrong code is tried");
            Assert.That(Until(() => guestFailed.Count > 0, 3.0), Is.True, "a wrong code was refused");
            Assert.That(guestFailed, Is.EqualTo(new[] { "code" }), "pair_failed(\"code\"): WRONG CODE");
            Assert.That(hostStarted.Count + guestStarted.Count, Is.EqualTo(0), "a wrong code started no match");
            Assert.That(guest.Tcp, Is.Null);
            Assert.That(host.Tries, Is.EqualTo(1));

            Assert.That(guest.Join(host.Cloud.MyId, host.Code), Is.True, "the right code");
            Assert.That(Until(() => host.Asking != null && guest.WaitingAccept, 5.0), Is.True, "the host's player is asked (\"wait\")");
            Assert.That(host.Asking.Who["name"], Is.EqualTo("SOUTH WOLF"));
            Assert.That(hostStarted.Count + guestStarted.Count, Is.EqualTo(0), "no match before ACCEPT");
            host.AnswerGuest(true);
            Assert.That(Until(() => hostStarted.Count > 0 && guestStarted.Count > 0, 5.0), Is.True, "no session");
            Assert.That(hostStarted, Is.EqualTo(new[] { true }), "session_started(is_host)");
            Assert.That(guestStarted, Is.EqualTo(new[] { false }));
            Assert.That(host.Cloud.Opponent.Get("name"), Is.EqualTo("SOUTH WOLF"));
            Assert.That(guest.Cloud.Opponent.Get("name"), Is.EqualTo("NORTH WOLF"));
            Assert.That(host.PairedWith(), Is.EqualTo("SOUTH WOLF"));
            Assert.That(host.Cloud.Status, Is.EqualTo("online"));
            Assert.That(guest.Cloud.Status, Is.EqualTo("online"));
            Assert.That(host.Cloud.Room, Is.EqualTo("lan"));
            Assert.That(host.PeerIp, Is.EqualTo("127.0.0.1"), "the other copy's address (get_connected_host)");
            Run(1.5);
            Assert.That(host.Cloud.InSession && guest.Cloud.InSession, Is.True, "the session holds");
            Assert.That(guestFailed, Is.EqualTo(new[] { "code" }), "nothing failed since");
            Assert.That(hostNet.Refused.Count + guestNet.Refused.Count, Is.EqualTo(0), "no connection would have left the machine");
        }

        [Test]
        public void TheMatchTrafficGoesBothWaysAndThePingIsTheLocalRoundTrip()
        {
            OneMachine();
            Paired();
            var hostStates = new List<float[]>();
            var guestStates = new List<float[]>();
            var hostEvents = new List<string>();
            var guestEvents = new List<string>();
            host.Cloud.StateReceived += hostStates.Add;
            guest.Cloud.StateReceived += guestStates.Add;
            host.Cloud.EventReceived += (k, d) => hostEvents.Add(k + " " + GodotJson.Stringify(d));
            guest.Cloud.EventReceived += (k, d) => guestEvents.Add(k + " " + GodotJson.Stringify(d));
            float[] hostAt = { 1.234f, 0f, -12.25f, 0.5f, 3.14159f, 100f, 1f, 0f, 0f, 0f };
            float[] guestAt = { -4f, 0.5f, 12.75f, -0.25f, 0f, 75f, 2f, 1f, 0f, 0f };
            Assert.That(host.Cloud.SendState(hostAt, clock.TicksMs), Is.True);
            Assert.That(guest.Cloud.SendState(guestAt, clock.TicksMs), Is.True);
            Assert.That(Until(() => hostStates.Count > 0 && guestStates.Count > 0, 1.0), Is.True, "each copy's state on the other");
            List<object> hostCompact = Cloud.CompactState(hostAt);
            List<object> guestCompact = Cloud.CompactState(guestAt);
            for (int i = 0; i < 10; i++)
            {
                Assert.That(guestStates[0][i], Is.EqualTo((float)GV.Float(hostCompact[i])), "host state value " + i);
                Assert.That(hostStates[0][i], Is.EqualTo((float)GV.Float(guestCompact[i])), "guest state value " + i);
            }
            host.Cloud.SendEvent("hit", new List<object> { 25.5, "head" });
            guest.Cloud.SendEvent("ready", new List<object>());
            Assert.That(Until(() => hostEvents.Count > 0 && guestEvents.Count > 0, 1.0), Is.True, "the events came");
            Assert.That(guestEvents, Is.EqualTo(new[] { "hit [25.5,\"head\"]" }));
            Assert.That(hostEvents, Is.EqualTo(new[] { "ready []" }));
            // The room ping, both arenas listening: the local round trip (lan_check.gd: between 0 and 500 ms).
            Run(5.0);
            Assert.That(host.Cloud.MatchPing(), Is.InRange(0L, 500L), "the host's ping");
            Assert.That(guest.Cloud.MatchPing(), Is.InRange(0L, 500L), "the guest's ping");
            Assert.That(host.Cloud.InSession && guest.Cloud.InSession, Is.True);
            Assert.That(hostEnded.Count + guestEnded.Count, Is.EqualTo(0));
        }

        /// <summary>A voice frame as NetVoice sends one: FRAME_SAMPLES of 0.3 * sin(i * 0.35 + phase), encoded.</summary>
        static byte[] VoiceFrame(double phase)
        {
            var samples = new float[NetVoice.FRAME_SAMPLES];
            for (int i = 0; i < samples.Length; i++)
                samples[i] = (float)(0.3 * Math.Sin(i * 0.35 + phase));
            return NetVoice.Encode(samples);
        }

        [Test]
        public void AVoiceFrameGoesEachWayOverTheLoopbackConnection()
        {
            OneMachine();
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
            byte[] hostFrame = VoiceFrame(0.0);
            byte[] guestFrame = VoiceFrame(1.0);
            host.Cloud.SendVoice(hostFrame);
            Assert.That(Until(() => onGuest.Count > 0, 1.0), Is.True, "the host's frame on the guest");
            Assert.That(onGuest[0], Is.EqualTo(hostFrame), "as it was sent");
            Assert.That(from, Is.EqualTo(new[] { "host|False" }), "from the host, no teammate in a 1 vs 1");
            guest.Cloud.SendVoice(guestFrame);
            Assert.That(Until(() => onHost.Count > 0, 1.0), Is.True, "the guest's frame on the host");
            Assert.That(onHost[0], Is.EqualTo(guestFrame));
            Assert.That(host.Cloud.InSession && guest.Cloud.InSession, Is.True);
            Assert.That(hostEnded.Count + guestEnded.Count, Is.EqualTo(0));
        }

        [Test]
        public void LeavingTheMatchIsLeftOnTheOtherCopy()
        {
            OneMachine();
            Paired();
            host.Cloud.EndSession("left");
            Assert.That(hostEnded, Is.EqualTo(new[] { "left" }));
            Assert.That(host.Tcp, Is.Null, "the connection closes (lan.gd _leave_room)");
            Assert.That(host.Cloud.Status, Is.EqualTo("offline"));
            Assert.That(Until(() => guestEnded.Count > 0, 2.0), Is.True, "the guest saw it");
            Assert.That(guestEnded, Is.EqualTo(new[] { "left" }));
            Assert.That(guest.Cloud.Room, Is.EqualTo(""));
            Assert.That(guest.Tcp, Is.Null);
            Assert.That(guest.Cloud.Status, Is.EqualTo("offline"));
            Assert.That(host.Role, Is.EqualTo("host"), "HOST stays open (the tab stops it)");
            Assert.That(Until(() => guest.Hosts.Has(host.Cloud.MyId), 2.0), Is.True, "and it says so again");
            host.Stop();
            guest.Stop();
            Assert.That(hostNet.Locks + guestNet.Locks, Is.EqualTo(0), "the multicast lock released when HOST and JOIN close");
        }

        [Test]
        public void AGuestThatStopsReadingNeverHoldsTheHostAndTheMatchEndsAsConnectionLost()
        {
            // The 21 Dec LAN fixes (main's lan.gd send queue, lan_unit_check.gd S5) on real sockets: the guest's game froze
            // (its frames stop, nothing more is read). Every send of the host's returns at once whatever the connection
            // takes; once the system's buffers are full and MAX_QUEUE more waits, the host's next look at the connection
            // closes it and the match ends as connection lost.
            OneMachine();
            Paired();
            var chunk = new byte[4000];
            long slowestUs = 0, bytes = 0;
            int sends = 0;
            var one = new Stopwatch();
            // (a send that waited for the guest, which reads on this thread, would wait for ever: the guard closes the
            // guest's connection after 10 s, which ends such a wait, and the test fails here)
            using (var guard = new TestWatchdog(10000, () => guestNet.CloseAll()))
            {
                while (host.Tcp != null && real.ElapsedMilliseconds < REAL_MS && bytes < 512L * 1024 * 1024 && !guard.Fired)
                {
                    one.Restart();
                    host.SendFrame(chunk);
                    if (++sends % 16 == 0)
                        host.PollTcp();              // (the host's look at its connection each frame; the guest's stop)
                    one.Stop();
                    slowestUs = Math.Max(slowestUs, one.Elapsed.Ticks / 10);
                    bytes += 4002;
                }
                Assert.That(guard.Fired, Is.False, "a send waited 10 s for the guest, which never reads (its connection closed)");
            }
            Assert.That(host.Tcp, Is.Null, "the host closed the connection (" + bytes + " bytes in " + sends + " sends, "
                + real.ElapsedMilliseconds + " ms)");
            Assert.That(hostEnded, Is.EqualTo(new[] { "connection lost" }));
            Assert.That(host.Cloud.InSession, Is.False);
            Assert.That(host.OutQBytes, Is.EqualTo(0));
            Assert.That(slowestUs, Is.LessThan(1_000_000L), "no send and no look waited for the guest (the slowest " + slowestUs + " us)");
            Assert.That(guestEnded, Is.Empty, "the frozen copy has not looked yet");
            Assert.That(Until(() => guestEnded.Count > 0, 10.0), Is.True, "its next frames read what came and find the connection closed");
        }

        // ------------------------------------------------------------------ the game's sockets, kept to this machine

        /// <summary>UnityLanNet's sockets bound to 127.0.0.1, sending nothing off this machine; the phone's addresses are
        /// 127.0.0.1 only; a counted multicast lock.</summary>
        sealed class LoopbackLanNet : ILanNet
        {
            readonly UnityLanNet game = new UnityLanNet();
            readonly List<UnityUdpPeer> udps = new List<UnityUdpPeer>();
            readonly List<ITcpPeer> tcps = new List<ITcpPeer>();
            readonly List<ITcpServer> servers = new List<ITcpServer>();
            /// <summary>"ip:port" of each datagram not sent (it would have left the machine).</summary>
            internal readonly List<string> Dropped = new List<string>();
            /// <summary>"ip:port" of each connection not made (it would have left the machine).</summary>
            internal readonly List<string> Refused = new List<string>();
            internal int Locks;

            public IUdpPeer NewUdp()
            {
                var u = (UnityUdpPeer)game.NewUdp();
                udps.Add(u);
                return new LoopbackUdp(u, Dropped);
            }

            public ITcpPeer NewTcp()
            {
                ITcpPeer t = new LoopbackTcp(game.NewTcp(), Refused);
                tcps.Add(t);
                return t;
            }

            public ITcpServer NewTcpServer()
            {
                ITcpServer s = new LoopbackServer(game.NewTcpServer(), tcps);
                servers.Add(s);
                return s;
            }

            public string[] LocalAddresses() => new[] { "127.0.0.1" };

            public IMulticastLock AcquireMulticastLock()
            {
                Locks++;
                return new CountedLock(this);
            }

            internal void CloseAll()
            {
                foreach (UnityUdpPeer u in udps)
                    u.Close();
                foreach (ITcpPeer t in tcps)
                    t.DisconnectFromHost();
                foreach (ITcpServer s in servers)
                    s.Stop();
            }

            sealed class CountedLock : IMulticastLock
            {
                LoopbackLanNet net;

                internal CountedLock(LoopbackLanNet net) => this.net = net;

                public void Release()
                {
                    if (net != null)
                        net.Locks--;
                    net = null;
                }
            }
        }

        sealed class LoopbackUdp : IUdpPeer
        {
            readonly UnityUdpPeer u;
            readonly List<string> dropped;
            bool local;
            string dest = "";

            internal LoopbackUdp(UnityUdpPeer u, List<string> dropped)
            {
                this.u = u;
                this.dropped = dropped;
            }

            public int Bind(int port, string bindAddress = "*", int recvBufSize = 65536) => u.Bind(port, "127.0.0.1", recvBufSize);
            public bool IsBound() => u.IsBound();
            public void Close() => u.Close();

            public int SetDestAddress(string host, int port)
            {
                local = host == "127.0.0.1";
                dest = host + ":" + port.ToString(CultureInfo.InvariantCulture);
                return local ? u.SetDestAddress(host, port) : 0;
            }

            public int PutPacket(byte[] data)
            {
                if (local)
                    return u.PutPacket(data);
                dropped.Add(dest);
                return 0;
            }

            public int GetAvailablePacketCount() => u.GetAvailablePacketCount();
            public byte[] GetPacket() => u.GetPacket();
            public string GetPacketIp() => u.GetPacketIp();
            public int GetPacketPort() => u.GetPacketPort();
            public int GetLocalPort() => u.GetLocalPort();
            public void SetBroadcastEnabled(bool on) => u.SetBroadcastEnabled(on);
            public int JoinMulticastGroup(string address, string interfaceName) => 0;
            public int LeaveMulticastGroup(string address, string interfaceName) => 0;
        }

        sealed class LoopbackTcp : ITcpPeer
        {
            readonly ITcpPeer t;
            readonly List<string> refused;

            internal LoopbackTcp(ITcpPeer t, List<string> refused)
            {
                this.t = t;
                this.refused = refused;
            }

            public int ConnectToHost(string host, int port)
            {
                if (host == "127.0.0.1")
                    return t.ConnectToHost(host, port);
                refused.Add(host + ":" + port.ToString(CultureInfo.InvariantCulture));
                return UnityTcpPeer.FAILED;
            }

            public void SetNoDelay(bool on) => t.SetNoDelay(on);
            public int Poll() => t.Poll();
            public TcpStatus GetStatus() => t.GetStatus();
            public int PutPartialData(byte[] data, int offset, out int sent) => t.PutPartialData(data, offset, out sent);
            public int GetAvailableBytes() => t.GetAvailableBytes();
            public byte[] GetData(int bytes) => t.GetData(bytes);
            public void DisconnectFromHost() => t.DisconnectFromHost();
            public string GetConnectedHost() => t.GetConnectedHost();
        }

        sealed class LoopbackServer : ITcpServer
        {
            readonly ITcpServer s;
            readonly List<ITcpPeer> taken;

            internal LoopbackServer(ITcpServer s, List<ITcpPeer> taken)
            {
                this.s = s;
                this.taken = taken;
            }

            public int Listen(int port, string bindAddress = "*") => s.Listen(port, "127.0.0.1");
            public bool IsConnectionAvailable() => s.IsConnectionAvailable();

            public ITcpPeer TakeConnection()
            {
                ITcpPeer c = s.TakeConnection();
                if (c != null)
                    taken.Add(c);
                return c;
            }

            public void Stop() => s.Stop();
        }
    }
}
