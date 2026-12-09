// World lane, tests only: the checks of a ported Godot test function (tests/run_tests.gd _check, _near). Godot runs every
// check of a function and prints a FAIL line for each one that fails; GodotChecks.All runs the checks of one [Test] the
// same way and fails it once at the end with every failing check's text (Unity's NUnit has no Assert.Multiple).
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;

namespace WolfArena.Game.Tests.World
{
    internal static class GodotChecks
    {
        [ThreadStatic] static List<string> fails;

        /// Runs `body`, whose Check and Near calls are collected; then fails with the failing ones, if any.
        public static void All(Action body)
        {
            fails = new List<string>();
            List<string> found;
            try
            {
                body();
            }
            finally
            {
                found = fails;
                fails = null;
            }
            if (found.Count > 0)
                Assert.Fail(found.Count.ToString(CultureInfo.InvariantCulture) + " check(s) failed:\n  FAIL: " + string.Join("\n  FAIL: ", found));
        }

        /// run_tests.gd _check (outside All: fails at once).
        public static void Check(bool cond, string what)
        {
            if (cond)
                return;
            if (fails == null)
                Assert.Fail(what);
            fails.Add(what);
        }

        /// run_tests.gd _near: |a - b| <= eps (0.001).
        public static void Near(double a, double b, string what, double eps = 0.001) =>
            Check(Math.Abs(a - b) <= eps, what + " (got " + a.ToString("F6", CultureInfo.InvariantCulture) + ", want "
                + b.ToString("F6", CultureInfo.InvariantCulture) + ")");
    }
}
