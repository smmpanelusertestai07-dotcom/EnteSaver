// The lan lane, STEP 2: Assets/WolfArena/Scripts/Net.Protocol/Lan/Lan.Discovery.cs, ported from scripts/lan.gd on main
// (Tools/ported_from/lan.txt): HOST and JOIN and the discovery socket (host, seek, stop, _open_udp, local_address,
// _private_172, broadcast_addresses, _send_datagram, _poll_udp) and the Wi-Fi multicast lock they hold
// (_multicast_lock). The connection, the room's transport and the frame loop: Lan.Connection.cs.
// THE C# DIFFERENCES:
//   - PacketPeerUDP.new(), TCPServer.new() and IP.get_local_addresses() are the ILanNet's (LanSockets.cs): the game's
//     (Net's UnityLanNet, given by App's LanHooks) or a test's (loopback and ephemeral ports only). local_address and
//     broadcast_addresses are static in Godot and read the IP singleton: here the instance asks its ILanNet, and the
//     static overloads take the addresses (the tests', and LobbyLan's own question before a Lan exists).
//   - Game.autotest (broadcast_addresses' "127.0.0.1", _process's address in the match) is the Lan's Autotest ("" in
//     the game, as game.gd's for a player).
//   - _multicast_lock reaches Android's WifiManager through JNI: the ILanNet's AcquireMulticastLock (App/Platform/
//     MulticastLock.cs: WifiManager.createMulticastLock("lonewolf"), not reference counted, acquired; null where there
//     is none, which is every platform but Android, as OS.get_name() != "Android" returns at once).
//   - [Unity only: Tools/ported_from/gap_lan_page.txt, IN THE BACKGROUND] PauseChanged closes discovery while the app is
//     away and opens it again (Godot leaves the sockets open and the lock held).
// PER FRAME: _poll_udp asks the socket once a frame (no allocation while nothing came); the JOIN list's timeout walks a
// reused list of the listed ids (hostIds: a GDict's foreach makes an enumerator object) with for loops, so a JOIN page
// that lists hosts allocates nothing; beacons and seeks (their JSON, the broadcast addresses) go once a second, as in
// Godot.
using System;
using System.Collections.Generic;
using WolfArena.Core;
using WolfArena.Core.Crypto;

namespace WolfArena.Net.Protocol
{
    public sealed partial class Lan
    {
        /// Game.autotest: an automated run's name ("" in the game). An automated run also says its beacons on 127.0.0.1
        /// (two copies of the game on one machine) and takes 127.0.0.1 for its address in the match.
        public string Autotest = "";

        // (_poll_udp's `for id in hosts` and `gone`) The JOIN list's ids in the order they were listed, and those that
        // timed out this frame: two lists made once and walked by index. The Lan keeps hostIds in step where it changes
        // Hosts (seek, stop, a new host heard, one timed out); a Hosts changed from outside (a test's list made by hand)
        // is read again at the next walk (SyncHostIds).
        readonly List<string> hostIds = new List<string>();
        readonly List<string> goneIds = new List<string>();

        // [Unity only: the 21 Dec LAN fixes] JOIN: when it began looking or last had a game listed (-1 while it does not
        // look): NothingFoundMs.
        long lookSinceMs = -1;

        // ---------------------------------------------------------------- HOST / JOIN (lan.gd 89-162)

        /// (host) HOST: a new pairing code, the game port open, the beacon on.
        public bool Host()
        {
            if (Cloud.InSession || Cloud.Room != "")
                return false;
            Stop();
            Look();
            if (!Identity())
            {
                Want = "host";           // (the key is being made: a first run that never went online)
                return true;
            }
            if (!OpenUdp(true))
                return false;
            if (!OpenServer())
            {
                Stop();
                return false;
            }
            Role = "host";
            ShowNewCode();
            BeaconT = 0.0;
            return true;
        }

