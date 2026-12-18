// sp-release, tests only: Assets/WolfArena/Tests/Net.Protocol/Match/ServerCode.cs (WolfArena.Net.Protocol.Tests).
// THE SERVER'S CODE for MatchLocalStackTests (the local match stack, Goldens/Match/local_match.mjs, run with node): the
// same lookup as the Server tests' (Tests/Server/ServerCode.cs, whose head says why; test assemblies share no code).
// Under dotnet the worktree's LoneWolfArena, above the run's own Goldens; in a Unity slot the one LW_SERVER_CODE names
// (the worktree's LoneWolfArena/server, read only; `uwrun test` gives it the Editor):
//   LW_SERVER_CODE=<worktree>/LoneWolfArena/server uwrun test <worktree> editmode WolfArena.Net.Protocol.Tests.Match.MatchLocalStackTests
// Its rule's own test: ServerCodeTests (the Server tests' cases).
using System;
using System.IO;
using NUnit.Framework;

namespace WolfArena.Net.Protocol.Tests.Match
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
            string tree = Find(Path.GetDirectoryName(MatchVectors.Folder), Environment.GetEnvironmentVariable(EnvName), out string problem);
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
