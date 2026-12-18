// sp-release, tests only: Assets/WolfArena/Tests/Server/ServerCode.cs (WolfArena.Server.Tests).
// THE SERVER'S CODE for the suites that read it or run it with node: ServerUnitTests.PacksMatchServer
// (server/src/config.js), Wa1NodeCheckTests (Goldens/Server/check_wa1.mjs over server/src/auth.js) and
// MatchSearchLocalTests (the local match stack, Goldens/Match/local_match.mjs). The node scripts import the server's
// code by relative path, so they run from the LoneWolfArena folder that holds both: under dotnet the worktree's, above
// the run's own Goldens; in a Unity slot (uwrun mirrors only the Unity project) the one LW_SERVER_CODE names, the
// LoneWolfArena/server folder of the worktree the slot mirrors (read only), which `uwrun test` gives the Editor
// (or the caller's own):
//   LW_SERVER_CODE=<worktree>/LoneWolfArena/server uwrun test <worktree> editmode WolfArena.Server.Tests.Wa1NodeCheckTests
// Net.Protocol's MatchLocalStackTests has the same lookup (Tests/Net.Protocol/Match/ServerCode.cs): test assemblies
// share no code. Its rule's own test: ServerCodeTests.
using System;
using System.IO;
using NUnit.Framework;

namespace WolfArena.Server.Tests
{
    internal static class ServerCode
    {
        public const string EnvName = "LW_SERVER_CODE";

        /// The LoneWolfArena folder whose server/ the suites read and whose Unity/Goldens scripts they run with node:
        /// the one above the run's own Goldens (dotnet: the worktree), else LW_SERVER_CODE's (a Unity slot); null where
        /// neither holds the server's code (the caller ignores its test). A LW_SERVER_CODE that names no server's
        /// code fails the test: the run asked for it.
        public static string Tree()
        {
            string tree = Find(Golden.Root(), Environment.GetEnvironmentVariable(EnvName), out string problem);
            if (problem != null)
                Assert.Fail(problem);
            return tree;
        }

        /// Tree's rule: <goldens> the run's Goldens folder, <env> LW_SERVER_CODE's value (null or "": none). The folder
        /// two up from <goldens> when it holds the server's code; else <env>'s parent, when <env> is an absolute
        /// LoneWolfArena/server folder beside a LoneWolfArena/Unity/Goldens; else null, with <problem> saying why
        /// a value given was not taken (null when none was given).
        internal static string Find(string goldens, string env, out string problem)
        {
            problem = null;
            string above = Path.GetFullPath(Path.Combine(goldens, "..", ".."));
            if (Holds(above))
                return above;
            if (string.IsNullOrEmpty(env))
                return null;
            if (!Path.IsPathRooted(env))
            {
                problem = EnvName + " is not an absolute path (want <worktree>/LoneWolfArena/server): " + env;
                return null;
            }
            string tree = Path.GetFullPath(Path.Combine(env, ".."));
            if (!File.Exists(Path.Combine(env, "src", "index.js")) || !Holds(tree))
            {
                problem = EnvName + " names no LoneWolfArena/server beside a LoneWolfArena/Unity/Goldens: " + env;
                return null;
            }
            return tree;
        }

        /// Whether <tree> is a LoneWolfArena folder with the server's code and the Unity project's Goldens.
        static bool Holds(string tree) =>
            File.Exists(Path.Combine(tree, "server", "src", "index.js")) && Directory.Exists(Path.Combine(tree, "Unity", "Goldens"));
    }
}
