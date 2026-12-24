// Chars lane: the character's tree is evaluated by routines ported from the Godot Engine (MIT), whose copyright and
// permission notice go with the game: every file of the lane's code that cites engine source (a C++ name such as
// AnimationNodeOneShot::_process, or an engine source file) is named in Licences.txt's "Godot Engine" entry, each C++
// routine it cites is on that file's own line of the entry, and each file that holds a port carries the attribution.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core.Rules.Character;

namespace WolfArena.Game.Tests
{
    public class CharsLicenceTests
    {
        /// The chars lane's code, from Assets/WolfArena/: folders, or single files.
        static readonly string[] LaneCode =
        {
            "Scripts/Core.Rules/Character", "Scripts/Game/Fighters/CharacterModel.cs", "Scripts/Game/Fighters/CharacterModel.Hands.cs",
            "Scripts/Game/Fighters/CharacterModel.Look.cs", "Scripts/Game/Fighters/CharacterModel.BodyFit.cs",
            "Scripts/Editor/Import/CharacterImport.cs",
        };

        /// The lane's files that hold a port (the scan must find them).
        static readonly string[] KnownPorts =
        {
            "Scripts/Core.Rules/Character/CharacterAnimTree.cs", "Scripts/Core.Rules/Character/CharacterGait.cs",
            "Scripts/Core.Rules/Character/CharacterClips.cs",
        };

        /// A C++ qualified name or an engine source file (as WorldLicenceTests finds them).
        static readonly Regex EngineCitation = new Regex(
            @"(?<![\w:])(?!global::)[A-Za-z_]\w*::~?[A-Za-z_]\w*|(?<![\w./-])[\w/]+\.(?:cpp|h|hpp|inc|glsl)\b",
            RegexOptions.CultureInvariant);

        static readonly Regex CppName = new Regex(@"(?<![\w:])(?!global::)[A-Za-z_]\w*::~?[A-Za-z_]\w*",
            RegexOptions.CultureInvariant);

        static readonly string[] Attribution =
        {
            "Ported from the Godot Engine", "MIT", "Copyright (c) 2014-present Godot Engine contributors (see AUTHORS.md)",
            "Copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur", "Assets/WolfArena/Licences.txt",
        };

        static string WolfArena => Path.Combine(Application.dataPath, "WolfArena");

        static string Collapse(string s) => Regex.Replace(s, @"\s+", " ").Trim();

        /// A file's text with its lines joined and the comment markers at their starts dropped.
        static string Joined(string text) => Collapse(Regex.Replace(text, @"\r?\n[ \t]*(?:///|//|\*)?", " "));

        static bool HoldsName(string text, string name) =>
            Regex.IsMatch(text, @"(?<![\w:])" + Regex.Escape(name) + @"(?!\w)", RegexOptions.CultureInvariant);

        /// Licences.txt's one paragraph that starts "Godot Engine", cut into its "  - " lines (collapsed).
        static List<string> EntryLines(out string entry)
        {
            string[] lines = File.ReadAllLines(Path.Combine(WolfArena, "Licences.txt"));
            var paragraphs = new List<string>();
            var current = new List<string>();
            foreach (string line in lines.Concat(new[] { "" }))
            {
                if (line.Trim().Length == 0)
                {
                    if (current.Count > 0)
                        paragraphs.Add(string.Join("\n", current));
                    current.Clear();
                }
                else
                    current.Add(line);
            }
            List<string> godot = paragraphs.Where(p => p.StartsWith("Godot Engine", StringComparison.Ordinal)).ToList();
            Assert.AreEqual(1, godot.Count, "Licences.txt: one entry that starts \"Godot Engine\"");
            entry = Collapse(godot[0]);
            var items = new List<string>();
            string item = null;
            foreach (string line in godot[0].Split('\n').Concat(new[] { "  - " }))
            {
                if (line.StartsWith("  - ", StringComparison.Ordinal))
                {
                    if (item != null)
                        items.Add(Collapse(item));
                    item = line.Substring(4);
                }
                else if (item != null)
                    item += " " + line;
            }
            return items;
        }

