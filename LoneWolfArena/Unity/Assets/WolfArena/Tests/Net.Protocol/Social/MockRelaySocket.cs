// Social lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Social/MockRelaySocket.cs (NUnit; dotnet and Unity).
// STEP 2e: the sockets of the two-phone tests (TwoPhonesOnTheMockRelayTests.cs): Godot's WebSocketPeer client as far as
// cloud.gd uses it (IWebSocketPeer: _connect, _process, _wire, stop_lobby at the pin 19eeff1), on
// System.Net.WebSockets.ClientWebSocket, for the Godot game's mock relay (tests/mqtt_mock.gd) on this machine only.
// Engine-free, so the two-phone tests run under dotnet and in Unity alike. The game's own transport is the relay lane's
// UnityWebSocketPeer (Scripts/Net/Transport, held to Godot 4.7.2's own answers by its goldens): it lives in WolfArena.Net,
// an engine assembly this engine-free test assembly cannot reference (AGENTS.txt ASSEMBLIES AND LAYERS), so these tests
// carry a small socket of their own, which keeps what they lean on:
// - everything the network does happens on worker tasks (connect, a receive loop, a send loop that keeps the order of
//   Send and Close); Poll() on the test's thread moves what they queued (the link opened, a whole message, the link
//   closed) into the state and the packets, so a state change and a packet are seen only in Poll, between frames, as
//   in Godot;
// - the subprotocols asked for (cloud.gd: "mqtt"), binary frames, one whole WebSocket message a packet;
// - Send fails (FAILED) unless OPEN; a close from the other side goes from OPEN straight to CLOSED with its code and
//   reason, and what was left to read is gone; Close() from OPEN is CLOSING until the other side answers (at most
//   CLOSE_LINGER_MS + CLOSE_WAIT_MS, then CLOSED with -1); from CONNECTING, or Close(-1), CLOSED at once; a link that
//   never opens, or breaks without a close frame, is CLOSED with -1.
// THE CLOSE, where this socket is not Godot's: Godot's peer puts its close frame on the wire at once, right behind the
// last message (cloud.gd's stop_lobby and forget_me's _flush close straight after it); this one holds it back until the
// other side closes the link itself, as the mock does once it reads a DISCONNECT, or CLOSE_LINGER_MS passes. The mock's
// WebSocket is Godot's WebSocketPeer, which drops what it has not read yet when a close frame comes in the same read:
// with the close at once, the mock never read a phone's last message (stop_lobby's bye, UNSUBSCRIBE and DISCONNECT,
// forget_me's deletes: none of them was in its LW_MOCK_LOG). The relay handles each message as its own event, one after
// the other, before the close (server/relay/src/hub.js webSocketMessage, webSocketClose), so held back the mock reads
// all a phone sent, as the relay does.
// THE FENCE: ConnectToUrl opens ws:// to 127.0.0.1 or localhost only (ERR_UNAUTHORIZED for any other URL, nothing
// opened). Behind the Cloud's own LIVE RELAY GATE (Cloud.Connection.cs, which the tests put in front of these sockets as
// RegisterNet does), no test of this lane can reach anything but this machine.
// NOT KEPT (no test leans on them): the heartbeat (no keep-alive frame is sent: the mock needs none, a test lasts
// seconds), inbound_buffer_size (a message of any size is read), wss://. outbound_buffer_size and max_queued_packets
// refuse a send over them (ERR_OUT_OF_MEMORY), as Godot's do.
// Every socket a test made is cut in its TearDown (MockRelaySockets.CutAll): no task stays running after a test.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;
using WolfArena.Core;

namespace WolfArena.Net.Protocol.Tests.Social
{
    /// The sockets the two-phone tests give their Clouds (behind LiveRelayGate): WebSockets to this machine only, and no
    /// UDP (the lobby uses the relay alone; the direct path is not ported: OWNER CHANGE).
    internal sealed class MockRelaySockets : INetFactory
    {
        readonly List<MockRelaySocket> made = new List<MockRelaySocket>();

        public IWebSocketPeer NewWebSocket()
        {
            var s = new MockRelaySocket();
            made.Add(s);
            return s;
        }

        public IUdpPeer NewUdp() => throw new InvalidOperationException("the two-phone tests open no UDP socket");

        /// How many WebSockets were made so far.
        internal int Made => made.Count;

        /// Cuts every link still open (a test's TearDown: nothing stays running).
        internal void CutAll()
        {
            foreach (MockRelaySocket s in made)
                s.Cut();
            made.Clear();
        }
    }

    /// Godot's WebSocketPeer client, as cloud.gd uses it, to this machine only (the top).
    internal sealed class MockRelaySocket : IWebSocketPeer
    {
        /// Godot's Error codes this class answers.
        internal const int OK = 0, FAILED = 1, ERR_UNAUTHORIZED = 4, ERR_OUT_OF_MEMORY = 6, ERR_ALREADY_IN_USE = 22,
            ERR_INVALID_PARAMETER = 31;

