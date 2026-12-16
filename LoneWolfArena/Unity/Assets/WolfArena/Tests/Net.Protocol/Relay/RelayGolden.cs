// Relay lane, tests only: the relay goldens, LoneWolfArena/Unity/Goldens/Relay (outside Assets: never imported,
// never shipped), made by the real Godot 4.7.2 from the game's own scripts at the pin 19eeff1 (PLAN 3.5) with
// the make_*.gd scripts kept beside them. Finds the folder by walking up from the test's folder (the project
// folder in Unity, the test's bin folder under dotnet) and reads cloud_fields.txt (make_cloud_fields.gd: every
// signal, const, var and static var of scripts/cloud.gd, one per line, tab-separated name=value fields).
// Also the crypto goldens beside it (Goldens/Crypto, make_crypto.gd: Godot's test keys, the key files
// CryptoKey.save wrote for them and the cases of crypto_cases.txt), which the identity tests hold Cloud to, and
// the REVERSE golden's folder Goldens/Relay/from_unity (PLAN 2.5g: what the Unity code wrote, and what Godot
// read of it: read_from_unity.gd). And the connection golden relay_login.txt (make_relay_login.gd: the relay's
// login and the connection's rules as cloud.gd gives them), with THE NODE CHECK's files in from_unity (PLAN 7 kind
// 8: the logins the Unity code made, and what the relay's own code said of them: check_relay_login.mjs). And the
// MQTT golden relay_mqtt.txt (make_relay_mqtt.gd: the packets, the pace, _flush and _parse runs, the topic rule and
// NetPing as Godot gives them), with THE NODE CHECK's session files in from_unity (check_relay_mqtt.mjs). And the
// session file golden session_file.txt (make_session_file.gd: user://match_resume.bin as cloud.gd writes it, and what
// its load_resume and try_resume make of it and of files that must not read). And the room golden room_crypto.txt
// (make_room_crypto.gd: the packets cloud.gd's _seal makes and what its _unseal opens them to, and what its
// end_session does on a phone in each state it tells apart).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;
using WolfArena.Core.Crypto;

namespace WolfArena.Net.Protocol.Tests.Relay
{
    /// One declaration of cloud.gd: its kind ("signal", "const", "var", "static") and its fields (line, name, args,
    /// type, class, elem, getter, value).
    internal sealed class CloudDecl
    {
        internal string Kind;
        internal readonly Dictionary<string, string> Fields = new Dictionary<string, string>(StringComparer.Ordinal);

        internal string Name => Get("name");
        internal int Line => int.Parse(Get("line"), NumberStyles.None, CultureInfo.InvariantCulture);
        internal string Type => Get("type");
        internal string Value => Get("value");

        internal string Get(string field) => Fields.TryGetValue(field, out string v) ? v : null;

        public override string ToString() => Kind + " " + Name + " (cloud.gd " + Get("line") + ")";
    }

    /// One line of a golden case file (crypto_cases.txt, from_unity/read_by_godot.txt): its kind, then name=value
    /// fields.
    internal sealed class GoldenLine
    {
        internal string Kind;
        internal readonly Dictionary<string, string> Fields = new Dictionary<string, string>(StringComparer.Ordinal);

        internal string Get(string field) => Fields.TryGetValue(field, out string v) ? v : null;
        internal bool Has(string field) => Fields.ContainsKey(field);

        public override string ToString() => Kind + " \"" + (Get("name") ?? Get("key") ?? "") + "\"";
    }

    internal static class RelayGolden
    {
        /// The Godot commit the goldens were made from (PLAN 0.1).
        internal const string Pin = "19eeff1";

        static string dir;
        static List<CloudDecl> decls;

