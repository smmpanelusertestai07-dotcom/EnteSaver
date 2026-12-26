// Relay lane, tests only: the services Cloud uses, set by hand (Godot's Time, user://, print and push_error,
// DeviceRestore, the scene tree, WebSocketPeer.new() and the Server autoload). In the relay tests' own namespace:
// the social lane's tests share this assembly and keep their fakes in theirs.
using System;
using System.Collections.Generic;
using System.Text;
using WolfArena.Core;

namespace WolfArena.Net.Protocol.Tests.Relay
{
    /// Time.get_ticks_usec / get_unix_time_from_system as the test sets them.
    internal sealed class FakeClock : IClock
    {
        public long TicksUs { get; set; }
        public double UnixTime { get; set; } = 1764950400.0;     // 5 Dec 2025, 16:00 UTC: any fixed time will do
        public long TicksMs => TicksUs / 1000;
        public long UnixMs => (long)(UnixTime * 1000.0);
    }

    /// print / push_warning / push_error, kept in order as "print: ...", "warn: ...", "error: ...".
    internal sealed class RecordingLog : ILog
    {
        public readonly List<string> Lines = new List<string>();
        public void Print(string line) => Lines.Add("print: " + line);
        public void Warn(string line) => Lines.Add("warn: " + line);
        public void Error(string line) => Lines.Add("error: " + line);

        /// The lines that start with `start` (after their "print: " / "warn: " / "error: ").
        public List<string> Starting(string start)
        {
            var found = new List<string>();
            foreach (string l in Lines)
            {
                if (l.Substring(l.IndexOf(": ", StringComparison.Ordinal) + 2).StartsWith(start, StringComparison.Ordinal))
                    found.Add(l);
            }
            return found;
        }
    }

    /// user:// in memory. ReadBytes gives a copy; WriteBytes keeps a copy (as a disk would). FailWrite and FailRead
    /// make those calls fail for a path, FailRename a rename from it; CutWrite keeps only the first half of what is
    /// written to a path and says it worked (a write cut short that nobody noticed). Ops lists every call that
    /// changes a file, in order: "write <path>", "rename <from> <to>", "remove <path>".
    internal sealed class MemoryFileStore : IFileStore
    {
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

        public readonly SortedDictionary<string, byte[]> Files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        public readonly HashSet<string> FailWrite = new HashSet<string>(StringComparer.Ordinal);
        public readonly HashSet<string> FailRead = new HashSet<string>(StringComparer.Ordinal);
        public readonly HashSet<string> FailRename = new HashSet<string>(StringComparer.Ordinal);
        public readonly HashSet<string> CutWrite = new HashSet<string>(StringComparer.Ordinal);
        public readonly List<string> Ops = new List<string>();

        public string Root => "memory";
        public string Abs(string userPath) => Root + "/" + Name(userPath);
        public bool Exists(string userPath) => Files.ContainsKey(userPath);

        public string ReadText(string userPath)
        {
            byte[] b = ReadBytes(userPath);
            return b == null ? null : Utf8.GetString(b);
        }

        public byte[] ReadBytes(string userPath) =>
            !FailRead.Contains(userPath) && Files.TryGetValue(userPath, out byte[] b) ? (byte[])b.Clone() : null;

        public bool WriteText(string userPath, string text) => WriteBytes(userPath, Utf8.GetBytes(text));

        public bool WriteBytes(string userPath, byte[] data)
        {
            Ops.Add("write " + userPath);
            if (FailWrite.Contains(userPath))
                return false;
            byte[] kept = (byte[])data.Clone();
            if (CutWrite.Contains(userPath))
                Array.Resize(ref kept, kept.Length / 2);
            Files[userPath] = kept;
            return true;
        }

        public bool Rename(string fromUserPath, string toUserPath)
        {
            Ops.Add("rename " + fromUserPath + " " + toUserPath);
            if (FailRename.Contains(fromUserPath) || !Files.TryGetValue(fromUserPath, out byte[] b))
                return false;
            Files.Remove(fromUserPath);
            Files[toUserPath] = b;
            return true;
        }

