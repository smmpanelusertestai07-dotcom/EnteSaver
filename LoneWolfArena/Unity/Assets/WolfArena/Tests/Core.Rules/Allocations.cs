// Foundation lane, tests only: AGENTS.txt's "per-frame code allocates nothing", as Core.Rules' tests check it
// (ArenaRulesTests, BotRulesTests, SecureNumTests) on each runtime they run on: dotnet and Unity's Editor. The unet
// lane's MatchInputPackerTests.NothingIsAllocatedPerTick measures the same way.
using System;
using System.Globalization;
using NUnit.Framework;

namespace WolfArena.Core.Rules.Tests
{
    /// How a test shows that code a fight runs on every tick allocates nothing. .NET (dotnet test) counts the bytes
    /// each thread allocates (GC.GetAllocatedBytesForCurrentThread); Unity's Editor runtime (Mono, with its Boehm
    /// collector) counts none, so there the Test Framework's GC.Alloc recorder measures
    /// (UnityEngine.TestTools.Constraints' AllocatingGCMemory). Either one must first see a 1 KB array, else its
    /// "nothing" would prove nothing: a runtime where neither does fails the test (it never passes unmeasured).
    internal static class Allocations
    {
        static byte[] sink;

        /// Runs `ticks` twice: once to warm it (what is made once: the JIT's work, the texts kept for later), then
        /// measured, when it must allocate nothing. `what` names that run in the test's output and its failure.
        public static void AssertNone(string what, Action ticks)
        {
            ticks();
            long probe = Counted(() => sink = new byte[1024], 4);
            if (probe >= 4 * 1024)
            {
                long n = Counted(ticks, 1);
                Assert.That(n, Is.EqualTo(0L), "bytes allocated by " + what);
                TestContext.WriteLine(what + ": 0 bytes allocated (GC.GetAllocatedBytesForCurrentThread)");
                return;
            }
#if UNITY_5_3_OR_NEWER
            // (Unity's Is and its extension method are named in full: a `using` of their namespace would make every
            // Is in this file ambiguous.)
            TestContext.WriteLine("GC.GetAllocatedBytesForCurrentThread counted " + Int(probe) + " of 4096 bytes: " +
                                  "Unity's GC.Alloc recorder measures instead");
            Assert.That(() => { sink = new byte[1024]; }, UnityEngine.TestTools.Constraints.Is.AllocatingGCMemory(),
                "Unity's GC.Alloc recorder, given a 1 KB array");
            Assert.That(() => ticks(), UnityEngine.TestTools.Constraints.ConstraintExtensions.AllocatingGCMemory(Is.Not),
                what + " (Unity's GC.Alloc recorder)");
            TestContext.WriteLine(what + ": no GC.Alloc (Unity's GC.Alloc recorder)");
#else
            Assert.Fail("GC.GetAllocatedBytesForCurrentThread counted " + Int(probe) + " of 4096 bytes on this runtime, " +
                        "and nothing else here measures " + what);
#endif
        }

        static long Counted(Action body, int times)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < times; i++)
                body();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        static string Int(long x) => x.ToString(CultureInfo.InvariantCulture);
    }
}
