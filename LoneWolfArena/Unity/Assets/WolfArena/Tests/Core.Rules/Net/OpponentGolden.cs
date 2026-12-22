// The LAN duel's opponent, tests only: the files of Goldens/Duel that Goldens/Duel/make_opponent.gd wrote with the Godot
// game's own scripts (main a404eb58, Godot 4.7.2), one a part. Found and read as DuelGolden's remote.json (its readers
// D, F, L, V3 read the numbers: every one but a whole one is its double's bits), once a test run each.
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Core.Rules.Tests
{
    static class OpponentGolden
    {
        public const string Main = "a404eb58";
        static readonly Dictionary<string, GDict> loaded = new Dictionary<string, GDict>();

        /// <summary>Goldens/Duel/`fileName`, made on main at Main.</summary>
        public static GDict Load(string fileName)
        {
            if (loaded.TryGetValue(fileName, out GDict golden))
                return golden;
            string path = Find(Directory.GetCurrentDirectory(), fileName) ?? Find(TestContext.CurrentContext.TestDirectory, fileName);
            if (path == null)
                throw new FileNotFoundException("no Goldens/Duel/" + fileName + " above " + Directory.GetCurrentDirectory());
            bool parsed = GodotJson.TryParse(File.ReadAllText(path, Encoding.UTF8), out object data, out int line, out string error);
            Assert.That(parsed, Is.True, fileName + ": not JSON at line " + GStr.Num(line) + ": " + error);
            golden = (GDict)data;
            Assert.That(golden["main"], Is.EqualTo(Main), fileName + " was made on main at " + Main);
            loaded[fileName] = golden;
            return golden;
        }

        static string Find(string start, string fileName)
        {
            for (string dir = start; dir != null; dir = Path.GetDirectoryName(dir))
            {
                string path = Path.Combine(dir, "Goldens", "Duel", fileName);
                if (File.Exists(path))
                    return path;
            }
            return null;
        }
    }
}