        /// (host) The game port: the first of the six from GamePort on that is free (ServerPort; false: none).
        bool OpenServer()
        {
            Server = net.NewTcpServer();
            ServerPort = 0;
            for (long p = GamePort; p < GamePort + 6; p++)
            {
                if (Server.Listen((int)p) == 0)
                {
                    ServerPort = p;
                    return true;
                }
            }
            Server = null;
            return false;
        }

        /// (seek) JOIN: listens for hosts (and asks for them once a second).
        public bool Seek()
        {
            if (Cloud.InSession || Cloud.Room != "")
                return false;
            Stop();
            Look();
            if (!Identity())
            {
                Want = "join";
                return true;
            }
            if (!OpenUdp(false))
                return false;
            Role = "join";
            Hosts.Clear();
            hostIds.Clear();
            SeekN = GStr.HexEncode(GCrypto.GenerateRandomBytes(8));     // (new for each JOIN: nothing ties two searches)
            BeaconT = 0.0;
            lookSinceMs = clock.TicksMs;
            return true;
        }

        /// [Unity only: the 21 Dec LAN fixes] How long JOIN has listed no game (since it began looking, or since its last
        /// game went); 0 while it lists one or does not look. LanTab's status line says what to check after
        /// LanTab.NOTHING_FOUND_MS of it.
        public long NothingFoundMs() => Role == "join" && lookSinceMs >= 0 && Hosts.IsEmpty() ? clock.TicksMs - lookSinceMs : 0;

        /// (stop) Back to neither: discovery and the game port close. A match (or the pairing in progress) is not
        /// touched: end_session / _leave_room end those.
        public void Stop()
        {
            Role = "";
            Want = "";
            Code = "";
            Hosts.Clear();
            hostIds.Clear();
            lookSinceMs = -1;
            asleep = false;
            if (Asking != null)
                EndAsk("busy");                      // (this phone stopped hosting: the 21 Dec LAN fixes, main's stop)
            CloseDiscovery();
        }

        /// (stop) The discovery socket, the game port with the connections not paired yet, and the multicast lock.
        void CloseDiscovery()
        {
            foreach (LanPending c in Pending)
                c.Tcp.DisconnectFromHost();
            Pending.Clear();
            if (Server != null)
            {
                Server.Stop();
                Server = null;
            }
            if (Udp != null)
            {
                Udp.Close();
                Udp = null;
            }
            MulticastLock(false);
        }

        bool asleep;   // the app is in the background with HOST or JOIN open: discovery is closed until it is back

        /// The app goes to the background (paused) or is back (App's LanAppEvents, a phone's only): cloud.gd's _notification,
        /// for the match, and [Unity only: gap_lan_page.txt, IN THE BACKGROUND] HOST and JOIN: a phone in the pocket is no
        /// game to join and holds no Wi-Fi lock, so discovery and the game port close (a guest that types this host's code
        /// meanwhile is told at once), and open again as they were when the player is back: the same code, the games found so
        /// far. A guest asking and a pairing in progress keep their connection. A match runs without discovery (LanTab).
        public void PauseChanged(bool paused)
        {
            Cloud.PauseChanged(paused);
            if (paused)
            {
                if (Role == "" || asleep)
                    return;
                asleep = true;
                CloseDiscovery();
                return;
            }
            Look();                                  // (its networks may have changed: the player was in the phone's settings)
            if (!asleep)
                return;
            asleep = false;
            bool hosting = Role == "host";
            if (!OpenUdp(hosting) || (hosting && !OpenServer()))
            {
                Stop();
                PairFailed?.Invoke("port");
                return;
            }
            BeaconT = 0.0;                           // (say or ask at once)
            long now = clock.TicksMs;
            foreach (string id in Hosts.Keys())      // (nothing was heard while away: each has HOST_TIMEOUT_MS from now)
                ((GDict)Hosts[id])["seen"] = now;
            if (!hosting)
                lookSinceMs = now;
        }

