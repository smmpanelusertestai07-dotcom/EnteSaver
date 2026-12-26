// smallui STEP 2: scripts/licences.gd as Scripts/App/Licences.cs, against Licences.txt's "THE GAME'S LICENCE NOTICE"
// (what the notice prints and in what order), Licences.txt's entries marked NOTICE (each printed, in its order, with
// copyright lines of its own entry) and the packages' own licence files (the texts word for word). HOW TO PLAY's part
// LICENCES gets the whole notice (Pages; the part itself: Tests/UI/HowToPlayTests.cs), and a release prints none.
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.UI;

namespace WolfArena.App.Tests
{
    public sealed class LicencesNoticeTests
    {
        // Assets/WolfArena (the Editor's current folder is the project's), as LicencesTests finds it.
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
            Assert.Ignore("no Assets/WolfArena/Licences.txt above the test folder (a player): checked in the Editor");
            return null;
        }

        // One space for every run of white space, so a wrapped line reads as one.
        static string Flat(string text) => Regex.Replace(text, @"\s+", " ").Trim();

        static string Read(string path) => File.ReadAllText(path, Encoding.UTF8).Replace("\r\n", "\n");

        /// Licences.txt's entries of what ships (SHIPPED IN THE APK up to NOT SHIPPED), a blank line between two.
        static List<string> ShippedEntries()
        {
            const string SHIPPED = "\nSHIPPED IN THE APK\n";
            string all = Read(Path.Combine(WolfArenaFolder(), "Licences.txt"));
            int a = all.IndexOf(SHIPPED, StringComparison.Ordinal);
            int b = all.IndexOf("\nNOT SHIPPED", StringComparison.Ordinal);
            Assert.That(a >= 0 && b > a, Is.True, "Licences.txt has its SHIPPED IN THE APK and NOT SHIPPED parts");
            var entries = new List<string>();
            foreach (string e in Regex.Split(all.Substring(a + SHIPPED.Length, b - a - SHIPPED.Length), @"\n[ \t]*\n"))
                if (e.Trim().Length > 0)
                    entries.Add(e.Trim());
            return entries;
        }

        static List<string> EntriesMarkedNotice()
        {
            var marked = new List<string>();
            foreach (string e in ShippedEntries())
                if (Regex.IsMatch(e, @"\bNOTICE\b"))
                    marked.Add(e);
            return marked;
        }

        static string FontLicence()
        {
            var asset = Resources.Load<TextAsset>(Licences.FONT_LICENCE);
            Assert.That(asset, Is.Not.Null, "Resources/Fonts/LICENSE.txt");
            return asset.text;
        }

        static string LicenceTexts()
        {
            var asset = Resources.Load<TextAsset>(Licences.TEXTS);
            Assert.That(asset, Is.Not.Null, "Resources/Licences/LicenceTexts.txt");
            return asset.text;
        }

        [TearDown]
        public void PrintAgainNextRun() => Licences.ResetForTests();

        [Test]
        public void TheNoticeIsLicencesTxtsInItsOrder()
        {
            string text = Licences.Text();
            var order = new List<string> { Licences.GAME + "\n\n", Licences.CHARACTER + "\n\n", Licences.FONTS + "\n",
                GStr.StripEdges(FontLicence()) + "\n\n", Licences.BODIES + "\n\n", Licences.THINGS + "\n\n", Licences.PICTURES + "\n\n", Licences.SOUNDS + "\n\n",
                Licences.ENGINE + "\n\n", Licences.COMPONENTS + "\n" };
            foreach (Licences.Entry e in Licences.ENTRIES)
            {
                order.Add(e.Title + ":\n");
                foreach (Licences.Part p in e.Parts)
                    order.Add("  " + p.Line() + "\n");
            }
            order.Add("\n" + Licences.LICENCE_TEXTS + "\n");
            foreach (string title in new[] { "Apache License 2.0", "LLVM Exceptions to the Apache 2.0 License", "MIT License",
                "FXAA3_11.h License", "Boost Software License 1.0", "zlib License" })
                order.Add("\n" + title + "\n");
            order.Add(GodotNotices.UnicodeLicenseV3);
            int at = -1;
            foreach (string piece in order)
            {
                int i = text.IndexOf(piece, at + 1, StringComparison.Ordinal);
                Assert.That(i, Is.GreaterThan(at), "the notice has \"" + piece.Trim() + "\" next, in Licences.txt's order");
                at = i;
            }
            Assert.That(text.StartsWith(Licences.GAME + "\n", StringComparison.Ordinal), Is.True, "the game's own line first");
            Assert.That(text.EndsWith("\n\n" + GodotNotices.UnicodeLicenseV3, StringComparison.Ordinal), Is.True, "the Unicode License v3 last");
            Assert.That(text, Does.Contain("\n" + GStr.StripEdges(LicenceTexts()) + "\n"), "every licence text, whole");
        }

