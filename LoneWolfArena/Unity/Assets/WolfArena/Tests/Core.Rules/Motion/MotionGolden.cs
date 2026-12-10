using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Core.Rules.Tests
{
    /// <summary>
    /// The arena lane's goldens (Goldens/Arena, written by Godot 4.7.2 at the pin with Goldens/Arena/make_motion.gd)
    /// for the engine-free tests: the folder is found by walking up from the working directory (the project folder
    /// in Unity, the test binaries' folder under dotnet) to the first folder holding Goldens/; the text is read with
    /// the foundation's GodotJson (an object is a GDict, an array a List of object, a number a double).
    /// </summary>
    static class MotionGolden
    {
        public const string Pin = "19eeff1";

        public static GDict Load(string fileName)
        {
            string path = Find(Directory.GetCurrentDirectory(), fileName) ?? Find(TestContext.CurrentContext.TestDirectory, fileName);
            if (path == null)
                throw new FileNotFoundException("no Goldens/Arena/" + fileName + " above " + Directory.GetCurrentDirectory());
            bool parsed = GodotJson.TryParse(File.ReadAllText(path, Encoding.UTF8), out object data, out int line, out string error);
            Assert.That(parsed, Is.True, fileName + ": not JSON at line " + GStr.Num(line) + ": " + error);
            var golden = Obj(data);
            Assert.That(golden["pin"], Is.EqualTo(Pin), fileName + " was made at the pin");
            return golden;
        }

        static string Find(string start, string fileName)
        {
            for (string dir = start; dir != null; dir = Path.GetDirectoryName(dir))
            {
                string path = Path.Combine(dir, "Goldens", "Arena", fileName);
                if (File.Exists(path))
                    return path;
            }
            return null;
        }

        public static GDict Obj(object o) => (GDict)o;
        public static List<object> List(object o) => (List<object>)o;
        public static double D(object o) => (double)o;
        public static float F(object o) => (float)(double)o;
        public static string S(object o) => (string)o;
    }
}
