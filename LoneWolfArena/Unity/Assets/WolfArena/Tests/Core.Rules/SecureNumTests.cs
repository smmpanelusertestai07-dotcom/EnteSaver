// Foundation lane: WolfArena.Core.Rules.SecureNum (scripts/secure_num.gd at 4469e3c, with the Godot game's two fixes
// after the pin 19eeff1, db1e007 and 4469e3c, that the integrator had ported before the pin moves). The Godot game's
// own checks of it are tests/run_tests.gd _test_guard's SecureNum checks at 4469e3c: its first four, the loop over
// starting values and bits of the stored word, the range's two ends, a NaN and an infinity (its speed and
// signed-profile checks are the data lane's GuardTests and GuardDictTests, its name and profile checks GameState's);
// tests/match_unit_check.gd has none (its cases are arena.gd's match_over_after and final_from, Bot.DIFF, the HUD's
// banners, HudLayout and LobbyFriends). The rest checks the C# side: where the Guard comes from, what each call
// draws, what it costs, and the Godot behaviours the port keeps on purpose (Goldens/Rules/secure_num.json has them
// all, SecureNumGoldenTests).
using System;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Core.Rules.Tests
{
    [TestFixture]
    [Category("Golden")]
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
            // db1e007: every bit of the stored word counts, from any value (0 included).
            foreach (double start in new[] { 200.0, 0.0, -50.0 })
            {
                foreach (long bit in new long[] { 0, 31, 61, 62, 63 })
                {
                    var m = new SecureNum(start);
                    m.Enc ^= 1L << (int)bit;                   // m.set("_enc", int(m.get("_enc")) ^ (1 << bit))
                    Near(m.Value(), 0.0,
                         GStr.Format("secure number %s with bit %d of its word changed reads as 0", start, bit));
                    Assert.That(guard.Flags.Contains("memory"),
                                GStr.Format("secure number %s: a change of bit %d is flagged", start, bit));
                    guard.Flags.RemoveRange(flagsBefore, guard.Flags.Count - flagsBefore);
                }
            }
            var top = new SecureNum(1.0e6);
            Near(top.Value(), 1.0e6, "the largest secure number keeps its value");
            top.SetValue(-1.0e9);
            Near(top.Value(), -1.0e6, "a secure number below the range is stored as the lowest");
            Assert.That(guard.Flags.Count == flagsBefore, "the range's own ends are never flagged");
            // 4469e3c: a NaN and an infinity are stored as numbers the range holds.
            top.SetValue(GMath.NAN);
            Near(top.Value(), 0.0, "a NaN is kept as 0 on any CPU");
            Near(new SecureNum(GMath.INF).Value(), 1.0e6, "an infinity is kept as the range's end");
            Assert.That(guard.Flags.Count == flagsBefore, "a NaN or an infinity is never flagged as an edit");
        }

        [Test]
        public void SetValuesWordsStayWithinRawMax()
        {
            // secure_num.gd's RAW_MAX, "the largest stored number set_value can make (1e6 in thousandths)": the clamp's
            // two ends are the range's own, and they read back unflagged.
            Assert.That(SecureNum.RAW_MAX, Is.EqualTo(1000000000L));
            double aboveTheClamp = BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(1.0e6) + 1);
            foreach (double v in new[] { 1.0e6, aboveTheClamp, 1.0e6 + 1.0, 1.0e300, double.PositiveInfinity })
            {
                var n = new SecureNum(v);
                Assert.That(n.Enc ^ n.Mask, Is.EqualTo(SecureNum.RAW_MAX), GStr.Format("%s is kept as the largest", v));
                Assert.That(n.Value(), Is.EqualTo(1.0e6));
                var m = new SecureNum(-v);
                Assert.That(m.Enc ^ m.Mask, Is.EqualTo(-SecureNum.RAW_MAX), GStr.Format("%s is kept as the lowest", -v));
                Assert.That(m.Value(), Is.EqualTo(-1.0e6));
            }
            Assert.That(guard.Flags, Is.Empty, "the range's own ends are never flagged");
            Assert.That(log.Take(), Is.Empty);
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
        public void ANaNIsKeptAsZeroOnEveryCpu()
        {
            // secure_num.gd set_value (4469e3c): "A NaN (a bad sum somewhere) is kept as 0 on every CPU, as an ARM
            // phone's int() keeps it: an x86 CPU's int() would give the lowest int, which value() reads as an edit."
            // is_nan comes before the clamp (clampf lets a NaN through), so a NaN of either sign and any payload is
            // stored as the word 0 and reads 0.0, unflagged, and GMath.Roundi (x86's int()) never sees one. Here
            // GDScript's NAN, the negative one (double.NaN), a signalling one and one with every bit set.
            var nans = new[]
            {
                GMath.NAN, double.NaN, BitConverter.Int64BitsToDouble(0x7FF0000000000001L),
                BitConverter.Int64BitsToDouble(-1L),
            };
            foreach (double nan in nans)
            {
                Assert.That(double.IsNaN(nan));
                var n = new SecureNum(nan);
                Assert.That(n.Enc ^ n.Mask, Is.EqualTo(0L), "a NaN's word");
                double v = n.Value();
                Assert.That(v == 0.0 && !double.IsNegative(v), "a NaN reads back as 0.0");
                n.SetValue(200.0);
                n.SetValue(n.Value() + nan);                    // fighter.gd's hp -= damage, with a bad damage
                Assert.That(n.Enc ^ n.Mask, Is.EqualTo(0L), "a bad sum's word");
                Assert.That(n.Value(), Is.EqualTo(0.0));
            }
            Assert.That(guard.Flags, Is.Empty, "a NaN is never flagged as an edit");
            Assert.That(log.Take(), Is.Empty);
            Assert.That(guard.Masks, Is.EqualTo(3 * nans.Length), "each write draws one mask; no reset after a read");
        }

        [Test, Category("NotOnThePhone")]   // (IL2CPP counts no thread's allocations)
        public void ReadingAndWritingAllocateNothing()
        {
            // HP, ammo and item counts are read every frame (AGENTS.txt: per-frame code allocates nothing).
            // Allocations.AssertNone runs the reads and writes twice: the first makes what is made once (the JIT's
            // work); the second must allocate nothing, under dotnet and in Unity's Editor alike (which may measure again).
            var n = new SecureNum(200.0);
            double sum = 0.0;
            long runs = 0;
            Allocations.AssertNone("1000 reads and writes", () =>
            {
                runs++;
                for (int i = 0; i < 1000; i++)
                    sum += Touch(n);
            });
            Assert.That(runs, Is.GreaterThanOrEqualTo(2L));
            Assert.That(sum, Is.EqualTo(runs * 1000 * 200.0), "every read gave the number back");
            Assert.That(guard.Flags, Is.Empty);
        }

        static double Touch(SecureNum n)
        {
            n.SetValue(n.Value() - 1.0);
            n.SetValue(n.Value() + 1.0);
            return n.Value();
        }
    }
}
