// The lan lane, STEP 2: UnityTcpPeer and UnityTcpServer (Scripts/Net/Transport) held to Godot's StreamPeerTCP and
// TCPServer as lan.gd uses them (the connection between the two phones of PLAY WITHOUT INTERNET, the host's game port),
// with real sockets on 127.0.0.1 only and ports the system gives (listen(0): never the game's, which a phone or another
// run may hold); a name is looked up by a resolver of the test's own (none leaves the machine), the connect timeout is
// on the test's clock. Then GodotIp (Godot's text of an address, IP.get_local_addresses()'s order) and UnityLanNet.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using NUnit.Framework;
using WolfArena.Net.Protocol;

namespace WolfArena.Net.Tests
{
    public class UnityTcpPeerTests
    {
        readonly List<UnityTcpPeer> peers = new List<UnityTcpPeer>();
        readonly List<UnityTcpServer> servers = new List<UnityTcpServer>();
        readonly List<string> asked = new List<string>();
        long nowMs;

        [SetUp]
        public void Fresh()
        {
            nowMs = 1_000_000;
            asked.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (UnityTcpPeer p in peers)
                p.DisconnectFromHost();
            peers.Clear();
            foreach (UnityTcpServer s in servers)
                s.Stop();
            servers.Clear();
        }

        /// <summary>A connection whose look-ups find "lan.test" only (127.0.0.1), on the test's clock.</summary>
        UnityTcpPeer Peer()
        {
            var p = new UnityTcpPeer(name =>
            {
                asked.Add(name);
                if (name == "lan.test")
                    return new[] { IPAddress.Loopback };
                throw new SocketException((int)SocketError.HostNotFound);
            }, () => nowMs);
            peers.Add(p);
            return p;
        }

        /// <summary>A server listening on 127.0.0.1, on a port the system gives.</summary>
        UnityTcpServer Server()
        {
            var s = new UnityTcpServer(() => nowMs);
            servers.Add(s);
            Assert.That(s.Listen(0, "127.0.0.1"), Is.EqualTo(UnityTcpServer.OK), "listen(0, \"127.0.0.1\")");
            Assert.That(s.GetLocalPort(), Is.GreaterThan(0));
            Assert.That(s.IsListening(), Is.True);
            return s;
        }

        /// <summary>Real time, polling, until `done` (5 s at most).</summary>
        static bool Until(Func<bool> done, int ms = 5000)
        {
            var sw = Stopwatch.StartNew();
            while (!done())
            {
                if (sw.ElapsedMilliseconds > ms)
                    return false;
                Thread.Sleep(1);
            }
            return true;
        }

        static bool Polled(UnityTcpPeer p, TcpStatus want)
        {
            p.Poll();
            return p.GetStatus() == want;
        }

        /// <summary>A connection made: the client Connected (polled), the server's side taken.</summary>
        void Connected(UnityTcpServer server, out UnityTcpPeer client, out UnityTcpPeer taken)
        {
            UnityTcpPeer c = Peer();
            Assert.That(c.ConnectToHost("127.0.0.1", server.GetLocalPort()), Is.EqualTo(UnityTcpPeer.OK));
            Assert.That(c.GetStatus() == TcpStatus.Connecting || c.GetStatus() == TcpStatus.Connected, Is.True,
                "connecting (or done at once)");
            Assert.That(Until(() => Polled(c, TcpStatus.Connected)), Is.True, "connected");
            Assert.That(Until(server.IsConnectionAvailable), Is.True, "the server has the connection");
            var t = server.TakeConnection() as UnityTcpPeer;
            Assert.That(t, Is.Not.Null, "take_connection()");
            peers.Add(t);
            client = c;
            taken = t;
        }

        static byte[] Bytes(int n, int seed)
        {
            var b = new byte[n];
            for (int i = 0; i < n; i++)
                b[i] = (byte)(i * 31 + seed);
            return b;
        }