        /// Every code file of the lane that cites the engine ("Scripts/..." -> the names it cites).
        static SortedDictionary<string, List<string>> CitingFiles()
        {
            var citing = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (string part in LaneCode)
            {
                string full = Path.Combine(WolfArena, part);
                IEnumerable<string> files = Directory.Exists(full)
                    ? Directory.GetFiles(full, "*.cs", SearchOption.AllDirectories)
                    : File.Exists(full) ? new[] { full } : Array.Empty<string>();
                foreach (string file in files)
                {
                    List<string> names = EngineCitation.Matches(Joined(File.ReadAllText(file))).Cast<Match>()
                        .Select(m => m.Value).Distinct(StringComparer.Ordinal).ToList();
                    if (names.Count > 0)
                        citing[file.Substring(WolfArena.Length + 1).Replace('\\', '/')] = names;
                }
            }
            return citing;
        }

        [Test]
        public void TheLanesEngineCodeIsInTheGodotEngineNotice_EachRoutineOnItsFilesLine()
        {
            List<string> items = EntryLines(out string entry);
            SortedDictionary<string, List<string>> citing = CitingFiles();
            foreach (string known in KnownPorts)
                Assert.That(citing.ContainsKey(known), known + " holds a port and cites the engine: the scan must find it");
            var problems = new List<string>();
            foreach (KeyValuePair<string, List<string>> kv in citing)
            {
                if (!entry.Contains(kv.Key))
                {
                    problems.Add(kv.Key + " cites the engine (" + string.Join(", ", kv.Value.Take(6)) + ") but is not in the entry");
                    continue;
                }
                List<string> own = items.Where(i => i.Contains(kv.Key)).ToList();
                foreach (string name in kv.Value.Where(n => CppName.IsMatch(n)))
                    if (!own.Any(t => HoldsName(t, name)))
                        problems.Add(kv.Key + " ports " + name + ", which is not on its line of the entry");
                foreach (string line in own)
                    foreach (string name in CppName.Matches(line).Cast<Match>().Select(m => m.Value).Distinct())
                        if (!kv.Value.Contains(name))
                            problems.Add("the line of " + kv.Key + " names " + name + ", which that file does not cite");
            }
            Assert.IsEmpty(problems, "Licences.txt's Godot Engine entry and the chars lane's code:\n" + string.Join("\n", problems));
        }

        [Test]
        public void ThePortsCarryTheEnginesAttribution()
        {
            foreach (string known in KnownPorts)
            {
                string text = Joined(File.ReadAllText(Path.Combine(WolfArena, known)));
                foreach (string part in Attribution)
                    Assert.That(text, Does.Contain(part), known + ": the attribution's \"" + part + "\"");
            }
        }

        /// <summary>
        /// The integration (unity/integrate): the bundle bodies under Resources/Art/character/meshy (the GLBs, ours: one for each
        /// body that the table of the looks names) are credited with one plain line in their entry among the game's own art: "made with Meshy AI (meshy.ai)".
        /// </summary>
        [Test]
        public void TheMeshyBodiesEntryCreditsMeshyAi()
        {
            var bodies = Directory.GetFiles(Path.Combine(WolfArena, "Resources/Art/character/meshy"), "*.glb").Select(Path.GetFileNameWithoutExtension);
            Assert.That(bodies, Is.EquivalentTo(Looks.All.Select(l => l.Body).Where(b => b.Length > 0)), "a body for each look that has one of its own");
            string text = File.ReadAllText(Path.Combine(WolfArena, "Licences.txt")).Replace("\r\n", "\n");
            string entry = text.Split(new[] { "\n\n" }, StringSplitOptions.None)
                .Single(p => p.StartsWith("Resources/Art/character/meshy/", StringComparison.Ordinal));
            Assert.That(entry, Does.Contain("Made for this game in Meshy"), "the game's own art");
            Assert.That(entry.Split('\n').Select(l => l.Trim()), Does.Contain("Credit: made with Meshy AI (meshy.ai)."),
                "the plain attribution line");
        }
    }
}
