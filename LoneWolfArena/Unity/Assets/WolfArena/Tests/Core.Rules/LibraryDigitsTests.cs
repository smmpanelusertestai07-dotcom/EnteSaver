// tests lane, tests only: Assets/WolfArena/Tests/Core.Rules/LibraryDigitsTests.cs. LibraryDigits, the only thing that may
// loosen a comparison of BotRulesGoldenTests, is held to its word: on the machine that wrote the goldens it loosens
// nothing; with a library that gives atan2 or asin another last digit (Android's does) a value out of that function may
// stand two steps beside the golden and no third, and every other value stays exact there too.
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Core.Rules.Tests
{
    [Category("Golden")]
    public class LibraryDigitsTests
    {
        static readonly LibraryDigits.Asked[] ATAN2 = LibraryDigits.ATAN2, ASIN = LibraryDigits.ASIN;

        /// A library that gives the goldens' machine's answers, but for input `other`: `steps` steps beside its own.
        static Func<double[], double> Library(LibraryDigits.Asked[] table, int other = -1, long steps = 0) => input =>
        {
            for (int i = 0; i < table.Length; i++)
            {
                bool same = true;
                for (int j = 0; j < input.Length; j++)
                    same &= RulesGolden.Same(table[i].In[j], input[j]);
                if (same)
                    return i == other ? Beside(table[i].Answer, steps) : table[i].Answer;
            }
            throw new ArgumentException("not an input of the table");
        };

        static double Beside(double x, long steps) => BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(x) + steps);

        static readonly LibraryDigits GoldensMachine = new LibraryDigits(Library(ATAN2), Library(ASIN));

        /// Android's: another last digit for some answers of both functions.
        static readonly LibraryDigits Phone = new LibraryDigits(Library(ATAN2, 0, 1), Library(ASIN, 0, 1));

        [Test, Category("NotOnThePhone")]   // (a phone's library is another one: there the next tests say what passes)
        public void OnTheMachineThatWroteTheGoldensNothingIsLoosened()
        {
            Assert.That(LibraryDigits.Here.Atan2Differs, Is.False, "atan2: this machine gives the stored answers");
            Assert.That(LibraryDigits.Here.AsinDiffers, Is.False, "asin: this machine gives the stored answers");
            foreach (LibraryDigits.Asked asked in ATAN2)
                Assert.That(RulesGolden.BitsOf(Math.Atan2(asked.In[0], asked.In[1])), Is.EqualTo(RulesGolden.BitsOf(asked.Answer)));
            foreach (LibraryDigits.Asked asked in ASIN)
                Assert.That(RulesGolden.BitsOf(Math.Asin(asked.In[0])), Is.EqualTo(RulesGolden.BitsOf(asked.Answer)));
            foreach (var (golden, got, atan2) in PhonesAims())
                Assert.That(Mismatched(golden, got, atan2 ? LibraryDigits.Here.Atan2Differs : LibraryDigits.Here.AsinDiffers), Is.True,
                    "one step beside is a mismatch here");
        }

        /// The four aims of the golden that end one step beside it with Android's library: the golden's value, the
        /// phone's, and whether atan2 made it (asin else).
        static IEnumerable<(double Golden, double Got, bool Atan2)> PhonesAims()
        {
            List<List<object>> rows = RulesGolden.Rows("bot_rules.json", "face_point");
            foreach (var (row, column, bits) in new[]
                { (31, 8, "3ff9a0de17d25be1"), (66, 8, "c003a3adef4be9a6"), (81, 8, "3fe39d365951f0ea"), (204, 9, "3fd771157191305c") })
                yield return ((double)RulesGolden.Value(rows[row][column]), RulesGolden.Bits(bits), column == 8);
        }

        static bool Mismatched(double golden, double got, bool differs)
        {
            var m = new RulesMismatches("LibraryDigitsTests");
            m.FromLibrary("a value", "out of a function", golden, got, differs);
            return m.Count > 0;
        }

        [Test]
        public void TheFourAimsOfAPhonePassWithItsLibraryAndOnlyThere()
        {
            int n = 0;
            foreach (var (golden, got, atan2) in PhonesAims())
            {
                Assert.That(LibraryDigits.Steps(golden, got), Is.EqualTo(1L));
                Assert.That(Mismatched(golden, got, atan2 ? Phone.Atan2Differs : Phone.AsinDiffers), Is.False);
                Assert.That(Mismatched(golden, got, atan2 ? GoldensMachine.Atan2Differs : GoldensMachine.AsinDiffers), Is.True);
                n++;
            }
            Assert.That(n, Is.EqualTo(4));
        }

        [Test]
        public void TwoStepsPassWhereTheLibraryDiffersAndThreeNever()
        {
            foreach (double golden in new[] { 1.6017, -2.4549, 5e-324 * 10, 1.0, Math.PI, -0.36628087153923436 })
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
        public void AnotherSignAnInfinityOrANotANumberIsNoLastDigit()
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
            Assert.That(GoldensMachine.Atan2Differs || GoldensMachine.AsinDiffers, Is.False);
            for (int i = 0; i < ATAN2.Length; i++)
            {
                foreach (long steps in new long[] { -2, -1, 1, 2 })
                {
                    var other = new LibraryDigits(Library(ATAN2, i, steps), Library(ASIN));
                    Assert.That(other.Atan2Differs, Is.True, "atan2 " + i);
                    Assert.That(other.AsinDiffers, Is.False, "atan2 " + i + " says nothing of asin");
                }
                Assert.That(new LibraryDigits(Library(ATAN2, i, 3), Library(ASIN)).Atan2Differs, Is.False,
                    "an answer three steps off is a wrong function, which excuses nothing");
            }
            for (int i = 0; i < ASIN.Length; i++)
            {
                foreach (long steps in new long[] { -2, -1, 1, 2 })
                {
                    var other = new LibraryDigits(Library(ATAN2), Library(ASIN, i, steps));
                    Assert.That(other.AsinDiffers, Is.True, "asin " + i);
                    Assert.That(other.Atan2Differs, Is.False, "asin " + i + " says nothing of atan2");
                }
                Assert.That(new LibraryDigits(Library(ATAN2), Library(ASIN, i, -3)).AsinDiffers, Is.False);
            }
        }

        [Test]
        public void AnAimTheLibraryDidNotMakeStaysExact()
        {
            // An aim that arrived is the library's angle; one its turn rate cut short is the rate's sum, and one that did
            // not turn (the point on the eye) is what it was: those two are the golden's bit for bit on every phone.
            int Wrong(double golden, double got, double from, double rate, bool turned)
            {
                var m = new RulesMismatches("LibraryDigitsTests");
                BotRulesGoldenTests.CheckAim(m, "an aim", "aim_yaw", golden, got, from, rate, turned, Phone.Atan2Differs);
                return m.Count;
            }
            Assert.That(Wrong(1.25, Beside(1.25, 1), 1.0, 0.5, true), Is.EqualTo(0), "arrived");
            Assert.That(Wrong(1.25, Beside(1.25, 3), 1.0, 0.5, true), Is.EqualTo(1), "arrived, three steps beside");
            Assert.That(Wrong(1.25, Beside(1.25, 1), 1.0, 0.25, true), Is.EqualTo(1), "cut short on its way up");
            Assert.That(Wrong(0.75, Beside(0.75, 1), 1.0, 0.25, true), Is.EqualTo(1), "cut short on its way down");
            Assert.That(Wrong(1.0, Beside(1.0, 1), 1.0, 0.5, false), Is.EqualTo(1), "never turned");
            Assert.That(Wrong(1.0, 1.0, 1.0, 0.5, false), Is.EqualTo(0));
        }
    }
}
