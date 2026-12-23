// The lan lane, STEP 2: Assets/WolfArena/Scripts/Net.Protocol/Lan/Lan.Connection.cs, ported from scripts/lan.gd on main
// (Tools/ported_from/lan.txt): JOIN's connection (join), the connection to the other phone (_poll_server, _send_frame,
// _poll_tcp, _on_frame), the room's transport (_room_send, _leave_room), the frame loop (_process) and the address
// checks of a match (address_towards, _dropped_out). The match itself is Cloud's own code (Cloud.MatchRoom.cs: the
// handshake, states, events, pings, chat, voice; Cloud.Connection.cs: _tick_room, _check_away; Cloud.RoomCrypto.cs:
// end_session) on the Lan's Cloud. The 21 Dec LAN fixes, from main's lan.gd: the host's ACCEPT (_poll_server's asking
// slot and "wait", _poll_asking, _end_ask, answer_guest, beaconing; _on_frame's "wait" and the first "ok" only) and the
// send queue (_send_frame, _drain, _queue_clear, _poll_tcp's MAX_QUEUE: put_partial_data, never a write that waits).
// THE C# DIFFERENCES:
//   - lan.gd's overrides of Cloud: _room_send and _leave_room are the Lan's IRoomTransport (its Cloud's RoomTransport:
//     Cloud's RoomSend and LeaveRoom hand them over), so Cloud's code reaches them wherever Godot's does (_tick_room's
//     "join", "ka" and "pi", end_session's "bye", _leave_room from the accept timeout and end_session); LeaveRoom() is
//     lan.gd's _leave_room as the lobby calls it. grace_ms and self_grace_ms: the Lan's Cloud has GraceOverride
//     SILENCE_MS (Lan.cs), so Cloud's CheckAway waits lan.gd's self_grace_ms (AWAY_MS).
//   - _process is Process(delta), which App's LanHooks puts in its Pump once the Lan is made (Godot: the node's
//     _process, PROCESS_MODE_ALWAYS); Time.get_ticks_msec() is the IClock's. It replaces Cloud's _process, so it first
//     runs the calls the Lan's Cloud deferred (Cloud.RunDeferred, as Cloud.Process does): Godot's call_deferred is the
//     engine's queue, which runs for a Lan as for any node.
//   - StreamPeerTCP.new() is the ILanNet's (the game's Net UnityTcpPeer: Godot's non-blocking socket, its status
//     changes only in poll(); a test's on loopback and ephemeral ports).
//   - A PackedByteArray is a byte[] (append_array and slice make new ones, as Godot's copy on write does; an empty
//     slice is the one empty array, Array.Empty: nothing writes into these arrays).
//   - asking is a LanAsking (null: none; Godot's {} is empty), last_ask a GDict as Godot's.
//   - _drain's put_partial_data takes the offset of the bytes still to send (Godot sends a slice: a new array).
//   - _poll_tcp reads on only once less than a whole message waits, and walks what it read by an index (Tools/ported_from/
//     unity_only.txt). A phone that keeps to the game's messages sees no difference.
//   - _dropped_out is asked twice: once a second in a match (DroppedOut: a list of addresses that could not be read is no
//     answer until it has stayed away for NO_LIST_MS; Unity only: gap_lan_page.txt) and when the connection closed
//     (AddressGone, Godot's own question).
// PER FRAME: _poll_server walks its pending connections only while there are some (Godot makes `keep` every frame);
// _poll_tcp allocates only for bytes that came (as Godot's arrays do: a frame that empties the buffer leaves the one
// empty array); _drain makes nothing (a frame sent in parts goes on from its offset); _process allocates nothing else.
using System;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Net.Protocol
{
    public sealed partial class Lan : IRoomTransport
    {
        // ---------------------------------------------------------------- JOIN (lan.gd 389-413)

        /// (join) JOIN on a listed host with the code typed: connects and asks to pair. False when it cannot start (no
        /// such host, one of another version, a code that is not CODE_DIGITS digits, a match going on).
        public bool Join(string hostId, string pin)
        {
            pin = GStr.StripEdges(pin ?? "");
            if (!Hosts.Has(hostId) || GStr.Length(pin) != CODE_DIGITS || !GStr.IsValidInt(pin) || Cloud.InSession || Cloud.Room != "")
                return false;
            var h = (GDict)Hosts[hostId];
            if (NeedsUpdate(h))
                return false;                        // (another version of the game: UPDATE NEEDED)
            List<object> made = PairMessage(h, pin);
            if (made.Count == 0)
                return false;
            Tcp = net.NewTcp();
            if (Tcp.ConnectToHost(GV.Str(h["ip"]), (int)GV.Int(h["port"])) != 0)
            {
                Tcp = null;
                return false;
            }
            Tcp.SetNoDelay(true);
            Rxb = Array.Empty<byte>();
            QueueClear();
            Ok = false;
            WaitingAccept = false;
            RefusedBy = "";
            RefusedProto = -1;
            RefusedVersion = "";
            PeerIp = GV.Str(h["ip"]);
            SendFrame(GStr.Utf8(GodotJson.Stringify((GDict)made[0])));
            Cloud.IsHost = false;
            Cloud.SessionRules = new GDict();
            var keys = (List<object>)made[1];
            Cloud.EnterRoom(new GDict
            {
                ["id"] = hostId, ["name"] = h["name"], ["bundle"] = h["bundle"], ["room"] = "lan", ["aes"] = keys[0], ["mac"] = keys[1],
            });
            SessionCaps = SharedCaps(CapsOf(h.Get("caps")), Caps);
            Cloud.AcceptMs = clock.TicksMs;         // Cloud's _tick_room gives up after JOIN_TIMEOUT_MS
            return true;
        }

        // ---------------------------------------------------------------- the connection (lan.gd 428-570)

        /// (_poll_server) HOST: the connections that came (MAX_PENDING at most, none while paired), each read until its
        /// "pair" message is whole (PAIR_WAIT_MS at most): a pairing check_pair takes is not let in yet (the 21 Dec LAN
        /// fixes, as main's lan.gd): it takes the one asking slot (Asking) and is told to wait ("wait") for this player's
        /// ACCEPT (AnswerGuest); a try within WRONG_GAP_MS of the last one checked waits for its turn ("later"); any
        /// other is answered "no" with why.
        internal void PollServer(long now)
        {
            if (Server == null)
                return;
            while (Server.IsConnectionAvailable())
            {
                ITcpPeer c = Server.TakeConnection();
                if (c == null)
                    break;                           // [C#: take_connection gave none: Godot's loop asks again, as here next frame]
                if (Pending.Count >= MAX_PENDING || Cloud.Room != "" || Role != "host")
                {
                    c.DisconnectFromHost();
                    continue;
                }
                c.SetNoDelay(true);
                Pending.Add(new LanPending { Tcp = c, Rx = Array.Empty<byte>(), T = now });
            }
            PollAsking(now);
            if (Pending.Count == 0)
                return;                              // (nothing to keep: no new list a frame)
            var keep = new List<LanPending>();
            for (int i = 0; i < Pending.Count; i++)      // (by index, as Godot's loop: a listener's stop() empties it)
            {
                LanPending c = Pending[i];
                ITcpPeer tcp = c.Tcp;
                tcp.Poll();
                if (tcp.GetStatus() != TcpStatus.Connected || now - c.T > PAIR_WAIT_MS)
                {
                    tcp.DisconnectFromHost();
                    continue;
                }
                byte[] rx = c.Rx;
                int avail = tcp.GetAvailableBytes();
                if (avail > 0)
                {
                    rx = Appended(rx, tcp.GetData(Math.Min(avail, (int)Cloud.MAX_MESSAGE)));
                    c.Rx = rx;
                }
                if (rx.Length < 2)
                {
                    keep.Add(c);
                    continue;
                }
                int size = rx[0] << 8 | rx[1];
                if (size == 0 || size > Cloud.MAX_MESSAGE)
                {
                    tcp.DisconnectFromHost();
                    continue;
                }
                if (rx.Length < 2 + size)
                {
                    keep.Add(c);
                    continue;
                }
                GDict r = CheckPairFrame(Slice(rx, 2, 2 + size), now);     // (read quietly: the 21 Dec LAN fixes, main's read_json)
                if (GV.Str(r.Get("why", "")) == "later")
                {
                    keep.Add(c);                     // (one try a second: this one is checked once the gap is over)
                    continue;
                }
                if (!GV.Truthy(r["ok"]))
                {
                    string why = GV.Str(r.Get("why", "busy"));
                    if (why == "version")
                        OtherSeekMs = now;           // (this player is told too: OtherVersionLooking)
                    FrameTo(tcp, No(why));
                    tcp.GetData(tcp.GetAvailableBytes());      // (unread bytes would make the close a reset that loses the answer)
                    tcp.DisconnectFromHost();
                    continue;
                }
                // Checked out: the guest waits ("wait") for this player's ACCEPT, in the one asking slot.
                Asking = new LanAsking(tcp, Slice(rx, 2 + size, rx.Length), (GDict)r["who"], (List<object>)r["keys"],
                    CapsOf(r.Get("caps")), now);
                FrameTo(tcp, new GDict { ["t"] = "wait" });
                AskChanged?.Invoke();
            }
            Pending = keep;
        }

        /// (_poll_asking) HOST: the guest asking keeps its connection until this player answers, up to ACCEPT_WAIT_MS
        /// ("slow" after it), past PAIR_WAIT_MS; one that closes it (CANCEL, gone) frees the slot.
        internal void PollAsking(long now)
        {
            if (Asking == null)
                return;
            ITcpPeer tcp = Asking.Tcp;
            tcp.Poll();
            if (tcp.GetStatus() != TcpStatus.Connected)
            {
                EndAsk("");
                return;
            }
            int avail = tcp.GetAvailableBytes();
            if (avail > 0)
            {
                Asking.Rx = Appended(Asking.Rx, tcp.GetData(Math.Min(avail, (int)Cloud.MAX_MESSAGE)));
                if (Asking.Rx.Length > Cloud.MAX_MESSAGE + 2)
                {
                    EndAsk("busy");                  // (a guest says nothing until it is let in)
                    return;
                }
            }
            if (now - Asking.T > ACCEPT_WAIT_MS)
                EndAsk("slow");
        }

        /// (_end_ask) HOST: the ask is over without a match: the guest is told why ("declined", "slow", "busy"; nothing
        /// when it went away itself, LastAsk says "gone") and its connection closes; the slot is free again (and the
        /// beacon back on).
        internal void EndAsk(string why)
        {
            LanAsking a = Asking;
            Asking = null;
            ITcpPeer tcp = a.Tcp;
            if (why != "" && tcp.GetStatus() == TcpStatus.Connected)
            {
                FrameTo(tcp, No(why));
                tcp.GetData(tcp.GetAvailableBytes());          // (as PollServer: the answer must arrive)
            }
            tcp.DisconnectFromHost();
            LastAsk = new GDict { ["name"] = GV.Str(a.Who.Get("name", "")), ["why"] = why != "" ? why : "gone" };
            AskChanged?.Invoke();
        }

        /// (answer_guest) HOST: this player's answer to the guest asking (the ACCEPT prompt). ACCEPT lets it in ("ok": the
        /// room starts as a pairing did at once before ACCEPT); NO tells it "declined" and closes.
        public void AnswerGuest(bool accept)
        {
            if (Asking == null)
                return;
            LanAsking a = Asking;
            GDict who = a.Who;
            if (!accept || Role != "host" || Cloud.Room != "" || Cloud.InSession || game.IsBlocked(GV.Str(who.Get("id", ""))))
            {
                EndAsk(!accept ? "declined" : "busy");
                return;
            }
            Asking = null;
            Tcp = a.Tcp;
            PeerIp = Tcp.GetConnectedHost();
            Rxb = a.Rx;
            QueueClear();
            SendFrame(GStr.Utf8(GodotJson.Stringify(new GDict { ["t"] = "ok" })));
            Ok = true;
            Cloud.IsHost = true;
            Cloud.SessionRules = new GDict();
            Cloud.EnterRoom(new GDict
            {
                ["id"] = who["id"], ["name"] = who["name"], ["bundle"] = who["bundle"], ["room"] = "lan", ["aes"] = a.Keys[0],
                ["mac"] = a.Keys[1],
            });
            SessionCaps = SharedCaps(a.Caps, Caps);
            Cloud.AcceptMs = clock.TicksMs;
            LastAsk = new GDict { ["name"] = GV.Str(who["name"]), ["why"] = "ok" };
            AskChanged?.Invoke();
        }

        /// (beaconing) HOST says it is there (its beacon, its answer to a seek): not while it is paired or a guest asks
        /// its player.
        public bool Beaconing() => Role == "host" && Tcp == null && Asking == null;

        /// (_send_frame) Bytes to the other phone as one frame (MAX_MESSAGE at most), queued and sent as the connection
        /// takes them (Drain). The 21 Dec LAN fixes, as main's lan.gd: over MAX_QUEUE waiting nothing more piles up
        /// (PollTcp ends the connection).
        internal void SendFrame(byte[] b)
        {
            if (Tcp == null || b.Length > Cloud.MAX_MESSAGE || OutQBytes > MAX_QUEUE)
                return;
            byte[] f = Frame(b);
            OutQ.Add(f);
            OutQBytes += f.Length;
            Drain();
        }

        /// (_drain) Sends what the connection takes now and never waits (a write that waited would hold the game until
        /// the other phone took every byte: one that stops reading would freeze this one). The rest waits in OutQ for
        /// the next frame; more than MAX_QUEUE waiting: PollTcp ends it as connection lost.
        internal void Drain()
        {
            if (Tcp == null || Tcp.GetStatus() != TcpStatus.Connected || OutQBytes > MAX_QUEUE)
                return;
            while (OutQ.Count > 0)
            {
                byte[] f = OutQ[0];
                int sent = Tcp.PutPartialData(f, OutQOff, out int took) == 0 ? took : 0;
                OutQOff += sent;
                OutQBytes -= sent;
                if (OutQOff < f.Length)
                    return;                          // (the connection takes no more now)
                OutQ.RemoveAt(0);
                OutQOff = 0;
            }
        }

        /// (_queue_clear)
        internal void QueueClear()
        {
            OutQ.Clear();
            OutQOff = 0;
            OutQBytes = 0;
        }

        /// (_poll_tcp) The connection to the other phone: what waits to go out, then its frames, in order. A connection
        /// that closed: the other phone left (or, its address gone, this one dropped out), or the pairing in progress is
        /// gone; one the other phone stopped taking from (more than MAX_QUEUE waiting: it froze, or went away without a
        /// word) is closed here and ends the match as connection lost.
        internal void PollTcp()
        {
            if (Tcp == null)
                return;
            Tcp.Poll();
            TcpStatus st = Tcp.GetStatus();
            if (st == TcpStatus.Connecting)
                return;
            bool choked = st == TcpStatus.Connected && OutQBytes > MAX_QUEUE;
            if (st != TcpStatus.Connected || choked)
            {
                // Closed, or the other phone stopped taking what this one sends: the frames would only pile up.
                if (choked)
                    Tcp.DisconnectFromHost();
                Tcp = null;
                QueueClear();
                Cloud.Status = "offline";
                if (Cloud.InSession)
                    Cloud.EndSession(choked || AddressGone() ? "connection lost" : "left");     // else the other phone closed it
                else if (Cloud.Room != "")
                {
                    LeaveRoom();
                    PairFailed?.Invoke("gone");
                }
                return;
            }
            Cloud.Status = "online";
            Drain();
            // (Unity only: Tools/ported_from/unity_only.txt) Read on only once less than a whole message waits here: what the
            // 200 taken a frame leave waits in the connection.
            int avail = Rxb.Length < Cloud.MAX_MESSAGE + 2 ? Tcp.GetAvailableBytes() : 0;
            if (avail > 0)
                Rxb = Appended(Rxb, Tcp.GetData(Math.Min(avail, 1 << 16)));
            ITcpPeer tcp = Tcp;
            byte[] rx = Rxb;
            int n = 0, at = 0;                       // (rx is read from `at` and cut once at the end, not for each message)
            try
            {
                while (rx.Length - at >= 2 && n < 200 && ReferenceEquals(Tcp, tcp))
                {
                    n += 1;
                    int size = rx[at] << 8 | rx[at + 1];
                    if (size == 0 || size > Cloud.MAX_MESSAGE)
                    {
                        Rxb = Array.Empty<byte>();
                        at = 0;
                        if (Cloud.InSession)
                            Cloud.EndSession("left");
                        else
                            LeaveRoom();
                        return;
                    }
                    if (rx.Length - at < 2 + size)
                        break;
                    byte[] f = Slice(rx, at + 2, at + 2 + size);
                    at += 2 + size;
                    OnFrame(f);
                }
            }
            finally
            {
                // (also when what hears a message throws: what was read is not read again. A message that ended this
                // connection took its bytes with it)
                if (at > 0 && ReferenceEquals(Tcp, tcp))
                    Rxb = Slice(rx, at, rx.Length);
            }
        }

        /// (_on_frame) One frame from the other phone: a room message (version byte 1), or (the guest) the host's plain
        /// answer to the pairing: "wait" (its player is asked: wait up to ACCEPT_WAIT_MS and a little, not JOIN_TIMEOUT_MS),
        /// "ok" (let in: the room handshake then has JOIN_TIMEOUT_MS) or "no" with why. Only the first "wait" and the
        /// first "ok" count, so a host cannot keep this phone waiting by saying them again (the 21 Dec LAN fixes, as
        /// main's lan.gd).
        internal void OnFrame(byte[] f)
        {
            if (f[0] == 1)
            {
                if (Cloud.Room != "")
                    Cloud.OnRoom(f);
                return;
            }
            if (Cloud.IsHost || f[0] != 0x7B || Cloud.InSession)
                return;
            GDict v = ReadJson(f);                   // (read quietly: the 21 Dec LAN fixes, main's read_json)
            string kind = Kind(v);                   // ("" for a "t" that is no text: nothing happens)
            if (kind == "ok")
            {
                if (!Ok)
                {
                    Ok = true;
                    WaitingAccept = false;
                    if (Cloud.AcceptMs > 0)
                        Cloud.AcceptMs = clock.TicksMs;
                }
            }
            else if (kind == "wait")
            {
                if (!Ok && Cloud.Room != "" && !WaitingAccept)
                {
                    WaitingAccept = true;
                    Cloud.AcceptMs = clock.TicksMs + ACCEPT_WAIT_MS + 5000 - Cloud.JOIN_TIMEOUT_MS;     // (Cloud's _tick_room's wait)
                }
            }
            else if (kind == "no")
            {
                string why = v.Get("why") is string w ? w : "busy";
                RefusedBy = GV.Str(Cloud.Opponent.Get("name", ""));
                RefusedProto = why == "version" ? ProtocolOf(v) : -1;
                RefusedVersion = why == "version" ? VersionText(v.Get("v")) : "";
                LeaveRoom();
                // (any other reason reads as "busy"; "locked" and "version" are Unity only: Tools/ported_from/unity_only.txt,
                // gap_lan_page.txt)
                bool known = why == "code" || why == "busy" || why == "declined" || why == "slow" || why == "locked" || why == "version";
                PairFailed?.Invoke(known ? why : "busy");
            }
        }

        /// (_room_send) The room's messages go on the connection (Cloud publishes them on the relay).
        void IRoomTransport.RoomSend(GDict d)
        {
            if (Cloud.Room == "" || Tcp == null || !Ok)
                return;
            SendFrame(Cloud.RoomPacket(d));
        }

        /// (_leave_room) The room is left (Cloud's _leave_room, then this): the connection closes.
        public void LeaveRoom() => Cloud.LeaveRoom();

        /// (_leave_room, after super._leave_room())
        void IRoomTransport.LeftRoom()
        {
            if (Tcp != null)
            {
                Tcp.DisconnectFromHost();
                Tcp = null;
            }
            Rxb = Array.Empty<byte>();
            QueueClear();
            MyIp = "";
            noListMs = -1;
            Ok = false;
            WaitingAccept = false;
            SessionCaps = new List<string>();
            Cloud.Status = "offline";
        }

        // ---------------------------------------------------------------- every frame (lan.gd 586-604)

        /// (_process) Every frame (App's Pump, paused or not): this phone's absence, a HOST or JOIN that waited for the
        /// key, the sockets, then the match room (Cloud's _tick_room, the silence of the other phone, this phone's
        /// address).
        public void Process(double delta)
        {
            Cloud.RunDeferred();                     // (call_deferred: the engine's queue, Cloud.Process's first line)
            long now = clock.TicksMs;
            Cloud.CheckAway(now);                    // before anything that waits is read
            if (Want != "" && Identity())
            {
                string w = Want;
                Want = "";
                if (!(w == "host" ? Host() : Seek()))
                    PairFailed?.Invoke("port");      // (Unity only: main says "gone", THE OTHER PHONE WENT AWAY)
                CodeChanged?.Invoke();
            }
            PollUdp(delta, now);
            PollServer(now);
            PollTcp();
            if (Cloud.Room == "")
                return;
            Cloud.PongBudget = Math.Min(Cloud.PongBudget + delta, 3.0);
            Cloud.TickRoom(delta, now);
            // (the other phone said it was loading LOAD_STALL_MS + SILENCE_MS ago at most: its arena's first frames
            // may stall a while longer. The 21 Dec LAN fixes: cloud.gd's own wait, which its _process has and this
            // Cloud never runs, Process standing in for it.)
            long waitMs = Cloud.SILENCE_MS
                + (now - Cloud.PeerKaMs < Cloud.SILENCE_MS + Cloud.LOAD_STALL_MS ? Cloud.LOAD_STALL_MS : 0);
            if (Cloud.InSession && now - Cloud.LastHeard > waitMs)
                Cloud.EndSession("left");
            if (Cloud.InSession)
            {
                // This phone's Wi-Fi went away (Wi-Fi off, out of range, the hotspot closed): it is the one that
                // dropped out.
                IpT -= delta;
                if (IpT <= 0.0)
                {
                    IpT = 1.0;
                    if (MyIp == "")
                        MyIp = Autotest == "" ? AddressTowards(PeerIp) : "127.0.0.1";
                    else if (DroppedOut(now))
                        Cloud.EndSession("connection lost");
                }
            }
        }

        /// (address_towards) This phone's address on the other phone's network (the same first three numbers), else any
        /// local one.
        public string AddressTowards(string peer) => AddressTowards(peer, net.LocalAddresses());

        /// address_towards over these addresses (IP.get_local_addresses()).
        public static string AddressTowards(string peer, IReadOnlyList<string> addresses)
        {
            peer ??= "";
            string prefix = peer.Substring(0, peer.LastIndexOf('.') + 1);
            foreach (string a in addresses)
            {
                if (prefix != "" && a.StartsWith(prefix, StringComparison.Ordinal))
                    return a;
            }
            return LocalAddress(addresses);
        }

        /// [Unity only: gap_lan_page.txt] A list of addresses that is empty, or has not even the phone's own 127.0.0.1, is one
        /// the system could not read: this phone dropped out only when that lasts this long (ms). Below SILENCE_MS, so that it
        /// says so itself before the other phone's silence does.
        public const long NO_LIST_MS = 4000;

        long noListMs = -1;   // since when the system's list of addresses is missing (ticks ms; -1: it is there)

        /// (_dropped_out) The address this phone had in the match is gone: its Wi-Fi or hotspot went away. (Unity only: a list
        /// that could not be read is no answer until NO_LIST_MS went by.)
        internal bool DroppedOut(long now)
        {
            if (MyIp == "" || Autotest != "")
                return false;
            string[] mine = net.LocalAddresses();
            bool here = Array.IndexOf(mine, MyIp) >= 0;
            if (here || Array.IndexOf(mine, "127.0.0.1") >= 0)
            {
                noListMs = -1;
                return !here;
            }
            if (noListMs < 0)
                noListMs = now;
            return now - noListMs >= NO_LIST_MS;
        }

        /// (_dropped_out) The connection closed: this phone's address went with it (no list at all counts as that), so it is
        /// the one that dropped out.
        bool AddressGone()
        {
            if (MyIp == "" || Autotest != "")
                return false;
            Look();                                  // (its networks as they are now)
            return Array.IndexOf(net.LocalAddresses(), MyIp) < 0;
        }

        // ---------------------------------------------------------------- bytes

        /// a.duplicate() with b appended (PackedByteArray.append_array).
        static byte[] Appended(byte[] a, byte[] b)
        {
            if (b == null || b.Length == 0)
                return a;
            var all = new byte[a.Length + b.Length];
            Buffer.BlockCopy(a, 0, all, 0, a.Length);
            Buffer.BlockCopy(b, 0, all, a.Length, b.Length);
            return all;
        }

        /// PackedByteArray.slice(from, to) (empty: the one empty array, not a new one for each frame read).
        static byte[] Slice(byte[] a, int from, int to)
        {
            if (to <= from)
                return Array.Empty<byte>();
            var part = new byte[to - from];
            Buffer.BlockCopy(a, from, part, 0, part.Length);
            return part;
        }
    }
}
