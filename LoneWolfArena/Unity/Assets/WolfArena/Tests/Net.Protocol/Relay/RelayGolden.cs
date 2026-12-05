// Relay lane, tests only: the relay goldens, LoneWolfArena/Unity/Goldens/Relay (outside Assets: never imported,
// never shipped), made by the real Godot 4.7.2 from the game's own scripts at the pin 19eeff1 (PLAN 3.5) with
// the make_*.gd scripts kept beside them. Finds the folder by walking up from the test's folder (the project
// folder in Unity, the test's bin folder under dotnet) and reads cloud_fields.txt (make_cloud_fields.gd: every
// signal, const, var and static var of scripts/cloud.gd, one per line, tab-separated name=value fields).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using NUnit.Framework;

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
    }
}
