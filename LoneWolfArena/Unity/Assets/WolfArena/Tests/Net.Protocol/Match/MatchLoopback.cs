// unet lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Match/MatchLoopback.cs. The tests' WebSocket for the match
// socket (MatchSocket), until the relay lane's UnityWebSocketPeer is merged (it is on ulane/relay, STEP 2e fb5bcb7), and the
// loopback it runs over: LoopbackNet is an INetFactory whose every NewWebSocket is a LoopbackPeer, and each ConnectToUrl
// gives the room's host (the test, or LoopbackRoom) a LoopbackLink: the other end of that one connection, in memory.
//
// LoopbackPeer is Godot's WebSocketPeer as core's IWebSocketPeer mirrors it, held to Godot 4.7.2's own answers that the
// relay lane recorded (Goldens/Relay/transport.txt on ulane/relay, make_transport.gd at the pin 19eeff1), the ones the match
// socket meets: the defaults (no subprotocol, heartbeat 0, buffers 65535, 4096 packets, CLOSED with code -1); connect
// while connecting or open is ERR_ALREADY_IN_USE (22) and a url that is not ws:// or wss:// (or none) ERR_INVALID_PARAMETER
// (31); send FAILED (1) unless OPEN and ERR_OUT_OF_MEMORY (6) over the outbound buffer; packets read only while OPEN; a close
// from the other side goes from OPEN straight to CLOSED with its code and reason, and what came with it or before it,
// unread, is gone (ws.remote_close); close() from OPEN is CLOSING until the other side answers (the host here answers at
// once with the same code, as the golden's server did: ws.local_close), from CONNECTING CLOSED at once with -1, close(-1)
// CLOSED at once; a link that breaks with no close frame is CLOSED with -1; a message over the inbound buffer closes it
// with 1009 (ws.big_message); a requested subprotocol the server does not pick fails the link. What the host does reaches
// the phone at its next Poll (as a real socket's news does: the network's thread queues it, poll() takes it), and what
// the phone sends reaches the host at once, a copy, binary (IWebSocketPeer has no text send). Public: the engine side's
// PlayMode tests (Tests/Game.Online, the session's) run the same loopback.
using System;
using System.Collections.Generic;
using System.Text;
using WolfArena.Core;

namespace WolfArena.Net.Protocol.Tests.Match
{
    /// The tests' INetFactory: every WebSocket a LoopbackPeer; each connection's other end in Links (and to Connected).
    public sealed class LoopbackNet : INetFactory
    {
        public readonly List<LoopbackLink> Links = new List<LoopbackLink>();
        /// The room's host: told of every new connection (the upgrade waits for its Accept).
        public Action<LoopbackLink> Connected;
        public int Peers;
        /// Not 0: every peer's ConnectToUrl answers this Godot error and makes no link (a url the peer refuses).
        public int ConnectError;

        public IWebSocketPeer NewWebSocket()
        {
            Peers++;
            return new LoopbackPeer(this);
        }

        public IUdpPeer NewUdp() => throw new NotSupportedException("the match socket uses no UDP");

        public LoopbackLink Last => Links.Count > 0 ? Links[Links.Count - 1] : null;

        internal void Add(LoopbackLink link)
        {
            Links.Add(link);
            Connected?.Invoke(link);
        }
    }

    /// One connection as the room's host has it: what the phone asked for and sent, and what the host does to it.
    public sealed class LoopbackLink
    {
        internal enum Kind { Opened, Message, Closed }

        internal struct News
        {
            public Kind Kind;
            public byte[] Data;
            public int Code;
            public string Text;
        }

        internal readonly Queue<News> ToPhone = new Queue<News>();
        readonly Queue<byte[]> fromPhone = new Queue<byte[]>();

        // what the phone asked for
        public string Url;
        public string[] Protocols, Headers;
        public double Heartbeat;
        public int Inbound, Outbound, MaxQueued;

        /// Every frame the phone sent on this link, in order (a copy each); Take gives them one by one too.
        public readonly List<byte[]> Sent = new List<byte[]>();
        /// The phone closed (Close with a code: its close frame) or cut (close(-1), no frame) the link.
        public bool PhoneClosed, PhoneCut;
        public int PhoneCloseCode = -2;
        public string PhoneCloseReason = "";
        /// The host answers the phone's close frame with the same code (as Godot's golden server did). False: it does not.
        public bool EchoClose = true;

