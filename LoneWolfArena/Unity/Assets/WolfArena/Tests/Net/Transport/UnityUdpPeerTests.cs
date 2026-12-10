// Relay lane, STEP 2e: UnityUdpPeer (Scripts/Net/Transport) held to Godot 4.7.2's own PacketPeerUDP:
// Goldens/Relay/transport.txt (make_transport.gd, its udp.* cases), call by call, with real sockets on 127.0.0.1 only.
// A name is looked up by a resolver of the test's own (Godot's case looked "no.such.host.invalid" up through the
// system's: here no look-up leaves the machine).
using System;
using System.Collections.Generic;
using System.Net;
using System.Threading;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Net.Tests
{
    public class UnityUdpPeerTests
    {
        readonly List<UnityUdpPeer> made = new List<UnityUdpPeer>();

        [TearDown]
        public void TearDown()
        {
            foreach (UnityUdpPeer u in made)
                u.Close();
            made.Clear();
        }

        /// <summary>A peer whose look-ups find nothing but what `names` holds (none: every name is unknown).</summary>
        UnityUdpPeer Peer(Dictionary<string, IPAddress> names = null, List<string> asked = null)
        {
            var u = new UnityUdpPeer(name =>
            {
                asked?.Add(name);
                return names != null && names.TryGetValue(name, out IPAddress ip) ? new[] { ip } : new IPAddress[0];
            });
            made.Add(u);
            return u;
        }

        /// <summary>Asks until `count` packets wait (2 s at most; Godot's case waited 100 ms once).</summary>
        static int WaitFor(UnityUdpPeer u, int count)
        {
            DateTime end = DateTime.UtcNow.AddSeconds(2);
            int n;
            while ((n = u.GetAvailablePacketCount()) < count && DateTime.UtcNow < end)
                Thread.Sleep(5);
            return n;
        }

        static string Bytes(byte[] p) => string.Join(",", Array.ConvertAll(p, b => b.ToString(System.Globalization.CultureInfo.InvariantCulture)));

        [Test]
        public void AnUnboundPeerAnswersAsGodots()
        {
            UnityUdpPeer u = Peer();
            Assert.That(u.IsBound(), Is.EqualTo(NetGolden.TransportBool("udp.unbound.is_bound")));
            Assert.That(u.GetLocalPort(), Is.EqualTo(NetGolden.TransportInt("udp.unbound.local_port")));
            Assert.That(u.PutPacket(new byte[] { 1 }), Is.EqualTo(NetGolden.TransportInt("udp.unbound.put_packet")), "no destination");
            Assert.That(u.GetAvailablePacketCount(), Is.EqualTo(NetGolden.TransportInt("udp.unbound.count")));
            Assert.That(u.GetPacket().Length, Is.EqualTo(NetGolden.TransportInt("udp.unbound.get_packet.size")));
            Assert.That(u.GetPacketIp(), Is.EqualTo(NetGolden.Transport("udp.unbound.packet_ip")));
            Assert.That(u.GetPacketPort(), Is.EqualTo(NetGolden.TransportInt("udp.unbound.packet_port")));
            Assert.That(u.LeaveMulticastGroup("224.0.0.1", "lo"), Is.EqualTo(NetGolden.TransportInt("udp.unbound.leave")));
        }

        [Test]
        public void BindChecksItsArgumentsAndAPortInUseAsGodots()
        {
            UnityUdpPeer u = Peer();
            Assert.That(u.Bind(0, "nonsense"), Is.EqualTo(NetGolden.TransportInt("udp.bind.bad_address")));
            Assert.That(u.Bind(0, "127.1"), Is.EqualTo(NetGolden.TransportInt("udp.bind.short_address")), "four parts or none");
            Assert.That(u.Bind(70000), Is.EqualTo(NetGolden.TransportInt("udp.bind.bad_port")));
            Assert.That(u.Bind(-1), Is.EqualTo(NetGolden.TransportInt("udp.bind.negative_port")));
            Assert.That(u.IsBound(), Is.False, "nothing was opened by a refused bind");
            Assert.That(u.Bind(0, "127.0.0.1"), Is.EqualTo(NetGolden.TransportInt("udp.bind")));
            Assert.That(u.IsBound(), Is.EqualTo(NetGolden.TransportBool("udp.bound.is_bound")));
            Assert.That(u.GetLocalPort() > 0, Is.EqualTo(NetGolden.TransportBool("udp.bound.local_port_set")));
            Assert.That(u.Bind(0), Is.EqualTo(NetGolden.TransportInt("udp.bind.again")));
            UnityUdpPeer taken = Peer();
            Assert.That(taken.Bind(u.GetLocalPort(), "127.0.0.1"), Is.EqualTo(NetGolden.TransportInt("udp.bind.port_in_use")));
            Assert.That(taken.IsBound(), Is.EqualTo(NetGolden.TransportBool("udp.bind.port_in_use.is_bound")));
        }

        [Test]
        public void APacketToItselfComesBackWithItsSender()
        {
            var asked = new List<string>();
            UnityUdpPeer u = Peer(asked: asked);
            Assert.That(u.Bind(0, "127.0.0.1"), Is.EqualTo(0));
            Assert.That(u.SetDestAddress("no.such.host.invalid", 1), Is.EqualTo(NetGolden.TransportInt("udp.dest.bad_host")));
            Assert.That(asked, Is.EqualTo(new[] { "no.such.host.invalid" }), "a name is looked up");
            Assert.That(u.SetDestAddress("127.0.0.1", u.GetLocalPort()), Is.EqualTo(NetGolden.TransportInt("udp.dest.self")));
            Assert.That(asked.Count, Is.EqualTo(1), "an address is not looked up");
            Assert.That(u.PutPacket(new byte[] { 7, 8, 9 }), Is.EqualTo(NetGolden.TransportInt("udp.self.put")));
            Assert.That(u.PutPacket(new byte[0]), Is.EqualTo(NetGolden.TransportInt("udp.self.put_empty")), "an empty packet: nothing sent");
            Assert.That(WaitFor(u, 1), Is.EqualTo(NetGolden.TransportInt("udp.self.count")));
            Thread.Sleep(50);
            Assert.That(u.GetAvailablePacketCount(), Is.EqualTo(NetGolden.TransportInt("udp.self.count")), "the empty one never came");
            Assert.That(Bytes(u.GetPacket()), Is.EqualTo(NetGolden.Transport("udp.self.packet")));
            Assert.That(u.GetPacketIp(), Is.EqualTo(NetGolden.Transport("udp.self.packet_ip")));
            Assert.That(u.GetPacketPort() == u.GetLocalPort(), Is.EqualTo(NetGolden.TransportBool("udp.self.packet_port_is_local")));
            Assert.That(u.GetPacket().Length, Is.EqualTo(NetGolden.TransportInt("udp.self.empty_packet.size")));
            Assert.That(u.GetAvailablePacketCount(), Is.EqualTo(NetGolden.TransportInt("udp.self.count_after")));
            Assert.That(u.GetPacket().Length, Is.EqualTo(NetGolden.TransportInt("udp.self.none.size")));
            Assert.That(u.JoinMulticastGroup("not.an.ip", "lo"), Is.EqualTo(NetGolden.TransportInt("udp.multicast.bad_address")));
            u.Close();
            Assert.That(u.IsBound(), Is.EqualTo(NetGolden.TransportBool("udp.closed.is_bound")));
            Assert.That(u.GetAvailablePacketCount(), Is.EqualTo(NetGolden.TransportInt("udp.closed.count")));
            Assert.That(u.GetLocalPort(), Is.EqualTo(NetGolden.TransportInt("udp.closed.local_port")));
            Assert.That(u.GetPacketIp(), Is.EqualTo(NetGolden.Transport("udp.closed.packet_ip")), "the last sender stays");
            Assert.That(u.PutPacket(new byte[] { 1 }), Is.EqualTo(NetGolden.TransportInt("udp.closed.put_packet")), "the destination stays");
            Assert.That(u.IsBound(), Is.EqualTo(NetGolden.TransportBool("udp.closed.reopened.is_bound")), "a new socket for it");
        }

        [Test]
        public void APutWithoutABindOpensASocketOfItsOwn()
        {
            UnityUdpPeer sink = Peer();
            Assert.That(sink.Bind(0, "127.0.0.1"), Is.EqualTo(0));
            UnityUdpPeer u = Peer(new Dictionary<string, IPAddress> { ["sink.test"] = IPAddress.Loopback });
            Assert.That(u.SetDestAddress("sink.test", sink.GetLocalPort()), Is.EqualTo(NetGolden.TransportInt("udp.autobind.dest")));
            Assert.That(u.PutPacket(new byte[] { 1 }), Is.EqualTo(NetGolden.TransportInt("udp.autobind.put")));
            Assert.That(u.IsBound(), Is.EqualTo(NetGolden.TransportBool("udp.autobind.is_bound")));
            Assert.That(u.GetLocalPort() > 0, Is.EqualTo(NetGolden.TransportBool("udp.autobind.local_port_set")));
            Assert.That(WaitFor(sink, 1), Is.EqualTo(1), "the packet came");
            Assert.That(Bytes(sink.GetPacket()), Is.EqualTo("1"));
            Assert.That(sink.GetPacketIp(), Is.EqualTo("127.0.0.1"));
            Assert.That(sink.GetPacketPort(), Is.EqualTo(u.GetLocalPort()), "from the port the system gave it");
        }

        /// <summary>recv_buf_size 64: Godot's ring of 128 bytes, its last byte never used, 24 more per packet.</summary>
        [TestCase(40)]
        [TestCase(39)]
        public void PacketsThatDoNotFitTheReceiveBufferAreDropped(int size)
        {
            UnityUdpPeer u = Peer();
            Assert.That(u.Bind(0, "127.0.0.1", 64), Is.EqualTo(NetGolden.TransportInt("udp.small" + size + ".bind")));
            Assert.That(u.SetDestAddress("127.0.0.1", u.GetLocalPort()), Is.EqualTo(0));
            for (int i = 0; i < 3; i++)
                Assert.That(u.PutPacket(new byte[size]), Is.EqualTo(0));
            Thread.Sleep(100);
            Assert.That(u.GetAvailablePacketCount(), Is.EqualTo(NetGolden.TransportInt("udp.small" + size + ".count")));
        }

        [Test]
        public void TheGamesFactoryMakesTheseTransports()
        {
            var f = new NetFactory();
            Assert.That(f.NewWebSocket(), Is.InstanceOf<UnityWebSocketPeer>());
            IUdpPeer u = f.NewUdp();
            Assert.That(u, Is.InstanceOf<UnityUdpPeer>());
            u.Close();
        }
    }
}
