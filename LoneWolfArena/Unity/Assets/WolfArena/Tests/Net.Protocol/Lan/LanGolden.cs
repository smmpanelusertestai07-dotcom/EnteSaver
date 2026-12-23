// The lan lane, STEP 1: the LAN golden (Goldens/Lan/lan.json, made by Goldens/Lan/make_lan.gd with the real Godot game
// at main a404eb58: what scripts/lan.gd and lobby_lan.gd give for PLAY WITHOUT INTERNET's protocol), read by
// LanGoldenTests; and what the lane's tests share (a Lan on the test's fakes with a golden key, a connection that records
// what is put on it). Beside it Goldens/Lan/lan_main.json (make_lan_main.gd, the same main), the golden of what comes
// from the network: read_json, _numbers_tame, the seek's random number and is_seek.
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
        /// The main commit both goldens were made at (Tools/ported_from/lan.txt, gap_lan_page.txt).
        internal const string Main = "a404eb58";

        /// lan.gd's, lobby_lan.gd's and lan_unit_check.gd's last commits at that main.
        internal const string LanGdCommit = "c75d9989";
        internal const string LobbyLanGdCommit = "99d87503";
        internal const string LanCheckCommit = "3c6a4cf0";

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
                Assert.That(d.Get("main"), Is.EqualTo(Main), "lan_main.json was made at main " + Main);
                return quiet = d;
            }
        }

        internal static GDict QuietSection(string name) => (GDict)Quiet[name];

        internal static List<object> QuietRows(string name) => (List<object>)Quiet[name];

        /// A JSON list of texts, as a list.
        internal static List<string> TextsOf(object list)
        {
            var found = new List<string>();
            foreach (object s in (List<object>)list)
                found.Add((string)s);
            return found;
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
