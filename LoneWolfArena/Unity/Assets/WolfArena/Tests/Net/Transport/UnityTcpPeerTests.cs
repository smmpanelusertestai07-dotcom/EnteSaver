// The lan lane, STEP 2: UnityTcpPeer and UnityTcpServer (Scripts/Net/Transport) held to Godot's StreamPeerTCP and
// TCPServer as lan.gd uses them (the connection between the two phones of PLAY WITHOUT INTERNET, the host's game port),
// with real sockets on 127.0.0.1 only and ports the system gives (listen(0): never the game's, which a phone or another
// run may hold); a name is looked up by a resolver of the test's own (none leaves the machine), the connect timeout is
// on the test's clock. Then GodotIp (Godot's text of an address, IP.get_local_addresses()'s order) and UnityLanNet.
// The 21 Dec LAN fixes: bytes go out with put_partial_data (what the system takes now, never a wait), as main's lan.gd
// sends them; a peer that never reads fills the buffers and the write still comes back at once.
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

        /// <summary>put_partial_data of every byte of a small message: a connection with room takes it in one call.</summary>
        static void PutOnce(UnityTcpPeer p, byte[] data)
        {
            Assert.That(p.PutPartialData(data, 0, out int sent), Is.EqualTo(UnityTcpPeer.OK));
            Assert.That(sent, Is.EqualTo(data.Length), "taken at once");
        }

        /// <summary>Every byte of `data` on `p` with put_partial_data, as the Lan's queue sends them (what the system takes,
        /// the rest from its offset again), `reader` reading meanwhile into `got` (5 s at most).</summary>
        static void PutAll(UnityTcpPeer p, byte[] data, UnityTcpPeer reader, List<byte> got)
        {
            int off = 0;
            var sw = Stopwatch.StartNew();
            while (off < data.Length)
            {
                Assert.That(sw.ElapsedMilliseconds, Is.LessThan(5000), "every byte went (" + off + " of " + data.Length + ")");
                Assert.That(p.PutPartialData(data, off, out int sent), Is.EqualTo(UnityTcpPeer.OK));
                Assert.That(sent, Is.InRange(0, data.Length - off));
                off += sent;
                if (reader.GetAvailableBytes() > 0)
                    got.AddRange(reader.GetData(reader.GetAvailableBytes()));
                if (off < data.Length)
                    Thread.Sleep(1);
            }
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
            Assert.That(p.PutPartialData(new byte[] { 1 }, 0, out int none), Is.EqualTo(UnityTcpPeer.FAILED), "put_partial_data unless Connected");
            Assert.That(none, Is.EqualTo(0), "none sent");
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
            PutOnce(client, up);
            PutOnce(client, Bytes(3, 9));
            Assert.That(Read(taken, 1000), Is.EqualTo(up));
            Assert.That(Read(taken, 3), Is.EqualTo(Bytes(3, 9)), "in order");
            Assert.That(client.PutPartialData(Bytes(10, 4), 6, out int tail), Is.EqualTo(UnityTcpPeer.OK), "from an offset");
            Assert.That(tail, Is.EqualTo(4));
            byte[] rest = Read(taken, 4);
            Assert.That(rest, Is.EqualTo(new[] { Bytes(10, 4)[6], Bytes(10, 4)[7], Bytes(10, 4)[8], Bytes(10, 4)[9] }), "the bytes after it");
            Assert.That(client.PutPartialData(Array.Empty<byte>(), 0, out int empty), Is.EqualTo(UnityTcpPeer.OK), "no bytes: OK");
            Assert.That(empty, Is.EqualTo(0));
            Assert.That(client.PutPartialData(up, -1, out int bad), Is.EqualTo(UnityTcpPeer.ERR_INVALID_PARAMETER));
            Assert.That(bad, Is.EqualTo(0));
            Assert.That(client.GetStatus(), Is.EqualTo(TcpStatus.Connected));
            byte[] down = Bytes(65536, 3);
            var got = new List<byte>();
            PutAll(taken, down, client, got);
            if (got.Count < down.Length)
                got.AddRange(Read(client, down.Length - got.Count));
            Assert.That(got.ToArray(), Is.EqualTo(down), "every byte (64 KiB), in order");
            Assert.That(client.GetAvailableBytes(), Is.EqualTo(0));
            Assert.That(client.Poll(), Is.EqualTo(UnityTcpPeer.OK));
            Assert.That(client.GetStatus(), Is.EqualTo(TcpStatus.Connected), "nothing to read is no FIN while the other end is there");
        }

        [Test]
        public void TheOtherEndClosingIsNone()
        {
            Connected(Server(), out UnityTcpPeer client, out UnityTcpPeer taken);
            PutOnce(taken, Bytes(10, 1));
            Assert.That(Read(client, 10), Is.EqualTo(Bytes(10, 1)));
            taken.DisconnectFromHost();
            Assert.That(taken.GetStatus(), Is.EqualTo(TcpStatus.None));
            Assert.That(taken.GetConnectedHost(), Is.EqualTo(""), "no peer after disconnect_from_host");
            Assert.That(taken.GetAvailableBytes(), Is.EqualTo(-1));
            Assert.That(Until(() => Polled(client, TcpStatus.None)), Is.True, "the FIN: poll() disconnects");
            Assert.That(client.GetAvailableBytes(), Is.EqualTo(-1));
            Assert.That(client.GetConnectedHost(), Is.EqualTo(""));
            Assert.That(client.PutPartialData(Bytes(1, 0), 0, out int sent), Is.EqualTo(UnityTcpPeer.FAILED));
            Assert.That(sent, Is.EqualTo(0));
        }

        [Test]
        public void PutPartialDataNeverWaitsOnAPeerThatStopsReading()
        {
            // The 21 Dec LAN fixes (main's lan.gd sends with put_partial_data and keeps the rest in its queue): a peer that
            // takes the connection and never reads fills the system's buffers; a write then sends what fits, or nothing,
            // and comes back at once, OK, the connection Connected (the Lan's MAX_QUEUE decides when it has had enough).
            // A blocking write never came back once about 4 MB were in.
            Connected(Server(), out UnityTcpPeer client, out UnityTcpPeer taken);   // (taken reads nothing yet)
            var chunk = new byte[4000];
            long pos = 0;
            int full = 0;
            long slowest = 0;
            var sw = Stopwatch.StartNew();
            using (var guard = new TestWatchdog(10000, () => taken.DisconnectFromHost()))
            {
                while (full < 50 && sw.ElapsedMilliseconds < 20000 && !guard.Fired)
                {
                    for (int i = 0; i < chunk.Length; i++)
                        chunk[i] = (byte)((pos + i) * 31 + 7);
                    var one = Stopwatch.StartNew();
                    int err = client.PutPartialData(chunk, 0, out int sent);
                    slowest = Math.Max(slowest, one.ElapsedMilliseconds);
                    Assert.That(guard.Fired, Is.False, "a write waited 10 s for the other end, which never reads (closed)");
                    Assert.That(err, Is.EqualTo(UnityTcpPeer.OK), "OK, even with the buffers full (after " + pos + " bytes)");
                    Assert.That(sent, Is.InRange(0, chunk.Length));
                    pos += sent;
                    if (sent < chunk.Length)
                        full++;                          // (the system took fewer: full for now)
                }
            }
            Assert.That(full, Is.EqualTo(50), "the buffers filled up (" + pos + " bytes in " + sw.ElapsedMilliseconds + " ms)");
            Assert.That(slowest, Is.LessThan(1000), "no write waited for the other end");
            Assert.That(client.GetStatus(), Is.EqualTo(TcpStatus.Connected), "still Connected");
            Assert.That(client.Poll(), Is.EqualTo(UnityTcpPeer.OK));
            // Every byte the writes said they sent is there, in order, once the other end reads.
            long read = 0;
            var reading = Stopwatch.StartNew();
            while (read < pos && reading.ElapsedMilliseconds < 20000)
            {
                int avail = taken.GetAvailableBytes();
                if (avail <= 0)
                {
                    Thread.Sleep(1);
                    continue;
                }
                byte[] b = taken.GetData(avail);
                for (int i = 0; i < b.Length; i++)
                {
                    if (b[i] != (byte)((read + i) * 31 + 7))
                        Assert.Fail("byte " + (read + i) + " is not the one sent");
                }
                read += b.Length;
            }
            Assert.That(read, Is.EqualTo(pos), "every byte sent came");
        }

        [Test]
        public void ClosingWithBytesNotReadResetsTheOtherEndToAnError()
        {
            // (why lan.gd reads a refused connection's bytes before it closes it: a reset loses the answer sent)
            Connected(Server(), out UnityTcpPeer client, out UnityTcpPeer taken);
            PutOnce(client, Bytes(10, 2));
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
            PutOnce(taken, Bytes(5, 5));                 // (stop() leaves the connections taken open)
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

    /// <summary>A guard for a test whose write could wait for ever on a peer that never reads (the test reads it on the
    /// same thread): unless the test disposes it within `ms`, `unstick` runs on the guard's thread (it closes the end
    /// that does not read, which ends a write that waits) and Fired is true, so the test fails there instead of holding
    /// the whole run. (Unity's runtime's Socket.Send(byte[], ...) did wait so, a spin: UnityTcpPeer.PutPartialData.)</summary>
    internal sealed class TestWatchdog : IDisposable
    {
        readonly ManualResetEvent over = new ManualResetEvent(false);
        readonly Thread thread;
        volatile bool fired;

        internal TestWatchdog(int ms, Action unstick)
        {
            thread = new Thread(() =>
            {
                if (over.WaitOne(ms))
                    return;
                fired = true;
                unstick();
            }) { IsBackground = true };
            thread.Start();
        }

        internal bool Fired => fired;

        public void Dispose()
        {
            over.Set();
            thread.Join();
            over.Dispose();
        }
    }
}
