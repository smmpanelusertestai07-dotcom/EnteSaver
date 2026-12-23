// Relay lane, tests only: what the Net tests (transports, NetHost, the relay end to end) set by hand: Godot's Time
// (a clock the test moves, or this machine's), user:// in memory, print, the Server autoload, DeviceRestore, sockets
// that only write down what they are asked (never a connection), the golden test keys (Goldens/Crypto) and THE
// TRANSPORT GOLDEN (Goldens/Relay/transport.txt, make_transport.gd: Godot's WebSocketPeer and PacketPeerUDP answers).
// The Net.Protocol tests have their own (Tests/Net.Protocol/Relay/RelayFakes.cs: internal to that assembly).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Net.Tests
{
    /// <summary>Time as the test sets it (TicksUs), the wall clock at a fixed time unless set.</summary>
    internal sealed class FakeClock : IClock
    {
        public long TicksUs { get; set; } = 1000L * 1000 * 1000;
        public double UnixTime { get; set; } = 1764950400.0;
        public long TicksMs => TicksUs / 1000;
        public long UnixMs => (long)(UnixTime * 1000.0);
    }

    /// <summary>This machine's clocks (the end-to-end tests: the mock relay holds the login to its own clock).</summary>
    internal sealed class MachineClock : IClock
    {
        readonly Stopwatch since = Stopwatch.StartNew();
        public long TicksUs => 1000L * 1000 * 1000 + since.ElapsedTicks * 1000000L / Stopwatch.Frequency;
        public long TicksMs => TicksUs / 1000;
        public double UnixTime => (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
        public long UnixMs => (long)(UnixTime * 1000.0);
    }

    /// <summary>print / push_warning / push_error, kept as "print: ...", "warn: ...", "error: ..." (thread-safe).</summary>
    internal sealed class RecordingLog : ILog
    {
        readonly List<string> lines = new List<string>();

        public void Print(string line) => Add("print: " + line);
        public void Warn(string line) => Add("warn: " + line);
        public void Error(string line) => Add("error: " + line);

        void Add(string l)
        {
            lock (lines)
                lines.Add(l);
        }

        internal List<string> Lines
        {
            get
            {
                lock (lines)
                    return new List<string>(lines);
            }
        }

        /// <summary>The lines that hold `part`.</summary>
        internal List<string> With(string part) => Lines.FindAll(l => l.IndexOf(part, StringComparison.Ordinal) >= 0);
    }

    /// <summary>user:// in memory (what a test puts there, and what the code writes).</summary>
    internal sealed class MemoryFileStore : IFileStore
    {
        internal readonly Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>(StringComparer.Ordinal);

        public string Root => "memory";
        public string Abs(string userPath) => Root + "/" + userPath.Substring("user://".Length);
        public bool Exists(string userPath) => Files.ContainsKey(userPath);
        public string ReadText(string userPath) => Files.TryGetValue(userPath, out byte[] b) ? Encoding.UTF8.GetString(b) : null;
        public byte[] ReadBytes(string userPath) => Files.TryGetValue(userPath, out byte[] b) ? (byte[])b.Clone() : null;
        public bool WriteText(string userPath, string text) => WriteBytes(userPath, Encoding.UTF8.GetBytes(text));

        public bool WriteBytes(string userPath, byte[] data)
        {
            Files[userPath] = (byte[])data.Clone();
            return true;
        }

        public bool Rename(string fromUserPath, string toUserPath)
        {
            if (!Files.TryGetValue(fromUserPath, out byte[] b))
                return false;
            Files.Remove(fromUserPath);
            Files[toUserPath] = b;
            return true;
        }

        public bool Remove(string userPath) => Files.Remove(userPath);

        public string[] List(string userDirPath)
        {
            var names = new List<string>();
            foreach (string k in Files.Keys)
                names.Add(k.Substring(k.LastIndexOf('/') + 1));
            return names.ToArray();
        }
    }

    /// <summary>The Server autoload's few words to Cloud (server_api.gd): the hello answered unless set otherwise.</summary>
    internal sealed class FakeServerLink : IServerLink
    {
        public bool HelloOk { get; set; } = true;
        public bool Closed { get; set; }
        public bool AccountBlocked { get; set; }
        public bool Full { get; set; }
        public long ServerOffset { get; set; }
        internal int Hellos;
        public void Hello() => Hellos++;
    }

    /// <summary>DeviceRestore as IRestoreLink, with nothing to look up (a test only checks who holds it).</summary>
    internal sealed class FakeRestoreLink : IRestoreLink
    {
        public bool Enabled() => false;
        public bool Busy() => false;
        public void BeginLookup(ICloudLink cloud) { }
        public GDict TakeCopy() => new GDict();
        public void Apply(GDict fields, GDict profile, bool look = true) { }
        public void Settled(string id, GDict copy = null) { }
        public void Tick(double delta, ICloudLink cloud) { }
        public void Stop() { }
        public void Reset() { }
        public void Forget(ICloudLink cloud, Action<bool> done) => done?.Invoke(false);
        public void SendOwed() { }
        public List<string> GoneIds() => new List<string>();
    }

    /// <summary>IHttp that never answers (a ServerApi made for a test sends nothing anywhere).</summary>
    internal sealed class SilentHttp : IHttp
    {
        public void Send(HttpReq req, Action<HttpResp> done) { }
    }

    /// <summary>Sockets that only write down what they are asked: every URL a socket was asked to connect to, in
    /// order. A WebSocket says OK and stays CONNECTING (nothing ever opens); a UDP socket sends nothing.</summary>
    internal sealed class RecordingNetFactory : INetFactory
    {
        internal readonly List<string> Urls = new List<string>();
        internal int Sockets;

        public IWebSocketPeer NewWebSocket()
        {
            Sockets++;
            return new RecordingSocket(this);
        }

        public IUdpPeer NewUdp() => new UnityUdpPeer();

        sealed class RecordingSocket : IWebSocketPeer
        {
            readonly RecordingNetFactory owner;
            WsState state = WsState.Closed;

            internal RecordingSocket(RecordingNetFactory owner) => this.owner = owner;

            public string[] SupportedProtocols { get; set; } = new string[0];
            public string[] HandshakeHeaders { get; set; } = new string[0];
            public double HeartbeatInterval { get; set; }
            public int InboundBufferSize { get; set; }
            public int OutboundBufferSize { get; set; }
            public int MaxQueuedPackets { get; set; }

            public int ConnectToUrl(string url)
            {
                owner.Urls.Add(url);
                state = WsState.Connecting;
                return 0;
            }

            public void Poll() { }
            public WsState GetReadyState() => state;
            public int GetAvailablePacketCount() => 0;
            public byte[] GetPacket() => new byte[0];
            public int Send(byte[] data) => 1;
            public int GetCurrentOutboundBufferedAmount() => 0;
            public void Close(int code = 1000, string reason = "") => state = WsState.Closed;
            public int GetCloseCode() => -1;
            public string GetCloseReason() => "";
            public string GetSelectedProtocol() => "";
            public int GetHandshakeStatus() => 0;
        }
    }

    /// <summary>The goldens under LoneWolfArena/Unity/Goldens, found by walking up from the test's folder.</summary>
    internal static class NetGolden
    {
        internal const string TestKeyLine = "TEST KEY FOR GOLDENS ONLY\n";

        static string dir;
        static Dictionary<string, string> transport;

        internal static string Dir
        {
            get
            {
                if (dir != null)
                    return dir;
                foreach (string start in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
                {
                    for (string at = start; !string.IsNullOrEmpty(at); at = Path.GetDirectoryName(at))
                    {
                        if (File.Exists(Path.Combine(at, "Goldens", "Relay", "transport.txt")))
                            return dir = Path.Combine(at, "Goldens");
                    }
                }
                Assert.Fail("no Goldens/Relay/transport.txt above the test's folder");
                return null;
            }
        }

        /// <summary>A case of transport.txt (make_transport.gd: what Godot 4.7.2 answered).</summary>
        internal static string Transport(string name)
        {
            if (transport == null)
            {
                var read = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (string line in File.ReadAllLines(Path.Combine(Dir, "Relay", "transport.txt"), Encoding.UTF8))
                {
                    if (line.Length == 0 || line[0] == '#')
                        continue;
                    int tab = line.IndexOf('\t');
                    read[line.Substring(0, tab)] = line.Substring(tab + 1);
                }
                transport = read;
            }
            Assert.That(transport.ContainsKey(name), Is.True, "transport.txt has no case " + name);
            return transport[name];
        }

        internal static int TransportInt(string name) => int.Parse(Transport(name), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);

        internal static bool TransportBool(string name) => Transport(name) == "true";

        /// <summary>The bytes of the key file CryptoKey.save wrote for golden test key n (Goldens/Crypto, after its TEST
        /// KEY line): what a Godot phone keeps as user://net_identity.key.</summary>
        internal static byte[] SavedKeyFile(int n)
        {
            string path = Path.Combine(Dir, "Crypto", "key" + n.ToString(CultureInfo.InvariantCulture) + "_saved_file.txt");
            byte[] all = File.ReadAllBytes(path);
            byte[] head = Encoding.ASCII.GetBytes(TestKeyLine);
            for (int i = 0; i < head.Length; i++)
                Assert.That(all[i], Is.EqualTo(head[i]), path + " starts with the TEST KEY line");
            var rest = new byte[all.Length - head.Length];
            Buffer.BlockCopy(all, head.Length, rest, 0, rest.Length);
            return rest;
        }

        /// <summary>Golden test key n's player id (crypto_cases.txt's "key" line: id=...).</summary>
        internal static string KeyId(int n)
        {
            foreach (string line in File.ReadAllLines(Path.Combine(Dir, "Crypto", "crypto_cases.txt"), Encoding.UTF8))
            {
                string[] f = line.Split('\t');
                if (f[0] != "key" || Array.IndexOf(f, "key=" + n.ToString(CultureInfo.InvariantCulture)) < 0)
                    continue;
                foreach (string x in f)
                {
                    if (x.StartsWith("id=", StringComparison.Ordinal))
                        return x.Substring(3);
                }
            }
            Assert.Fail("crypto_cases.txt has no key " + n);
            return null;
        }
    }
}
