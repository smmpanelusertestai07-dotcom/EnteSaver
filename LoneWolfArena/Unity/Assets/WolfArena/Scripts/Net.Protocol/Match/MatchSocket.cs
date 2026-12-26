// unet lane: Assets/WolfArena/Scripts/Net.Protocol/Match/MatchSocket.cs, assembly WolfArena.Net.Protocol (engine-free).
// The phone's socket to its match room: one WebSocket per player (design/MATCH_SERVER.txt PROTOCOL V1: GENERAL, CLIENT ->
// ROOM, KICK, RECONNECT, TICKETS, LIMITS and ANTI-CHEAT b, on lane/matchsrv at 5678864, whose layouts are c59ec9c's; the
// hosts' side in server/match/src/core/room.js, src/node/ws.js, src/node/server.js, src/cf/room_do.js and wa-api's
// src/match.js; Tools/ported_from/unet.txt), made through core's contracts: an IWebSocketPeer (Godot's WebSocketPeer,
// polled from the frame loop) from the game's INetFactory (in the game the relay lane's NetFactory, whose
// UnityWebSocketPeer asks for no subprotocol unless SupportedProtocols names one: ulane/relay fb5bcb7, not yet in
// ulane/integration; in the tests LoopbackNet). Everything runs on the thread that calls it (the frame loop), as
// Godot's peer does.
//
// HOW IT IS USED (the session, STEP 3b), each frame, with the phone's own clock in ms (MatchClock's):
//   Connect(url, ticket, now)  the url and the ticket wa-api gave (TICKETS); a reconnect is a new Connect with the
//                              SAME ticket (RECONNECT) once the socket before has ended
//   Poll(now)                  first in the frame: the socket opens (HELLO goes at once), closes, or is cut
//   while (Read()) ...         every room message waiting, in order, in Message (one MatchRoomMessage, reused): to
//                              the clock (PONG, SNAPSHOT, WELCOME) and the view (MatchView.OnMessage)
//   SendPing / SendReady / SendPick, and the packer's INPUTs (IMatchInputSink)
//   End != None                the socket is over: End, Kick and CloseCode say how (the session's next step, STEP 3c)
//   Leave() / Close()          leaving for good / closing here
//
// THE URL. Only the url wa-api makes (src/match.js wsUrl: the host's https address with "ws" for "http", then
// /v1/match/<room id>): wss://, a host of A-Z a-z 0-9 . - (its HTTPS_RE), a port 1 .. 65535 if any, the path
// /v1/match/ and a room id of 1 .. 64 of A-Z a-z 0-9 _ - (the hosts' ROOM_ID), and nothing after it. ws:// (no TLS) only
// to 127.0.0.1 and only while AllowLocalWs is set: the tests' rooms and STEP 4's local referee. Anything else is refused
// before a socket is made (the match is encrypted: the owner's rule; the design's "phone <-> room is TLS").
//
// THE SOCKET. A new peer each Connect, asking for no subprotocol (the hosts answer none: src/node/ws.js) and with no
// WebSocket pings (the protocol has its own PING both ways, and every frame the room gets counts against the phone in
// its bucket); unread messages may take 1 MiB (a long frame or a pause leaves the room's snapshots waiting, and the Node
// host drops a phone that keeps more than 512 KB waiting to go out: HOSTS AND STORAGE).
//
// WHAT THE PHONE SENDS (ANTI-CHEAT b: a BAD_MESSAGE, TOO_BIG or FLOOD after a valid HELLO bans the account, and "the
// official client" is this one):
// - binary frames only (IWebSocketPeer.Send is the only way out: no text frame can leave);
// - HELLO first and once: sent here, in the Poll that sees the socket open (the room counts its 5 s from the open:
//   NO_HELLO), never by a caller; nothing goes before it;
// - only whole messages of v1 the phone sends, made by MatchCodec here; the packer's INPUTs are checked for their
//   layout (type, count 1 .. 8, exact length) and one that is not is refused here (counted: a bug, never sent);
// - at most SendRate a second with a burst of SendBurst (refused here and counted beyond: an honest session never
//   reaches it). The room's bucket is 80 a second and 400 deep, and a frozen line can hand it at once everything the
//   phone sent in the up to 10 s before IDLE closes the socket: SendBurst + 10 x SendRate = 396 stays inside the 400,
//   so the room never drops one of this phone's messages (160 dropped within 10 s is KICK FLOOD). An honest phone sends
//   about 32 a second (30 INPUTs at 2 ticks each, a PONG a second, a PING every 2 s; 4 PINGs in its first second).
// - nothing after the room's KICK (the room is closing the socket).
// LEAVE, the socket's last message, is the one the phone's pace never holds back (the bound is then 397, still inside).
//
// THE KICK AND THE CLOSE CODE. The room sends KICK and closes the socket with 4000 + the reason at once (room.js _kick).
// Godot's WebSocketPeer, and the relay's UnityWebSocketPeer as Godot's golden holds it, goes straight to CLOSED when the
// other side closes, and what came with the close (or before it, unread) is gone (Goldens/Relay/transport.txt
// ws.remote_close on ulane/relay): the KICK, which comes with its close, is mostly never read. So the close code is the
// kick: a socket closed with 4001 .. 4255 is Kicked for the code - 4000 (MatchProtocol.KickOfCloseCode, a newer room's
// reasons included), and Read gives that KICK as the socket's last message (MessageFromClose), so that the match view
// hears every kick the same way. A KICK that was read decides (a close code that says another is counted), and the
// socket ended Kicked even when the phone closes it before the room's close comes.
//
// HOW A SOCKET ENDS (End):
//   Kicked       the room's KICK, read or from its close code: Kick says why (MatchProtocol.IsBanReason, IsKnownKick)
//   Over         the room closed it with 1000: the match is over (10 s after RESULT, room.js _close)
//   Restart      1012: the room's host restarts (a deploy, the Node host's SIGTERM: PERSISTENCE): come back with the
//                ticket (RECONNECT)
//   Dropped      open, then lost: the line broke (no close frame: code -1), any other close code, or the room fell silent
//                (TimedOut: nothing for SilentMs after its first word, or no first word, its answer to HELLO: WELCOME or
//                KICK, FirstWordWaitMs after the open)
//   Unreachable  never open: no server, no TLS, the upgrade refused (code -1 while connecting), or not open within
//                ConnectWaitMs (TimedOut)
//   Closed       closed here (Close, Leave)
// The session decides what each means (STEP 3c: a drop or a restart comes back with the same ticket within 30 s; a kick
// ends the match or retries as the design says). A cut here (TimedOut) drops the link at once, with no close handshake:
// a link that says nothing for that long is gone; the room hears the cut if its line from the phone still works, and
// its own IDLE (or the next socket's HELLO: REPLACED) ends its side if not.
//
// THE TICKET. It is a secret for its 120 s: it is put into HELLO's bytes at Connect and nowhere else here, those bytes are
// cleared once HELLO has gone (or the socket ended without it), and nothing here logs, keeps or prints it (ToString
// neither): the session keeps it for a reconnect (STEP 3c) and the ticket step makes sure nothing else does (STEP 3d).
// The lane's decision for STEP 3c, against the design's RECONNECT line (lane/matchsrv 0b7e748 on: "The phone keeps the
// room's url, its ticket and its q on disk until RESULT"): the ticket is held in memory only, for a reconnect while
// the app runs, and is never written to disk. What the app keeps on disk until RESULT (or the slot's 30 s) is the
// room's url and the q it asked with; an app the system closed, or that crashed, asks wa-api again (POST
// /v1/match/ticket, signed as every /v1 call) for a fresh ticket for the same q, which the design's RECONNECT and
// TICKETS let in ("a fresh one wa-api gives for the same q"; "a fresh ticket for the same slot ... is let in too").
// The wording of that line is reported to the matchsrv lane.
//
// Zero allocations per frame and per message: every frame the phone sends is one of a few arrays made once (the peer
// copies what Send gives it, as Godot's queue does), the room's messages decode into one reused MatchRoomMessage
// (MatchCodec.DecodeRoom; the peer gives each received message as its own array, as Godot's get_packet does).
using System;
using WolfArena.Core;

