// The lan lane, STEP 1: the LAN golden (Goldens/Lan/lan.json, made by Goldens/Lan/make_lan.gd with the real Godot game
// at main b2353d6: what scripts/lan.gd gives for PLAY WITHOUT INTERNET's protocol), read by LanGoldenTests; and what the
// lane's tests share (a Lan on the test's fakes with a golden key, a connection that records what is put on it).
// The 21 Dec LAN fixes: Goldens/Lan/lan_main.json (make_lan_main.gd with the real Godot game at main a685a805), the
// golden of what the port took from that main (read_json, _numbers_tame, the seek's random number and is_seek).
// The test keys are Goldens/Crypto's (RelayGolden.KeyText: TEST KEYS FOR GOLDENS ONLY): key1 the host's, key2 the
// guest's, key3 a third phone's.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Core.Rules;
using WolfArena.Net.Protocol.Tests.Relay;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.LanPlay
{
    internal static class LanGolden
    {
        /// The main commit lan.json was made at (Tools/ported_from/lan.txt).
        internal const string Main = "b2353d6";

        /// lan.gd's last commit at that main.
        internal const string LanGdCommit = "65f9cbc";

        static string dir;
        static GDict data;

        /// The Goldens/Lan folder.
        internal static string Dir
        {
            get
            {
                if (dir != null)
                    return dir;
                foreach (string start in new[]
                         { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
                {
                    for (string at = start; !string.IsNullOrEmpty(at); at = Path.GetDirectoryName(at))
                    {
                        string lan = Path.Combine(at, "Goldens", "Lan");
                        if (File.Exists(Path.Combine(lan, "lan.json")))
                            return dir = lan;
                    }
                }
                Assert.Fail("no Goldens/Lan/lan.json above the test's folder");
                return null;
            }
        }

        /// lan.json as Godot's JSON reads it (numbers are doubles, arrays List<object>), its main checked.
        internal static GDict Data
        {
            get
            {
                if (data != null)
                    return data;
                var d = GodotJson.ParseString(File.ReadAllText(Path.Combine(Dir, "lan.json"), Encoding.UTF8)) as GDict;
                Assert.That(d, Is.Not.Null, "lan.json is a JSON object");
                Assert.That(d.Get("main"), Is.EqualTo(Main), "lan.json was made at main " + Main);
                return data = d;
            }
        }

        internal static GDict Section(string name) => (GDict)Data[name];

        internal static List<object> Rows(string name) => (List<object>)Data[name];

        /// The main commit lan_main.json was made at (main's quiet reader and seek: Tools/ported_from/lan.txt).
        internal const string QuietMain = "a685a805";

        /// lan.gd's (and lan_unit_check.gd's) last commit at that main.
        internal const string QuietLanGdCommit = "e8ae0d74";

        static GDict quiet;

        /// lan_main.json as Godot's JSON reads it, its main checked.
        internal static GDict Quiet
        {
            get
            {
                if (quiet != null)
                    return quiet;
                var d = GodotJson.ParseString(File.ReadAllText(Path.Combine(Dir, "lan_main.json"), Encoding.UTF8)) as GDict;
                Assert.That(d, Is.Not.Null, "lan_main.json is a JSON object");
                Assert.That(d.Get("main"), Is.EqualTo(QuietMain), "lan_main.json was made at main " + QuietMain);
                return quiet = d;
            }
        }

        internal static GDict QuietSection(string name) => (GDict)Quiet[name];

        internal static List<object> QuietRows(string name) => (List<object>)Quiet[name];

        /// lan_main.json's answer of read_json for a datagram of lan.json ("read_beacon/<name>", "check_pair/<name>",
        /// "is_seek/<name>"), its bytes checked to be that row's.
        internal static string QuietRead(string name, byte[] bytes)
        {
            foreach (List<object> r in QuietRows("read_json"))
            {
                if (GV.Str(r[0]) != name)
                    continue;
                Assert.That(GV.Str(r[1]), Is.EqualTo(Hex(bytes)), name + ": lan_main.json read lan.json's bytes");
                return GV.Str(r[2]);
            }
            Assert.Fail("lan_main.json has no read_json row " + name);
            return null;
        }

        /// A golden test key (key1_private, ...), loaded.
        internal static CryptoKey Key(string name)
        {
            var key = new CryptoKey();
            Assert.That(key.LoadFromString(RelayGolden.KeyText(name)), Is.EqualTo(CryptoKey.OK), name);
            return key;
        }

        internal static byte[] Hex(object hex) => GStr.HexDecode(GV.Str(hex));

        internal static string Hex(byte[] b) => GStr.HexEncode(b);

        /// The UTF-8 of a dictionary's JSON (what a phone sends as a datagram or a frame).
        internal static byte[] Bytes(GDict d) => GStr.Utf8(GodotJson.Stringify(d));

        /// A Lan as Game.lan_service() makes it (Ready()), on the test's services, with a golden key (null: none) and no
        /// online Cloud.
        internal static Lan NewLan(IClock clock, IFileStore files, GameState game, ILog log, string key)
        {
            var lan = new Lan(null, clock, files, game, null, log, null);
            lan.Ready();
            if (key != null)
                lan.Cloud.UseKey(Key(key));
            return lan;
        }

        /// Whether SaveTables knows an outfit main has (main's blaze, phantom and strike came after its first table).
        internal static bool OutfitKnown(string id) => SaveTables.BundleInfoId(id) == id;
    }

    /// A connection that keeps what is put on it (StreamPeerTCP.put_partial_data: each call's bytes), taking `Takes`
    /// bytes more (int.MaxValue: all; 0: a phone that stopped reading); Closed once disconnect_from_host was called.
    internal sealed class RecordingTcp : ITcpPeer
    {
        internal readonly List<byte[]> Put = new List<byte[]>();
        internal int Takes = int.MaxValue;
        internal bool Closed;

        public int ConnectToHost(string host, int port) => 0;
        public void SetNoDelay(bool on) { }
        public int Poll() => 0;
        public TcpStatus GetStatus() => TcpStatus.Connected;
        public int PutPartialData(byte[] data, int offset, out int sent)
        {
            sent = Math.Min(data.Length - offset, Takes);
            if (sent <= 0)
            {
                sent = 0;
                return 0;
            }
            var part = new byte[sent];
            Buffer.BlockCopy(data, offset, part, 0, sent);
            Put.Add(part);
            if (Takes != int.MaxValue)
                Takes -= sent;
            return 0;
        }
        public int GetAvailableBytes() => 0;
        public byte[] GetData(int bytes) => Array.Empty<byte>();
        public void DisconnectFromHost() => Closed = true;
        public string GetConnectedHost() => "127.0.0.1";
    }
}