        /// <summary>Real time until `n` bytes have come on `p` (then reads them).</summary>
        static byte[] Read(UnityTcpPeer p, int n)
        {
            Assert.That(Until(() => p.GetAvailableBytes() >= n), Is.True, n + " bytes came");
            return p.GetData(n);
        }

        // ------------------------------------------------------------------ StreamPeerTCP

        [Test]
        public void ANewConnectionHasNoSocket()
        {
            UnityTcpPeer p = Peer();
            Assert.That(p.GetStatus(), Is.EqualTo(TcpStatus.None));
            Assert.That(p.GetAvailableBytes(), Is.EqualTo(-1), "get_available_bytes without a socket");
            Assert.That(p.GetConnectedHost(), Is.EqualTo(""));
            Assert.That(p.GetConnectedPort(), Is.EqualTo(0));
            Assert.That(p.Poll(), Is.EqualTo(UnityTcpPeer.OK));
            Assert.That(p.PutData(new byte[] { 1 }), Is.EqualTo(UnityTcpPeer.FAILED), "put_data unless Connected");
            Assert.That(p.GetData(4), Is.Empty);
            p.SetNoDelay(true);                          // (no socket: nothing set, no error)
            p.DisconnectFromHost();
            Assert.That(p.GetStatus(), Is.EqualTo(TcpStatus.None));
        }

        [Test]
        public void ConnectChecksInGodotsOrder()
        {
            UnityTcpServer server = Server();
            int port = server.GetLocalPort();
            UnityTcpPeer p = Peer();
            Assert.That(p.ConnectToHost("no.such.host.invalid", port), Is.EqualTo(UnityTcpPeer.ERR_CANT_RESOLVE));
            Assert.That(p.ConnectToHost("127.1", port), Is.EqualTo(UnityTcpPeer.ERR_CANT_RESOLVE), "\"127.1\" is no IP address for Godot: a name");
            Assert.That(asked, Is.EqualTo(new[] { "no.such.host.invalid", "127.1" }), "only names are looked up");
            Assert.That(p.ConnectToHost("127.0.0.1", 0), Is.EqualTo(UnityTcpPeer.ERR_INVALID_PARAMETER));
            Assert.That(p.ConnectToHost("127.0.0.1", 65536), Is.EqualTo(UnityTcpPeer.ERR_INVALID_PARAMETER));
            Assert.That(p.GetStatus(), Is.EqualTo(TcpStatus.None), "nothing started");
            Assert.That(p.ConnectToHost("lan.test", port), Is.EqualTo(UnityTcpPeer.OK), "a name the resolver knows");
            Assert.That(p.ConnectToHost("127.0.0.1", port), Is.EqualTo(UnityTcpPeer.ERR_ALREADY_IN_USE), "unless the status is None");
            Assert.That(Until(() => Polled(p, TcpStatus.Connected)), Is.True);
            Assert.That(p.GetConnectedHost(), Is.EqualTo("127.0.0.1"));
            Assert.That(p.GetConnectedPort(), Is.EqualTo(port));
        }

        [Test]
        public void BytesGoBothWaysInOrder()
        {
            Connected(Server(), out UnityTcpPeer client, out UnityTcpPeer taken);
            client.SetNoDelay(true);
            Assert.That(taken.GetStatus(), Is.EqualTo(TcpStatus.Connected), "take_connection gives a Connected peer");
            Assert.That(taken.GetConnectedHost(), Is.EqualTo("127.0.0.1"), "the other end's address as Godot writes it");
            Assert.That(taken.GetConnectedPort(), Is.GreaterThan(0));
            Assert.That(taken.GetAvailableBytes(), Is.EqualTo(0));
            byte[] up = Bytes(1000, 7);
            Assert.That(client.PutData(up), Is.EqualTo(UnityTcpPeer.OK));
            Assert.That(client.PutData(Bytes(3, 9)), Is.EqualTo(UnityTcpPeer.OK));
            Assert.That(Read(taken, 1000), Is.EqualTo(up));
            Assert.That(Read(taken, 3), Is.EqualTo(Bytes(3, 9)), "in order");
            byte[] down = Bytes(65536, 3);
            Assert.That(taken.PutData(down), Is.EqualTo(UnityTcpPeer.OK), "every byte (64 KiB)");
            Assert.That(Read(client, 65536), Is.EqualTo(down));
            Assert.That(client.GetAvailableBytes(), Is.EqualTo(0));
            Assert.That(client.Poll(), Is.EqualTo(UnityTcpPeer.OK));
            Assert.That(client.GetStatus(), Is.EqualTo(TcpStatus.Connected), "nothing to read is no FIN while the other end is there");
        }