namespace WolfArena.Net.Protocol.Match
{
    /// Where a match socket is (MatchSocket.State).
    public enum MatchSocketState : byte
    {
        Idle = 0,               // no socket yet
        Connecting = 1,         // the WebSocket is being made (TCP, TLS, the upgrade)
        Open = 2,               // open, HELLO sent: the room's messages come
        Closed = 3,             // over: End says how (a new Connect makes a new socket)
    }

    /// How a match socket ended (MatchSocket.End): see MatchSocket.cs's head.
    public enum MatchSocketEnd : byte
    {
        None = 0,               // not over
        Kicked = 1,             // the room's KICK (read, or its close code 4000 + reason): MatchSocket.Kick
        Over = 2,               // the room closed it with 1000: the match is over
        Restart = 3,            // 1012: the room's host restarts; come back with the ticket
        Dropped = 4,            // open, then lost (the line, another code, or the room silent)
        Unreachable = 5,        // never open (no answer, TLS, the upgrade refused, or not in time)
        Closed = 6,             // closed here (Close, Leave)
    }

    /// What Connect said (MatchSocket.Connect).
    public enum MatchConnect : byte
    {
        Ok = 0,                 // connecting: Poll says when it opens
        Busy = 1,               // a socket is connecting or open: Close it first
        BadUrl = 2,             // not a match url (MatchSocket.IsMatchUrl): nothing was made
        BadTicket = 3,          // not a ticket HELLO can carry (MatchCodec.IsTicket): nothing was made
        PeerRefused = 4,        // the peer refused the url (its Godot error code: MatchSocket.PeerError)
    }