        /// Every entry Licences.txt marks NOTICE is printed, in its order (its fonts entry as FONTS, first): a new one
        /// fails here until Licences.cs prints it.
        [Test]
        public void EveryEntryMarkedNoticeIsPrintedInLicencesTxtsOrder()
        {
            var marked = EntriesMarkedNotice();
            int fonts = marked.FindIndex(e => e.StartsWith(Licences.FONTS_KEY, StringComparison.Ordinal));
            Assert.That(fonts, Is.GreaterThanOrEqualTo(0), "the fonts entry is marked NOTICE: the FONTS line and the font licence");
            marked.RemoveAt(fonts);
            var keys = new List<string>();
            foreach (Licences.Entry e in Licences.ENTRIES)
                keys.Add(e.Key);
            var heads = new List<string>();
            foreach (string e in marked)
                heads.Add(e.Substring(0, Math.Min(60, e.Length)));
            Assert.That(marked.Count, Is.EqualTo(Licences.ENTRIES.Length), "entries marked NOTICE: " + string.Join(" | ", heads)
                + "; printed: " + string.Join(" | ", keys));
            for (int i = 0; i < marked.Count; i++)
                Assert.That(marked[i].StartsWith(Licences.ENTRIES[i].Key, StringComparison.Ordinal), Is.True,
                    "entry " + i + " marked NOTICE is \"" + heads[i] + "\", printed: \"" + Licences.ENTRIES[i].Key + "\"");
        }

        /// What the notice says of a part's copyright is its entry's in Licences.txt ("All rights reserved." of a
        /// package's notice aside); each part names its licence.
        [Test]
        public void EveryCopyrightLineIsItsEntrysInLicencesTxt()
        {
            var marked = EntriesMarkedNotice();
            foreach (Licences.Entry entry in Licences.ENTRIES)
            {
                string mine = marked.Find(e => e.StartsWith(entry.Key, StringComparison.Ordinal));
                Assert.That(mine, Is.Not.Null, entry.Key);
                string flat = Flat(mine);
                Assert.That(entry.Parts.Length, Is.GreaterThan(0), entry.Key);
                foreach (Licences.Part p in entry.Parts)
                {
                    Assert.That(p.Name.Length > 0 && p.Licence.Length > 0, Is.True, entry.Key + ": a part with its name and licence");
                    foreach (string line in p.Copyright)
                    {
                        string said = Flat(line);
                        if (said.EndsWith(" All rights reserved.", StringComparison.Ordinal))
                            said = said.Substring(0, said.Length - " All rights reserved.".Length);
                        Assert.That(said.StartsWith("Copyright ", StringComparison.Ordinal), Is.True, said);
                        string rest = said.Substring("Copyright".Length);
                        Assert.That(flat.Contains("Copyright" + rest) || flat.Contains("copyright" + rest), Is.True,
                            "Licences.txt's \"" + entry.Key + "\" says \"" + said + "\"");
                    }
                }
            }
        }

        [Test]
        public void APartsLineIsItsNameWhoAndLicence()
        {
            Assert.That(new Licences.Part("Thing", "MIT", "Copyright (c) 2001 A", "Copyright (c) 2002 B").Line(),
                Is.EqualTo("Thing - Copyright (c) 2001 A, Copyright (c) 2002 B (MIT)"), "as licences.gd prints a component");
            Assert.That(new Licences.Part("Thing", "zlib").Line(), Is.EqualTo("Thing (zlib)"), "a part named without a copyright line");
            string godot = string.Join(", ", GodotNotices.Parts[0].Copyright);
            Assert.That(Licences.Text(null, null), Does.Contain("  Godot Engine - " + godot + " (MIT (Expat))\n"));
            Assert.That(Licences.Text(null, null), Does.Contain("  Godot Engine - " + godot + " (MIT)\n"));
        }

