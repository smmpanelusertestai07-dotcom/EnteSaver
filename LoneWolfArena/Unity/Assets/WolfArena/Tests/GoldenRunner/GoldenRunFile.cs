// run.txt of the goldens APK (PLAN 3.6; core): what the goldens build (Editor/GoldenBuild.cs) packed into the APK's
// StreamingAssets/GoldenRunner beside it, for the runner to read on the phone:
//     wolfarena goldens 1
//     assembly WolfArena.Core.Tests            (a test assembly the build put in; the runner runs its golden suites)
//     file 1234 Core/rng.json                  (a file of Goldens/, its size in bytes and its path under Goldens/)
// UTF-8, one entry a line, "\n" between lines; a file's path uses "/" and is the rest of its line. The runner unpacks
// the files into <its folder>/Goldens/<path> and makes <its folder> the current directory. No UnityEngine here.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace WolfArena.Goldens
{
    /// <summary>A file of Goldens/: its path under Goldens/ ("/" between folders) and its size.</summary>
    public readonly struct GoldenFile
    {
        public readonly string Path;
        public readonly long Bytes;

        public GoldenFile(string path, long bytes)
        {
            Path = path;
            Bytes = bytes;
        }
    }

    /// <summary>run.txt: the test assemblies and golden files of a goldens APK.</summary>
    public sealed class GoldenRunFile
    {
        /// <summary>Its name, in StreamingAssets/GoldenRunner.</summary>
        public const string Name = "run.txt";

        /// <summary>Its first line (the format's version).</summary>
        public const string Head = "wolfarena goldens 1";

        /// <summary>The folder (in StreamingAssets/GoldenRunner, and in the runner's folder) the golden files go in.</summary>
        public const string GoldensFolder = "Goldens";

        public readonly List<string> Assemblies = new List<string>();
        public readonly List<GoldenFile> Files = new List<GoldenFile>();

        /// <summary>The file's text (the build writes it).</summary>
        public string Format()
        {
            var text = new StringBuilder(Head).Append('\n');
            foreach (string assembly in Assemblies)
                text.Append("assembly ").Append(CheckAssembly(assembly)).Append('\n');
            foreach (GoldenFile file in Files)
            {
                if (file.Bytes < 0)
                    throw new FormatException("a negative size for " + file.Path);
                text.Append("file ").Append(file.Bytes.ToString(CultureInfo.InvariantCulture)).Append(' ')
                    .Append(CheckPath(file.Path)).Append('\n');
            }
            return text.ToString();
        }

        /// <summary>Reads the file's text; a line it does not know, or a path that could leave the Goldens folder, is a
        /// FormatException.</summary>
        public static GoldenRunFile Parse(string text)
        {
            var run = new GoldenRunFile();
            string[] lines = (text ?? "").Split('\n');
            if (lines[0].TrimEnd('\r') != Head)
                throw new FormatException("not a goldens run file (its first line is not \"" + Head + "\")");
            for (int i = 1; i < lines.Length; i++)
            {
                string line = lines[i].TrimEnd('\r');
                if (line.Length == 0)
                    continue;
                if (line.StartsWith("assembly ", StringComparison.Ordinal))
                {
                    run.Assemblies.Add(CheckAssembly(line.Substring("assembly ".Length)));
                    continue;
                }
                if (line.StartsWith("file ", StringComparison.Ordinal))
                {
                    string rest = line.Substring("file ".Length);
                    int blank = rest.IndexOf(' ');
                    if (blank <= 0 || !long.TryParse(rest.Substring(0, blank), NumberStyles.None, CultureInfo.InvariantCulture, out long bytes))
                        throw new FormatException("line " + (i + 1).ToString(CultureInfo.InvariantCulture) + ": a file line is \"file <bytes> <path>\"");
                    run.Files.Add(new GoldenFile(CheckPath(rest.Substring(blank + 1)), bytes));
                    continue;
                }
                throw new FormatException("line " + (i + 1).ToString(CultureInfo.InvariantCulture) + ": unknown (\"" + line + "\")");
            }
            return run;
        }

        /// <summary>
        /// Writes a golden file's bytes to &lt;folder&gt;/Goldens/&lt;path&gt;, making its folders; bytes that are not as
        /// many as the build packed are an IOException (a read that came back short).
        /// </summary>
        public static string Unpack(string folder, GoldenFile file, byte[] data)
        {
            if (data == null || data.LongLength != file.Bytes)
                throw new IOException(file.Path + ": " + (data == null ? "nothing" : data.LongLength.ToString(CultureInfo.InvariantCulture) + " bytes")
                                      + " read, the build packed " + file.Bytes.ToString(CultureInfo.InvariantCulture));
            string to = Path.Combine(folder, GoldensFolder, CheckPath(file.Path).Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            File.WriteAllBytes(to, data);
            return to;
        }

        /// <summary>"3 golden files (1234 bytes)": what lies in &lt;folder&gt;/Goldens, counted on the disk.</summary>
        public static string OnDisk(string folder)
        {
            string[] files = Directory.GetFiles(Path.Combine(folder, GoldensFolder), "*", SearchOption.AllDirectories);
            long bytes = 0;
            foreach (string file in files)
                bytes += new FileInfo(file).Length;
            return files.Length.ToString(CultureInfo.InvariantCulture) + (files.Length == 1 ? " golden file (" : " golden files (")
                   + bytes.ToString(CultureInfo.InvariantCulture) + " bytes)";
        }

        /// <summary>A test assembly's name: letters, digits and dots.</summary>
        static string CheckAssembly(string name)
        {
            if (string.IsNullOrEmpty(name))
                throw new FormatException("an empty assembly name");
            foreach (char c in name)
            {
                if (!(c == '.' || c == '_' || (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')))
                    throw new FormatException("not an assembly name: \"" + name + "\"");
            }
            return name;
        }

        /// <summary>A path under Goldens/: relative, "/" between its parts, none of them empty, "." or "..", no "\" or
        /// ":" and no control character (it never leaves the folder it is unpacked into).</summary>
        public static string CheckPath(string path)
        {
            if (string.IsNullOrEmpty(path))
                throw new FormatException("an empty golden file path");
            foreach (string part in path.Split('/'))
            {
                if (part.Length == 0 || part == "." || part == "..")
                    throw new FormatException("not a path under Goldens/: \"" + path + "\"");
            }
            foreach (char c in path)
            {
                if (c == '\\' || c == ':' || char.IsControl(c))
                    throw new FormatException("not a path under Goldens/: \"" + path + "\"");
            }
            return path;
        }
    }
}
