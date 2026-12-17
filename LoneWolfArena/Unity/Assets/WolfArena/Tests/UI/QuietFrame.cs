// tests only: Assets/WolfArena/Tests/UI/QuietFrame.cs (EditMode, WolfArena.UI.Tests).
// "A frame allocates nothing" (Unity's GC.Alloc recorder: Is.Not.AllocatingGCMemory), measured so that what other
// threads allocate meanwhile does not fail it: the frame runs once first, then is measured, and measured again while a
// window shows an allocation, up to QuietFrame.TRIES windows (TouchRouterTests' rule, now shared).
using System;
using NUnit.Framework;
using NUnit.Framework.Constraints;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// While other threads allocate, Unity's GC.Alloc recorder, though it counts the test's thread only, now and then
    /// counts an allocation that thread did not make: with a thread allocating, an empty delegate showed one in up to 142
    /// of 300 windows (TouchRouterTests). In the whole suite such threads can be the workers earlier tests leave going: a
    /// Cloud making its RSA key, a DeviceRestore deriving its keys (cloud.gd waits for its key job when it goes,
    /// NOTIFICATION_PREDELETE, and device_restore.gd for its own in end_jobs: not ported yet). So a window that shows an
    /// allocation is measured again, up to TRIES windows: a frame that allocates every time fails; one that allocates only
    /// now and then (a list that grows, work every few frames) may pass, which a test whose frame could do that checks
    /// on its own. Once the port waits for those workers, one window is enough again.
    /// </summary>
    static class QuietFrame
    {
        public const int TRIES = 10;

        /// <summary>`frame` run once (its first run's allocations are once per process: Mono's JIT makes a string for
        /// each literal of a method at its first call), then measured until a window shows no allocation, at most TRIES
        /// windows. `before` (not measured) puts back the state every run of the frame starts from.</summary>
        public static void AllocatesNothing(TestDelegate frame, string what, Action before = null)
        {
            before?.Invoke();
            frame();
            IConstraint none = ((IResolveConstraint)Is.Not.AllocatingGCMemory()).Resolve();
            for (int i = 1; i < TRIES; i++)
            {
                before?.Invoke();
                if (none.ApplyTo(frame).IsSuccess)
                    return;
            }
            before?.Invoke();
            Assert.That(frame, Is.Not.AllocatingGCMemory(), what + ": the last window, after every other one allocated");
        }
    }
}
