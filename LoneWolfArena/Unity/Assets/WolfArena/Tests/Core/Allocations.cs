// How the engine-free tests of every lane show that code which runs on every tick or frame allocates nothing (AGENTS.txt:
// per-frame code allocates nothing), on each runtime they run on: dotnet and Unity's Editor. Foundation lane, tests only.
// Outside any namespace, as CultureFixture: under dotnet the test projects that measure compile this same file
// (Dotnet/*.Tests: Compile Include ... Link="Allocations.cs"), in Unity their asmdefs reference WolfArena.Core.Tests. Its
// own tests are in TestFakesTests.
//
// WHY A SMALL COLLECTION COMES BEFORE EVERY READING (26 Dec 2026). .NET counts the bytes each thread allocates. A thread
// takes its memory in buffers of about 8 KB and cuts its objects from them; its count is the buffers it took, less the
// unused rest of the last one. An ordinary collection takes the buffer away and sets the count right. A BACKGROUND
// collection (it marks the old objects on a thread of its own while the tests run on) takes it away too when its marking
// ends, and leaves the unused rest in the count (the runtime's gc.cpp: fix_allocation_context, void_allocation). A test
// that allocated nothing then read up to 8 KB, now and then, and only in a run of many tests: MatchClockTests on GitHub
// 2,896 bytes one day (a buffer's 8,200 less the test's own five arrays of 1,048 and a delegate of 64) and 5,960 another.
// After a collection of the youngest objects (GC.Collect(0)) the thread holds no buffer, and code that allocates nothing
// takes none: there is no rest that could be counted. So the limit stays 0 bytes, exactly, at the first reading; the
// lowest of some readings would not see what is made only once, in the middle of a match.
//
// THE EDITOR MEASURES AGAIN, up to WINDOWS times, until it sees nothing (Tests/UI/QuietFrame's rule): its recorder counts
// more than a frame's garbage. Now and then it counts what another thread allocated (beside a thread that allocates, an
// empty delegate showed something in 47 of 300 windows; without one in none). And what a program makes once, such as a
// table at its first use, falls to whichever test comes first: MatchSocketTests was red when its class ran first and green
// after others (3 allocations in the first window, none in the second). What the code makes once is dotnet's to see: every
// test that measures here runs there too, and there the first reading counts.
using System;
using System.Globalization;
using NUnit.Framework;

/// How a test shows that code allocates nothing. .NET (dotnet test) counts the bytes each thread allocates
/// (GC.GetAllocatedBytesForCurrentThread); Unity's Editor runtime (Mono, with its Boehm collector) counts none, so there
/// the Test Framework's GC.Alloc recorder measures (UnityEngine.TestTools.Constraints' AllocatingGCMemory). Either one must
/// first see a 1 KB array, else its "nothing" would prove nothing: a runtime where neither does fails the test (it never
/// passes unmeasured).
public static class Allocations
{
    /// How often the Editor measures, at most, before it calls the allocations it sees the code's.
    const int WINDOWS = 10;

    static byte[] sink;

    /// `body` runs `times` times over and must allocate nothing on this thread. It runs once before that, to warm it (what
    /// is made once: the JIT's work, the texts kept for later); `warm` false leaves that out: for a test that has warmed
    /// its code itself and measures the very first run of `body`. `before`, not measured itself, goes ahead of the warming
    /// run and of every measurement: it puts back what the runs use up. `what` names the measured runs in the test's output
    /// and in its failure.
    public static void AssertNone(string what, Action body, int times = 1, bool warm = true, Action before = null)
    {
        if (warm)
        {
            before?.Invoke();
            body();
        }
        long probe = Probe();
        if (probe >= 4 * 1024)
        {
            before?.Invoke();
            long n = Read(body, times);
            string more = "";
            if (n != 0)
            {
                // (a failure tells what the same runs allocate once more: 0 is something made once, no garbage of every frame)
                before?.Invoke();
                more = " (once more: " + Int(Read(body, times)) + ")";
            }
            Assert.That(n, Is.EqualTo(0L), "bytes allocated by " + what + more);
            TestContext.WriteLine(what + ": 0 bytes allocated (GC.GetAllocatedBytesForCurrentThread)");
            return;
        }
#if UNITY_5_3_OR_NEWER
        // (Unity's own are named in full: a `using` of their namespace would make every Is in this file ambiguous.)
        TestContext.WriteLine("GC.GetAllocatedBytesForCurrentThread counted " + Int(probe) + " of 4096 bytes: " +
                              "Unity's GC.Alloc recorder measures instead");
        Assert.That(() => { sink = new byte[1024]; }, UnityEngine.TestTools.Constraints.Is.AllocatingGCMemory(),
            "Unity's GC.Alloc recorder, given a 1 KB array");
        TestDelegate runs = () => { for (int i = 0; i < times; i++) body(); };
        var recorder = new UnityEngine.TestTools.Constraints.AllocatingGCMemoryConstraint();
        var seen = new NUnit.Framework.Internal.TextMessageWriter();    // (how many, window by window)
        for (int window = 1; window <= WINDOWS; window++)
        {
            before?.Invoke();
            var allocated = recorder.ApplyTo(runs);
            if (!allocated.IsSuccess)
            {
                TestContext.WriteLine(what + ": no GC.Alloc in window " + Int(window) + " (Unity's GC.Alloc recorder)");
                TestContext.Write(seen);
                return;
            }
            allocated.WriteMessageTo(seen);
        }
        Assert.Fail(what + ": Unity's GC.Alloc recorder saw allocations in each of " + Int(WINDOWS) + " windows" +
                    Environment.NewLine + seen);
#else
        Assert.Fail("GC.GetAllocatedBytesForCurrentThread counted " + Int(probe) + " of 4096 bytes on this runtime, " +
                    "and nothing else here measures " + what);
#endif
    }

    /// Whether this runtime counts a thread's bytes, so that Bytes can tell them: .NET does, Unity's Mono does not.
    public static bool Counts => Probe() >= 4 * 1024;

    /// The bytes `body` allocates on this thread, run `times` times over after one run that warms it: for code that does
    /// allocate and is held against other code. (Nothing at all: AssertNone.) Such code holds a buffer from its first
    /// object on, so a background collection may still leave a rest in the count. It only ever adds: the lowest of three
    /// readings is the right one.
    public static long Bytes(Action body, int times = 1)
    {
        Assert.That(Counts, Is.True, "this runtime counts no thread's bytes");
        body();
        long lowest = Read(body, times);
        for (int i = 0; i < 2; i++)
            lowest = Math.Min(lowest, Read(body, times));
        return lowest;
    }

    static long Probe()
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 4; i++)
            sink = new byte[1024];
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    static long Read(Action body, int times)
    {
        GC.Collect(0);      // (the thread's buffer goes: see the top)
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < times; i++)
            body();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    static string Int(long x) => x.ToString(CultureInfo.InvariantCulture);
}