        /// The Goldens/Relay folder.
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
                        string relay = Path.Combine(at, "Goldens", "Relay");
                        if (File.Exists(Path.Combine(relay, "cloud_fields.txt")))
                            return dir = relay;
                    }
                }
                Assert.Fail("no Goldens/Relay/cloud_fields.txt above the test's folder");
                return null;
            }
        }

        /// Every declaration of cloud.gd in the file's order (cloud.gd's), and the header's pin checked.
        internal static List<CloudDecl> CloudDecls()
        {
            if (decls != null)
                return decls;
            var list = new List<CloudDecl>();
            bool pinned = false;
            foreach (string line in File.ReadAllText(Path.Combine(Dir, "cloud_fields.txt")).Split('\n'))
            {
                if (line.Length == 0)
                    continue;
                if (line.StartsWith("#", StringComparison.Ordinal))
                {
                    pinned |= line.Contains("at the Godot pin " + Pin + " ");
                    continue;
                }
                string[] parts = line.Split('\t');
                var d = new CloudDecl { Kind = parts[0] };
                for (int i = 1; i < parts.Length; i++)
                {
                    int at = parts[i].IndexOf('=');
                    Assert.That(at, Is.GreaterThan(0), "cloud_fields.txt: a field without '=': " + line);
                    d.Fields.Add(parts[i].Substring(0, at), parts[i].Substring(at + 1));
                }
                list.Add(d);
            }
            Assert.That(pinned, Is.True, "cloud_fields.txt was not made at the pin " + Pin);
            return decls = list;
        }

        // ---------------------------------------------------------------- the crypto goldens (Goldens/Crypto)

        /// The first line of every golden key file: TEST KEY FOR GOLDENS ONLY (not part of the key).
        internal const string TestKeyLine = "TEST KEY FOR GOLDENS ONLY\n";

        static List<GoldenLine> cryptoCases;

        /// The Goldens/Crypto folder (beside Goldens/Relay).
        internal static string CryptoDir => Path.Combine(Path.GetDirectoryName(Dir), "Crypto");

        /// A golden test key's text (key1_private, key2_public, ...): its file after the TEST KEY line.
        internal static string KeyText(string name) => Encoding.UTF8.GetString(AfterTestKeyLine(Path.Combine(CryptoDir, name + ".txt")));

        /// The bytes CryptoKey.save wrote for golden key n (key<n>_saved_file.txt after its TEST KEY line): what
        /// _settle_identity saves as net_identity.key.
        internal static byte[] SavedKeyFile(int n) => AfterTestKeyLine(Path.Combine(CryptoDir, "key" + Number(n) + "_saved_file.txt"));

        /// A file's bytes after its first line, which must be the TEST KEY line.
        internal static byte[] AfterTestKeyLine(string path)
        {
            byte[] all = File.ReadAllBytes(path);
            byte[] head = Encoding.ASCII.GetBytes(TestKeyLine);
            Assert.That(all.Length, Is.GreaterThan(head.Length), path);
            for (int i = 0; i < head.Length; i++)
                Assert.That(all[i], Is.EqualTo(head[i]), Path.GetFileName(path) + " does not start with the TEST KEY line");
            var rest = new byte[all.Length - head.Length];
            Buffer.BlockCopy(all, head.Length, rest, 0, rest.Length);
            return rest;
        }

        /// Every case of a kind in crypto_cases.txt ("key", "text", "sign", ...), in the file's order (at least one).
        internal static List<GoldenLine> CryptoCases(string kind)
        {
            cryptoCases ??= ReadLines(Path.Combine(CryptoDir, "crypto_cases.txt"));
            return OfKind(cryptoCases, kind, "crypto_cases.txt");
        }

        /// Golden key n (key<n>_private), or its public key only (key<n>_public), loaded as the identity loads a key.
        internal static CryptoKey Key(int n, bool publicOnly = false)
        {
            var key = new CryptoKey();
            string name = "key" + Number(n) + (publicOnly ? "_public" : "_private");
            Assert.That(key.LoadFromString(KeyText(name), publicOnly), Is.EqualTo(CryptoKey.OK), name + " loads");
            return key;
        }

        /// The "key" case of golden key n (its id, friend code, ...).
        internal static GoldenLine KeyCase(int n)
        {
            foreach (GoldenLine c in CryptoCases("key"))
            {
                if (c.Get("key") == Number(n))
                    return c;
            }
            Assert.Fail("no \"key\" case for key " + Number(n));
            return null;
        }

        // ---------------------------------------------------------------- the connection golden (relay_login.txt)

        static List<GoldenLine> loginCases;

        /// Every case of a kind in relay_login.txt ("relay_text", "retry_delay", ...: make_relay_login.gd's header), in
        /// the file's order (at least one), the header's pin checked.
        internal static List<GoldenLine> LoginCases(string kind)
        {
            if (loginCases == null)
            {
                string path = Path.Combine(Dir, "relay_login.txt");
                Assert.That(HeaderLines(path), Has.Some.Contains("at the Godot pin " + Pin + " "), "relay_login.txt was not made at the pin " + Pin);
                loginCases = ReadLines(path);
            }
            return OfKind(loginCases, kind, "relay_login.txt");
        }

        // ---------------------------------------------------------------- the MQTT golden (relay_mqtt.txt)

        static List<GoldenLine> mqttCases;

        /// Every case of a kind in relay_mqtt.txt ("packet", "step", "parse", ...: make_relay_mqtt.gd's header), in the
        /// file's order (at least one), the pin checked.
        internal static List<GoldenLine> MqttCases(string kind)
        {
            if (mqttCases == null)
            {
                string path = Path.Combine(Dir, "relay_mqtt.txt");
                Assert.That(HeaderLines(path), Has.Some.Contains("pin " + Pin + " "), "relay_mqtt.txt was not made at the pin " + Pin);
                mqttCases = ReadLines(path);
                Assert.That(OfKind(mqttCases, "meta", "relay_mqtt.txt")[0].Get("pin"), Is.EqualTo(Pin));
            }
            return OfKind(mqttCases, kind, "relay_mqtt.txt");
        }

        // ---------------------------------------------------------------- the session file golden (session_file.txt)

        static List<GoldenLine> sessionCases;

        /// Every case of a kind in session_file.txt ("meta", "path", "keys", "load", "late": make_session_file.gd's
        /// header), in the file's order (at least one), the pin checked.
        internal static List<GoldenLine> SessionCases(string kind)
        {
            if (sessionCases == null)
            {
                string path = Path.Combine(Dir, "session_file.txt");
                Assert.That(HeaderLines(path), Has.Some.Contains("at the Godot pin " + Pin + " "), "session_file.txt was not made at the pin " + Pin);
                sessionCases = ReadLines(path);
                Assert.That(OfKind(sessionCases, "meta", "session_file.txt")[0].Get("pin"), Is.EqualTo(Pin));
            }
            return OfKind(sessionCases, kind, "session_file.txt");
        }

        // ---------------------------------------------------------------- the room golden (room_crypto.txt)

        static List<GoldenLine> roomCases;

        /// Every case of a kind in room_crypto.txt ("meta", "seal", "end": make_room_crypto.gd's header), in the file's
        /// order (at least one), the pin checked.
        internal static List<GoldenLine> RoomCases(string kind)
        {
            if (roomCases == null)
            {
                string path = Path.Combine(Dir, "room_crypto.txt");
                Assert.That(HeaderLines(path), Has.Some.Contains("at the Godot pin " + Pin + " "), "room_crypto.txt was not made at the pin " + Pin);
                roomCases = ReadLines(path);
                Assert.That(OfKind(roomCases, "meta", "room_crypto.txt")[0].Get("pin"), Is.EqualTo(Pin));
            }
            return OfKind(roomCases, kind, "room_crypto.txt");
        }

        // ---------------------------------------------------------------- the voice golden (voice.txt)

        static List<GoldenLine> voiceCases;

        /// Every case of a kind in voice.txt ("const", "encode", "gate", "recv", ...: make_voice.gd's header), in the
        /// file's order (at least one), the pin checked.
        internal static List<GoldenLine> VoiceCases(string kind)
        {
            if (voiceCases == null)
            {
                string path = Path.Combine(Dir, "voice.txt");
                Assert.That(HeaderLines(path), Has.Some.Contains("at the Godot pin " + Pin), "voice.txt was not made at the pin " + Pin);
                voiceCases = ReadLines(path);
                Assert.That(OfKind(voiceCases, "meta", "voice.txt")[0].Get("pin"), Is.EqualTo(Pin));
            }
            return OfKind(voiceCases, kind, "voice.txt");
        }

        // ---------------------------------------------------------------- the reverse golden (Goldens/Relay/from_unity)

        /// Goldens/Relay/from_unity: the files the Unity code wrote, and what Godot read of them (read_by_godot.txt).
        internal static string FromUnityDir => Path.Combine(Dir, "from_unity");

        /// The key file a first run of Cloud.Identity saved (after the TEST KEY line): read_from_unity.gd's input.
        internal const string FromUnityKeyFile = "net_identity_key.txt";

        /// The cases of from_unity/read_by_godot.txt of a kind (read_from_unity.gd's lines).
        internal static List<GoldenLine> ReadByGodot(string kind) =>
            OfKind(ReadLines(Path.Combine(FromUnityDir, "read_by_godot.txt")), kind, "from_unity/read_by_godot.txt");

        /// THE NODE CHECK's input (PLAN 7 kind 8): the relay logins a frame of Cloud made with the golden test keys
        /// (CloudConnectionGoldenMaker), one "login" line each.
        internal const string FromUnityLoginFile = "relay_login.txt";

        /// ... and what the relay's own code said of each (check_relay_login.mjs), one "login" line each, in order.
        internal const string NodeLoginFile = "relay_login_node.txt";

        internal static List<GoldenLine> FromUnityLogins() =>
            OfKind(ReadLines(Path.Combine(FromUnityDir, FromUnityLoginFile)), "login", "from_unity/" + FromUnityLoginFile);

        internal static List<GoldenLine> NodeLogins() =>
            OfKind(ReadLines(Path.Combine(FromUnityDir, NodeLoginFile)), "login", "from_unity/" + NodeLoginFile);

        static List<GoldenLine> nodeSession;

        /// What the relay's own code made of THE NODE CHECK's session (from_unity/relay_session.txt, two phones of
        /// Cloud: CloudMqttSessionMaker), as check_relay_mqtt.mjs wrote it to from_unity/relay_session_node.txt: the
        /// lines of a kind ("session", "phone", "sent", "kept", "topic": its header), in order (at least one).
        internal static List<GoldenLine> NodeSession(string kind)
        {
            nodeSession ??= ReadLines(Path.Combine(FromUnityDir, "relay_session_node.txt"));
            return OfKind(nodeSession, kind, "from_unity/relay_session_node.txt");
        }

        // ---------------------------------------------------------------- shared

        internal static string Number(long n) => n.ToString(CultureInfo.InvariantCulture);

        /// A golden file's header: its "#" lines.
        internal static List<string> HeaderLines(string path)
        {
            var head = new List<string>();
            foreach (string line in Encoding.UTF8.GetString(File.ReadAllBytes(path)).Split('\n'))
            {
                if (line.StartsWith("#", StringComparison.Ordinal))
                    head.Add(line);
            }
            return head;
        }

        static List<GoldenLine> ReadLines(string path)
        {
            var all = new List<GoldenLine>();
            foreach (string line in Encoding.UTF8.GetString(File.ReadAllBytes(path)).Split('\n'))
            {
                if (line.Length == 0 || line[0] == '#')
                    continue;
                all.Add(Line(line, Path.GetFileName(path)));
            }
            return all;
        }

        /// One case line: its kind, then tab-separated name=value fields (`from` names it in a failure).
        internal static GoldenLine Line(string line, string from)
        {
            string[] parts = line.Split('\t');
            var c = new GoldenLine { Kind = parts[0] };
            for (int i = 1; i < parts.Length; i++)
            {
                int at = parts[i].IndexOf('=');
                Assert.That(at, Is.GreaterThan(0), from + ": a field without '=': " + line);
                c.Fields[parts[i].Substring(0, at)] = parts[i].Substring(at + 1);
            }
            return c;
        }

        static List<GoldenLine> OfKind(List<GoldenLine> lines, string kind, string file)
        {
            var found = new List<GoldenLine>();
            foreach (GoldenLine c in lines)
            {
                if (c.Kind == kind)
                    found.Add(c);
            }
            Assert.That(found, Is.Not.Empty, "no \"" + kind + "\" case in " + file);
            return found;
        }

        internal static byte[] Hex(string hex)
        {
            var bytes = new byte[hex.Length / 2];
            for (int i = 0; i < bytes.Length; i++)
                bytes[i] = byte.Parse(hex.Substring(2 * i, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return bytes;
        }

        internal static string HexOf(byte[] bytes)
        {
            var hex = new StringBuilder(bytes.Length * 2);
            foreach (byte b in bytes)
                hex.Append(b.ToString("x2", CultureInfo.InvariantCulture));
            return hex.ToString();
        }

        /// A case's *_hex field as the text Godot had (its UTF-8).
        internal static string TextOf(GoldenLine c, string hexField) => Encoding.UTF8.GetString(Hex(c.Get(hexField)));

        /// A case's whole-number field (Godot's int: "-5", "1796400000123").
        internal static long Long(GoldenLine c, string field)
        {
            string v = c.Get(field);
            Assert.That(v, Is.Not.Null, c + " has no " + field);
            return long.Parse(v, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        }

        /// A case's bool field ("true" / "false", as Godot writes a bool).
        internal static bool Bool(GoldenLine c, string field)
        {
            string v = c.Get(field);
            Assert.That(v, Is.EqualTo("true").Or.EqualTo("false"), c + ": " + field);
            return v == "true";
        }

        /// A case's float field (Godot's float text: "0.25", "-1.0").
        internal static double Double(GoldenLine c, string field)
        {
            string v = c.Get(field);
            Assert.That(v, Is.Not.Null, c + " has no " + field);
            return double.Parse(v, NumberStyles.Float, CultureInfo.InvariantCulture);
        }
    }
}