    /// The phone's socket to its match room (see the file's head). One per match: each Connect makes a new WebSocket.
    public sealed class MatchSocket : IMatchInputSink
    {
        // ------------------------------------------------------------------------------------- numbers

        /// A socket not open this long after Connect is cut (Unreachable, TimedOut): cloud.gd's CONNACK_WAIT_S (a link
        /// to the relay not answered in 10 s "is closed and tried again"). The design names no number for the phone.
        public const double ConnectWaitMs = 10000;

        /// The room's first word (WELCOME, or a KICK) comes within this after the open, or the socket is cut (Dropped,
        /// TimedOut): the room answers a HELLO once its host has checked the ticket, and gives up on that check 10 s
        /// after the open (room.js _timeouts: 2 x HELLO_MS, KICK BAD_TICKET); 2 s more for the line.
        public const double FirstWordWaitMs = 2 * MatchProtocol.HelloWithinMs + 2000;

        /// After its first word the room speaks at least every second (its PING, room.js PING_MS; snapshots every 2 or
        /// 3 ticks): nothing for this long and the link is dead (Dropped, TimedOut), so that the session comes back on a
        /// new socket while the room still holds the fighter (RECONNECT: 30 s). A reading of ours, between cloud.gd's
        /// AWAY_AFTER_MS (3 s: a silent player is away) and AWAY_MS (6.5 s: a phone that heard nothing that long in a
        /// match has dropped out of it). Messages waiting in the peer (a long frame, the app paused) are heard, not
        /// silence.
        public const double SilentMs = 5000;

        /// After a KICK was read the room closes the socket; one whose close has not come this long after is cut (the
        /// Node host cuts a closing socket after 3 s: src/node/ws.js CLOSE_MS).
        public const double KickCloseWaitMs = 3000;

        /// The phone's own pace (see the file's head): messages a second, and at once.
        public const double SendRate = 36;
        public const double SendBurst = 36;

        /// The peer's buffers: unread messages up to 1 MiB, Godot's defaults for the rest (what goes out is small).
        public const int InboundBytes = 1 << 20;
        public const int OutboundBytes = 65535;
        public const int MaxQueuedPackets = 4096;

        /// The close code this phone sends when it closes (Close, Leave): RFC 6455's normal closure.
        public const int CloseNormal = 1000;
        /// The room's host restarting (RFC 6455's "service restart"): the phones come back with their tickets.
        public const int CloseRestart = 1012;
        /// The close code a peer reports when no close frame came (Godot's -1).
        public const int CloseNone = -1;

        /// The url's path before the room id (the hosts' route), and the room id's longest.
        public const string MatchPath = "/v1/match/";
        public const int MaxRoomId = 64;
        /// The only host ws:// (no TLS) may go to, and only while AllowLocalWs is set.
        public const string LocalHost = "127.0.0.1";

        // ------------------------------------------------------------------------------------- state

        readonly INetFactory net;
        readonly MatchRoomMessage message = new MatchRoomMessage();