        public bool Remove(string userPath)
        {
            Ops.Add("remove " + userPath);
            return Files.Remove(userPath);
        }

        public string[] List(string userDirPath)
        {
            string dir = userDirPath.EndsWith("/", StringComparison.Ordinal) ? userDirPath : userDirPath + "/";
            var names = new List<string>();
            foreach (string p in Files.Keys)
            {
                if (p.StartsWith(dir, StringComparison.Ordinal) && p.IndexOf('/', dir.Length) < 0)
                    names.Add(p.Substring(dir.Length));
            }
            return names.ToArray();
        }

        /// The paths that start with `start`, in ordinal order.
        public List<string> PathsStarting(string start)
        {
            var found = new List<string>();
            foreach (string p in Files.Keys)
            {
                if (p.StartsWith(start, StringComparison.Ordinal))
                    found.Add(p);
            }
            return found;
        }

        static string Name(string userPath) =>
            userPath.StartsWith("user://", StringComparison.Ordinal) ? userPath.Substring(7) : userPath;
    }

    /// DeviceRestore as Cloud's identity sees it (IRestoreLink): busy() as the test sets it, take_copy() gives Copy
    /// once. Calls lists what Cloud called, in order ("busy" is not listed: Cloud asks it every frame).
    internal sealed class FakeRestoreLink : IRestoreLink
    {
        public bool BusyNow;
        public GDict Copy = new GDict();
        public readonly List<string> Calls = new List<string>();
        public ICloudLink LookupBy;
        public GDict AppliedFields, AppliedProfile;
        public bool AppliedLook;
        public string SettledId;
        public GDict SettledCopy;
        public int Ticks;

        public bool Enabled() => true;
        public bool Busy() => BusyNow;

        public void BeginLookup(ICloudLink cloud)
        {
            Calls.Add("begin_lookup");
            LookupBy = cloud;
        }

        public GDict TakeCopy()
        {
            Calls.Add("take_copy");
            GDict f = Copy;
            Copy = new GDict();
            return f;
        }

        public void Apply(GDict fields, GDict profile, bool look = true)
        {
            Calls.Add("apply");
            AppliedFields = fields;
            AppliedProfile = profile;
            AppliedLook = look;
        }

        public void Settled(string id, GDict copy = null)
        {
            Calls.Add("settled");
            SettledId = id;
            SettledCopy = copy;
        }

        public void Tick(double delta, ICloudLink cloud) => Ticks++;
        public void Stop() => Calls.Add("stop");
        public void Reset() => Calls.Add("reset");
        public void Forget(ICloudLink cloud, Action<bool> done) => Calls.Add("forget");
        public void SendOwed() => Calls.Add("send_owed");
        public List<string> GoneIds() => new List<string>();
    }

    /// The scene on screen (get_tree().current_scene), and the lobby loads asked for (Game.goto_lobby).
    internal sealed class FakeSceneFlow : ISceneFlow
    {
        public string Current { get; set; } = SceneNames.Lobby;
        public int LobbyLoads;
        public void GotoLogin() { }
        public void GotoLobby() => LobbyLoads++;
        public void GotoArena() { }
        public void GotoHudEditor() { }
    }

    /// Godot's WebSocketPeer as a test scripts it, frame by frame: the test sets State (what get_ready_state gives
    /// after the next poll), queues what the relay sends (Arrive: each one WebSocket message, read by get_packet in
    /// order), what connect_to_url gives (ConnectResult: 0 is OK, 1 FAILED) and what a closed socket reports
    /// (CloseCode, CloseReason; -1 and "" until a close frame came, as Godot's; HandshakeStatus: the request itself was
    /// refused with it). It keeps what Cloud set (the URL, the protocols, the buffer sizes, the heartbeat, the lines its
    /// request brought: Brought), every message Cloud sent, and its polls and closes. Before
    /// connect_to_url its settings are Godot's defaults and its state is STATE_CLOSED; connect_to_url that works
    /// leaves STATE_CONNECTING, close() STATE_CLOSING (Godot's: CLOSED comes with a later poll).
    internal sealed class FakeWebSocketPeer : IWebSocketPeer
    {
        public string[] SupportedProtocols { get; set; } = new string[0];
        public string[] HandshakeHeaders { get; set; } = new string[0];
        public double HeartbeatInterval { get; set; }
        public int InboundBufferSize { get; set; } = 65535;
        public int OutboundBufferSize { get; set; } = 65535;
        public int MaxQueuedPackets { get; set; } = 4096;

