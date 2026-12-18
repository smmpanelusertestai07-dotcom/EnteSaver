// sp-release, tests only: Assets/WolfArena/Tests/Server/ServerCodeTests.cs (WolfArena.Server.Tests).
// ServerCode's rule (where the node suites find the server's code), on folders of the test's own: the run's own
// LoneWolfArena first, LW_SERVER_CODE only where that has none, and a LW_SERVER_CODE that names no server's code
// refused with the reason. Net.Protocol's copy of the rule (Tests/Net.Protocol/Match/ServerCode.cs) has the same cases
// in its own ServerCodeTests.
using System;
using System.IO;
using NUnit.Framework;

namespace WolfArena.Server.Tests
{
    public class ServerCodeTests
    {
        string root;

        [SetUp]
        public void MakeFolders()
        {
            root = Path.Combine(Path.GetTempPath(), "wa-servercode-" + Guid.NewGuid().ToString("N"));
            Tree("slot", withServer: false);     // a Unity slot: the project alone
            Tree("wt", withServer: true);        // a worktree: the project and the server's code beside it
            Tree("other", withServer: true);     // another worktree
            Directory.CreateDirectory(Path.Combine(root, "loose", "server", "src"));
            File.WriteAllText(Path.Combine(root, "loose", "server", "src", "index.js"), "");   // no Unity/Goldens beside it
        }

        [TearDown]
        public void RemoveFolders()
        {
            if (root != null && Directory.Exists(root))
                Directory.Delete(root, true);
        }

        void Tree(string name, bool withServer)
        {
            Directory.CreateDirectory(Path.Combine(root, name, "LoneWolfArena", "Unity", "Goldens"));
            if (!withServer)
                return;
            Directory.CreateDirectory(Path.Combine(root, name, "LoneWolfArena", "server", "src"));
            File.WriteAllText(Path.Combine(root, name, "LoneWolfArena", "server", "src", "index.js"), "");
        }

        string Goldens(string name) => Path.Combine(root, name, "LoneWolfArena", "Unity", "Goldens");

        string LoneWolfArena(string name) => Path.Combine(root, name, "LoneWolfArena");

        [Test]
        public void TheRunsOwnServerCodeComesFirst()
        {
            Assert.That(ServerCode.Find(Goldens("wt"), null, out string problem), Is.EqualTo(LoneWolfArena("wt")));
            Assert.That(problem, Is.Null);
            Assert.That(ServerCode.Find(Goldens("wt"), Path.Combine(LoneWolfArena("other"), "server"), out problem), Is.EqualTo(LoneWolfArena("wt")),
                "the code beside the run's own project wins over LW_SERVER_CODE (dotnet in a worktree)");
            Assert.That(problem, Is.Null);
            Assert.That(ServerCode.Find(Goldens("wt"), "not/a/path", out problem), Is.EqualTo(LoneWolfArena("wt")),
                "LW_SERVER_CODE is not even looked at then");
            Assert.That(problem, Is.Null);
        }

        [Test]
        public void ASlotTakesTheServerCodeTheRunNames()
        {
            string server = Path.Combine(LoneWolfArena("wt"), "server");
            Assert.That(ServerCode.Find(Goldens("slot"), server, out string problem), Is.EqualTo(LoneWolfArena("wt")));
            Assert.That(problem, Is.Null);
            Assert.That(ServerCode.Find(Goldens("slot"), server + Path.DirectorySeparatorChar, out problem), Is.EqualTo(LoneWolfArena("wt")),
                "with a separator at the end");
            Assert.That(problem, Is.Null);
            Assert.That(ServerCode.Find(Goldens("slot"), null, out problem), Is.Null, "none named: the suites are ignored");
            Assert.That(problem, Is.Null);
            Assert.That(ServerCode.Find(Goldens("slot"), "", out problem), Is.Null, "an empty one counts as none");
            Assert.That(problem, Is.Null);
        }

        [Test]
        public void AServerCodeThatIsNoneIsRefusedWithTheReason()
        {
            foreach (string wrong in new[]
            {
                Path.Combine("wt", "LoneWolfArena", "server"),                 // not absolute
                LoneWolfArena("wt"),                                            // the tree, not its server/
                Path.Combine(LoneWolfArena("slot"), "server"),                  // no server's code there
                Path.Combine(root, "loose", "server"),                          // no Unity/Goldens beside it
                Path.Combine(LoneWolfArena("wt"), "Unity"),                     // another folder of the tree
            })
            {
                Assert.That(ServerCode.Find(Goldens("slot"), wrong, out string problem), Is.Null, wrong);
                Assert.That(problem, Does.StartWith(ServerCode.EnvName + " "), wrong);
                StringAssert.Contains(wrong, problem, "the problem names the value: " + wrong);
            }
        }
    }
}
