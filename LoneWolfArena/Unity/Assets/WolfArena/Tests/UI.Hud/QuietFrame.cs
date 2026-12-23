// tests only: Assets/WolfArena/Tests/UI.Hud/QuietFrame.cs (EditMode, WolfArena.UI.Hud.Tests).
// "A frame allocates nothing", measured as Tests/UI/QuietFrame.cs does it (its rule and its reasons are written there; the two
// assemblies do not see each other's code): on a loaded machine Unity's GC.Alloc recorder now and then counts an allocation of
// another thread, so a window that shows one is measured again, up to TRIES windows. A frame that allocates every time fails.
using System;
using NUnit.Framework;
using NUnit.Framework.Constraints;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace WolfArena.UI.Hud.Tests
{
    static class QuietFrame
    {
        public const int TRIES = 10;

        /// `frame` run once (Mono makes a method's literals at its first call), then measured until a window shows no allocation.
        /// `before` (not measured) puts back the state every run of the frame starts from.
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