        public bool Accepted, HostClosed;
        /// The line is dead both ways from now on (a phone gone from Wi-Fi to mobile data): what the host sends or closes
        /// never reaches the phone, and what the phone sent or closes never reaches the host.
        public bool Dead;
        /// The line to the phone stands still (one packet lost: TCP holds back all that came after it): what the host sends
        /// waits, and the phone reads all of it at once when the line goes on.
        public bool Stands;

        /// The phone's close as the host hears it: its close frame, or a cut's FIN (never on a dead line).
        public bool CloseHeard => !Dead && (PhoneClosed || PhoneCut);

        /// The upgrade answered (101): OPEN at the phone's next Poll, with this subprotocol ("": none).
        public void Accept(string protocol = "")
        {
            Accepted = true;
            ToPhone.Enqueue(new News { Kind = Kind.Opened, Text = protocol ?? "" });
        }

        /// No server, no TLS, or the upgrade refused (a 404, a 426): CLOSED with -1 at the phone's next Poll.
        public void Refuse() => Gone(-1, "");

        /// A binary frame to the phone (a copy).
        public void Send(byte[] frame)
        {
            if (!Dead) ToPhone.Enqueue(new News { Kind = Kind.Message, Data = (byte[])frame.Clone() });
        }

        /// A text frame (the room never sends one): the phone's get_packet gives its UTF-8 bytes, as Godot's does.
        public void SendText(string text)
        {
            if (!Dead) ToPhone.Enqueue(new News { Kind = Kind.Message, Data = Encoding.UTF8.GetBytes(text) });
        }

        /// The host's close frame with this code: the phone's peer goes CLOSED at its next Poll (what is unread is gone).
        public void Close(int code, string reason = "") => Gone(code, reason);

        /// The line breaks (no close frame): CLOSED with -1.
        public void Cut() => Gone(-1, "");

        void Gone(int code, string reason)
        {
            if (HostClosed) return;
            HostClosed = true;
            if (!Dead) ToPhone.Enqueue(new News { Kind = Kind.Closed, Code = code, Text = reason ?? "" });
        }

        /// The next frame the phone sent that the host has not taken yet.
        public bool Take(out byte[] frame)
        {
            if (Dead || fromPhone.Count == 0)
            {
                frame = null;
                return false;
            }
            frame = fromPhone.Dequeue();
            return true;
        }

        public int Waiting => fromPhone.Count;

        internal void FromPhone(byte[] copy)
        {
            Sent.Add(copy);
            fromPhone.Enqueue(copy);
        }

        internal void PhoneClose(int code, string reason)
        {
            if (code < 0)
            {
                PhoneCut = true;
                return;
            }
            PhoneClosed = true;
            PhoneCloseCode = code;
            PhoneCloseReason = reason ?? "";
            if (EchoClose) Gone(code, "");
        }
    }

    /// Godot's WebSocketPeer over a LoopbackLink (see the file's head).
    public sealed class LoopbackPeer : IWebSocketPeer
    {
        public const int OK = 0, FAILED = 1, ERR_OUT_OF_MEMORY = 6, ERR_ALREADY_IN_USE = 22, ERR_INVALID_PARAMETER = 31;

        readonly LoopbackNet net;
        readonly Queue<byte[]> packets = new Queue<byte[]>();
        WsState state = WsState.Closed;
        int closeCode = -1;
        string closeReason = "", selected = "";
        LoopbackLink link;

        public LoopbackPeer(LoopbackNet net) => this.net = net;

        public string[] SupportedProtocols { get; set; } = new string[0];
        public string[] HandshakeHeaders { get; set; } = new string[0];
        public double HeartbeatInterval { get; set; }
        public int InboundBufferSize { get; set; } = 65535;
        public int OutboundBufferSize { get; set; } = 65535;
        public int MaxQueuedPackets { get; set; } = 4096;

        public LoopbackLink Link => link;

