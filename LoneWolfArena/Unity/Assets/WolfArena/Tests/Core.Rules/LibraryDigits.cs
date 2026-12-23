// tests lane, tests only: Assets/WolfArena/Tests/Core.Rules/LibraryDigits.cs. THE C LIBRARY'S OWN LAST DIGIT.
// Math.Atan2 and Math.Asin are the C library's functions, in Godot as in this game (bot.gd's _face_point,
// BotRules.FacePoint), and no standard fixes the last digit of their answers. A PC wrote the goldens; Android's library
// answers one step in the last place beside it for one atan2 in five and one asin in sixteen, for Godot on that phone
// as well: 4 of bot_rules.json's 317 aims end one step (4.4e-16 rad) beside the golden there.
// WHERE THE LIBRARY ANSWERS AS THE GOLDENS' MACHINE DID, NOTHING IS LOOSENED: a value is the golden's bit for bit. Only
// where the library that runs gives a function another last digit itself (it is asked: ATAN2 and ASIN below, fixed inputs
// with the answers of the machine that wrote the goldens), and only for a value that comes out of that function,
// MOST_STEPS steps in the last place pass. Tests/Core/LibraryDigits.cs is the same for cos and log (test assemblies share
// no code). LibraryDigitsTests holds both to that.
using System;
using System.Globalization;

namespace WolfArena.Core.Rules.Tests
{
    internal sealed class LibraryDigits
    {
        /// Steps in the last place a value may stand beside the golden's where the library itself does: one is the
        /// library's own (Android's never stood further off in 20,000 random inputs of each function), one more the
        /// rounding of the sum or product made with it.
        public const long MOST_STEPS = 2;

        /// Further off than any last digit: another sign, an infinity, a NaN.
        public const long FAR = long.MaxValue;

        /// An input (one number or two) and the answer of the machine that wrote the goldens, as double bits.
        public sealed class Asked
        {
            public readonly double[] In;
            public readonly double Answer;

            public Asked(double answer, params double[] input)
            {
                Answer = answer;
                In = input;
            }
        }

        static double D(string bits) =>
            BitConverter.Int64BitsToDouble(unchecked((long)ulong.Parse(bits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture)));

        static Asked Two(string y, string x, string answer) => new Asked(D(answer), D(y), D(x));

        static Asked One(string x, string answer) => new Asked(D(answer), D(x));

        /// atan2(y, x): eight that Android's library answers one step beside (the first four are the aims of
        /// bot_rules.json's face_point that end beside the golden there), and three it answers alike.
        public static readonly Asked[] ATAN2 =
        {
            Two("3fe93d34a0000000", "bf99070320000000", "3ff9a0de17d25be0"),
            Two("bfe41c37e0000000", "bfe8883140000000", "c003a3adef4be9a7"),
            Two("3fe265b500000000", "3fea288800000000", "3fe39d365951f0eb"),
            Two("3feb92b3c0000000", "bfd702f360000000", "3fff75323c9a1a0c"),
            Two("bfd8722780000000", "3fecffc420000000", "bfd9878a8cb6cf2d"),
            Two("3feefb5360000000", "bfc35a3900000000", "3ffb9c7d0c813fd1"),
            Two("bfee2c3d80000000", "3fd48e42c0000000", "bff3e13dd53e8db9"),
            Two("bfdbb66dc0000000", "bfecd7f580000000", "c0058ccdd6e2411d"),
            Two("3ff0000000000000", "4000000000000000", "3fddac670561bb4f"),
            Two("8000000000000000", "bff0000000000000", "c00921fb54442d18"),
            Two("3f50624c40000000", "bfefffff00000000", "40091fef0ab73ed1"),
        };

        /// asin(x): eight that Android's library answers one step beside (the first is face_point's), three alike.
        public static readonly Asked[] ASIN =
        {
            One("3fd6ebcc40000000", "3fd771157191305b"),
            One("bfec2f7e930c44b4", "bff13d9efc89dd8b"),
            One("bfe2d1928c0757d8", "bfe41e324a8cb6db"),
            One("3fe80240b2bf702e", "3feb26bb2d2cf767"),
            One("3feebb2f4895ea56", "3ff49cb00800aca1"),
            One("3fd59669858d5560", "3fd604f756f3cc50"),
            One("bfee8e5438798d40", "bff44eca25339b2f"),
            One("3fe12abab24ca91c", "3fe21eab81b49953"),
            One("3fe0000000000000", "3fe0c152382d7366"),
            One("3ff0000000000000", "3ff921fb54442d18"),
            One("bff0000000000000", "bff921fb54442d18"),
        };

        /// The library of the machine these tests run on.
        public static LibraryDigits Here { get; } = new LibraryDigits(v => Math.Atan2(v[0], v[1]), v => Math.Asin(v[0]));

        /// This library gives atan2 (asin) another last digit than the machine that wrote the goldens.
        public bool Atan2Differs { get; }
        public bool AsinDiffers { get; }

        public LibraryDigits(Func<double[], double> atan2, Func<double[], double> asin)
        {
            Atan2Differs = Differs(ATAN2, atan2);
            AsinDiffers = Differs(ASIN, asin);
        }

        /// Asks for each input: true when an answer is another in the last digit, and none is further off (a function
        /// that is simply wrong excuses nothing).
        static bool Differs(Asked[] table, Func<double[], double> function)
        {
            bool other = false;
            foreach (Asked asked in table)
            {
                long steps = Steps(asked.Answer, function(asked.In));
                if (steps > MOST_STEPS)
                    return false;
                other |= steps > 0;
            }
            return other;
        }

        /// How many doubles `b` is from `a`: 0 the same bits, 1 the next one, FAR for another sign, an infinity or a NaN.
        public static long Steps(double a, double b)
        {
            long x = BitConverter.DoubleToInt64Bits(a), y = BitConverter.DoubleToInt64Bits(b);
            if (x == y)
                return 0;
            if (double.IsNaN(a) || double.IsNaN(b) || double.IsInfinity(a) || double.IsInfinity(b) || (x < 0) != (y < 0))
                return FAR;
            return Math.Abs(x - y);
        }

        /// `got` is the golden's value; or, for one that comes out of a function this library gives another last digit
        /// (`differs`), at most MOST_STEPS steps beside it.
        public static bool Passes(double golden, double got, bool differs) =>
            RulesGolden.Same(golden, got) || (differs && Steps(golden, got) <= MOST_STEPS);
    }
}
