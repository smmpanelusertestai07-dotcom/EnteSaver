// UI lane: code ported from the Godot Engine carries the engine's MIT notice. The MIT licence asks that its copyright
// and permission notice go with copies or substantial portions; BRIEF rule 4 and PLAN 5 say whoever adds code made
// by others adds its entry to Assets/WolfArena/Licences.txt in the same commit. The ui lane ports some engine
// routines (StyleBoxFlat's drawing, the ear clipping of triangulate.cpp, ScrollContainer, Range and Slider, Button,
// GradientTexture2D, Color, GridContainer, Tween and its easing) so the kit draws and behaves as Godot's. This test finds every file of the lane's code
// that cites engine source (a C++ name such as StyleBoxFlat::draw, or an engine source file such as
// scene/resources/style_box_flat.cpp) and checks that the "Godot Engine" entry of Licences.txt names it, in the
// part that ships, marked NOTICE, with the engine's copyright lines as Godot 4.7.2's Engine.get_license_text() gives
// them; that the entry names no file that does not exist; and that the notice the game prints lists the Godot
// Engine among the MIT licence texts. (The world lane's WorldLicenceTests does the same for its code.)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

namespace WolfArena.UI.Tests
{
    public class UiLicenceTests
    {
        /// The ui lane's code (lanes/ui.txt OWNS), from Assets/WolfArena/: folders, or single files.
        static readonly string[] LaneCode =
        {
            "Scripts/UI", "Scripts/App/SceneFlow.cs", "Scripts/App/Scenes/LoadingEntry.cs",
            "Scripts/App/Scenes/LoginEntry.cs", "Scripts/App/Scenes/LobbyEntry.cs", "Scripts/App/RegisterUi.cs",
            "Scripts/Editor/Import/UiImport.cs",
        };

        /// Inside Scripts/UI, the other lanes' parts (hud: Canvas and its contract; server and social: their screens).
        static readonly string[] OtherLanes =
        {
            "Scripts/UI/Canvas/", "Scripts/UI/Contracts/Canvas2DContracts.cs", "Scripts/UI/Screens/Coins/",
            "Scripts/UI/Screens/Social/", "Scripts/UI/Screens/Rooms/",
        };

        static readonly string[] CodeExtensions = { ".cs", ".shader", ".hlsl", ".cginc", ".compute" };

        /// A C++ qualified name (the engine is C++; C# itself writes `::` only after `global`), or an engine source file.
        static readonly Regex EngineCitation = new Regex(
            @"(?<![\w:])(?!global::)[A-Za-z_]\w*::~?[A-Za-z_]\w*|(?<![\w./-])[\w/]+\.(?:cpp|h|hpp|inc|glsl)\b",
            RegexOptions.CultureInvariant);

        /// The engine's copyright lines, word for word (Godot 4.7.2: Engine.get_license_text()).
        static readonly string[] GodotCopyright =
        {
            "Copyright (c) 2014-present Godot Engine contributors (see AUTHORS.md).",
            "Copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur.",
        };

        /// The lane's files that hold a port today: the scan must find each (a scan of the wrong folder finds none).
        static readonly string[] KnownPorts =
        {
            "Scripts/UI/StyleBox.cs", "Scripts/UI/UiMesh.cs", "Scripts/UI/UiScroll.cs", "Scripts/UI/UiSlider.cs",
            "Scripts/UI/UiButton.cs", "Scripts/UI/UiKit.Art.cs", "Scripts/UI/UiColor.cs", "Scripts/UI/UiGrid.cs",
            "Scripts/UI/UiTween.cs",
        };

        static string WolfArena => Path.Combine(Application.dataPath, "WolfArena");

        static string Collapse(string s) => Regex.Replace(s, @"\s+", " ").Trim();

        static string Relative(string full) => full.Substring(WolfArena.Length + 1).Replace('\\', '/');

        /// Licences.txt cut into paragraphs (blank lines between), each with the line it starts on.
        static List<(int line, string text)> Paragraphs(out string[] lines)
        {
            lines = File.ReadAllLines(Path.Combine(WolfArena, "Licences.txt"));
            var paragraphs = new List<(int line, string text)>();
            int start = -1;
            for (int i = 0; i <= lines.Length; i++)
            {
                bool blank = i == lines.Length || lines[i].Trim().Length == 0;
                if (!blank && start < 0)
                    start = i;
                if (blank && start >= 0)
                {
                    paragraphs.Add((start, string.Join("\n", lines, start, i - start)));
                    start = -1;
                }
            }
            return paragraphs;
        }

        static (int line, string text) GodotEntry(out string[] lines)
        {
            List<(int line, string text)> entries = Paragraphs(out lines)
                .Where(p => p.text.StartsWith("Godot Engine", StringComparison.Ordinal)).ToList();
            Assert.AreEqual(1, entries.Count, "Licences.txt: one entry that starts \"Godot Engine\" (the engine's code the "
                + "port carries; MIT, NOTICE)");
            return entries[0];
        }