        /// (_open_udp) The discovery socket: the host must have DISCOVERY_PORT (guests ask there); a guest that cannot
        /// get it (another app holds it) still finds hosts by asking from any port.
        internal bool OpenUdp(bool mustListen)
        {
            Udp = net.NewUdp();
            if (Udp.Bind((int)ListenPort) != 0)
            {
                Udp = net.NewUdp();
                if (mustListen || Udp.Bind(0) != 0)
                {
                    Udp = null;
                    return false;
                }
            }
            Udp.SetBroadcastEnabled(true);
            MulticastLock(true);
            return true;
        }

        /// [Unity only: gap_lan_page.txt] The player looks for the other phone: its networks are asked for anew (ILanPhone).
        public void Look() => (net as ILanPhone)?.Look();

        /// [Unity only: gap_lan_page.txt] Why this phone may not reach the other one, as far as the phone itself tells
        /// (LanAddresses.HINT_VPN, HINT_MOBILE; "": nothing).
        public string NetHint() => Autotest == "" && net is ILanPhone phone ? phone.Hint() : "";

        /// (local_address) This phone's address on the local network ("" when it is on none: no Wi-Fi, no hotspot).
        public string LocalAddress() => LocalAddress(net.LocalAddresses());

        /// local_address over these addresses (IP.get_local_addresses()).
        public static string LocalAddress(IReadOnlyList<string> addresses)
        {
            foreach (string a in addresses)
            {
                if (a.StartsWith("192.168.", StringComparison.Ordinal) || a.StartsWith("10.", StringComparison.Ordinal) || Private172(a))
                    return a;
            }
            return "";
        }

        /// [Unity only: gap_lan_page.txt, ONE EMPTY LIST IS NO ANSWER] Neither Wi-Fi nor hotspot: the system gave this phone's
        /// addresses (127.0.0.1 is among them) and none is a local network's.
        public bool OffTheLocalNetwork()
        {
            string[] mine = net.LocalAddresses();
            return LocalAddress(mine) == "" && Array.IndexOf(mine, "127.0.0.1") >= 0;
        }

        /// (_private_172) 172.16.0.0/12.
        static bool Private172(string a)
        {
            List<string> parts = GStr.Split(a, ".");
            return parts.Count == 4 && parts[0] == "172" && GStr.ToInt(parts[1]) >= 16 && GStr.ToInt(parts[1]) <= 31;
        }

        /// (broadcast_addresses) The limited broadcast plus each private network's /24 broadcast (a phone's hotspot does
        /// not route 255.255.255.255 on every Android version). `beacon` (the HOST's beacon, which carries its name,
        /// player ID and public key; the 21 Dec LAN fixes): no limited broadcast once a private network's /24 one is
        /// there (255.255.255.255 leaves on the network of the phone's default route: its mobile data on a hotspot phone
        /// that shares it, or when the Wi-Fi has no internet); the JOIN's seek keeps it. Where the guess fails: a private
        /// address that mobile data or a VPN gave (some carriers and VPN apps use 10.x) passes for a local network too, so
        /// its /24 would get the beacon as well: the game's ILanNet leaves those out of LocalAddresses as Android's own
        /// list of networks names them (Unity only: LanAddresses). A HOST with no private address at all beacons to
        /// 255.255.255.255; [Unity only: gap_lan_page.txt, A HOST ON NO NETWORK SAYS NOTHING] one on no network at all
        /// (OnNoNetwork) to nobody.
        public List<string> BroadcastAddresses(bool beacon = false)
        {
            string[] mine = net.LocalAddresses();
            return beacon && Autotest == "" && OnNoNetwork(mine) ? new List<string>() : BroadcastAddresses(mine, Autotest, beacon);
        }

