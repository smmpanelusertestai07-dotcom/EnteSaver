// Data lane: the Godot Engine's own routines in the lane's code carry the engine's MIT notice. The MIT licence asks that
// its copyright and permission notice go with copies or substantial portions; BRIEF rule 4 and PLAN 5 say whoever adds
// code made by others names it in Assets/WolfArena/Licences.txt in the same commit. The data lane ports a few engine
// routines so the Unity game reads the files, answers the OS calls and places the sounds as the Godot game does
// (Tools/ported_from/data.txt lists them). This test finds every file of the lane's code that cites engine source (a C++
// name such as OS::has_feature, or an engine source file such as core/os/os.cpp: found the way the world lane's
// WorldLicenceTests finds them in its code) and checks that Licences.txt's "Godot Engine" entry names the file and every
// routine and engine file it cites. The entry's own rules (it ships, it is marked NOTICE with the engine's copyright
// lines, every file it names exists and carries the attribution) are WorldLicenceTests'.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

namespace WolfArena.App.Tests
{
    public class DataLicenceTests
    {
        /// The data lane's code (lanes/data.txt OWNS), from Assets/WolfArena/: folders, or single files.
        static readonly string[] LaneCode =
        {
            "Scripts/Save", "Scripts/Core.Rules/SaveTables", "Scripts/App/Platform", "Scripts/App/RegisterPlatform.cs",
            "Scripts/App/RegisterData.cs", "Scripts/App/RegisterAudio.cs", "Scripts/App/BuildKeys.cs", "Scripts/Game/Audio",
        };

        /// In a folder of LaneCode but another lane's (lanes/data.txt OWNS: Scripts/Save/HudLayout is the hud lane's).
        static readonly string[] OtherLanes = { "Scripts/Save/HudLayout/" };

        /// The files that hold the lane's ports of engine routines today (Tools/ported_from/data.txt), so the finder is
        /// known to see them.
        static readonly string[] KnownPorts =
        {
            "Scripts/App/Platform/FileStore.cs", "Scripts/App/Platform/OsCalls.cs", "Scripts/App/Platform/Platform.cs",
            "Scripts/Game/Audio/Audio.cs",
        };

        static readonly string[] CodeExtensions = { ".cs", ".shader", ".hlsl", ".cginc", ".compute" };

        /// WorldLicenceTests' finder for C# code: a C++ qualified name (the engine is C++; C# itself writes `::` only
        /// after `global`), an engine source file, or the attribution a port carries.
        static readonly Regex EngineCitation = new Regex(
            @"(?<![\w:])(?!global::)[A-Za-z_]\w*::~?[A-Za-z_]\w*|(?<![\w./-])[\w/]+\.(?:cpp|h|hpp|inc|glsl)\b"
            + @"|Ported from the Godot Engine",
            RegexOptions.CultureInvariant);

        const string Attribution = "Ported from the Godot Engine";

        static string WolfArena => Path.Combine(Application.dataPath, "WolfArena");

        static string Collapse(string s) => Regex.Replace(s, @"\s+", " ").Trim();

        /// A file's text with its lines joined and the comment markers at their starts dropped, so a name may wrap.
        static string Joined(string text) => Collapse(Regex.Replace(text, @"\r?\n[ \t]*(?:///|//|\*)?", " "));

        /// The paragraph of Licences.txt that starts "Godot Engine" (blank lines between paragraphs).
        static string GodotEntry()
        {
            string[] lines = File.ReadAllLines(Path.Combine(WolfArena, "Licences.txt"));
            var entries = new List<string>();
            int start = -1;
            for (int i = 0; i <= lines.Length; i++)
            {
                bool blank = i == lines.Length || lines[i].Trim().Length == 0;
                if (!blank && start < 0)
                    start = i;
                if (blank && start >= 0)
                {
                    if (lines[start].StartsWith("Godot Engine", StringComparison.Ordinal))
                        entries.Add(string.Join("\n", lines, start, i - start));
                    start = -1;
                }
            }
            Assert.AreEqual(1, entries.Count, "Licences.txt: one entry that starts \"Godot Engine\"");
            return Collapse(entries[0]);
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
                    string path = file.Substring(WolfArena.Length + 1).Replace('\\', '/');
                    if (!CodeExtensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase)
                        || OtherLanes.Any(o => path.StartsWith(o, StringComparison.Ordinal)))
                        continue;
                    read++;
                    List<string> names = EngineCitation.Matches(Joined(File.ReadAllText(file))).Cast<Match>()
                        .Select(m => m.Value).Distinct(StringComparer.Ordinal).ToList();
                    if (names.Count > 0)
                        citing[path] = names;
                }
            }
            return citing;
        }

        static void EditorOnly()
        {
            if (!Application.isEditor)
                Assert.Ignore("reads the project's source: the Editor only");
        }

        [Test]
        public void EngineCodeInTheLanesFiles_IsInTheGodotEngineNotice()
        {
            EditorOnly();
            string entry = GodotEntry();
            SortedDictionary<string, List<string>> citing = CitingFiles(out int read);
            Assert.Greater(read, 10, "the lane's code was read");
            foreach (KeyValuePair<string, List<string>> kv in citing)
                TestContext.WriteLine(kv.Key + ": " + string.Join(", ", kv.Value));
            Assert.That(citing.Keys, Is.SupersetOf(KnownPorts), "the finder sees the lane's ports");
            var missing = citing.Where(kv => !entry.Contains(kv.Key))
                .Select(kv => kv.Key + " (it cites " + string.Join(", ", kv.Value.Take(6)) + ")").ToList();
            Assert.IsEmpty(missing, "code ported from the Godot Engine (MIT) must be named in Licences.txt's \"Godot "
                + "Engine\" entry, so its notice ships with the game:\n" + string.Join("\n", missing));
        }

        /// The entry says what each file ports: every engine routine and engine file the lane's code cites is in it.
        [Test]
        public void EveryRoutineTheLanesFilesCite_IsInTheGodotEngineNotice()
        {
            EditorOnly();
            string entry = GodotEntry();
            var missing = new List<string>();
            foreach (KeyValuePair<string, List<string>> kv in CitingFiles(out _))
                foreach (string name in kv.Value)
                    if (name != Attribution && !entry.Contains(name))
                        missing.Add(kv.Key + ": " + name);
            Assert.IsEmpty(missing, "the \"Godot Engine\" entry of Licences.txt names what each file ports:\n"
                + string.Join("\n", missing));
        }

        /// The finder itself, on the lane's kinds of text: what it must find and what it must leave alone.
        [Test]
        public void EngineCitation_FindsCppNamesAndEngineFiles()
        {
            string[] found(string s) => EngineCitation.Matches(Joined(s)).Cast<Match>().Select(m => m.Value).ToArray();
            Assert.AreEqual(new[] { "OS::has_feature", "core/os/os.cpp" }, found("/// OS::has_feature (core/os/os.cpp)."));
            Assert.AreEqual(new[] { "AudioStreamPlayer3D::_get_attenuation_db" },
                found("the attenuation of AudioStreamPlayer3D::_get_attenuation_db, in dB"));
            Assert.AreEqual(new[] { "Ported from the Godot Engine" },
                found("x.\n        /// Ported from the\n        /// Godot Engine (y), MIT"), "the attribution, also wrapped");
            Assert.IsEmpty(found("global::System.Math.Exp(x); res://build_keys.gd; user://settings.json"), "C# and the game's files");
            Assert.IsEmpty(found("FileAccess.get_file_as_string, OS.get_unique_id(), Screen.height, Goldens/Save/audio.json"),
                "GDScript's calls and other files");
        }
    }
}
