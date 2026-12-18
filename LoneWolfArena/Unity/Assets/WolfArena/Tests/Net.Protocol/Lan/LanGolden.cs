// The lan lane, STEP 1: the LAN golden (Goldens/Lan/lan.json, made by Goldens/Lan/make_lan.gd with the real Godot game
// at main b2353d6: what scripts/lan.gd gives for PLAY WITHOUT INTERNET's protocol), read by LanGoldenTests; and what the
// lane's tests share (a Lan on the test's fakes with a golden key, a connection that records what is put on it).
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

    /// A connection that keeps what is put on it (StreamPeerTCP.put_data).
    internal sealed class RecordingTcp : ITcpPeer
    {
        internal readonly List<byte[]> Put = new List<byte[]>();

        public int ConnectToHost(string host, int port) => 0;
        public void SetNoDelay(bool on) { }
        public int Poll() => 0;
        public TcpStatus GetStatus() => TcpStatus.Connected;
        public int PutData(byte[] data)
        {
            Put.Add((byte[])data.Clone());
            return 0;
        }
        public int GetAvailableBytes() => 0;
        public byte[] GetData(int bytes) => Array.Empty<byte>();
        public void DisconnectFromHost() { }
        public string GetConnectedHost() => "127.0.0.1";
    }
}