        /// How long a local close holds its close frame back for the other side to close the link first (THE CLOSE, the
        /// top), then how long it waits for the other side's answer to it before the link is cut.
        internal const int CLOSE_LINGER_MS = 1000, CLOSE_WAIT_MS = 5000;

        // Godot's defaults.
        public string[] SupportedProtocols { get; set; } = new string[0];
        public double HeartbeatInterval { get; set; }
        public int InboundBufferSize { get; set; } = 65535;
        public int OutboundBufferSize { get; set; } = 65535;
        public int MaxQueuedPackets { get; set; } = 4096;

        WsState state = WsState.Closed;
        int closeCode = -1;
        string closeReason = "";
        string selected = "";
        readonly Queue<byte[]> packets = new Queue<byte[]>();
        Link link;

        /// Whether a URL is one this socket opens: ws:// to 127.0.0.1 or localhost, no user name (THE FENCE, the top).
        internal static bool ThisMachine(string url) =>
            Uri.TryCreate(url ?? "", UriKind.Absolute, out Uri uri) && uri.Scheme == "ws" && uri.UserInfo == ""
            && (uri.Host == "127.0.0.1" || uri.Host == "localhost");

        public int ConnectToUrl(string url)
        {
            if (string.IsNullOrEmpty(url))
                return ERR_INVALID_PARAMETER;
            if (state == WsState.Connecting || state == WsState.Open)
                return ERR_ALREADY_IN_USE;
            if (!ThisMachine(url))
                return ERR_UNAUTHORIZED;
            Cut();                                   // (a link still closing: Godot's _clear() drops it)
            closeCode = -1;
            closeReason = "";
            selected = "";
            link = new Link(new Uri(url), (string[])(SupportedProtocols ?? new string[0]).Clone());
            state = WsState.Connecting;
            link.Start();
            return OK;
        }

        public void Poll()
        {
            Link l = link;
            if (l == null)
                return;
            while (l.Events.TryDequeue(out Event e))
            {
                switch (e.Kind)
                {
                    case EventKind.Opened:
                        if (state == WsState.Connecting)
                        {
                            state = WsState.Open;
                            selected = e.Text;
                        }
                        break;
                    case EventKind.Message:
                        if (state == WsState.Open)
                            packets.Enqueue(e.Data);
                        break;
                    case EventKind.Closed:
                        state = WsState.Closed;
                        closeCode = e.Code;
                        closeReason = e.Text;
                        packets.Clear();             // (what came with the close, or before it unread, is gone)
                        link = null;
                        return;
                }
            }
        }

        public WsState GetReadyState() => state;

        public int GetAvailablePacketCount() => state == WsState.Open ? packets.Count : 0;

        public byte[] GetPacket() => state == WsState.Open && packets.Count > 0 ? packets.Dequeue() : Array.Empty<byte>();

        public int Send(byte[] data)
        {
            Link l = link;
            if (state != WsState.Open || l == null)
                return FAILED;
            byte[] copy = (byte[])(data ?? Array.Empty<byte>()).Clone();
            return l.QueueData(copy, MaxQueuedPackets, OutboundBufferSize) ? OK : ERR_OUT_OF_MEMORY;
        }

        public int GetCurrentOutboundBufferedAmount() =>
            (state == WsState.Open || state == WsState.Closing) && link != null ? (int)link.OutBytes : 0;

        public void Close(int code = 1000, string reason = "")
        {
            if (code < 0 || state == WsState.Connecting)
            {
                Cut();                               // (close(-1), or before the link opened: CLOSED at once)
                state = WsState.Closed;
                packets.Clear();
                return;
            }
            if (state == WsState.Open && link != null)
            {
                link.QueueClose(code, reason ?? "");
                state = WsState.Closing;
            }
        }

        public int GetCloseCode() => closeCode;

        public string GetCloseReason() => closeReason;

        public string GetSelectedProtocol() => selected;

        /// The link (if any) is cut at once: its tasks end, nothing more is read or sent.
        internal void Cut()
        {
            link?.Cut();
            link = null;
            if (state != WsState.Closed)
                state = WsState.Closed;
        }

        // ---------------------------------------------------------------- the link's worker tasks

        enum EventKind { Opened, Message, Closed }

        sealed class Event
        {
            internal EventKind Kind;
            internal byte[] Data;
            internal int Code;
            internal string Text = "";
        }

        /// One connection: its ClientWebSocket and the tasks that run it. Nothing here touches the socket's state above:
        /// what happens is queued in Events for Poll.
        sealed class Link
        {
            internal readonly ConcurrentQueue<Event> Events = new ConcurrentQueue<Event>();
            readonly ConcurrentQueue<(byte[] data, int code, string reason)> outQ = new ConcurrentQueue<(byte[], int, string)>();
            readonly SemaphoreSlim outSignal = new SemaphoreSlim(0);
            readonly CancellationTokenSource cut = new CancellationTokenSource();
            readonly Uri uri;
            readonly string[] protocols;
            int closed;                              // 1 once the Closed event is queued (there is one)
            int outCount;
            long outBytes;

