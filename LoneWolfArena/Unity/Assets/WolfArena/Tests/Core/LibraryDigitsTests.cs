// tests lane, tests only: Assets/WolfArena/Tests/Core/LibraryDigitsTests.cs. LibraryDigits, the only thing that may loosen
// a comparison of Pcg32Tests, is held to its word: on the machine that wrote the goldens it loosens nothing; with a
// library that gives cos or log another last digit (Android's does) a value of the global randfn may stand two steps
// beside the golden and no third, and every other number of the generator stays exact there too.
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;

namespace WolfArena.Core.Tests
{
    [TestFixture]
    [Category("Golden")]
    public sealed class LibraryDigitsTests
    {
        static readonly LibraryDigits.Asked[] COS = LibraryDigits.COS, LOG = LibraryDigits.LOG;

        /// A library that gives the goldens' machine's answers, but for input `other`: `steps` steps beside its own.
        static Func<double, double> Library(LibraryDigits.Asked[] table, int other = -1, long steps = 0) => input =>
        {
            for (int i = 0; i < table.Length; i++)
            {
                if (Goldens.Same(table[i].In, input)) return i == other ? Beside(table[i].Answer, steps) : table[i].Answer;
            }
            throw new ArgumentException("not an input of the table");
        };

        static double Beside(double x, long steps) => BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(x) + steps);

        static readonly LibraryDigits GoldensMachine = new LibraryDigits(Library(COS), Library(LOG));

        /// Android's: another last digit for some answers of cos, none for log.
        static readonly LibraryDigits Phone = new LibraryDigits(Library(COS, 0, 1), Library(LOG));

        /// The two global randfn values of the golden that end one step beside it with Android's library: the golden's
        /// value and the phone's (their cos is COS[0] and COS[1]).
        static readonly (string Seed, int At, string Phone)[] PhonesValues =
        {
            ("12345", 0, "bffa5b2b1607dfe9"), ("-9223372036854775808", 3, "3fd68f9b985fbdc6"),
        };

        static double Golden(string seed, int at)
        {
            foreach (Dictionary<string, object> row in (List<object>)Goldens.Load("rng.json")["global"])
            {
                if ((string)row["call"] == "randfn" && (string)row["seed"] == seed && Goldens.Bits(((List<object>)row["args"])[1]) == 1.0)
                    return Goldens.Bits(((List<object>)row["values"])[at]);
            }
            throw new KeyNotFoundException("rng.json has no global randfn row of seed " + seed);
        }

        static bool Mismatched(string call, double golden, double got, LibraryDigits library)
        {
            var bad = new Mismatches("LibraryDigitsTests");
            Pcg32Tests.CheckGlobal(bad, "a value", "value 0", call, golden, got, library);
            return bad.Count > 0;
        }

        [Test, Category("NotOnThePhone")]   // (a phone's library is another one: there the next tests say what passes)
        public void OnTheMachineThatWroteTheGoldensNothingIsLoosened()
        {
            Assert.That(LibraryDigits.Here.CosDiffers, Is.False, "cos: this machine gives the stored answers");
            Assert.That(LibraryDigits.Here.LogDiffers, Is.False, "log: this machine gives the stored answers");
            foreach (LibraryDigits.Asked asked in COS)
                Assert.That(Goldens.BitsOf(Math.Cos(asked.In)), Is.EqualTo(Goldens.BitsOf(asked.Answer)));
            foreach (LibraryDigits.Asked asked in LOG)
                Assert.That(Goldens.BitsOf(Math.Log(asked.In)), Is.EqualTo(Goldens.BitsOf(asked.Answer)));
            foreach (var (seed, at, phone) in PhonesValues)
                Assert.That(Mismatched("randfn", Golden(seed, at), Goldens.Bits(phone), LibraryDigits.Here), Is.True, "one step beside is a mismatch here");
        }