        /// [Unity only] The system gave these addresses (127.0.0.1, every phone's own, is among them) and no other phone can
        /// be on any of them: no Wi-Fi, no hotspot. 192.0.0.x is the phone's own end of a network that has IPv6 only
        /// (RFC 7335; many carriers' mobile data): no network either.
        static bool OnNoNetwork(string[] addresses)
        {
            bool given = false;
            foreach (string a in addresses)
            {
                if (a.StartsWith("127.", StringComparison.Ordinal))
                    given = true;
                else if (a.IndexOf(':') < 0 && !a.StartsWith("192.0.0.", StringComparison.Ordinal))
                    return false;
            }
            return given;
        }

        /// broadcast_addresses over these addresses (IP.get_local_addresses()) and Game.autotest.
        public static List<string> BroadcastAddresses(IReadOnlyList<string> addresses, string autotest, bool beacon = false)
        {
            var found = new List<string> { "255.255.255.255" };
            foreach (string a in addresses)
            {
                List<string> parts = GStr.Split(a, ".");
                if (parts.Count == 4 && (a.StartsWith("192.168.", StringComparison.Ordinal) || a.StartsWith("10.", StringComparison.Ordinal)
                                         || Private172(a)))
                {
                    string b = parts[0] + "." + parts[1] + "." + parts[2] + ".255";
                    if (!found.Contains(b))
                        found.Add(b);
                }
            }
            if (beacon && found.Count > 1)
                found.RemoveAt(0);                   // (the limited broadcast: the beacon stays on the /24 ones)
            if (autotest != "")
                found.Add("127.0.0.1");
            return found;
        }

        // ---------------------------------------------------------------- discovery packets (lan.gd 251-301)

        /// (_send_datagram) `d` to ip:port, or (no ip) to every broadcast address on every port of DestPorts (`beacon`:
        /// the beacon's, BroadcastAddresses(true)).
        internal void SendDatagram(GDict d, string ip = "", long port = 0, bool beacon = false)
        {
            if (Udp == null)
                return;
            byte[] bytes = GStr.Utf8(GodotJson.Stringify(d));
            if (ip != "")
            {
                Udp.SetDestAddress(ip, (int)port);
                Udp.PutPacket(bytes);
                return;
            }
            foreach (string addr in BroadcastAddresses(beacon))
            {
                foreach (long p in DestPorts)
                {
                    Udp.SetDestAddress(addr, (int)p);
                    Udp.PutPacket(bytes);
                }
            }
        }

