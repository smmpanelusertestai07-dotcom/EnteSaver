// Foundation lane: WolfArena.Core.Rules.SecureNum (scripts/secure_num.gd at the pin 19eeff1). The Godot game's own
// checks of it are tests/run_tests.gd _test_guard's first four (its speed and signed-profile checks are the data lane's
// GuardTests and GuardDictTests, its name and profile checks GameState's); tests/match_unit_check.gd has none (its
// cases are arena.gd's match_over_after and final_from, Bot.DIFF, the HUD's banners, HudLayout and LobbyFriends).
// The rest checks the C# side: where the Guard comes from, what each call draws, what it costs, and the Godot
// behaviours the port keeps on purpose (Goldens/Rules/secure_num.json has them all, SecureNumGoldenTests).
using System;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Core.Rules.Tests
{
    [TestFixture]
    public sealed class SecureNumTests
    {
        RulesLog log;
        GodotGuard guard;

        [SetUp]
        public void SetUp()
        {
            log = new RulesLog();
            // A Guard as guard.gd _ready leaves it: an odd 32-bit mask state and a 63-bit salt.
            guard = new GodotGuard(log) { MaskState = 0x6A09E667, Salt = 0x3C6EF372FE94F82B };
            Services.Reset();
            Services.Register<IGuardLink>(guard);
        }

        [TearDown]
        public void TearDown() => Services.Reset();

        /// run_tests.gd _near: within 0.001.
        static void Near(double a, double b, string what, double eps = 0.001) =>
            Assert.That(Math.Abs(a - b) <= eps, what + " (got " + a.ToString("R", CultureInfo.InvariantCulture) +
                                                ", want " + b.ToString("R", CultureInfo.InvariantCulture) + ")");

        [Test]
        public void TestGuard_SecureNumber()
        {
            // run_tests.gd _test_guard (its SecureNum part).
            var n = new SecureNum(200.0);
            Near(n.Value(), 200.0, "secure number keeps its value");
            n.SetValue(n.Value() - 37.5);
            Near(n.Value(), 162.5, "secure number arithmetic");
            int flagsBefore = guard.Flags.Count;
            n.Enc ^= 0x5A5A;                                   // n.set("_enc", int(n.get("_enc")) ^ 0x5A5A)
            Near(n.Value(), 0.0, "tampered secure number reads as 0");
            Assert.That(guard.Flags.Contains("memory"), "tampering is flagged");
            guard.Flags.RemoveRange(flagsBefore, guard.Flags.Count - flagsBefore);    // Guard.flags.resize(flags_before)
        }

        [Test]
        public void TheNumberUsesTheGuardServicesHolds()
        {
            // SecureNum.new() reaches the one Guard autoload; here the IGuardLink the App registers (RegisterData).
            var n = new SecureNum();
            Assert.That(guard.Masks, Is.EqualTo(1), "new draws one mask from the registered Guard");
            Assert.That(n.Value(), Is.EqualTo(0.0), "new() holds 0.0");
            var given = new GodotGuard { MaskState = 1 };
            var m = new SecureNum(given, 30);
            Assert.That(given.Masks, Is.EqualTo(1), "a Guard given to the constructor");
            Assert.That(guard.Masks, Is.EqualTo(1), "... is the only one the number uses");
            Assert.That(m.Value(), Is.EqualTo(30.0));
        }

        [Test]
        public void WithoutAGuardTheNumberDoesNotStart()
        {
            // Godot always has its Guard: a SecureNum made before the App registered one is a port bug.
            Services.Reset();
            var e = Assert.Throws<InvalidOperationException>(() => new SecureNum(200.0));
            Assert.That(e.Message, Does.Contain("IGuardLink"));
            Assert.Throws<ArgumentNullException>(() => new SecureNum(null, 200.0));
        }

        [Test]
        public void EveryWriteDrawsANewMaskAndReadsDrawNone()
        {
            var n = new SecureNum(200.0);
            long firstMask = n.Mask, firstEnc = n.Enc;
            Assert.That(n.Enc, Is.Not.EqualTo(200000L), "the number never sits in memory as itself (200.0 is 200000 / 1000)");
            for (int i = 0; i < 5; i++)
                Assert.That(n.Value(), Is.EqualTo(200.0));
            Assert.That(guard.Masks, Is.EqualTo(1), "reading an intact number draws no mask");
            n.SetValue(200.0);
            Assert.That(guard.Masks, Is.EqualTo(2), "each write draws one");
            Assert.That(n.Mask, Is.Not.EqualTo(firstMask), "a new mask");
            Assert.That(n.Enc, Is.Not.EqualTo(firstEnc), "the same value is a different word after each write");
            Assert.That(n.Value(), Is.EqualTo(200.0));
        }

        [Test]
        public void ADetectionFlagsMemoryOnceAndTheNumberStartsAgainAtZero()
        {
            var n = new SecureNum(162.5);
            n.Chk ^= 1;
            Assert.That(n.Value(), Is.EqualTo(0.0));
            Assert.That(guard.Flags, Is.EqualTo(new[] { "memory" }));
            Assert.That(log.Take(), Is.EqualTo(new[] { "warn: [Guard] integrity check failed: memory" }));
            Assert.That(guard.Masks, Is.EqualTo(2), "the reset to 0.0 is a write: a new mask");
            Assert.That(n.Value(), Is.EqualTo(0.0), "it reads 0 from then on");
            n.Enc ^= 3;
            Assert.That(n.Value(), Is.EqualTo(0.0));
            Assert.That(guard.Flags, Is.EqualTo(new[] { "memory" }), "Guard keeps a reason once");
            Assert.That(log.Take(), Is.Empty, "and reports it once");
            n.SetValue(30);
            Assert.That(n.Value(), Is.EqualTo(30.0), "a write after the reset holds again");
        }

        [Test]
        public void TheFlagComesBeforeTheReset()
        {
            // guard.gd emits tampered inside flag(), before value() resets the number: a listener (arena.gd ends the
            // match) that reads it then still finds it changed, is not flagged again and resets it too.
            var n = new SecureNum(50.0);
            double heard = -1.0;
            guard.Tampered += _ => heard = n.Value();
            n.Enc ^= 1;
            Assert.That(n.Value(), Is.EqualTo(0.0));
            Assert.That(heard, Is.EqualTo(0.0));
            Assert.That(guard.Masks, Is.EqualTo(3), "new, the listener's reset, then value()'s own");
            Assert.That(log.Take(), Has.Count.EqualTo(1));
        }

        [Test]
        public void SetValueKeepsThousandthsWithinAMillion()
        {
            // int(roundf(clampf(v, -1.0e6, 1.0e6) * 1000.0)), read back as raw / 1000.0.
            Assert.That(new SecureNum(1.0 / 3.0).Value(), Is.EqualTo(0.333));
            Assert.That(new SecureNum(0.0005).Value(), Is.EqualTo(0.001), "0.5 thousandths round away from zero");
            Assert.That(new SecureNum(-0.0005).Value(), Is.EqualTo(-0.001));
            Assert.That(new SecureNum(0.0004).Value(), Is.EqualTo(0.0));
            Assert.That(new SecureNum(5e6).Value(), Is.EqualTo(1.0e6));
            Assert.That(new SecureNum(double.NegativeInfinity).Value(), Is.EqualTo(-1.0e6));
            double z = new SecureNum(-0.0).Value();
            Assert.That(z == 0.0 && !double.IsNegative(z), "-0.0 reads back as 0.0");
        }

        [Test]
        public void NaNIsKeptAsGodotsX86BuildKeepsIt()
        {
            // clampf lets NaN through and int() of NaN is INT64_MIN on x86-64 (GMath's one answer everywhere; an ARM
            // phone's Godot would keep 0): NaN reads back as INT64_MIN / 1000, with no flag.
            Assert.That(new SecureNum(GMath.NAN).Value(), Is.EqualTo(long.MinValue / 1000.0));
            Assert.That(new SecureNum(double.NaN).Value(), Is.EqualTo(long.MinValue / 1000.0), "a negative NaN alike");
            Assert.That(guard.Flags, Is.Empty);
        }

        [Test]
        public void ReadingAndWritingAllocateNothing()
        {
            // HP, ammo and item counts are read every frame (AGENTS.txt: per-frame code allocates nothing).
            var n = new SecureNum(200.0);
            double sum = 0.0;
            for (int i = 0; i < 100; i++)
                sum += Touch(n);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++)
                sum += Touch(n);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.That(allocated, Is.EqualTo(0L), "bytes allocated by 1000 reads and writes");
            Assert.That(sum, Is.Not.NaN);
        }

        static double Touch(SecureNum n)
        {
            n.SetValue(n.Value() - 1.0);
            n.SetValue(n.Value() + 1.0);
            return n.Value();
        }
    }
}
