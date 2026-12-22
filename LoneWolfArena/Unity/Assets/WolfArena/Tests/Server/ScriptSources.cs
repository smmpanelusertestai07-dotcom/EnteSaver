// The test-world build, tests only: Assets/WolfArena/Tests/Server/ScriptSources.cs (WolfArena.Server.Tests). THE GAME'S
// OWN SOURCES as a test reads them: every .cs file under Assets/WolfArena/Scripts that goes into the app (not the Editor's
// tools), with its comments blanked and its strings kept, so that a rule about what the code names or opens is held to the
// code and not to a comment. Read once a run. Used by OpenPlacesTests and TestWorldBuildTests.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace WolfArena.Server.Tests
{
    public static class ScriptSources
    {
        static SortedDictionary<string, string> code;

        /// <summary>Each file's path under Scripts ("Net/Http/UnityHttp.cs") and its code, comments blanked, in order.</summary>
        public static IReadOnlyDictionary<string, string> All
        {
            get
            {
                if (code != null)
                    return code;
                var all = new SortedDictionary<string, string>(StringComparer.Ordinal);
                string root = Path.Combine(Path.GetDirectoryName(Golden.Root()) ?? "", "Assets", "WolfArena", "Scripts");
                foreach (string file in Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories))
                {
                    string name = file.Substring(root.Length + 1).Replace('\\', '/');
                    if (!name.StartsWith("Editor/", StringComparison.Ordinal))
                        all[name] = Code(File.ReadAllText(file));
                }
                return code = all;
            }
        }

        /// <summary>C# without its comments (each is one space), its strings and characters as they stand.</summary>
        public static string Code(string text)
        {
            var o = new StringBuilder(text.Length);
            int i = 0;
            while (i < text.Length)
            {
                char c = text[i];
                char next = i + 1 < text.Length ? text[i + 1] : '\0';
                int end;
                if (c == '/' && next == '/')
                {
                    end = text.IndexOf('\n', i);
                    i = end < 0 ? text.Length : end;
                    o.Append(' ');
                    continue;
                }
                if (c == '/' && next == '*')
                {
                    end = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                    i = end < 0 ? text.Length : end + 2;
                    o.Append(' ');
                    continue;
                }
                if (c == '"')
                    end = StringEnd(text, i);
                else if (c == '\'')
                    end = CharEnd(text, i);
                else
                    end = i + 1;
                o.Append(text, i, end - i);
                i = end;
            }
            return o.ToString();
        }

        // where the string that starts at `at` ends (after its last quote): "..." with \ escapes, or @"..." with "" in it
        static int StringEnd(string text, int at)
        {
            bool verbatim = at > 0 && (text[at - 1] == '@' || (text[at - 1] == '$' && at > 1 && text[at - 2] == '@'));
            int i = at + 1;
            while (i < text.Length)
            {
                if (verbatim && text[i] == '"')
                {
                    if (i + 1 >= text.Length || text[i + 1] != '"')
                        return i + 1;
                    i += 2;
                }
                else if (!verbatim && text[i] == '\\')
                    i += 2;
                else if (!verbatim && (text[i] == '"' || text[i] == '\n'))
                    return i + 1;
                else
                    i++;
            }
            return text.Length;
        }

        // where the character that starts at `at` ends: 'x', '\n', '\u0041' (a quote that is none of these: itself alone)
        static int CharEnd(string text, int at)
        {
            int from = at + 1 < text.Length && text[at + 1] == '\\' ? at + 3 : at + 2;
            for (int i = from; i < text.Length && i <= at + 11; i++)
            {
                if (text[i] == '\'')
                    return i + 1;
            }
            return at + 1;
        }
    }
}