        [Test]
        public void TheOtherEndClosingIsNone()
        {
            Connected(Server(), out UnityTcpPeer client, out UnityTcpPeer taken);
            Assert.That(taken.PutData(Bytes(10, 1)), Is.EqualTo(UnityTcpPeer.OK));
            Assert.That(Read(client, 10), Is.EqualTo(Bytes(10, 1)));
            taken.DisconnectFromHost();
            Assert.That(taken.GetStatus(), Is.EqualTo(TcpStatus.None));
            Assert.That(taken.GetConnectedHost(), Is.EqualTo(""), "no peer after disconnect_from_host");
            Assert.That(taken.GetAvailableBytes(), Is.EqualTo(-1));
            Assert.That(Until(() => Polled(client, TcpStatus.None)), Is.True, "the FIN: poll() disconnects");
            Assert.That(client.GetAvailableBytes(), Is.EqualTo(-1));
            Assert.That(client.GetConnectedHost(), Is.EqualTo(""));
            Assert.That(client.PutData(Bytes(1, 0)), Is.EqualTo(UnityTcpPeer.FAILED));
        }

        [Test]
        public void ClosingWithBytesNotReadResetsTheOtherEndToAnError()
        {
            // (why lan.gd reads a refused connection's bytes before it closes it: a reset loses the answer sent)
            Connected(Server(), out UnityTcpPeer client, out UnityTcpPeer taken);
            Assert.That(client.PutData(Bytes(10, 2)), Is.EqualTo(UnityTcpPeer.OK));
            Assert.That(Until(() => taken.GetAvailableBytes() == 10), Is.True);
            taken.DisconnectFromHost();                  // (10 bytes not read)
            var seen = new List<int>();
            Assert.That(Until(() =>
            {
                seen.Add(client.Poll());
                return client.GetStatus() != TcpStatus.Connected;
            }), Is.True, "the reset seen");
            Assert.That(client.GetStatus(), Is.EqualTo(TcpStatus.Error), "an error of the socket is an Error");
            Assert.That(seen[seen.Count - 1], Is.EqualTo(UnityTcpPeer.FAILED), "poll() answers FAILED");
            Assert.That(client.GetAvailableBytes(), Is.EqualTo(-1));
        }

        [Test]
        public void AConnectionRefusedIsAnErrorAndNeverConnected()
        {
            UnityTcpServer closed = Server();
            int port = closed.GetLocalPort();
            closed.Stop();                               // (nobody listens there now)
            UnityTcpPeer p = Peer();
            int err = p.ConnectToHost("127.0.0.1", port);
            if (err == UnityTcpPeer.FAILED)
            {
                // The system refused at once (Godot: "Connection to remote host failed!"): closed again.
                Assert.That(p.GetStatus(), Is.EqualTo(TcpStatus.None));
                Assert.That(p.GetAvailableBytes(), Is.EqualTo(-1));
                return;
            }
            Assert.That(err, Is.EqualTo(UnityTcpPeer.OK));
            var seen = new List<int>();
            Assert.That(Until(() =>
            {
                seen.Add(p.Poll());
                return p.GetStatus() == TcpStatus.Error;
            }), Is.True, "refused: an Error");
            Assert.That(seen[seen.Count - 1], Is.EqualTo(UnityTcpPeer.ERR_CONNECTION_ERROR), "poll() answers ERR_CONNECTION_ERROR");
            Assert.That(seen.FindAll(e => e != UnityTcpPeer.OK).Count, Is.EqualTo(1), "OK while trying");
            Assert.That(p.GetAvailableBytes(), Is.EqualTo(-1), "no socket after an error");
            Assert.That(p.GetConnectedHost(), Is.EqualTo(""));
            Assert.That(p.Poll(), Is.EqualTo(UnityTcpPeer.OK), "an Error stays an Error");
            Assert.That(p.GetStatus(), Is.EqualTo(TcpStatus.Error));
            Assert.That(p.ConnectToHost("127.0.0.1", port), Is.EqualTo(UnityTcpPeer.ERR_ALREADY_IN_USE), "not None");
        }