        /// The Godot runtime's parts (GodotNotices) are printed, each once with its copyright lines.
        [Test]
        public void TheGodotRuntimesPartsArePrinted()
        {
            string text = Licences.Text(null, null);
            foreach (GodotNotices.Part p in GodotNotices.Parts)
            {
                string line = "  " + new Licences.Part(p.Name, p.Licence, p.Copyright).Line() + "\n";
                int at = text.IndexOf(line, StringComparison.Ordinal);
                Assert.That(at, Is.GreaterThan(0), p.Name);
                Assert.That(text.IndexOf(line, at + 1, StringComparison.Ordinal), Is.EqualTo(-1), p.Name + ": once");
            }
        }

        /// LicenceTexts.txt's texts are the packages' own (Library/PackageCache: the glTFast licence, Burst's, the
        /// render pipelines' Third Party Notices), word for word.
        [Test]
        public void TheLicenceTextsAreThePackagesWordForWord()
        {
            string cache = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(WolfArenaFolder())), "Library", "PackageCache");
            if (!Directory.Exists(cache))
                Assert.Ignore("no Library/PackageCache here: checked in the Editor");
            string texts = Flat(LicenceTexts());
            string Package(string name, string file)
            {
                string[] dirs = Directory.GetDirectories(cache, name + "@*");
                Assert.That(dirs.Length, Is.EqualTo(1), name);
                return Read(Path.Combine(dirs[0], file));
            }
            string Between(string text, string from, string to)
            {
                int a = text.IndexOf(from, StringComparison.Ordinal);
                int b = a < 0 ? -1 : text.IndexOf(to, a, StringComparison.Ordinal);
                Assert.That(a >= 0 && b > a, Is.True, "\"" + from + "\" ... \"" + to + "\"");
                return text.Substring(a, b + to.Length - a);
            }
            string apache = Package("com.unity.cloud.gltfast", "LICENSE.md");
            string burst = Package("com.unity.burst", "Third Party Notices.md");
            string core = Package("com.unity.render-pipelines.core", "THIRD PARTY NOTICES.md");
            string urp = Package("com.unity.render-pipelines.universal", "Third Party Notices.md");
            var wanted = new Dictionary<string, string>
            {
                { "Apache License 2.0", Between(apache, "Apache License\n", "END OF TERMS AND CONDITIONS") },
                { "the LLVM Exceptions", Between(burst, "As an exception, if, as a result of your compiling", "with respect to the Combined Software.") },
                { "the MIT licence", Between(core, "Permission is hereby granted, free of charge", "OTHER DEALINGS IN\nTHE SOFTWARE.") },
                { "the FXAA3_11.h licence", Between(urp, "Redistribution and use in source and binary forms", "POSSIBILITY OF SUCH DAMAGE.") },
                { "the Boost licence", Between(burst, "Boost Software License - Version 1.0", "DEALINGS IN THE SOFTWARE.") },
                { "the zlib licence", Between(core, "This software is provided 'as-is'", "altered from any source distribution.") },
            };
            foreach (var pair in wanted)
                Assert.That(texts.Contains(Flat(pair.Value)), Is.True, pair.Key + " word for word");
        }

        /// <summary>
        /// The notice's own lines are licences.gd's word for word (Goldens/App/licences.json: Godot 4.7.2 runs
        /// Licences.text() in Goldens/App/make_licences.gd): the game's line, CHARACTER and the LICENCE TEXTS heading. Where the
        /// Unity game ships other parts than Godot's, its notice names them in their place: FONTS and the licence under it
        /// name the game's own letters, the engine line names Unity, the components are the game's (Godot's code is one of them,
        /// so its heading has no GODOT), and the Android libraries that Godot's line names together are entries of their
        /// own, each with its licence. Godot's CA CERTIFICATES line (1.14.1: the game trusts only its own CA list,
        /// certs/ca-bundle.crt) has no counterpart: the Unity game ships no CA list, as it trusts the phone's own
        /// certificate authorities (the gap: Tools/ported_from/core.txt, project.godot).
        /// </summary>
        [Test]
        public void TheNoticesOwnLinesAreLicencesGds()
        {
            var g = (GDict)PlatformTestKit.Golden("App", "licences.json");
            Assert.That((string)g["pin"], Is.EqualTo("2e3ed58"), "licences.json is the pin 2e3ed58's (make it again with "
                + "Goldens/App/make_licences.gd when the pin moves past a change to scripts/licences.gd)");
            Assert.That(Licences.GAME, Is.EqualTo((string)g["game"]), "the game's own line");
            Assert.That(Licences.CHARACTER, Is.EqualTo((string)g["character"]));
            Assert.That((string)g["fonts"], Is.EqualTo("FONTS - Rajdhani, Teko, Bebas Neue: SIL Open Font License 1.1."), "Godot's letters");
            Assert.That(Licences.FONTS, Is.EqualTo("FONTS - Our cuts of Saira Semi Condensed, the rupee sign of Archivo: SIL Open Font License 1.1."), "ours, in that line's place");
            const string LICENCE = "This Font Software is licensed under the SIL Open Font License, Version 1.1.";
            string ours = GStr.StripEdges(FontLicence()), his = (string)g["font_licence"];
            Assert.That(ours, Does.Contain("  Copyright 2016 The Saira Project Authors (omnibus.type@gmail.com), with reserved font name \"Saira\".\n"), "the letters' copyright line");
            Assert.That(ours, Does.Contain("  Copyright 2020 The Archivo Project Authors (https://github.com/Omnibus-Type/Archivo)\n"), "the rupee sign's");
            Assert.That(ours.Substring(ours.IndexOf(LICENCE, StringComparison.Ordinal)), Is.EqualTo(his.Substring(his.IndexOf(LICENCE, StringComparison.Ordinal))),
                "the licence itself, whole and word for word");
            Assert.That(Licences.LICENCE_TEXTS, Is.EqualTo((string)g["licence_texts"]));
            string text = Licences.Text();
            Assert.That(text.StartsWith((string)g["game"] + "\n\n" + (string)g["character"] + "\n\n" + Licences.FONTS + "\n"
                + ours + "\n\n", StringComparison.Ordinal), Is.True, "the notice begins as Godot's, with our letters");
            Assert.That((string)g["ca"], Does.StartWith("CA CERTIFICATES - certs/ca-bundle.crt"), "Godot's CA list line (1.14.1)");
            Assert.That(text, Does.Not.Contain("CA CERTIFICATES"), "not as Godot on purpose: this game ships no CA list");
            Assert.That((string)g["engine"], Does.StartWith("ENGINE - "), "Godot's engine line");
            Assert.That(Licences.ENGINE, Is.EqualTo("ENGINE - Made with Unity."), "the Unity game's engine, in that line's place");
            Assert.That((string)g["components"], Is.EqualTo("GODOT " + Licences.COMPONENTS), "the components' heading");
            string android = (string)g["android"];
            var titles = new List<string>();
            foreach (Licences.Entry e in Licences.ENTRIES)
                titles.Add(e.Title);
            foreach (string[] lib in new[]
            {
                new[] { "AndroidX", "AndroidX (Android Jetpack)" }, new[] { "Kotlin", "Kotlin (used by AndroidX)" },
                new[] { "JetBrains", "JetBrains Java Annotations (used by AndroidX)" },
                new[] { "ListenableFuture", "Guava ListenableFuture (used by AndroidX)" },
            })
            {
                Assert.That(android, Does.Contain(lib[0]), "Godot's ANDROID LIBRARIES line names " + lib[0]);
                Licences.Entry entry = Array.Find(Licences.ENTRIES, e => e.Title.StartsWith(lib[1], StringComparison.Ordinal));
                Assert.That(entry, Is.Not.Null, lib[1] + " is an entry of the notice: " + string.Join(" | ", titles));
                Assert.That(entry.Parts.Length, Is.GreaterThan(0));
                foreach (Licences.Part p in entry.Parts)
                    Assert.That(p.Licence, Is.EqualTo("Apache License 2.0"), lib[1] + ": the licence Godot's line names");
            }
        }

        [Test]
        public void TheNoticeGoesOutInPiecesOfWholeLines()
        {
            string text = Licences.Text();
            List<string> pieces = Licences.Chunks(text, Licences.CHUNK_BYTES);
            Assert.That(pieces.Count, Is.GreaterThan(10));
            foreach (string p in pieces)
                Assert.That(Encoding.UTF8.GetByteCount(p), Is.LessThanOrEqualTo(Licences.CHUNK_BYTES), p.Substring(0, Math.Min(40, p.Length)));
            Assert.That(string.Join("\n", pieces), Is.EqualTo(text), "whole lines: joined again, the notice");
            string longLine = new string('x', 1200);
            Assert.That(Licences.Chunks("a\nb\n" + longLine + "\nc", 1000), Is.EqualTo(new[] { "a\nb", longLine, "c" }),
                "a line longer than a piece is a piece of its own");
            Assert.That(Licences.Chunks("", 1000), Is.EqualTo(new[] { "" }));
            Assert.That(Licences.Chunks("éé\né", 5), Is.EqualTo(new[] { "éé", "é" }), "UTF-8 bytes, not characters");
        }

        /// The line BODIES names each outfit that wears a body of its own, by its name in the wardrobe, and says as the bodies'
        /// entry in Licences.txt does what made them.
        [Test]
        public void TheBodiesLineNamesTheOutfitsWithTheirOwnBody()
        {
            var names = new List<string>();
            foreach (var outfit in WardrobeRules.OUTFITS)
                if (CharacterBundles.Body(outfit.id).Length > 0)
                    names.Add(outfit.name);
            Assert.That(names, Has.Count.EqualTo(8));
            Assert.That(Licences.BODIES, Does.Contain(" eight outfits (" + string.Join(", ", names) + ") were made for this game with Meshy AI (meshy.ai)"));
            string entry = ShippedEntries().Find(e => e.StartsWith("Resources/Art/character/meshy/", StringComparison.Ordinal));
            Assert.That(Flat(entry), Does.Contain("Made for this game in Meshy").And.Contain("fitted onto the character's skeleton and painted over")
                .And.Contain("Credit: made with Meshy AI (meshy.ai).").And.Contain("no person of the real world"));
            var own = new List<string>();
            foreach (LookInfo l in Looks.All)
            {
                if (l.Body.Length > 0)
                    Assert.That(Regex.IsMatch(Flat(entry), "\\b" + l.Id + "\\b"), Is.True, "the entry names " + l.Id);
                if (l.Id.StartsWith("w_", StringComparison.Ordinal) || l.Id.StartsWith("m_", StringComparison.Ordinal))
                    own.Add(l.Name);
            }
            // who is made up from our own words, as the entry says it of our own people alone
            Assert.That(Licences.BODIES, Does.EndWith(" " + string.Join(", ", own.GetRange(0, own.Count - 1)) + " and " + own[own.Count - 1]
                + " are made up from our own words: no person of the real world."));
        }

        /// A model of a character that is not the Godot game's any more is named in its entry, with the script of ours that changed
        /// it: "copied unchanged" is said of the others alone.
        [Test]
        public void AModelThatIsNotTheGodotGamesAnyMoreIsNamedInItsEntry()
        {
            var godot = (GDict)((GDict)PlatformTestKit.Golden("UI", "pictures.json"))["binary_parts"];
            List<string> entries = ShippedEntries();
            string folder = Path.Combine(WolfArenaFolder(), "Resources", "Art", "character");
            var changed = new List<string>();
            int same = 0;
            foreach (string path in Directory.GetFiles(folder, "*.glb", SearchOption.AllDirectories))
            {
                string rel = path.Substring(folder.Length + 1).Replace('\\', '/');
                string his = "assets/character/" + rel;
                if (!godot.Has(his))
                    continue;                                   // (a body of our own: it was never his)
                if (string.Equals(Meshes(path), (string)godot[his], StringComparison.Ordinal))
                {
                    same++;
                    continue;
                }
                string name = Path.GetFileName(rel);
                changed.Add(name);
                string head = "Resources/Art/character/" + (rel.StartsWith("meshy/", StringComparison.Ordinal) ? "meshy/" : "*.glb");
                string entry = Flat(entries.Find(e => e.StartsWith(head, StringComparison.Ordinal)));
                Assert.That(Regex.IsMatch(entry, @"\b" + Regex.Escape(name) + @"\b.{1,200}?\(tools/character/\w+\.py\)"), Is.True,
                    "the entry " + head + " names " + name + " and what changed it");
            }
            Assert.That(changed, Is.EquivalentTo(new[] { "character.glb", "orange.glb", "anims_extra2.glb" }), "two mended ones and a clip more");
            Assert.That(same, Is.EqualTo(4), "the other clips and bodies");
        }

        // the SHA-256 of a GLB's binary part: its meshes, without the header's text
        static string Meshes(string path)
        {
            byte[] glb = File.ReadAllBytes(path);
            int bin = 20 + BitConverter.ToInt32(glb, 12);
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(glb, bin + 8, BitConverter.ToInt32(glb, bin))).Replace("-", "").ToLowerInvariant();
        }

        /// LICENCES in HOW TO PLAY has all of the notice: what the game is made of first, then every part with its copyright
        /// lines and each licence whole, under its name.
        [Test]
        public void ThePagesAreTheWholeNotice()
        {
            Assert.That(HowToPlay.Notices, Is.Not.Null, "HOW TO PLAY has its LICENCES in the app");
            Assert.That(HowToPlay.Notices.Method.DeclaringType, Is.EqualTo(typeof(Licences)));
            List<(string title, string text)> pages = HowToPlay.Notices();
            var titles = new List<string> { "", Licences.COMPONENTS, Licences.FONT_TITLE };
            titles.AddRange(Licences.TEXT_TITLES);
            titles.Add(Licences.UNICODE_TITLE);
            Assert.That(pages.ConvertAll(p => p.title), Is.EqualTo(titles));
            Assert.That(pages[0].text, Is.EqualTo(string.Join("\n\n", Licences.GAME, Licences.CHARACTER, Licences.BODIES, Licences.THINGS, Licences.PICTURES, Licences.SOUNDS,
                Licences.FONTS, Licences.ENGINE)));
            Assert.That(pages[2].text, Is.EqualTo(GStr.StripEdges(FontLicence())));
            var said = new HashSet<string>();
            foreach (var (title, text) in pages)
            {
                Assert.That(text.Trim(), Is.Not.Empty, title);
                said.Add(title);
                foreach (string line in text.Split('\n'))
                    said.Add(line);
            }
            foreach (string line in Licences.Text().Split('\n'))
                Assert.That(said.Contains(line) || line == Licences.LICENCE_TEXTS, Is.True, "in no page: \"" + line + "\"");
            var texts = new StringBuilder();
            for (int i = 3; i < pages.Count - 1; i++)
                texts.Append(pages[i].title).Append('\n').Append(pages[i].text).Append('\n');
            Assert.That(Flat(texts.ToString()), Is.EqualTo(Flat(LicenceTexts())), "LicenceTexts.txt, cut at its titles and nothing lost");
            Assert.That(Licences.Pages(null, null), Has.Count.EqualTo(3), "without the files: the game, the parts, the Unicode licence");
        }

        /// The Tcl licence asks for its whole notice with every copy of its code: the page has it right under the copyright lines
        /// of its part, and so has the notice a build prints.
        [Test]
        public void TheTclLicenceIsUnderItsPartsCopyrightLines()
        {
            const string WHO = "Copyright (c) 1994 Sun Microsystems, Inc.";
            string parts = Licences.Pages().Find(p => p.title == Licences.COMPONENTS).text;
            foreach (string shown in new[] { parts, Licences.Text() })
            {
                int who = shown.IndexOf(WHO, StringComparison.Ordinal), licence = shown.IndexOf("\n\n" + GodotNotices.TclLicence, StringComparison.Ordinal);
                Assert.That(who > 0 && licence > who && licence - who < 100, Is.True, "at " + who + ", its licence at " + licence);
                Assert.That(shown, Does.Contain("terms specified in this license.)\n  The Mbed TLS"), "the next part begins on a line of its own");
            }
        }

        /// A release's log (ReleaseLog) writes no print line: the notice would only fill the crash report's last lines.
        [Test]
        public void AReleasePrintsNoNotice()
        {
            ILogHandler was = Debug.unityLogger.logHandler;
            var ring = new List<string>();
            try
            {
                ReleaseLog.Install(Debug.unityLogger, null, ring.Add, Thread.CurrentThread.ManagedThreadId);
                Licences.Publish();
                Debug.Log("the start's own line");
            }
            finally
            {
                Debug.unityLogger.logHandler = was;
            }
            Assert.That(ring, Is.EqualTo(new[] { "the start's own line" }));
        }

        [Test]
        public void ItIsPrintedOncePerRun()
        {
            var printed = new List<string>();
            Licences.Publish(printed.Add);
            Licences.Publish(printed.Add);
            Assert.That(string.Join("\n", printed), Is.EqualTo(Licences.Text()), "the whole notice, once");
            int once = printed.Count;
            Licences.ResetForTests();
            Licences.Publish(printed.Add);
            Assert.That(printed.Count, Is.EqualTo(once * 2));
        }
    }
}
