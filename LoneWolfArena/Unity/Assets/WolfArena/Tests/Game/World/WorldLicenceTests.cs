// World lane: code ported from the Godot Engine carries the engine's MIT notice. The MIT licence asks that its
// copyright and permission notice go with copies or substantial portions; BRIEF rule 4 and PLAN 5 say whoever adds
// code made by others adds its entry to Assets/WolfArena/Licences.txt in the same commit. The world lane ports some
// engine routines (Godot's CylinderMesh, its Basis and Transform3D maths) so the map is built with Godot's own
// numbers. This test finds every file of the lane's code that cites engine source (a C++ name such as
// CylinderMesh::create_mesh_array, or an engine source file such as core/math/basis.cpp) and checks that the
// "Godot Engine" entry of Licences.txt names it, in the part that ships, marked NOTICE, with the engine's copyright
// lines as Godot 4.7.2's Engine.get_license_text() gives them; that the entry names no file that does not exist; and
// that the notice the game prints lists the Godot Engine among the MIT licence texts.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

namespace WolfArena.Game.Tests.World
{
    public class WorldLicenceTests
    {
        /// The world lane's code (lanes/world.txt OWNS), from Assets/WolfArena/: folders, or single files.
        static readonly string[] LaneCode =
        {
            "Scripts/Game/World", "Scripts/Game/Character", "Scripts/Game/Effects", "Scripts/Core.Rules/Map",
            "Scripts/Editor/Import", "Scripts/App/RegisterWorld.cs", "Shaders",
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

        static string WolfArena => Path.Combine(Application.dataPath, "WolfArena");

        static string Collapse(string s) => Regex.Replace(s, @"\s+", " ").Trim();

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
                    read++;
                    List<string> names = EngineCitation.Matches(File.ReadAllText(file)).Cast<Match>()
                        .Select(m => m.Value).Distinct(StringComparer.Ordinal).ToList();
                    if (names.Count > 0)
                        citing[file.Substring(WolfArena.Length + 1).Replace('\\', '/')] = names;
                }
            }
            return citing;
        }

        [Test]
        public void EngineCodeInTheLanesFiles_IsInTheGodotEngineNotice()
        {
            string text = Collapse(GodotEntry(out _).text);
            SortedDictionary<string, List<string>> citing = CitingFiles(out int read);
            Assert.Greater(read, 0, "the lane's code was read");
            foreach (KeyValuePair<string, List<string>> kv in citing)
                TestContext.WriteLine(kv.Key + ": " + string.Join(", ", kv.Value));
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
            var stale = Regex.Matches(text, @"(?:Scripts|Shaders)/[\w./-]+\.(?:cs|shader|hlsl|cginc|compute)\b")
                .Cast<Match>().Select(m => m.Value).Where(p => !File.Exists(Path.Combine(WolfArena, p))).ToList();
            Assert.IsEmpty(stale, "files the Godot Engine entry names that do not exist: " + string.Join(", ", stale));
            // the notice the game prints (the port of licences.gd) lists the engine among the MIT licence texts
            string notice = Paragraphs(out _)
                .FirstOrDefault(p => p.text.StartsWith("THE GAME'S LICENCE NOTICE", StringComparison.Ordinal)).text;
            Assert.IsNotNull(notice, "Licences.txt: THE GAME'S LICENCE NOTICE paragraph");
            Assert.That(Collapse(notice), Does.Contain("the MIT licence (the Godot Engine"),
                "the notice's licence texts: the MIT licence for the Godot Engine");
        }

        /// The citation finder itself: what it must find and what it must leave alone.
        [Test]
        public void EngineCitation_FindsCppNamesAndEngineFiles()
        {
            string[] found(string s) => EngineCitation.Matches(s).Cast<Match>().Select(m => m.Value).ToArray();
            Assert.AreEqual(new[] { "CylinderMesh::create_mesh_array" }, found("as CylinderMesh::create_mesh_array makes it"));
            Assert.AreEqual(new[] { "Basis::operator" }, found("a * b (Basis::operator*): rows"));
            Assert.AreEqual(new[] { "core/math/basis.cpp", "transform_3d.h" }, found("(core/math/basis.cpp, transform_3d.h)"));
            Assert.AreEqual(new[] { "scene/resources/3d/primitive_meshes.cpp" },
                found("Godot (scene/resources/3d/primitive_meshes.cpp)"));
            Assert.IsEmpty(found("global::System.Math.Sin(x); map_builder.gd; map_kit.gd _std()"), "C# and the game's .gd");
            Assert.IsEmpty(found("#include \"Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl\""),
                "an HLSL include is no C++ header");
            Assert.IsEmpty(found("Resources/Art/props/crate.glb, Licences.txt, WorldMap.shader"), "other files");
        }
    }
}