        [Test]
        public void AConnectDoneIsConnectedEvenPastTheTimeout()
        {
            // poll() asks whether the connect went through before it looks at connect_timeout_seconds (Godot asks
            // connect() again first): a connection made is never timed out.
            UnityTcpServer server = Server();
            UnityTcpPeer p = Peer();
            Assert.That(p.ConnectToHost("127.0.0.1", server.GetLocalPort()), Is.EqualTo(UnityTcpPeer.OK));
            Assert.That(Until(server.IsConnectionAvailable), Is.True);
            nowMs += UnityTcpPeer.CONNECT_TIMEOUT_MS + 1;
            Assert.That(Until(() => Polled(p, TcpStatus.Connected)), Is.True);
        }

        // ------------------------------------------------------------------ TCPServer

        [Test]
        public void ListenChecksAsGodot()
        {
            UnityTcpServer s = Server();
            int port = s.GetLocalPort();
            Assert.That(s.Listen(0, "127.0.0.1"), Is.EqualTo(UnityTcpServer.ERR_ALREADY_IN_USE), "while listening");
            var other = new UnityTcpServer();
            servers.Add(other);
            Assert.That(other.Listen(port, "127.0.0.1"), Is.EqualTo(UnityTcpServer.ERR_ALREADY_IN_USE), "the port another holds");
            Assert.That(other.IsListening(), Is.False, "nothing left open");
            Assert.That(other.Listen(0, "127.1"), Is.EqualTo(UnityTcpServer.ERR_INVALID_PARAMETER), "not a whole IP address");
            Assert.That(other.Listen(0, "lan.test"), Is.EqualTo(UnityTcpServer.ERR_INVALID_PARAMETER), "no name is looked up");
            Assert.That(other.Listen(0, ""), Is.EqualTo(UnityTcpServer.ERR_INVALID_PARAMETER));
            Assert.That(other.IsConnectionAvailable(), Is.False);
            Assert.That(other.TakeConnection(), Is.Null);
            s.Stop();
            Assert.That(s.IsListening(), Is.False);
            Assert.That(s.GetLocalPort(), Is.EqualTo(0));
            Assert.That(s.IsConnectionAvailable(), Is.False);
            Assert.That(s.TakeConnection(), Is.Null);
            Assert.That(other.Listen(port, "127.0.0.1"), Is.EqualTo(UnityTcpServer.OK), "the port free again once stopped");
            Assert.That(other.GetLocalPort(), Is.EqualTo(port));
        }

        [Test]
        public void TakeConnectionGivesEachConnectionOnceAndNullWithoutOne()
        {
            UnityTcpServer server = Server();
            Assert.That(server.IsConnectionAvailable(), Is.False);
            Assert.That(server.TakeConnection(), Is.Null);
            Connected(server, out UnityTcpPeer client, out UnityTcpPeer taken);
            Assert.That(server.IsConnectionAvailable(), Is.False, "taken");
            Assert.That(server.TakeConnection(), Is.Null);
            server.Stop();
            Assert.That(taken.PutData(Bytes(5, 5)), Is.EqualTo(UnityTcpPeer.OK), "stop() leaves the connections taken open");
            Assert.That(Read(client, 5), Is.EqualTo(Bytes(5, 5)));
        }