        public WsState State = WsState.Closed;
        public int ConnectResult;
        public int CloseCode = -1;
        public int HandshakeStatus;
        public string CloseReason = "";
        public string Url;
        public string[] Brought;
        public int Connects, Polls, Closes;
        public readonly List<byte[]> Sent = new List<byte[]>();
        readonly Queue<byte[]> incoming = new Queue<byte[]>();

        /// What the relay sends: one WebSocket message, read by a later get_packet.
        public void Arrive(byte[] message) => incoming.Enqueue((byte[])message.Clone());

        /// The messages not read yet.
        public int Waiting => incoming.Count;

        public int ConnectToUrl(string url)
        {
            Connects++;
            Url = url;
            Brought = (string[])HandshakeHeaders.Clone();
            if (ConnectResult == 0)
                State = WsState.Connecting;
            return ConnectResult;
        }

        public void Poll() => Polls++;
        public WsState GetReadyState() => State;
        public int GetAvailablePacketCount() => incoming.Count;
        public byte[] GetPacket() => incoming.Count > 0 ? incoming.Dequeue() : new byte[0];

        public int Send(byte[] data)
        {
            Sent.Add((byte[])data.Clone());
            return 0;
        }

        public int GetCurrentOutboundBufferedAmount() => 0;

        public void Close(int code = 1000, string reason = "")
        {
            Closes++;
            if (State != WsState.Closed)
                State = WsState.Closing;
        }

        public int GetCloseCode() => CloseCode;
        public string GetCloseReason() => CloseReason;
        public string GetSelectedProtocol() => State == WsState.Open ? "mqtt" : "";
        public int GetHandshakeStatus() => HandshakeStatus;

        /// The relay closes the link (a close frame with `code`, or -1: the network went away without one).
        public void ClosedBy(int code, string reason = "")
        {
            State = WsState.Closed;
            CloseCode = code;
            CloseReason = reason;
        }

        /// The request for the link is refused: answered with this HTTP status, and no link.
        public void RefusedWith(int status)
        {
            State = WsState.Closed;
            HandshakeStatus = status;
        }
    }

    /// WebSocketPeer.new(): every socket Cloud made, in order (Made); Next gives the ones a test prepared first
    /// (a socket whose connect_to_url fails, ...), else a new FakeWebSocketPeer. The relay's connection opens no
    /// UDP socket: NewUdp fails the test.
    internal sealed class FakeNetFactory : INetFactory
    {
        public readonly List<FakeWebSocketPeer> Made = new List<FakeWebSocketPeer>();
        public readonly Queue<FakeWebSocketPeer> Next = new Queue<FakeWebSocketPeer>();

        /// The socket made last (null: none yet).
        public FakeWebSocketPeer Last => Made.Count > 0 ? Made[Made.Count - 1] : null;

        public IWebSocketPeer NewWebSocket()
        {
            FakeWebSocketPeer ws = Next.Count > 0 ? Next.Dequeue() : new FakeWebSocketPeer();
            Made.Add(ws);
            return ws;
        }

        public IUdpPeer NewUdp() => throw new InvalidOperationException("the relay's connection opens no UDP socket");
    }

    /// The Server autoload as Cloud reads it (ServerApi: hello_ok, closed, account_blocked, full, server_offset), set
    /// by the test; Hellos counts the hellos Cloud asked for (Server.hello()); Why: why no account was made (NoAccountLine).
    internal sealed class FakeServerLink : IServerLink, INoAccountWhy
    {
        public string Why = "";
        public string NoAccountLine() => Why;
        public bool HelloOk { get; set; }
        public bool Closed { get; set; }
        public bool AccountBlocked { get; set; }
        public bool Full { get; set; }
        public long ServerOffset { get; set; }
        public int Hellos;
        public void Hello() => Hellos++;
    }
}
