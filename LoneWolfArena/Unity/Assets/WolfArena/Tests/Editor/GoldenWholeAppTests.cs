// The goldens app's whole run, in the Editor (GoldenRunnerTests checks the runner itself; the app runs on a phone:
// `uwrun apk <worktree> <out.apk> goldens`, Tools/AGENTS.txt). A class of its own, so that asking for GoldenRunnerTests
// does not start it: `uwarm test <worktree> editmode GoldenWholeAppTests`.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Threading;
using NUnit.Framework;
using WolfArena.Goldens;

namespace WolfArena.EditorTools.Tests
{
    public class GoldenWholeAppTests
    {
        CultureInfo culture, uiCulture, defaultCulture, defaultUiCulture;

        [SetUp]
        public void SaveTheCultures()
        {
            culture = Thread.CurrentThread.CurrentCulture;
            uiCulture = Thread.CurrentThread.CurrentUICulture;
            defaultCulture = CultureInfo.DefaultThreadCurrentCulture;
            defaultUiCulture = CultureInfo.DefaultThreadCurrentUICulture;
        }

        [TearDown]
        public void PutThemBack()
        {
            Thread.CurrentThread.CurrentCulture = culture;
            Thread.CurrentThread.CurrentUICulture = uiCulture;
            CultureInfo.DefaultThreadCurrentCulture = defaultCulture;
            CultureInfo.DefaultThreadCurrentUICulture = defaultUiCulture;
        }

        /// <summary>The test assemblies uwrun builds into the goldens APK (its goldens_slot): those of the areas whose
        /// scripts have no engine references.</summary>
        internal static List<string> TestAssembliesOfTheApp()
        {
            var names = new List<string>();
            foreach (string folder in Directory.GetDirectories(Path.Combine(UnityEngine.Application.dataPath, "WolfArena", "Scripts")))
            {
                string area = Path.GetFileName(folder);
                string asmdef = Path.Combine(folder, "WolfArena." + area + ".asmdef");
                if (File.Exists(asmdef) && File.ReadAllText(asmdef).Contains("\"noEngineReferences\": true"))
                    names.Add("WolfArena." + area + ".Tests");
            }
            names.Sort(StringComparer.Ordinal);
            return names;
        }

        /// <summary>
        /// Every suite of the app passes here through its runner, in German, and the app stays under 3 minutes: a phone
        /// held awake for longer is a run nobody waits for. What counts is the processor's time, not the clock's, which on a
        /// busy machine tells only how busy it is; the processor's grows too when many programs share it, by half and more:
        /// a little over the limit on a busy machine is worth a second run on a quiet one. The suites run by themselves in
        /// every EditMode run, so this one waits to be asked for by name: when suites were given the mark, and before a
        /// goldens APK goes to a phone. Its output has the whole time and the slowest suites. Where the app gets too long,
        /// what repeats stays out (GoldenRun.LeftOut): a long test that runs no method of the game the others do not run.
        /// </summary>
        // (the framework ends a test at 3 minutes by the clock, which a busy machine takes for less than 2 of the processor's)
        [Test, Timeout(20 * 60 * 1000)]
        [Explicit("the goldens app's whole run (minutes); its suites run by themselves in every EditMode run")]
        public void EverySuitePassesInUnderThreeMinutes()
        {
            List<string> assemblies = TestAssembliesOfTheApp();
            Assert.That(assemblies, Is.EqualTo(new[]
            {
                "WolfArena.Core.Crypto.Tests", "WolfArena.Core.Rules.Tests", "WolfArena.Core.Tests", "WolfArena.Net.Protocol.Tests",
                "WolfArena.Save.Tests", "WolfArena.Server.Tests",
            }));
            GoldenRun.UseCulture(GoldenRun.Culture);
            var all = new List<SuiteResult>();
            var took = new List<(double Seconds, string Suite)>();
            Process process = Process.GetCurrentProcess();
            double Cpu()
            {
                process.Refresh();
                return process.TotalProcessorTime.TotalSeconds;
            }
            var clock = Stopwatch.StartNew();
            double start = Cpu(), last = start;
            foreach (string name in assemblies)
            {
                Assembly assembly = GoldenRun.Load(name, out SuiteResult missing);
                Assert.That(missing, Is.Null, name);
                all.AddRange(GoldenRun.Run(assembly, GoldenRun.Category, r =>
                {
                    double now = Cpu();
                    took.Add((now - last, r.Suite));
                    last = now;
                }));
            }
            double cpu = Cpu() - start;
            string S(double seconds) => seconds.ToString("0.0", CultureInfo.InvariantCulture);
            TestContext.WriteLine(GoldenRun.AllLine(all, S(cpu) + " s of the processor, " + S(clock.Elapsed.TotalSeconds) + " s by the clock"));
            took.Sort((x, y) => y.Seconds.CompareTo(x.Seconds));
            for (int i = 0; i < took.Count && i < 25; i++)
                TestContext.WriteLine(S(took[i].Seconds) + " s " + took[i].Suite);
            Assert.That(all.FindAll(r => r.Fail > 0).ConvertAll(r => r.Line), Is.Empty, "every suite of the app passes here");
            Assert.That(cpu, Is.LessThan(180.0), "the app's whole run, in seconds of the processor");
        }
    }
}