        // ------------------------------------------------------------------ GodotIp, UnityLanNet

        [Test]
        public void AddressesAreWrittenAsGodotWritesThem()
        {
            Assert.That(GodotIp.Text(IPAddress.Parse("127.0.0.1")), Is.EqualTo("127.0.0.1"));
            Assert.That(GodotIp.Text(IPAddress.Parse("192.168.1.20")), Is.EqualTo("192.168.1.20"));
            Assert.That(GodotIp.Text(IPAddress.Parse("::ffff:192.168.1.20")), Is.EqualTo("192.168.1.20"), "IPv4-mapped: IPv4");
            Assert.That(GodotIp.Text(IPAddress.Parse("fe80::1")), Is.EqualTo("fe80:0:0:0:0:0:0:1"));
            Assert.That(GodotIp.Text(IPAddress.Parse("fe80::1%2")), Is.EqualTo("fe80:0:0:0:0:0:0:1"), "no scope");
            Assert.That(GodotIp.Text(IPAddress.Parse("::1")), Is.EqualTo("0:0:0:0:0:0:0:1"));
            Assert.That(GodotIp.Text(IPAddress.Parse("2001:DB8::ABCD:12")), Is.EqualTo("2001:db8:0:0:0:0:abcd:12"));
            Assert.That(GodotIp.Text(null), Is.EqualTo(""));
        }

        [Test]
        public void LocalAddressesListTheLastInterfaceFirst()
        {
            // IP.get_local_addresses(): each interface in front of the ones before it, its own addresses in order.
            var interfaces = new List<IReadOnlyList<IPAddress>>
            {
                new List<IPAddress> { IPAddress.Parse("127.0.0.1"), IPAddress.Parse("::1") },
                new List<IPAddress> { IPAddress.Parse("192.168.1.20"), IPAddress.Parse("fe80::5") },
                new List<IPAddress>(),
                new List<IPAddress> { IPAddress.Parse("10.0.0.7") },
            };
            Assert.That(GodotIp.Listed(interfaces), Is.EqualTo(new[]
            {
                "10.0.0.7", "192.168.1.20", "fe80:0:0:0:0:0:0:5", "127.0.0.1", "0:0:0:0:0:0:0:1",
            }));
            Assert.That(Lan.LocalAddress(GodotIp.Listed(interfaces)), Is.EqualTo("10.0.0.7"), "local_address: the first private one");
        }

        [Test]
        public void ThisMachinesAddressesHaveItsLoopback()
        {
            string[] mine = GodotIp.LocalAddresses();
            Assert.That(mine, Does.Contain("127.0.0.1"), "IP.get_local_addresses() lists the loopback too");
            foreach (string a in mine)
                Assert.That(UnityUdpPeer.TryParseIp(a, out _), Is.True, a + " is an address as Godot writes one");
        }

        [Test]
        public void TheLansSocketsAreTheGames()
        {
            var net = new UnityLanNet();
            Assert.That(net.NewUdp(), Is.TypeOf<UnityUdpPeer>());
            Assert.That(net.NewTcp(), Is.TypeOf<UnityTcpPeer>());
            Assert.That(net.NewTcpServer(), Is.TypeOf<UnityTcpServer>());
            Assert.That(net.AcquireMulticastLock(), Is.Null, "no lock off Android");
            var held = new HeldLock();
            Assert.That(new UnityLanNet(() => held).AcquireMulticastLock(), Is.SameAs(held));
            Assert.That(new UnityLanNet(() => throw new InvalidOperationException("no Wi-Fi")).AcquireMulticastLock(), Is.Null,
                "a lock the phone cannot give: none");
        }

        sealed class HeldLock : IMulticastLock
        {
            public void Release() { }
        }
    }
}
