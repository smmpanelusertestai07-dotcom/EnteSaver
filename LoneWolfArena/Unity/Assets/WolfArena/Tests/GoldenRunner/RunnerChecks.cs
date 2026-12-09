// The golden runner's own suite (PLAN 3.6; core), run before every other one in the goldens APK: what every golden
// suite relies on, checked on the phone itself. Explicit: only a run that selects it by its category runs it (the
// runner does); the Editor's and dotnet's runs never do, and outside the runner it would be ignored anyway.
using System;
using System.Globalization;
using System.IO;
using System.Threading;
using NUnit.Framework;
using UnityEngine;

namespace WolfArena.Goldens
{
    [TestFixture, Explicit("only the golden runner runs this, in the goldens APK"), Category(GoldenRun.Category)]
    public class RunnerChecks
    {
        [SetUp]
        public void OnlyInTheRunner()
        {
            if (!GoldenRunner.Running)
                Assert.Ignore("only the golden runner runs this, in the goldens APK");
        }

        [Test]
        public void TheSuitesRunInGerman()
        {
            Assert.That(CultureInfo.CurrentCulture.Name, Is.EqualTo(GoldenRun.Culture));
            Assert.That(CultureInfo.CurrentUICulture.Name, Is.EqualTo(GoldenRun.Culture));
            // What a number's default formatting gives there: the very mistake the suites are run in German to catch.
            Assert.That(1.5.ToString(CultureInfo.CurrentCulture), Is.EqualTo("1,5"));
            Assert.That(double.Parse("1,5", CultureInfo.CurrentCulture), Is.EqualTo(1.5));
            // ... and on a thread a test starts.
            string other = null;
            var thread = new Thread(() => other = CultureInfo.CurrentCulture.Name);
            thread.Start();
            thread.Join();
            Assert.That(other, Is.EqualTo(GoldenRun.Culture), "a thread a test starts");
        }

        [Test]
        public void TheGoldensAreWhereTheSuitesLook()
        {
            // The suites walk up from the current directory to the first folder that has Goldens/.
            string goldens = Path.Combine(Directory.GetCurrentDirectory(), GoldenRunFile.GoldensFolder);
            Assert.That(Directory.Exists(goldens), Is.True, goldens);
            foreach (GoldenFile file in GoldenRunner.Unpacked)
            {
                string path = Path.Combine(goldens, file.Path.Replace('/', Path.DirectorySeparatorChar));
                Assert.That(File.Exists(path), Is.True, path);
                Assert.That(new FileInfo(path).Length, Is.EqualTo(file.Bytes), path);
            }
        }

        [Test]
        public void TheTemporaryFolderIsTheRunnersOwn()
        {
            // A suite may write in Path.GetTempPath() (Tools/AGENTS.txt, GOLDEN SUITES): on the phone the runner's own
            // folder (its TMPDIR: an Android app may have none, and the folder it then answers takes no file of the
            // app's). Found by the file, not by the path: the app's folders may be reached through a symlink.
            string name = "runner-check-" + Guid.NewGuid().ToString("N") + ".txt";
            string file = Path.Combine(Path.GetTempPath(), name);
            File.WriteAllText(file, "1,5");
            try
            {
                Assert.That(File.ReadAllText(file), Is.EqualTo("1,5"));
                Assert.That(File.Exists(Path.Combine(Directory.GetCurrentDirectory(), GoldenRunner.TemporaryFolder, name)), Is.True,
                    Path.GetTempPath() + " is not the runner's folder");
            }
            finally
            {
                File.Delete(file);
            }
        }

        [Test]
        public void TheOtherPlacesSuitesLookAnswer()
        {
            // The suites' finders also start from TestContext.CurrentContext.TestDirectory (the bin folder under
            // dotnet) and AppContext.BaseDirectory, all of them asked at once. Under IL2CPP an assembly has no file of
            // its own: this says what they answer there, and fails when asking throws (a finder that asks would
            // throw too: it must then ask the current directory alone first).
            string testDirectory = TestContext.CurrentContext.TestDirectory;
            string baseDirectory = AppContext.BaseDirectory;
            Debug.Log(GoldenRun.Prefix + "runner: NUnit's TestDirectory is \"" + testDirectory + "\", its WorkDirectory \""
                      + TestContext.CurrentContext.WorkDirectory + "\", AppContext.BaseDirectory \"" + baseDirectory + "\"");
        }
    }
}