        // the frames the phone sends, made once (an INPUT's by its count)
        byte[] hello = new byte[0];
        readonly byte[] ping = new byte[MatchProtocol.PingBytes];
        readonly byte[] pong = new byte[MatchProtocol.PingBytes];
        readonly byte[] ready = new byte[MatchProtocol.ReadyBytes];
        readonly byte[] pick = new byte[MatchProtocol.PickBytes];
        readonly byte[] take = new byte[MatchProtocol.TakeBytes];
        readonly byte[] drop = new byte[MatchProtocol.DropBytes];
        readonly byte[] leave = new byte[MatchProtocol.LeaveBytes];
        readonly byte[][] inputs = new byte[MatchProtocol.MaxInputTicks + 1][];

        IWebSocketPeer peer;
        MatchSocketState state;
        MatchSocketEnd end;
        MatchKick kick;
        bool kickRead, kickFromClose, helloSent, firstWord, welcomed, resultRead, leaveSent, timedOut;
        int closeCode;
        string closeReason = "";
        double now, connectAt, openedAt, heardAt, kickAt;
        double tokens, tokenAt;

        /// The socket's peers come from `net` (the game's INetFactory; the tests' LoopbackNet).
        public MatchSocket(INetFactory net)
        {
            this.net = net ?? throw new ArgumentNullException(nameof(net));
            for (int n = 1; n <= MatchProtocol.MaxInputTicks; n++) inputs[n] = new byte[MatchProtocol.InputBytes(n)];
            MatchCodec.WriteLeave(leave);
        }

        // ------------------------------------------------------------------------------------- what it says

        public MatchSocketState State => state;
        public MatchSocketEnd End => end;
        public bool IsOpen => state == MatchSocketState.Open;

        /// The room's KICK: read, or from the close code (End Kicked); None otherwise.
        public MatchKick Kick => kick;
        /// The KICK was read as a message (else it came from the close code, or there was none).
        public bool KickRead => kickRead;

        /// The peer's close code when the socket ended (-1: no close frame; this phone's own on Close and Leave; 0 before
        /// the end), and the reason text that came with it.
        public int CloseCode => closeCode;
        public string CloseReason => closeReason;
        /// The socket was cut here for silence or for taking too long (End Dropped or Unreachable).
        public bool TimedOut => timedOut;

        /// HELLO went out on this socket (it holds the ticket until then).
        public bool HelloSent => helloSent;
        /// Something of the ticket is still here (HELLO's bytes, until HELLO went or the socket ended).
        public bool HoldsTicket => hello.Length > 0 && hello[0] != 0;
        /// A WELCOME, and a RESULT, were read on this socket.
        public bool Welcomed => welcomed;
        public bool ResultRead => resultRead;
        /// LEAVE went out (Leave).
        public bool LeaveSent => leaveSent;

        /// The phone's messages may go (open, HELLO sent, no KICK read).
        public bool CanSend => state == MatchSocketState.Open && helloSent && !kickRead;

        /// When (the phone's ms) this socket was made, opened, and last heard from (any message, even one refused).
        public double ConnectedAt => connectAt;
        public double OpenedAt => openedAt;
        public double HeardAt => heardAt;

        /// The message Read gave (until the next Read).
        public MatchRoomMessage Message => message;
        /// The message Read gave is the KICK the close code said, not a message read (see the file's head).
        public bool MessageFromClose { get; private set; }

        /// ws:// to 127.0.0.1 allowed (the tests' rooms, STEP 4's local referee). Never set in the game.
        public bool AllowLocalWs { get; set; }

        /// The peer's error when Connect said PeerRefused (Godot's Error code).
        public int PeerError { get; private set; }

        // counts, for the tests and the budgets (STEP 4d); never the ticket
        public int Connects { get; private set; }
        public int Opens { get; private set; }
        public long Received { get; private set; }
        public long BytesDown { get; private set; }
        /// Room messages that did not decode (MatchCodec.DecodeRoom: malformed, an unknown type, another protocol):
        /// dropped, never given to Read's caller. The last one's reason.
        public long RefusedMessages { get; private set; }
        public MatchDecodeError LastRefusal { get; private set; }
        public long PingsAnswered { get; private set; }
        public long Sent { get; private set; }
        public long BytesUp { get; private set; }
        /// Messages the phone's pace held back (SendRate): an honest session never.
        public long SendsRefused { get; private set; }
        /// Messages not sent because the socket could not take them (not open, a KICK read, the peer's error).
        public long SendsFailed { get; private set; }
        /// INPUTs the packer gave that are not an INPUT's layout: never sent (a BAD_MESSAGE bans).
        public long InputsRefused { get; private set; }
        /// A KICK was read and the close code said another reason (the KICK read decides).
        public int KickMismatches { get; private set; }