        [Test]
        public void TheTwoRandfnValuesOfAPhonePassWithItsLibraryAndOnlyThere()
        {
            foreach (var (seed, at, phone) in PhonesValues)
            {
                double golden = Golden(seed, at), got = Goldens.Bits(phone);
                Assert.That(LibraryDigits.Steps(golden, got), Is.EqualTo(1L), seed);
                Assert.That(Mismatched("randfn", golden, got, Phone), Is.False, seed);
                Assert.That(Mismatched("randfn", golden, got, GoldensMachine), Is.True, seed);
            }
        }

        [Test]
        public void EveryOtherNumberStaysExactOnEveryPhone()
        {
            // randf_range is a double too, and randf a float32: neither asks the C library, so neither has a step to spare.
            foreach (string call in new[] { "randf", "randf_range" })
            {
                Assert.That(Mismatched(call, 0.25, 0.25, Phone), Is.False, call);
                Assert.That(Mismatched(call, 0.25, Beside(0.25, 1), Phone), Is.True, call);
            }
        }

        [Test]
        public void TwoStepsPassWhereTheLibraryDiffersAndThreeNever()
        {
            foreach (double golden in new[] { 1.6472, -0.3525, 5e-324 * 10, 1.0, 10.0, -2.5 })
            {
                foreach (long steps in new long[] { -4, -3, -2, -1, 0, 1, 2, 3, 4 })
                {
                    double got = Beside(golden, steps);
                    string what = golden.ToString("R", CultureInfo.InvariantCulture) + ", " + steps.ToString(CultureInfo.InvariantCulture) + " steps beside";
                    Assert.That(LibraryDigits.Steps(golden, got), Is.EqualTo(Math.Abs(steps)), what);
                    Assert.That(LibraryDigits.Passes(golden, got, true), Is.EqualTo(Math.Abs(steps) <= 2), what + ", a library that differs");
                    Assert.That(LibraryDigits.Passes(golden, got, false), Is.EqualTo(steps == 0), what + ", a library that does not");
                }
            }
        }

        [Test]
        public void AnotherSignAnInfinityOrNotANumberIsNoLastDigit()
        {
            foreach (var (a, b) in new[]
            {
                (0.0, -0.0), (double.Epsilon, -double.Epsilon), (double.MaxValue, double.PositiveInfinity), (1.0, double.NaN),
                (double.NaN, 1.0), (double.NegativeInfinity, -double.MaxValue), (1.0, -1.0),
            })
            {
                Assert.That(LibraryDigits.Steps(a, b), Is.EqualTo(LibraryDigits.FAR));
                Assert.That(LibraryDigits.Passes(a, b, true), Is.False);
            }
            Assert.That(LibraryDigits.Passes(double.NaN, double.NaN, false), Is.True, "Godot's NaN is the port's");
        }

        [Test]
        public void EachAnswerIsAskedForAndSpeaksForItsOwnFunctionAlone()
        {
            Assert.That(GoldensMachine.CosDiffers || GoldensMachine.LogDiffers, Is.False);
            for (int i = 0; i < COS.Length; i++)
            {
                foreach (long steps in new long[] { -2, -1, 1, 2 })
                {
                    var other = new LibraryDigits(Library(COS, i, steps), Library(LOG));
                    Assert.That(other.CosDiffers, Is.True, "cos " + i);
                    Assert.That(other.LogDiffers, Is.False, "cos " + i + " says nothing of log");
                }
                Assert.That(new LibraryDigits(Library(COS, i, 3), Library(LOG)).CosDiffers, Is.False,
                    "an answer three steps off is a wrong function, which excuses nothing");
            }
            for (int i = 0; i < LOG.Length; i++)
            {
                foreach (long steps in new long[] { -2, -1, 1, 2 })
                {
                    var other = new LibraryDigits(Library(COS), Library(LOG, i, steps));
                    Assert.That(other.LogDiffers, Is.True, "log " + i);
                    Assert.That(other.CosDiffers, Is.False, "log " + i + " says nothing of cos");
                }
                Assert.That(new LibraryDigits(Library(COS), Library(LOG, i, -3)).LogDiffers, Is.False);
            }
        }
    }
}