        /// (_poll_udp) What came on the discovery socket (the HOST answers seeks with its beacon and notices another
        /// version's, the JOIN lists the hosts it hears), the beacon or the seek once a second, and the JOIN list without
        /// the hosts not heard for HOST_TIMEOUT_MS.
        internal void PollUdp(double delta, long now)
        {
            if (Udp == null)
                return;
            int n = 0;
            while (Udp.GetAvailablePacketCount() > 0 && n < 64)
            {
                n += 1;
                byte[] pkt = Udp.GetPacket();
                string ip = Udp.GetPacketIp();
                int port = Udp.GetPacketPort();
                if (Role == "host")
                {
                    GDict seek = ReadSeek(pkt);      // (read once: is_seek and other_seek both read it)
                    if (IsSeek(seek))
                    {
                        if (Beaconing())
                            SendDatagram(Beacon(), ip, port);
                    }
                    else if (OtherSeek(seek) > 0)
                    {
                        OtherSeekMs = now;           // (a phone of another version looks for games: OtherVersionLooking)
                        // (Unity only: gap_lan_page.txt) Its player is told as well: it lists this phone as UPDATE NEEDED,
                        // also where the beacon's broadcast does not reach it.
                        if (Beaconing())
                            SendDatagram(Beacon(), ip, port);
                    }
                }
                else if (Role == "join")
                {
                    GDict b = ReadBeacon(pkt, game, Proto);
                    if (b.IsEmpty() || (string)b["id"] == Cloud.MyId || game.IsBlocked((string)b["id"]))
                        continue;
                    string id = (string)b["id"];
                    bool update = NeedsUpdate(b);
                    // (Unity only: gap_lan_page.txt) A full list: another version's game makes room for one this phone can join.
                    if (!Hosts.Has(id) && Hosts.Count >= MAX_HOSTS && (update || !MakeRoom()))
                        continue;
                    var h = Hosts.Get(id) as GDict;
                    // (Unity only: gap_lan_page.txt) A game this phone can join keeps its place while it is heard: another
                    // version's beacon in its name (a stranger's: the id and the key are public) does not take it away.
                    if (update && h != null && !NeedsUpdate(h))
                        continue;
                    bool known = h != null && GV.Str(h["name"]) == (string)b["name"] && GV.Str(h["ip"]) == ip
                                 && GV.Str(h.Get("nonce", "")) == GV.Str(b.Get("nonce", "")) && NeedsUpdate(h) == update;
                    b["ip"] = ip;
                    b["seen"] = now;
                    Hosts[id] = b;
                    if (!hostIds.Contains(id))
                        hostIds.Add(id);
                    if (!known)
                        HostsChanged?.Invoke();
                }
            }
            BeaconT -= delta;
            if (BeaconT <= 0.0)
            {
                BeaconT = 1.0;
                if (Beaconing())                     // (not while paired, nor while a guest asks: the 21 Dec LAN fixes)
                    SendDatagram(Beacon(), beacon: true);
                else if (Role == "join")
                    SendDatagram(SeekMsg());
            }
            if (Role == "join" && Hosts.Count > 0)
            {
                lookSinceMs = now;                   // (a game listed: nothing to check)
                SyncHostIds();
                goneIds.Clear();
                for (int i = 0; i < hostIds.Count; i++)
                {
                    if (now - GV.Int(((GDict)Hosts[hostIds[i]])["seen"]) > HOST_TIMEOUT_MS)
                        goneIds.Add(hostIds[i]);
                }
                if (goneIds.Count > 0)
                {
                    for (int i = 0; i < goneIds.Count; i++)
                    {
                        Hosts.Erase(goneIds[i]);
                        hostIds.Remove(goneIds[i]);
                    }
                    goneIds.Clear();
                    HostsChanged?.Invoke();
                }
            }
        }

        /// [Unity only] The last game of another version leaves the full JOIN list (false: this phone can join every one).
        bool MakeRoom()
        {
            SyncHostIds();
            for (int i = hostIds.Count - 1; i >= 0; i--)
            {
                if (!NeedsUpdate(Hosts[hostIds[i]] as GDict))
                    continue;
                Hosts.Erase(hostIds[i]);
                hostIds.RemoveAt(i);
                return true;
            }
            return false;
        }

        /// hostIds is Hosts' ids again when Hosts changed outside the Lan: the same count, each id once and each one in
        /// Hosts is the same set (a check that allocates nothing); otherwise they are read again (an enumerator, once).
        void SyncHostIds()
        {
            if (hostIds.Count == Hosts.Count)
            {
                int i = 0;
                while (i < hostIds.Count && Hosts.Has(hostIds[i]))
                    i++;
                if (i == hostIds.Count)
                    return;
            }
            hostIds.Clear();
            foreach (KeyValuePair<string, object> e in Hosts)
                hostIds.Add(e.Key);
        }

        // ---------------------------------------------------------------- Android (lan.gd 643-660)

        /// (_multicast_lock) Android drops broadcast packets to save power unless the app holds a Wi-Fi multicast lock
        /// (CHANGE_WIFI_MULTICAST_STATE): held only while HOST or JOIN is open.
        internal void MulticastLock(bool on)
        {
            if (on && Mlock == null)
                Mlock = net.AcquireMulticastLock();
            else if (!on && Mlock != null)
            {
                Mlock.Release();
                Mlock = null;
            }
        }
    }
}