        // ------------------------------------------------------------------------------------- the url

        /// The url a match socket may go to (see the file's head): what wa-api's src/match.js wsUrl makes, wss://, or
        /// ws:// to 127.0.0.1 when allowLocalWs.
        public static bool IsMatchUrl(string url, bool allowLocalWs)
        {
            if (url == null) return false;
            int at;
            bool tls;
            if (HasAt(url, 0, "wss://", true))
            {
                tls = true;
                at = 6;
            }
            else if (allowLocalWs && HasAt(url, 0, "ws://", true))
            {
                tls = false;
                at = 5;
            }
            else return false;
            int host = at;
            while (at < url.Length && IsHostChar(url[at])) at++;
            if (at == host) return false;
            if (!tls && (at - host != LocalHost.Length || !HasAt(url, host, LocalHost, false))) return false;
            if (at < url.Length && url[at] == ':')
            {
                at++;
                int digits = at, port = 0;
                while (at < url.Length && at - digits < 5 && url[at] >= '0' && url[at] <= '9')
                {
                    port = port * 10 + (url[at] - '0');
                    at++;
                }
                if (at == digits || port < 1 || port > 65535) return false;
            }
            if (!HasAt(url, at, MatchPath, false)) return false;
            at += MatchPath.Length;
            int id = at;
            while (at < url.Length && IsRoomIdChar(url[at])) at++;
            return at - id >= 1 && at - id <= MaxRoomId && at == url.Length;
        }

        static bool HasAt(string s, int at, string what, bool ignoreCase)
        {
            if (s.Length - at < what.Length) return false;
            for (int i = 0; i < what.Length; i++)
            {
                char c = s[at + i];
                if (ignoreCase && c >= 'A' && c <= 'Z') c = (char)(c + ('a' - 'A'));
                if (c != what[i]) return false;
            }
            return true;
        }