        /// Every code file of the lane with the engine citations in it ("Scripts/..." -> the names it cites).
        static SortedDictionary<string, List<string>> CitingFiles(out int read)
        {
            var citing = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
            read = 0;
            foreach (string part in LaneCode)
            {
                string full = Path.Combine(WolfArena, part);
                IEnumerable<string> files = Directory.Exists(full)
                    ? Directory.GetFiles(full, "*", SearchOption.AllDirectories)
                    : File.Exists(full) ? new[] { full } : Array.Empty<string>();
                foreach (string file in files)
                {
                    if (!CodeExtensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase))
                        continue;
                    string relative = Relative(file);
                    if (OtherLanes.Any(o => relative.StartsWith(o, StringComparison.Ordinal)))
                        continue;
                    read++;
                    List<string> names = EngineCitation.Matches(File.ReadAllText(file)).Cast<Match>()
                        .Select(m => m.Value).Distinct(StringComparer.Ordinal).ToList();
                    if (names.Count > 0)
                        citing[relative] = names;
                }
            }
            return citing;
        }

        [Test]
        public void EngineCodeInTheLanesFiles_IsInTheGodotEngineNotice()
        {
            string text = Collapse(GodotEntry(out _).text);
            SortedDictionary<string, List<string>> citing = CitingFiles(out int read);
            Assert.Greater(read, 20, "the lane's code was read");
            foreach (KeyValuePair<string, List<string>> kv in citing)
                TestContext.WriteLine(kv.Key + ": " + string.Join(", ", kv.Value));
            foreach (string known in KnownPorts)
                Assert.That(citing.ContainsKey(known), known + " holds a port and cites the engine: the scan must find it");
            var missing = citing.Where(kv => !text.Contains(kv.Key))
                .Select(kv => kv.Key + " (it cites " + string.Join(", ", kv.Value.Take(6)) + ")").ToList();
            Assert.IsEmpty(missing, "code ported from the Godot Engine (MIT) must be named in Licences.txt's \"Godot "
                + "Engine\" entry, so its notice ships with the game:\n" + string.Join("\n", missing));
        }

        [Test]
        public void GodotEngineNotice_HasTheEnginesCopyrightAndShips()
        {
            (int line, string text) entry = GodotEntry(out string[] lines);
            string text = Collapse(entry.text);
            Assert.That(text, Does.Contain("MIT"), "the entry names the MIT licence");
            Assert.That(text, Does.Contain("NOTICE"), "the entry is marked NOTICE (the game prints its copyright lines)");
            foreach (string copyright in GodotCopyright)
                Assert.That(text, Does.Contain(copyright), "the engine's copyright line, word for word");
            int shipped = Array.FindIndex(lines, l => l.Trim() == "SHIPPED IN THE APK");
            int notShipped = Array.FindIndex(lines, l => l.StartsWith("NOT SHIPPED", StringComparison.Ordinal));
            Assert.That(shipped >= 0 && notShipped > shipped && entry.line > shipped && entry.line < notShipped,
                "the entry stands under SHIPPED IN THE APK (the code is compiled into the game)");
            // the files it names exist (a renamed or deleted file is taken off the list)
            var named = Regex.Matches(text, @"(?:Scripts|Shaders)/[\w./-]+\.(?:cs|shader|hlsl|cginc|compute)\b")
                .Cast<Match>().Select(m => m.Value).ToList();
            Assert.That(named, Has.Some.StartsWith("Scripts/UI/"), "the entry names the ui lane's files");
            var stale = named.Where(p => !File.Exists(Path.Combine(WolfArena, p))).ToList();
            Assert.IsEmpty(stale, "files the Godot Engine entry names that do not exist: " + string.Join(", ", stale));
            // the notice the game prints (the port of licences.gd) lists the engine among the MIT licence texts
            string notice = Paragraphs(out _)
                .FirstOrDefault(p => p.text.StartsWith("THE GAME'S LICENCE NOTICE", StringComparison.Ordinal)).text;
            Assert.IsNotNull(notice, "Licences.txt: THE GAME'S LICENCE NOTICE paragraph");
            Assert.That(Collapse(notice), Does.Contain("the MIT licence (the Godot Engine"),
                "the notice's licence texts: the MIT licence for the Godot Engine");
        }

        /// Each file that holds a port says so where a reader starts (its header names the notice).
        [Test]
        public void ThePortsSayTheyCarryTheNotice()
        {
            foreach (string known in KnownPorts)
            {
                string code = File.ReadAllText(Path.Combine(WolfArena, known));
                Assert.That(code, Does.Contain("Godot Engine entry"), known + ": its header names Licences.txt's Godot Engine entry");
            }
        }

        /// The citation finder itself: what it must find and what it must leave alone.
        [Test]
        public void EngineCitation_FindsCppNamesAndEngineFiles()
        {
            string[] found(string s) => EngineCitation.Matches(s).Cast<Match>().Select(m => m.Value).ToArray();
            Assert.AreEqual(new[] { "Math::is_zero_approx" }, found("/// <summary>Math::is_zero_approx (CMP_EPSILON)</summary>"));
            Assert.AreEqual(new[] { "Button::_get_largest_stylebox_size" }, found("(Button::_get_largest_stylebox_size: the largest"));
            Assert.AreEqual(new[] { "scene/resources/style_box_flat.cpp" }, found("ported (scene/resources/style_box_flat.cpp: adapt_values"));
            Assert.AreEqual(new[] { "core/math/triangulate.cpp", "slider.cpp" }, found("core/math/triangulate.cpp, slider.cpp"));
            Assert.IsEmpty(found("global::System.Math.Sin(x); ui.gd; loading.gd font(kind)"), "C# and the game's .gd");
            Assert.IsEmpty(found("Resources/Art/UI/icons/close.png, Licences.txt, UiKit.Art.cs"), "other files");
        }
    }
}
