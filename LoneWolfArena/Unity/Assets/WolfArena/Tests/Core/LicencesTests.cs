// Licences.txt against the code (PLAN 5: whoever adds a part made by others adds its entry in the same commit).
// Every third-party part of WolfArena.Core's Godot runtime (GodotNotices.Parts) is in Licences.txt with its
// licence and every copyright line; every licence and every copyright holder a Scripts/Core or Scripts/Core.Rules
// header names is one of those parts' (so a file ported with a new licence or a new holder fails here until
// GodotNotices.cs and Licences.txt have it); the Unicode License v3 and the Tcl licence the notice prints are whole; and every folder of
// pictures that ships is in an entry (ours too: it says how they were made).
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace WolfArena.Core.Tests
{
    [TestFixture]
    public sealed class LicencesTests
    {
        // Assets/WolfArena: found from the test assembly's folder (dotnet) or the current one (Unity: the project
        // folder) by walking up, as Goldens finds Goldens/Core.
        static string WolfArenaFolder()
        {
            var starts = new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory(), AppContext.BaseDirectory };
            foreach (string start in starts)
            {
                if (string.IsNullOrEmpty(start)) continue;
                for (var dir = new DirectoryInfo(start); dir != null; dir = dir.Parent)
                {
                    string candidate = Path.Combine(dir.FullName, "Assets", "WolfArena");
                    if (File.Exists(Path.Combine(candidate, "Licences.txt"))) return candidate;
                }
            }
#if UNITY_5_3_OR_NEWER && !UNITY_EDITOR
            Assert.Ignore("a player has no Assets folder: Licences.txt is checked in the Editor and under dotnet");
#endif
            throw new FileNotFoundException("Assets/WolfArena/Licences.txt is not above the test folder or the current folder");
        }

        // One space for every run of white space, so a wrapped line reads as one.
        static string Flat(string text) => Regex.Replace(text, @"\s+", " ").Trim();

        static string LicencesTxt() => Flat(File.ReadAllText(Path.Combine(WolfArenaFolder(), "Licences.txt"), Encoding.UTF8));

        // A source file's leading comment, its "//" taken off, as one line.
        static string Header(string path)
        {
            var sb = new StringBuilder();
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                string t = line.TrimStart();
                if (!t.StartsWith("//", StringComparison.Ordinal)) break;
                sb.Append(t.Substring(2)).Append(' ');
            }
            return Flat(sb.ToString());
        }

        static IEnumerable<string> CoreSources()
        {
            string scripts = Path.Combine(WolfArenaFolder(), "Scripts");
            foreach (string area in new[] { "Core", "Core.Rules" })
            {
                string dir = Path.Combine(scripts, area);
                if (!Directory.Exists(dir)) continue;
                foreach (string path in Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories))
                {
                    if (Path.GetFileName(path) == "GodotNotices.cs") continue;
                    yield return path;
                }
            }
        }

        // The holders named in the parts' copyright lines: "Copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur"
        // gives "Juan Linietsky" and "Ariel Manzur" ("Inc." and other short words are left out).
        static List<string> Holders()
        {
            var holders = new List<string>();
            foreach (GodotNotices.Part part in GodotNotices.Parts)
            {
                foreach (string line in part.Copyright)
                {
                    string rest = Regex.Replace(line, @"^Copyright\s*(\(c\))?\s*([0-9]{4}(-([0-9]{4}|present))?)?\s*", "");
                    foreach (string name in rest.Split(new[] { ',', '(', ')' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        string n = name.Trim();
                        if (n.Length >= 6) holders.Add(n);
                    }
                }
            }
            return holders;
        }

        // The licence names a header can give, each matched as a word: a header naming one must have a part whose
        // licence names it too.
        static readonly string[] LicenceWords =
        {
            "MIT", "Expat", "Apache", "BSD", "Tcl", "Unicode License", "GPL", "LGPL", "MPL", "zlib", "Boost", "CC0",
            "CC-BY", "OFL", "ISC", "Unlicense", "public domain",
        };

        // Whether `text` has the word, not only its letters inside another one.
        static bool Names(string text, string word) => Regex.IsMatch(text, @"(?<![A-Za-z])" + Regex.Escape(word) + @"(?![A-Za-z])");

        [Test]
        public void EveryGodotRuntimePartIsInLicencesTxt()
        {
            string licences = LicencesTxt();
            Assert.That(GodotNotices.Parts.Length, Is.GreaterThan(0));
            foreach (GodotNotices.Part part in GodotNotices.Parts)
            {
                Assert.That(licences.Contains(Flat(part.Licence)), part.Name + ": Licences.txt does not name its licence " + part.Licence);
                foreach (string line in part.Copyright)
                {
                    Assert.That(licences.Contains(Flat(line)), part.Name + ": Licences.txt does not have its copyright line \"" + line + "\"");
                }
                foreach (string file in part.Files.Split(' '))
                {
                    if (!file.EndsWith(".cs", StringComparison.Ordinal)) continue;
                    Assert.That(licences.Contains(file), part.Name + ": Licences.txt does not name " + file);
                    Assert.That(File.Exists(Path.Combine(WolfArenaFolder(), "Scripts", "Core", "Godot", file)), part.Name + ": no Scripts/Core/Godot/" + file);
                }
            }
        }

        [Test]
        public void EveryLicenceAndCopyrightInTheCoreHeadersIsAPartsOne()
        {
            List<string> holders = Holders();
            var licences = new List<string>();
            foreach (GodotNotices.Part part in GodotNotices.Parts) licences.Add(part.Licence);
            int files = 0;
            foreach (string path in CoreSources())
            {
                string header = Header(path);
                string name = Path.GetFileName(path);
                files++;
                foreach (string word in LicenceWords)
                {
                    if (!Names(header, word)) continue;
                    Assert.That(licences.Exists(l => Names(l, word)), name + "'s header names the licence \"" + word +
                        "\", which no part in GodotNotices.Parts (and so Licences.txt) has");
                }
                foreach (Match m in Regex.Matches(header, @"Copyright"))
                {
                    int end = header.IndexOf("Copyright", m.Index + 9, StringComparison.Ordinal);
                    if (end < 0) end = header.Length;
                    string window = header.Substring(m.Index, Math.Min(end - m.Index, 110));
                    Assert.That(holders.Exists(h => window.Contains(h)), name + "'s header credits \"" + window +
                        "\", a holder no part in GodotNotices.Parts (and so Licences.txt) has");
                }
            }
            Assert.That(files, Is.GreaterThan(10));
        }

        /// <summary>Every folder under Resources that holds a picture is in a "Resources/..." entry of what ships: whose the
        /// pictures are and how they were made.</summary>
        [Test]
        public void EveryFolderOfPicturesHasItsEntry()
        {
            string all = File.ReadAllText(Path.Combine(WolfArenaFolder(), "Licences.txt"), Encoding.UTF8).Replace("\r\n", "\n");
            int from = all.IndexOf("\nSHIPPED IN THE APK\n", StringComparison.Ordinal), to = all.IndexOf("\nNOT SHIPPED", StringComparison.Ordinal);
            Assert.That(from >= 0 && to > from, Is.True, "Licences.txt's SHIPPED IN THE APK part");
            var named = new List<string>();                  // the folders its entries begin with ("Resources/Art/Hud/")
            foreach (string entry in Regex.Split(all.Substring(from, to - from), @"\n[ \t]*\n"))
            {
                int own = entry.IndexOf("\n  ", StringComparison.Ordinal);    // (its head: up to the indented lines)
                foreach (Match m in Regex.Matches(own < 0 ? entry : entry.Substring(0, own), @"Resources/[A-Za-z0-9_./]*"))
                    named.Add(m.Value.Substring(0, m.Value.LastIndexOf('/') + 1));
            }
            string assets = WolfArenaFolder();
            var missing = new SortedSet<string>(StringComparer.Ordinal);
            int pictures = 0;
            foreach (string path in Directory.GetFiles(Path.Combine(assets, "Resources"), "*", SearchOption.AllDirectories))
            {
                string kind = Path.GetExtension(path);
                if (kind != ".png" && kind != ".jpg" && kind != ".jpeg" && kind != ".webp" && kind != ".tga" && kind != ".exr") continue;
                pictures++;
                string folder = path.Substring(assets.Length + 1).Replace('\\', '/');
                folder = folder.Substring(0, folder.LastIndexOf('/') + 1);
                if (!named.Exists(n => n != "Resources/" && folder.StartsWith(n, StringComparison.Ordinal))) missing.Add(folder);
            }
            Assert.That(pictures, Is.GreaterThan(100));
            Assert.That(missing, Is.Empty, "folders of pictures no entry of Licences.txt begins with: " + string.Join(", ", missing));
        }

        /// The Tcl licence asks that its notice goes word for word with every copy of Tcl's code (GodotNumbers.cs's strtod): the
        /// text is Tcl's own file (license.terms of Tcl 8.4.20, blanks at the lines' ends aside), and the part's licence as the
        /// game's notice prints it under the part's copyright lines ends with it.
        [Test]
        public void TheTclLicenceTextIsWholeAndGoesWithItsPart()
        {
            string text = GodotNotices.TclLicence;
            Assert.That(text, Does.StartWith("This software is copyrighted by the Regents of the University of\nCalifornia, Sun Microsystems, Inc., Scriptics Corporation, "
                + "ActiveState\nCorporation and other parties.  The following terms apply to all files\n"));
            Assert.That(text, Does.EndWith("\npermission to use and distribute the software in accordance with the\nterms specified in this license."));
            foreach (char c in text) Assert.That(c == '\n' || (c >= ' ' && c < 127), "the text is plain ASCII");
            string flat = Flat(text);
            foreach (string clause in new[]
            {
                "provided that existing copyright notices are retained in all copies and that this notice is included verbatim in any distributions.",
                "IN NO EVENT SHALL THE AUTHORS OR DISTRIBUTORS BE LIABLE TO ANY PARTY",
                "THE AUTHORS AND DISTRIBUTORS SPECIFICALLY DISCLAIM ANY WARRANTIES",
                "GOVERNMENT USE: If you are acquiring this software on behalf of the U.S. government",
            })
            {
                Assert.That(flat, Does.Contain(clause));
            }
            using (SHA256 sha = SHA256.Create())
            {
                string hash = BitConverter.ToString(sha.ComputeHash(Encoding.ASCII.GetBytes(text))).Replace("-", "").ToLowerInvariant();
                Assert.That(hash, Is.EqualTo("c7e64700d81c68583161445df0a58f6bfc27d26f32364c96f48509ff9b4f6228"), "Tcl's own words, none changed");
            }
            GodotNotices.Part tcl = Array.Find(GodotNotices.Parts, p => p.Files == "GodotNumbers.cs");
            Assert.That(tcl.Licence, Does.StartWith("the Tcl licence (BSD-style)").And.EndsWith("\n\n" + text));
        }

        [Test]
        public void TheUnicodeLicenceTextIsWhole()
        {
            string text = GodotNotices.UnicodeLicenseV3;
            foreach (char c in text) Assert.That(c == '\n' || (c >= ' ' && c < 127), "the text is plain ASCII");
            Assert.That(text, Does.StartWith("UNICODE LICENSE V3\n\nCOPYRIGHT AND PERMISSION NOTICE\n\n"));
            Assert.That(text, Does.EndWith("\n\nSPDX-License-Identifier: Unicode-3.0"));
            string flat = Flat(text);
            foreach (string clause in new[]
            {
                "NOTICE TO USER: Carefully read the following legal agreement.",
                "Permission is hereby granted, free of charge, to any person obtaining a copy of data files and any associated documentation",
                "provided that either (a) this copyright and permission notice appear with all copies of the Data Files or Software, or (b) this copyright and permission notice appear in associated Documentation.",
                "THE DATA FILES AND SOFTWARE ARE PROVIDED \"AS IS\", WITHOUT WARRANTY OF ANY KIND",
                "IN NO EVENT SHALL THE COPYRIGHT HOLDER OR HOLDERS INCLUDED IN THIS NOTICE BE LIABLE",
                "Except as contained in this notice, the name of a copyright holder shall not be used in advertising",
            })
            {
                Assert.That(flat, Does.Contain(clause));
            }
            GodotNotices.Part unicode = Array.Find(GodotNotices.Parts, p => p.Licence == "Unicode License v3");
            Assert.That(unicode, Is.Not.Null, "no part under the Unicode License v3");
            Assert.That(text, Does.Contain("\n" + unicode.Copyright[0] + "\n"), "the text's copyright line is the part's");
        }
    }
}
