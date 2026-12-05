// The crypto goldens: Goldens/Crypto (outside Assets), made by Goldens/Crypto/make_crypto.gd with Godot 4.7.2
// at the pin 19eeff1. Finds the folder (walking up from the test's folder: the project folder in Unity, the
// test's bin folder under dotnet), reads the TEST KEY files (their first line, "TEST KEY FOR GOLDENS ONLY",
// is not part of the key) and the cases of crypto_cases.txt (a kind, then name=value fields, tab-separated).
// Every suite that reads them is [Category("Golden")]: core's IL2CPP golden runner (PLAN 3.6) runs those on the
// phone, with the Goldens folder unpacked into its current directory or a folder above it (where Dir looks).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;

namespace WolfArena.Core.Crypto.Tests
{
    /// <summary>One line of crypto_cases.txt.</summary>
    internal sealed class GoldenCase
    {
        internal string Kind;
        internal readonly Dictionary<string, string> Fields = new Dictionary<string, string>(StringComparer.Ordinal);

        internal string Name => Get("name") ?? "";

        internal string Get(string field) => Fields.TryGetValue(field, out string value) ? value : null;

        internal bool Has(string field) => Fields.ContainsKey(field);

        public override string ToString() => Kind + " \"" + Name + "\"";
    }

    internal static class CryptoGoldens
    {
        internal const string KeyHead = "TEST KEY FOR GOLDENS ONLY\n";
        internal const string Pin = "19eeff1";
        internal static readonly int[] KeyNumbers = { 1, 2, 3 };

        static string dir;
        static List<GoldenCase> cases;

        /// <summary>The Goldens/Crypto folder.</summary>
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
                        string crypto = Path.Combine(at, "Goldens", "Crypto");
                        if (File.Exists(Path.Combine(crypto, "crypto_cases.txt")))
                            return dir = crypto;
                    }
                }
                Assert.Fail("no Goldens/Crypto/crypto_cases.txt above the test's folder");
                return null;
            }
        }

        internal static string Number(int n) => n.ToString(CultureInfo.InvariantCulture);

        /// <summary>A golden key's text (key&lt;n&gt;_private, key&lt;n&gt;_public): its file after the TEST KEY line.</summary>
        internal static string KeyText(string name) => Encoding.UTF8.GetString(KeyFileBytes(name + ".txt"));

        /// <summary>A golden key file's bytes after its TEST KEY line (key&lt;n&gt;_saved_file.txt: what
        /// CryptoKey.save wrote).</summary>
        internal static byte[] KeyFileBytes(string file)
        {
            byte[] all = File.ReadAllBytes(Path.Combine(Dir, file));
            byte[] head = Encoding.ASCII.GetBytes(KeyHead);
            Assert.That(all.Length, Is.GreaterThan(head.Length), file);
            for (int i = 0; i < head.Length; i++)
                Assert.That(all[i], Is.EqualTo(head[i]), file + " does not start with the TEST KEY line");
            var key = new byte[all.Length - head.Length];
            Buffer.BlockCopy(all, head.Length, key, 0, key.Length);
            return key;
        }

        /// <summary>Every case of a kind ("key", "text", "der", ...), in the file's order.</summary>
        internal static List<GoldenCase> Cases(string kind)
        {
            if (cases == null)
            {
                var all = new List<GoldenCase>();
                string text = Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(Dir, "crypto_cases.txt")));
                foreach (string line in text.Split('\n'))
                {
                    if (line.Length == 0 || line[0] == '#')
                        continue;
                    string[] parts = line.Split('\t');
                    var c = new GoldenCase { Kind = parts[0] };
                    for (int i = 1; i < parts.Length; i++)
                    {
                        int at = parts[i].IndexOf('=');
                        c.Fields[parts[i].Substring(0, at)] = parts[i].Substring(at + 1);
                    }
                    all.Add(c);
                }
                cases = all;
            }
            var found = new List<GoldenCase>();
            foreach (GoldenCase c in cases)
            {
                if (c.Kind == kind)
                    found.Add(c);
            }
            Assert.That(found, Is.Not.Empty, "no \"" + kind + "\" case in crypto_cases.txt");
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

        /// <summary>A case's text field (text_hex, ...) as the text Godot had.</summary>
        internal static string TextOf(GoldenCase c, string hexField) => Encoding.UTF8.GetString(Hex(c.Get(hexField)));

        /// <summary>The text a case says Godot wrote again: by name (key&lt;n&gt;_public, key&lt;n&gt;_private),
        /// "input" (the text loaded), "empty" (""), or in the field's _hex twin. Null when the case has neither.</summary>
        internal static string Expected(GoldenCase c, string field, string input)
        {
            string named = c.Get(field);
            if (named == null)
                return c.Has(field + "_hex") ? TextOf(c, field + "_hex") : null;
            if (named == "empty")
                return "";
            if (named == "input")
                return input;
            if (named.StartsWith("key", StringComparison.Ordinal))
                return KeyText(named);
            Assert.Fail(c + ": unknown text name " + named);
            return null;
        }

        /// <summary>Fails with every failure listed (a suite of golden cases reports all of them at once).</summary>
        internal static void AssertNone(List<string> failures, int cases)
        {
            Assert.That(failures, Is.Empty, Number(failures.Count) + " of " + Number(cases) + " cases differ from Godot:\n"
                + string.Join("\n", failures));
        }
    }
}