        static bool IsHostChar(char c) =>
            (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '.' || c == '-';

        static bool IsRoomIdChar(char c) =>
            (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-';

        // ------------------------------------------------------------------------------------- the socket

        /// A new socket to the room at `url` with `ticket` (see the file's head). Ok: connecting, HELLO goes when it opens.
        public MatchConnect Connect(string url, string ticket, double nowMs)
        {
            if (state == MatchSocketState.Connecting || state == MatchSocketState.Open) return MatchConnect.Busy;
            if (!IsMatchUrl(url, AllowLocalWs)) return MatchConnect.BadUrl;
            if (!MatchCodec.IsTicket(ticket)) return MatchConnect.BadTicket;
            IWebSocketPeer p = net.NewWebSocket() ?? throw new InvalidOperationException("the INetFactory made no WebSocket");
            p.SupportedProtocols = Array.Empty<string>();
            p.HeartbeatInterval = 0;
            p.InboundBufferSize = InboundBytes;
            p.OutboundBufferSize = OutboundBytes;
            p.MaxQueuedPackets = MaxQueuedPackets;
            int error = p.ConnectToUrl(url);
            if (error != 0)
            {
                PeerError = error;
                return MatchConnect.PeerRefused;
            }
            PeerError = 0;
            Array.Clear(hello, 0, hello.Length);
            int size = MatchProtocol.HelloBytes(ticket.Length);
            if (hello.Length != size) hello = new byte[size];
            MatchCodec.WriteHello(hello, ticket);
            peer = p;
            state = MatchSocketState.Connecting;
            end = MatchSocketEnd.None;
            kick = MatchKick.None;
            kickRead = kickFromClose = helloSent = firstWord = welcomed = resultRead = leaveSent = timedOut = false;
            closeCode = 0;
            closeReason = "";
            MessageFromClose = false;
            message.Clear();
            now = connectAt = openedAt = heardAt = kickAt = nowMs;
            tokens = SendBurst;
            tokenAt = nowMs;
            Connects++;
            return MatchConnect.Ok;
        }

        /// First in each frame: the peer's news (open: HELLO goes; closed: the socket ends), and the cuts (see the file's
        /// head). Nothing happens without a socket.
        public void Poll(double nowMs)
        {
            IWebSocketPeer p = peer;
            if (p == null) return;
            now = nowMs;
            p.Poll();
            WsState ws = p.GetReadyState();
            if (state == MatchSocketState.Connecting)
            {
                if (ws == WsState.Open)
                {
                    state = MatchSocketState.Open;
                    openedAt = heardAt = nowMs;
                    Opens++;
                    SendHello();
                    if (peer == null) return;
                }
                else if (ws == WsState.Closed)
                {
                    Ended(p.GetCloseCode(), p.GetCloseReason(), false);
                    return;
                }
                else if (nowMs - connectAt >= ConnectWaitMs)
                {
                    Cut(MatchSocketEnd.Unreachable, true);
                    return;
                }
                else return;
            }
            if (ws == WsState.Closed)
            {
                Ended(p.GetCloseCode(), p.GetCloseReason(), true);
                return;
            }
            if (p.GetAvailablePacketCount() > 0) heardAt = nowMs;     // the room spoke (read in this frame's Reads)
            if (kickRead && nowMs - kickAt >= KickCloseWaitMs) Cut(MatchSocketEnd.Kicked, false);
            else if (!firstWord && nowMs - openedAt >= FirstWordWaitMs) Cut(MatchSocketEnd.Dropped, true);
            else if (firstWord && nowMs - heardAt >= SilentMs) Cut(MatchSocketEnd.Dropped, true);
        }

        /// The next message of the room's into Message: true while there is one (call it until false, each frame, after
        /// Poll). The room's PING is answered with its PONG here, at once, and given too. A message that does not decode
        /// is dropped (RefusedMessages). After a kick that came only as the close code, that KICK is the last message.
        public bool Read()
        {
            MessageFromClose = false;
            if (kickFromClose)
            {
                kickFromClose = false;
                message.Clear();
                message.Type = RoomMsg.Kick;
                message.Reason = (byte)kick;
                MessageFromClose = true;
                return true;
            }
            IWebSocketPeer p = peer;
            if (p == null || state != MatchSocketState.Open) return false;
            while (p.GetAvailablePacketCount() > 0)
            {
                byte[] bytes = p.GetPacket() ?? Array.Empty<byte>();
                Received++;
                BytesDown += bytes.Length;
                heardAt = now;
                MatchDecodeError error = MatchCodec.DecodeRoom(bytes, message);
                if (error != MatchDecodeError.None)
                {
                    RefusedMessages++;
                    LastRefusal = error;
                    continue;
                }
                switch (message.Type)
                {
                    case RoomMsg.Ping:
                        MatchCodec.WritePong(pong, message.Time);
                        if (Send(pong)) PingsAnswered++;
                        break;
                    case RoomMsg.Kick:
                        firstWord = true;
                        if (!kickRead)
                        {
                            kickRead = true;
                            kick = (MatchKick)message.Reason;
                            kickAt = now;
                        }
                        break;
                    case RoomMsg.Welcome:
                        firstWord = true;
                        welcomed = true;
                        break;
                    case RoomMsg.Result:
                        resultRead = true;
                        break;
                }
                return true;
            }
            return false;
        }

        /// PING 0x03 with the clock's phone_time (MatchClock.TryPing). False when it did not go (CanSend, the pace).
        public bool SendPing(uint phoneTime)
        {
            MatchCodec.WritePing(ping, phoneTime);
            return Send(ping);
        }

        /// READY 0x06 (the LOBBY phase).
        public bool SendReady(bool isReady)
        {
            MatchCodec.WriteReady(ready, isReady);
            return Send(ready);
        }

        /// PICK 0x05: the weapon index picked (the PREP).
        public bool SendPick(byte gun)
        {
            MatchCodec.WritePick(pick, gun);
            return Send(pick);
        }

        /// TAKE 0x08: the thing on the ground with this number (the big map).
        public bool SendTake(ushort thing)
        {
            MatchCodec.WriteTake(take, thing);
            return Send(take);
        }

        /// DROP 0x09: one of these put down (the big map).
        public bool SendDrop(MatchDrop what)
        {
            MatchCodec.WriteDrop(drop, what);
            return Send(drop);
        }

        /// The packer's INPUT 0x02 (IMatchInputSink), sent as one frame when it is an INPUT's layout: type 0x02, a count
        /// of 1 .. 8 and exactly 11 + 10 x count bytes (else InputsRefused: never sent).
        public void SendInput(ReadOnlySpan<byte> input) => TrySendInput(input);

        /// SendInput, saying whether it went.
        public bool TrySendInput(ReadOnlySpan<byte> input)
        {
            int count = input.Length >= MatchProtocol.InputHeadBytes ? input[1] : 0;
            if (input.Length < MatchProtocol.InputHeadBytes || input[0] != ClientMsg.Input || count < 1
                || count > MatchProtocol.MaxInputTicks || input.Length != MatchProtocol.InputBytes(count))
            {
                InputsRefused++;
                return false;
            }
            byte[] frame = inputs[count];
            input.CopyTo(frame);
            return Send(frame);
        }

        /// Leaving for good: LEAVE 0x07 (no reconnect; in a match it counts as a quit), then the socket closes here
        /// (End Closed). The room ends the slot (KICK LEFT on its side). The phone's pace never holds LEAVE back.
        public void Leave()
        {
            if (CanSend && Send(leave, false)) leaveSent = true;
            Close();
        }

        /// Closes the socket here, with a normal close the room hears; nothing more is read or sent on it. End Closed, or
        /// Kicked when the room's KICK was read (its close had not come yet).
        public void Close()
        {
            IWebSocketPeer p = peer;
            if (p == null) return;
            p.Close(CloseNormal, "");
            Finish(kickRead ? MatchSocketEnd.Kicked : MatchSocketEnd.Closed, CloseNormal, "");
        }

        public override string ToString() =>
            "MatchSocket " + state.ToString() + (end != MatchSocketEnd.None ? " " + end.ToString() : "")
            + (kick != MatchKick.None ? " kick " + kick.ToString() : "");

        // ------------------------------------------------------------------------------------- inside

        void SendHello()
        {
            if (peer.Send(hello) == 0)
            {
                helloSent = true;
                Sent++;
                BytesUp += hello.Length;
                tokens -= 1;
                Array.Clear(hello, 0, hello.Length);
            }
            else Cut(MatchSocketEnd.Dropped, false);    // (an open peer takes 1 KB: Godot's buffers are 64 KB)
        }

        bool Send(byte[] frame, bool paced = true)
        {
            if (!CanSend)
            {
                SendsFailed++;
                return false;
            }
            tokens = Math.Min(SendBurst, tokens + (now - tokenAt) * SendRate / 1000);
            tokenAt = now;
            if (paced && tokens < 1)
            {
                SendsRefused++;
                return false;
            }
            if (peer.Send(frame) != 0)
            {
                SendsFailed++;
                return false;
            }
            tokens -= 1;
            Sent++;
            BytesUp += frame.Length;
            return true;
        }

        /// The peer closed (its code and reason): how the socket ended (see the file's head).
        void Ended(int code, string reason, bool wasOpen)
        {
            MatchKick byCode = MatchProtocol.KickOfCloseCode(code);
            MatchSocketEnd how;
            if (kickRead)
            {
                how = MatchSocketEnd.Kicked;
                if (byCode != MatchKick.None && byCode != kick) KickMismatches++;
            }
            else if (byCode != MatchKick.None)
            {
                how = MatchSocketEnd.Kicked;
                kick = byCode;
                kickFromClose = true;
            }
            else if (code == CloseNormal) how = MatchSocketEnd.Over;
            else if (code == CloseRestart) how = MatchSocketEnd.Restart;
            else how = wasOpen || code != CloseNone ? MatchSocketEnd.Dropped : MatchSocketEnd.Unreachable;
            Finish(how, code, reason);
        }

        /// Cut here: the link dropped at once, no close handshake (see the file's head); timeout: for silence or for
        /// taking too long.
        void Cut(MatchSocketEnd how, bool timeout)
        {
            timedOut = timeout;
            peer.Close(CloseNone, "");
            Finish(how, CloseNone, "");
        }

        void Finish(MatchSocketEnd how, int code, string reason)
        {
            state = MatchSocketState.Closed;
            end = how;
            closeCode = code;
            closeReason = reason ?? "";
            peer = null;
            Array.Clear(hello, 0, hello.Length);
        }
    }
}