            internal Link(Uri uri, string[] protocols)
            {
                this.uri = uri;
                this.protocols = protocols;
            }

            internal long OutBytes => Interlocked.Read(ref outBytes);

            internal void Start() => Task.Run(Run);

            internal void Cut()
            {
                try
                {
                    cut.Cancel();
                }
                catch (ObjectDisposedException)
                {
                }
            }

            internal bool QueueData(byte[] data, int maxQueued, int outbound)
            {
                if (Volatile.Read(ref outCount) >= Math.Max(maxQueued, 1) || OutBytes + data.Length > Math.Max(outbound, 0))
                    return false;
                Interlocked.Increment(ref outCount);
                Interlocked.Add(ref outBytes, data.Length);
                outQ.Enqueue((data, 0, null));
                outSignal.Release();
                return true;
            }

            internal void QueueClose(int code, string reason)
            {
                outQ.Enqueue((null, code, reason));
                outSignal.Release();
            }

            void Closed(int code, string reason)
            {
                if (Interlocked.Exchange(ref closed, 1) == 0)
                    Events.Enqueue(new Event { Kind = EventKind.Closed, Code = code, Text = reason ?? "" });
            }

            async Task Run()
            {
                var ws = new ClientWebSocket();
                Task sending = null;
                try
                {
                    foreach (string p in protocols)
                        ws.Options.AddSubProtocol(p);
                    ws.Options.KeepAliveInterval = TimeSpan.Zero;     // (no keep-alive frames: the top)
                    await ws.ConnectAsync(uri, cut.Token).ConfigureAwait(false);
                    Events.Enqueue(new Event { Kind = EventKind.Opened, Text = ws.SubProtocol ?? "" });
                    sending = SendLoop(ws);
                    await ReceiveLoop(ws).ConfigureAwait(false);
                }
                catch (Exception)
                {
                    // (could not open, or broke: CLOSED with -1 below, unless a close came first)
                }
                finally
                {
                    Closed(-1, "");
                    Cut();                           // (the send loop ends with the link)
                    if (sending != null)
                    {
                        try
                        {
                            await sending.ConfigureAwait(false);
                        }
                        catch (Exception)
                        {
                            // (cancelled with the link: every task of the link is awaited, none left unobserved)
                        }
                    }
                    ws.Dispose();
                }
            }

            /// Reads whole messages until the link closes: a close frame from the other side (answered, if this side's
            /// own was not sent yet) ends it with its code and reason.
            async Task ReceiveLoop(ClientWebSocket ws)
            {
                var buffer = new byte[16 * 1024];
                var message = new MemoryStream();
                while (true)
                {
                    WebSocketReceiveResult r = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), cut.Token).ConfigureAwait(false);
                    if (r.MessageType == WebSocketMessageType.Close)
                    {
                        int code = ws.CloseStatus.HasValue ? (int)ws.CloseStatus.Value : -1;
                        string reason = ws.CloseStatusDescription ?? "";
                        if (ws.State == WebSocketState.CloseReceived)
                        {
                            try
                            {
                                await ws.CloseOutputAsync(ws.CloseStatus ?? WebSocketCloseStatus.NormalClosure, reason, cut.Token)
                                    .ConfigureAwait(false);     // (Godot's peer echoes the close it got)
                            }
                            catch (Exception)
                            {
                                // (the other side went at once: the close it sent still stands)
                            }
                        }
                        Closed(code, reason);
                        return;
                    }
                    message.Write(buffer, 0, r.Count);
                    if (r.EndOfMessage)
                    {
                        Events.Enqueue(new Event { Kind = EventKind.Message, Data = message.ToArray() });
                        message.SetLength(0);
                    }
                }
            }

            /// Sends what Send and Close queued, in their order; after this side's close frame it waits CLOSE_WAIT_MS at
            /// most for the other side's answer (the receive loop), then cuts the link.
            async Task SendLoop(ClientWebSocket ws)
            {
                while (true)
                {
                    await outSignal.WaitAsync(cut.Token).ConfigureAwait(false);
                    if (!outQ.TryDequeue(out (byte[] data, int code, string reason) o))
                        continue;
                    if (o.data != null)
                    {
                        await ws.SendAsync(new ArraySegment<byte>(o.data), WebSocketMessageType.Binary, true, cut.Token).ConfigureAwait(false);
                        Interlocked.Decrement(ref outCount);
                        Interlocked.Add(ref outBytes, -o.data.Length);
                        continue;
                    }
                    await ws.CloseOutputAsync((WebSocketCloseStatus)o.code, o.reason, cut.Token).ConfigureAwait(false);
                    cut.CancelAfter(CLOSE_WAIT_MS);
                    return;
                }
            }
        }
    }
}