        public int ConnectToUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return ERR_INVALID_PARAMETER;
            if (state == WsState.Connecting || state == WsState.Open) return ERR_ALREADY_IN_USE;
            if (net.ConnectError != OK) return net.ConnectError;
            int scheme = url.IndexOf("://", StringComparison.Ordinal);
            if (scheme >= 0)
            {
                // (Godot's parse_url lowers the scheme's case, as the relay's UnityWebSocketPeer.ParseUrl does)
                string s = url.Substring(0, scheme);
                if (!string.Equals(s, "ws", StringComparison.OrdinalIgnoreCase) && !string.Equals(s, "wss", StringComparison.OrdinalIgnoreCase))
                    return ERR_INVALID_PARAMETER;
            }
            string rest = scheme >= 0 ? url.Substring(scheme + 3) : url;
            if (rest.Length == 0 || rest[0] == '/' || rest[0] == ':') return ERR_INVALID_PARAMETER;
            link = new LoopbackLink
            {
                Url = url,
                Protocols = (string[])(SupportedProtocols ?? new string[0]).Clone(),
                Headers = (string[])(HandshakeHeaders ?? new string[0]).Clone(),
                Heartbeat = HeartbeatInterval,
                Inbound = InboundBufferSize,
                Outbound = OutboundBufferSize,
                MaxQueued = MaxQueuedPackets,
            };
            state = WsState.Connecting;
            closeCode = -1;
            closeReason = "";
            selected = "";
            packets.Clear();
            net.Add(link);
            return OK;
        }

        public void Poll()
        {
            LoopbackLink l = link;
            if (l == null) return;
            while (!l.Stands && l.ToPhone.Count > 0)
            {
                LoopbackLink.News n = l.ToPhone.Dequeue();
                switch (n.Kind)
                {
                    case LoopbackLink.Kind.Opened:
                        if (state != WsState.Connecting) break;
                        if (l.Protocols.Length > 0 && Array.IndexOf(l.Protocols, n.Text) < 0)
                        {
                            Finish(-1, "");                 // (Godot: "Requested sub-protocol(s) but received none.")
                            return;
                        }
                        state = WsState.Open;
                        selected = n.Text;
                        break;
                    case LoopbackLink.Kind.Message:
                        if (state != WsState.Open) break;   // (CLOSING: nothing is read any more)
                        if (n.Data.Length > InboundBufferSize)
                        {
                            l.PhoneClose(1009, "");         // (ws.big_message: the link closes with 1009)
                            Finish(1009, "");
                            return;
                        }
                        packets.Enqueue(n.Data);
                        break;
                    case LoopbackLink.Kind.Closed:
                        Finish(n.Code, n.Text);
                        return;
                }
            }
        }

        void Finish(int code, string reason)
        {
            state = WsState.Closed;
            closeCode = code;
            closeReason = reason ?? "";
            packets.Clear();
            link = null;
        }

        public WsState GetReadyState() => state;

        public int GetAvailablePacketCount() => state == WsState.Open ? packets.Count : 0;

        public byte[] GetPacket() => state == WsState.Open && packets.Count > 0 ? packets.Dequeue() : new byte[0];

        public int Send(byte[] data)
        {
            if (state != WsState.Open || link == null) return FAILED;
            data = data ?? new byte[0];
            if (data.Length > OutboundBufferSize) return ERR_OUT_OF_MEMORY;
            link.FromPhone((byte[])data.Clone());
            return OK;
        }

        public int GetCurrentOutboundBufferedAmount() => 0;

        public void Close(int code = 1000, string reason = "")
        {
            if (code < 0)
            {
                link?.PhoneClose(-1, "");
                state = WsState.Closed;             // (close(-1): at once; the code stays what it was)
                packets.Clear();
                link = null;
                return;
            }
            if (state == WsState.Open && link != null)
            {
                state = WsState.Closing;
                packets.Clear();
                link.PhoneClose(code, reason);
            }
            else if (state == WsState.Connecting)
            {
                link?.PhoneClose(-1, "");
                Finish(-1, "");
            }
        }

        public int GetCloseCode() => closeCode;

        public string GetCloseReason() => closeReason;

        public string GetSelectedProtocol() => selected;
        public int GetHandshakeStatus() => 0;
    }
}
