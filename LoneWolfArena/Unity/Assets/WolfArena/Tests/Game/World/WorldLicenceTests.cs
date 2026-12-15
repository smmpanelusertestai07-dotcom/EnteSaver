// World lane: code ported from the Godot Engine carries the engine's MIT notice. The MIT licence asks that its
// copyright and permission notice go with copies or substantial portions; BRIEF rule 4 and PLAN 5 say whoever adds
// code made by others adds its entry to Assets/WolfArena/Licences.txt in the same commit. The world lane ports some
// engine routines (Godot's CylinderMesh, its Basis and Transform3D maths) so the map is built with Godot's own
// numbers. This test finds every file of the lane's code that cites engine source (a C++ name such as
// CylinderMesh::create_mesh_array, or an engine source file such as core/math/basis.cpp) and checks that the
// "Godot Engine" entry of Licences.txt names it, in the part that ships, marked NOTICE, with the engine's copyright
// lines as Godot 4.7.2's Engine.get_license_text() gives them; that each engine routine a file cites by its C++ name is
// on that file's own line of the entry, and each routine a line names is cited by a file the line names (a routine
// moved to another file moves line: the review of b0dae83; the lines of the other lanes' files, which share the entry,
// are held to their own files the same way); that the entry names no file that does not exist; and that the notice
// the game prints lists the Godot Engine among the MIT licence texts.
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

        /// A C++ qualified name (the engine is C++; C# itself writes `::` only after `global`), an engine source file,
        /// an engine routine named the engine's way that only a port of it names (tonemap_filmic, ProceduralSkyMaterial,
        /// fog_process; a use of the port names the port: MapLook.SrgbToLinear, not Godot's srgb_to_linear), the
        /// constants of the renderer's sRGB approximations (a copy of linear_to_srgb or srgb_to_linear has them), or the
        /// attribution a port carries ("Ported from the Godot Engine"). Matched on the file's text with its comment
        /// lines joined (Joined), so a name or the attribution may wrap.
        static readonly Regex EngineCitation = new Regex(
            @"(?<![\w:])(?!global::)[A-Za-z_]\w*::~?[A-Za-z_]\w*|(?<![\w./-])[\w/]+\.(?:cpp|h|hpp|inc|glsl)\b"
            + @"|\b(?:tonemap_filmic|ProceduralSkyMaterial|fog_process)\b|0\.305306011|0\.416666667"
            + @"|Ported from the Godot Engine",
            RegexOptions.CultureInvariant);

        /// The attribution a file that holds a port carries (MapKit.cs, GodotXform.cs ...): the marker and the engine's
        /// copyright lines, with the notice's place.
        static readonly string[] Attribution =
        {
            "Ported from the Godot Engine", "MIT", "Copyright (c) 2014-present Godot Engine contributors (see AUTHORS.md)",
            "Copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur", "Assets/WolfArena/Licences.txt",
        };

        /// A file's text with its lines joined and the comment markers at their starts dropped (`//`, `///`, `*`).
        static string Joined(string text) => Collapse(Regex.Replace(text, @"\r?\n[ \t]*(?:///|//|\*)?", " "));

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

        /// A C++ qualified name as EngineCitation finds it (Basis::operator* is found as Basis::operator).
        static readonly Regex CppName = new Regex(@"(?<![\w:])(?!global::)[A-Za-z_]\w*::~?[A-Za-z_]\w*",
            RegexOptions.CultureInvariant);

        /// Whether `text` holds the C++ name `name` whole (not Basis::xform in Basis::xform_inv).
        static bool HoldsName(string text, string name) =>
            Regex.IsMatch(text, @"(?<![\w:])" + Regex.Escape(name) + @"(?!\w)", RegexOptions.CultureInvariant);

        /// A file of the lane's code as the entry names it.
        static readonly Regex LaneFile = new Regex(@"(?:Scripts|Shaders)/[\w./-]+\.(?:cs|shader|hlsl|cginc|compute)\b",
            RegexOptions.CultureInvariant);

        /// The entry's lines ("  - " and the lines under it), each with the lane's files it names.
        static List<(string text, List<string> files)> EntryItems()
        {
            string[] lines = GodotEntry(out _).text.Split('\n');
            var items = new List<(string text, List<string> files)>();
            string current = null;
            foreach (string line in lines.Concat(new[] { "  - " }))
            {
                if (line.StartsWith("  - ", StringComparison.Ordinal))
                {
                    if (current != null)
                    {
                        string t = Collapse(current);
                        items.Add((t, LaneFile.Matches(t).Cast<Match>().Select(m => m.Value).ToList()));
                    }
                    current = line.Substring(4);
                }
                else if (current != null)
                    current += " " + line;
            }
            return items;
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
                    List<string> names = Citations(file);
                    if (names.Count > 0)
                        citing[file.Substring(WolfArena.Length + 1).Replace('\\', '/')] = names;
                }
            }
            return citing;
        }

        /// The engine citations in one code file (a full path), each once.
        static List<string> Citations(string file) =>
            EngineCitation.Matches(Joined(File.ReadAllText(file))).Cast<Match>().Select(m => m.Value)
                .Distinct(StringComparer.Ordinal).ToList();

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

        /// Each C++ routine a file of the lane cites is on the entry's line for that file, and each C++ routine a line
        /// names is cited by a file the line names: the list says which file holds which port. The second half holds
        /// every line of the entry, the other lanes' too (the ui and data lanes' ports share it): a line's files are
        /// read wherever they are.
        [Test]
        public void EachRoutine_IsOnItsFilesLine()
        {
            List<(string text, List<string> files)> items = EntryItems();
            Assert.That(items, Has.Count.GreaterThanOrEqualTo(8), "the entry's lines");
            SortedDictionary<string, List<string>> citing = CitingFiles(out _);
            var problems = new List<string>();
            foreach (KeyValuePair<string, List<string>> kv in citing)
            {
                List<string> own = items.Where(i => i.files.Contains(kv.Key)).Select(i => i.text).ToList();
                foreach (string name in kv.Value.Where(n => CppName.IsMatch(n)))
                    if (!own.Any(t => HoldsName(t, name)))
                        problems.Add(kv.Key + " ports " + name + ", which is not on its line of the entry");
            }
            // what each file a line names cites: the lane's from the scan, another lane's read here (a file that is not
            // there cites nothing; GodotEngineNotice_HasTheEnginesCopyrightAndShips names it)
            var cited = new Dictionary<string, List<string>>(citing, StringComparer.Ordinal);
            foreach (string file in items.SelectMany(i => i.files).Distinct(StringComparer.Ordinal).ToList())
                if (!cited.ContainsKey(file))
                {
                    string full = Path.Combine(WolfArena, file);
                    cited[file] = File.Exists(full) ? Citations(full) : new List<string>();
                }
            foreach ((string text, List<string> files) in items)
            {
                foreach (string name in CppName.Matches(text).Cast<Match>().Select(m => m.Value).Distinct())
                    if (!files.Any(f => cited[f].Contains(name)))
                        problems.Add("the line of " + string.Join(" and ", files) + " names " + name + ", which "
                            + (files.Count == 1 ? "that file does" : "none of them does") + " not cite");
            }
            Assert.IsEmpty(problems,
                "Licences.txt's Godot Engine entry, file by file:\n" + string.Join("\n", problems));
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

        /// Every file the entry names carries the attribution in itself (the marker, MIT, the copyright lines), so a
        /// port read alone still says whose code it is.
        [Test]
        public void FilesTheNoticeNames_CarryTheAttribution()
        {
            string text = Collapse(GodotEntry(out _).text);
            List<string> named = Regex.Matches(text, @"(?:Scripts|Shaders)/[\w./-]+\.(?:cs|shader|hlsl|cginc|compute)\b")
                .Cast<Match>().Select(m => m.Value).Distinct(StringComparer.Ordinal).ToList();
            Assert.That(named, Has.Count.GreaterThanOrEqualTo(8), "the files the entry names");
            var missing = new List<string>();
            foreach (string path in named)
            {
                string full = Path.Combine(WolfArena, path);
                if (!File.Exists(full))
                    continue;   // GodotEngineNotice_HasTheEnginesCopyrightAndShips reports it
                string body = Joined(File.ReadAllText(full));
                foreach (string part in Attribution)
                    if (!body.Contains(part))
                        missing.Add(path + ": no \"" + part + "\"");
            }
            Assert.IsEmpty(missing, "a file that holds a port of the Godot Engine carries its attribution:\n"
                + string.Join("\n", missing));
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
            // engine routines named the engine's way, the sRGB approximations' constants, the attribution
            Assert.AreEqual(new[] { "tonemap_filmic" }, found("// Godot's tonemap_filmic before its division by the white"));
            Assert.AreEqual(new[] { "ProceduralSkyMaterial" }, found("the environment's ProceduralSkyMaterial sky"));
            Assert.AreEqual(new[] { "fog_process" }, found("the depth fog of fog_process"));
            Assert.AreEqual(new[] { "0.305306011" }, found("c * (c * (c * 0.305306011 + 0.682171111) + 0.012522878)"));
            Assert.AreEqual(new[] { "0.416666667" }, found("max(1.055 * PositivePow(c, 0.416666667) - 0.055, 0.0)"));
            Assert.AreEqual(new[] { "Ported from the Godot Engine" },
                found(Joined("x.\n    /// Ported from the\n    /// Godot Engine (y), MIT")), "the attribution, also wrapped");
            Assert.IsEmpty(found("made linear with the renderer's srgb_to_linear (MapLook.SrgbToLinear)"),
                "a use of the port is no port");
            Assert.IsEmpty(found("tonemap_filmics, my_fog_process_x"), "only the whole names");
        }
    }
}
