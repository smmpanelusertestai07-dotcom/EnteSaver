// tests lane, tests only: Assets/WolfArena/Tests/Core/LibraryDigits.cs. THE C LIBRARY'S OWN LAST DIGIT.
// Math.Cos and Math.Log are the C library's functions, in Godot as in this game (the global randfn(), Pcg32.Global's
// Randfn), and no standard fixes the last digit of their answers. A PC wrote the goldens; Android's library answers one
// step in the last place beside it for one cos in thirty (its log alike in 20,000 of 20,000), for Godot on that phone as
// well: 2 of rng.json's 80 global randfn values end one step beside the golden there.
// WHERE THE LIBRARY ANSWERS AS THE GOLDENS' MACHINE DID, NOTHING IS LOOSENED: a value is the golden's bit for bit. Only
// where the library that runs gives a function another last digit itself (it is asked: COS and LOG below, fixed inputs
// with the answers of the machine that wrote the goldens), and only for a value that comes out of that function,
// MOST_STEPS steps in the last place pass. Tests/Core.Rules/LibraryDigits.cs is the same for atan2 and asin (test
// assemblies share no code). LibraryDigitsTests holds both to that.
using System;
using System.Globalization;

namespace WolfArena.Core.Tests
{
    internal sealed class LibraryDigits
    {
        /// Steps in the last place a value may stand beside the golden's where the library itself does: one is the
        /// library's own (Android's never stood further off in 20,000 random inputs of each function), one more the
        /// rounding of the sum or product made with it.
        public const long MOST_STEPS = 2;

        /// Further off than any last digit: another sign, an infinity, a NaN.
        public const long FAR = long.MaxValue;

        /// An input and the answer of the machine that wrote the goldens, as double bits.
        public sealed class Asked
        {
            public readonly double In;
            public readonly double Answer;

            public Asked(string input, string answer)
            {
                In = D(input);
                Answer = D(answer);
            }
        }

        static double D(string bits) =>
            BitConverter.Int64BitsToDouble(unchecked((long)ulong.Parse(bits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture)));

        /// cos(x): eight that Android's library answers one step beside (the first two are the angles of the two randfn
        /// values that end beside the golden there), and three it answers alike.
        public static readonly Asked[] COS =
        {
            new Asked("400a2208f0d73764", "bfefc00e888e7fa9"),
            new Asked("3ff1b5c2d5365a2c", "3fdca327940a0519"),
            new Asked("4015e10642ea776f", "3fe5fbf526cdb93f"),
            new Asked("40032ec1db012866", "bfe78cb621b6ff82"),
            new Asked("3fdf273c82e55376", "3fec487c95d38eec"),
            new Asked("40146826818d0eff", "3fd84ab50ca6ff33"),
            new Asked("401267f1426ea279", "bfbc53ed7890053e"),
            new Asked("3ffa27b119eea483", "bfb058832124da84"),
            new Asked("4000000000000000", "bfdaa22657537205"),
            new Asked("40188a8e1aba0803", "3fefa697b8e08d85"),
            new Asked("4015f07bd3089852", "3fe6552e3d0ba25b"),
        };

        /// log(x): randfn's own draws and 2; Android's library answers them all alike, another may not.
        public static readonly Asked[] LOG =
        {
            new Asked("3fd021745478f331", "bff60cf173a1a69f"),
            new Asked("3fe7766dae16c4e7", "bfd3dc68fdded015"),
            new Asked("3fc9e40b436528d9", "bff991fe123a6255"),
            new Asked("3fc59d68023edc50", "bffc75587c22bd41"),
            new Asked("3fe6ade2f2166caf", "bfd608c719bc42e0"),
            new Asked("3fcdae077666b857", "bff7629072d086c4"),
            new Asked("3fe46336f77d48e5", "bfdcda16dd9efd81"),
            new Asked("3fe3c19e5246fd77", "bfdedd62f1428928"),
            new Asked("3fe4ea5dbddc5d70", "bfdb3739e011398b"),
            new Asked("3fddd2bb84c48b4e", "bfe86f63b45d8105"),
            new Asked("4000000000000000", "3fe62e42fefa39ef"),
        };

        /// The library of the machine these tests run on.
        public static LibraryDigits Here { get; } = new LibraryDigits(x => Math.Cos(x), x => Math.Log(x));

        /// This library gives cos (log) another last digit than the machine that wrote the goldens.
        public bool CosDiffers { get; }
        public bool LogDiffers { get; }

        public LibraryDigits(Func<double, double> cos, Func<double, double> log)
        {
            CosDiffers = Differs(COS, cos);
            LogDiffers = Differs(LOG, log);
        }

        /// Asks for each input: true when an answer is another in the last digit, and none is further off (a function
        /// that is simply wrong excuses nothing).
        static bool Differs(Asked[] table, Func<double, double> function)
        {
            bool other = false;
            foreach (Asked asked in table)
            {
                long steps = Steps(asked.Answer, function(asked.In));
                if (steps > MOST_STEPS) return false;
                other |= steps > 0;
            }
            return other;
        }

        /// How many doubles `b` is from `a`: 0 the same bits, 1 the next one, FAR for another sign, an infinity or a NaN.
        public static long Steps(double a, double b)
        {
            long x = BitConverter.DoubleToInt64Bits(a), y = BitConverter.DoubleToInt64Bits(b);
            if (x == y) return 0;
            if (double.IsNaN(a) || double.IsNaN(b) || double.IsInfinity(a) || double.IsInfinity(b) || (x < 0) != (y < 0)) return FAR;
            return Math.Abs(x - y);
        }

        /// `got` is the golden's value; or, for one that comes out of a function this library gives another last digit
        /// (`differs`), at most MOST_STEPS steps beside it.
        public static bool Passes(double golden, double got, bool differs) =>
            Goldens.Same(golden, got) || (differs && Steps(golden, got) <= MOST_STEPS);
    }
}
